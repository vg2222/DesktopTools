using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.UI;
using DesktopTools.Localization;

internal static class CaptureActionChecks
{
    internal static async Task RunAsync()
    {
        using var controller = new DesktopTools.AppController(true);
        controller.ApplyTheme();
        var selector = new SelectionWindow(MonitorService.GetCurrent(primary: true));
        selector.EnableActions(new AppSettings());
        if (selector.ActionMode != RegionAction.Screenshot || selector.DelaySeconds != 0)
            throw new Exception("Capture must start immediately in screenshot mode.");
        selector.Close();
        await CheckTimer(controller);
        string[] samples = ["https://example.org/", "Пример 42"];
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 640, 320));
            for (int i = 0; i < samples.Length; i++)
            {
                using var input = new System.IO.MemoryStream(QrCodeWindow.CreatePng(samples[i], 256));
                var png = BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                dc.DrawImage(png, new Rect(32 + 320 * i, 32, 256, 256));
            }
        }
        var image = new RenderTargetBitmap(640, 320, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual); image.Freeze();
        var decoded = await Task.Run(() => QrResultsWindow.Decode(image));
        if (!decoded.ToHashSet().SetEquals(samples)) throw new Exception($"Decoded {decoded.Length} QR results.");
        if (QrResultsWindow.WebLink(samples[0]) == null ||
            new[] { "file:///C:/test.txt", "javascript:void(0)", "https://a@b.test/", "mailto:a@example.com" }.Any(s => QrResultsWindow.WebLink(s) != null))
            throw new Exception("Unexpected QR link action.");
        bool edited = false;
        var actions = NotificationSurface.ScreenshotActions(() => edited = true, () => { }, () => { });
        actions.Single(a => a.Label == "Edit").Run();
        if (!edited) throw new Exception("Screenshot notification lost its editor action.");
    }

    // Opt-in pointer exercise. The only image shown is a synthetic still, and all
    // clicks are routed directly to the fixture's controls, never to the desktop.
    internal static async Task CheckToolbarAsync()
    {
        using var controller = new DesktopTools.AppController(true);
        controller.Settings.Animations = false;
        controller.ApplyTheme();
        var monitor = MonitorService.GetCurrent(primary: true);
        var region = new Rect(monitor.Bounds.Left, monitor.Bounds.Top, monitor.Bounds.Width, monitor.Bounds.Height * .35);
        var frame = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 146, 130, 116, 255 }, 4);
        frame.Freeze();
        var original = System.Windows.Forms.Cursor.Position;
        try
        {
            foreach (bool smart in new[] { false, true })
            {
                var window = new SelectionWindow(monitor, frozenFrame: frame, smartRegion: smart,
                    frozenWindows: [new SmartRegionWindow((nint)123, region)]);
                window.EnableActions(new AppSettings { ScreenTextEnabled = true, TranslationEnabled = true, QrCodesEnabled = true });
                try
                {
                    window.Show();
                    window.UpdateLayout();
                    await Task.Delay(80);
                    var bar = AutomationUiChecks.Descendants(window).OfType<StackPanel>().Single(p => p.Name == "CaptureToolbar");
                    var move = AutomationUiChecks.Descendants(bar).OfType<Button>().Single(b => b.Name == "MoveCaptureToolbar");
                    var timer = AutomationUiChecks.Descendants(bar).OfType<CaptureTimer>().Single();
                    var trigger = timer.Children.OfType<Button>().Single();
                    var mode = AutomationUiChecks.Descendants(bar).OfType<RadioButton>().Single(b => Equals(b.Tag, RegionAction.Text));
                    static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    double Y(FrameworkElement element) => element.TranslatePoint(new Point(), window).Y;
                    async Task Hover(FrameworkElement element, double y)
                    {
                        if (!window.IsVisible || !window.IsActive) throw new Exception("Test selector lost focus");
                        Point p = element.PointToScreen(new Point(element.ActualWidth / 2, y));
                        System.Windows.Forms.Cursor.Position = new System.Drawing.Point((int)Math.Round(p.X), (int)Math.Round(p.Y));
                        await Task.Delay(105);
                        if (!bar.IsVisible || window.Result.IsCompleted) throw new Exception("Hover hid or ended selection");
                    }

                    double top = Y(trigger);
                    // Cross a short overlapping Smart Region and the former 18 DIP auto-move strip.
                    await Hover(bar, bar.ActualHeight + 20);
                    await Hover(bar, bar.ActualHeight + 12);
                    await Hover(bar, -6);
                    await Hover(trigger, trigger.ActualHeight / 2);
                    if (bar.VerticalAlignment != VerticalAlignment.Top || Math.Abs(Y(trigger) - top) > 1 || !trigger.IsMouseOver)
                        throw new Exception("Approaching the timer moved the toolbar");
                    mode.IsChecked = true;
                    Click(trigger);
                    window.UpdateLayout();
                    if (!timer.Options.IsVisible || Y(timer.Options) <= Y(trigger)) throw new Exception("Top timer opened on the wrong side");
                    await Hover(timer.Options, timer.Options.ActualHeight / 2);
                    if (!timer.Options.IsMouseOver || !timer.Options.IsVisible) throw new Exception("Timer disappeared while hovering");
                    var choice = ((StackPanel)timer.Options.Child).Children.OfType<Button>().Single(b => Equals(b.Tag, 5));
                    Click(choice);
                    Click(move);
                    window.UpdateLayout();
                    if (bar.VerticalAlignment != VerticalAlignment.Bottom || Y(trigger) <= window.ActualHeight / 2)
                        throw new Exception("Move did not dock the toolbar at the bottom");
                    Click(trigger);
                    window.UpdateLayout();
                    if (!timer.Options.IsVisible || Y(timer.Options) + timer.Options.ActualHeight > Y(trigger))
                        throw new Exception("Bottom timer did not open above the controls");
                    await Hover(trigger, trigger.ActualHeight / 2);
                    Click(move);
                    window.UpdateLayout();
                    if (timer.Options.IsVisible || Math.Abs(Y(trigger) - top) > 1 || window.ActionMode != RegionAction.Text ||
                        window.DelaySeconds != 5 || window.Result.IsCompleted || string.IsNullOrEmpty(AutomationProperties.GetName(move)))
                        throw new Exception("Returning to the top lost capture state, label, or position");
                }
                finally { window.Close(); }
            }
        }
        finally { System.Windows.Forms.Cursor.Position = original; }
    }

    private static async Task CheckTimer(DesktopTools.AppController controller)
    {
        controller.Settings.CaptureEnabled = true;
        controller.Settings.ScreenTextEnabled = controller.Settings.TranslationEnabled = controller.Settings.QrCodesEnabled = true;
        controller.Settings.FreezeRegionBeforeSelection = false;
        controller.Settings.SmartRegionCaptureEnabled = false;
        controller.Settings.CaptureDelaySeconds = 10;
        controller.Settings.Theme = "Dark";
        controller.Settings.Animations = false;
        controller.ApplyTheme();
        var capture = controller.CaptureAsync();
        try
        {
            var selector = Application.Current.Windows.OfType<SelectionWindow>().Single(w => w.IsVisible);
            selector.UpdateLayout();
            var toolbar = AutomationUiChecks.Descendants(selector).OfType<StackPanel>().Single(p => p.Name == "CaptureToolbar");
            var timer = AutomationUiChecks.Descendants(toolbar).OfType<CaptureTimer>().Single();
            var trigger = timer.Children.OfType<Button>().Single();
            var choices = ((StackPanel)timer.Options.Child).Children.OfType<Button>().ToArray();
            static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (selector.DelaySeconds != 10 || timer.Options.IsVisible || !choices.Select(b => (int)b.Tag).SequenceEqual(new[] { 0, 3, 5, 10 }))
                throw new Exception("Timer did not reflect the saved delay or expected presets");
            Click(trigger);
            controller.CancelActiveTool();
            if (!selector.IsVisible || timer.Options.IsVisible || selector.DelaySeconds != 10)
                throw new Exception("Escape should dismiss only the open timer choices");
            foreach (int seconds in new[] { 0, 3, 10, 5 })
            {
                Click(trigger);
                selector.UpdateLayout();
                if (!timer.Options.IsVisible || choices.Any(b => b.ActualHeight < 32))
                    throw new Exception("Timer choices did not open");
                if (selector.DelaySeconds == 3)
                {
                    await Task.Delay(100);
                    // Render just the toolbar, never the desktop behind the selector.
                    var bitmap = new RenderTargetBitmap((int)Math.Ceiling(toolbar.ActualWidth), (int)Math.Ceiling(toolbar.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    var preview = new DrawingVisual();
                    using (var dc = preview.RenderOpen())
                    {
                        var bounds = new Rect(toolbar.RenderSize);
                        dc.DrawRectangle(Brushes.SlateGray, null, bounds);
                        dc.DrawRectangle(new VisualBrush(toolbar), null, bounds);
                    }
                    bitmap.Render(preview);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using var output = System.IO.File.Create("capture-timer.png");
                    png.Save(output);
                }
                Click(choices.Single(b => (int)b.Tag == seconds));
                if (timer.Options.IsVisible || selector.DelaySeconds != seconds || controller.Settings.CaptureDelaySeconds != 10 ||
                    !AutomationProperties.GetName(trigger).Contains(seconds == 0 ? L.T("Off") : L.F($"{seconds}s")))
                    throw new Exception("Timer selection, accessible label or saved preference changed unexpectedly");
            }
            selector.CompleteSelection(new Rect(30, 30, 50, 50));
            string expected = L.F($"Capturing in {5}… Press Esc to cancel.");
            for (int i = 0; i < 50 && controller.Status != expected; i++) await Task.Delay(20);
            if (controller.Status != expected)
                throw new Exception("Selected delay did not reach countdown: " + controller.Status);
            controller.CancelActiveTool();
            await capture;
            if (controller.IsBusy || controller.LastCapture != null) throw new Exception("Cancelled countdown produced a capture");
        }
        finally
        {
            if (!capture.IsCompleted) { controller.CancelActiveTool(); await capture; }
        }
    }
}
