using System.Windows.Controls;

namespace StarCitizenMobiGlass.App;

public sealed partial class MfdPanelWindow
{
    private readonly List<ShieldFaceRing> _shieldFaceRings = [];

    private void AddShieldFaces(PanelElement item)
    {
        var ring = new ShieldFaceRing(ShieldBrush, item.FontSize, _template.Font)
        {
            Width = item.Width, Height = item.Height, IsHitTestVisible = false,
            Ellipse = item.Style == "ellipse", Rotation = item.Rotate,
        };
        Canvas.SetLeft(ring, item.X);
        Canvas.SetTop(ring, item.Y);
        ring.SetFaces(_snapshot?.ShieldFaceLevels ?? []);
        _canvas.Children.Add(ring);
        _shieldFaceRings.Add(ring);
    }

    // A layout can give shield arcs their own colours with the palette roles "shield" and "track".
    private System.Windows.Media.Brush ShieldBrush(string role) =>
        BrushFrom(role switch { "accent" => Role("shield", "accent"), "line" => Role("track", "line"), _ => role });

    private void RefreshShieldFaces()
    {
        foreach (var ring in _shieldFaceRings) ring.SetFaces(_snapshot?.ShieldFaceLevels ?? []);
    }
}
