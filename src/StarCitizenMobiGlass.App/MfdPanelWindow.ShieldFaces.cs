using System.Windows.Controls;

namespace StarCitizenMobiGlass.App;

public sealed partial class MfdPanelWindow
{
    private readonly List<ShieldFaceRing> _shieldFaceRings = [];

    private void AddShieldFaces(PanelElement item)
    {
        var ring = new ShieldFaceRing(BrushFrom, item.FontSize) { Width = item.Width, Height = item.Height, IsHitTestVisible = false };
        Canvas.SetLeft(ring, item.X);
        Canvas.SetTop(ring, item.Y);
        ring.SetFaces(_snapshot?.ShieldFaceLevels ?? []);
        _canvas.Children.Add(ring);
        _shieldFaceRings.Add(ring);
    }

    private void RefreshShieldFaces()
    {
        foreach (var ring in _shieldFaceRings) ring.SetFaces(_snapshot?.ShieldFaceLevels ?? []);
    }
}
