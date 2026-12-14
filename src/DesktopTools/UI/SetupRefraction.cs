using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopTools.UI;

/// <summary>Radial inverse mapping of a single local WPF visual. Never reads the screen or desktop.</summary>
internal sealed class SetupRefraction
{
    private readonly int width, height;
    private readonly double scale;
    private readonly float cx, cy;
    private readonly uint[] source, frame;
    private readonly ushort[] distances;
    private readonly float[] stretch;
    private readonly WriteableBitmap target;
    private readonly ParallelOptions workers = new() { MaxDegreeOfParallelism = Math.Min(6, Environment.ProcessorCount) };

    internal SetupRefraction(FrameworkElement page, Point origin)
    {
        // Keep memory and work bounded even on a maximized high-DPI display.
        scale = Math.Min(VisualTreeHelper.GetDpi(page).DpiScaleX, Math.Sqrt(1_250_000 / (page.ActualWidth * page.ActualHeight)));
        width = Math.Max(2, (int)Math.Ceiling(page.ActualWidth * scale));
        height = Math.Max(2, (int)Math.Ceiling(page.ActualHeight * scale));
        cx = (float)(origin.X * scale);
        cy = (float)(origin.Y * scale);
        var image = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(page);
        source = new uint[width * height];
        image.CopyPixels(source, width * 4, 0);
        target = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
        frame = new uint[source.Length];
        distances = new ushort[source.Length];
        stretch = new float[(int)Math.Ceiling(Math.Sqrt((double)width * width + (double)height * height) * 2) + 1];
        Parallel.For(0, height, workers, y =>
        {
            float dy = y - cy;
            for (int x = 0; x < width; x++)
            {
                float dx = x - cx;
                distances[y * width + x] = (ushort)MathF.Round(2 * MathF.Sqrt(dx * dx + dy * dy));
            }
        });
    }

    internal void Draw(DrawingContext dc, Rect bounds, double gather, double front)
    {
        // The inverse map samples farther out to pull type in. The change of sign
        // across the moving crest makes the lines of text bend, then spring back.
        double span = Math.Min(bounds.Width, bounds.Height);
        double unit = Math.Clamp(span / 660, .68, 1.65);
        for (int i = 0; i < stretch.Length; i++)
        {
            double radius = i / (2 * scale);
            double r = radius / (span * .32);
            double pull = .225 * gather * Math.Exp(-r * r);
            double distance = (radius - front) / (90 * unit);
            double lens = front <= 0 ? 0 : (20.4 + 56 * distance) * Math.Exp(-distance * distance * 1.7)
                * unit / Math.Max(72 * unit, radius);
            stretch[i] = (float)(1 + pull - lens);
        }
        Parallel.For(0, height, workers, y =>
        {
            float dy = y - cy;
            int offset = y * width;
            for (int x = 0; x < width; x++)
            {
                int p = x + offset;
                float factor = stretch[distances[p]];
                if (MathF.Abs(factor - 1) < .00004f) { frame[p] = source[p]; continue; }
                float u = Math.Clamp(cx + (x - cx) * factor, 0, width - 1.001f);
                float v = Math.Clamp(cy + dy * factor, 0, height - 1.001f);
                int ix = (int)u, iy = (int)v, pos = ix + iy * width;
                uint a = (uint)((u - ix) * 256), b = (uint)((v - iy) * 256);
                frame[p] = Mix(Mix(source[pos], source[pos + 1], a), Mix(source[pos + width], source[pos + width + 1], a), b);
            }
        });
        target.WritePixels(new Int32Rect(0, 0, width, height), frame, width * 4, 0);
        dc.DrawImage(target, bounds);
    }

    // Interpolate premultiplied red/blue and alpha/green in pairs.
    private static uint Mix(uint a, uint b, uint t)
    {
        const uint lanes = 0x00ff00ff;
        uint s = 256 - t;
        return ((((a & lanes) * s + (b & lanes) * t) >> 8) & lanes)
            | ((((a >> 8) & lanes) * s + ((b >> 8) & lanes) * t) & ~lanes);
    }
}
