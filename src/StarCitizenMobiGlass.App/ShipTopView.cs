using System.IO;
using System.Windows.Media.Imaging;

namespace StarCitizenMobiGlass.App;

internal sealed class ShipTopView(System.Windows.Media.Color tint) : System.Windows.Controls.Image
{
    private string? _classId;

    /// <summary>Draw a plain hull outline for a ship that has no art, so its place is never empty.</summary>
    public bool Outline { get; init; }

    // A nose-up dart in a 100 by 100 box: enough to show there is a ship here and which way it points.
    private static readonly System.Windows.Media.Geometry Dart = System.Windows.Media.Geometry.Parse(
        "M50,4 L62,40 L92,70 L92,80 L62,76 L58,94 L42,94 L38,76 L8,80 L8,70 L38,40 Z M0,0 M100,100").GetAsFrozen() as System.Windows.Media.Geometry
        ?? System.Windows.Media.Geometry.Empty;

    private System.Windows.Media.ImageSource? Placeholder()
    {
        var pen = new System.Windows.Media.Pen(new System.Windows.Media.SolidColorBrush(tint), 1.4)
        {
            DashStyle = new System.Windows.Media.DashStyle([4, 3], 0),
            LineJoin = System.Windows.Media.PenLineJoin.Round,
        };
        var fill = new System.Windows.Media.SolidColorBrush(tint) { Opacity = 0.12 };
        var drawing = new System.Windows.Media.DrawingImage(new System.Windows.Media.GeometryDrawing(fill, pen, Dart));
        drawing.Freeze();
        return drawing;
    }

    public void SetShip(string? classId)
    {
        if (string.Equals(_classId, classId, StringComparison.OrdinalIgnoreCase)) return;
        _classId = classId;
        Source = null;
        if (ShipCatalog.Find(classId)?.ImagePath is not string image)
        {
            if (Outline && !string.IsNullOrWhiteSpace(classId)) Source = Placeholder();
            return;
        }

        try
        {
            using var stream = File.OpenRead(image);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            var source = new FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            int stride = source.PixelWidth * 4;
            var pixels = new byte[stride * source.PixelHeight];
            source.CopyPixels(pixels, stride, 0);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int light = (pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77) >> 8;
                pixels[i] = (byte)(tint.B * light / 255);
                pixels[i + 1] = (byte)(tint.G * light / 255);
                pixels[i + 2] = (byte)(tint.R * light / 255);
                pixels[i + 3] = (byte)(pixels[i + 3] * tint.A / 255);
            }
            var tinted = BitmapSource.Create(source.PixelWidth, source.PixelHeight, source.DpiX, source.DpiY,
                source.Format, null, pixels, stride);
            tinted.Freeze();
            Source = tinted;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot load ship image {0}: {1}", image, ex.Message);
            if (Outline) Source = Placeholder();
        }
    }
}
