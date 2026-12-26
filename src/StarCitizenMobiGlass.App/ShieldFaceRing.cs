using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace StarCitizenMobiGlass.App;

// <shieldFaces>: each shield face as its own arc round the ship, front at the top.
// One face is a full bubble. Two are front and rear. Four are front, right, rear and left.
// An arc shrinks towards its centre as the face drains, and a spent face leaves a faint red track.
internal sealed class ShieldFaceRing(Func<string, Brush> brush, double fontSize) : FrameworkElement
{
    internal readonly record struct Arc(double Centre, double Span, double Level);

    private const double GapDegrees = 10;
    private const double SpentBelow = 0.05;
    private IReadOnlyList<float> _faces = [];

    // The game sends faces front, back, left, right. The arcs run clockwise from the front.
    internal static IReadOnlyList<Arc> Layout(IReadOnlyList<float> faces)
    {
        var ordered = faces.Count == 4 ? [faces[0], faces[3], faces[1], faces[2]] : faces.Take(2).ToArray();
        if (ordered.Length == 0) return [];
        double step = 360d / ordered.Length;
        double span = ordered.Length == 1 ? 360 : step - GapDegrees;
        return ordered.Select((level, index) => new Arc(index * step, span, float.IsFinite(level) ? Math.Clamp(level, 0, 1) : 0)).ToArray();
    }

    internal static string Tone(double level) => level < 0.2 ? "danger" : level < 0.5 ? "warning" : "accent";

    public void SetFaces(IReadOnlyList<float> faces)
    {
        if (_faces.SequenceEqual(faces)) return;
        _faces = faces.ToArray();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var arcs = Layout(_faces);
        if (arcs.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;

        bool readings = fontSize >= 1;
        var typeface = new Typeface("Consolas");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Text(string value, string colour) =>
            new(value, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, typeface, fontSize, brush(colour), dpi);

        // Readings sit outside the arcs: above and below always, beside the ring only when there are side faces.
        var widest = readings ? Text("100%", "text") : null;
        double pad = readings ? fontSize * 0.3 : 0;
        double roomX = widest is not null && arcs.Count > 2 ? widest.Width + pad : 0;
        double roomY = widest is not null ? widest.Height + pad : 0;
        double outer = Math.Min(ActualWidth / 2 - roomX, ActualHeight / 2 - roomY);
        double thickness = Math.Max(4, Math.Round(outer * 0.08));
        double radius = outer - thickness / 2;
        if (radius <= thickness) return;
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);

        void Sweep(Pen pen, double start, double sweep)
        {
            if (sweep >= 359.99) dc.DrawEllipse(null, pen, centre, radius, radius);
            else if (sweep > 0) GaugeArc.Draw(dc, pen, centre, radius, start, sweep);
        }

        var track = new Pen(brush("line"), thickness);
        var spent = new Pen(brush("danger"), thickness);
        foreach (var arc in arcs)
        {
            if (arc.Level < SpentBelow)
            {
                dc.PushOpacity(0.38);
                Sweep(spent, arc.Centre - arc.Span / 2, arc.Span);
                dc.Pop();
            }
            else Sweep(track, arc.Centre - arc.Span / 2, arc.Span);
            double filled = arc.Span * arc.Level;
            Sweep(new Pen(brush(Tone(arc.Level)), thickness), arc.Centre - filled / 2, filled);

            if (!readings) continue;
            var tone = Tone(arc.Level);
            var reading = Text($"{arc.Level * 100:0}%", tone == "accent" ? "text" : tone);
            double angle = arc.Centre * Math.PI / 180, sin = Math.Sin(angle), cos = Math.Cos(angle);
            double distance = outer + pad + Math.Abs(sin) * reading.Width / 2 + Math.Abs(cos) * reading.Height / 2;
            dc.DrawText(reading, new Point(centre.X + distance * sin - reading.Width / 2, centre.Y - distance * cos - reading.Height / 2));
        }
    }
}
