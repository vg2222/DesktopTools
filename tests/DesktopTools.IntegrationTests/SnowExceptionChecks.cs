using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopTools;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class SnowExceptionChecks
{
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    internal static async Task RunAsync()
    {
        string previous = Environment.CurrentDirectory;
        Environment.CurrentDirectory = Directory.CreateDirectory(Path.Combine(previous, $"exceptions-{Guid.NewGuid():N}")).FullName;
        try { await CheckAsync(); }
        finally { Environment.CurrentDirectory = previous; }
    }

    private static async Task CheckAsync()
    {
        using var controller = new AppController(true);
        if (!controller.UpdateSettings(s =>
        {
            s.WinterEffectsIntroduced = s.SharingWelcomeSeen = s.Animations = s.SnowInFullscreen = true;
            s.DesktopSnow = s.DesktopSnowPlay = s.DesktopWinterCountdown = true;
        })) throw new Exception(controller.Status);
        controller.OpenMain();
        var host = Application.Current.Windows.OfType<MainWindow>().Single();
        host.Navigate("Home");
        await Task.Delay(420);
        T Find<T>(string tag) where T : FrameworkElement => Walk(host).OfType<T>().Single(x => Equals(x.Tag, tag));
        void Click(string tag)
        {
            var button = Find<Button>(tag);
            if (!button.IsEnabled) throw new Exception("Unavailable action " + tag);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            host.UpdateLayout();
        }
        var screens = MonitorService.GetAll();
        var overlays = Application.Current.Windows.OfType<DesktopEffectsWindow>().ToArray();
        if (overlays.Length != screens.Count || overlays.Any(w => w.FallingLayer == 0))
            throw new Exception("Expected initial snow on every display");
        var ownName = Path.GetFileName(Environment.ProcessPath)!;
        Click("desktop-effects");
        await Task.Delay(380);
        Click("winter-exceptions");
        var input = Find<TextBox>("snow-app-name");
        input.Text = "*.exe";
        if (Find<Button>("snow-app-add").IsEnabled) throw new Exception("Wildcard accepted");
        input.Text = "Snow.Test.App.exe";
        Click("snow-app-add");
        input.Text = "sNoW.tEsT.aPp.ExE";
        if (Find<Button>("snow-app-add").IsEnabled || !controller.Settings.SnowExcludedApps.SequenceEqual(["Snow.Test.App.exe"]))
            throw new Exception("Duplicate entries are allowed");
        Click("snow-app-remove");
        if (controller.Settings.SnowExcludedApps.Length != 0) throw new Exception("Remove failed");
        input.Text = ownName;
        if (Find<Button>("snow-app-add").IsVisible) throw new Exception("Duplicate Add buttons for a running app");
        Click("snow-app-select");
        if (!controller.Settings.SnowExcludedApps.SequenceEqual([ownName], StringComparer.OrdinalIgnoreCase))
            throw new Exception("The running app was not saved");
        Click("snow-app-done");
        Click("winter-close");
        await Task.Delay(400);

        async Task ExpectPaused(string? display)
        {
            bool Correct() => overlays.All(w => w.Display.Id == display
                ? w.FallingLayer == 0 && !w.PhysicsRunning && w.MovingLayer.Handle == 0
                : w.FallingLayer != 0 && NativeMethods.IsWindowVisible(w.FallingLayer)) &&
                Application.Current.Windows.OfType<Window>().Count(w => w.IsVisible && Equals(w.Tag, "snow-playfield")) ==
                screens.Count - (display == null ? 0 : 1);
            for (int n = 0; n < 40 && !Correct(); n++) await Task.Delay(25);
            if (!Correct()) throw new Exception("Snow and play did not follow the foreground application on its own display");
            if (overlays.SelectMany(Walk).OfType<Border>().Count(b => b.IsVisible && Equals(b.Tag, "winter-countdown-widget")) != 1)
                throw new Exception("The exception also hid the clock");
        }
        // Desktop focus belongs to the user. Substitute only the active HWND
        // sample; use the actual process, monitor, overlay and timer lifecycle.
        nint active = 0;
        foreach (var overlay in overlays)
            overlay.ReadActiveWindow = (out bool dragging) => { dragging = false; return active; };
        var fixture = new Window { Width = 480, Height = 270, WindowStyle = WindowStyle.None, ShowActivated = false,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.DarkSlateBlue };
        try
        {
            fixture.Show();
            var hwnd = new WindowInteropHelper(fixture).Handle;
            active = hwnd;
            foreach (var screen in screens)
            {
                var area = screen.Bounds;
                foreach (bool full in new[] { false, true })
                {
                    if (!NativeMethods.SetWindowPos(hwnd, 0, (int)area.Left + (full ? 0 : 50), (int)area.Top + (full ? 0 : 110),
                        full ? (int)area.Width : 480, full ? (int)area.Height : 270, 0x14))
                        throw new Exception("Cannot move the test fixture");
                    await Task.Delay(230);
                    await ExpectPaused(screen.Id);
                }
                Console.WriteLine($"PASS windowed and fullscreen exceptions on {area.Size}, other screens and clock unaffected");
            }
            active = 0;
            await ExpectPaused(null);
            active = new WindowInteropHelper(host).Handle;
            await ExpectPaused(MonitorService.GetForWindow(host).Id);
        }
        finally { fixture.Close(); }
        await Task.Delay(300);
        Click("desktop-effects");
        await Task.Delay(400);
        Click("winter-exceptions");
        Click("snow-app-remove");
        await ExpectPaused(null);
        Click("snow-app-done");
        Click("winter-stop");
        Click("winter-exceptions");
        Find<TextBox>("snow-app-name").Text = "SnowFixture";
        Click("snow-app-add");
        Click("snow-app-done");
        Click("winter-close");
        await Task.Delay(400);
        using var restarted = new AppController(true);
        if (!restarted.Settings.SnowExcludedApps.SequenceEqual(["SnowFixture.exe"]) || restarted.Settings.DesktopSnow)
            throw new Exception("Exceptions did not survive restart independently of snowfall");
        await CheckPreviews();
        host.Close();
        Console.WriteLine("PASS picker, typed names, deduplication, removal, immediate resume and restart");
    }

    private static async Task CheckPreviews()
    {
        var source = new Window { Width = 480, Height = 270, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Background = Brushes.RoyalBlue };
        var host = new Window { Width = 580, Height = 510, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true };
        try
        {
            source.Show();
            nint hwnd = new WindowInteropHelper(source).Handle;
            var sample = new SnowApp("Sample.exe", hwnd, (uint)Environment.ProcessId, Environment.ProcessPath);
            var apps = Enumerable.Range(1, 14).Select(i => new SnowApp($"Fixture{i}.exe", hwnd, 0)).Prepend(sample).ToArray();
            var view = new SnowExceptionsView([], apps, _ => true, host.Close);
            var panel = new Border { Child = view, CornerRadius = new CornerRadius(18) };
            panel.SetResourceReference(Border.BackgroundProperty, "Surface");
            host.Content = panel;
            host.Show();
            nint owner = new WindowInteropHelper(host).Handle;
            var area = MonitorService.GetCurrent(true).WorkingArea;
            if (!NativeMethods.SetWindowPos(owner, 0, (int)area.Left + 70, (int)area.Top + 85, 580, 510, 0x14))
                throw new Exception("Could not place the thumbnail fixture");
            await Task.Delay(500);
            if (view.LivePreviews != 1) throw new Exception("Missing live preview or a stale window identity was accepted");
            if (!Walk(view).OfType<Image>().Any(i => i.Source != null)) throw new Exception("Missing executable icon fallback");
            if (Walk(view).OfType<Button>().Any(b => b.Tag is string id && id.StartsWith("snow-app-") && b.ActualHeight > 30))
                throw new Exception("Exception button exceeded its compact height");
            // Check only the center pixel of the fixture inside our own window.
            // This also catches a registered thumbnail behind the client area.
            async Task ExpectColor(Color expected)
            {
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    await Task.Delay(45);
                    var target = Walk(view).OfType<SnowWindowPreview>().Single(p => p.Live);
                    Point center = target.PointToScreen(new Point(target.ActualWidth / 2, target.ActualHeight / 2));
                    var point = new AutomationInput.PointI64 { X = (int)center.X, Y = (int)center.Y };
                    if (AutomationInput.WindowFromPoint(point) != owner) continue;
                    var bounds = new Rect(point.X, point.Y, 1, 1);
                    var pixel = new byte[4];
                    CaptureService.Capture(new MonitorInfo("fixture", bounds, bounds, 1, 1)).CopyPixels(pixel, 4, 0);
                    if (Math.Abs(pixel[0] - expected.B) < 14 && Math.Abs(pixel[1] - expected.G) < 14 &&
                        Math.Abs(pixel[2] - expected.R) < 14) return;
                }
                throw new Exception("The live preview did not display the test window color");
            }
            await ExpectColor(Colors.RoyalBlue);
            source.Background = Brushes.OrangeRed;
            await ExpectColor(Colors.OrangeRed);
            var list = Walk(view).OfType<ScrollViewer>().Single(v => v.Content is StackPanel);
            list.ScrollToEnd();
            await Task.Delay(130);
            if (view.LivePreviews != 0) throw new Exception("A scrolled preview escaped the list");
            list.ScrollToTop();
            await Task.Delay(130);
            await ExpectColor(Colors.OrangeRed);
            var search = Walk(view).OfType<TextBox>().Single();
            search.Text = "Fixture12";
            await Task.Delay(120);
            if (view.LivePreviews != 0) throw new Exception("Filtering left the previous preview on screen");
            search.Clear();
            await Task.Delay(130);
            if (view.LivePreviews != 1) throw new Exception("Clearing the filter did not resume previews");
            host.Close();
            await Task.Delay(400);
            if (view.LivePreviews != 0) throw new Exception("Closing the picker retained a thumbnail");
            Console.WriteLine("PASS live thumbnail pixels, compact actions, scrolling, filtering and cleanup");
        }
        finally
        {
            if (host.IsVisible) host.Close();
            source.Close();
        }
    }
}
