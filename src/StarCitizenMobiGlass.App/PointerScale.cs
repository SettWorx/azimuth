using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace StarCitizenMobiGlass.App;

// <scale>: a ruled line with a pointer that slides along it, so position carries the reading.
// A zone marks the part of the range worth noticing, such as the top of the speed range.
internal sealed class PointerScale(Brush line, Brush pointer, Brush zone) : FrameworkElement
{
    private double? _ratio;
    public (double From, double To)? Zone { get; init; }

    // Where a reading sits along the scale, 0..1. Readings off either end stay at that end.
    internal static double? Ratio(double? value, double minimum, double maximum) =>
        value is double reading && double.IsFinite(reading) && maximum > minimum
            ? Math.Clamp((reading - minimum) / (maximum - minimum), 0, 1) : null;

    public void SetRatio(double? ratio)
    {
        if (_ratio == ratio) return;
        _ratio = ratio;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double baseline = Math.Round(ActualHeight) - 3.5, head = Math.Max(6, ActualHeight - 8);
        var pen = new Pen(line, 1);
        dc.DrawLine(pen, new Point(0, baseline), new Point(ActualWidth, baseline));
        dc.DrawLine(pen, new Point(0.5, baseline - 4), new Point(0.5, baseline + 3));
        dc.DrawLine(pen, new Point(ActualWidth - 0.5, baseline - 4), new Point(ActualWidth - 0.5, baseline + 3));
        if (Zone is var (from, to) && to > from)
            dc.DrawRectangle(zone, null, new Rect(ActualWidth * from, baseline - 3, ActualWidth * (to - from), 6));
        if (_ratio is not double ratio) return;
        double x = ActualWidth * ratio, half = head * 0.55;
        var mark = new StreamGeometry();
        using (var draw = mark.Open())
        {
            draw.BeginFigure(new Point(x - half, baseline - 2 - head), true, true);
            draw.LineTo(new Point(x + half, baseline - 2 - head), true, false);
            draw.LineTo(new Point(x, baseline - 2), true, false);
        }
        mark.Freeze();
        dc.DrawGeometry(pointer, null, mark);
    }
}
