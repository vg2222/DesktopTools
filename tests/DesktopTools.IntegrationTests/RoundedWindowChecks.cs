using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopTools;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class RoundedWindowChecks
{
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);

    internal static async Task ProfilesAsync()
    {
        using var controller = new AppController(true);
        controller.Settings.Animations = false;
        controller.Settings.Theme = "Dark";
        controller.Settings.Transparency = true;
        controller.Settings.HideMainWindowFromCapture = false;
        controller.ApplyTheme();
        var backing = new Window
        {
            Width = 1040, Height = 720, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
            Background = new SolidColorBrush(Color.FromRgb(12, 176, 92))
        };
        try
        {
            backing.Show();
            foreach (Window window in new Window[] { new MainWindow(controller), new SetupWindow(controller, true) })
            {
                window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                window.Owner = backing;
                window.Width = 910; window.Height = 590;
                window.Show();
                try
                {
                    var hwnd = new WindowInteropHelper(window).Handle;
                    NativeWindowService.TryExcludeFromCapture(window, false, out _);
                    await Task.Delay(350);
                    foreach (string profile in System.Linq.Enumerable.Append(DesktopTools.Core.AppSettings.CornerStyles, "Windows"))
                    {
                        if (!controller.UpdateSettings(s => s.CornerStyle = profile) || ContourBorder.GetProfile(window) != profile)
                            throw new Exception($"Could not apply {profile} through settings");
                        foreach (bool glass in new[] { true, false })
                        {
                            NativeWindowService.ApplyBackdrop(window, true, glass);
                            window.Width += glass ? 8 : -8;
                            await Task.Delay(180);
                            AssertRegion(window, true);
                            if (window is MainWindow)
                            {
                                // Simulate a frame rebuild while in the tray, with no resize on return.
                                window.Hide();
                                if (SetWindowRgn(hwnd, 0, false) == 0) throw new Exception("Could not reset the test frame");
                                window.Show();
                                await Task.Delay(120);
                                AssertRegion(window, true);
                            }
                            if (profile == "Windows" && RoundedWindowRegion.RadiusFor(window) != 8)
                                throw new Exception("Windows corners lost their original radius");
                            if (DwmGetWindowAttribute(hwnd, 38, out int backdrop, sizeof(int)) >= 0 && backdrop != 1 &&
                                !(profile == "Windows" && glass && backdrop == 3))
                                throw new Exception($"System backdrop leaked into {profile} corners");
                            GetWindowRect(hwnd, out var r);
                            GetWindowRect(new WindowInteropHelper(backing).Handle, out var guard);
                            if (r.Left < guard.Left || r.Top < guard.Top || r.Right > guard.Right || r.Bottom > guard.Bottom)
                                throw new Exception("Test window left the synthetic background");
                            var region = CreateRectRgn(0, 0, 0, 0);
                            try
                            {
                                GetWindowRgn(hwnd, region);
                                using var pixels = new System.Drawing.Bitmap(80, 80);
                                using (var g = System.Drawing.Graphics.FromImage(pixels))
                                    for (int i = 0; i < 4; i++)
                                        g.CopyFromScreen(i % 2 == 0 ? r.Left : r.Right - 40, i < 2 ? r.Top : r.Bottom - 40,
                                            i % 2 * 40, i / 2 * 40, new System.Drawing.Size(40, 40));
                                int outside = 0;
                                for (int y = 0; y < 80; y++)
                                for (int x = 0; x < 80; x++)
                                {
                                    int px = x < 40 ? x : r.Right - r.Left - 80 + x;
                                    int py = y < 40 ? y : r.Bottom - r.Top - 80 + y;
                                    if (PtInRegion(region, px, py)) continue;
                                    outside++;
                                    var color = pixels.GetPixel(x, y);
                                    if (color.G - color.R < 60 || color.G - color.B < 30)
                                        throw new Exception($"Unexpected corner pixel on {window.GetType().Name} {profile} glass={glass} at {x},{y}: {color}");
                                }
                                if (outside < (profile == "Windows" ? 4 : 40)) throw new Exception("The corner mask was lost after resizing");
                            }
                            finally { DeleteObject(region); }
                        }
                    }
                    window.WindowState = WindowState.Maximized; await Task.Delay(160);
                    AssertRegion(window, false);
                    window.WindowState = WindowState.Normal; await Task.Delay(160);
                    AssertRegion(window, true);
                }
                finally { window.Hide(); window.Close(); }
            }
        }
        finally { backing.Close(); }
    }

    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        controller.UpdateSettings(s => { s.Animations = false; s.Transparency = false; });
        controller.UpdateSettings(s => { s.Theme = "Dark"; s.HideMainWindowFromCapture = false; });
        await CheckCompositedEdges();
        controller.OpenMain();
        var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        foreach (var window in new Window[] { main, new ImageToolsWindow(_ => { }), new TextToolsWindow(controller) })
        {
            try
            {
                window.Show(); await Task.Delay(100);
                // Simulate DWM not supplying corners, as in a VM. The native region must suffice.
                int noRounding = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(window).Handle, 33, ref noRounding, sizeof(int));
                AssertRegion(window, true);
                if (window.ResizeMode == ResizeMode.CanResizeWithGrip)
                    throw new Exception("Native white resize grip still visible");
                if (window.Content is FrameworkElement { Clip: RectangleGeometry clipShape } panel)
                {
                    var dpi = VisualTreeHelper.GetDpi(panel);
                    var handle = new WindowInteropHelper(window).Handle;
                    var actual = CreateRectRgn(0, 0, 0, 0);
                    try
                    {
                        GetWindowRgn(handle, actual);
                        for (int y = 0; y < 12 * dpi.DpiScaleY; y++)
                        for (int x = 0; x < 12 * dpi.DpiScaleX; x++)
                        {
                            foreach (int px in new[] { x, (int)Math.Round(panel.ActualWidth * dpi.DpiScaleX) - 1 - x })
                            foreach (int py in new[] { y, (int)Math.Round(panel.ActualHeight * dpi.DpiScaleY) - 1 - y })
                                if (PtInRegion(actual, px, py) && !clipShape.FillContains(new Point((px+.5)/dpi.DpiScaleX, (py+.5)/dpi.DpiScaleY)))
                                    throw new Exception($"Exposed backdrop pixel at {px},{py} in {window.GetType().Name}");
                        }
                    }
                    finally { DeleteObject(actual); }
                }
                if (window == main)
                {
                    main.Topmost = true;
                    main.Navigate("Settings");
                    await Task.Delay(150);
                    var reset = new ConfirmationDialog("Reset all app data",
                        "Delete all local DesktopTools settings and notes and restart the app? This cannot be undone. Files you exported elsewhere will remain. Downloaded AI models and translation packs are deleted too.",
                        "Delete app data") { Owner = main };
                    try
                    {
                        reset.Show();
                        NativeWindowService.TryExcludeFromCapture(reset, false, out _);
                        await Task.Delay(220);
                        GetWindowRect(new WindowInteropHelper(reset).Handle, out var r);
                        GetWindowRect(new WindowInteropHelper(main).Handle, out var owner);
                        if (r.Left < owner.Left || r.Top < owner.Top || r.Right > owner.Right || r.Bottom > owner.Bottom)
                            throw new Exception("Reset prompt is outside the test Settings window");
                        // Do not save an unrelated foreground window if the desktop changes.
                        var dialogHandle = new WindowInteropHelper(reset).Handle;
                        var ownerHandle = new WindowInteropHelper(main).Handle;
                        for (int y = r.Top; y < r.Bottom; y += 12)
                        for (int x = r.Left; x < r.Right; x += 12)
                        {
                            var hit = WindowFromPoint(new System.Drawing.Point(x, y));
                            if (hit != dialogHandle && hit != ownerHandle)
                                throw new Exception("Test dialog was obscured");
                        }
                        using var pixels = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top);
                        using (var g = System.Drawing.Graphics.FromImage(pixels))
                            g.CopyFromScreen(r.Left, r.Top, 0, 0, pixels.Size);
                        pixels.Save("reset-over-settings.png", System.Drawing.Imaging.ImageFormat.Png);
                    }
                    finally { reset.Close(); main.Topmost = false; }
                    var shell = (FrameworkElement)main.Content;
                    main.Width = 1080; main.Height = 650; await Task.Delay(60);
                    var dialog = new Window { Width = 400, Height = 240, Content = new System.Windows.Controls.Grid() };
                    main.ShowEmbeddedDialog(dialog);
                    main.Width = 1280; main.Height = 800; await Task.Delay(80);
                    dialog.Close();
                    foreach (var size in new[] { new Size(1280, 800), new Size(920, 580), new Size(1240, 770) })
                    {
                        main.Width = size.Width; main.Height = size.Height; await Task.Delay(80);
                        foreach (var surface in new[] { shell, (FrameworkElement)main.Content })
                            if (surface.Clip is Geometry clip && clip.Bounds.Size != surface.RenderSize)
                                throw new Exception($"Stale clip after embedded dialog: {clip.Bounds.Size} vs {surface.RenderSize}");
                    }
                }
                window.Width += 37; window.Height += 19; await Task.Delay(100);
                AssertRegion(window, true);
                window.WindowState = WindowState.Maximized; await Task.Delay(100);
                AssertRegion(window, false);
                window.WindowState = WindowState.Normal; await Task.Delay(100);
                AssertRegion(window, true);
                NativeWindowService.ApplyBackdrop(window, false, true); await Task.Delay(100);
                AssertRegion(window, true);
            }
            finally { window.Close(); }
        }
        var overlay = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Width = 100, Height = 100 };
        try
        {
            overlay.Show(); NativeWindowService.ApplyBackdrop(overlay, true, false); await Task.Delay(30);
            AssertRegion(overlay, false);
        }
        finally { overlay.Close(); }
    }

    private static async Task CheckCompositedEdges()
    {
        var backing = new Window
        {
            Width = 660, Height = 470, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
            Background = new SolidColorBrush(Color.FromRgb(32, 32, 32))
        };
        try
        {
            backing.Show();
            foreach (var dialog in new Window[] {
                new ConfirmationDialog("Open .md files in DesktopTools?", "Set DesktopTools as your default Markdown app in Windows Settings.", "Open Settings", "File"),
                new AutomationSaveChangesWindow(() => null, "Notes.md"),
                new Window { Width = 414, Height = 264, ResizeMode = ResizeMode.CanResize,
                    Content = Ui.Card(new System.Windows.Controls.Grid()), WindowStartupLocation = WindowStartupLocation.CenterOwner } })
            {
                if (dialog.GetType() == typeof(Window)) UtilityWindowChrome.EnableBackdrop(dialog);
                dialog.Owner = backing;
                dialog.Show();
                try
                {
                    NativeWindowService.TryExcludeFromCapture(dialog, false, out _);
                    foreach (bool glass in new[] { false, true })
                    {
                        NativeWindowService.ApplyBackdrop(dialog, true, glass);
                        await Task.Delay(180);
                        var hwnd = new WindowInteropHelper(dialog).Handle;
                        GetWindowRect(hwnd, out var r);
                        GetWindowRect(new WindowInteropHelper(backing).Handle, out var guard);
                        if (r.Left < guard.Left + 4 || r.Top < guard.Top + 4 || r.Right > guard.Right - 4 || r.Bottom > guard.Bottom - 4)
                            throw new Exception("Test window left its synthetic background");
                        if (dialog is ConfirmationDialog or AutomationSaveChangesWindow)
                        {
                            if (!dialog.AllowsTransparency || dialog.Background != Brushes.Transparent)
                                throw new Exception("Focus dialog has a second opaque frame");
                            using var composite = new System.Drawing.Bitmap(r.Right - r.Left, r.Bottom - r.Top);
                            using (var g = System.Drawing.Graphics.FromImage(composite))
                                g.CopyFromScreen(r.Left, r.Top, 0, 0, composite.Size);
                            composite.Save($"composite-{dialog.GetType().Name}-{glass}.png", System.Drawing.Imaging.ImageFormat.Png);
                            // The only pixels outside the rounded card are the owner's
                            // background and a gradual shadow, never a second frame.
                            int inset = (int)Math.Round(16 * VisualTreeHelper.GetDpi(dialog).DpiScaleX);
                            for (int i = 1; i < inset + 3; i++)
                            {
                                foreach (int x in new[] { i, composite.Width - 1 - i })
                                foreach (int y in new[] { i, composite.Height - 1 - i })
                                {
                                    var pixel = composite.GetPixel(x, y);
                                    if (pixel.R > 33 || pixel.R < 23 || Math.Abs(pixel.R - pixel.B) > 2)
                                        throw new Exception($"Unexpected corner at {x},{y}: {pixel}");
                                }
                            }
                        }
                        using var pixels = new System.Drawing.Bitmap(80, 80);
                        using (var g = System.Drawing.Graphics.FromImage(pixels))
                            for (int i = 0; i < 4; i++)
                                g.CopyFromScreen(i % 2 == 0 ? r.Left - 4 : r.Right - 36, i < 2 ? r.Top - 4 : r.Bottom - 36,
                                    i % 2 * 40, i / 2 * 40, new System.Drawing.Size(40, 40));
                        pixels.Save($"edges-{dialog.GetType().Name}-{glass}.png", System.Drawing.Imaging.ImageFormat.Png);
                        if (!SystemParameters.HighContrast)
                            for (int y = 0; y < 16; y++)
                            for (int x = 0; x < 16; x++)
                                foreach (var px in new[] { x, 79 - x })
                                foreach (var py in new[] { y, 79 - y })
                                    if (pixels.GetPixel(px, py).R > 36)
                                        throw new Exception($"Bright corner at {px},{py} on {dialog.GetType().Name}, glass={glass}");
                    }
                }
                finally { dialog.Close(); }
            }
        }
        finally { backing.Close(); }
    }

    private static void AssertRegion(Window window, bool rounded)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var region = CreateRectRgn(0, 0, 0, 0);
        try
        {
            int kind = GetWindowRgn(hwnd, region);
            if (!rounded)
            {
                if (kind != 0 && !PtInRegion(region, 0, 0)) throw new Exception("Unexpected rounding on maximized/layered window");
                return;
            }
            GetWindowRect(hwnd, out var bounds);
            int width = bounds.Right - bounds.Left, height = bounds.Bottom - bounds.Top;
            if (kind == 0 || PtInRegion(region, 0, 0) || PtInRegion(region, width - 1, 0) ||
                PtInRegion(region, 0, height - 1) || PtInRegion(region, width - 1, height - 1) ||
                !PtInRegion(region, width / 2, 0) || !PtInRegion(region, width / 2, height - 1) ||
                !PtInRegion(region, width - 1, height / 2))
                throw new Exception("Native rounded bounds incorrect: " + window.GetType().Name);
        }
        finally { DeleteObject(region); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Bounds { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Bounds bounds);
    [DllImport("user32.dll")] private static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] private static extern bool PtInRegion(nint region, int x, int y);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint value);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
