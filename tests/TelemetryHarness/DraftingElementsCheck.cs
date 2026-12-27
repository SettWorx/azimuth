using FleetLink.Contracts;
using StarCitizenMobiGlass.App;

namespace StarCitizenMobiGlass.TelemetryHarness;

// Instrument-style layout additions: text formats, show-when conditions, pointer scales, level bars,
// crew pins, the fleet deck and the fleet map.
internal static class DraftingElementsCheck
{
    private const string Panel = """
        <panel id="deck" designWidth="2560" designHeight="720" fullBleed="true">
          <state id="all" when="*" title="All">
            <page id="main" title="Main">
              <text format="SPEED {ship.speed|0} · {ship.masterMode}" caps="true" align="right" x="0" y="0" width="300" />
              <text value="QT" when="quantum.state=TRAVELLING|ALIGNING" x="0" y="40" />
              <text value="SCM" when="quantum.state!=TRAVELLING" x="0" y="80" />
              <scale bind="ship.speed" min="0" max="1300" zoneFrom="1100" zoneTo="1300" x="0" y="120" width="240" height="22" />
              <level bind="ship.hull" x="0" y="160" width="200" height="6" warnBelow="60" badBelow="30" />
              <rule x="0" y="200" width="200" height="2" dash="true" />
              <rule x="0" y="220" width="12" height="12" radius="6" />
              <shieldFaces style="ellipse" rotate="90" x="300" y="0" width="600" height="300" />
              <shipTopView rotate="90" x="400" y="50" width="400" height="200" />
              <crewPins x="400" y="100" width="400" height="100" fontSize="18" align="center" />
              <fleetDeck x="1000" y="0" width="800" height="400" fontSize="20" own="exclude" limit="8" page="deck" />
            </page>
            <page id="deck" title="Deck">
              <fleetDeck x="0" y="0" width="2400" height="600" fontSize="22" own="first" />
              <fleetMap src="map.json" x="0" y="0" width="2100" height="540" fontSize="18" />
            </page>
          </state>
        </panel>
        """;

    private const string Map = """
        { "places": [
            { "name": "Sol", "system": "Sol", "kind": "star", "parent": null, "x": 0, "y": 0, "r": 700000000, "aliases": ["Sol System"] },
            { "name": "Vega Gateway", "system": "Sol", "kind": "gateway", "parent": null, "x": -20000000000, "y": 0, "r": 0 },
            { "name": "ALP-L1 Quiet Station", "short": "ALP-L1", "system": "Sol", "kind": "station", "parent": null, "x": 9000000000, "y": 0, "r": 0, "aliases": ["ALP L1"] },
            { "name": "Rock Field", "system": "Sol", "kind": "cluster", "parent": null, "x": 90000000000, "y": 0, "r": 0 },
            { "name": "Alpha", "system": "Sol", "kind": "planet", "parent": null, "x": 10000000000, "y": 0, "r": 1000000 },
            { "name": "Beta", "system": "Sol", "kind": "planet", "parent": null, "x": 0, "y": 30000000000, "r": 1000000 },
            { "name": "Mona", "system": "Sol", "kind": "moon", "parent": "Alpha", "x": 10050000000, "y": 0, "r": 300000 },
            { "name": "Port One", "system": "Sol", "kind": "station", "parent": "Alpha", "x": 10000000000, "y": 1040000, "r": 0 },
            { "name": "Dig Site", "system": "Sol", "kind": "outpost", "parent": "Mona", "x": 10050100000, "y": 100000, "r": 0 },
            { "name": "Far Post", "system": "Sol", "kind": "station", "parent": "Beta", "x": 0, "y": 30010000000, "r": 0 },
            { "name": "Tau", "system": "Tau", "kind": "star", "parent": null, "x": 0, "y": 0, "r": 500000000 },
            { "name": "Tau Prime", "system": "Tau", "kind": "planet", "parent": null, "x": 5000000000, "y": 0, "r": 900000 }
          ],
          "belts": [{ "name": "Ring", "system": "Sol", "parent": "Mona", "inner": 400000, "outer": 600000 }] }
        """;

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            PanelTemplate Load(string xml)
            {
                var path = Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.xml");
                File.WriteAllText(path, xml);
                return PanelTemplate.Load(path);
            }
            void Rejects(string element, string reason)
            {
                try { Load($"""<panel id="bad"><state id="all" when="*" title="All"><page id="first" title="First">{element}</page></state></panel>"""); }
                catch (InvalidDataException) { return; }
                throw new InvalidOperationException(reason);
            }

            File.WriteAllText(Path.Combine(folder.FullName, "map.json"), Map);
            var template = Load(Panel);
            var main = template.States.Single().Pages[0].Elements;
            Require(main[0] is { Format: "SPEED {ship.speed|0} · {ship.masterMode}", Caps: true, Align: "right" } &&
                main[3] is { Type: "scale", Minimum: 0, Maximum: 1300, ZoneFrom: 1100, ZoneTo: 1300 } && main[5].Dash && main[6].Radius == 6 &&
                main[7] is { Style: "ellipse", Rotate: 90 } && main[10] is { Own: "exclude", Limit: 8, Page: "deck", Binding: "fleetlink.members" } &&
                main[9].Binding == "fleetlink.members", "The new attributes must parse, and fleet elements refresh with the fleet.");
            Require(template.States.Single().Pages[1].Elements[1].Source == Path.Combine(folder.FullName, "map.json"),
                "A fleet map reads its places from a file beside the template.");
            Require(main[1].When is { Binding: "quantum.state", Negated: false } shown && shown.Matches("travelling") && shown.Matches(" ALIGNING ") && !shown.Matches("IDLE") &&
                main[2].When is { Negated: true } hidden && !hidden.Matches("TRAVELLING") && hidden.Matches("IDLE"), "Conditions match a reading against their values.");
            Rejects("""<text value="x" when="TRAVELLING" />""", "A condition needs a reading and a value.");
            Rejects("""<text value="x" align="middle" />""", "An unknown alignment must be rejected.");
            Rejects("""<scale bind="ship.speed" min="10" max="10" />""", "A scale needs a range.");
            Rejects("""<fleetMap />""", "A fleet map needs a file.");
            Rejects("""<fleetMap src="../map.json" />""", "A fleet map file must sit beside the template.");
            Rejects("""<fleetDeck page="missing" />""", "A fleet deck may only open a page of its state.");
            Rejects("""<gauge style="ellipse" bind="player.hunger" />""", "Only shield faces have an ellipse style.");

            var paged = Load("""
                <panel id="paged"><state id="all" when="*" title="All">
                  <page id="first" title="First"><rule x="0" y="0" width="100" height="3" dash="true" arrow="true" animateMs="120" />
                    <pageButton page="second" view="all" label="ALL" /><fleetMap src="map.json" view="choice" /><fleetMap src="map.json" /></page>
                  <page id="second" title="Second" when="fleetlink.joined=YES"><text value="x" /></page>
                </state></panel>
                """).States.Single().Pages;
            Require(paged[0].When is null && paged[1].When is { Binding: "fleetlink.joined" } fleetOnly && fleetOnly.Matches("YES") && !fleetOnly.Matches("NO") &&
                paged[0].Elements is [{ Arrow: true, Dash: true, AnimateMs: 120 }, { View: "all", Page: "second" }, { View: "choice" }, { View: "track" }],
                "A page can have a condition, a dashed line an arrow, and buttons and maps a view.");
            try
            {
                Load("""<panel id="bad"><state id="all" when="*" title="All"><page id="first" title="First" when="fleetlink.joined=YES"><text value="x" /></page></state></panel>""");
                throw new InvalidOperationException("The page a state opens on must always be there.");
            }
            catch (InvalidDataException) { }

            Require(PointerScale.Ratio(650, 0, 1300) == 0.5 && PointerScale.Ratio(-5, 0, 10) == 0 && PointerScale.Ratio(50, 0, 10) == 1 &&
                PointerScale.Ratio(null, 0, 10) is null && PointerScale.Ratio(double.NaN, 0, 10) is null, "A pointer stays on its scale.");
            Require(MfdPanelWindow.JoinParts("A ·  · B · ") == "A · B" && MfdPanelWindow.JoinParts("A B") == "A B", "Empty parts of a text drop out with their separators.");

            VerifyDeck();
            VerifyMap();
        }
        finally { folder.Delete(true); }
        Console.WriteLine("PASS: text formats, conditions, scales, the fleet deck and the fleet map lay out as described.");
    }

    private static FleetMemberTelemetry Member(string name, string? hull, string? role = null, double health = 1, params string[] place) =>
        new(name, hull is null ? null : "ANVL_Paladin", null, null, health)
        {
            HullId = hull, Role = role, Locomotion = hull is null ? "on_foot" : "seated", Place = place.Length > 0 ? place : null,
        };

    private static void VerifyDeck()
    {
        FleetMemberTelemetry[] rows =
        [
            Member("Gunner", "a", "gunner"), Member("Viewer", "a", "pilot") with { Hull = 0.9, ShieldFaces = [1, 0.2, 0.3, 0.4] },
            Member("Lead", "b", "pilot") with { Hull = 0.4 }, Member("Hurt", "b", "gunner", 0.3), Member("Down", "b") with { Status = "downed" },
            Member("Solo", "c", "pilot"), Member("Walker", null), Member("Floater", null) with { Locomotion = "eva" }, Member("Casualty", null, null, 0),
        ];
        var deck = FleetDeckModel.Build(rows, "viewer", "first");
        Require(deck.Hulls.Select(hull => hull.Id).SequenceEqual(["a", "b", "c"]) && deck.Hulls[0].Own && deck.Me?.Name == "Viewer" &&
            deck.Hulls[0].Crew[0].Name == "Viewer" && deck.Hulls[1].Trouble == 5, "The viewer's hull comes first, pilots lead their crew, and trouble is counted.");
        // The game sends faces front, back, left, right. The feed sends them clockwise from the front.
        Require(deck.Hulls[0].Faces.SequenceEqual([1f, 0.3f, 0.4f, 0.2f]), "Shield faces are turned back into the game's order for the arcs.");
        Require(deck.OffShip.Select(member => member.Name).SequenceEqual(["Casualty", "Floater", "Walker"]), "Off ship, the down come first.");
        var short_ = Member("Short", "d", "gunner") with { Oxygen = 0.31, Thirst = 0.1, Hunger = 0.29, Radiation = 0.2, SeatMode = "turret" };
        var pressed = new DeckHull("d",
        [
            Member("Flyer", "d", "pilot") with
            {
                Hydrogen = 0.5, QuantumFuel = 0.1, SeatMode = "quantum",
                Warnings = new Dictionary<string, string> { ["cool"] = "minor", ["shld"] = "major", ["misl"] = "minor", ["odd"] = "major" },
            },
            short_,
        ], false);
        Require(FleetDeckModel.Needs(short_).SequenceEqual([("H2O 10", true), ("O2 31", false), ("FOOD 29", false), ("RAD", false)]) &&
            FleetDeckModel.Needs(Member("Fed", "d") with { Oxygen = 0.4, Thirst = 0.3, Hunger = 1, Radiation = 0 }).Count == 0 && FleetDeckModel.Needs(Member("Unread", "d")).Count == 0,
            "Shortages of food, water and air use the Live board's levels, worst first, and unread ones are left out.");
        var here = Member("Here", "d") with { Shard = "use1b-010", WrongShard = false };
        var there = Member("There", "d") with { Shard = "euw1a-020", WrongShard = false };
        Require(FleetDeckModel.OffShard(there with { WrongShard = true }, here) && !FleetDeckModel.OffShard(here, here with { WrongShard = true }) &&
            FleetDeckModel.OffShard(there, here) && !FleetDeckModel.OffShard(here, here) && !FleetDeckModel.OffShard(there, null) &&
            !FleetDeckModel.OffShard(Member("Unread", "d"), here) && !FleetDeckModel.OffShard(here with { }, here with { }),
            "Someone is off shard when the service says so, or when the fleet is evenly split and they are not with the viewer.");
        Require(FleetDeckModel.SeatUse(short_) == "TURRET" && FleetDeckModel.SeatUse(pressed.Crew[0]) == "QT NAV" && FleetDeckModel.SeatUse(Member("Idle", "d")) is null &&
            FleetDeckModel.SeatUse(Member("Odd", "d") with { SeatMode = "flight" }) is null, "Seat use reads in the Live board's words, and plain flight is not named.");
        Require(pressed is { Hydrogen: 0.5, QuantumFuel: 0.1, Trouble: 4 } && pressed.Alerts.SequenceEqual([("misl", false), ("shld", true), ("cool", false)]) &&
            new DeckHull("e", [Member("Calm", "e", "pilot")], false) is { Hydrogen: null, Alerts.Count: 0, Trouble: 0 },
            "A hull reads its fuel and its lit warning lights, missiles and hits first, and both add to its trouble.");
        Require(FleetDeckModel.Build(rows, "viewer", "exclude").Hulls.Select(hull => hull.Id).SequenceEqual(["b", "c"]) &&
            FleetDeckModel.Build(rows, null).Hulls[0].Id == "b", "The viewer's hull can be left out, and without a viewer the most troubled hull leads.");
        Require(FleetDeckModel.Limit(8, 8) == (8, 0) && FleetDeckModel.Limit(9, 8) == (7, 2) && FleetDeckModel.Limit(40, 0) == (40, 0),
            "Past the limit one tile stands for the rest.");
        var few = FleetDeckModel.Grid(3, 860, 378, 58, 320);
        var many = FleetDeckModel.Grid(34, 2118, 474, 64, 410);
        Require(few is { Columns: 3, Rows: 1 } && few.Ring > 250 && many is { Rows: 2, Columns: 17 } && many.Ring > 100,
            "Rings wrap onto more rows when that keeps them larger.");
    }

    private static void VerifyMap()
    {
        var data = MapData.Parse(Map);
        Require(data.System("Sol System") == "Sol" && data.System("SolSolarSystem") == "Sol" && data.System("Sol Gateway") is null && data.System("Vega") is null &&
            data.Find("Sol", "alp l1")?.Label == "ALP-L1" && data.Find("Sol", "DigSite")?.Name == "Dig Site" && data.Find("Sol", "Sol System") is null,
            "The game's own names for a system and a place are understood, and a jump point is not taken for the system it leads to.");
        Require(data.Places.Count == 12 && data.Systems.SequenceEqual(["Sol", "Tau"]) && data.Belts.Count == 1 && data.System("sol") == "Sol" && data.Find("Sol", "dig site")?.Parent == "Mona" &&
            data.Find("Sol", "Sol") is null && data.Line(data.Find("Sol", "Dig Site")!).Select(place => place.Name).SequenceEqual(["Alpha", "Mona", "Dig Site"]),
            "Places are found by name within their system, and know what they are on.");
        Require(MapData.Parse("{}").Places.Count == 0 && MapData.Parse("""{"places":[{"name":7},{"name":"A","system":"S","x":"far"}]}""").Places is [{ X: 0 }],
            "A map file with gaps is read for what it has.");

        FleetMemberTelemetry[] rows =
        [
            Member("Viewer", "a", "pilot", 1, "Sol", "Alpha", "Mona", "Dig Site"), Member("Crew", "a", "gunner", 1, "Sol", "Alpha", "Mona", "Dig Site"),
            Member("Orbit", "b", "pilot", 1, "Sol", "Alpha", "Mona"), Member("Docked", "c", "pilot", 1, "Sol", "Alpha", "Port One"),
            Member("Away", "d", "pilot", 1, "Sol", "Beta", "Far Post"), Member("Adrift", "e", "pilot", 1, "Sol"), Member("Elsewhere", "f", "pilot", 1, "Pyro", "Ruin"),
            Member("Silent", null),
            Member("Jumper", "g", "pilot", 1, "Sol") with { Jump = new FleetMemberJump("travelling", "Far Post", "Mona") { RemainingMetres = 25, TotalMetres = 100 } },
        ];
        var map = FleetMapModel.Build(data, rows, "Viewer");
        Require(map.Plates.Select(plate => plate.Title).SequenceEqual(["Sol", "Alpha", "Mona"]) && map.MyPlace == "Dig Site",
            "The plates follow the viewer from the system to the body they are on.");
        var system = map.Plates[0];
        Require(system.Marks.Single(mark => mark.Name == "Alpha") is { Enlarged: true, People.Count: 0 } &&
            system.Marks.Single(mark => mark.Name == "Beta") is { People: [{ Name: "Away" }], Detail: "Far Post" } &&
            system.Transits is [{ Destination: "Far Post", Progress: 0.75, People: [{ Name: "Jumper" }] }],
            "The system plate leaves the enlarged planet to the next plate, and draws a jump between planets.");
        var planet = map.Plates[1];
        Require(planet.Marks.Single(mark => mark.Name == "Mona") is { Enlarged: true, People.Count: 0 } &&
            planet.Marks.Single(mark => mark.Name == "Alpha") is { X: 0, Y: 0, People: [{ Name: "Docked" }], Detail: "Port One" },
            "A station hugging its planet is listed at the planet, and named beside it.");
        var body = map.Plates[2];
        Require(body.Marks.Single(mark => mark.Name == "Dig Site").People.Select(member => member.Name).SequenceEqual(["Viewer", "Crew"]) &&
            body.Marks.Single(mark => mark.Name == "Mona").People is [{ Name: "Orbit" }] && body.Belts.Count == 1,
            "The body plate lists who is at each place on it, and who is only known to be there.");
        Require(map.Unknown.Select(item => (item.Member.Name, item.Note)).SequenceEqual(
            [("Adrift", "OPEN SPACE"), ("Elsewhere", "PYRO / RUIN"), ("Silent", "NO POSITION")]), "People the plates cannot place are listed with why.");
        Require(map.Plates.SelectMany(plate => plate.Marks).SelectMany(mark => mark.People).Concat(map.Plates.SelectMany(plate => plate.Transits).SelectMany(jump => jump.People))
            .Concat(map.Unknown.Select(item => item.Member)).Count() == rows.Length, "Everyone appears exactly once.");

        var elsewhere = FleetMapModel.Build(data, rows, "Nobody");
        Require(elsewhere.Plates.Count == 3 && elsewhere.Me is null, "Without a viewer the plates follow the busiest place.");
        Require(FleetMapModel.Build(data, [Member("Lone", "a", "pilot", 1, "Sol", "Beta")], "Lone").Plates.Select(plate => plate.Title).SequenceEqual(["Sol", "Beta", "Beta"]),
            "At a planet the last plate is the planet itself.");

        // The viewer's own reading of where they are, with and without a fleet.
        var own = Member("Viewer", "own", "pilot", 1, "Sol", "Beta", "Far Post") with { Jump = new FleetMemberJump("aligning", "Mona", "Far Post") };
        var named = FleetMapModel.Build(data, [Member("Viewer", "a", "pilot", 1, "Sol System", "Sol", "Alpha", "Mona")], "Viewer");
        Require(named.Plates.Select(plate => plate.Title).SequenceEqual(["Sol", "Alpha", "Mona"]) && named.Unknown.Count == 0,
            "A path that starts with the game's name for the system and its star is followed all the same.");
        var round = named.Plates[0].Marks;
        Require(round.Single(mark => mark.Name == "Vega Gateway") is { Named: true, Optional: false } &&
            round.Single(mark => mark.Kind == "station") is { Named: false, Optional: true, Label: "ALP-L1" } && round.All(mark => mark.Name != "Rock Field"),
            "The system plate carries jump points and stations as well as planets, and leaves out a cluster beyond them.");
        var alone = FleetMapModel.Build(data, FleetMapModel.WithViewer([], own), "Viewer");
        Require(alone.Plates.Select(plate => plate.Title).SequenceEqual(["Sol", "Beta", "Beta"]) && alone is { MyPlace: "Far Post", Unknown.Count: 0 } &&
            ReferenceEquals(alone.Me, own), "With no fleet the map follows the viewer alone.");
        var joined = FleetMapModel.WithViewer(rows, own);
        Require(joined.Count == rows.Length && joined[0] is { HullId: "a", Place: [.., "Far Post"], Jump.State: "aligning" } && joined.Skip(1).SequenceEqual(rows.Skip(1)) &&
            FleetMapModel.WithViewer(rows, own with { Place = null })[0].Place is [.., "Dig Site"] && FleetMapModel.WithViewer(rows, null) == (object)rows,
            "In a fleet the viewer's own place and jump replace the fleet's, and without a place of their own the fleet's row stands.");
        Require(FleetMapModel.WithViewer(rows, own with { Name = "Solo" }) is [{ Name: "Solo" }, { Name: "Viewer" }, ..],
            "A viewer the fleet has no row for is added to it.");
        var nowhere = FleetMapModel.Build(data, FleetMapModel.WithViewer([], Member("YOU", null)), "YOU");
        Require(nowhere is { Lead: true, Plates: [{ Title: "Sol", Caption: "SYSTEM", Level: 0, Chained: false }, { Title: "Alpha", Level: 1 }, { Title: "Beta", Level: 1 }] } &&
            nowhere.Unknown is [({ Name: "YOU" }, "NO POSITION")] &&
            FleetMapModel.Build(data, [], null) is { Plates: [{ Title: "Sol" }, ..], Unknown.Count: 0 } &&
            FleetMapModel.Build(data, [], null, "nowhere").Plates[0].Title == "Sol" && FleetMapModel.Build(data, [], null, "tau").Plates is [{ Title: "Tau" }, { Title: "Tau Prime" }],
            "Before the game gives a place the system shows with its planets beside it: the last system shown, or the first in the file.");

        var bound = FleetMapModel.Build(data, [Member("Viewer", "a", "pilot", 1, "Sol") with { Jump = new FleetMemberJump("travelling", "Far Post", "Mona") }], "Viewer");
        Require(bound is { Lead: true, Bound: "Beta", Plates: [{ Transits.Count: 1 }, ..] } && map.Bound is null && nowhere.Bound is null,
            "Between planets the system leads, and the map knows which planet the viewer is bound for.");

        // The other views: one system whatever the viewer is doing, and every system side by side.
        Require(map.Plates.All(plate => plate.Chained) && map.Plates.Select(plate => plate.Level).SequenceEqual([0, 1, 2]) && !map.Lead,
            "Following the viewer, each plate enlarges a place on the one before.");
        var whole = FleetMapModel.Build(data, rows, "Viewer", null, "Sol");
        Require(whole is { Lead: true, Plates: [{ Title: "Sol" }, { Title: "Alpha" }, { Title: "Beta" }] } && whole.Plates.All(plate => !plate.Chained) &&
            whole.Plates.SelectMany(plate => plate.Marks).All(mark => !mark.Enlarged) &&
            whole.Plates[0].Marks.Single(mark => mark.Name == "Alpha").People.Count == 4 &&
            whole.Plates[1].Marks.Single(mark => mark.Name == "Mona").People.Count == 3 &&
            whole.Plates[2].Marks.Single(mark => mark.Name == "Far Post").People is [{ Name: "Away" }],
            "One system's view lists people at their planet on the system plate, and marks where they are on the planet's own.");
        var other = FleetMapModel.Build(data, rows, "Viewer", null, "Tau");
        Require(other.Plates is [{ Title: "Tau" }, { Title: "Tau Prime" }] && other.Unknown.Any(item => item is ({ Name: "Viewer" }, "SOL / ALPHA / MONA / DIG SITE")),
            "Looking at another system, people elsewhere are listed with where they are.");
        var every = FleetMapModel.Build(data, rows, "Viewer", null, "all");
        Require(every is { Lead: false, Plates: [{ Title: "Sol", Level: 0, Chained: false }, { Title: "Tau", Level: 0 }] } &&
            every.Plates[0].Transits.Count == 1 && every.Plates[0].Marks.Single(mark => mark.Name == "Beta").People is [{ Name: "Away" }] &&
            every.Unknown.Count == 3 && FleetMapModel.Build(data, rows, "Viewer", null, "nowhere").Plates.Count == 3,
            "Every system shows side by side, and a view the map does not know follows the viewer.");

        Require(FleetMapModel.Stack([(10, 40), (20, 40), (300, 40)], 0, 400, 8).SequenceEqual([10d, 58, 300]) &&
            FleetMapModel.Stack([(350, 40), (360, 40)], 0, 400, 8).SequenceEqual([312d, 360]) &&
            FleetMapModel.Stack([(0, 300), (0, 300)], 0, 400, 8) is [0, 100], "Tags keep their order, do not overlap, and stay in their column while they can.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
