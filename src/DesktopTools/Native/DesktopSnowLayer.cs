using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Presentation;

namespace DesktopTools.Native;

// Falling flakes touch only a few thousand pixels on a large monitor. Keep a
// single premultiplied BGRA DIB, erase just the previous footprints and let
// Windows composite it directly. The WPF overlay then stays idle between
// actual changes to the banks, toys and countdown.
internal sealed class DesktopSnowLayer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        internal uint Size;
        internal int Width, Height;
        internal ushort Planes, Bits;
        internal uint Compression, ImageSize;
        internal int XResolution, YResolution;
        internal uint Colors, Important;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint extended, string className, string title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, in BitmapHeader info, uint usage,
        out nint bits, nint section, uint offset);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint hwnd, nint destination,
        in NativeMethods.Point position, in NativeMethods.Point size, nint source, in NativeMethods.Point origin,
        uint key, in uint blend, uint flags);

    private readonly MonitorInfo monitor;
    private NativeMethods.Point position;
    private readonly NativeMethods.Point size;
    private readonly int[] clearRow;
    private nint window, dc, dib, original, pixels;
    private (int X, int Y, int Width, int Height)[] prior = [];
    private int used;
    private RenderTargetBitmap? stripBitmap;
    internal nint Handle => window;

    internal byte AlphaAt(int x, int y)
    {
        if (pixels == 0 || (uint)x >= size.X || (uint)y >= size.Y) return 0;
        return Marshal.ReadByte(pixels, 4 * (y * size.X + x) + 3);
    }

    private DesktopSnowLayer(MonitorInfo monitor, int width = 0, int height = 0)
    {
        this.monitor = monitor;
        position = new NativeMethods.Point { X = (int)monitor.Bounds.Left, Y = (int)monitor.Bounds.Top };
        size = new NativeMethods.Point { X = width > 0 ? width : (int)monitor.Bounds.Width,
            Y = height > 0 ? height : (int)monitor.Bounds.Height };
        clearRow = new int[size.X];
    }

    // A drag only needs a narrow strip. Keep the premultiplied pixels in
    // the compositor and move the HWND without uploading a monitor bitmap.
    internal static DesktopSnowLayer? TryCreateStrip(MonitorInfo monitor, nint overlay, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 2_097_152) return null;
        var strip = new DesktopSnowLayer(monitor, width, height);
        bool ready = false;
        try
        {
            ready = strip.Initialize(overlay);
            return ready ? strip : null;
        }
        finally { if (!ready) strip.Dispose(); }
    }

    internal bool MoveStrip(int x, int y)
    {
        if (window == 0) return false;
        if (position.X == x && position.Y == y) return true;
        if (!NativeMethods.SetWindowPos(window, 0, x, y, 0, 0, 0x1 | 0x4 | 0x10 | 0x200)) return false;
        position = new NativeMethods.Point { X = x, Y = y };
        return true;
    }

    internal bool PaintStrip(Drawing drawing, int baseline)
    {
        var source = new DrawingVisual();
        using (var context = source.RenderOpen())
        {
            context.PushTransform(new TranslateTransform(0, baseline));
            context.PushTransform(new ScaleTransform(monitor.ScaleX, monitor.ScaleY));
            context.DrawDrawing(drawing);
            context.Pop();
            context.Pop();
        }
        var bitmap = stripBitmap ??= new RenderTargetBitmap(size.X, size.Y, 96, 96, PixelFormats.Pbgra32);
        bitmap.Clear();
        bitmap.Render(source);
        bitmap.CopyPixels(Int32Rect.Empty, pixels, size.X * size.Y * 4, size.X * 4);
        uint blend = 0x01ff0000;
        NativeMethods.Point origin = default;
        return UpdateLayeredWindow(window, 0, position, size, dc, origin, 0, blend, 2);
    }

    internal static DesktopSnowLayer? TryCreate(MonitorInfo monitor, nint overlay)
    {
        // Decline exceptionally large allocations and retain the WPF fallback.
        if (monitor.Bounds.Width * monitor.Bounds.Height > 16_777_216) return null;
        var layer = new DesktopSnowLayer(monitor);
        bool ready = false;
        try
        {
            ready = layer.Initialize(overlay);
            return ready ? layer : null;
        }
        finally { if (!ready) layer.Dispose(); }
    }

    private bool Initialize(nint overlay)
    {
        const uint transparent = 0x20, layered = 0x80000, noActivate = 0x08000000, tool = 0x80, topmost = 8, popup = 0x80000000;
        window = CreateWindowExW(transparent | layered | noActivate | tool | topmost, "Static", "", popup,
            position.X, position.Y, size.X, size.Y, 0, 0, 0, 0);
        if (window == 0) return false;
        dc = NativeMethods.CreateCompatibleDC(0);
        if (dc == 0) return false;
        var info = new BitmapHeader { Size = (uint)Marshal.SizeOf<BitmapHeader>(), Width = size.X,
            Height = -size.Y, Planes = 1, Bits = 32 };
        dib = CreateDIBSection(dc, info, 0, out pixels, 0, 0);
        if (dib == 0 || pixels == 0) return false;
        original = NativeMethods.SelectObject(dc, dib);
        if (original == 0 || original == -1) return false;
        Clear(0, 0, size.X, size.Y);
        // Keep the falling layer below the sharp edges and clock.
        return Present([]) && NativeMethods.SetWindowPos(window, overlay, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40);
    }

    private void Clear(int x, int y, int width, int height)
    {
        for (int end = y + height; y < end; y++)
            Marshal.Copy(clearRow, 0, pixels + (y * size.X + x) * 4, width);
    }

    internal bool Present(ReadOnlySpan<Snowfall.Particle> frame, ReadOnlySpan<Snowfall.Particle> loose = default)
    {
        if (window == 0) return false;
        for (int i = 0; i < used; i++)
        {
            var p = prior[i];
            Clear(p.X, p.Y, p.Width, p.Height);
        }
        used = 0;
        int total = frame.Length + loose.Length;
        if (total > prior.Length) Array.Resize(ref prior, Math.Max(total, prior.Length * 2));
        Stamp(frame);
        Stamp(loose);
        // BLENDFUNCTION: AC_SRC_OVER, no flags, opacity 255, AC_SRC_ALPHA.
        uint blend = 0x01ff0000;
        NativeMethods.Point origin = default;
        if (UpdateLayeredWindow(window, 0, position, size, dc, origin, 0, blend, 2)) return true;
        Dispose();
        return false;
    }

    private void Stamp(ReadOnlySpan<Snowfall.Particle> frame)
    {
        foreach (ref readonly var p in frame)
        {
            double x = p.X * monitor.ScaleX, y = p.Y * monitor.ScaleY;
            double rx = p.RadiusX * monitor.ScaleX, ry = p.RadiusY * monitor.ScaleY;
            int left = Math.Max(0, (int)Math.Floor(x - rx)), right = Math.Min(size.X, (int)Math.Ceiling(x + rx));
            int top = Math.Max(0, (int)Math.Floor(y - ry)), bottom = Math.Min(size.Y, (int)Math.Ceiling(y + ry));
            if (left >= right || top >= bottom) continue;
            prior[used++] = (left, top, right - left, bottom - top);
            double intensity = p.Paint switch { 0 => 125, 1 => 175, 2 => 215, 4 => 235, _ => 146 };
            for (int py = top; py < bottom; py++)
            {
                double dy = (py + .5 - y) / ry;
                for (int px = left; px < right; px++)
                {
                    double dx = (px + .5 - x) / rx;
                    double falloff = 1 - dx * dx - dy * dy;
                    if (falloff <= 0) continue;
                    int alpha = (int)(intensity * (p.Paint == 3 ? falloff * falloff * falloff : falloff));
                    int index = (py * size.X + px) * 4;
                    int old = (int)((uint)Marshal.ReadInt32(pixels, index) >> 24);
                    alpha += old * (255 - alpha) / 255;
                    int color = alpha << 24 | (alpha * 240 / 255) << 16 | (alpha * 248 / 255) << 8 | alpha;
                    Marshal.WriteInt32(pixels, index, color);
                }
            }
        }
    }

    public void Dispose()
    {
        if (window != 0) DestroyWindow(window);
        if (original != 0 && original != -1) NativeMethods.SelectObject(dc, original);
        if (dib != 0) NativeMethods.DeleteObject(dib);
        if (dc != 0) NativeMethods.DeleteDC(dc);
        window = dc = original = dib = pixels = 0;
    }
}
