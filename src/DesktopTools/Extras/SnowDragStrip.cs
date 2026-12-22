using DesktopTools.Native;

namespace DesktopTools.Extras;

// Keep the moving ledge independent of WPF's full-screen transparent surface.
// The playfield still owns the profile, shedding, toys and collision geometry.
internal sealed class SnowDragStrip(MonitorInfo monitor, SnowPlayfield field, SnowWindowSurvey survey) : IDisposable
{
    private DesktopSnowLayer? layer;
    private SnowBank? bank;
    private NativeMethods.Rect anchor;
    private int xInset, yInset, version, stripWidth;
    private readonly int baseline = (int)Math.Ceiling(24 * monitor.ScaleY);
    internal nint Handle => layer?.Handle ?? 0;
    internal bool HasCoverage => layer != null && Enumerable.Range(0, stripWidth)
        .Any(x => layer.AlphaAt(x, baseline - 1) != 0);

    internal void Follow(nint hwnd)
    {
        if (layer == null || !NativeMethods.GetWindowRect(hwnd, out var raw) ||
            raw.Right - raw.Left != anchor.Right - anchor.Left ||
            raw.Bottom - raw.Top != anchor.Bottom - anchor.Top) return;
        int x = raw.Left + xInset, y = raw.Top + yInset;
        if (x >= monitor.Bounds.Left && x + bank!.Width * monitor.ScaleX <= monitor.Bounds.Right &&
            y >= monitor.Bounds.Top && y + baseline + 16 * monitor.ScaleY <= monitor.WorkingArea.Bottom)
            layer.MoveStrip(x, y);
    }

    internal void Sync(nint hwnd, nint overlay)
    {
        var current = field.VisibleBank(hwnd);
        // Partial ledges need the playfield's exact clipping at display seams,
        // the taskbar and overlapping windows. Hand them back immediately.
        if (current == null || !current.Painted || current.Visual.Clip != null ||
            current.Origin.Y * monitor.ScaleY < baseline ||
            (current.Origin.Y + 16) * monitor.ScaleY + monitor.Bounds.Top > monitor.WorkingArea.Bottom)
        {
            Dispose();
            return;
        }
        int x = (int)Math.Round(monitor.Bounds.Left + current.Origin.X * monitor.ScaleX);
        int y = (int)Math.Round(monitor.Bounds.Top + current.Origin.Y * monitor.ScaleY) - baseline;
        int width = (int)Math.Ceiling(current.Width * monitor.ScaleX);
        if (current != bank || width != stripWidth)
        {
            Dispose();
            // Read the same raw sample that produced the visual. A fresh
            // GetWindowRect here may already be several pointer events ahead.
            if (!survey.TryPosition(hwnd, out anchor)) return;
            stripWidth = width;
            xInset = x - anchor.Left;
            yInset = y - anchor.Top;
            layer = DesktopSnowLayer.TryCreateStrip(monitor, overlay, width, baseline + (int)Math.Ceiling(16 * monitor.ScaleY));
            if (layer == null) return;
            version = -1;
        }
        if (layer == null) return;
        if (!layer.MoveStrip(x, y) || (version != current.DrawingVersion &&
            !layer.PaintStrip(current.Visual.Drawing, baseline)))
        {
            Dispose();
            return;
        }
        version = current.DrawingVersion;
        if (bank == null)
        {
            bank = current;
            field.PresentSeparately(current, true);
        }
    }

    public void Dispose()
    {
        layer?.Dispose();
        layer = null;
        if (bank != null) field.PresentSeparately(bank, false);
        bank = null;
    }
}
