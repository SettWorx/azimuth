using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Rectangle = System.Windows.Shapes.Rectangle;
using FleetLink.Contracts;

namespace StarCitizenMobiGlass.App;

// <fleetMap>: where the viewer and their fleet are, as round plates read left to right. Each plate
// enlarges the ringed place on the one before, down to the body the viewer is on. Every occupied
// place gets a tag beside its plate listing the hulls there and the people off ship. Jumps are a
// marker on a straight track. People with no known position sit in a strip underneath.
// The viewer's place comes from their own game, so the map needs no fleet. With nobody else to list
// there are no tags: the plates take the room and the viewer's place is named on the plate itself.
// view="choice" lets the page's buttons pick the view: following the viewer, every system, or one system.
public sealed partial class MfdPanelWindow
{
    private readonly List<(Canvas Host, PanelElement Element)> _fleetMaps = [];
    private string? _mapSystem;
    private string _mapView = "track";

    // What a map was last drawn from. The fleet's rows and the map file are compared as the same objects.
    private sealed record MapDrawn(object? Fleet, object? Data, string Own, string View);

    private void AddFleetMap(PanelElement item)
    {
        var host = new Canvas { Width = item.Width, Height = item.Height, ClipToBounds = true, IsHitTestVisible = false };
        Canvas.SetLeft(host, item.X);
        Canvas.SetTop(host, item.Y);
        _canvas.Children.Add(host);
        _fleetMaps.Add((host, item));
        RenderFleetMap(host, item);
    }

    private void RenderFleetMap(Canvas host, PanelElement item)
    {
        double font = item.FontSize;
        var data = MapData.Load(item.Source);
        var own = _snapshot?.AsMember(ViewerName ?? "YOU");
        var rows = FleetMapModel.WithViewer(_joinedFleet?.Telemetry ?? [], own);
        // Telemetry arrives many times a second. The map is drawn again only when something on it has changed,
        // or once a second while a jump is counting down.
        var jump = own?.Jump;
        string view = item.View.Equals("choice", StringComparison.OrdinalIgnoreCase) ? _mapView : item.View;
        var drawn = new MapDrawn(_joinedFleet?.Telemetry, data, string.Join('|', own?.Name, own?.Place is { } path ? string.Join('/', path) : "",
            own?.Ship, own?.Locomotion, own?.Health is double health ? Math.Round(health * 100) : null, jump?.State, jump?.Start, jump?.Destination,
            jump?.Progress is double progress ? Math.Round(progress * 200) : null,
            rows.Any(row => row.Jump?.EtaAt is not null) ? DateTimeOffset.UtcNow.ToUnixTimeSeconds() : null), view);
        if (drawn.Equals(host.Tag)) return;
        host.Tag = drawn;
        host.Children.Clear();
        if (data is null)
        {
            host.Children.Add(MakeText("Map data not found", font, "muted", false));
            return;
        }

        var model = FleetMapModel.Build(data, rows, own?.Name ?? ViewerName, _mapSystem, view);
        if (model.Plates.Count > 0 && model.Plates[0].Chained) _mapSystem = model.Plates[0].Title;
        double strip = model.Unknown.Count > 0 ? Math.Round(font * 2.5) : 0;
        double area = item.Height - strip - (strip > 0 ? Math.Round(font * 0.5) : 0);
        // Tags list who is where. With nobody but the viewer on the map there is nothing to list.
        bool tagged = rows.Any(row => !ReferenceEquals(row, model.Me));
        // A limit keeps the plates nearest the viewer. Where the system leads, that is the system and the planet they are bound for.
        var plates = item.Limit <= 0 ? model.Plates : !model.Lead ? model.Plates.TakeLast(item.Limit).ToArray()
            : [model.Plates[0], .. model.Plates.Skip(1).Where(plate => plate.Title == model.Bound).Take(item.Limit - 1)];
        if (model.Lead && item.Limit <= 0 && plates.Count > 1)
        {
            // The system as large as the height allows, and its planets in a grid beside it, as large as they can all be.
            double leadSize = Math.Floor(area - Math.Round(font * 2.7) - 4);
            double leadWidth = Math.Min(item.Width * 0.6, leadSize + font * 2 + (tagged ? font * 25 : 0));
            AddMapPlate(host, model, plates[0], new Rect(0, 0, leadWidth, area), font, tagged, false);
            int count = plates.Count - 1, lines = 1;
            double Fit(int deep) => Math.Min((item.Width - leadWidth) / Math.Ceiling(count / (double)deep) - font * 1.5, area / deep - Math.Round(font * 2.7) - 6);
            for (int deep = 2; deep <= 3; deep++)
                if (Fit(deep) > Fit(lines)) lines = deep;
            int across = (int)Math.Ceiling(count / (double)lines);
            // The grid sits in the middle of the height it does not need.
            double wide = (item.Width - leadWidth) / across, tall = Math.Min(area / lines, Math.Floor(Fit(lines)) + Math.Round(font * 2.7) + 6);
            double down = Math.Floor((area - tall * lines) / 2);
            for (int index = 0; index < count; index++)
                AddMapPlate(host, model, plates[index + 1], new Rect(leadWidth + index % across * wide, down + index / across * tall, wide, tall), font, false, false);
        }
        else if (plates.Count > 0)
        {
            double column = item.Width / plates.Count;
            for (int index = 0; index < plates.Count; index++)
                AddMapPlate(host, model, plates[index], new Rect(index * column, 0, column, area), font, tagged,
                    index > 0 && plates[index].Chained && plates[index].Level > 0);
        }
        if (strip > 0) AddUnknownStrip(host, model, item.Height - strip, item.Width, strip, font);
    }

    // One plate in its cell. Tagged plates keep a column beside them for the tags. Untagged ones fill the cell
    // and name occupied places on the plate. A lettered plate's heading carries the letter of the ring it enlarges.
    private void AddMapPlate(Canvas host, MapModel model, MapPlate plate, Rect cell, double font, bool tagged, bool lettered)
    {
        int index = plate.Level;
        double left = cell.X, top = cell.Y, column = cell.Width, height = cell.Height;
        double small = Math.Round(font * 0.8), head = Math.Round(font * (plate.Caption.Length > 0 ? 2.7 : 1.6));
        double size = Math.Floor(Math.Min(height - head - 4, tagged ? column * 0.57 : column - font * 1.5)), radius = size / 2;
        if (radius < 40) return;
        // A plate with room to spare beside it sits in the middle of its cell.
        if (!tagged && column > size + font * 6) left += Math.Floor((column - size) / 2);
        head += top;
        double centreX = left + radius + 2, centreY = head + radius + 2;
        System.Windows.Point At(double x, double y) => new(centreX + x * radius, centreY + y * radius);
        void Circle(double x, double y, double r, string? fill, string? stroke, double thickness = 1, bool dash = false)
        {
            var shape = new Ellipse
            {
                Width = r * 2, Height = r * 2, Fill = fill is null ? null : BrushFrom(fill), Stroke = stroke is null ? null : BrushFrom(stroke),
                StrokeThickness = thickness, StrokeDashArray = dash ? [3, 3] : null,
            };
            Place(host, shape, x - r, y - r);
        }
        void Stroke(System.Windows.Point from, System.Windows.Point to, string colour, double thickness = 1, bool dash = false) =>
            host.Children.Add(new Line
            {
                X1 = from.X, Y1 = from.Y, X2 = to.X, Y2 = to.Y, Stroke = BrushFrom(colour), StrokeThickness = thickness,
                StrokeDashArray = dash ? [4, 4] : null,
            });

        // Heading: the letter that ties this plate to the ringed place on the one before, its name, and what it shows.
        double titleLeft = left + 2;
        if (lettered)
        {
            var letter = new Border
            {
                Background = BrushFrom("accent"), Child = MakeText(((char)('A' + index - 1)).ToString(), font, "onAccent", true),
                Padding = new Thickness(font * 0.3, 0, font * 0.3, 0),
            };
            letter.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Place(host, letter, titleLeft, top + 2);
            titleLeft += letter.DesiredSize.Width + font * 0.5;
        }
        var title = MakeText(plate.Title.ToUpperInvariant(), Math.Round(font * 1.15), "text", true);
        title.MaxWidth = Math.Max(40, cell.Right - titleLeft - 8);
        Place(host, title, titleLeft, top);
        if (plate.Caption.Length > 0)
        {
            var caption = MakeText(plate.Caption, small, "muted", false);
            caption.MaxWidth = Math.Max(40, cell.Right - left - 8);
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            Place(host, caption, left + 2, top + Math.Round(font * 1.55));
        }

        // The plate itself: its edge, belts, orbits and the star or body at the centre.
        Circle(centreX, centreY, radius, null, "line", 2);
        foreach (var (inner, outer) in plate.Belts)
        {
            var belt = new Ellipse
            {
                Width = radius * (inner + outer), Height = radius * (inner + outer), Stroke = BrushFrom(Role("faint", "line")),
                StrokeThickness = Math.Max(2, radius * (outer - inner)), Opacity = 0.5,
            };
            Place(host, belt, centreX - belt.Width / 2, centreY - belt.Height / 2);
        }
        foreach (var orbit in plate.Orbits.Where(orbit => orbit is > 0.02 and < 1))
            Circle(centreX, centreY, radius * orbit, null, Role("faint", "line"));
        if (index == 2) Circle(centreX, centreY, radius * plate.Body, "surface", "line", 2);
        else Circle(centreX, centreY, Math.Max(5, radius * plate.Body), index == 0 ? "text" : "surface", index == 0 ? null : "line", 2);

        // What is drawn so far is remembered, so that names can be kept clear of it.
        var taken = new List<Rect>();
        static Rect Square(System.Windows.Point at, double half) => new(at.X - half, at.Y - half, half * 2, half * 2);
        // A name may run past the plate's edge into the corner beside it, but not into the next plate or the tags.
        var frame = new Rect(left + 2, head, size + font, size + 4);
        bool Fits(Rect box) => frame.Contains(box);

        // Jumps: a straight track, solid behind the marker and dashed ahead of it.
        var tags = new List<(System.Windows.Point Anchor, string Title, string Note, IReadOnlyList<FleetMemberTelemetry> People, bool Mine)>();
        var bounds = new List<(Border Label, Rect At)>();
        foreach (var jump in plate.Transits)
        {
            var from = At(jump.FromX, jump.FromY);
            var to = At(jump.ToX, jump.ToY);
            var now = new System.Windows.Point(from.X + (to.X - from.X) * jump.Progress, from.Y + (to.Y - from.Y) * jump.Progress);
            Stroke(from, now, "warning", 2);
            Stroke(now, to, "warning", 2, dash: true);
            double half = Math.Max(6, font * 0.4);
            Place(host, new Rectangle
            {
                Width = half * 2, Height = half * 2, Fill = BrushFrom("warning"),
                RenderTransform = new RotateTransform(45, half, half),
            }, now.X - half, now.Y - half);
            string note = jump.EtaAt is long eta && eta - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() is > 0 and var remaining
                ? $"QT {remaining / 60000}:{remaining / 1000 % 60:00}" : "QT";
            taken.Add(Square(now, half + 3));
            if (tagged)
            {
                tags.Add((now, $"→ {jump.Destination.ToUpperInvariant()}", note, jump.People, jump.People.Any(member => ReferenceEquals(member, model.Me))));
                continue;
            }
            // Without tags the jump is named beside its marker, on a backing so the places under it do not show through.
            var bound = new Border
            {
                Background = BrushFrom("background"), Padding = new Thickness(4, 0, 4, 0),
                Child = MakeText($"→ {jump.Destination.ToUpperInvariant()} · {note}", small, "warning", true),
            };
            bound.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double boundWide = bound.DesiredSize.Width, boundTall = bound.DesiredSize.Height;
            var boundAt = new Rect[]
            {
                new(now.X - boundWide / 2, now.Y - half - 6 - boundTall, boundWide, boundTall), new(now.X - boundWide / 2, now.Y + half + 6, boundWide, boundTall),
                new(now.X + half + 8, now.Y - boundTall / 2, boundWide, boundTall), new(now.X - half - 8 - boundWide, now.Y - boundTall / 2, boundWide, boundTall),
            }.Where(Fits).DefaultIfEmpty(new Rect(Math.Max(frame.Left, Math.Min(now.X - boundWide / 2, frame.Right - boundWide)), now.Y - half - 6 - boundTall, boundWide, boundTall)).First();
            bounds.Add((bound, boundAt));
            taken.Add(boundAt);
        }

        // Places. An occupied one is bright and tagged, the enlarged one is ringed and lettered, planets,
        // moons, jump points and stations are named, and the rest are faint so the plate keeps its
        // shape without competing with the fleet. The smaller places are given their names afterwards
        // wherever there is room.
        if (index < 2) taken.Add(Square(new(centreX, centreY), Math.Max(5, radius * plate.Body) + 3));
        var unnamed = new List<(MapMark Mark, System.Windows.Point Point, double Dot)>();
        foreach (var mark in plate.Marks)
        {
            var point = At(mark.X, mark.Y);
            bool centre = Math.Abs(mark.X) < 0.001 && Math.Abs(mark.Y) < 0.001, occupied = mark.People.Count > 0;
            bool mine = mark.People.Any(member => ReferenceEquals(member, model.Me));
            double dot = occupied ? Math.Max(5, font * 0.32) : mark.Named ? Math.Max(4, font * 0.24) : mark.Optional ? Math.Max(3, font * 0.17) : 2.5;
            string tone = mine ? "accent" : occupied || mark.Enlarged ? "text" : mark.Named || mark.Optional ? "muted" : "line";
            // A jump point is a ring, so it does not read as somewhere to land.
            if (mark.Kind == "gateway" && !occupied) Circle(point.X, point.Y, dot + 1, "background", tone, 2);
            else if (!centre || index == 2) Circle(point.X, point.Y, dot, tone, null);
            if (!centre) taken.Add(Square(point, dot + 2));
            if (mark.Enlarged)
            {
                double ring = Math.Max(dot + 8, centre ? Math.Max(5, radius * plate.Body) + 7 : 0);
                Circle(point.X, point.Y, ring, null, "accent", 2, dash: true);
                var letter = new Border
                {
                    Background = BrushFrom("accent"), Child = MakeText(((char)('A' + index)).ToString(), small, "onAccent", true),
                    Padding = new Thickness(small * 0.3, 0, small * 0.3, 0),
                };
                Place(host, letter, point.X - small * 0.55, point.Y - ring - small * 1.5);
                taken.Add(Square(point, ring + 1));
                taken.Add(new Rect(point.X - small * 0.7, point.Y - ring - small * 1.5, small * 1.4, small * 1.5));
            }
            if (occupied ? !tagged : mark.Named)
            {
                // Names sit on the side towards the middle of the plate so they stay inside its edge.
                // Without tags an occupied place is named here too. In the middle of a body's own plate that name is the heading's, so it says who.
                var label = MakeText(occupied && centre && index == 2 ? mine ? "YOU" : $"{mark.People.Count} HERE" : mark.Label.ToUpperInvariant(), small,
                    mine ? "accent" : mark.Enlarged || occupied ? "text" : "muted", mark.Enlarged || occupied);
                label.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                double gap = (mark.Enlarged ? dot + 10 : dot) + 5;
                // The ringed place is named underneath, clear of the letter above it.
                bool under = centre || mark.Enlarged;
                // Close to the middle that side holds the star or the body, so the name goes outwards there.
                bool inwards = Math.Sqrt(mark.X * mark.X + mark.Y * mark.Y) > 0.45 ? mark.X > 0.15 : mark.X < 0;
                double wide = label.DesiredSize.Width, tall = label.DesiredSize.Height;
                double x = under ? point.X - wide / 2 : inwards ? point.X - gap - wide : point.X + gap;
                double y = centre && index == 2 ? point.Y + dot + 4 : centre ? point.Y + Math.Max(5, radius * plate.Body) + (mark.Enlarged ? 10 : 3)
                    : under ? point.Y + dot + 12 : point.Y - tall / 2;
                // Its usual side unless that covers something already drawn and another side is clear.
                var spot = new Rect(x, y, wide, tall);
                if (!under && taken.Any(spot.IntersectsWith))
                    spot = new Rect[]
                    {
                        new(inwards ? point.X + gap : point.X - gap - wide, y, wide, tall),
                        new(point.X - wide / 2, point.Y + gap, wide, tall), new(point.X - wide / 2, point.Y - gap - tall, wide, tall),
                    }.Where(other => Fits(other) && !taken.Any(other.IntersectsWith)).DefaultIfEmpty(spot).First();
                Place(host, label, spot.X, spot.Y);
                taken.Add(Rect.Inflate(spot, 5, 1));
            }
            else if (!occupied && mark.Optional) unnamed.Add((mark, point, dot));
            if (occupied && tagged)
                tags.Add((point, mark.Name.ToUpperInvariant(), mine ? "YOU ARE HERE" : mark.Detail.Length > 0 ? mark.Detail.ToUpperInvariant()
                    : mark.Kind is "planet" or "moon" && index < 2 ? "" : KindName(mark.Kind), mark.People, mine));
        }

        // The smaller places, most useful kinds first. A name that would cover another, or leave the plate's frame, is left off.
        double tiny = Math.Round(font * 0.7);
        foreach (var (mark, point, dot) in unnamed.OrderBy(item => Array.IndexOf(MapLabelOrder, item.Mark.Kind) is >= 0 and var rank ? rank : 99)
            .ThenBy(item => item.Mark.Label, StringComparer.Ordinal))
        {
            var label = MakeText(mark.Label.ToUpperInvariant(), tiny, "muted", false);
            label.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double wide = label.DesiredSize.Width, tall = label.DesiredSize.Height, gap = dot + 4;
            Rect right = new(point.X + gap, point.Y - tall / 2, wide, tall), leftward = new(point.X - gap - wide, point.Y - tall / 2, wide, tall);
            Rect[] spots =
            [
                mark.X > 0 ? leftward : right, mark.X > 0 ? right : leftward,
                new(point.X - wide / 2, point.Y + gap - 2, wide, tall), new(point.X - wide / 2, point.Y - gap + 2 - tall, wide, tall),
            ];
            foreach (var spot in spots)
            {
                if (!Fits(spot) || taken.Any(spot.IntersectsWith)) continue;
                Place(host, label, spot.X, spot.Y);
                taken.Add(Rect.Inflate(spot, 5, 1));
                break;
            }
        }

        foreach (var (label, at) in bounds) Place(host, label, at.X, at.Y);

        // A plate on its own has the whole width beside it. Its tags stay the width they have beside three.
        double tagLeft = left + size + font * 1.6;
        if (tagged) AddMapTags(host, model, tags, tagLeft, Math.Min(left + column - font * 0.6, tagLeft + font * 24), head, top + height, font);
    }

    // Who gets a name first when there is not room for all, as on the KFSC site's map.
    private static readonly string[] MapLabelOrder = ["planet", "city", "moon", "station", "gateway", "lpoint", "outpost", "poi"];

    private static string KindName(string kind) => kind switch
    {
        "city" => "LANDING ZONE", "station" => "STATION", "gateway" => "JUMP POINT", "lpoint" => "LAGRANGE POINT", "outpost" => "OUTPOST",
        "cluster" => "MINING BASE", "array" => "COMM ARRAY", "planet" => "ON OR NEAR", "moon" => "ON OR NEAR", _ => "",
    };

    // One tag per occupied place, stacked in the column beside the plate and joined to its place by a line.
    private void AddMapTags(Canvas host, MapModel model,
        List<(System.Windows.Point Anchor, string Title, string Note, IReadOnlyList<FleetMemberTelemetry> People, bool Mine)> tags,
        double left, double right, double top, double bottom, double font)
    {
        if (tags.Count == 0 || right - left < 80) return;
        tags.Sort((a, b) => a.Anchor.Y.CompareTo(b.Anchor.Y));
        double width = right - left, rowFont = Math.Round(font * 0.84), rowHeight = Math.Round(rowFont * 1.5), headHeight = Math.Round(font * 1.5);
        double gap = Math.Round(font * 0.6), frame = Math.Round(font * 0.5);
        // Rows are shared out so every tag shows at least one, and a tag that needs fewer leaves its share to the others.
        var wanted = tags.Select(tag => MapRows(tag.People, model, int.MaxValue).Count).ToArray();
        int budget = Math.Max(tags.Count, (int)((bottom - top - tags.Count * (headHeight + frame + gap) + gap) / rowHeight));
        var allowed = new int[tags.Count];
        for (int spare = budget, pass = 0; spare > 0 && pass < 40; pass++)
        {
            bool gave = false;
            for (int index = 0; index < tags.Count && spare > 0; index++)
                if (allowed[index] < wanted[index]) { allowed[index]++; spare--; gave = true; }
            if (!gave) break;
        }

        var built = tags.Select((tag, index) => MapRows(tag.People, model, Math.Max(1, allowed[index]))).ToArray();
        var heights = built.Select(list => headHeight + frame + list.Count * rowHeight).ToArray();
        var tops = FleetMapModel.Stack(tags.Select((tag, index) => (tag.Anchor.Y - headHeight / 2, heights[index])).ToArray(), top, bottom, gap);
        for (int index = 0; index < tags.Count; index++)
        {
            var (anchor, title, note, _, mine) = tags[index];
            double y = Math.Round(tops[index]);
            string edge = mine ? "accent" : "text";
            // The line leaves the place, then runs level into the tag's top edge.
            double elbow = left - font * 0.8;
            host.Children.Add(new Polyline
            {
                Points = [anchor, new System.Windows.Point(elbow, y + 1), new System.Windows.Point(left, y + 1)],
                Stroke = BrushFrom(mine ? "accent" : "line"), StrokeThickness = 1.5,
            });
            Place(host, new Border { Width = width, Height = heights[index], Background = BrushFrom("background"), BorderBrush = BrushFrom(Role("faint", "line")), BorderThickness = new Thickness(1) }, left, y);
            Place(host, new Rectangle { Width = width, Height = 2, Fill = BrushFrom(edge) }, left, y);

            // The place's name comes first. The note beside it is dropped when both do not fit.
            var unbounded = new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity);
            var noteText = MakeText(note, Math.Round(rowFont * 0.9), mine ? "accent" : "muted", false);
            noteText.Measure(unbounded);
            var name = MakeText(title, font, mine ? "accent" : "text", true);
            name.Measure(unbounded);
            bool both = note.Length > 0 && name.DesiredSize.Width + noteText.DesiredSize.Width + font * 0.5 <= width - frame * 2;
            name.MaxWidth = Math.Max(30, width - frame * 2);
            Place(host, name, left + frame, y + 4);
            if (both) Place(host, noteText, left + width - frame - noteText.DesiredSize.Width, y + 4 + (font - rowFont * 0.9));

            double rowTop = y + headHeight + 2;
            foreach (var row in built[index])
            {
                double textLeft = left + frame;
                if (row.Bar is { } bar)
                {
                    Place(host, new Rectangle { Width = 5, Height = rowHeight - 6, Fill = BrushFrom(bar) }, left + frame, rowTop + 3);
                    textLeft += 11;
                }
                else if (row.Dot is { } dot)
                {
                    double d = Math.Round(rowFont * 0.75);
                    Place(host, new Ellipse { Width = d, Height = d, Fill = BrushFrom(dot) }, left + frame, rowTop + (rowHeight - d) / 2);
                    textLeft += d + 6;
                }
                // What is wrong with a hull is kept whole at the right, and the names give way to it.
                double flagWidth = 0;
                if (row.Flag is var (flagText, flagColour))
                {
                    var flag = MakeText(flagText, rowFont, flagColour, true);
                    flag.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                    flagWidth = flag.DesiredSize.Width + rowFont * 0.6;
                    Place(host, flag, left + width - frame - flag.DesiredSize.Width, rowTop + 1);
                }
                var line = MakeText("", rowFont, row.Colour, false);
                line.MaxWidth = Math.Max(20, left + width - frame - textLeft - flagWidth);
                foreach (var (text, bold, colour) in row.Parts)
                    line.Inlines.Add(new Run(text) { FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, Foreground = BrushFrom(colour ?? row.Colour) });
                Place(host, line, textLeft, rowTop + 1);
                rowTop += rowHeight;
            }
        }
    }

    private sealed record MapRow(string? Bar, string? Dot, string Colour, IReadOnlyList<(string Text, bool Bold, string? Colour)> Parts)
    {
        public (string Text, string Colour)? Flag { get; init; }
    }

    // What a tag lists: each hull with who leads it and how many more are aboard, then people off ship.
    // Anyone down or hurt gets a row of their own. The fit share one row. Past the limit the rest are counted.
    private List<MapRow> MapRows(IReadOnlyList<FleetMemberTelemetry> people, MapModel model, int limit)
    {
        var deck = FleetDeckModel.Build(people, model.Me?.Name, "first");
        var rows = new List<MapRow>();
        foreach (var hull in deck.Hulls)
        {
            var palette = _template.Palette(null, hull.ShipClass);
            var ship = (ShipCatalog.Find(hull.ShipClass)?.Name ?? hull.ShipClass ?? "SHIP").ReplaceLineEndings(" ").ToUpperInvariant();
            var parts = new List<(string, bool, string?)>
            {
                (ship + " ", false, null), (hull.Own ? "YOU" : hull.Crew[0].Name.ReplaceLineEndings(" ").ToUpperInvariant(), true, null),
            };
            if (hull.Crew.Count > 1) parts.Add(($" +{hull.Crew.Count - 1}", false, null));
            (string, string)? flag = hull.Down > 0 ? ($"{hull.Down} DOWN", "danger") : hull.Hurt > 0 ? ($"{hull.Hurt} HURT", "warning")
                : hull.Hull is < 0.6 and double level ? ($"HULL {level * 100:0}", level < 0.3 ? "danger" : "warning") : null;
            rows.Add(new MapRow(palette.GetValueOrDefault("maker", "muted"), null, hull.Own ? "accent" : "text", parts) { Flag = flag });
        }
        foreach (var member in deck.OffShip.Where(member => FleetDeckModel.IsDown(member) || FleetDeckModel.IsHurt(member) || ReferenceEquals(member, model.Me)))
        {
            bool down = FleetDeckModel.IsDown(member), you = ReferenceEquals(member, model.Me);
            var tone = down ? "danger" : FleetDeckModel.IsHurt(member) ? "warning" : "accent";
            rows.Add(new MapRow(null, tone, tone,
            [
                (you ? "YOU" : member.Name.ReplaceLineEndings(" ").ToUpperInvariant(), true, null),
                (down ? " DOWN" : FleetDeckModel.IsHurt(member) ? $" {member.Health * 100:0}" : member.Locomotion == "eva" ? " EVA" : " ON FOOT", false, null),
            ]));
        }
        var fit = deck.OffShip.Where(member => !FleetDeckModel.IsDown(member) && !FleetDeckModel.IsHurt(member) && !ReferenceEquals(member, model.Me)).ToArray();
        if (fit.Length > 0)
            rows.Add(new MapRow(null, "text", "text",
            [
                ($"{fit.Length} OFF SHIP ", false, "muted"),
                (string.Join(" · ", fit.Select(member => member.Name.ReplaceLineEndings(" ").ToUpperInvariant())), true, null),
            ]));
        if (rows.Count <= limit) return rows;

        var kept = rows.Take(Math.Max(0, limit - 1)).ToList();
        int hulls = Math.Max(0, deck.Hulls.Count - kept.Count), others = rows.Count - kept.Count - hulls;
        int aboard = deck.Hulls.Skip(kept.Count).Sum(hull => hull.Crew.Count);
        kept.Add(new MapRow(null, null, "muted",
            [(hulls > 0 ? $"+{hulls} MORE HULL{(hulls == 1 ? "" : "S")} · {aboard} ABOARD{(others > 0 ? " · AND OFF SHIP" : "")}" : $"+{others} MORE", true, null)]));
        return kept;
    }

    private void AddUnknownStrip(Canvas host, MapModel model, double top, double width, double height, double font)
    {
        double pinFont = Math.Round(font * 0.85);
        Place(host, new Rectangle { Width = width, Height = height, Stroke = BrushFrom("muted"), StrokeThickness = 2, StrokeDashArray = [3, 3] }, 0, top);
        var label = MakeText("UNKNOWN / DEADSPACE", pinFont, "muted", false);
        label.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        Place(host, label, font * 0.6, top + (height - label.DesiredSize.Height) / 2);

        double x = font * 0.6 + label.DesiredSize.Width + font, pinTop = top + (height - Math.Round(pinFont * 1.7)) / 2;
        int placed = 0;
        foreach (var (member, note) in model.Unknown.OrderBy(item => FleetDeckModel.IsDown(item.Member) ? 0 : FleetDeckModel.IsHurt(item.Member) ? 1 : 2))
        {
            bool down = FleetDeckModel.IsDown(member), you = ReferenceEquals(member, model.Me);
            var pin = CrewPin(you ? "YOU" : member.Name, member.Health, down, down ? "DOWN" : note, you, pinFont);
            pin.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            bool last = placed == model.Unknown.Count - 1;
            if (x + pin.DesiredSize.Width > width - (last ? font * 0.6 : pinFont * 7)) break;
            Place(host, pin, x, pinTop);
            x += pin.DesiredSize.Width + pinFont * 0.5;
            placed++;
        }
        if (placed < model.Unknown.Count)
        {
            var more = MakeText($"+{model.Unknown.Count - placed} MORE", pinFont, "muted", true);
            more.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            Place(host, more, x + pinFont * 0.3, top + (height - more.DesiredSize.Height) / 2);
        }
    }
}
