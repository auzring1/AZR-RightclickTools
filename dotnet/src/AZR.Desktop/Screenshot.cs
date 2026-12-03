using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Azr.Desktop;

/// <summary>Renders a window's content to a PNG at 2x scale (used by --screenshot in CI and for docs).</summary>
public static class Screenshot
{
    public static void Save(FrameworkElement root, string path)
    {
        const double scale = 2.0;
        var w = (int)Math.Ceiling(root.ActualWidth * scale);
        var h = (int)Math.Ceiling(root.ActualHeight * scale);
        var bmp = new RenderTargetBitmap(w, h, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen())
        {
            dc.DrawRectangle((Brush)Application.Current.FindResource("BgBrush"), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bmp.Render(bg);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
