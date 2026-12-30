using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, in BitmapHeader info, uint usage,
        out nint bits, nint section, uint offset);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(nint hwnd, nint destination,
        in NativeMethods.Point position, in NativeMethods.Point size, nint source, in NativeMethods.Point origin,
        uint key, in uint blend, uint flags);
    [DllImport("user32.dll")] private static extern bool UpdateLayeredWindowIndirect(nint hwnd, in LayerUpdate update);
    [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
    private static extern bool MoveLayer(nint hwnd, nint destination, in NativeMethods.Point position,
        nint size, nint source, nint origin, uint key, nint blend, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct LayerUpdate
    {
        internal uint Size;
        internal nint Destination, Position, Dimensions, Source, Origin;
        internal uint Key;
        internal nint Blend;
        internal uint Flags;
        internal nint Dirty;
    }

    // The indirect API borrows pointers during the call. Keep these small
    // blittable arguments pinned together for the lifetime of the surface.
    [StructLayout(LayoutKind.Sequential)]
    private struct UpdateData
    {
        internal NativeMethods.Point Origin;
        internal uint Blend;
        internal NativeMethods.Rect Dirty;
        internal NativeMethods.Point Position, Dimensions;
    }
    private readonly UpdateData[] data = GC.AllocateArray<UpdateData>(1, pinned: true);
    private LayerUpdate partialUpdate;
    private Snowfall.Particle[] ambient = [];
    private int ambientCount = -1;
    private NativeMethods.Rect lastLoose;

    private readonly MonitorInfo monitor;
    private NativeMethods.Point position;
    private readonly NativeMethods.Point size;
    private readonly int[] clearRow;
    private nint window, dc, dib, original, pixels;
    private (int X, int Y, int Width, int Height)[] prior = [];
    private int used, ambientFootprints;
    private (int Offset, int Color)[] beneath = [];
    private int saved;
    private RenderTargetBitmap? stripBitmap;
    private byte[] stripStaging = [];
    private Int32Rect stripCrop;
    private bool stripHidden;
    private long stripLocation;
    private bool stripHasMask;
    private Dispatcher? stripOwner;
    private nint support;
    private int supportWidth, insetX, insetY, stripBottom;
    private bool canTranslate;
    internal nint Handle => window;
    internal long UploadedPixels { get; private set; }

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
    internal static DesktopSnowLayer? TryCreateStrip(MonitorInfo monitor, nint overlay, int width, int height,
        nint support, NativeMethods.Rect anchor, int insetX, int insetY, int bottom)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 2_097_152) return null;
        var strip = new DesktopSnowLayer(monitor, width, height)
        {
            stripOwner = SnowWindowFollower.StripDispatcher,
            support = support, supportWidth = anchor.Right - anchor.Left, insetX = insetX, insetY = insetY,
            stripBottom = bottom, stripStaging = new byte[width * height * 4]
        };
        bool ready = false;
        try
        {
            ready = strip.OnStripThread(() =>
            {
                if (!strip.Initialize(overlay)) return false;
                if (strip.stripOwner is { } owner)
                {
                    SnowWindowFollower.StripMoved += strip.OnLocation;
                    owner.ShutdownStarted += strip.Shutdown;
                }
                return true;
            });
            return ready ? strip : null;
        }
        finally { if (!ready) strip.Dispose(); }
    }

    private bool OnStripThread(Func<bool> operation)
    {
        if (stripOwner is not { } owner || owner.CheckAccess()) return operation();
        if (owner.HasShutdownStarted) return false;
        try { return owner.Invoke(operation); }
        catch (OperationCanceledException) when (owner.HasShutdownStarted) { return false; }
    }

    private bool TryLocate(out NativeMethods.Point point)
    {
        point = default;
        if (!NativeMethods.GetWindowRect(support, out var raw) || raw.Right - raw.Left != supportWidth) return false;
        point = new NativeMethods.Point { X = raw.Left + insetX, Y = raw.Top + insetY };
        return true;
    }

    private void OnLocation(nint hwnd)
    {
        if (hwnd == support && canTranslate && TryLocate(out var current)) Translate(current);
    }

    private static long Location(int x, int y) => ((long)x << 32) | (uint)y;

    // The full drawing stays on the owning thread. Only upload pixels if
    // the profile changed or a screen edge cuts through a different part.
    private bool Translate(NativeMethods.Point next, bool repaint = false)
    {
        if (window == 0) return false;
        if (!repaint && !stripHidden && position.X == next.X && position.Y == next.Y) return true;
        int left = Math.Max((int)monitor.Bounds.Left, next.X);
        int top = Math.Max((int)monitor.Bounds.Top, next.Y);
        int width = Math.Min((int)monitor.Bounds.Right, next.X + size.X) - left;
        int height = Math.Min(stripBottom, next.Y + size.Y) - top;
        if (width <= 0 || height <= 0)
        {
            if (!stripHidden && !SetStripVisibility(false)) return false;
        }
        else
        {
            var crop = new Int32Rect(left - next.X, top - next.Y, width, height);
            var at = new NativeMethods.Point { X = left, Y = top };
            if (repaint || stripHidden || crop != stripCrop)
            {
                uint blend = 0x01ff0000;
                var from = new NativeMethods.Point { X = crop.X, Y = crop.Y };
                var visible = new NativeMethods.Point { X = width, Y = height };
                if (!UpdateLayeredWindow(window, 0, at, visible, dc, from, 0, blend, 2)) return false;
                stripCrop = crop;
                if (stripHidden && !SetStripVisibility(true)) return false;
            }
            else if (!MoveLayer(window, 0, at, 0, 0, 0, 0, 0, 0) &&
                !NativeMethods.SetWindowPos(window, 0, left, top, 0, 0, 0x1 | 0x4 | 0x10 | 0x200 | 0x400)) return false;
        }
        position = next;
        Volatile.Write(ref stripLocation, Location(next.X, next.Y));
        return true;
    }

    private bool SetStripVisibility(bool show)
    {
        const uint preserve = 0x1 | 0x2 | 0x4 | 0x10 | 0x200;
        if (!NativeMethods.SetWindowPos(window, 0, 0, 0, 0, 0, preserve | (show ? 0x40u : 0x80u))) return false;
        stripHidden = !show;
        return true;
    }

    internal void FollowStrip()
    {
        if (stripOwner == null) OnLocation(support);
    }

    internal bool MoveStrip(int x, int y)
    {
        if (stripOwner != null)
        {
            // Do not move back to an old simulation sample. Reconcile a
            // missed event against the current Win32 bounds on the owner.
            if (Volatile.Read(ref stripLocation) == Location(x, y)) return true;
            return OnStripThread(() => canTranslate
                ? !TryLocate(out var latest) || Translate(latest)
                : Translate(new NativeMethods.Point { X = x, Y = y }));
        }
        return Translate(new NativeMethods.Point { X = x, Y = y });
    }

    internal bool OrderStrip(nint overlay, bool above) => OnStripThread(() =>
    {
        // Stay adjacent to the playfield, including when a palette is
        // higher in the topmost group. Never activate or move another HWND.
        const uint previous = 3;
        nint after = above ? GetWindow(overlay, previous) : overlay;
        if (after == window) return true;
        if (after == 0) after = -1;
        return NativeMethods.SetWindowPos(window, after, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x200);
    });

    internal bool PaintStrip(Drawing drawing, int baseline, int x, int y, Geometry? clip, bool redraw)
    {
        // A single straight occluder can crop the cached pixels without
        // synchronously rasterizing the entire WPF drawing for each move.
        bool complex = clip != null && clip is not RectangleGeometry { RadiusX: 0, RadiusY: 0 };
        var bitmap = stripBitmap ??= new RenderTargetBitmap(size.X, size.Y, 96, 96, PixelFormats.Pbgra32);
        if (redraw || stripHasMask || complex)
        {
            var source = new DrawingVisual();
            using (var context = source.RenderOpen())
            {
                context.PushTransform(new TranslateTransform(0, baseline));
                context.PushTransform(new ScaleTransform(monitor.ScaleX, monitor.ScaleY));
                if (complex) context.PushClip(clip!);
                context.DrawDrawing(drawing);
            }
            bitmap.Clear();
            bitmap.Render(source);
            stripHasMask = complex;
        }
        if (!complex && clip is RectangleGeometry rect)
        {
            int left = Math.Clamp((int)Math.Round(rect.Rect.Left * monitor.ScaleX), 0, size.X);
            int right = Math.Clamp((int)Math.Round(rect.Rect.Right * monitor.ScaleX), 0, size.X);
            int top = Math.Clamp(baseline + (int)Math.Round(rect.Rect.Top * monitor.ScaleY), 0, size.Y);
            int bottom = Math.Clamp(baseline + (int)Math.Round(rect.Rect.Bottom * monitor.ScaleY), 0, size.Y);
            Array.Clear(stripStaging);
            int offset = (top * size.X + left) * 4;
            if (right > left && bottom > top)
                bitmap.CopyPixels(new Int32Rect(left, top, right - left, bottom - top), stripStaging, size.X * 4, offset);
        }
        else bitmap.CopyPixels(stripStaging, size.X * 4, 0);
        bool free = clip == null;
        return OnStripThread(() => CommitStrip(x, y, free));
    }

    private bool CommitStrip(int x, int y, bool free)
    {
        // Rendering can span several location events. Preserve the newest
        // position when refreshing pixels. A cutout must travel with its mask.
        Marshal.Copy(stripStaging, 0, pixels, stripStaging.Length);
        canTranslate = free;
        var next = free && stripOwner != null && TryLocate(out var latest)
            ? latest : new NativeMethods.Point { X = x, Y = y };
        return Translate(next, repaint: true);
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
        bool same = frame.Length == ambientCount && frame.SequenceEqual(ambient.AsSpan(0, ambientCount));
        if (same && loose.IsEmpty && lastLoose.Right == 0) return true;
        if (!same)
        {
            if (ambient.Length < frame.Length) Array.Resize(ref ambient, Math.Max(frame.Length, ambient.Length * 2));
            frame.CopyTo(ambient);
            ambientCount = frame.Length;
        }
        if (same)
        {
            // Restore in reverse order because two powder particles can
            // cover the same ambient pixel. No monitor-wide flake redraw.
            for (int i = saved - 1; i >= 0; i--)
                Marshal.WriteInt32(pixels, beneath[i].Offset, beneath[i].Color);
            used = ambientFootprints;
        }
        else
        {
            for (int i = 0; i < used; i++)
            {
                var p = prior[i];
                Clear(p.X, p.Y, p.Width, p.Height);
            }
            used = 0;
        }
        saved = 0;
        int total = frame.Length + loose.Length;
        if (total > prior.Length) Array.Resize(ref prior, Math.Max(total, prior.Length * 2));
        if (!same)
        {
            Stamp(frame);
            ambientFootprints = used;
        }
        Stamp(loose, preserve: true);
        // Between ambient ticks only the powder moves. Include both its old
        // and new footprints, including the final frame that erases it.
        var old = lastLoose;
        lastLoose = default;
        for (int i = ambientFootprints; i < used; i++)
        {
            var p = prior[i];
            Include(ref lastLoose, new NativeMethods.Rect { Left = p.X, Top = p.Y,
                Right = p.X + p.Width, Bottom = p.Y + p.Height });
        }
        if (same)
        {
            Include(ref old, lastLoose);
            if (old.Right == 0 || UploadRegion(old)) return true;
        }
        // BLENDFUNCTION: AC_SRC_OVER, no flags, opacity 255, AC_SRC_ALPHA.
        uint blend = 0x01ff0000;
        NativeMethods.Point origin = default;
        if (UpdateLayeredWindow(window, 0, position, size, dc, origin, 0, blend, 2))
        {
            UploadedPixels += (long)size.X * size.Y;
            return true;
        }
        Dispose();
        return false;
    }

    private static void Include(ref NativeMethods.Rect area, NativeMethods.Rect other)
    {
        if (other.Right == 0) return;
        if (area.Right == 0) { area = other; return; }
        area.Left = Math.Min(area.Left, other.Left);
        area.Top = Math.Min(area.Top, other.Top);
        area.Right = Math.Max(area.Right, other.Right);
        area.Bottom = Math.Max(area.Bottom, other.Bottom);
    }

    private bool UploadRegion(NativeMethods.Rect dirty)
    {
        if (partialUpdate.Size == 0)
        {
            // Supply the complete destination geometry even for a stationary
            // layer. With null destination/size the dirty call can succeed
            // while the desktop keeps showing the previous ambient frame.
            // Only the monitor layer uses this path. Its bounds never move.
            data[0].Blend = 0x01ff0000;
            data[0].Position = position;
            data[0].Dimensions = size;
            nint args = Marshal.UnsafeAddrOfPinnedArrayElement(data, 0);
            partialUpdate = new LayerUpdate
            {
                Size = (uint)Marshal.SizeOf<LayerUpdate>(), Source = dc, Origin = args, Flags = 2,
                Position = args + Marshal.OffsetOf<UpdateData>(nameof(UpdateData.Position)),
                Dimensions = args + Marshal.OffsetOf<UpdateData>(nameof(UpdateData.Dimensions)),
                Blend = args + Marshal.OffsetOf<UpdateData>(nameof(UpdateData.Blend)),
                Dirty = args + Marshal.OffsetOf<UpdateData>(nameof(UpdateData.Dirty))
            };
        }
        data[0].Dirty = dirty;
        bool updated = UpdateLayeredWindowIndirect(window, partialUpdate);
        GC.KeepAlive(data);
        if (updated) UploadedPixels += (long)(dirty.Right - dirty.Left) * (dirty.Bottom - dirty.Top);
        return updated; // Fall back to a normal upload on failure.
    }

    private void Stamp(ReadOnlySpan<Snowfall.Particle> frame, bool preserve = false)
    {
        foreach (ref readonly var p in frame)
        {
            double x = p.X * monitor.ScaleX, y = p.Y * monitor.ScaleY;
            double rx = p.RadiusX * monitor.ScaleX, ry = p.RadiusY * monitor.ScaleY;
            int left = Math.Max(0, (int)Math.Floor(x - rx)), right = Math.Min(size.X, (int)Math.Ceiling(x + rx));
            int top = Math.Max(0, (int)Math.Floor(y - ry)), bottom = Math.Min(size.Y, (int)Math.Ceiling(y + ry));
            if (left >= right || top >= bottom) continue;
            prior[used++] = (left, top, right - left, bottom - top);
            if (preserve)
            {
                int needed = saved + (right - left) * (bottom - top);
                if (needed > beneath.Length) Array.Resize(ref beneath, Math.Max(needed, Math.Max(512, beneath.Length * 2)));
            }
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
                    int previous = Marshal.ReadInt32(pixels, index);
                    if (preserve) beneath[saved++] = (index, previous);
                    int old = (int)((uint)previous >> 24);
                    alpha += old * (255 - alpha) / 255;
                    int color = alpha << 24 | (alpha * 240 / 255) << 16 | (alpha * 248 / 255) << 8 | alpha;
                    Marshal.WriteInt32(pixels, index, color);
                }
            }
        }
    }

    private void Shutdown(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (stripOwner is { } owner)
        {
            if (!owner.CheckAccess())
            {
                OnStripThread(() => { Dispose(); return true; });
                return;
            }
            owner.ShutdownStarted -= Shutdown;
            SnowWindowFollower.StripMoved -= OnLocation;
            canTranslate = false;
        }
        if (window != 0) DestroyWindow(window);
        if (original != 0 && original != -1) NativeMethods.SelectObject(dc, original);
        if (dib != 0) NativeMethods.DeleteObject(dib);
        if (dc != 0) NativeMethods.DeleteDC(dc);
        window = dc = original = dib = pixels = 0;
    }
}
