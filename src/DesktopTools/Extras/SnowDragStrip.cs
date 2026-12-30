using DesktopTools.Native;
using System.Windows.Media;

namespace DesktopTools.Extras;

// Keep the moving ledge independent of WPF's full-screen transparent surface.
// The playfield still owns the profile, shedding, toys and collision geometry.
internal sealed class SnowDragStrip(MonitorInfo monitor, SnowPlayfield field, SnowWindowSurvey survey) : IDisposable
{
    private DesktopSnowLayer? layer;
    private SnowBank? bank;
    private Geometry? mask;
    private nint orderedAgainst;
    private bool inFront;
    private int version, stripWidth, stripHeight, stripBottom;
    private readonly int baseline = (int)Math.Ceiling(24 * monitor.ScaleY);
    internal nint Handle => layer?.Handle ?? 0;
    internal bool HasCoverage => layer != null && Enumerable.Range(0, stripWidth)
        .Any(x => layer.AlphaAt(x, baseline - 1) != 0);
    internal byte AlphaAt(int x) => layer?.AlphaAt(x, baseline - 1) ?? 0;

    internal void Follow() => layer?.FollowStrip();

    internal void Sync(nint hwnd, nint overlay, bool refreshPixels = true)
    {
        var current = field.VisibleBank(hwnd);
        if (current == null || !current.Painted || current.Visual.Clip == Geometry.Empty)
        {
            Dispose();
            return;
        }
        int x = (int)Math.Round(monitor.Bounds.Left + current.Origin.X * monitor.ScaleX);
        int y = (int)Math.Round(monitor.Bounds.Top + current.Origin.Y * monitor.ScaleY) - baseline;
        int width = (int)Math.Round(current.Width * monitor.ScaleX);
        int height = baseline + (int)Math.Ceiling(current.Bottom * monitor.ScaleY);
        // A window can straddle two displays. Keep each display's own
        // profile, allowing the native layer to crop it at presentation.
        int bottom = (int)Math.Round(monitor.Bounds.Bottom - field.BottomInset * monitor.ScaleY);
        if (x >= monitor.Bounds.Right || x + width <= monitor.Bounds.Left ||
            y >= bottom || y + height <= monitor.Bounds.Top)
        {
            Dispose();
            return;
        }
        if (current != bank || width != stripWidth || height != stripHeight || bottom != stripBottom)
        {
            Dispose();
            // Read the same raw sample that produced the visual. A fresh
            // GetWindowRect here may already be several pointer events ahead.
            if (!survey.TryPosition(hwnd, out var anchor)) return;
            stripWidth = width;
            stripHeight = height;
            stripBottom = bottom;
            layer = DesktopSnowLayer.TryCreateStrip(monitor, overlay, width, height,
                hwnd, anchor, x - anchor.Left, y - anchor.Top, bottom);
            if (layer == null) return;
            version = -1;
        }
        if (layer == null) return;
        // Keep the foreground ridge above the rear crest during the drag,
        // just as it will be when WPF takes the drawing back on release.
        bool above = field.IsFrontBank(hwnd, current);
        if (orderedAgainst != overlay || inFront != above)
        {
            if (!layer.OrderStrip(overlay, above)) { Dispose(); return; }
            orderedAgainst = overlay;
            inFront = above;
        }
        // Position follows every notification. Coalesce only changes to
        // depth until the next snow frame, keeping cutouts synchronous.
        var clip = current.Visual.Clip;
        bool repaint = version < 0 || mask != clip || (refreshPixels && version != current.DrawingVersion);
        if (repaint ? !layer.PaintStrip(current.Visual.Drawing, baseline, x, y, clip, version != current.DrawingVersion)
                    : !layer.MoveStrip(x, y))
        {
            Dispose();
            return;
        }
        if (repaint) version = current.DrawingVersion;
        mask = clip;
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
        orderedAgainst = 0;
        mask = null;
        if (bank != null) field.PresentSeparately(bank, false);
        bank = null;
    }
}
