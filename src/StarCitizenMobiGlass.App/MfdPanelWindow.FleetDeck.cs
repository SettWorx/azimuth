using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Rectangle = System.Windows.Shapes.Rectangle;
using FleetLink.Contracts;

namespace StarCitizenMobiGlass.App;

// <fleetDeck>: the fleet as hulls seen from above, each inside its shield faces with the people
// aboard pinned to it. Hulls that most need a look come first. People aboard nothing sit in a strip
// underneath. The rings shrink and wrap onto more rows as the fleet grows, and with a limit the
// rest collapse into one tile that can open another page.
public sealed partial class MfdPanelWindow
{
    private readonly List<(Canvas Host, PanelElement Element)> _fleetDecks = [];

    private void AddFleetDeck(PanelElement item)
    {
        var host = new Canvas { Width = item.Width, Height = item.Height, ClipToBounds = true };
        Canvas.SetLeft(host, item.X);
        Canvas.SetTop(host, item.Y);
        _canvas.Children.Add(host);
        _fleetDecks.Add((host, item));
        RenderFleetDeck(host, item);
    }

    private string FleetSummary()
    {
        var rows = _joinedFleet?.Telemetry ?? [];
        if (rows.Count == 0) return _joinedFleet is null ? "No fleet joined" : "No fleet telemetry available";
        int hulls = rows.Select(row => row.HullId).Where(id => id is { Length: > 0 }).Distinct().Count();
        var parts = new List<string> { $"{rows.Count} PEOPLE", $"{hulls} HULLS" };
        if (rows.Count(FleetDeckModel.IsDown) is > 0 and var down) parts.Add($"{down} DOWN");
        if (rows.Count(FleetDeckModel.IsHurt) is > 0 and var hurt) parts.Add($"{hurt} HURT");
        var me = FleetMe;
        if (rows.Count(row => FleetDeckModel.OffShard(row, me)) is > 0 and var away) parts.Add($"{away} OFF SHARD");
        return string.Join(" · ", parts);
    }

    private static void Place(Canvas host, UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, Math.Round(x));
        Canvas.SetTop(element, Math.Round(y));
        host.Children.Add(element);
    }

    private void RenderFleetDeck(Canvas host, PanelElement item)
    {
        host.Children.Clear();
        var rows = _joinedFleet?.Telemetry ?? [];
        if (rows.Count == 0)
        {
            host.Children.Add(MakeText(FleetSummary(), item.FontSize, "muted", false));
            return;
        }

        var model = FleetDeckModel.Build(rows, ViewerName, item.Own);
        System.Windows.Automation.AutomationProperties.SetName(host, FleetSummary());
        double font = item.FontSize;
        double strip = model.OffShip.Count > 0 ? Math.Round(font * 2.3) : 0;
        double area = item.Height - strip - (strip > 0 ? Math.Round(font * 0.5) : 0);
        var (shown, hidden) = FleetDeckModel.Limit(model.Hulls.Count, item.Limit);
        int cells = shown + (hidden > 0 ? 1 : 0);
        if (cells > 0)
        {
            // The plate under a ring is sized for the largest text first. When the rings come out small their
            // text is smaller too, so the grid is worked out again with the room that frees.
            double plate = Math.Round(font * PlateLines);
            // The grid keeps a little clear of both edges, so a shield reading beside the first or last ring is whole.
            double inset = Math.Round(font * 0.9), width = Math.Max(1, item.Width - inset * 2);
            var (columns, _, ring) = FleetDeckModel.Grid(cells, width, area, plate, area - plate);
            plate = Math.Round(Math.Clamp(ring * 0.085, 13, font) * PlateLines);
            (columns, _, ring) = FleetDeckModel.Grid(cells, width, area, plate, area - plate);
            int gridRows = (cells + columns - 1) / columns;
            if (ring >= 40)
            {
                // A few hulls keep to the left at a comfortable pitch; a full grid uses the whole width.
                double cellWidth = Math.Min(width / columns, ring * 1.5), cellHeight = area / gridRows;
                for (int index = 0; index < cells; index++)
                {
                    double left = inset + index % columns * cellWidth, top = index / columns * cellHeight + Math.Max(0, (cellHeight - ring - plate) / 2);
                    if (index < shown) AddDeckHull(host, model, model.Hulls[index], left, top, cellWidth, ring, font);
                    else AddDeckOverflow(host, item, model.Hulls.Skip(shown).ToArray(), left, top, cellWidth, ring, font);
                }
            }
        }
        if (strip > 0) AddOffShipStrip(host, model, item.Height - strip, item.Width, strip, font);
    }

    // The plate under a ring: the hull's name, where it is with its hull level, then fuel and warning lights.
    private const double PlateLines = 4.0;

    private void AddDeckHull(Canvas host, DeckModel model, DeckHull hull, double left, double top, double cellWidth, double ring, double font)
    {
        bool full = ring >= 280;
        double centreX = left + cellWidth / 2, centreY = top + ring / 2;
        double nameFont = Math.Round(Math.Clamp(ring * 0.085, 13, font)), subFont = Math.Round(nameFont * 0.8);
        double pinFont = Math.Round(Math.Clamp(ring * 0.075, 12, font * 0.9));
        var palette = _template.Palette(null, hull.ShipClass);

        // The arcs are drawn a little inside the cell so a reading beside them stays clear of the next hull.
        double arcs = Math.Round(ring * (ring < 170 ? 0.76 : 0.8));
        var faces = hull.Faces;
        if (faces.Count == 0)
            Place(host, new Ellipse { Width = arcs, Height = arcs, Stroke = BrushFrom("line"), StrokeThickness = 2, StrokeDashArray = [3, 3] },
                centreX - arcs / 2, centreY - arcs / 2);
        else
        {
            var shield = new ShieldFaceRing(ShieldBrush, Math.Round(Math.Clamp(ring * 0.075, 11, 20)), _template.Font)
            {
                Width = arcs, Height = arcs, IsHitTestVisible = false, ReadingsBelow = full ? 0.995 : 0.5, ReadingsOutside = true,
            };
            shield.SetFaces(faces);
            Place(host, shield, centreX - arcs / 2, centreY - arcs / 2);
        }

        double art = ring * 0.62;
        var tint = ((SolidColorBrush)BrushFrom(palette.GetValueOrDefault("art", "art"))).Color;
        var image = new ShipTopView(tint) { Width = art, Height = art, Stretch = Stretch.Uniform, IsHitTestVisible = false, Outline = true };
        image.SetShip(hull.ShipClass);
        Place(host, image, centreX - art / 2, centreY - art / 2);

        // Pins run down the hull, a little right of centre so the ship shows beside them, and inside the
        // arcs where they fit. A crew too large for the ring ends in a count. Small rings leave out the
        // detail beside a name, since the pin's colour already says fit, hurt or down.
        double step = Math.Round(pinFont * 1.7) + 2;
        int room = Math.Max(1, (int)(arcs * 1.1 / step));
        var crew = hull.Crew.Count > room ? hull.Crew.Take(room - 1).ToArray() : hull.Crew;
        int lines = crew.Count + (crew.Count < hull.Crew.Count ? 1 : 0);
        var pins = crew.Select(member => CrewPin(member, ReferenceEquals(member, model.Me), pinFont, full, brief: ring < 170)).ToArray();
        double widest = 0;
        foreach (var pin in pins)
        {
            pin.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            widest = Math.Max(widest, pin.DesiredSize.Width);
        }
        double pinLeft = Math.Max(left + 2, Math.Min(centreX - ring * 0.1, centreX + arcs / 2 - 6 - widest)), pinTop = centreY - lines * step / 2;
        foreach (var pin in pins)
        {
            Place(host, pin, pinLeft, pinTop);
            pinTop += step;
        }
        if (crew.Count < hull.Crew.Count)
            Place(host, MakeText($"+{hull.Crew.Count - crew.Count} MORE", pinFont, "muted", true), pinLeft + pinFont, pinTop + 2);

        // The plate under the ring: maker badge and hull name, then where it is and its hull level.
        // Long names and places are cut short so a plate never runs into the next one.
        double plateWidth = Math.Max(40, cellWidth - 12);
        var unbounded = new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity);
        var name = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        var maker = hull.ShipClass?.Split('_')[0] ?? "";
        double badgeWidth = 0;
        if (hull.ShipClass?.Contains('_') == true && maker.Length is >= 2 and <= 5)
        {
            var badge = new Border
            {
                Background = BrushFrom(palette.GetValueOrDefault("maker", palette["accent"])), Child = MakeText(maker.ToUpperInvariant(), subFont, "background", true),
                Padding = new Thickness(subFont * 0.35, 0, subFont * 0.35, 0), Margin = new Thickness(0, 0, subFont * 0.5, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            badge.Measure(unbounded);
            badgeWidth = badge.DesiredSize.Width;
            name.Children.Add(badge);
        }
        var ship = MakeText((ShipCatalog.Find(hull.ShipClass)?.Name ?? hull.ShipClass ?? "UNKNOWN SHIP").ReplaceLineEndings(" ").ToUpperInvariant(),
            nameFont, hull.Own ? "accent" : "text", true);
        ship.MaxWidth = Math.Max(20, plateWidth - badgeWidth);
        name.Children.Add(ship);

        var detail = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        var level = MakeText("", subFont, "muted", false);
        if (hull.Hull is double health)
        {
            level.Inlines.Add(new Run(hull.Where.Length > 0 ? " · HULL " : "HULL "));
            level.Inlines.Add(new Run($"{Math.Clamp(health, 0, 1) * 100:0}")
            {
                FontWeight = FontWeights.Bold, Foreground = BrushFrom(health < 0.3 ? "danger" : health < 0.6 ? "warning" : "text"),
            });
        }
        level.Measure(unbounded);
        if (hull.Where.Length > 0)
        {
            var where = MakeText(hull.Where.ReplaceLineEndings(" ").ToUpperInvariant(), subFont, "muted", false);
            where.MaxWidth = Math.Max(20, plateWidth - level.DesiredSize.Width);
            detail.Children.Add(where);
        }
        detail.Children.Add(level);
        // Third line: fuel, then the lit warning lights. Lights that are badly lit share one red tag and the
        // rest one amber tag, being hit and missiles first. Lights the plate has no room to name become a count.
        var state = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Center };
        var fuel = MakeText("", subFont, "muted", false);
        void Fuel(string label, double? amount)
        {
            if (amount is not double ratio || !double.IsFinite(ratio)) return;
            fuel.Inlines.Add(new Run((fuel.Inlines.Count > 0 ? " · " : "") + label + " "));
            fuel.Inlines.Add(new Run($"{Math.Clamp(ratio, 0, 1) * 100:0}")
            {
                FontWeight = FontWeights.Bold, Foreground = BrushFrom(ratio < 0.15 ? "danger" : ratio < 0.3 ? "warning" : "text"),
            });
        }
        Fuel("H2", hull.Hydrogen);
        Fuel("QT", hull.QuantumFuel);
        fuel.Measure(unbounded);
        double used = fuel.Inlines.Count > 0 ? fuel.DesiredSize.Width : 0;
        if (used > 0) state.Children.Add(fuel);
        Border Tag(string text, bool major) => new()
        {
            Background = BrushFrom(major ? "danger" : "warning"), Child = MakeText(text, subFont, "background", true),
            Padding = new Thickness(subFont * 0.3, 0, subFont * 0.3, 0), Margin = new Thickness(subFont * 0.5, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var alerts = hull.Alerts.OrderByDescending(alert => alert.Major).ToArray();
        for (int named = alerts.Length; named >= 0 && alerts.Length > 0; named--)
        {
            var tags = alerts.Take(named).GroupBy(alert => alert.Major)
                .Select(group => Tag(string.Join(" ", group.Select(alert => alert.Light.ToUpperInvariant())), group.Key)).ToList();
            if (named < alerts.Length) tags.Add(Tag($"+{alerts.Length - named}", alerts.Skip(named).Any(alert => alert.Major)));
            double width = used;
            foreach (var tag in tags)
            {
                tag.Measure(unbounded);
                width += tag.DesiredSize.Width;
            }
            if (width > plateWidth && named > 0) continue;
            foreach (var tag in tags) state.Children.Add(tag);
            break;
        }

        var plate = new StackPanel { Width = plateWidth, IsHitTestVisible = false };
        plate.Children.Add(name);
        plate.Children.Add(detail);
        plate.Children.Add(state);
        Place(host, plate, left + (cellWidth - plateWidth) / 2, top + ring + 4);
    }

    private void AddDeckOverflow(Canvas host, PanelElement item, IReadOnlyList<DeckHull> rest, double left, double top, double cellWidth, double ring, double font)
    {
        double width = Math.Min(cellWidth * 0.86, ring), height = ring * 0.92;
        double small = Math.Round(Math.Clamp(ring * 0.085, 13, font));
        int attention = rest.Count(hull => hull.Trouble > 0);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        void Line(string text, double size, string colour, bool bold)
        {
            var line = MakeText(text, size, colour, bold);
            line.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            lines.Children.Add(line);
        }
        Line($"+{rest.Count}", Math.Round(small * 2.4), "text", true);
        Line("MORE HULLS", small, "text", false);
        Line($"{rest.Sum(hull => hull.Crew.Count)} ABOARD", small, "muted", false);
        Line(attention > 0 ? $"{attention} NEED A LOOK" : "ALL FIT", small, attention > 0 ? "warning" : "text", true);

        var tile = new Grid { Width = width, Height = height };
        tile.Children.Add(new Rectangle { Stroke = BrushFrom("muted"), StrokeThickness = 2, StrokeDashArray = [3, 3] });
        tile.Children.Add(lines);
        if (_state?.Pages.FirstOrDefault(page => page.Id == item.Page) is { } target)
        {
            var open = new System.Windows.Controls.Button
            {
                Tag = target, Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0), Template = FlatButton,
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            System.Windows.Automation.AutomationProperties.SetName(open, $"{rest.Count} more hulls. Open {target.Title}");
            open.Click += (_, _) => SelectPage(target);
            tile.Children.Add(open);
        }
        Place(host, tile, left + (cellWidth - width) / 2, top + (ring - height) / 2);
    }

    private void AddOffShipStrip(Canvas host, DeckModel model, double top, double width, double height, double font)
    {
        double pinFont = Math.Round(font * 0.8);
        Place(host, new Rectangle { Width = width, Height = height, Stroke = BrushFrom("muted"), StrokeThickness = 2, StrokeDashArray = [3, 3], IsHitTestVisible = false }, 0, top);
        var label = MakeText("OFF SHIP", pinFont, "muted", false);
        label.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        Place(host, label, font * 0.6, top + (height - label.DesiredSize.Height) / 2);

        double x = font * 0.6 + label.DesiredSize.Width + font, pinTop = top + (height - Math.Round(pinFont * 1.7)) / 2;
        double reserve = pinFont * 7;
        int placed = 0;
        foreach (var member in model.OffShip)
        {
            var pin = CrewPin(member, ReferenceEquals(member, model.Me), pinFont, full: false, member.Locomotion == "eva" ? "EVA" : "ON FOOT");
            pin.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            bool last = placed == model.OffShip.Count - 1;
            if (x + pin.DesiredSize.Width > width - (last ? font * 0.6 : reserve)) break;
            Place(host, pin, x, pinTop);
            x += pin.DesiredSize.Width + pinFont * 0.5;
            placed++;
        }
        if (placed < model.OffShip.Count)
        {
            var more = MakeText($"+{model.OffShip.Count - placed} MORE", pinFont, "muted", true);
            more.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Place(host, more, x + pinFont * 0.3, top + (height - more.DesiredSize.Height) / 2);
        }
    }
}
