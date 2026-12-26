using FleetLink.Core.Wire;
using StarCitizenMobiGlass.App;

namespace StarCitizenMobiGlass.TelemetryHarness;

// <shieldFaces> draws one arc per shield face: a bubble, front and rear, or four sides.
internal static class ShieldFacesCheck
{
    public static void Run()
    {
        Require(ShieldFaceRing.Layout([]).Count == 0, "A ship without shield faces draws nothing.");

        var bubble = ShieldFaceRing.Layout([0.6f]).Single();
        Require(bubble is { Centre: 0, Span: 360 } && Math.Abs(bubble.Level - 0.6) < 1e-6, "One face is a full bubble.");

        var pair = ShieldFaceRing.Layout([0.8f, 0.2f]);
        Require(pair.Count == 2 && pair[0] is { Centre: 0, Span: 170 } && pair[1] is { Centre: 180, Span: 170 } &&
            Math.Abs(pair[1].Level - 0.2) < 1e-6, "Two faces are front and rear.");

        // The game orders four faces front, back, left, right. The ring runs clockwise from the front.
        var four = ShieldFaceRing.Layout([1f, 0.88f, 0.31f, 0.64f]);
        Require(four.Select(arc => arc.Centre).SequenceEqual(new double[] { 0, 90, 180, 270 }) && four.All(arc => arc.Span == 80),
            "Four faces are 80 degree arcs at the front, right, rear and left.");
        Require(four.Select(arc => Math.Round(arc.Level, 2)).SequenceEqual(new[] { 1, 0.64, 0.88, 0.31 }),
            "Four faces must be drawn front, right, rear, left.");

        Require(ShieldFaceRing.Layout([0.5f, 0.5f, 0.5f]).Count == 2, "An unexpected face count falls back to front and rear.");
        Require(ShieldFaceRing.Layout([float.NaN, 4f])[0].Level == 0 && ShieldFaceRing.Layout([float.NaN, 4f])[1].Level == 1,
            "Readings outside 0 to 1 are clamped.");
        Require(ShieldFaceRing.Tone(0.19) == "danger" && ShieldFaceRing.Tone(0.49) == "warning" && ShieldFaceRing.Tone(0.5) == "accent",
            "Faces turn amber under half and red under a fifth.");

        var frame = SyntheticScenarios.Frames().Single(item => item.Vehicle != null);
        Require(TelemetrySnapshot.From(frame).ShieldFaceLevels.Count == 0, "A frame without faces reports none.");
        frame.Vehicle.State.Shields = new VehicleShields { Level = 0.5f, Faces = { 0.4f, 0.36f, 0.48f, 0.52f } };
        Require(TelemetrySnapshot.From(frame).ShieldFaceLevels.SequenceEqual(new[] { 0.4f, 0.36f, 0.48f, 0.52f }),
            "Shield faces keep the order the game sends.");

        var path = Path.Combine(Path.GetTempPath(), $"shield-faces-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(path, """
                <panel id="faces" designWidth="400" designHeight="400">
                  <state id="ship" when="ship" title="SHIP">
                    <page id="main" title="MAIN">
                      <shieldFaces x="20" y="20" width="360" height="360" fontSize="24" />
                    </page>
                  </state>
                </panel>
                """);
            var element = PanelTemplate.Load(path).States.Single().Pages.Single().Elements.Single();
            Require(element is { Type: "shieldFaces", Width: 360, Height: 360, FontSize: 24 }, "Layouts can place <shieldFaces>.");
        }
        finally { File.Delete(path); }

        Console.WriteLine("PASS: shield faces lay out as a bubble, front and rear, or four sides.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
