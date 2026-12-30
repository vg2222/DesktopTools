using DesktopTools.Localization;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace DesktopTools.Native;

/// <summary>The app name and window title under a captured area, used for smart file names.</summary>
public sealed record WindowDescription(string App, string Title);

public static class NativeWindowService
{
    private static readonly DependencyProperty RestoreMaximizedProperty = DependencyProperty.RegisterAttached(
        "RestoreMaximized", typeof(bool), typeof(NativeWindowService), new PropertyMetadata(false));
    internal static Func<Window, bool?>? CapturePrivacyResolver { get; set; }
    public static nint GetForegroundWindowHandle() => NativeMethods.GetForegroundWindow();

    public static void Minimize(Window window)
    {
        window.SetValue(RestoreMaximizedProperty, window.WindowState == WindowState.Maximized);
        window.WindowState = WindowState.Minimized;
    }

    public static void ShowForeground(Window window)
    {
        DesktopTools.Presentation.WindowDismissal.Cancel(window);
        window.ShowActivated = true;
        if (window.WindowState == WindowState.Minimized)
        {
            bool restoreMaximized = (bool)window.GetValue(RestoreMaximizedProperty);
            window.WindowState = restoreMaximized ? WindowState.Maximized : WindowState.Normal;
            window.ClearValue(RestoreMaximizedProperty);
        }
        if (!window.IsVisible) window.Show();
        window.Activate();
        var handle = new WindowInteropHelper(window).Handle;
        // Raise only this app-owned window, without changing its persistent topmost preference.
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002);
        RestoreForeground(handle);
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (window.IsVisible && window.WindowState != WindowState.Minimized) window.Activate();
        }));
    }

    public static bool RestoreForeground(nint handle) => handle != IntPtr.Zero &&
        NativeMethods.IsWindow(handle) && NativeMethods.SetForegroundWindow(handle);

    public static void ConfigureOverlay(Window window, bool clickThrough)
    {
        window.ShowInTaskbar = false;
        window.Topmost = true;
        SetClickThrough(window, clickThrough);
    }

    public static void SetClickThrough(Window window, bool clickThrough)
    {
        window.Dispatcher.VerifyAccess();
        IntPtr hwnd = new WindowInteropHelper(window).EnsureHandle();
        Marshal.SetLastPInvokeError(0);
        long style = NativeMethods.GetWindowLongPtr(hwnd, -20).ToInt64();
        int readError = Marshal.GetLastWin32Error();
        if (style == 0 && readError != 0) throw new Win32Exception(readError);
        const long transparent = 0x20, noActivate = 0x08000000, toolWindow = 0x80;
        style |= toolWindow;
        style = clickThrough ? style | transparent | noActivate : style & ~(transparent | noActivate);
        Marshal.SetLastPInvokeError(0);
        IntPtr previous = NativeMethods.SetWindowLongPtr(hwnd, -20, new IntPtr(style));
        int writeError = Marshal.GetLastWin32Error();
        if (previous == IntPtr.Zero && writeError != 0) throw new Win32Exception(writeError);
        if (!NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020))
            throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("Could not update overlay input mode."));
        window.IsHitTestVisible = !clickThrough;
    }

    public static bool TryExcludeFromCapture(Window window, bool exclude, out string? error)
    {
        exclude = CapturePrivacyResolver?.Invoke(window) ?? exclude;
        window.Dispatcher.VerifyAccess();
        IntPtr hwnd = new WindowInteropHelper(window).EnsureHandle();
        return TryExcludeHandle(hwnd, exclude, out error);
    }

    // WDA_MONITOR replaces this app-owned window with blank content in supported captures.
    // Unlike WDA_EXCLUDEFROMCAPTURE, it must not reveal the windows underneath.
    public static void ApplySharingBlackout(Window window)
    {
        window.Dispatcher.VerifyAccess();
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        if (!NativeMethods.SetWindowDisplayAffinity(hwnd, 1))
            throw new Win32Exception(Marshal.GetLastWin32Error(), L.T("Windows could not activate sharing blackout. Your screen may still be visible."));
    }

    /// <summary>Requests affinity for an app-owned top-level popup or tooltip handle.</summary>
    public static bool TryExcludeHandle(nint hwnd, bool exclude, out string? error)
    {
        if (hwnd == IntPtr.Zero || !NativeMethods.IsWindow(hwnd))
        { error = L.T("The drawing control does not have a valid native window yet."); return false; }
        bool success = NativeMethods.SetWindowDisplayAffinity(hwnd, exclude ? 0x11u : 0u);
        error = success ? null : L.F($"Windows could not update capture exclusion: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        return success;
    }

    /// <summary>Optional decoration for opaque controls only. Never apply to an annotation canvas.</summary>
    public static void ApplyBackdrop(Window window, bool dark, bool transparency)
    {
        window.Dispatcher.VerifyAccess();
        if (window.AllowsTransparency) return;
        IntPtr hwnd = new WindowInteropHelper(window).EnsureHandle();
        int darkValue = dark ? 1 : 0;
        _ = NativeMethods.DwmSetWindowAttribute(hwnd, 20, ref darkValue, sizeof(int));
        // Custom regions own the whole silhouette. DWM's fixed eight-DIP
        // acrylic mask would otherwise remain visible beyond the larger corners.
        bool customFrame = RoundedWindowRegion.RadiusFor(window) > RoundedWindowRegion.Radius;
        int corners = customFrame ? 1 : 2; // DWMWCP_DONOTROUND / DWMWCP_ROUND
        _ = NativeMethods.DwmSetWindowAttribute(hwnd, 33, ref corners, sizeof(int));
        if (window.WindowStyle == WindowStyle.None)
        {
            int noFrameBorder = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE; the app draws the border.
            _ = NativeMethods.DwmSetWindowAttribute(hwnd, 34, ref noFrameBorder, sizeof(int));
        }
        HwndTarget? target = HwndSource.FromHwnd(hwnd)?.CompositionTarget;
        // The system backdrop has its own fixed corner mask. It otherwise
        // draws gray wedges outside the larger region of a custom dialog.
        bool supported = transparency && !customFrame &&
            !SystemParameters.HighContrast && SystemTransparencyEnabled() &&
            OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) && target != null &&
            NativeMethods.DwmIsCompositionEnabled(out bool composing) >= 0 && composing;
        if (supported)
        {
            int acrylic = 3; // DWMSBT_TRANSIENTWINDOW: Desktop Acrylic on Windows 11.
            var glass = new NativeMethods.Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            if (NativeMethods.DwmSetWindowAttribute(hwnd, 38, ref acrylic, sizeof(int)) >= 0 &&
                NativeMethods.DwmExtendFrameIntoClientArea(hwnd, ref glass) >= 0)
            {
                target!.BackgroundColor = Colors.Transparent;
                window.Background = Brushes.Transparent;
                RoundedWindowRegion.Attach(window, acrylic: true);
                return;
            }
            Debug.WriteLine("DesktopTools: optional system backdrop unavailable; using solid surface.");
        }
        int none = 1;
        _ = NativeMethods.DwmSetWindowAttribute(hwnd, 38, ref none, sizeof(int));
        var frame = new NativeMethods.Margins();
        _ = NativeMethods.DwmExtendFrameIntoClientArea(hwnd, ref frame);
        Color fallback = SystemParameters.HighContrast ? SystemColors.WindowColor :
            window.TryFindResource("Surface") is SolidColorBrush surface
                ? (Color)surface.GetAnimationBaseValue(SolidColorBrush.ColorProperty)
                : dark ? Color.FromRgb(18, 19, 21) : Color.FromRgb(242, 244, 248);
        fallback.A = 255;
        if (target != null) target.BackgroundColor = fallback;
        if (!SystemParameters.HighContrast && window.TryFindResource("Surface") is SolidColorBrush)
            window.SetResourceReference(Window.BackgroundProperty, "Surface");
        else window.Background = new SolidColorBrush(fallback);
        RoundedWindowRegion.Attach(window, acrylic: false);
    }

    private static bool SystemTransparencyEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("EnableTransparency") is not int value || value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        { return false; }
    }

    public static void SynchronizeDesktop()
    {
        int result = NativeMethods.DwmFlush();
        if (result < 0) Marshal.ThrowExceptionForHR(result);
    }
    /// <summary>
    /// The app and title of the topmost ordinary window that contains a point in physical virtual-desktop pixels, skipping hidden,
    /// minimized, cloaked and click-through windows, untitled tool windows, the desktop itself and windows of <paramref name="excludeProcessId"/>.
    /// Null when the point is outside every monitor or no such window is there. Never throws for windows of other or elevated processes.
    /// </summary>
    public static WindowDescription? DescribeTopWindowAt(int physicalX, int physicalY, int excludeProcessId)
    {
        if (NativeMethods.MonitorFromPoint(new NativeMethods.Point { X = physicalX, Y = physicalY }, 0) == IntPtr.Zero) return null;
        IntPtr found = IntPtr.Zero; uint foundProcess = 0;
        var text = new char[512];
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd)) return true;
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint process);
            if (excludeProcessId != 0 && process == (uint)excludeProcessId) return true;
            if (NativeMethods.DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true; // DWMWA_CLOAKED
            long exStyle = NativeMethods.GetWindowLongPtr(hwnd, -20).ToInt64(); // GWL_EXSTYLE
            if ((exStyle & 0x20) != 0) return true; // WS_EX_TRANSPARENT: click-through overlays are not what the user captured
            if ((exStyle & 0x80) != 0 && NativeMethods.GetWindowText(hwnd, text, text.Length) == 0) return true; // untitled WS_EX_TOOLWINDOW
            if (!NativeMethods.GetWindowRect(hwnd, out var r) || physicalX < r.Left || physicalX >= r.Right || physicalY < r.Top || physicalY >= r.Bottom) return true;
            found = hwnd; foundProcess = process; return false;
        }, IntPtr.Zero);
        if (found == IntPtr.Zero) return null;
        int classLength = NativeMethods.GetClassName(found, text, text.Length);
        string className = new(text, 0, Math.Max(0, classLength));
        if (className is "Progman" or "WorkerW") return null; // the bare desktop
        int titleLength = NativeMethods.GetWindowText(found, text, text.Length);
        string title = new(text, 0, Math.Max(0, titleLength));
        string app = DescribeProcess(foundProcess, out string exeName);
        // Store apps are hosted by ApplicationFrameHost; their window title is the app's own name.
        if (exeName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) && title.Length > 0) app = title;
        return new WindowDescription(app, title);
    }

    internal static string ProcessImagePath(uint processId)
    {
        IntPtr process = NativeMethods.OpenProcess(0x1000, false, processId); // PROCESS_QUERY_LIMITED_INFORMATION works for elevated processes too
        if (process == IntPtr.Zero) return "";
        try
        {
            var buffer = new char[1024]; uint size = (uint)buffer.Length;
            if (!NativeMethods.QueryFullProcessImageName(process, 0, buffer, ref size)) return "";
            return new string(buffer, 0, (int)size);
        }
        finally { NativeMethods.CloseHandle(process); }
    }

    private static string DescribeProcess(uint processId, out string exeName)
    {
        string path = ProcessImagePath(processId);
        exeName = Path.GetFileNameWithoutExtension(path);
        if (path.Length == 0) return "";
        try
        {
            string? description = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(description)) return description;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return exeName;
    }
}
