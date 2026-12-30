using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DesktopTools.Native;

// Only frame geometry and window styles. No titles, window contents or input hooks.
internal sealed class SnowWindowSurvey(MonitorInfo monitor)
{
    internal readonly record struct Frame(nint Handle, Rect Bounds, bool Collects = true, double Corner = 8);
    internal static bool SupportsBank(Frame frame, double width, double height) =>
        frame.Collects && frame.Bounds.Width >= 80 && frame.Bounds.Height >= 40 &&
        frame.Bounds.Top >= 3 && frame.Bounds.Top < height && frame.Bounds.Right > 0 && frame.Bounds.Left < width;
    internal readonly record struct Edge(Frame Window, double Left, double Right)
    {
        internal nint Handle => Window.Handle;
        internal double Top => Window.Bounds.Top;
    }

    private readonly double width = monitor.Bounds.Width / monitor.ScaleX;
    private readonly double height = monitor.Bounds.Height / monitor.ScaleY;
    private readonly List<Frame> frames = new(24);
    private readonly char[] name = new char[128];
    private nint foreground;
    private readonly Dictionary<nint, NativeMethods.Rect> outside = [];
    private nint anchoredWindow;
    private NativeMethods.Rect dragRaw, dragInsets;
    private static bool SameSize(NativeMethods.Rect a, NativeMethods.Rect b) =>
        a.Right - a.Left == b.Right - b.Left && a.Bottom - a.Top == b.Bottom - b.Top;
    private int tracked = -1;
    private const int FrameLimit = 48;
    private readonly NativeMethods.Rect[] positions = new NativeMethods.Rect[FrameLimit];
    private readonly Dictionary<nint, int> indices = new(FrameLimit);
    private ulong pending;
    private double nextRead, nextReconcile;
    private bool visibilityChanged;
    private readonly HashSet<nint> minimized = [];
    private bool transitionChanged;
    internal List<nint> Restored { get; } = [];
    internal List<Edge> Edges { get; private set; } = [];
    // Keep the entire front-to-back stack. A covered window can still support
    // a snowman whose head rises above the foreground window.
    internal Frame[] Windows { get; private set; } = [];
    internal bool Fullscreen => tracked >= 0 && CoversMonitor(frames[tracked].Bounds, width, height);

    // Keep animation state separate from occlusion. A restored HWND must
    // already mask rear snow on the very first survey, even during its fade.
    internal bool MinimizeChanged(nint hwnd, bool minimizing)
    {
        bool known = indices.ContainsKey(hwnd) || minimized.Contains(hwnd);
        if (!known && (minimizing || !NativeMethods.GetWindowRect(hwnd, out var raw) || !OnDisplay(raw)))
            return false;
        transitionChanged = true;
        if (minimizing || !indices.ContainsKey(hwnd)) RememberMinimized(hwnd);
        return true;
    }

    private void RememberMinimized(nint hwnd)
    {
        if (minimized.Count >= FrameLimit * 2) minimized.Clear();
        minimized.Add(hwnd);
    }

    internal void BeginDrag(nint hwnd)
    {
        // A live drag wins if the user grabs a restoring title bar immediately.
        if (minimized.Remove(hwnd)) transitionChanged = true;
        anchoredWindow = 0;
        if (!indices.TryGetValue(hwnd, out int index)) return;
        var box = frames[index].Bounds;
        dragRaw = positions[index];
        dragInsets = new NativeMethods.Rect
        {
            Left = (int)Math.Round(box.Left * monitor.ScaleX + monitor.Bounds.Left) - dragRaw.Left,
            Top = (int)Math.Round(box.Top * monitor.ScaleY + monitor.Bounds.Top) - dragRaw.Top,
            Right = (int)Math.Round(box.Right * monitor.ScaleX + monitor.Bounds.Left) - dragRaw.Right,
            Bottom = (int)Math.Round(box.Bottom * monitor.ScaleY + monitor.Bounds.Top) - dragRaw.Bottom
        };
        anchoredWindow = hwnd;
    }

    internal void EndDrag() => anchoredWindow = 0;

    internal bool TryPosition(nint hwnd, out NativeMethods.Rect raw)
    {
        raw = default;
        if (!indices.TryGetValue(hwnd, out int index)) return false;
        raw = positions[index];
        return true;
    }

    internal bool TryBottomInset(nint overlay, out double inset)
    {
        inset = 0;
        var info = new NativeMethods.MonitorInfoEx { Size = Marshal.SizeOf<NativeMethods.MonitorInfoEx>(), Device = string.Empty };
        var display = NativeMethods.MonitorFromWindow(overlay, 0);
        if (display == 0 || !NativeMethods.GetMonitorInfo(display, ref info) || info.Device != monitor.Id) return false;
        inset = Math.Max(0, (info.Monitor.Bottom - info.Work.Bottom) / monitor.ScaleY);
        return true;
    }

    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        internal int Size, Flags;
        internal nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal NativeMethods.Rect CaretBounds;
    }

    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    internal static nint MovingOrForeground(out bool dragging)
    {
        var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
        dragging = GetGUIThreadInfo(0, ref info) && info.MoveSize != 0;
        return dragging ? info.MoveSize : NativeMethods.GetForegroundWindow();
    }
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out NativeMethods.Rect rect, int size);

    // Chrome profile bubbles, context menus and tool palettes have their own HWND,
    // often including an invisible shadow. They can cover a ledge but never own one.
    internal static bool CollectsSnow(long style, long extended, bool owned, string windowClass)
    {
        const long popup = 0x80000000, child = 0x40000000, caption = 0xc00000, systemMenu = 0x80000;
        const long toolWindow = 0x80, noActivate = 0x08000000;
        if ((extended & (toolWindow | noActivate)) != 0 || (style & child) != 0 ||
            windowClass is "#32768" or "tooltips_class32" or "SysShadow" or "ComboLBox") return false;
        if ((style & popup) != 0 && (owned || (style & caption) != caption && (style & systemMenu) == 0)) return false;
        return !owned || (style & caption) == caption;
    }

    // A popup above the snow is already composited by Windows, including
    // translucent shadows. Masking its HWND again cuts a rectangular hole.
    internal static bool SkipMask(string windowClass, bool collects, bool aboveSnow) =>
        windowClass is "SysShadow" or "Xaml_WindowedPopupClass" ||
        aboveSnow && (!collects || windowClass is "#32768" or "Microsoft.UI.Content.PopupWindowSiteBridge");

    private bool TryFrame(nint hwnd, bool aboveSnow, out Frame frame, out NativeMethods.Rect raw)
    {
        frame = default;
        raw = default;
        if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd)) return false;
        long extended = NativeMethods.GetWindowLongPtr(hwnd, -20).ToInt64();
        if ((extended & 0x20) != 0) return false;
        if (!NativeMethods.GetWindowRect(hwnd, out raw)) return false;
        if (!OnDisplay(raw))
        {
            RememberOutside(hwnd, raw);
            return false;
        }
        if (NativeMethods.DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        if (DwmGetWindowAttribute(hwnd, 9, out var r, Marshal.SizeOf<NativeMethods.Rect>()) != 0) r = raw;
        // DWM may still be displaying an earlier drag sample. Never use its
        // absolute location as the baseline for subsequent Win32 deltas.
        if (hwnd == anchoredWindow && SameSize(raw, dragRaw))
        {
            r.Left = raw.Left + dragInsets.Left;
            r.Top = raw.Top + dragInsets.Top;
            r.Right = raw.Right + dragInsets.Right;
            r.Bottom = raw.Bottom + dragInsets.Bottom;
        }
        if (r.Right <= r.Left || r.Bottom <= r.Top) return false;
        if (!OnDisplay(r))
        {
            RememberOutside(hwnd, raw);
            return false;
        }
        int length = NativeMethods.GetClassName(hwnd, name, name.Length);
        string windowClass = new(name, 0, length);
        if (windowClass is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or
            "MultitaskingViewFrame" or "TaskSwitcherWnd" or "XamlExplorerHostIslandWindow" or
            "TaskListThumbnailWnd" or "TaskListOverlayWnd") return false;
        var bounds = new Rect(MonitorService.PhysicalToLocal(new Point(r.Left, r.Top), monitor),
            MonitorService.PhysicalToLocal(new Point(r.Right, r.Bottom), monitor));
        bool collects = CollectsSnow(NativeMethods.GetWindowLongPtr(hwnd, -16).ToInt64(), extended,
            GetWindow(hwnd, 4) != 0, windowClass);
        if (SkipMask(windowClass, collects, aboveSnow)) return false;
        var source = HwndSource.FromHwnd(hwnd);
        double corner = source != null && source.CheckAccess() && source.RootVisual is Window own
            ? RoundedWindowRegion.RadiusFor(own) : RoundedWindowRegion.Radius;
        if (AutomationInput.IsZoomed(hwnd) || CoversMonitor(bounds, width, height)) corner = 0;
        else if (source == null && NativeMethods.DwmGetWindowAttribute(hwnd, 33, out int preference, sizeof(int)) == 0)
            corner = preference switch { 1 => 0, 3 => 4, _ => corner };
        frame = new Frame(hwnd, bounds, collects, corner);
        return true;
    }

    internal static bool CoversMonitor(Rect frame, double width, double height) =>
        !frame.IsEmpty && frame.Left <= 1 && frame.Top <= 1 && frame.Right >= width - 1 && frame.Bottom >= height - 1;

    private bool OnDisplay(NativeMethods.Rect r) => r.Right > monitor.Bounds.Left && r.Left < monitor.Bounds.Right &&
        r.Bottom > monitor.Bounds.Top && r.Top < monitor.Bounds.Bottom;

    // A non-activating move or restore can bring a background frame across
    // the display seam without ever switching foreground.
    private void RememberOutside(nint hwnd, NativeMethods.Rect raw)
    {
        if (outside.Count < FrameLimit * 2 || hwnd == foreground) outside[hwnd] = raw;
    }

    // A maximized neighbour's invisible resize border can cross the monitor
    // seam even while the actual window is fully on the other display.
    private bool Entering(nint hwnd) => outside.TryGetValue(hwnd, out var outsideRect) &&
        NativeMethods.GetWindowRect(hwnd, out var r) && OnDisplay(r) &&
        (r.Left != outsideRect.Left || r.Top != outsideRect.Top || r.Right != outsideRect.Right || r.Bottom != outsideRect.Bottom);

    // Multiple location notifications can describe the same drag sample.
    // Collapse them by index and read the newest rectangle when the UI is ready.
    internal bool MarkMoved(nint hwnd)
    {
        if (!indices.TryGetValue(hwnd, out int index))
        {
            if (Entering(hwnd))
            {
                visibilityChanged = true;
                return true;
            }
            // A restore signal can precede the first non-iconic bounds.
            if (!minimized.Contains(hwnd) || NativeMethods.IsIconic(hwnd) ||
                !NativeMethods.GetWindowRect(hwnd, out var raw) || !OnDisplay(raw)) return false;
            transitionChanged = true;
            return true;
        }
        pending |= 1UL << index;
        return true;
    }

    internal bool MarkVisibility(nint hwnd, bool shown)
    {
        if (!shown && minimized.Contains(hwnd) && !NativeMethods.IsWindow(hwnd)) minimized.Remove(hwnd);
        if (visibilityChanged) return false;
        // Ignore child controls, click-through overlays (including our own
        // native surfaces) and windows belonging entirely to another display.
        if (!indices.ContainsKey(hwnd) && (!shown ||
            (NativeMethods.GetWindowLongPtr(hwnd, -16).ToInt64() & 0x40000000) != 0 ||
            (NativeMethods.GetWindowLongPtr(hwnd, -20).ToInt64() & 0x20) != 0 ||
            !NativeMethods.GetWindowRect(hwnd, out var raw) || !OnDisplay(raw))) return false;
        visibilityChanged = true;
        return true;
    }

    // Sample the active HWND on each tick. With working notifications, only
    // poll the entire stack periodically to catch missed background moves.
    internal nint Update(double now, nint active, nint overlay, nint play, bool force = false, bool notifiedOnly = false)
    {
        Restored.Clear();
        bool switched = active != foreground;
        bool entering = Entering(active);
        bool transition = transitionChanged;
        transitionChanged = false;
        force |= visibilityChanged;
        visibilityChanged = false;
        bool refresh = force || switched || entering || transition || now >= nextRead;
        bool geometryChanged = false;
        nint moving = 0;
        ulong dirty = pending;
        pending = 0;
        bool pollAll = !notifiedOnly && (overlay == 0 || !SnowWindowFollower.TrackingLocations || now >= nextReconcile);
        if (pollAll) nextReconcile = now + .12;
        if (!notifiedOnly && tracked >= 0) dirty |= 1UL << tracked;
        for (int i = 0; i < frames.Count && !switched && !transition && !force; i++)
        {
            if (!pollAll && (dirty & (1UL << i)) == 0) continue;
            var current = frames[i];
            if (NativeMethods.IsIconic(current.Handle) || !NativeMethods.GetWindowRect(current.Handle, out var next))
            {
                refresh = true;
                force = true;
                continue;
            }
            ref var raw = ref positions[i];
            bool resized = !SameSize(next, raw);
            if (resized && current.Handle == anchoredWindow) EndDrag();
            if (next.Left < -30000 || next.Top < -30000 || next.Right <= next.Left || next.Bottom <= next.Top)
                refresh = force = true;
            else if (resized || next.Left != raw.Left || next.Top != raw.Top)
            {
                Rect moved = current.Bounds;
                moved.Offset((next.Left - raw.Left) / monitor.ScaleX, (next.Top - raw.Top) / monitor.ScaleY);
                if (resized)
                {
                    moved.Width = Math.Max(0, moved.Width + (next.Right - next.Left - raw.Right + raw.Left) / monitor.ScaleX);
                    moved.Height = Math.Max(0, moved.Height + (next.Bottom - next.Top - raw.Bottom + raw.Top) / monitor.ScaleY);
                }
                frames[i] = current with { Bounds = moved };
                geometryChanged = true;
                raw = next;
                if (!resized && (moving == 0 || current.Handle == active)) moving = current.Handle;
            }
        }
        // DWM may still report the last presented position during the Win32
        // move loop. Do not mix it with a newer GetWindowRect on a resurvey.
        if (geometryChanged && !force && !entering)
        {
            nextRead = now + .09;
            refresh = false;
        }
        if (refresh)
        {
            foreground = active;
            // A second pass after the switcher's transition catches its final z-order.
            nextRead = now + (switched || transition ? .1 : .45);
            tracked = -1;
            outside.Clear();
            frames.Clear();
            indices.Clear();
            pending = 0;
            nint snowSurface = play != 0 && NativeMethods.IsWindowVisible(play) ? play : overlay;
            bool aboveSnow = snowSurface != 0;
            NativeMethods.EnumWindows((hwnd, _) =>
            {
                if (hwnd == snowSurface) aboveSnow = false;
                if (hwnd != overlay && hwnd != play && TryFrame(hwnd, aboveSnow, out var frame, out positions[frames.Count]))
                {
                    if (hwnd == foreground) tracked = frames.Count;
                    if (minimized.Remove(hwnd)) Restored.Add(hwnd);
                    indices.Add(hwnd, frames.Count);
                    frames.Add(frame);
                }
                return frames.Count < FrameLimit;
            }, 0);
            // Foreground, position and minimize notifications arrive on
            // different queues. Remember the actual disappearance even if
            // this survey ran before MINIMIZESTART or MINIMIZEEND. Only
            // query missing HWNDs, never the whole desktop on a drag tick.
            foreach (var previous in Windows)
                if (!indices.ContainsKey(previous.Handle) && NativeMethods.IsIconic(previous.Handle))
                    RememberMinimized(previous.Handle);
        }
        if ((refresh || geometryChanged) && !frames.SequenceEqual(Windows))
        {
            Windows = frames.ToArray();
            Edges = VisibleEdges(Windows, width, height);
        }
        return moving;
    }

    // Fragments keep the complete frame. Clipping a ledge must never change its
    // local snow coordinates or create artificial rounded ends at an occluder.
    internal static List<Edge> VisibleEdges(IReadOnlyList<Frame> frames, double width, double height)
    {
        var result = new List<Edge>(frames.Count);
        for (int i = 0; i < frames.Count; i++)
        {
            var frame = frames[i];
            var box = frame.Bounds;
            if (!SupportsBank(frame, width, height)) continue;
            double left = Math.Max(0, box.Left), right = Math.Min(width, box.Right);
            while (right > left)
            {
                double end = right, resume = right;
                for (int j = 0; j < i; j++)
                {
                    var above = frames[j].Bounds;
                    // This is the contact line for physics, not a 16-DIP
                    // rectangular cut through every layer of the drawing.
                    if (above.Bottom <= box.Top || above.Right <= left || above.Left >= end ||
                        above.Top > box.Top) continue;
                    end = Math.Max(left, above.Left);
                    resume = above.Right;
                }
                if (end > left) result.Add(new Edge(frame, left, end));
                left = resume;
            }
        }
        return result;
    }
}
