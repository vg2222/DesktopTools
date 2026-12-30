using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.Presentation;
using DesktopTools.UI;

internal static class WinterOfferChecks
{
    internal static async Task RunAsync()
    {
        string previous = Environment.CurrentDirectory;
        Environment.CurrentDirectory = Directory.CreateDirectory(Path.Combine(previous, "winter-" + Guid.NewGuid().ToString("N"))).FullName;
        try { await RunIsolatedAsync(); }
        finally { Environment.CurrentDirectory = previous; }
    }

    private static async Task RunIsolatedAsync()
    {
        SnowMotionChecks.Run();
        using var controller = new AppController(true);
        controller.OpenMain();
        var host = Application.Current.Windows.OfType<MainWindow>().Single();
        host.Width = 960;
        host.Height = 650;
        foreach (bool apply in new[] { false, true })
        {
            if (!controller.UpdateSettings(s =>
            {
                s.Language = apply ? "en" : "ru";
                s.Theme = apply ? "Light" : "Dark";
                s.Animations = !apply;
                s.NewYearTheme = false;
                s.SharingWelcomeSeen = true;
                s.WinterOfferSeen = 0;
                s.WinterEffectsIntroduced = false;
                NewYear.QueueOffer(s, DateTime.Now);
            })) throw new Exception(controller.Status);
            DesktopTools.Localization.L.Use(controller.Settings.Language);
            if (NewYear.InSeason(DateTime.Now) && !SystemParameters.HighContrast)
                controller.OpenStartupWelcome();
            else
                host.ShowEmbeddedDialog(new WinterWelcomeWindow(false, choice =>
                    controller.UpdateSettings(s => NewYear.FinishOffer(s, NewYear.Year(DateTime.Now), choice))));
            await Task.Delay(550);
            var buttons = Walk(host).OfType<Button>().Where(b => b.IsVisible && b.Tag is "winter-apply" or "winter-keep").ToArray();
            if (buttons.Length != 2 || buttons.Any(b => b.ActualWidth < 50 || !b.IsEnabled || Ui.GetGlyph(b) != null))
                throw new Exception("Expected two enabled, text-only seasonal actions");
            AutomationUiChecks.Save(host, $"winter-offer-{controller.Settings.Language}.png");
            buttons.Single(b => Equals(b.Tag, apply ? "winter-apply" : "winter-keep")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(550);
            if (apply && NewYear.InSeason(DateTime.Now) && !SystemParameters.HighContrast)
            {
                // The introduction is posted at ApplicationIdle after closing the offer.
                for (int i = 0; i < 60 && !controller.Settings.WinterEffectsIntroduced; i++)
                    await Task.Delay(25);
                if (!controller.Settings.WinterEffectsIntroduced || controller.Settings.WinterEffectsPending ||
                    !Walk(host).OfType<TextBlock>().Any(x => Equals(x.Tag, "winter-intro")))
                    throw new Exception("Applying the theme did not introduce desktop effects");
                var backdrop = Walk(host).OfType<Grid>().Single(x => Equals(x.Tag, "app-modal"));
                backdrop.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = UIElement.MouseLeftButtonDownEvent, Source = backdrop });
                await Task.Delay(450);
            }
            controller.OpenStartupWelcome();
            if (host.HasModal || controller.Settings.NewYearTheme != apply || controller.Settings.WinterOfferPending != 0)
                throw new Exception("Choice was lost or update welcome opened twice");
        }
        await CheckEffectsAsync(controller, host);
        controller.UpdateSettings(s =>
        {
            s.DesktopSnow = s.DesktopSnowPlay = s.DesktopWinterCountdown = true;
            s.DesktopSnowDensity = 130;
            s.WinterCountdownMonitor = "unplugged-display";
        });
        using (var restarted = new AppController(true))
        {
            restarted.RestoreDesktopEffects();
            await Task.Delay(250);
            var restored = Application.Current.Windows.OfType<DesktopEffectsWindow>().ToArray();
            if (restored.Length != MonitorService.GetAll().Count ||
                restored.SelectMany(Walk).OfType<Border>().Count(b => Equals(b.Tag, "winter-countdown-widget")) != 1 ||
                Application.Current.Windows.OfType<Window>().Count(w => Equals(w.Tag, "snow-playfield")) != restored.Length)
                throw new Exception("Tray startup did not restore snow, play and one countdown after a display change");
            restarted.OpenMain();
            await Task.Delay(250);
            var newHost = Application.Current.Windows.OfType<MainWindow>().Single(w => w != host);
            if (newHost.HasModal || Application.Current.Windows.OfType<DesktopEffectsWindow>().Count() != restored.Length)
                throw new Exception("Showing the restored app duplicated effects or repeated the hint");
            newHost.StopDesktopEffects();
            restarted.UpdateSettings(s => s.DesktopSnow = s.DesktopSnowPlay = s.DesktopWinterCountdown = false);
            newHost.Hide();
        }
        host.Close();
    }

    private static async Task CheckEffectsAsync(AppController controller, MainWindow host)
    {
        var newYear = new DateTime(2027, 1, 1);
        CheckBannerTranslations(newYear);
        foreach (bool compact in new[] { false, true })
        {
            var clock = new WinterCountdown(compact);
            clock.Update(newYear.AddSeconds(-1));
            clock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = clock.DesiredSize.Width;
            if (clock.Target.Child is not TextBlock label || label.Text != (compact ? "Until 2027" : "Countdown to 2027") ||
                !Walk(clock).OfType<TextBlock>().Any(x => x.Text == "01"))
                throw new Exception("Countdown lost its year or leading zero");
            clock.Update(newYear.AddDays(-12));
            clock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (clock.DesiredSize.Width != width) throw new Exception("Countdown changed width with the digits");
            clock.Arrange(new Rect(clock.DesiredSize));
            var columns = clock.Children.OfType<StackPanel>().ToArray();
            var centers = columns.Select(c => c.TranslatePoint(new Point(c.ActualWidth / 2, 0), clock).X).ToArray();
            if (columns.Length != 4 || columns.Select(c => c.ActualWidth).Distinct().Count() != 1 ||
                Math.Abs(centers[1] - centers[0] - (centers[2] - centers[1])) > .01 ||
                Math.Abs(centers[1] - centers[0] - (centers[3] - centers[2])) > .01)
                throw new Exception("Countdown columns have uneven widths or spacing");
            clock.Update(newYear);
            if (clock.Visibility != Visibility.Collapsed || !label.Text.Contains("Happy New Year!"))
                throw new Exception("Countdown did not switch to the New Year greeting");
        }
        T Find<T>(string tag) where T : FrameworkElement => Walk(host).OfType<T>().Single(x => Equals(x.Tag, tag));
        void Click(string tag) => Find<Button>(tag).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        controller.UpdateSettings(s =>
        {
            s.Animations = true;
            s.Theme = "Dark";
            s.NewYearTheme = true;
            s.SnowInFullscreen = false;
        });
        host.Width = 1080;
        host.Height = 800;
        host.Navigate("Home");
        await Task.Delay(350);
        AutomationUiChecks.Save(host, "winter-home-en.png");
        CheckHeader(host, "en");
        await SnowMotionChecks.CheckNativeFrame(host);
        host.Width = 1280;
        await Task.Delay(250);
        AutomationUiChecks.Save(host, "winter-home-wide.png");
        CheckHeader(host, "wide");
        DesktopTools.Localization.L.Use("ru");
        host.Width = host.MinWidth;
        host.Navigate("Home");
        await Task.Delay(350);
        AutomationUiChecks.Save(host, "winter-home-ru.png");
        CheckHeader(host, "ru");
        DesktopTools.Localization.L.Use("en");
        host.Width = 1080;
        host.Navigate("Home");
        await Task.Delay(350);
        Click("desktop-effects");
        await Task.Delay(500);
        host.UpdateLayout();
        var menu = Find<Border>("winter-menu");
        var preview = Walk(menu).OfType<Snowfall>().Single();
        if (preview.Running != (Motion.Enabled && host.IsActive) || Walk(menu).OfType<ComboBox>().Any() ||
            Walk(host).OfType<Snowfall>().Any(s => s != preview && s.Running))
            throw new Exception("Unexpected preview motion or obsolete weather picker");
        AutomationUiChecks.Save(host, "effects-menu.png");
        if (NewYear.InSeason(DateTime.Now) && !SystemParameters.HighContrast)
        {
            if (!Walk(menu).OfType<TextBlock>().Any(x => x.Text == "December 1 – January 14"))
                throw new Exception("Damaged date range in winter menu");
        }
        if (Walk(menu).OfType<FrameworkElement>().Any(x => x.Tag is "winter-gift" or "winter-rings"))
            throw new Exception("Retired effects are still visible");
        var frames = new SnowWindowSurvey.Frame[] {
            new(1, new Rect(100, 40, 100, 180)), new(2, new Rect(0, 100, 300, 240)) };
        var ledges = SnowWindowSurvey.VisibleEdges(frames, 800, 600);
        if (ledges.Count != 3 || ledges[1].Right != 100 || ledges[2].Left != 200 ||
            !SnowWindowSurvey.CoversMonitor(new Rect(-1, 0, 801, 600), 800, 600) ||
            SnowWindowSurvey.CoversMonitor(new Rect(0, 0, 800, 552), 800, 600))
            throw new Exception("Window occlusion or fullscreen detection failed");
        var hidden = SnowWindowSurvey.VisibleEdges([
            new(1, new Rect(-40, -2, 900, 600)),
            new(2, new Rect(50, 180, 400, 200))], 800, 600);
        if (hidden.Count != 0) throw new Exception("A covered ledge remained visible");
        var fullscreen = Find<CheckBox>("winter-fullscreen");
        fullscreen.IsChecked = true;
        if (!controller.Settings.SnowInFullscreen) throw new Exception("Fullscreen snow was not saved");
        Find<CheckBox>("winter-snow").IsChecked = true;
        Find<CheckBox>("winter-play").IsChecked = true;
        Find<CheckBox>("winter-countdown").IsChecked = true;
        var density = Find<Slider>("winter-density");
        var track = (Border)density.Parent;
        int originalDensity = controller.Settings.DesktopSnowDensity;
        // WPF synthesizes a pointer move during CaptureMouse. There is no
        // physical button down in this fixture, so keep that one event from
        // invoking the slider's lost-button recovery while modeling a drag.
        void Hold(object sender, MouseEventArgs e) => e.Handled = true;
        menu.PreviewMouseMove += Hold;
        try
        {
            if (!track.CaptureMouse() || !track.IsMouseCaptured) throw new Exception("Cannot start a density drag");
            density.Value = 110;
            density.Value = 130;
            if (controller.Settings.DesktopSnowDensity != originalDensity)
                throw new Exception($"Saved intermediate density during drag ({originalDensity} to {controller.Settings.DesktopSnowDensity}, captured {track.IsMouseCaptured})");
        }
        finally { track.ReleaseMouseCapture(); menu.PreviewMouseMove -= Hold; }
        if (controller.Settings.DesktopSnowDensity != 130) throw new Exception("Density was not saved on release");
        density.Value = 140;
        if (controller.Settings.DesktopSnowDensity != 140) throw new Exception("Keyboard density change was not saved");
        await Task.Delay(450);
        if (!controller.Settings.DesktopSnow || !controller.Settings.DesktopSnowPlay ||
            !controller.Settings.DesktopWinterCountdown || controller.Settings.DesktopSnowDensity != 140 ||
            string.IsNullOrEmpty(controller.Settings.WinterCountdownMonitor))
            throw new Exception("The effects selection was not saved");
        Window[] PlayWindows() => Application.Current.Windows.OfType<Window>()
            .Where(w => w.IsVisible && Equals(w.Tag, "snow-playfield")).ToArray();
        DesktopEffectsWindow[] Overlays() => Application.Current.Windows.OfType<DesktopEffectsWindow>().ToArray();
        var displays = MonitorService.GetAll();
        var overlays = Overlays();
        var plays = PlayWindows();
        var layers = overlays.Select(w => w.FallingLayer).ToArray();
        if (overlays.Length != displays.Count || plays.Length != displays.Count ||
            overlays.SelectMany(Walk).OfType<Border>().Count(b => b.IsVisible && Equals(b.Tag, "winter-countdown-widget")) != 1)
            throw new Exception("Expected snow on each display with a single countdown");
        foreach (var display in displays)
        {
            var effect = overlays.Single(w => w.Display.Id == display.Id);
            var game = plays.Single(w => MonitorService.GetForWindow(w).Id == display.Id);
            var gameField = Walk(game).OfType<SnowPlayfield>().Single();
            if (MonitorService.GetForWindow(effect).Id != display.Id ||
                Math.Abs(gameField.ActualWidth * display.ScaleX - display.Bounds.Width) > 1 ||
                Math.Abs(gameField.ActualHeight * display.ScaleY - display.Bounds.Height) > 1 ||
                Math.Abs(gameField.BottomInset * display.ScaleY - (display.Bounds.Bottom - display.WorkingArea.Bottom)) > 1 ||
                Motion.Enabled && (!NativeMethods.GetWindowRect(effect.FallingLayer, out var r) ||
                    r.Left != display.Bounds.Left || r.Top != display.Bounds.Top ||
                    r.Right != display.Bounds.Right || r.Bottom != display.Bounds.Bottom))
                throw new Exception("Desktop effects do not match monitor/work area " + display.Bounds);
            Console.WriteLine($"Snow and play surfaces verified on {display.Bounds}, scale {display.ScaleX}");
        }
        host.RefreshDesktopDisplays();
        if (Overlays().Length != overlays.Length || overlays.Any(w => !w.IsVisible) || plays.Any(w => !w.IsVisible))
            throw new Exception("A display refresh reset snow on an unchanged screen");
        var overlay = overlays.Single(w => w.Display.Id == MonitorService.GetForWindow(host).Id);
        var field = Walk(overlay).OfType<Snowfall>().Single();
        if (field.Running != Motion.Enabled || preview.Running || overlay.ShowActivated || overlay.ShowInTaskbar)
            throw new Exception("Incorrect desktop snow lifecycle");
        nint layer = overlay.FallingLayer;
        if (Motion.Enabled && (layer == 0 || !NativeMethods.IsWindowVisible(layer) || field.Present == null ||
            (NativeMethods.GetWindowLongPtr(layer, -20).ToInt64() & 0x080800A8) != 0x080800A8))
            throw new Exception("Falling snow must stay visible, click-through, topmost and non-activating");
        async Task MeasureSnow(string name, int ms)
        {
            var times = overlays.Select(_ => new System.Collections.Concurrent.ConcurrentQueue<double>()).ToArray();
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            var cpu = process.TotalProcessorTime;
            long allocated = GC.GetTotalAllocatedBytes();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var handlers = times.Select(list => (Action)(() => list.Enqueue(watch.Elapsed.TotalMilliseconds))).ToArray();
            for (int i = 0; i < overlays.Length; i++) overlays[i].SnowPresented += handlers[i];
            try { await Task.Delay(ms); }
            finally { for (int i = 0; i < overlays.Length; i++) overlays[i].SnowPresented -= handlers[i]; }
            double elapsed = watch.Elapsed.TotalSeconds;
            double cpuPercent = (process.TotalProcessorTime - cpu).TotalSeconds * 100 / (Environment.ProcessorCount * elapsed);
            Console.WriteLine($"{name} test process across {Environment.ProcessorCount} logical CPUs: {cpuPercent:F2}% CPU, " +
                $"{(GC.GetTotalAllocatedBytes() - allocated) / elapsed / 1024:F0} KiB/s allocated");
            for (int i = 0; i < times.Length; i++)
            {
                var samples = times[i].ToArray();
                var gaps = samples.Zip(samples.Skip(1), (a, b) => b - a).Order().ToArray();
                if (gaps.Length < ms / 110) throw new Exception($"Snow stopped presenting on display {i}");
                Console.WriteLine($"{name} display {i}: {gaps.Length} intervals, median {gaps[gaps.Length/2]:F1} ms, p95 {gaps[(int)(gaps.Length*.95)]:F1} ms, max {gaps[^1]:F1} ms");
            }
        }
        if (Motion.Enabled) await MeasureSnow("Ambient", 2200);
        var play = plays.Single(w => MonitorService.GetForWindow(w).Id == overlay.Display.Id);
        if (Walk(play).OfType<Button>().Any() || Walk(play).OfType<SnowToys>().Single().Count != 0)
            throw new Exception("Play should start with real banks and no toolbar or prebuilt figures");
        var playground = Walk(play).OfType<SnowPlayfield>().Single();
        if (Motion.Enabled) await SnowMotionChecks.VerifyRestoreAsync(playground, overlay,
            plays.ToDictionary(MonitorService.GetForWindow, w => Walk(w).OfType<SnowPlayfield>().Single()));
        if (Motion.Enabled) await SnowRestoreChecks.CheckOverlapAsync(playground, overlay);
        var toys = Walk(play).OfType<SnowToys>().Single();
        var floor = toys.Floor;
        // The real desktop may be completely covered. Give this input test a
        // known open stretch, then put a foreground window across part of it.
        playground.Update([], 0, 0, stack: [new(67, new Rect(160, floor - 80, 140, 110), false)], independentMotion: true);
        playground.UpdateLayout();
        if (playground.InputHitTest(new Point(230, floor - 5)) != null)
            throw new Exception("Taskbar snow intercepted an app beneath the overlay");
        if (playground.InputHitTest(new Point(125, floor - 5)) == null)
            throw new Exception("The bottom snow is not reachable with the mouse");
        var widget = Walk(overlay).OfType<Border>().Single(b => Equals(b.Tag, "winter-countdown-widget"));
        if (widget.Background is not ImageBrush || !widget.IsVisible || widget.IsHitTestVisible)
            throw new Exception("The countdown lost its illustration or intercepts desktop input");
        CheckWidgetCenter(widget);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            dc.DrawRectangle(new VisualBrush(widget), null, new Rect(widget.RenderSize));
        var bitmap = new RenderTargetBitmap((int)widget.ActualWidth * 2, (int)widget.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create("winter-widget.png")) encoder.Save(output);
        void Press(Key key)
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(play), Environment.TickCount, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            play.RaiseEvent(args);
            if (!args.Handled) throw new Exception($"Play mode ignored {key}");
        }
        if (!toys.PickUp(new Point(125, floor - 5))) throw new Exception("Could not scoop bottom snow");
        for (int i = 0; i < 10; i++) toys.MoveHeld(new Point(125, floor - 220));
        double start = toys.Item(0).Center.Y;
        toys.Release();
        if (Motion.Enabled)
        {
            if (!overlay.PhysicsRunning) throw new Exception("Dropping a ball did not start frame updates");
            await Task.Delay(180);
            if (toys.Item(0).Center.Y <= start + 1) throw new Exception("The overlay did not animate the falling snowball");
        }
        foreach (var other in plays.Where(w => w != play))
        {
            var otherField = Walk(other).OfType<SnowPlayfield>().Single();
            otherField.Update([], 0, 0, stack: [], independentMotion: true);
            var otherToys = Walk(other).OfType<SnowToys>().Single();
            if (!otherToys.PickUp(new Point(120, otherToys.Floor - 5)))
                throw new Exception("Could not scoop on an additional display");
            otherToys.Release();
        }
        Press(Key.Delete);
        await Task.Delay(150);
        if (overlay.PhysicsRunning) throw new Exception("An idle playfield kept a rendering subscription");
        if (Motion.Enabled)
        {
            playground.Scatter(new Point(230, 160), 80);
            if (!overlay.PhysicsRunning || playground.Powder.Count != 48)
                throw new Exception("Breaking a snowball failed to wake loose snow independently");
            await MeasureSnow("Scatter", 500);
            Press(Key.Delete);
            if (overlay.PhysicsRunning || playground.Powder.Count != 0)
                throw new Exception("Clearing a cascade left the fast timer or particles alive");
        }
        if (plays.Any(w => !w.IsVisible || Walk(w).OfType<SnowToys>().Single().Count != 0))
            throw new Exception("Delete failed to clear figures on all displays");
        Press(Key.Escape);
        if (controller.Settings.DesktopSnowPlay || !controller.Settings.DesktopSnow)
            throw new Exception("Escape did not persist the end of play mode");
        if (PlayWindows().Length != 0 || Find<CheckBox>("winter-play").IsChecked == true || overlays.Any(w => !w.IsVisible))
            throw new Exception("Escape did not leave play mode cleanly");
        Find<CheckBox>("winter-play").IsChecked = true;
        if (PlayWindows().Length != displays.Count) throw new Exception("Play did not restart on all displays");
        Find<CheckBox>("winter-play").IsChecked = false;
        if (PlayWindows().Length != 0 || Find<CheckBox>("winter-play").IsChecked == true || !overlay.IsVisible)
            throw new Exception("Leaving play mode interrupted passive snow");
        fullscreen.IsChecked = false;
        if (controller.Settings.SnowInFullscreen) throw new Exception("Fullscreen opt-out was lost");
        Find<CheckBox>("winter-snow").IsChecked = false;
        if (Overlays().Single() != overlay || !widget.IsVisible || layers.Any(NativeMethods.IsWindow))
            throw new Exception("Countdown alone retained extra windows or native snowfall");
        Find<CheckBox>("winter-snow").IsChecked = true;
        layers = Overlays().Select(w => w.FallingLayer).ToArray();
        if (layers.Length != displays.Count) throw new Exception("Snow did not restart on every monitor");
        Click("winter-stop");
        if (controller.Settings.DesktopSnow || controller.Settings.DesktopWinterCountdown || controller.Settings.DesktopSnowPlay)
            throw new Exception("Stopped effects would restart on launch");
        await Task.Delay(100);
        if (field.Running || Overlays().Length != 0 || layers.Any(NativeMethods.IsWindow) || Walk(menu).OfType<CheckBox>().Any(c =>
            c.Tag is "winter-snow" or "winter-play" or "winter-countdown" && c.IsChecked == true))
            throw new Exception("Stop did not release all desktop effects");
        Click("winter-close");
        await Task.Delay(500);
        if (preview.Running || host.HasModal) throw new Exception("Effects preview stayed active after dismissal");
    }

    private static void CheckWidgetCenter(Border widget)
    {
        var face = Walk(widget).OfType<StackPanel>().Single(x => Equals(x.Tag, "winter-widget-face"));
        var center = face.TranslatePoint(new Point(face.ActualWidth / 2, face.ActualHeight / 2), widget);
        if (Math.Abs(center.X - widget.ActualWidth / 2) > 1 || Math.Abs(center.Y - widget.ActualHeight / 2) > 1)
            throw new Exception($"Countdown widget face is off center ({L.Language})");
    }

    private static void CheckBannerTranslations(DateTime newYear)
    {
        string previous = L.Language;
        try
        {
            foreach (string language in L.Languages)
            {
                L.Use(language);
                var compact = new WinterCountdown(true);
                var widget = compact.BuildWidget();
                foreach (var date in new[] { newYear.AddDays(-12), newYear })
                {
                    compact.Update(date);
                    widget.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    widget.Arrange(new Rect(widget.DesiredSize));
                    CheckWidgetCenter(widget);
                }
                var clock = new WinterCountdown(false);
                var face = clock.BuildBanner();
                clock.Update(newYear.AddSeconds(-1));
                face.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                face.Arrange(new Rect(face.DesiredSize));
                if (clock.Target.Child is not TextBlock text || !text.Text.Contains("2027") ||
                    (language != "en" && text.Text == "Countdown to 2027") ||
                    Math.Abs(clock.Target.TranslatePoint(new Point(clock.Target.ActualWidth / 2, 0), face).X -
                        face.ActualWidth / 2) > 1 || face.ActualWidth > 350)
                    throw new Exception($"Countdown heading is missing or off center ({language})");
                clock.Update(newYear);
                face.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                face.Arrange(new Rect(face.DesiredSize));
                if (text.Text != L.T("Happy New Year!") || clock.Visibility != Visibility.Collapsed ||
                    !Walk(face).OfType<TextBlock>().Any(x => x.Text == "2027" && x.Visibility == Visibility.Visible))
                    throw new Exception($"Missing New Year greeting ({language})");
            }
        }
        finally { L.Use(previous); }
    }

    private static void CheckHeader(MainWindow host, string name)
    {
        if (!NewYear.InSeason(DateTime.Now) || SystemParameters.HighContrast) return;
        host.UpdateLayout();
        var banner = Walk(host).OfType<Grid>().Single(x => Equals(x.Tag, "winter-header"));
        var face = Walk(banner).OfType<Viewbox>().Single(x => Equals(x.Tag, "winter-banner-clock"));
        var effects = Walk(banner).OfType<Button>().Single(x => Equals(x.Tag, "desktop-effects"));
        var topLeft = face.TranslatePoint(new Point(), banner);
        var action = effects.TranslatePoint(new Point(), banner);
        if (!face.IsVisible || Math.Abs(topLeft.Y + face.ActualHeight / 2 - banner.ActualHeight / 2) > 1 ||
            topLeft.X < 12 || topLeft.X + face.ActualWidth > banner.ActualWidth * .52 ||
            action.X < topLeft.X + face.ActualWidth || Math.Abs(action.Y - 15) > 1 ||
            Math.Abs(banner.ActualWidth - action.X - effects.ActualWidth - 15) > 1)
            throw new Exception($"Overlapping or misplaced winter header elements ({name})");
        var image = new RenderTargetBitmap((int)banner.ActualWidth, (int)banner.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        image.Render(banner);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create($"winter-banner-{name}.png");
        encoder.Save(output);
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
}
