using System.Xml.Linq;
using FleetLink.Core.Wire;
using StarCitizenMobiGlass.App;

namespace StarCitizenMobiGlass.TelemetryHarness;

// Readings built up over several frames (wallet movement, jump progress), the seat's use, the
// contract timer, and ship art from the user's own folder.
internal static class SessionReadingsCheck
{
    public static void Run()
    {
        Require(TelemetrySnapshot.Auec(1234) == "1,234" && TelemetrySnapshot.Auec(52_300) == "52.3k" &&
            TelemetrySnapshot.Auec(480_000) == "480k" && TelemetrySnapshot.Auec(5_389_581) == "5.39M" &&
            TelemetrySnapshot.Auec(250_000_000) == "250M" && TelemetrySnapshot.Auec(3_200_000_000) == "3.20B" &&
            TelemetrySnapshot.Auec(-52_300) == "−52.3k", "aUEC amounts shorten to k, M and B.");
        Require(TelemetrySnapshot.RateText(40_000, TimeSpan.FromMinutes(4)) == "—/h" &&
            TelemetrySnapshot.RateText(24_000, TimeSpan.FromMinutes(30)) == "+48.0k/h" &&
            TelemetrySnapshot.RateText(-6_000, TimeSpan.FromHours(2)) == "−3,000/h", "The hourly rate waits five minutes, then shows net per hour.");
        Require(TelemetrySnapshot.TimeLeftText(3_900_000, 0) == "1h 05m LEFT" && TelemetrySnapshot.TimeLeftText(750_000, 0) == "12m LEFT" &&
            TelemetrySnapshot.TimeLeftText(45_000, 0) == "45s LEFT" && TelemetrySnapshot.TimeLeftText(0, 9_000) == "0s LEFT",
            "Contract time left reads in hours, minutes or seconds.");

        TelemetryStreamResponse Frame(long balance, QuantumTravelState state, double? remaining = null, ActorOperatorMode? mode = null)
        {
            var actor = new ActorState
            {
                UecBalance = balance,
                Location = new ActorLocation { Hierarchy = { new LocationName { DisplayName = "Stanton" }, new LocationName { DisplayName = "Yela" } } },
                TrackedContract = new ActorContract { Revision = 1, Details = new ContractDetails { Title = "Haul", ObjectivesTotal = 2 } },
            };
            if (mode is { } use) actor.OperatorMode = use;
            var quantum = new VehicleQuantumTravel { State = state, Destination = new LocationName { DisplayName = "Everus Harbor" } };
            if (remaining is double metres) quantum.RemainingDistanceM = metres;
            return new TelemetryStreamResponse
            {
                Actor = new ActorFrame { State = actor },
                Vehicle = new VehicleFrame { State = new VehicleState { ClassName = "RSI_Polaris", QuantumTravel = quantum } },
            };
        }

        var first = TelemetrySnapshot.From(Frame(100_000, QuantumTravelState.Idle));
        Require(first.GetValue("wallet.balance") == "100k" && first.GetValue("wallet.earned") == "+0" && first.GetValue("wallet.spent") == "−0" &&
            first.GetValue("wallet.rate") == "—/h", "The first balance seen opens the wallet with nothing earned or spent.");
        Require(first.GetValue("quantum.start") == "—" && first.VitalPercent("quantum.progress") is null && first.GetValue("contract.timeLeft") == "" &&
            first.GetValue("player.operatorMode") == "", "An idle drive has no start or progress, and unset readings stay blank.");

        var aligning = TelemetrySnapshot.From(Frame(130_000, QuantumTravelState.Aligning, mode: ActorOperatorMode.QuantumNavigation), first);
        Require(aligning.GetValue("wallet.earned") == "+30.0k" && aligning.GetValue("quantum.start") == "Yela" &&
            aligning.GetValue("player.operatorMode") == "QT NAV", "Aligning notes where the jump began, and income counts as earned.");

        var away = TelemetrySnapshot.From(Frame(118_000, QuantumTravelState.Traveling, 40e9, ActorOperatorMode.Flight), aligning);
        var half = TelemetrySnapshot.From(Frame(118_000, QuantumTravelState.Traveling, 10e9), away);
        Require(away.VitalPercent("quantum.progress") == 0 && half.VitalPercent("quantum.progress") == 75 && half.GetValue("quantum.progress") == "75%" &&
            half.GetValue("quantum.start") == "Yela", "Jump progress is the share of the longest distance seen that is now behind the ship.");
        Require(half.GetValue("wallet.spent") == "−12.0k" && half.GetValue("wallet.earned") == "+30.0k" && half.GetValue("wallet.balance") == "118k" &&
            away.GetValue("player.operatorMode") == "", "Spending counts as spent, and plain flying names no seat use.");

        Require(half.AsMember("Viewer") is { Name: "Viewer", Place: [.., "Yela"], Jump: { State: "travelling", Start: "Yela", Progress: 0.75 } } &&
            first.AsMember("YOU") is { Name: "YOU", Jump: null }, "The viewer's own row for a map carries their place and their jump.");
        var arrived = TelemetrySnapshot.From(Frame(118_000, QuantumTravelState.Cooldown), half);
        Require(arrived.VitalPercent("quantum.progress") is null && arrived.GetValue("quantum.start") == "—", "Arriving clears the jump.");
        var onFoot = TelemetrySnapshot.From(new TelemetryStreamResponse { Actor = new ActorFrame { Vitals = new ActorVitals() } }, half);
        Require(onFoot.GetValue("wallet.balance") == "118k", "A frame without the actor's state keeps the last balance.");

        var timed = Frame(1, QuantumTravelState.Idle);
        timed.Actor.State.TrackedContract.Details.EndsAtUnixMs = DateTimeOffset.UtcNow.AddMinutes(30.5).ToUnixTimeMilliseconds();
        Require(TelemetrySnapshot.From(timed).GetValue("contract.timeLeft") == "30m LEFT", "A contract with an end time shows the time left.");

        // Ship art: the user's folder adds hulls and overrides what it states, and unknown variants use their base hull.
        var folder = Path.Combine(Path.GetTempPath(), $"mobiglass-ships-{Guid.NewGuid():N}");
        string stock = Path.Combine(folder, "stock"), user = Path.Combine(folder, "user");
        Directory.CreateDirectory(stock);
        Directory.CreateDirectory(user);
        try
        {
            File.WriteAllText(Path.Combine(stock, "ships.json"),
                """{"RSI_Polaris":{"name":"Polaris","image":"rsi_polaris.png","shieldType":"quadrant"},"GRIN_PTV":{"name":"PTV","kind":"ground"}}""");
            File.WriteAllText(Path.Combine(user, "ships.json"),
                """{"rsi_polaris":{"name":"RSI Polaris"},"RSI_Perseus":{"name":"Perseus","image":"rsi_perseus.png"},"GRIN_PTV":{"name":"Buggy","image":"grin_ptv.png"},"bad":{"name":"Bad","image":"..\\x.png"}}""");
            var ships = ShipCatalog.Load(stock, user);
            Require(ships.Count == 3 && ships["RSI_PERSEUS"] is { Name: "Perseus" } perseus && perseus.ImagePath == Path.Combine(user, "rsi_perseus.png"),
                "The user's folder adds hulls, with art read from that folder, and a bad entry is skipped.");
            Require(ships["RSI_Polaris"] is { Name: "RSI Polaris", ResolvedShieldLayout: "quadrant" } polaris &&
                polaris.ImagePath == Path.Combine(stock, "rsi_polaris.png"), "A user entry overrides what it states and keeps the rest.");
            Require(ships["GRIN_PTV"] is { Name: "Buggy", Kind: "ground" } buggy && buggy.ImagePath == Path.Combine(user, "grin_ptv.png"),
                "User art replaces missing stock art without losing the hull's kind.");
            Require(ShipCatalog.Load(stock, Path.Combine(folder, "missing")).Count == 2, "A missing user folder changes nothing.");
        }
        finally { Directory.Delete(folder, recursive: true); }

        var stockHull = ShipCatalog.Ships.Keys.First(key => key.Count(c => c == '_') >= 1 && ShipCatalog.Find(key + "_PU_AI_Variant") is not null);
        Require(ReferenceEquals(ShipCatalog.Find(stockHull + "_PU_AI_Variant"), ShipCatalog.Find(stockHull)), "An unknown variant is drawn as its base hull.");
        Require(ShipCatalog.Find("RSI") is null && ShipCatalog.Find("unknown") is null && ShipCatalog.Find("ZZZZ_Nothing_Here") is null,
            "A maker code alone, or a hull the catalogue has never met, matches nothing.");

        var template = Path.Combine(Path.GetTempPath(), $"mobiglass-outline-{Guid.NewGuid():N}.xml");
        try
        {
            XElement Panel(string type, string style) => new("panel", new XAttribute("id", "t"), new XAttribute("name", "T"),
                new XElement("state", new XAttribute("id", "ship"), new XAttribute("when", "ship"), new XAttribute("title", "S"),
                    new XElement("page", new XAttribute("id", "p"), new XAttribute("title", "P"),
                        new XElement(type, new XAttribute("style", style), new XAttribute("x", 0), new XAttribute("y", 0),
                            new XAttribute("width", 100), new XAttribute("height", 100)))));
            Panel("shipTopView", "outline").Save(template);
            Require(PanelTemplate.Load(template).States[0].Pages[0].Elements.Single() is { Type: "shipTopView", Style: "outline" },
                "A ship view can ask for an outline when the hull has no art.");
            Panel("shieldRing", "outline").Save(template);
            try
            {
                PanelTemplate.Load(template);
                throw new InvalidOperationException("Only a ship view takes the outline style.");
            }
            catch (InvalidDataException) { }
        }
        finally { File.Delete(template); }

        Console.WriteLine("PASS: wallet, jump progress, seat use and contract timer read correctly, and user ship art extends the catalogue.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
