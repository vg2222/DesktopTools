using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.UI;

internal static class CaptureDeskChecks
{
    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        Check(controller.UpdateSettings(s =>
        {
            s.Language = "en";
            s.Animations = false;
            s.Theme = "Dark";
            s.Transparency = true;
            s.FreezeRegionBeforeSelection = false;
            s.CaptureDeskPalette = "Original";
        }), "Could not set test preferences");
        DesktopTools.Localization.L.Use("en");
        controller.OpenMain();
        var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
        main.Width = 1120;
        main.Height = 680;
        main.UpdateLayout();
        try
        {
            Check(Preview(main).Source == null && Walk(main).OfType<TextBlock>().Any(x => x.IsVisible && x.Text == "No screenshots yet"), "Empty history supplied a preview");
            Save(Render(main), "capture-desk-empty.png");
            main.Navigate("Help");
            var first = Render(main);
            main.Navigate("About");
            var second = Render(main);
            main.Navigate("Home");
            controller.CaptureHistory.Add(first);
            controller.CaptureHistory.Add(second);
            await WaitForPreview(main, second);
            var thumbnails = Walk(main).OfType<Button>().Where(b => Equals(b.Tag, "desk-thumbnail")).ToArray();
            Check(thumbnails.Length == 2, "History changes did not update the thumbnail strip");
            Click(thumbnails[1]);
            await WaitForPreview(main, first);
            Check(System.Windows.Automation.AutomationProperties.GetItemStatus(thumbnails[1]) == "Selected", "Current thumbnail was not marked selected");
            Click(thumbnails[0]);
            Click(thumbnails[1]);
            await WaitForPreview(main, first);
            Check(((BitmapSource)Preview(main).Source).PixelWidth == first.PixelWidth, "Preview remained at thumbnail resolution");

            Check(controller.UpdateSettings(s => s.Animations = true), "Could not enable motion for the integration check");
            var displayed = Preview(main).Source;
            Click(thumbnails[0]);
            var outgoing = (Image)typeof(MainWindow).GetField("deskPreviewOutgoing", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
            Check(Motion.Enabled ? outgoing.Source != null && outgoing.HasAnimatedProperties : outgoing.Source == null,
                "Preview transition did not follow Windows motion preferences");
            Click(thumbnails[1]);
            if (Motion.Enabled) Check(ReferenceEquals(outgoing.Source, displayed), "Rapid selection flashed a mostly hidden frame");
            await WaitForPreview(main, first);
            await Task.Delay(Motion.ContentDuration + TimeSpan.FromMilliseconds(90));
            Check(outgoing.Source == null, "The outgoing preview retained screenshot pixels after rapid selection");

            Check(controller.UpdateSettings(s => s.CaptureDeskPalette = "Cool Steel"), "Could not start an animated palette change");
            var animatingPalette = (SolidColorBrush)main.Resources["DeskShell"];
            Check(animatingPalette.HasAnimatedProperties == Motion.Enabled, "Palette transition did not follow Windows motion preferences");
            Check(controller.UpdateSettings(s => s.CaptureDeskPalette = "Warm Graphite"), "Could not retarget an active palette change");
            await Task.Delay(Motion.PaletteDuration + TimeSpan.FromMilliseconds(90));
            Check(((SolidColorBrush)main.Resources["DeskShell"]).Color.ToString() == "#FF171411", "Rapid palette change did not settle on the last theme");
            Check(controller.UpdateSettings(s => { s.Animations = false; s.CaptureDeskPalette = "Original"; }),
                "Could not restore the motion-free screenshot preferences");

            foreach (var (palette, expectedShell) in new[]
                { ("Original", "#FF111112"), ("Cool Steel", "#FF0B141E"), ("Warm Graphite", "#FF171411"), ("Obsidian", "#FF080809") })
            {
                Click(ButtonOn(main, "desk-settings"));
                main.UpdateLayout();
                var choice = Walk(main).OfType<ComboBox>().Single(c => c.Items.Cast<object>().Any(value => Equals(value, "Cool Steel")));
                choice.SelectedItem = palette;
                Check(controller.Settings.CaptureDeskPalette == palette, "Palette selection did not update the controller");
                var brush = (SolidColorBrush)main.Resources["DeskShell"];
                Check(brush.Color.ToString() == expectedShell, $"{palette} failed to paint: {brush.Color}, frozen={brush.IsFrozen}, status={controller.Status}");
                var stored = new SettingsStore(Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-settings")).Load();
                Check(stored.CaptureDeskPalette == palette, "Palette did not survive reloading preferences");
                Check(stored.Theme == "Dark", "A Capture Desk palette overwrote the existing app theme");
                Click(ButtonOn(main, "nav-Home"));
                await WaitForPreview(main, first);
                Save(Render(main), "capture-desk-" + palette.ToLowerInvariant().Replace(' ', '-') + ".png");
            }

            foreach (var (width, height) in new[] { (850, 540), (1280, 720), (1536, 864), (1920, 1080), (2560, 1440) })
            {
                main.Width = width;
                main.Height = height;
                main.UpdateLayout();
                foreach (var tag in new[] { "nav-Home", "nav-Capture tools", "nav-Presentation tools", "nav-Media tools", "nav-Text tools",
                    "nav-Desktop utilities", "launch-capture", "launch-record", "launch-ocr", "launch-draw", "launch-notes", "desk-open-library", "desk-settings" })
                {
                    var button = ButtonOn(main, tag);
                    var bounds = button.TransformToAncestor(main).TransformBounds(new Rect(button.RenderSize));
                    Check(button.IsVisible && button.ActualHeight >= 30 && bounds.Bottom <= main.ActualHeight && bounds.Right <= main.ActualWidth, $"{tag} clipped at {width}×{height}");
                }
            }

            Click(ButtonOn(main, "desk-open-library"));
            main.UpdateLayout();
            Check(Walk(main).OfType<Button>().Count(b => b.IsVisible && Equals(b.Content, "Open screenshot")) == 2, "Library did not open the same capture history");
            controller.CaptureHistory.Add(second);
            main.UpdateLayout();
            Check(Walk(main).OfType<Button>().Count(b => b.IsVisible && Equals(b.Content, "Open screenshot")) == 3, "An open library did not refresh on capture");
            Click(ButtonOn(main, "nav-Home"));
            await WaitForPreview(main, first);
            for (int i = 0; i < 5; i++) controller.CaptureHistory.Add(second);
            main.Width = 850;
            main.Height = 540;
            main.UpdateLayout();
            var strip = Walk(main).OfType<ScrollViewer>().Single(s => Equals(s.Tag, "desk-filmstrip"));
            var scrollbar = Walk(strip).OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Horizontal);
            Check(strip.ScrollableWidth > 0 && scrollbar.IsVisible && scrollbar.ActualWidth >= 100, "Filmstrip's horizontal scrollbar collapsed on overflow");
            strip.ScrollToRightEnd();
            main.UpdateLayout();
            Check(strip.HorizontalOffset > 0, "Filmstrip did not scroll to older captures");
            controller.CaptureHistory.Clear();
            Check(Preview(main).Source == null, "Clearing history retained a capture preview");
            await VerifyQuickToolsAsync(controller, main);
        }
        finally { main.Hide(); }
    }

    private static async Task VerifyQuickToolsAsync(AppController controller, MainWindow main)
    {
        foreach (var (tag, textOnly) in new[] { ("launch-capture", false), ("launch-ocr", true) })
        {
            Click(ButtonOn(main, tag));
            await Task.Delay(45);
            var selection = Application.Current.Windows.OfType<SelectionWindow>().SingleOrDefault(window => window.IsVisible);
            Check(selection != null, $"{tag} did not open the native selection window");
            Check((bool)typeof(AppController).GetField("scanningText", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)! == textOnly,
                $"{tag} opened the wrong selection mode");
            selection!.Close();
            await Task.Delay(45);
            controller.OpenMain();
            main.UpdateLayout();
        }
        Click(ButtonOn(main, "launch-record"));
        await Task.Delay(45);
        var recorder = Application.Current.Windows.OfType<DesktopTools.Extras.ScreenRecorderWindow>().SingleOrDefault(window => window.IsVisible);
        Check(recorder != null, "Screen recorder shortcut did not open the recorder");
        recorder!.Close();
        controller.OpenMain();
        main.UpdateLayout();
        Click(ButtonOn(main, "launch-draw"));
        Check(controller.State == OverlayState.Draw, "Screen drawing shortcut did not start the drawing overlay");
        controller.ToggleDraw();
        controller.OpenMain();
        main.UpdateLayout();
        Click(ButtonOn(main, "launch-notes"));
        var notes = Application.Current.Windows.OfType<DesktopTools.Extras.NotesWindow>().SingleOrDefault(window => window.IsVisible);
        Check(notes != null, "Floating notes shortcut did not open the existing notes window");
        notes!.Close();
    }

    private static Button ButtonOn(MainWindow main, string tag) => Walk(main).OfType<Button>().Single(b => b.IsVisible && Equals(b.Tag, tag));
    private static Image Preview(MainWindow main) => Walk(main).OfType<Image>().Single(image => Equals(image.Tag, "desk-capture-preview"));
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task WaitForPreview(MainWindow main, BitmapSource expected)
    {
        for (int i = 0; i < 100; i++)
        {
            main.UpdateLayout();
            if (Preview(main).Source is BitmapSource source && SamePixels(source, expected)) return;
            await Task.Delay(20);
        }
        throw new Exception("The selected original screenshot was not rendered");
    }

    private static bool SamePixels(BitmapSource left, BitmapSource right)
    {
        if (left.PixelWidth != right.PixelWidth || left.PixelHeight != right.PixelHeight) return false;
        var sample = new Int32Rect(100, 100, 220, 100);
        var a = new byte[sample.Width * sample.Height * 4];
        var b = new byte[a.Length];
        new FormatConvertedBitmap(left, PixelFormats.Bgra32, null, 0).CopyPixels(sample, a, sample.Width * 4, 0);
        new FormatConvertedBitmap(right, PixelFormats.Bgra32, null, 0).CopyPixels(sample, b, sample.Width * 4, 0);
        return a.SequenceEqual(b);
    }

    private static BitmapSource Render(MainWindow main)
    {
        main.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(main);
        bitmap.Freeze();
        return bitmap;
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        png.Save(output);
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
