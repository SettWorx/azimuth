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
// With Ellipse the arcs follow the element's box instead of a circle, for a ship drawn side on,
// and Rotation turns the front away from the top to match a turned ship image.
internal sealed class ShieldFaceRing(Func<string, Brush> brush, double fontSize, System.Windows.Media.FontFamily? font = null) : FrameworkElement
{
    internal readonly record struct Arc(double Centre, double Span, double Level);

    private const double GapDegrees = 10;
    private const double SpentBelow = 0.05;
    private IReadOnlyList<float> _faces = [];

    public bool Ellipse { get; init; }
    public double Rotation { get; init; }
    // A face at or above this level shows no reading. A full face says nothing new.
    public double ReadingsBelow { get; init; } = 0.995;
    // The arcs fill the element and the readings are drawn just outside it, for rings packed into a grid.
    public bool ReadingsOutside { get; init; }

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
        var typeface = new Typeface(font ?? PanelFont.Default, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Text(string value, string colour) =>
            new(value, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, typeface, fontSize, brush(colour), dpi);
        static (double Sin, double Cos) Direction(double degrees) => (Math.Sin(degrees * Math.PI / 180), Math.Cos(degrees * Math.PI / 180));

        // Readings sit outside the arcs, so room is kept on each side that has a face pointing at it.
        var widest = readings ? Text("100%", "text") : null;
        double pad = readings ? fontSize * 0.3 : 0;
        bool sideFaces = arcs.Count > 1 && arcs.Any(arc => Math.Abs(Direction(arc.Centre + Rotation).Sin) > 0.5);
        bool endFaces = arcs.Count == 1 || arcs.Any(arc => Math.Abs(Direction(arc.Centre + Rotation).Cos) > 0.5);
        double roomX = widest is not null && sideFaces && !ReadingsOutside ? widest.Width + pad : 0;
        double roomY = widest is not null && endFaces && !ReadingsOutside ? widest.Height + pad : 0;
        double outerX = ActualWidth / 2 - roomX, outerY = ActualHeight / 2 - roomY;
        if (!Ellipse) outerX = outerY = Math.Min(outerX, outerY);
        double thickness = Math.Max(4, Math.Round(Math.Min(outerX, outerY) * 0.08));
        double radiusX = outerX - thickness / 2, radiusY = outerY - thickness / 2;
        if (Math.Min(radiusX, radiusY) <= thickness) return;
        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        Point At(double degrees, double extraX = 0, double extraY = 0)
        {
            var (sin, cos) = Direction(degrees);
            return new Point(centre.X + (radiusX + extraX) * sin, centre.Y - (radiusY + extraY) * cos);
        }

        void Sweep(Pen pen, double start, double sweep)
        {
            if (sweep <= 0) return;
            if (sweep >= 359.99) { dc.DrawEllipse(null, pen, centre, radiusX, radiusY); return; }
            if (!Ellipse) { GaugeArc.Draw(dc, pen, centre, radiusX, start, sweep); return; }
            var path = new StreamGeometry();
            using (var draw = path.Open())
            {
                draw.BeginFigure(At(start), false, false);
                for (double step = 2; step < sweep; step += 2) draw.LineTo(At(start + step), true, true);
                draw.LineTo(At(start + sweep), true, true);
            }
            path.Freeze();
            dc.DrawGeometry(null, pen, path);
        }

        var track = new Pen(brush("line"), thickness);
        var spent = new Pen(brush("danger"), thickness);
        foreach (var arc in arcs)
        {
            double middle = arc.Centre + Rotation;
            if (arc.Level < SpentBelow)
            {
                dc.PushOpacity(0.38);
                Sweep(spent, middle - arc.Span / 2, arc.Span);
                dc.Pop();
            }
            else Sweep(track, middle - arc.Span / 2, arc.Span);
            double filled = arc.Span * arc.Level;
            Sweep(new Pen(brush(Tone(arc.Level)), thickness), middle - filled / 2, filled);

            if (!readings || arc.Level >= ReadingsBelow) continue;
            var tone = Tone(arc.Level);
            var reading = Text($"{arc.Level * 100:0}%", tone == "accent" ? "text" : tone);
            var (sin, cos) = Direction(middle);
            var point = At(middle, thickness / 2 + pad + Math.Abs(sin) * reading.Width / 2, thickness / 2 + pad + Math.Abs(cos) * reading.Height / 2);
            dc.DrawText(reading, new Point(point.X - reading.Width / 2, point.Y - reading.Height / 2));
        }
    }
}
