using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Rectangle = System.Windows.Shapes.Rectangle;
using FleetLink.Contracts;

namespace StarCitizenMobiGlass.App;

// Building blocks for instrument-style layouts: text made from several readings, elements shown
// only in some situations, level bars, pointer scales, ruled and dashed lines, and crew pins.
// A layout that uses none of them renders exactly as before.
public sealed partial class MfdPanelWindow
{
    private static readonly Regex ReadingToken = new(@"\{([A-Za-z0-9_.]+)(?:\|([^}]+))?\}", RegexOptions.Compiled);

    private readonly List<(TextBlock Text, PanelElement Element)> _formattedText = [];
    private readonly List<(UIElement Target, ElementCondition Condition)> _conditional = [];
    private readonly List<(PointerScale Scale, PanelElement Element)> _scales = [];
    private readonly List<(FrameworkElement Rule, PanelElement Element)> _tonedRules = [];
    private readonly List<(Grid Host, PanelElement Element)> _crewPins = [];

    private void ClearDrafting()
    {
        _formattedText.Clear();
        _conditional.Clear();
        _scales.Clear();
        _tonedRules.Clear();
        _crewPins.Clear();
        _fleetDecks.Clear();
        _fleetMaps.Clear();
    }

    private bool RenderDraftingElement(PanelElement item)
    {
        switch (item.Type)
        {
            case "level": AddLevel(item); return true;
            case "scale": AddScale(item); return true;
            case "crewPins": AddCrewPins(item); return true;
            case "fleetDeck": AddFleetDeck(item); return true;
            case "fleetMap": AddFleetMap(item); return true;
            default: return false;
        }
    }

    private void UpdateDrafting()
    {
        foreach (var (text, item) in _formattedText) text.Text = ElementText(item);
        foreach (var (scale, item) in _scales) scale.SetRatio(PointerScale.Ratio(_snapshot?.Number(item.Binding), item.Minimum, item.Maximum));
        foreach (var (rule, item) in _tonedRules)
            if (Retone(rule, item.Tone(_snapshot?.VitalPercent(item.Binding)))) Paint(rule, BrushFrom((string)rule.Tag));
        foreach (var (target, condition) in _conditional)
            target.Visibility = condition.Matches(Resolve(condition.Binding, "")) ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (host, item) in _crewPins) RenderCrewPins(host, item);
        foreach (var (host, item) in _fleetDecks) RenderFleetDeck(host, item);
        foreach (var (host, item) in _fleetMaps) RenderFleetMap(host, item);
    }

    // Everything an element put on the canvas follows its condition.
    private void TrackCondition(PanelElement item, int first)
    {
        if (item.When is not { } condition) return;
        var visibility = condition.Matches(Resolve(condition.Binding, "")) ? Visibility.Visible : Visibility.Collapsed;
        for (int index = first; index < _canvas.Children.Count; index++)
        {
            _canvas.Children[index].Visibility = visibility;
            _conditional.Add((_canvas.Children[index], condition));
        }
    }

    // {ship.speed} gives the reading as the app words it. {ship.speed|0} gives the bare number in that .NET format.
    // Parts of the text are separated with " · ", and a part whose reading is empty is left out with its separator.
    private string ElementText(PanelElement item)
    {
        var text = item.Format.Length == 0 ? Resolve(item.Binding, item.Value) : JoinParts(ReadingToken.Replace(item.Format, token =>
            !token.Groups[2].Success ? Resolve(token.Groups[1].Value, "—")
            : _snapshot?.Number(token.Groups[1].Value) is double number ? FormatNumber(number, token.Groups[2].Value) : "—"));
        return item.Caps ? text.ToUpperInvariant() : text;
    }

    internal static string JoinParts(string text) => !text.Contains(" · ", StringComparison.Ordinal) ? text
        : string.Join(" · ", text.Split(" · ").Where(part => !string.IsNullOrWhiteSpace(part)));

    private static string FormatNumber(double number, string format)
    {
        try { return number.ToString(format, CultureInfo.InvariantCulture); }
        catch (FormatException) { return number.ToString("0", CultureInfo.InvariantCulture); }
    }

    // A role the layout's palette may leave out falls back to a stock one.
    private string Role(string preferred, string fallback) => _colors.ContainsKey(preferred) ? preferred : fallback;

    private static void Paint(FrameworkElement rule, System.Windows.Media.Brush brush)
    {
        if (rule is Border border) border.Background = brush;
        else if (rule is Shape shape) shape.Stroke = brush;
    }

    // <rule>: a filled bar or box; with radius a dot or pill; with dash a dashed line, or a dashed outline when it has area.
    private void AddRule(PanelElement item)
    {
        var tone = item.Tone(_snapshot?.VitalPercent(item.Binding));
        double width = Math.Max(1, item.Width), height = Math.Max(1, item.Height);
        FrameworkElement rule;
        if (!item.Dash)
            rule = new Border { Width = width, Height = height, Background = BrushFrom(tone), CornerRadius = new CornerRadius(item.Radius) };
        else if (width > 8 && height > 8)
            rule = new Rectangle
            {
                Width = width, Height = height, Stroke = BrushFrom(tone), StrokeThickness = 2,
                StrokeDashArray = [3, 3], RadiusX = item.Radius, RadiusY = item.Radius
            };
        else
        {
            bool across = width >= height;
            double thickness = Math.Min(width, height);
            rule = new Line
            {
                X1 = across ? 0 : thickness / 2, Y1 = across ? thickness / 2 : 0,
                X2 = across ? width : thickness / 2, Y2 = across ? thickness / 2 : height,
                Stroke = BrushFrom(tone), StrokeThickness = thickness, StrokeDashArray = [6 / thickness, 6 / thickness]
            };
        }
        rule.Tag = tone;
        rule.IsHitTestVisible = false;
        Canvas.SetLeft(rule, item.X);
        Canvas.SetTop(rule, item.Y);
        _canvas.Children.Add(rule);
        if (item.WarnBelow.HasValue || item.BadBelow.HasValue) _tonedRules.Add((rule, item));
        if (rule is not Line line) return;

        // A dashed line with animateMs moves its dashes towards its right or lower end, one dash and gap each time.
        // It follows the Windows animation setting, and a remote browser screen gets the line still.
        if (item.AnimateMs > 0 && _remoteView is null && SystemParameters.ClientAreaAnimation)
        {
            var march = new DoubleAnimation(line.StrokeDashArray.Sum(), 0, TimeSpan.FromMilliseconds(item.AnimateMs)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(march, 30);
            line.BeginAnimation(Shape.StrokeDashOffsetProperty, march);
        }
        if (item.Arrow)
        {
            bool across = width >= height;
            double thickness = Math.Min(width, height), half = Math.Max(6, thickness * 3), length = half * 1.8;
            System.Windows.Point tip = across ? new(item.X + width, item.Y + thickness / 2) : new(item.X + thickness / 2, item.Y + height);
            _canvas.Children.Add(new Polygon
            {
                Points = across ? [tip, new(tip.X - length, tip.Y - half), new(tip.X - length, tip.Y + half)]
                    : [tip, new(tip.X - half, tip.Y - length), new(tip.X + half, tip.Y - length)],
                Fill = BrushFrom(tone), IsHitTestVisible = false,
            });
        }
    }

    // <level>: the bar of a bar gauge on its own, for layouts that place the label and reading themselves.
    private void AddLevel(PanelElement item)
    {
        var percent = _snapshot?.VitalPercent(item.Binding);
        var bar = new VitalGauge(BrushFrom(item.Tone(percent)), BrushFrom(Role("track", "line")), item.AnimateMs, bar: true)
        {
            Width = item.Width > 0 ? item.Width : 132, Height = item.Height > 0 ? item.Height : 8,
            IsHitTestVisible = false, Tag = item.Tone(percent),
        };
        Canvas.SetLeft(bar, item.X);
        Canvas.SetTop(bar, item.Y);
        bar.SetReading(percent, allowAnimation: _remoteView is null);
        _canvas.Children.Add(bar);
        _vitalGauges.Add((bar, item));
    }

    private void AddScale(PanelElement item)
    {
        double span = item.Maximum - item.Minimum;
        var scale = new PointerScale(BrushFrom(Role("scale", "muted")), BrushFrom(item.Color), BrushFrom("warning"))
        {
            Width = item.Width > 0 ? item.Width : 200, Height = item.Height > 0 ? item.Height : 18, IsHitTestVisible = false,
            Zone = item.ZoneFrom is double from && item.ZoneTo is double to
                ? (Math.Clamp((from - item.Minimum) / span, 0, 1), Math.Clamp((to - item.Minimum) / span, 0, 1)) : null,
        };
        scale.SetRatio(PointerScale.Ratio(_snapshot?.Number(item.Binding), item.Minimum, item.Maximum));
        Canvas.SetLeft(scale, item.X);
        Canvas.SetTop(scale, item.Y);
        _canvas.Children.Add(scale);
        _scales.Add((scale, item));
    }

    // One person as a pin: a dot, their name, and what is worth knowing about them.
    // Down is filled red, hurt is amber, and the viewer's own pin has an accent ring.
    private Border CrewPin(string name, double? health, bool down, string detail, bool you, double font,
        IReadOnlyList<(string Text, bool Bad)>? needs = null)
    {
        bool hurt = !down && health is < 0.6;
        var tone = down ? "danger" : hurt ? "warning" : "text";
        var ink = down ? "background" : tone;
        double height = Math.Round(font * 1.7), dot = Math.Round(font * 1.05);
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Ellipse
        {
            Width = dot, Height = dot, Fill = BrushFrom(ink), Margin = new Thickness(font * 0.25, 0, font * 0.35, 0),
            Stroke = you ? BrushFrom("accent") : null, StrokeThickness = you ? Math.Max(2, Math.Round(font * 0.18)) : 0,
        });
        row.Children.Add(MakeText(name.ReplaceLineEndings(" ").ToUpperInvariant(), font, ink, true));
        if (detail.Length > 0)
        {
            var extra = MakeText(detail, Math.Round(font * 0.85), ink, false);
            extra.Margin = new Thickness(font * 0.4, 0, 0, 0);
            extra.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(extra);
        }
        // What they are short of keeps its own colour, so a fit person low on water still stands out.
        foreach (var (text, bad) in needs ?? [])
        {
            var need = MakeText(text, Math.Round(font * 0.85), down ? ink : bad ? "danger" : "warning", true);
            need.Margin = new Thickness(font * 0.5, 0, 0, 0);
            need.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(need);
        }
        return new Border
        {
            Height = height, CornerRadius = new CornerRadius(height / 2), BorderThickness = new Thickness(2),
            BorderBrush = BrushFrom(tone), Background = BrushFrom(down ? "danger" : "background"),
            Padding = new Thickness(0, 0, font * 0.6, 0), Child = row, IsHitTestVisible = false,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
    }

    // full: health, seat and everything they are short of beside the name. Otherwise only what is wrong,
    // with the worst shortage alone, and with brief nothing at all.
    private Border CrewPin(FleetMemberTelemetry member, bool you, double font, bool full, string? tag = null, bool brief = false)
    {
        bool down = FleetDeckModel.IsDown(member);
        string? health = member.Health is double ratio && double.IsFinite(ratio) ? $"{Math.Clamp(ratio, 0, 1) * 100:0}" : null;
        string? seat = tag ?? (FleetDeckModel.SeatUse(member) is { } use
            ? member.Role is "pilot" or null ? use : $"{member.Role.ToUpperInvariant()} {use}" : member.Role?.ToUpperInvariant());
        var parts = brief ? [] : down ? ["DOWN"]
            : full ? new[] { health, seat }
            : [FleetDeckModel.IsHurt(member) ? health : null, tag];
        var needs = brief || down || you ? [] : FleetDeckModel.Needs(member);
        // Being on another shard is said on every pin, however small: nothing else about them can be acted on until it is put right.
        if (FleetDeckModel.OffShard(member, FleetMe)) needs = [(brief ? "SHARD" : "OFF SHARD", false), .. needs];
        return CrewPin(you ? "YOU" : member.Name, member.Health, down,
            string.Join(" · ", parts.Where(part => !string.IsNullOrWhiteSpace(part))), you, font, full ? needs : needs.Take(1).ToArray());
    }

    private FleetMemberTelemetry? FleetMe => ViewerName is { } viewer
        ? _joinedFleet?.Telemetry.FirstOrDefault(row => string.Equals(row.Name, viewer, StringComparison.OrdinalIgnoreCase)) : null;

    private string? ViewerName => _snapshot?.GetValue("player.name") is { Length: > 0 } name && name != "—" ? name : null;

    // <crewPins>: the viewer and whoever shares their hull.
    private void AddCrewPins(PanelElement item)
    {
        var host = new Grid { Width = item.Width, Height = item.Height, IsHitTestVisible = false };
        Canvas.SetLeft(host, item.X);
        Canvas.SetTop(host, item.Y);
        _canvas.Children.Add(host);
        _crewPins.Add((host, item));
        RenderCrewPins(host, item);
    }

    private void RenderCrewPins(Grid host, PanelElement item)
    {
        host.Children.Clear();
        double font = item.FontSize;
        var pins = new WrapPanel
        {
            HorizontalAlignment = item.Align switch
            {
                "left" => System.Windows.HorizontalAlignment.Left, "right" => System.Windows.HorizontalAlignment.Right,
                _ => System.Windows.HorizontalAlignment.Center
            },
            VerticalAlignment = VerticalAlignment.Center,
        };
        void Add(Border pin)
        {
            pin.Margin = new Thickness(0, 0, font * 0.4, font * 0.3);
            pins.Children.Add(pin);
        }

        var role = _snapshot?.GetValue("player.crewRole");
        double? health = _snapshot?.VitalPercent("player.health") is float percent ? percent / 100 : null;
        Add(CrewPin("YOU", health, false, string.Join(" · ", new[] { health is double ratio ? $"{ratio * 100:0}" : null, role == "—" ? null : role }
            .Where(part => !string.IsNullOrWhiteSpace(part))), true, font,
            FleetMe is { } self && FleetDeckModel.OffShard(self, self) ? [("OFF SHARD", false)] : null));
        var model = FleetDeckModel.Build(_joinedFleet?.Telemetry ?? [], ViewerName);
        if (model.Me is { } me && model.Hulls.FirstOrDefault(hull => hull.Own) is { } mine)
            foreach (var member in mine.Crew.Where(member => !ReferenceEquals(member, me)))
                Add(CrewPin(member, false, font, full: true));
        host.Children.Add(pins);
    }
}
