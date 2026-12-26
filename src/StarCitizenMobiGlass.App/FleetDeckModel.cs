using FleetLink.Contracts;

namespace StarCitizenMobiGlass.App;

// The fleet as hulls with the people aboard them, built from the fleet readings.
// Everyone with the same HullId shares a hull. People with none are off ship.
internal sealed record DeckHull(string Id, IReadOnlyList<FleetMemberTelemetry> Crew, bool Own)
{
    // Seated crew report the ship. Someone walking about it reports only its name.
    private FleetMemberTelemetry? Seated => Crew.FirstOrDefault(member => member.Role == "pilot") ??
        Crew.FirstOrDefault(member => member.Hull.HasValue || member.ShieldFaces is not null) ?? Crew.FirstOrDefault();

    public string? ShipClass => Seated?.Ship;
    public double? Hull => Crew.Select(member => member.Hull).FirstOrDefault(value => value.HasValue);

    // Faces in the order the game sends them (front, back, left, right), which is what the shield arcs read.
    public IReadOnlyList<float> Faces
    {
        get
        {
            var faces = Crew.Select(member => member.ShieldFaces).FirstOrDefault(list => list is { Count: > 0 });
            if (faces is { Count: 4 }) return [(float)faces[0], (float)faces[2], (float)faces[3], (float)faces[1]];
            if (faces is not null) return faces.Select(face => (float)face).ToArray();
            return Crew.Select(member => member.Shields).FirstOrDefault(value => value.HasValue) is double level ? [(float)level] : [];
        }
    }

    // Where the hull is: its jump if it is in one, otherwise the deepest place name.
    public string Where
    {
        get
        {
            var lead = Seated;
            if (lead?.Jump is { State: "travelling" } jump) return jump.Destination is { Length: > 0 } to ? $"QT → {to}" : "IN QUANTUM";
            return lead?.Place is { Count: > 0 } place ? place[^1] : "";
        }
    }

    public int Down => Crew.Count(FleetDeckModel.IsDown);
    public int Hurt => Crew.Count(FleetDeckModel.IsHurt);

    // Higher means more worth a look: people down, people hurt, a damaged hull, a low shield face.
    public int Trouble => Down * 3 + Hurt + (Hull is < 0.6 ? 1 : 0) + (Faces.Count > 0 && Faces.Min() < 0.5f ? 1 : 0);
}

internal sealed record DeckModel(IReadOnlyList<DeckHull> Hulls, IReadOnlyList<FleetMemberTelemetry> OffShip, FleetMemberTelemetry? Me);

internal static class FleetDeckModel
{
    internal static bool IsDown(FleetMemberTelemetry member) => member.IsCritical || member.Health is <= 0;
    internal static bool IsHurt(FleetMemberTelemetry member) => !IsDown(member) && member.Health is < 0.6;

    // own: "first" puts the viewer's hull first, "exclude" leaves it out, anything else sorts it with the rest.
    // The other hulls come most troubled first, then fullest, so what needs a look is seen before what does not.
    internal static DeckModel Build(IReadOnlyList<FleetMemberTelemetry> rows, string? viewer, string own = "include")
    {
        var me = string.IsNullOrWhiteSpace(viewer) ? null
            : rows.FirstOrDefault(row => string.Equals(row.Name, viewer, StringComparison.OrdinalIgnoreCase));
        var hulls = rows.Where(row => row.HullId is { Length: > 0 }).GroupBy(row => row.HullId!)
            .Select(group => new DeckHull(group.Key,
                group.OrderBy(member => member.Role switch { "pilot" => 0, "copilot" => 1, "gunner" => 2, _ => 3 })
                    .ThenBy(member => member.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
                me?.HullId == group.Key))
            .Where(hull => own != "exclude" || !hull.Own)
            .OrderByDescending(hull => own == "first" && hull.Own)
            .ThenByDescending(hull => hull.Trouble).ThenByDescending(hull => hull.Crew.Count)
            .ThenBy(hull => hull.Crew[0].Name, StringComparer.OrdinalIgnoreCase).ToArray();
        var offShip = rows.Where(row => row.HullId is not { Length: > 0 })
            .OrderBy(member => IsDown(member) ? 0 : IsHurt(member) ? 1 : member.Locomotion == "eva" ? 2 : 3)
            .ThenBy(member => member.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        return new DeckModel(hulls, offShip, me);
    }

    // Rows and columns that give the largest ring for this many hulls in this area.
    // plate is the height kept under each ring for the hull's name.
    internal static (int Columns, int Rows, double Ring) Grid(int count, double width, double height, double plate, double largest)
    {
        (int Columns, int Rows, double Ring) best = (Math.Max(1, count), 1, 0);
        for (int rows = 1; rows <= 4 && rows <= Math.Max(1, count); rows++)
        {
            int columns = (Math.Max(1, count) + rows - 1) / rows;
            double ring = Math.Min(Math.Min(width / columns * 0.94, height / rows - plate), largest);
            if (ring > best.Ring + 0.5) best = (columns, rows, ring);
        }
        return best;
    }

    // What fits when there are more hulls than the limit: the limit less one, and a tile for the rest.
    internal static (int Shown, int Hidden) Limit(int count, int limit) =>
        limit > 0 && count > limit ? (limit - 1, count - limit + 1) : (count, 0);
}
