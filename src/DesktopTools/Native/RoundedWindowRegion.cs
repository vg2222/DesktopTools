using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;

namespace DesktopTools.Native;

// DWM deliberately suppresses corner rounding in VMs. Clip the actual HWND, not
// just its WPF content: an opaque composition background otherwise fills the corners.
internal sealed class RoundedWindowRegion
{
    internal const double Radius = 8;
    internal static double RadiusFor(Window window)
    {
        // Both the backdrop decision and the HWND clip must use the same radius.
        // WindowChrome alone only knows the standard Windows corner size.
        double radius = WindowChrome.GetWindowChrome(window)?.CornerRadius.TopLeft ?? 0;
        return window.GetValue(ProfileProperty) switch
        {
            "Windows" => Radius,
            "Soft round" => 17,
            "Squircle" => 34,
            "Pill" => 29,
            _ => radius > 0 ? radius : Radius
        };
    }
    private static readonly ConditionalWeakTable<Window, RoundedWindowRegion> attached = new();
    private static readonly DependencyProperty ProfileProperty = DependencyProperty.RegisterAttached(
        "Profile", typeof(string), typeof(RoundedWindowRegion), new PropertyMetadata(""));
    internal static void SetProfile(Window window, string style)
    {
        window.SetValue(ProfileProperty, style);
        if (WindowChrome.GetWindowChrome(window) is { } chrome) ConfigureChrome(window, chrome);
        if (attached.TryGetValue(window, out var region)) region.Queue();
    }

    internal static void ConfigureChrome(Window window, WindowChrome chrome)
    {
        // Keep WPF's frame in sync with DWM when switching styles on a live window.
        bool customFrame = RadiusFor(window) > Radius;
        chrome.CornerRadius = new CornerRadius(customFrame ? 0 : Radius);
        chrome.GlassFrameThickness = new Thickness(customFrame ? 0 : -1);
    }

    private readonly Window window;
    private readonly HwndSource source;
    private bool queued, closed, applying, acrylic;

    internal static void Attach(Window window, bool acrylic)
    {
        if (window.AllowsTransparency || window.WindowStyle != WindowStyle.None) return;
        if (attached.TryGetValue(window, out var existing))
        {
            existing.acrylic = acrylic;
            existing.Apply();
            return;
        }
        var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
        if (source != null) attached.Add(window, new RoundedWindowRegion(window, source, acrylic));
    }

    private RoundedWindowRegion(Window window, HwndSource source, bool acrylic)
    {
        this.window = window; this.source = source; this.acrylic = acrylic;
        source.AddHook(Hook);
        window.Loaded += OnLoaded;
        window.SizeChanged += OnSizeChanged;
        window.StateChanged += OnStateChanged;
        window.Closed += OnClosed;
        // Clip the HWND before it is shown, including while DWM is presenting
        // the first frame. Subsequent layout and DPI changes still coalesce.
        Apply();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => Queue();
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Queue();
    private void OnStateChanged(object? sender, EventArgs e) => Queue();
    private nint Hook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (applying || closed) return 0;
        // A tray restore need not send WM_SIZE. Restore the mask before the first
        // visible frame, then reconcile any later WindowChrome frame changes.
        if (message == 0x0018 && wParam != 0) // WM_SHOWWINDOW
        {
            Apply();
            Queue();
        }
        else if (message == 0x0047 && lParam != 0) // WM_WINDOWPOSCHANGED
        {
            var position = Marshal.PtrToStructure<WindowPosition>(lParam);
            if ((position.Flags & (0x0020 | 0x0040)) != 0) Queue(); // FRAMECHANGED or SHOWWINDOW
        }
        // Run after WindowChrome has finished its own region/frame updates.
        else if (message is 0x0005 or 0x02E0 or 0x031E or 0x031A) Queue(); // SIZE, DPICHANGED, DWMCOMPOSITIONCHANGED, THEMECHANGED
        return 0;
    }

    private void Queue()
    {
        if (queued || closed) return;
        queued = true;
        window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            queued = false;
            Apply();
        }));
    }

    private void Apply()
    {
        if (closed || applying || source.IsDisposed || window.WindowState == WindowState.Minimized) return;
        applying = true;
        try
        {
            if (window.WindowState == WindowState.Maximized)
            {
                SetWindowRgn(source.Handle, 0, true);
                return;
            }
            if (!GetWindowRect(source.Handle, out var bounds)) return;
            int width = bounds.Right - bounds.Left, height = bounds.Bottom - bounds.Top;
            if (width <= 0 || height <= 0) return;
            // Paint beneath the antialiased edge of the native 8-DIP acrylic
            // mask. Matching its nominal radius still leaves a one-pixel seam.
            double radius = RadiusFor(window);
            if (acrylic) radius = Math.Min(radius, 4);
            string profile = (string)window.GetValue(ProfileProperty);
            double physical = Math.Min(radius * GetDpiForWindow(source.Handle) / 96d, Math.Min(width, height) / 2d);
            int diameter = Math.Max(2, (int)Math.Round(physical * 2));
            nint region = profile == "Squircle" ? SquircleRegion(width, height, physical) :
                CreateRoundRectRgn(0, 0, width + 1, height + 1, diameter, diameter);
            if (region == 0) return;
            // A show, resize and frame update can all describe the same bounds.
            // Avoid another non-client repaint if Windows kept the correct mask.
            nint current = CreateRectRgn(0, 0, 0, 0);
            try
            {
                if (current != 0 && GetWindowRgn(source.Handle, current) != 0 && EqualRgn(current, region)) return;
                if (SetWindowRgn(source.Handle, region, true) != 0) region = 0; // Windows owns it now.
            }
            finally
            {
                if (current != 0) DeleteObject(current);
                if (region != 0) DeleteObject(region);
            }
        }
        finally { applying = false; }
    }

    private static nint SquircleRegion(int width, int height, double radius)
    {
        const int steps = 24;
        var points = new RegionPoint[4 * (steps + 1)];
        for (int i = 0; i <= steps; i++)
        {
            double t = (double)i / steps, u = 1 - t;
            double x = radius * (u * u * u + 3 * .22 * u * u * t);
            double y = radius * (t * t * t + 3 * .22 * t * t * u);
            int dx = (int)Math.Round(x), dy = (int)Math.Round(y);
            points[i] = new(width - dx, dy);
            points[steps + 1 + i] = new(width - dy, height - dx);
            points[2 * (steps + 1) + i] = new(dx, height - dy);
            points[3 * (steps + 1) + i] = new(dy, dx);
        }
        return CreatePolygonRgn(points, points.Length, 1);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RegionPoint(int x, int y) { public int X = x, Y = y; }
    [DllImport("gdi32.dll")] private static extern nint CreatePolygonRgn([In] RegionPoint[] points, int count, int mode);

    private void OnClosed(object? sender, EventArgs e)
    {
        closed = true;
        source.RemoveHook(Hook);
        window.Loaded -= OnLoaded; window.SizeChanged -= OnSizeChanged;
        window.StateChanged -= OnStateChanged; window.Closed -= OnClosed;
        attached.Remove(window);
    }

    [StructLayout(LayoutKind.Sequential)] private struct Bounds { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct WindowPosition
    {
        public nint Window, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Bounds rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool EqualRgn(nint first, nint second);
    [DllImport("gdi32.dll")] private static extern nint CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint value);
}
