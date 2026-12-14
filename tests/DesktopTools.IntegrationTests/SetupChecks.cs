using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class SetupChecks
{
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    private static Window Surface(Window window) => window is SetupWindow { FirstRun: false } ? window.Owner : window;
    private static void Click(Window window, string tag) => Walk(Surface(window)).OfType<Button>().Single(b => (b.Tag as string) == tag).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static async Task WaitForPage(SetupWindow window)
    {
        var host = (Grid)typeof(SetupWindow).GetField("pageHost", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
        for (int i = 0; i < 100 && host.Children.Count != 1; i++) await Task.Delay(20);
        Check(host.Children.Count == 1, "The setup page failed to settle");
        window.UpdateLayout();
    }
    private static void SaveFirstRunImage(FrameworkElement surface, string fileName)
    {
        surface.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)surface.ActualWidth, (int)surface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(surface);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(fileName);
        encoder.Save(file);
    }

    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        controller.UpdateSettings(s => { s.Setup = new(); s.StartAtLogin = false; s.CaptureEnabled = false; s.Animations = false; });
        for (int step = 0; step < 5; step++)
        {
            controller.UpdateSettings(s => { s.Setup.Status = SetupStatus.InProgress; s.Setup.Step = step; });
            controller.OpenSetup(); await Task.Delay(35);
            var window = Application.Current.Windows.OfType<SetupWindow>().Single(); Surface(window).UpdateLayout();
            Check(!controller.Settings.CaptureEnabled && !controller.Settings.StartAtLogin, "Opening setup changed tool or login preferences");
            if (step > 0) { Click(window, "setup-back"); Check(controller.Settings.Setup.Step == step - 1, "Back lost progress"); Click(window, "setup-next"); }
            await Task.Delay(40); Surface(window).UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Surface(window).ActualWidth, (int)Surface(window).ActualHeight, 96, 96, PixelFormats.Pbgra32); Surface(window).UpdateLayout(); bmp.Render(Surface(window));
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using (var file = System.IO.File.Create($"setup-step-{step}.png")) png.Save(file);
            window.Close(); Check(controller.Settings.Setup.Status == SetupStatus.InProgress && controller.Settings.Setup.Step == step, "Closing completed setup or lost step");
        }
        controller.OpenSetup(); await Task.Delay(35);
        var last = Application.Current.Windows.OfType<SetupWindow>().Single(); Surface(last).UpdateLayout(); Click(last, "setup-next");
        Check(controller.Settings.Setup.Status == SetupStatus.Completed, "Finish did not persist completion");
        controller.OpenSetup(); Check(!Application.Current.Windows.OfType<SetupWindow>().Any(), "Completed setup reopened automatically");
        controller.OpenSetup(restart: true); await Task.Delay(35);
        var restarted = Application.Current.Windows.OfType<SetupWindow>().Single(); Surface(restarted).UpdateLayout();
        Check(controller.Settings.Setup.Step == 0, "Manual restart did not reset step");
        Click(restarted, "setup-skip"); Check(controller.Settings.Setup.Status == SetupStatus.Skipped, "Set up later did not save progress");
        controller.OpenSetup(); Check(!Application.Current.Windows.OfType<SetupWindow>().Any(), "Skipped setup reopened automatically");
        foreach (string language in DesktopTools.Localization.L.Languages)
        foreach (string theme in new[] { "Light", "Dark" })
        {
            DesktopTools.Localization.L.Use(language);
            controller.UpdateSettings(s => { s.Theme = theme; s.Setup.Step = 1; });
            controller.OpenSetup(restart: true);
            await Task.Delay(35);
            var localized = Application.Current.Windows.OfType<SetupWindow>().Single(); Surface(localized).UpdateLayout();
            Click(localized, "setup-next"); await Task.Delay(35); Surface(localized).UpdateLayout();
            var rendered = new RenderTargetBitmap((int)Surface(localized).ActualWidth, (int)Surface(localized).ActualHeight, 96, 96, PixelFormats.Pbgra32); rendered.Render(Surface(localized));
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(rendered)); using (var file = System.IO.File.Create($"setup-{language}-{theme}.png")) encoder.Save(file);
            foreach (string tag in new[] { "setup-next", "setup-back", "setup-skip" })
            {
                var button = Walk(Surface(localized)).OfType<Button>().Single(b => (b.Tag as string) == tag);
                var bounds = button.TransformToAncestor(Surface(localized)).TransformBounds(new Rect(button.RenderSize));
                Check(bounds.Left >= 0 && bounds.Right <= Surface(localized).ActualWidth && bounds.Bottom <= Surface(localized).ActualHeight, "Localized setup button clipped");
            }
            localized.Close();
        }
        DesktopTools.Localization.L.Use("en");
        string previousDirectory = Environment.CurrentDirectory;
        string freshDirectory = System.IO.Path.Combine(previousDirectory, "fresh-setup-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(freshDirectory);
        try
        {
            Environment.CurrentDirectory = freshDirectory;
            using var fresh = new AppController(true);
            var existingHomes = Application.Current.Windows.OfType<MainWindow>().ToArray();
            Check(fresh.TryOpenFirstRunSetup(restart: true), "Fresh install did not enter first-run setup");
            await Task.Delay(300);
            var firstRun = Application.Current.Windows.OfType<SetupWindow>().Single();
            Check(firstRun.FirstRun && firstRun.IsVisible && firstRun.Owner == null && firstRun.WindowState == WindowState.Normal
                && firstRun.ResizeMode == ResizeMode.CanResize,
                "First-run setup did not open as an independent normal-size window");
            fresh.OpenMain();
            Check(!Application.Current.Windows.OfType<MainWindow>().Except(existingHomes).Any(window => window.IsVisible),
                "Opening the app while first-run setup was active also opened Home");
            Check(FeatureAvailability.All.All(f => f.Read(fresh.Settings)), "Fresh setup should leave every tool available");
            Check(!FeatureShortcutCatalog.IsEnabled(fresh.Settings, FeatureShortcutCatalog.All.Single(e => e.Action == "Recorder")), "Enabling the recorder also enabled its optional global shortcut");
            var firstRunRoot = (Grid)firstRun.Content;
            firstRun.UpdateLayout();
            SaveFirstRunImage(firstRunRoot, "setup-first-run.png");

            Check(System.Windows.Input.FocusManager.GetFocusedElement(firstRun) is Button { Tag: "setup-next" },
                "First-run setup did not focus the navigation action");
            Click(firstRun, "setup-sidebar");
            await WaitForPage(firstRun);
            Click(firstRun, "sidebar-add-Tool:images");
            firstRun.UpdateLayout();
            Check(fresh.Settings.SidebarPages.Contains("Tool:images"), "Setup did not persist sidebar choices");
            SaveFirstRunImage(firstRunRoot, "setup-sidebar.png");
            Click(firstRun, "setup-next");
            firstRun.UpdateLayout();
            Check(fresh.Settings.Setup.Step == 0, "Finishing sidebar customization skipped the appearance page");
            Click(firstRun, "setup-next");
            await WaitForPage(firstRun);
            SaveFirstRunImage(firstRunRoot, "setup-tools.png");
            Click(firstRun, "setup-next");
            await WaitForPage(firstRun);
            SaveFirstRunImage(firstRunRoot, "setup-shortcuts.png");
            Window? shortcutOwner = null;
            var closeRecorder = firstRun.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var shortcut = Application.Current.Windows.OfType<ShortcutRecorderWindow>().Single();
                shortcutOwner = shortcut.Owner;
                shortcut.Close();
            }));
            fresh.RecordDrawingShortcut(fresh.Settings.DrawingShortcuts.Keys.First());
            await closeRecorder;
            Check(ReferenceEquals(shortcutOwner, firstRun), "The shortcut recorder did not belong to first-run setup");

            firstRun.Close();
            Check(fresh.Settings.Setup.Status == SetupStatus.InProgress && fresh.Settings.Setup.Step == 2,
                "Closing first-run setup lost saved progress");
            await Task.Delay(40);
            Check(fresh.TryOpenFirstRunSetup(restart: false), "Interrupted first-run setup did not resume");
            var resumedFirstRun = Application.Current.Windows.OfType<SetupWindow>().Single();
            Check(resumedFirstRun.FirstRun && fresh.Settings.Setup.Step == 2, "Resumed setup changed its layout or step");
            await Task.Delay(40);
            Click(resumedFirstRun, "setup-next");
            await WaitForPage(resumedFirstRun);
            resumedFirstRun.UpdateLayout();
            Check(Walk(resumedFirstRun).OfType<Button>().Any(b => Equals(b.Tag, "setup-markdown-default")), "Markdown setup missing");
            var source = Walk(resumedFirstRun).OfType<TextBox>().Single(b => b.Name == "SetupMarkdownSource");
            var viewer = Walk(resumedFirstRun).OfType<FlowDocumentScrollViewer>().Single(b => b.Name == "SetupMarkdownPreview");
            var initial = source.Text;
            await Task.Delay(350);
            resumedFirstRun.UpdateLayout();
            var selected = Walk(resumedFirstRun).OfType<FrameworkElement>().Single(b => b.Name == "MarkdownDefaultSelected");
            var choose = Walk(resumedFirstRun).OfType<Button>().Single(b => Equals(b.Tag, "setup-markdown-default"));
            Check(selected.IsVisible != choose.IsVisible && selected.IsVisible == MarkdownAssociation.IsDefault(),
                "The Markdown default label and chooser must be mutually exclusive");
            SaveFirstRunImage((Grid)resumedFirstRun.Content, "setup-markdown-live.png");
            Check(source.FocusVisualStyle == null && viewer.FocusVisualStyle == null, "Setup editor has a dotted focus cue");
            var previousPreview = viewer.Document;
            source.Text = "## Preview test";
            for (int i = 0; i < 50 && viewer.Document == previousPreview; i++) await Task.Delay(20);
            Check(new System.Windows.Documents.TextRange(viewer.Document.ContentStart, viewer.Document.ContentEnd).Text.Trim() == "Preview test",
                "Changing the example did not update the rendered Markdown");
            Walk(resumedFirstRun).OfType<Button>().Single(b => b.Name == "ResetMarkdownExample").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(source.Text == initial, "Reset did not restore the Markdown example");
            Click(resumedFirstRun, "setup-next");
            await WaitForPage(resumedFirstRun);
            resumedFirstRun.UpdateLayout();
            var finish = Walk(resumedFirstRun).OfType<SetupFinishVisual>().Single();
            Check(Math.Abs(finish.ActualHeight - SetupFinishVisual.DropletSize) < 1, "The setup action did not reserve a 48 DIP droplet");
            var resumedRoot = (Grid)resumedFirstRun.Content;
            var origin = finish.TranslatePoint(new Point(finish.ActualWidth / 2, finish.ActualHeight / 2), resumedRoot);
            Check(Math.Abs(origin.X - resumedRoot.ActualWidth / 2) < 2 && Math.Abs(origin.Y - resumedRoot.ActualHeight / 2) < 65,
                "The finish action is not centered on the ready screen");
            Check(!Walk(resumedRoot).OfType<CheckBox>().Any(toggle => toggle.IsVisible),
                "Per-tool privacy settings cover the finish screen");
            Click(resumedFirstRun, "setup-sharing");
            resumedFirstRun.UpdateLayout();
            Check(Walk(resumedRoot).OfType<CheckBox>().Count(toggle => toggle.IsVisible && (toggle.Tag as string)?.StartsWith("setup-privacy-") == true)
                == AppCapturePrivacy.FeatureGroups.Length + AppCapturePrivacy.IndividualTools.Length,
                "Screen sharing did not expose every privacy override");
            SaveFirstRunImage(resumedRoot, "setup-sharing.png");
            Click(resumedFirstRun, "setup-sharing-done");
            resumedFirstRun.UpdateLayout();
            SaveFirstRunImage(resumedRoot, "setup-finish-ready.png");
            Click(resumedFirstRun, "setup-next");
            Check(fresh.Settings.Setup.Status == SetupStatus.Completed, "First-run completion did not save its status");
            if (Motion.Enabled)
            {
                var wave = resumedRoot.Children.OfType<GlassSuccessEffect>().Single();
                Check(!wave.IsHitTestVisible && !wave.Focusable, "The success effect captured input");
                await Task.Delay(85);
                SaveFirstRunImage(resumedRoot, "setup-finish-merge.png");
                await Task.Delay(825);
                SaveFirstRunImage(resumedRoot, "setup-finish-pending.png");
                await Task.Delay(800);
                SaveFirstRunImage(resumedRoot, "setup-finish-wave.png");
                await Task.Delay(540);
                SaveFirstRunImage(resumedRoot, "setup-finish-settling.png");
            }
            for (int i = 0; i < 200 && resumedFirstRun.IsVisible; i++) await Task.Delay(20);
            Check(!resumedFirstRun.IsVisible && !resumedRoot.Children.OfType<GlassSuccessEffect>().Any(),
                "The success effect did not clean up and leave setup");
            Check(!fresh.TryOpenFirstRunSetup(restart: false), "Completed first-run setup reopened");
            Check(fresh.Settings.SharingWelcomeSeen && !Application.Current.Windows.OfType<SharingWelcomeWindow>().Any(w => w.Owner is MainWindow owner && !existingHomes.Contains(owner)),
                "The sharing guidance repeated after the ready screen");
        }
        finally { Environment.CurrentDirectory = previousDirectory; }
    }

}
