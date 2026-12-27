using FleetLink.Contracts;
using FleetLink.Core.Wire;

namespace StarCitizenMobiGlass.App;

// Readings that need more than one frame: the wallet's movement since the app first saw it, and
// how far through a quantum jump the ship is.
public sealed partial record TelemetrySnapshot
{
    private static readonly TimeSpan RateAfter = TimeSpan.FromMinutes(5);

    internal long? Balance { get; init; }
    internal long WalletEarned { get; init; }
    internal long WalletSpent { get; init; }
    internal long WalletSinceTick { get; init; }
    internal long Tick { get; init; }
    internal double? JumpTotalM { get; init; }
    internal string? JumpStart { get; init; }

    private TelemetrySnapshot WithSessionReadings(TelemetryStreamResponse message, TelemetrySnapshot? previous, long tick)
    {
        // The first balance seen is the opening one. Each change after it counts as earned or spent.
        long? balance = message.Actor?.State is { } state ? state.UecBalance : previous?.Balance;
        long earned = previous?.WalletEarned ?? 0, spent = previous?.WalletSpent ?? 0;
        long since = previous?.Balance is null ? tick : previous.WalletSinceTick;
        if (balance is long now && previous?.Balance is long before)
        {
            if (now > before) earned += now - before;
            else spent += before - now;
        }

        // The game gives the distance left, never the whole jump. The most it has shown since the
        // drive engaged is the whole jump, and where the ship was when it began to align is the start.
        double? total = previous?.JumpTotalM;
        string? start = previous?.JumpStart;
        if (message.Vehicle?.State is { } vehicle)
        {
            var quantum = vehicle.QuantumTravel;
            if (quantum?.State is QuantumTravelState.Aligning or QuantumTravelState.Traveling)
            {
                start ??= PlaceName(Location?.Hierarchy.LastOrDefault()) is var here && here != "—" ? here : null;
                if (quantum.State == QuantumTravelState.Aligning) total = null;
                else if (quantum.HasRemainingDistanceM && double.IsFinite(quantum.RemainingDistanceM))
                    total = Math.Max(total ?? 0, quantum.RemainingDistanceM);
            }
            else
            {
                total = null;
                start = null;
            }
        }

        return this with
        {
            Tick = tick,
            Balance = balance, WalletEarned = earned, WalletSpent = spent, WalletSinceTick = since,
            JumpTotalM = total, JumpStart = start,
        };
    }

    // How far through the jump, 0 to 100, once the ship is under way.
    private float? JumpProgress =>
        Vehicle?.QuantumTravel is { State: QuantumTravelState.Traveling, HasRemainingDistanceM: true } quantum && JumpTotalM is > 0 and double total
            ? (float)Math.Clamp((1 - quantum.RemainingDistanceM / total) * 100, 0, 100) : null;

    // The viewer as a fleet row read from their own game: where they are, what they are aboard and
    // any jump under way. A map can then show them with no fleet joined and without waiting on a feed.
    internal FleetMemberTelemetry AsMember(string name)
    {
        var place = Location?.Hierarchy.Select(PlaceName).Where(part => part != "—").ToArray();
        var quantum = Vehicle?.QuantumTravel;
        var state = quantum?.State switch { QuantumTravelState.Aligning => "aligning", QuantumTravelState.Traveling => "travelling", _ => null };
        var jump = state is null ? null : new FleetMemberJump(state, PlaceName(quantum!.Destination) is var target && target != "—" ? target : null, JumpStart)
        {
            EtaAt = quantum.HasEtaSeconds && Finite(quantum.EtaSeconds) is >= 0 and float eta
                ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (long)(eta * 1000) : null,
            RemainingMetres = quantum.HasRemainingDistanceM && double.IsFinite(quantum.RemainingDistanceM) ? quantum.RemainingDistanceM : null,
            TotalMetres = JumpTotalM,
        };
        bool aboard = ViewState is "ship" or "ground";
        return new FleetMemberTelemetry(name, aboard ? ShipClass : null, null, null, VitalPercent("player.health") is float health ? health / 100 : null)
        {
            Place = place is { Length: > 0 } ? place : null, Jump = jump,
            HullId = aboard ? "own" : null, Locomotion = aboard ? "seated" : ViewState == "eva" ? "eva" : "on_foot",
            Role = Actor?.CrewRole switch { ActorCrewRole.Pilot => "pilot", ActorCrewRole.Gunner => "gunner", _ => null },
        };
    }

    private string? SessionValue(string binding)
    {
        return binding switch
        {
            // What the seat is being used for. Plain flying and an idle seat say nothing.
            "player.operatorMode" => Actor is { HasOperatorMode: true } ? Actor.OperatorMode switch
            {
                ActorOperatorMode.Combat => "GUNS",
                ActorOperatorMode.Turret => "TURRET",
                ActorOperatorMode.Missile => "MISSILES",
                ActorOperatorMode.Scanning => "SCANNING",
                ActorOperatorMode.Mining => "MINING",
                ActorOperatorMode.QuantumNavigation => "QT NAV",
                ActorOperatorMode.Refuel => "REFUEL",
                ActorOperatorMode.Salvage => "SALVAGE",
                _ => ""
            } : "",
            "wallet.balance" => Balance is long balance ? Auec(balance) : "—",
            "wallet.earned" => Balance is null ? "—" : $"+{Auec(WalletEarned)}",
            "wallet.spent" => Balance is null ? "—" : $"−{Auec(WalletSpent)}",
            "wallet.rate" => Balance is null ? "—" : RateText(WalletEarned - WalletSpent, TimeSpan.FromMilliseconds(Tick - WalletSinceTick)),
            "contract.timeLeft" => Contract is { HasEndsAtUnixMs: true }
                ? TimeLeftText(Contract.EndsAtUnixMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) : "",
            "quantum.start" => Vehicle?.QuantumTravel?.State is QuantumTravelState.Aligning or QuantumTravelState.Traveling
                ? JumpStart ?? "—" : "—",
            _ => null
        };
    }

    // 1234 -> "1,234"; 52,300 -> "52.3k"; 5,389,581 -> "5.39M", as the KFSC site writes aUEC.
    internal static string Auec(long amount)
    {
        double size = Math.Abs((double)amount);
        string sign = amount < 0 ? "−" : "";
        var plain = System.Globalization.CultureInfo.InvariantCulture;
        if (size >= 1e9) return sign + (size / 1e9).ToString("0.00", plain) + "B";
        if (size >= 1e6) return sign + (size / 1e6).ToString(size >= 1e8 ? "0" : "0.00", plain) + "M";
        if (size >= 1e4) return sign + (size / 1e3).ToString(size >= 1e5 ? "0" : "0.0", plain) + "k";
        return sign + size.ToString("#,0", plain);
    }

    // Net aUEC per hour. Too little time gives a wild figure, so it waits five minutes.
    internal static string RateText(long net, TimeSpan elapsed) =>
        elapsed < RateAfter ? "—/h" : $"{(net < 0 ? "" : "+")}{Auec((long)Math.Round(net / elapsed.TotalHours))}/h";

    internal static string TimeLeftText(long endsAtUnixMs, long nowUnixMs)
    {
        long seconds = Math.Max(0, (endsAtUnixMs - nowUnixMs) / 1000);
        if (seconds >= 3600) return $"{seconds / 3600}h {seconds % 3600 / 60:00}m LEFT";
        return seconds >= 60 ? $"{seconds / 60}m LEFT" : $"{seconds}s LEFT";
    }
}
