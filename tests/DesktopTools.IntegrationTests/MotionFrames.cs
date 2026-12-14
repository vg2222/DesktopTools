using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.UI;

internal static class MotionFrames
{
    static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(instance)!;
    static readonly string Output = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,
        "motion-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))).FullName;

    static RenderTargetBitmap Snapshot(FrameworkElement view, double scale)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth * scale),
            (int)Math.Ceiling(view.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        if (view is Window) image.Render(view);
        else
        {
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(view) { AutoLayoutContent = false }, null, new Rect(view.RenderSize));
            image.Render(drawing);
        }
        image.Freeze(); return image;
    }
    static void Save(BitmapSource image, string name)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(Output, name + ".png"));
        encoder.Save(file);
    }
    static async Task Sample(string name, FrameworkElement view, Action action, Func<double> state)
    {
        var frames = new List<(long Time, double State, RenderTargetBitmap Image)>();
        var timer = Stopwatch.StartNew();
        void Render(object? sender, EventArgs args)
        {
            long ms = timer.ElapsedMilliseconds;
            if (frames.Count < 24 && view.ActualWidth > 0 && view.ActualHeight > 0)
                frames.Add((ms, state(), Snapshot(view, view.ActualWidth > 500 ? .5 : 1)));
        }
        CompositionTarget.Rendering += Render;
        try { action(); await Task.Delay(420); }
        finally { CompositionTarget.Rendering -= Render; }
        frames.Add((timer.ElapsedMilliseconds, state(), Snapshot(view, view.ActualWidth > 500 ? .5 : 1)));
        var hashes = new HashSet<string>();
        foreach (var frame in frames)
        {
            var bytes = new byte[frame.Image.PixelWidth * frame.Image.PixelHeight * 4];
            frame.Image.CopyPixels(bytes, frame.Image.PixelWidth * 4, 0);
            if (hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))))
                Save(frame.Image, $"{name}-{frame.Time:D4}");
        }
        Console.WriteLine($"{name}: {hashes.Count} distinct renders; " +
            string.Join(" ", frames.Select(f => $"{f.Time}:{f.State:F3}")));
        if (Motion.Enabled && (hashes.Count < 2 || frames.Select(f => f.State).Distinct().Count() < 2))
            throw new Exception($"No visible change: {name}");
    }
    internal static async Task RunAsync()
    {
        Console.WriteLine(Output);
        using var controller = new AppController(true);
        controller.UpdateSettings(s => { s.Theme = "Dark"; s.Animations = true; s.Setup.Step = 0; });
        controller.OpenMain();
        var main = Field<MainWindow>(controller, "main");
        var page = Field<Panel>(main, "page");
        await Task.Delay(450);
        Console.WriteLine($"Motion enabled: {Motion.Enabled}; assembly: {typeof(Motion).Assembly.Location}");
        Save(Snapshot(main, 1), "Home");
        main.WindowState = WindowState.Maximized;
        await Task.Delay(350);
        var shell = (FrameworkElement)main.Content;
        var area = DesktopTools.Native.MonitorService.GetForWindow(main).WorkingArea;
        var left = shell.PointToScreen(new Point()).X;
        var right = shell.PointToScreen(new Point(shell.ActualWidth, 0)).X;
        Save(Snapshot(main, .65), "Maximized");
        if (left < area.Left - 1 || right > area.Right + 1)
            throw new Exception($"Maximized content overhang: {left} .. {right} vs {area}");
        main.WindowState = WindowState.Normal;
        await Task.Delay(350);
        await Sample("page", main, () => main.Navigate("All tools"), () => page.Opacity);
        var toggle = Ui.Toggle(false, _ => { });
        var button = Ui.Button("Preview", () => { });
        var panel = new StackPanel { Children = { button, toggle }, Background = Brushes.Black };
        var dialog = new Window { Width = 280, Height = 160, Content = panel };
        await Sample("dialog", main, () => main.ShowEmbeddedDialog(dialog), () => panel.Opacity);
        await Sample("toggle", panel, () => toggle.IsChecked = true, () => Motion.GetTogglePosition(toggle));
        // Simulate the routed input state on this fixture only. Never move the system cursor.
        var feedback = (Border)button.Template.FindName("Feedback", button);
        await Sample("hover", panel, () => {
            button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseEnterEvent });
        }, () => feedback.Opacity);
        var scan = new ScanOverlay();
        var result = new Grid { Background = Brushes.DimGray, Height = 96, Children = {
            new TextBlock { Text = "Sample text", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center }, scan } };
        panel.Children.Add(result);
        await Task.Delay(150);
        await Sample("processing", panel, () => scan.StartRim(), () => scan.Opacity);
        await Sample("success", panel, () => scan.Complete(result, result), () => scan.Opacity);
        await Task.Delay(300);
        dialog.Close(); await Task.Delay(300);
        Console.WriteLine($"Tier {RenderCapability.Tier >> 16}, DPI {VisualTreeHelper.GetDpi(main).PixelsPerInchX}, {main.RenderSize}");
        async Task Measure(string name, int count, bool navigate)
        {
            var clock = Stopwatch.StartNew();
            var ticks = new List<double>();
            var calls = new List<double>();
            var first = new List<double>();
            double? start = null;
            void Tick(object? sender, EventArgs e)
            {
                var now = clock.Elapsed.TotalMilliseconds;
                ticks.Add(now);
                if (start is double t) first.Add(now - t);
                start = null;
            }
            CompositionTarget.Rendering += Tick;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (navigate)
                    {
                        var t = clock.Elapsed.TotalMilliseconds;
                        start = t;
                        main.Navigate(i % 2 == 0 ? "Home" : "Screenshot library");
                        calls.Add(clock.Elapsed.TotalMilliseconds - t);
                    }
                    await Task.Delay(90);
                }
            }
            finally { CompositionTarget.Rendering -= Tick; }
            static string Stats(IEnumerable<double> values)
            {
                var a = values.Order().ToArray();
                return a.Length == 0 ? "-" : $"{a.Length} samples p50/p95/max {a[(a.Length-1)/2]:F1}/{a[(int)Math.Ceiling(.95*a.Length)-1]:F1}/{a[^1]:F1}ms";
            }
            Console.WriteLine($"{name}: Navigate {Stats(calls)}, first callback {Stats(first)}, rendering intervals {Stats(ticks.Zip(ticks.Skip(1), (a,b) => b-a))}");
        }
        await Measure("Idle", 6, false);
        await Measure("First round trip", 2, true);
        await Measure("Warm navigation", 14, true);
        await Task.Delay(350);
        var search = Field<TextBox>(main, "dashboardSearch");
        await Sample("search", main, () => search.Text = "image", () => Field<Border>(main, "deskSearchFrame").Opacity);
        search.Clear();
        foreach (var route in new[] { "Capture", "Screenshot library", "All tools", "Shortcuts", "Notifications",
            "Settings", "Edit favorites", "SidebarEditor", "About", "Media tools", "Text tools", "Presentation tools", "Desktop utilities" })
        {
            main.Navigate(route); await Task.Delay(330); Save(Snapshot(main, 1), route);
        }
        var setup = new SetupWindow(controller, true) { PreviewFinish = true };
        setup.Show(); await Task.Delay(400);
        Save(Snapshot(setup, 1), "Appearance");
        void Click(string name) => Field<Button>(setup, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        typeof(SetupWindow).GetMethod("EditSetupSidebar", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(setup, null);
        await Task.Delay(350); Save(Snapshot(setup, 1), "Sidebar"); Click("next"); await Task.Delay(340);
        await Sample("setup", setup, () => Click("next"), () => Field<StackPanel>(setup, "content").Opacity);
        Save(Snapshot(setup, 1), "Tools");
        Click("next"); await Task.Delay(370); Save(Snapshot(setup, 1), "Keybinds");
        Click("next"); await Task.Delay(370); Save(Snapshot(setup, 1), "Markdown");
        Click("next"); await Task.Delay(370); Save(Snapshot(setup, 1), "Ready");
        setup.Close(); main.Close();
        ReviewSheet(Directory.GetFiles(Output, "*.png").Where(p => !char.IsDigit(Path.GetFileNameWithoutExtension(p).Last())).Order(), "shell");
        var gallery = Path.GetFullPath(Environment.GetEnvironmentVariable("GALLERY_OUT") ?? "../rc5-gallery");
        if (Directory.Exists(gallery)) ReviewSheet(Directory.GetFiles(gallery, "*.png").Order(), "editors");
    }

    static void ReviewSheet(IEnumerable<string> paths, string name)
    {
        int n = 0;
        foreach (var group in paths.Chunk(9))
        {
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                for (int i = 0; i < group.Length; i++)
                {
                    var source = new BitmapImage();
                    source.BeginInit(); source.DecodePixelWidth = 390; source.UriSource = new Uri(Path.GetFullPath(group[i])); source.EndInit();
                    double h = Math.Min(296, 390d * source.PixelHeight / source.PixelWidth);
                    dc.DrawImage(source, new Rect((i % 3) * 400, (i / 3) * 306, h * source.PixelWidth / source.PixelHeight, h));
                }
            }
            var sheet = new RenderTargetBitmap(1200, 306 * ((group.Length + 2) / 3), 96, 96, PixelFormats.Pbgra32);
            sheet.Render(drawing); Save(sheet, $"review-{name}-{++n}");
        }
    }
}
