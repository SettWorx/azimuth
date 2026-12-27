using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FleetLink.Contracts;
using FleetLink.Core.Wire;
using StarCitizenMobiGlass.App;
using Lamp = FleetLink.Core.Wire.VehicleAnnunciator.Types.AnnunciatorState;

namespace StarCitizenMobiGlass.TelemetryHarness;

// --render <template.xml> <out.png> [scene] [fleet] [page] [own ship class]
// Draws one page of a layout to a PNG at its design size, with made-up telemetry and a made-up fleet,
// so a layout can be looked at without the game or a paired fleet.
// Scenes: flight, damaged, quantum, spool, foot, eva. Fleets: none, squad, wing, large.
internal static class PageRender
{
    private static string OwnClass = "RSI_Polaris";

    public static void Run(string[] args)
    {
        if (args.Length < 3) throw new ArgumentException("Usage: --render <template.xml> <out.png> [scene] [fleet] [page]");
        string template = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
        string scene = args.Length > 3 ? args[3] : "flight", fleet = args.Length > 4 ? args[4] : "squad";
        string? page = args.Length > 5 ? args[5] : null;
        if (args.Length > 6) OwnClass = args[6];
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { Render(template, output, scene, fleet, page); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new InvalidOperationException($"Could not render {template}.", failure);
        Console.WriteLine($"Rendered {scene}/{fleet}{(page is null ? "" : "/" + page)} to {output}");
    }

    private static void Render(string templatePath, string output, string scene, string fleetSize, string? page)
    {
        var template = PanelTemplate.Load(templatePath);
        // Two frames, so readings that build up over time (wallet movement, jump progress) have something to show.
        var earlier = Scene(scene);
        earlier.Actor.State.UecBalance -= 48_500;
        if (earlier.Vehicle?.State?.QuantumTravel is { State: QuantumTravelState.Traveling } jump) jump.RemainingDistanceM = 41.6e9;
        var spend = Scene(scene);
        spend.Actor.State.UecBalance += 12_000;
        var snapshot = TelemetrySnapshot.From(Scene(scene), TelemetrySnapshot.From(spend, TelemetrySnapshot.From(earlier)));
        var context = snapshot.ViewState == "ship" ? $"ship/{snapshot.ShipClass.ToUpperInvariant()}" : snapshot.ViewState;
        var display = new DisplayInfo("render", "", "Landscape", Visibility.Hidden, -template.DesignWidth, 0, template.DesignWidth, template.DesignHeight, false);
        var window = new MfdPanelWindow(template, display, 0, true, page is null ? null : new() { [context] = page });
        window.AcknowledgeOrder = (_, _) => Task.CompletedTask;
        var view = (Viewbox)window.Content;
        window.Content = null;
        if (Fleet(fleetSize, scene) is { } fleet) window.SetFleetPanel([fleet], null, fleet);
        window.ApplySnapshot(snapshot);
        // EDGE_RENDER_VIEW picks the map view, as the page's own key would by being pressed again.
        if (Environment.GetEnvironmentVariable("EDGE_RENDER_VIEW") is { Length: > 0 } mapView) window.ShowView(mapView);

        var size = new System.Windows.Size(template.DesignWidth, template.DesignHeight);
        void Layout()
        {
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
        }
        Layout();
        // Let bars and the page fade settle before the picture is taken.
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        Layout();

        var bitmap = new RenderTargetBitmap(template.DesignWidth, template.DesignHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        using var file = File.Create(output);
        encoder.Save(file);
    }

    private const string Viewer = "Shingly";
    // Where the made-up viewer is. EDGE_RENDER_PLACE puts them elsewhere, as the game would name it: "Nyx System/Nyx/Nyx I".
    private static readonly string[] Yela = Environment.GetEnvironmentVariable("EDGE_RENDER_PLACE") is { Length: > 0 } place
        ? place.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) : ["Stanton", "Crusader", "Yela"];

    private static TelemetryStreamResponse Scene(string scene)
    {
        bool damaged = scene == "damaged", eva = scene == "eva", foot = scene == "foot" || eva;
        bool quantum = scene == "quantum", spool = scene == "spool";
        if (!foot && !damaged && !quantum && !spool && scene != "flight")
            throw new ArgumentException($"Unknown scene '{scene}'. Use flight, damaged, quantum, spool, foot or eva.");

        var actor = new ActorFrame
        {
            State = new ActorState
            {
                Locomotion = eva ? ActorLocomotionState.Eva : foot ? ActorLocomotionState.OnFoot : ActorLocomotionState.Seated,
                CrewRole = foot ? ActorCrewRole.Unspecified : ActorCrewRole.Pilot,
                SeatName = foot ? "" : "Pilot Seat", PlayerName = Viewer, CrimeStat = damaged ? 2u : 0u, UecBalance = 5_389_581,
                OperatorMode = damaged ? ActorOperatorMode.Combat : ActorOperatorMode.Flight,
                Location = new ActorLocation
                {
                    Hierarchy = { Yela.Select(name => new LocationName { DisplayName = name }) },
                    Jurisdiction = new LocationName { DisplayName = "Crusader Security" },
                },
                TrackedContract = new ActorContract
                {
                    Revision = 1,
                    Details = new ContractDetails
                    {
                        ContractId = "c1", Title = "Medical pickup at Benson", GiverName = "Crusader Security",
                        CurrentObjective = new ContractObjective { Text = "Bring the casualty to the landing pad" }, ObjectivesCompleted = 2, ObjectivesTotal = 4,
                        EndsAtUnixMs = DateTimeOffset.UtcNow.AddMinutes(12.5).ToUnixTimeMilliseconds(),
                    },
                },
            },
            Vitals = new ActorVitals
            {
                Health = new Gauge { Current = damaged ? 41 : 88, Max = 100 },
                Oxygen = new Gauge { Current = eva ? 34 : 96, Max = 100 },
                Hunger = new Gauge { Current = 64, Max = 100 },
                Thirst = new Gauge { Current = foot ? 18 : 24, Max = 100 },
                BodyTemperature = new Gauge { Current = 36.4f, Max = 100 },
                HeartRate = eva ? 124 : 104, Pressure = foot ? 0 : 1, Gravity = eva ? 0 : foot ? 0.12f : 1, IntoxicationLevel = 0,
            },
            Environment = new ActorEnvironment { ExternalTemperature = foot ? -148 : 21, AmbientRadiationRate = 0, BreathableAtmosphere = !foot },
        };
        var frame = new TelemetryStreamResponse { Actor = actor };
        if (foot)
        {
            if (!eva) actor.State.Location.Hierarchy.Add(new LocationName { DisplayName = "Benson Mining Outpost" });
            return frame;
        }

        var shields = new VehicleShields { Level = damaged ? 0.22f : 0.71f };
        // Wire order is front, back, left, right.
        shields.Faces.Add(damaged ? [0.12f, 0.03f, 0.18f, 0.55f] : new[] { 1.0f, 0.88f, 0.31f, 0.64f });
        var vehicle = new VehicleState
        {
            Name = OwnClass + "_930568944773", ClassName = OwnClass, Manufacturer = OwnClass == "RSI_Polaris" ? "Roberts Space Industries" : "",
            Type = VehicleType.Spaceship, LightsEnabled = true, Health = damaged ? 0.27f : 0.94f,
            Doors = new VehicleDoorState { OpenState = VehicleDoorState.Types.DoorOpenState.Closed, LockState = VehicleDoorState.Types.DoorLockState.Locked },
            Annunciators = new VehicleAnnunciator
            {
                Pwr = Lamp.Nominal, Wpn = Lamp.Nominal, Thr = damaged ? Lamp.MinorOn : Lamp.Nominal, Shld = damaged ? Lamp.MinorOn : Lamp.Nominal, Cool = Lamp.Nominal,
                Qdrv = Lamp.Nominal, Radr = damaged ? Lamp.MinorOn : Lamp.Off, Prox = Lamp.Off, Hit = damaged ? Lamp.MajorFlashing : Lamp.Off, Misl = damaged ? Lamp.MajorOn : Lamp.Off,
            },
            Power = new VehiclePowerState
            {
                Powerplants = true, Engines = true, Weapons = true, Coolers = true, LifeSupport = true, GravityGenerators = true,
                Sensors = true, ShieldGenerators = true, ShieldEmitters = true,
            },
            Shields = shields,
            MasterMode = new VehicleMasterModeState { Mode = quantum || spool ? VehicleMasterMode.Navigation : VehicleMasterMode.Scm },
            Flight = new VehicleFlight
            {
                State = new VehicleFlightState { IsLanded = false, Gear = VehicleComponentDeploymentState.Retracted, Vtol = VehicleComponentDeploymentState.Retracted },
                Settings = new VehicleFlightSettings
                {
                    IfcsCoupled = new Availability { Enabled = true, Active = true }, IfcsEsp = new Availability { Enabled = true, Active = true },
                    IfcsGSafe = new Availability { Enabled = true, Active = !damaged }, IfcsCruiseMode = new Availability { Enabled = true, Active = quantum },
                    IfcsSpeedLimiter = new Availability { Enabled = true, Active = false },
                },
                Instruments = new VehicleFlightInstruments
                {
                    Speed = quantum ? 61_200_000 : 218, HydrogenFuel = 0.78f, QuantumFuel = damaged ? 0.12f : 0.57f,
                    GMeter = new Gauge { Current = 2.1f, Max = 4.2f }, Boost = new VehicleThrusterBoost { Reserves = 0.92f, Engaged = false },
                    Altitude = 3910, RadarAltitude = 1280, VerticalSpeedIndicator = -4, AtmosphericDensity = 0.02f, Heading = 48,
                },
            },
            QuantumTravel = quantum
                ? new VehicleQuantumTravel
                {
                    State = QuantumTravelState.Traveling, Destination = new LocationName { DisplayName = "Everus Harbor" },
                    EtaSeconds = 130, RemainingDistanceM = 18.2e9,
                }
                : spool
                    ? new VehicleQuantumTravel
                    {
                        State = QuantumTravelState.Aligning, SpoolRatio = 0.62f, CalibrationRatio = 0.4f,
                        Destination = new LocationName { DisplayName = "Everus Harbor" },
                    }
                    : new VehicleQuantumTravel { State = QuantumTravelState.Idle },
        };
        frame.Vehicle = new VehicleFrame { State = vehicle };
        frame.Weapons = new WeaponsFrame
        {
            PresetName = "Guns",
            Countermeasures =
            {
                new Countermeasures { Type = Countermeasures.Types.CountermeasureType.Decoy, Amount = 42 },
                new Countermeasures { Type = Countermeasures.Types.CountermeasureType.Noise, Amount = 12 },
            },
        };
        for (int index = 0; index < 6; index++)
            frame.Weapons.Weapons.Add(new WeaponState { Name = $"Gun {index + 1}", IsPowered = true, ReadyToFire = index < 5 });
        return frame;
    }

    private static readonly string[] Hulls =
    [
        "ANVL_Paladin", "RSI_Perseus", "DRAK_Cutlass_Red", "RSI_Constellation_Andromeda", "AEGS_Gladius", "ANVL_Asgard", "DRAK_Ironclad_Assault",
        "MISC_Starfarer", "ANVL_Hornet_F7CM_Mk2", "DRAK_Vulture", "AEGS_Avenger_Titan", "ANVL_Terrapin_Medic", "RSI_Salvation",
        "ANVL_Liberator", "DRAK_Clipper", "MISC_Prospector", "ARGO_MOLE", "CNOU_Mustang_Alpha", "VNCL_Cleaver", "AEGS_Reclaimer",
    ];

    private static readonly string[] Names =
    [
        "TeeJays", "Silk", "Frobag", "Badger", "Kwtsh", "Marlow", "Odette", "Vance", "Juno", "Pike", "Rhea", "Castor", "Ilya", "Brandt",
        "Nix", "Sable", "Tamsin", "Quill", "Hollis", "Wren", "Dax", "Mirren", "Orla", "Fenn", "Garrick", "Lysa", "Corin", "Tov",
    ];

    private static readonly string[][] Places =
    [
        ["Stanton", "Crusader", "Yela"], ["Stanton", "Crusader", "Yela", "Benson Mining Outpost"], ["Stanton", "Crusader", "Daymar"],
        ["Stanton", "Crusader", "Cellin"], ["Stanton", "Crusader", "Seraphim Station"], ["Stanton", "ArcCorp", "Area18"],
        ["Stanton", "Hurston", "Everus Harbor"], ["Stanton", "microTech", "Port Tressler"], ["Stanton"],
    ];

    // The viewer flies the first hull with two others aboard. The other hulls follow, with a few people off ship.
    private static DiscoverableFleet? Fleet(string size, string scene)
    {
        int hulls = size switch
        {
            "none" => 0, "squad" => 4, "wing" or "split" => 9, "large" => 34,
            _ => throw new ArgumentException($"Unknown fleet '{size}'. Use none, squad, wing, split or large."),
        };
        if (hulls == 0) return null;
        bool viewerAboard = scene is not ("foot" or "eva");
        var rows = new List<FleetMemberTelemetry>();
        int named = 0;
        string Name() => named < Names.Length ? Names[named++] : $"{Names[named % Names.Length]} {++named / Names.Length + 1}";

        FleetMemberTelemetry Aboard(string name, string hull, string ship, string role, string[] place, double health = 1, string? status = null) =>
            new(name, ship, role == "pilot" ? 212 : null, role == "pilot" ? 48 : null, health)
            {
                Role = role, HullId = hull, Locomotion = role == "passenger" ? "on_foot" : "seated", Place = place, Status = status,
            };

        var mine = new FleetMemberTelemetry(Viewer, viewerAboard ? OwnClass : null, viewerAboard ? 218 : null, viewerAboard ? 48 : null, 0.88)
        {
            Role = viewerAboard ? "pilot" : null, HullId = viewerAboard ? "h0" : null, Locomotion = scene == "eva" ? "eva" : viewerAboard ? "seated" : "on_foot",
            Place = viewerAboard || scene == "eva" ? Yela : [.. Yela, "Benson Mining Outpost"],
            Hull = viewerAboard ? 0.94 : null, Shields = viewerAboard ? 0.71 : null, ShieldFaces = viewerAboard ? [1.0, 0.64, 0.88, 0.31] : null,
            Hydrogen = viewerAboard ? 0.78 : null, QuantumFuel = viewerAboard ? 0.57 : null,
            Warnings = viewerAboard ? new Dictionary<string, string> { ["shld"] = "minor" } : null,
        };
        rows.Add(mine);
        rows.Add(Aboard(Name(), "h0", OwnClass, viewerAboard ? "gunner" : "pilot", Yela) with
        {
            Hull = viewerAboard ? null : 0.94, ShieldFaces = viewerAboard ? null : [1.0, 0.64, 0.88, 0.31],
            SeatMode = viewerAboard ? "turret" : null, Hunger = 0.8, Thirst = 0.74, Oxygen = 1,
        });
        rows.Add(Aboard(Name(), "h0", OwnClass, "passenger", Yela, 0.52) with { Hunger = 0.44, Thirst = 0.13, Oxygen = 1 });

        for (int index = 1; index < hulls; index++)
        {
            string ship = Hulls[(index - 1) % Hulls.Length], id = $"h{index}";
            var place = Places[index % Places.Length];
            // Every fifth hull is in trouble, every seventh is in a jump.
            bool trouble = index % 5 == 2, jumping = index % 7 == 3;
            double hull = trouble ? 0.34 : 0.7 + index % 4 * 0.1;
            IReadOnlyList<double> faces = index % 6 == 4 ? [0.8] : index % 6 == 5 ? [0.9, 0.35]
                : trouble ? [0.2, 0.05, 0.4, 0.6] : [1.0, 1.0, 0.75 + index % 3 * 0.1, 1.0];
            rows.Add(Aboard(Name(), id, ship, "pilot", jumping ? ["Stanton"] : place) with
            {
                Hull = hull, Shields = faces.Average(), ShieldFaces = faces,
                Hydrogen = trouble ? 0.22 : 0.9 - index % 5 * 0.12, QuantumFuel = index % 4 == 1 ? 0.11 : 0.4 + index % 3 * 0.2,
                SeatMode = trouble ? "combat" : index % 6 == 3 ? "mining" : null,
                Warnings = trouble ? new Dictionary<string, string> { ["hit"] = "major", ["misl"] = "major", ["shld"] = "minor", ["thr"] = "minor" }
                    : index % 4 == 3 ? new Dictionary<string, string> { ["cool"] = "minor" } : new Dictionary<string, string>(),
                Hunger = 0.7, Thirst = index % 3 == 1 ? 0.21 : 0.8, Oxygen = 1,
                Jump = jumping ? new FleetMemberJump("travelling", "Everus Harbor", "Yela")
                {
                    EtaAt = DateTimeOffset.UtcNow.AddSeconds(95).ToUnixTimeMilliseconds(), RemainingMetres = 11.4e9, TotalMetres = 30.1e9,
                } : null,
            });
            int crew = size == "large" ? index % 4 == 0 ? 2 : index % 3 == 0 ? 1 : 0 : index % 3;
            for (int seat = 0; seat < crew; seat++)
                rows.Add(Aboard(Name(), id, ship, seat == 0 ? "gunner" : "passenger", jumping ? ["Stanton"] : place,
                    trouble && seat == 0 ? 0 : trouble ? 0.45 : 1, trouble && seat == 0 ? "downed" : null) with
                {
                    SeatMode = seat == 0 && !trouble ? "turret" : null, Hunger = index % 4 == 0 ? 0.12 : 0.66, Thirst = 0.5,
                    Oxygen = seat == 1 && index % 2 == 0 ? 0.31 : 1,
                });
        }

        int walkers = size == "squad" ? 2 : size is "wing" or "split" ? 4 : 9;
        for (int index = 0; index < walkers; index++)
            rows.Add(new FleetMemberTelemetry(Name(), null, null, null, index == 1 ? 0.4 : 1)
            {
                Locomotion = index % 3 == 2 ? "eva" : "on_foot",
                Place = index % 3 == 2 ? Yela : index % 2 == 0 ? [.. Yela, "Benson Mining Outpost"] : ["Stanton", "Crusader", "Seraphim Station"],
                Status = index == 5 ? "downed" : null,
            });

        // Most of the fleet is on one shard. One hull in eight and one walker are on another, and with "split" so is the viewer.
        for (int index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            bool away = index == 0 ? size == "split" : row.HullId is { } hull ? int.Parse(hull[1..]) % 8 == 6 : index == rows.Count - 2;
            rows[index] = row with { Shard = away ? "euw1a-020" : "use1b-010", WrongShard = away };
        }

        var order = new FleetOrder("o1", "Form on the Polaris and hold at Benson until the medical pickup is aboard.",
            DateTimeOffset.UtcNow.AddMinutes(-2).ToUnixTimeMilliseconds(), null) { Scope = "fleet" };
        return new DiscoverableFleet("render", "Benson Relief")
        {
            Membership = "joined", SquadName = size, Telemetry = rows, FleetTelemetryAvailable = true, Orders = [order],
        };
    }
}
