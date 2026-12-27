using System.IO;
using System.Text.Json;
using FleetLink.Contracts;

namespace StarCitizenMobiGlass.App;

// A layout pack's map of places, read from the JSON file a <fleetMap> names:
// { "places": [{ "name", "short", "aliases", "system", "kind", "parent", "x", "y", "r" }], "belts": [{ "name", "system", "parent", "inner", "outer" }] }
// Positions are metres from the system's star, r is a body's radius, and parent names the planet or
// moon a place is on or round (null: round the star). Kinds are star, planet, moon, city, station,
// gateway, lpoint, outpost, cluster, array and poi. short is what the map writes beside the place when
// its name is long, and aliases are other names the game may give it (a star's is "<name> System").
internal sealed record MapPlace(string Name, string System, string Kind, string? Parent, double X, double Y, double R)
{
    public string? Short { get; init; }
    public IReadOnlyList<string> Aliases { get; init; } = [];
    public string Label => Short ?? Name;
    public bool IsBody => Kind is "planet" or "moon";
    public double Distance(MapPlace? from) => Math.Sqrt(Math.Pow(X - (from?.X ?? 0), 2) + Math.Pow(Y - (from?.Y ?? 0), 2));
}

internal sealed record MapBelt(string Name, string System, string? Parent, double Inner, double Outer);

internal sealed class MapData
{
    private static readonly Dictionary<string, (DateTime Written, MapData? Data)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string System, string Name), MapPlace> _byName = new();
    private readonly string[] _systems;

    public IReadOnlyList<MapPlace> Places { get; }
    public IReadOnlyList<MapBelt> Belts { get; }
    // The systems in the order the file gives them.
    public IReadOnlyList<string> Systems { get; }

    private MapData(IReadOnlyList<MapPlace> places, IReadOnlyList<MapBelt> belts)
    {
        Places = places;
        Belts = belts;
        Systems = places.Select(place => place.System).Distinct().ToArray();
        _systems = Systems.OrderByDescending(system => system.Length).ToArray();
        foreach (var place in places) _byName.TryAdd(Key(place.System, place.Name), place);
        // A place's own name wins over another's alias.
        foreach (var place in places)
            foreach (var alias in place.Aliases) _byName.TryAdd(Key(place.System, alias), place);
    }

    // Names are compared by their letters and digits alone: "Grim HEX" is "GrimHex", "ARC-L1" is "ARC L1".
    private static string Norm(string? name) => new((name ?? "").Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static (string, string) Key(string system, string name) => (Norm(system), Norm(name));

    // The system a name stands for. The game says "Nyx System" where the map says "Nyx".
    // A jump point is named after the system it leads to, so it never counts.
    public string? System(string? name)
    {
        var key = Norm(name);
        return key.Length == 0 || key.Contains("gateway") ? null : _systems.FirstOrDefault(system => key.StartsWith(Norm(system), StringComparison.Ordinal));
    }

    public MapPlace? Find(string system, string? name) =>
        !string.IsNullOrWhiteSpace(name) && _byName.TryGetValue(Key(system, name), out var place) && place.Kind != "star" ? place : null;

    // What is on or round a place. A null parent gives what is round the star.
    public IEnumerable<MapPlace> Children(string system, MapPlace? parent) => Places.Where(place =>
        place.System == system && place.Kind != "star" &&
        (parent is null ? place.Parent is null : string.Equals(place.Parent, parent.Name, StringComparison.OrdinalIgnoreCase)));

    // A place and what it is on or round, outermost first.
    public IReadOnlyList<MapPlace> Line(MapPlace place)
    {
        var line = new List<MapPlace> { place };
        while (line.Count < 6 && Find(line[0].System, line[0].Parent) is { } parent && !line.Contains(parent)) line.Insert(0, parent);
        return line;
    }

    public static MapData Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        static string? Text(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        static double Number(JsonElement item, string name) =>
            item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number) ? number : 0;
        static IEnumerable<JsonElement> Items(JsonElement root, string name) =>
            root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToArray() : [];

        var places = Items(document.RootElement, "places")
            .Where(item => Text(item, "name") is { Length: > 0 } && Text(item, "system") is { Length: > 0 })
            .Select(item => new MapPlace(Text(item, "name")!, Text(item, "system")!, Text(item, "kind") ?? "poi", Text(item, "parent"),
                Number(item, "x"), Number(item, "y"), Math.Max(0, Number(item, "r")))
            {
                Short = Text(item, "short") is { Length: > 0 } brief ? brief : null,
                Aliases = item.TryGetProperty("aliases", out var others) && others.ValueKind == JsonValueKind.Array
                    ? others.EnumerateArray().Where(alias => alias.ValueKind == JsonValueKind.String).Select(alias => alias.GetString()!).Take(12).ToArray() : [],
            }).Take(5000).ToArray();
        var belts = Items(document.RootElement, "belts")
            .Where(item => Text(item, "system") is { Length: > 0 } && Number(item, "outer") > Number(item, "inner"))
            .Select(item => new MapBelt(Text(item, "name") ?? "", Text(item, "system")!, Text(item, "parent"), Number(item, "inner"), Number(item, "outer")))
            .Take(200).ToArray();
        return new MapData(places, belts);
    }

    // Null when the file is missing or cannot be read. The file is read again when it changes.
    public static MapData? Load(string path)
    {
        try
        {
            var written = File.GetLastWriteTimeUtc(path);
            lock (Cache)
            {
                if (Cache.TryGetValue(path, out var cached) && cached.Written == written) return cached.Data;
                MapData? data = null;
                try { data = File.Exists(path) && new FileInfo(path).Length < 8_000_000 ? Parse(File.ReadAllText(path)) : null; }
                catch (JsonException) { }
                Cache[path] = (written, data is { Places.Count: > 0 } ? data : null);
                return Cache[path].Data;
            }
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}

// A place drawn on a plate. X and Y run from -1 to 1 across the plate, Y downwards.
// Enlarged places are shown in full on the next plate, so they carry no people here.
// Detail is the one place everyone there shares when that is more exact than the mark, such as a station at a planet.
// A named place always has its name beside it. An optional one gets its label only where there is room.
internal sealed record MapMark(string Name, string Kind, double X, double Y, bool Enlarged, bool Named, IReadOnlyList<FleetMemberTelemetry> People)
{
    public string Detail { get; init; } = "";
    public string Label { get; init; } = Name;
    public bool Optional { get; init; }
}

internal sealed record MapTransit(double FromX, double FromY, double ToX, double ToY, double Progress, string Destination, long? EtaAt,
    IReadOnlyList<FleetMemberTelemetry> People);

// Level says what a plate shows: 0 a system round its star, 1 a planet with what orbits it, 2 a body with what is on it.
// Chained plates each enlarge the ringed place on the one before.
internal sealed record MapPlate(string Title, string Caption, double Body, IReadOnlyList<double> Orbits,
    IReadOnlyList<(double Inner, double Outer)> Belts, IReadOnlyList<MapMark> Marks, IReadOnlyList<MapTransit> Transits)
{
    public int Level { get; init; }
    public bool Chained { get; init; }
}

// With Lead the first plate is a system and the rest are its planets, to be drawn large with the planets beside it.
internal sealed record MapModel(IReadOnlyList<MapPlate> Plates, IReadOnlyList<(FleetMemberTelemetry Member, string Note)> Unknown,
    FleetMemberTelemetry? Me, string? MyPlace)
{
    public bool Lead { get; init; }
    // The planet, or the place round the star, that the viewer is jumping to.
    public string? Bound { get; init; }
}

// The view decides the plates.
// "track" follows the viewer with up to three plates, each an enlargement of one place on the plate
// before: the system with its planets, jump points and everything else round the star, then the
// planet the viewer is at with what orbits it, then the body they are on or round with what is on it.
// Without a viewer's position they follow the place with the most people. With nobody at a planet
// the system shows with each of its planets beside it: the viewer's system, else the one last
// shown, else the first in the file.
// A system's name gives that system with each of its planets beside it, and "all" gives every system side by side.
// Everyone is listed once, on the deepest plate that shows where they are. People whose place is
// not on the map, or who are in a system that is not shown or in open space, are returned as unknown.
internal static class FleetMapModel
{
    private const double BodyShare = 0.55;

    // The fleet's rows with the viewer's own reading of where they are. Their own game knows it first and
    // needs no fleet, so it is added when the fleet has no row for them and replaces the fleet's idea of
    // their place and jump when it does. Without a place of their own the fleet's row stands.
    internal static IReadOnlyList<FleetMemberTelemetry> WithViewer(IReadOnlyList<FleetMemberTelemetry> rows, FleetMemberTelemetry? own)
    {
        if (own is null) return rows;
        var merged = rows.ToArray();
        int at = Array.FindIndex(merged, row => string.Equals(row.Name, own.Name, StringComparison.OrdinalIgnoreCase));
        if (at < 0) return [own, .. merged];
        if (own.Place is null) return rows;
        merged[at] = merged[at] with { Place = own.Place, Jump = own.Jump };
        return merged;
    }

    internal static MapModel Build(MapData data, IReadOnlyList<FleetMemberTelemetry> rows, string? viewer, string? lastSystem = null, string? view = null)
    {
        var me = string.IsNullOrWhiteSpace(viewer) ? null
            : rows.FirstOrDefault(row => string.Equals(row.Name, viewer, StringComparison.OrdinalIgnoreCase));
        string? SystemOf(FleetMemberTelemetry? row) => row?.Place is { Count: > 0 } path ? data.System(path[0]) : null;
        bool all = string.Equals(view, "all", StringComparison.OrdinalIgnoreCase);
        var chosen = all || string.IsNullOrWhiteSpace(view) || string.Equals(view, "track", StringComparison.OrdinalIgnoreCase) ? null : data.System(view);
        bool track = !all && chosen is null;
        var system = chosen ?? SystemOf(me) ?? rows.Select(SystemOf).Where(name => name is not null).GroupBy(name => name)
            .OrderByDescending(group => group.Count()).Select(group => group.Key).FirstOrDefault()
            ?? data.System(lastSystem) ?? data.Places.FirstOrDefault()?.System;
        if (system is null) return new MapModel([], rows.Select(row => (row, "")).ToArray(), me, null);
        IReadOnlyList<string> systems = all ? data.Systems.Take(4).ToArray() : [system];

        MapPlace? Deepest(FleetMemberTelemetry row, string home)
        {
            if (row.Place is not { Count: > 1 } path) return null;
            for (int index = path.Count - 1; index >= 1; index--)
                if (data.Find(home, path[index]) is { } place) return place;
            return null;
        }

        var located = new List<(FleetMemberTelemetry Member, IReadOnlyList<MapPlace> Line)>();
        var jumping = new List<(FleetMemberTelemetry Member, MapPlace From, MapPlace To)>();
        var unknown = new List<(FleetMemberTelemetry Member, string Note)>();
        foreach (var row in rows)
        {
            var home = SystemOf(row);
            bool travelling = row.Jump is { State: "travelling" };
            (MapPlace From, MapPlace To)? leg = null;
            if (travelling)
                foreach (var candidate in systems.Where(name => home is null || home == name))
                    if (data.Find(candidate, row.Jump!.Start) is { } from && data.Find(candidate, row.Jump.Destination) is { } to && from != to)
                    {
                        leg = (from, to);
                        break;
                    }
            if (leg is { } found) jumping.Add((row, found.From, found.To));
            else if ((home is null || !systems.Contains(home)) && row.Place is { Count: > 0 } path) unknown.Add((row, string.Join(" / ", path).ToUpperInvariant()));
            else if (home is null) unknown.Add((row, travelling ? "IN QUANTUM" : "NO POSITION"));
            else if (Deepest(row, home) is { } place) located.Add((row, data.Line(place)));
            else unknown.Add((row, travelling ? row.Jump!.Destination is { Length: > 0 } target ? $"QT → {target.ToUpperInvariant()}" : "IN QUANTUM" : "OPEN SPACE"));
        }

        MapPlace? focus = null;
        if (track)
        {
            focus = me is not null ? located.Where(item => ReferenceEquals(item.Member, me)).Select(item => item.Line[^1]).FirstOrDefault() : null;
            focus ??= located.GroupBy(item => item.Line.LastOrDefault(place => place.IsBody) ?? item.Line[0])
                .OrderByDescending(group => group.Count()).ThenBy(group => group.Key.Name, StringComparer.Ordinal).FirstOrDefault()?.Key;
        }
        var focusLine = focus is null ? [] : data.Line(focus);
        var planet = focusLine.FirstOrDefault() is { Kind: "planet" } top ? top : null;
        var body = planet is null ? null : focusLine.Last(place => place.IsBody);
        static bool Orbits(MapPlace child, MapPlace parent) => child.Kind == "moon" || child.Distance(parent) > parent.R * 1.05;

        // A jump between two places round the same planet is drawn on that planet's plate when it is
        // the enlarged one. Elsewhere it is too short to see, so its people count as at the planet.
        var far = new List<(FleetMemberTelemetry Member, MapPlace From, MapPlace To, string Name)>();
        var near = new List<(FleetMemberTelemetry Member, MapPlace? From, MapPlace? To, string Name)>();
        foreach (var (member, from, to) in jumping)
        {
            var fromLine = data.Line(from);
            var toLine = data.Line(to);
            MapPlace? Round(IReadOnlyList<MapPlace> line) => line.Count > 1 && Orbits(line[1], line[0]) ? line[1] : null;
            if (fromLine[0] != toLine[0]) far.Add((member, fromLine[0], toLine[0], to.Name));
            else if (fromLine[0] == planet && Round(fromLine) != Round(toLine)) near.Add((member, Round(fromLine), Round(toLine), to.Name));
            else located.Add((member, [fromLine[0]]));
        }

        static IReadOnlyList<MapTransit> Transits<T>(IEnumerable<(FleetMemberTelemetry Member, T From, T To, string Name)> jumps,
            Func<T, (double X, double Y)> position) where T : class? =>
            jumps.GroupBy(jump => (jump.From, jump.To, jump.Name)).Select(group =>
            {
                var (fromX, fromY) = position(group.Key.From);
                var (toX, toY) = position(group.Key.To);
                var lead = group.First().Member.Jump!;
                return new MapTransit(fromX, fromY, toX, toY, lead.Progress ?? 0.5, group.Key.Name, lead.EtaAt, group.Select(jump => jump.Member).ToArray());
            }).ToArray();

        var deepest = new Dictionary<FleetMemberTelemetry, string>(ReferenceEqualityComparer.Instance);
        foreach (var (member, line) in located) deepest[member] = line[^1].Name;
        MapMark Mark(MapPlace place, (double X, double Y) at, bool enlarged, bool named, IReadOnlyList<FleetMemberTelemetry> people)
        {
            var shared = people.Select(member => deepest.GetValueOrDefault(member)).Distinct().ToArray();
            return new MapMark(place.Name, place.Kind, at.X, at.Y, enlarged, named, people)
            {
                Detail = shared is [{ } only] && !only.Equals(place.Name, StringComparison.OrdinalIgnoreCase) ? only : "",
                Label = place.Label, Optional = !named && place.Kind is not ("cluster" or "array"),
            };
        }

        // A system: everything round the star. The plate is sized by its planets, jump points and stations,
        // and by wherever someone is or is bound, so a far asteroid cluster nobody is at falls off the edge.
        MapPlate SystemPlate(string name, MapPlace? enlarged)
        {
            var busy = located.Where(item => item.Line[0].System == name).GroupBy(item => item.Line[0])
                .ToDictionary(group => group.Key, group => group.Select(item => item.Member).ToArray());
            var legs = far.Where(jump => jump.From.System == name).ToArray();
            var ends = legs.SelectMany(jump => new[] { jump.From, jump.To }).ToHashSet();
            var round = data.Children(name, null).ToArray();
            double scale = Math.Max(1, round.Where(place => place.Kind != "cluster" || busy.ContainsKey(place) || ends.Contains(place))
                .Select(place => place.Distance(null)).DefaultIfEmpty(1).Max() * 1.1);
            var shown = round.Where(place => place.Distance(null) < scale).ToArray();
            (double, double) At(MapPlace place) => (place.X / scale, -place.Y / scale);
            return new MapPlate(name, "SYSTEM", 0.035,
                shown.Where(place => place.Kind == "planet").Select(place => place.Distance(null) / scale).ToArray(),
                data.Belts.Where(belt => belt.System == name && belt.Parent is null && belt.Inner / scale < 1)
                    .Select(belt => (belt.Inner / scale, Math.Min(0.99, belt.Outer / scale))).ToArray(),
                shown.Select(place => Mark(place, At(place), place == enlarged, place.Kind is "planet" or "gateway",
                    place == enlarged ? [] : busy.GetValueOrDefault(place) ?? [])).ToArray(),
                Transits(legs, At)) { Chained = track };
        }

        // A planet with what orbits it. People on the planet itself gather at its centre.
        MapPlate PlanetPlate(MapPlace world, MapPlace? enlarged, string caption,
            IReadOnlyList<(FleetMemberTelemetry Member, MapPlace? From, MapPlace? To, string Name)> legs)
        {
            var here = located.Where(item => item.Line[0] == world).ToArray();
            MapPlace? Anchor((FleetMemberTelemetry Member, IReadOnlyList<MapPlace> Line) item) =>
                item.Line.Count > 1 && Orbits(item.Line[1], world) ? item.Line[1] : null;
            var ends = legs.SelectMany(jump => new[] { jump.From, jump.To }).Where(place => place is not null).ToHashSet();
            // Sized by its moons and stations and by where people are. Whatever else orbits inside that is drawn too.
            var orbiting = data.Children(world.System, world).Where(child => Orbits(child, world)).ToArray();
            bool Key(MapPlace child) => child.Kind is "moon" or "station" || child == enlarged || ends.Contains(child) || here.Any(item => Anchor(item) == child);
            double scale = Math.Max(world.R * 3, orbiting.Where(Key).Select(child => child.Distance(world)).DefaultIfEmpty(0).Max() * 1.12);
            if (scale <= 0) scale = 1;
            var shown = orbiting.Where(child => Key(child) || child.Distance(world) < scale).ToArray();
            (double, double) At(MapPlace? place) => place is null ? (0, 0) : ((place.X - world.X) / scale, -(place.Y - world.Y) / scale);
            var marks = new List<MapMark>
            {
                Mark(world, (0, 0), enlarged == world, true,
                    enlarged == world ? [] : here.Where(item => Anchor(item) is null).Select(item => item.Member).ToArray()),
            };
            marks.AddRange(shown.Select(child => Mark(child, At(child), child == enlarged, Key(child),
                child == enlarged ? [] : here.Where(item => Anchor(item) == child).Select(item => item.Member).ToArray())));
            return new MapPlate(world.Name, caption, Math.Clamp(world.R / scale, 0.05, 0.3),
                shown.Where(child => child.Kind == "moon").Select(child => child.Distance(world) / scale).ToArray(),
                data.Belts.Where(belt => belt.System == world.System && string.Equals(belt.Parent, world.Name, StringComparison.OrdinalIgnoreCase) && belt.Inner / scale < 1)
                    .Select(belt => (belt.Inner / scale, Math.Min(0.99, belt.Outer / scale))).ToArray(),
                marks, Transits(legs, At)) { Level = 1, Chained = track };
        }

        // A body: its disc from above with what is on it, and what orbits close by outside the disc.
        MapPlate BodyPlate(MapPlace world, MapPlace target)
        {
            var here = located.Where(item => item.Line[0] == world).ToArray();
            MapPlace? Anchor((FleetMemberTelemetry Member, IReadOnlyList<MapPlace> Line) item) =>
                item.Line.Count > 1 && Orbits(item.Line[1], world) ? item.Line[1] : null;
            var onBody = here.Where(item => target == world ? Anchor(item) is null : item.Line.Count > 1 && item.Line[1] == target).ToArray();
            MapPlace? Spot((FleetMemberTelemetry Member, IReadOnlyList<MapPlace> Line) item)
            {
                int at = item.Line.ToList().IndexOf(target);
                return at >= 0 && at + 1 < item.Line.Count ? item.Line[at + 1] : null;
            }
            var spots = data.Children(world.System, target).Where(child => target != world || !Orbits(child, world)).ToArray();
            double radius = target.R > 0 ? target.R : Math.Max(1, spots.Select(child => child.Distance(target)).DefaultIfEmpty(1).Max());
            double farthest = Math.Max(radius * 1.5, spots.Select(child => child.Distance(target)).DefaultIfEmpty(0).Max());
            (double, double) On(MapPlace child)
            {
                double x = child.X - target.X, y = child.Y - target.Y, distance = child.Distance(target);
                if (distance <= radius * 1.02) return (x / radius * BodyShare, -y / radius * BodyShare);
                double reach = BodyShare + (0.93 - BodyShare) * Math.Min(1, (distance - radius) / (farthest - radius));
                return (x / distance * reach, -y / distance * reach);
            }
            var bodyMarks = spots.Select(child => Mark(child, On(child), false, false,
                onBody.Where(item => Spot(item) == child).Select(item => item.Member).ToArray())).ToList();
            if (onBody.Where(item => Spot(item) is null).Select(item => item.Member).ToArray() is { Length: > 0 } loose)
                bodyMarks.Insert(0, Mark(target, (0, 0), false, false, loose));
            return new MapPlate(target.Name, target.Kind == "moon" ? "MOON · SURFACE AND ORBIT" : "PLANET · SURFACE AND ORBIT", BodyShare, [],
                data.Belts.Where(belt => belt.System == world.System && string.Equals(belt.Parent, target.Name, StringComparison.OrdinalIgnoreCase))
                    .Select(belt => (Math.Min(0.9, belt.Inner / radius * BodyShare), Math.Min(0.98, belt.Outer / radius * BodyShare))).ToArray(),
                bodyMarks, []) { Level = 2, Chained = track };
        }

        var plates = new List<MapPlate>();
        bool lead = false;
        if (all) plates.AddRange(systems.Select(name => SystemPlate(name, null)));
        else if (planet is not null)
        {
            plates.Add(SystemPlate(system, planet));
            plates.Add(PlanetPlate(planet, body, "MOONS AND STATIONS", near));
            plates.Add(BodyPlate(planet, body!));
        }
        else
        {
            // One system with each of its planets beside it, nearest the star first.
            plates.Add(SystemPlate(system, null) with { Chained = false });
            // Under each planet's name go its landing zones and the stations that hug it, which its plate is too small to show apart.
            string Ports(MapPlace world) => string.Join(" · ", data.Children(system, world)
                .Where(child => child.Kind is "city" or "station" && !Orbits(child, world)).Select(child => child.Label.ToUpperInvariant())) is { Length: > 0 } ports ? ports : " ";
            // A planet with nothing in orbit shows its surface instead. One that circles another planet still gets a plate of its own.
            plates.AddRange(data.Places.Where(place => place.System == system && place.Kind == "planet").OrderBy(place => place.Distance(null)).Take(8)
                .Select(place => data.Children(system, place).Any(child => child.Kind is "moon" or "station" && Orbits(child, place))
                    ? PlanetPlate(place, null, Ports(place), []) with { Chained = false }
                    : BodyPlate(place, place) with { Chained = false, Caption = Ports(place) }));
            lead = plates.Count > 1;
        }

        string? mine = me is not null && located.Where(item => ReferenceEquals(item.Member, me)).Select(item => item.Line[^1].Name).FirstOrDefault() is { } name ? name : null;
        return new MapModel(plates, unknown, me, mine)
        {
            Lead = lead, Bound = far.Where(jump => ReferenceEquals(jump.Member, me)).Select(jump => jump.To.Name).FirstOrDefault(),
        };
    }

    // Tags stacked down a column near the height of what they point at: each keeps its order, none overlaps,
    // and the stack stays inside the column when it can.
    internal static double[] Stack(IReadOnlyList<(double Wanted, double Height)> tags, double top, double bottom, double gap)
    {
        var placed = new double[tags.Count];
        double next = top;
        for (int index = 0; index < tags.Count; index++)
        {
            placed[index] = Math.Max(next, tags[index].Wanted);
            next = placed[index] + tags[index].Height + gap;
        }
        double limit = bottom;
        for (int index = tags.Count - 1; index >= 0; index--)
        {
            placed[index] = Math.Max(top, Math.Min(placed[index], limit - tags[index].Height));
            limit = placed[index] - gap;
        }
        return placed;
    }
}
