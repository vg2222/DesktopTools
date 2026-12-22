using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.UI;
using DesktopTools.Native;

internal static class TopBarOnboardingChecks
{
    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    internal static async Task RunAsync()
    {
        string previousDir = Environment.CurrentDirectory;
        string dir = Path.Combine(previousDir, "topbar-onboarding-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Environment.CurrentDirectory = dir;
            using var controller = new AppController(true);
            Check(controller.UpdateSettings(s =>
            {
                s.Animations = true;
                s.NavigationLayout = "Left sidebar";
                s.Setup.Status = SetupStatus.InProgress;
                s.Setup.Step = 0;
                s.SetupExperienceVersion = AppController.CurrentSetupExperience;
            }), "Could not seed first-run settings");

            Check(controller.TryOpenFirstRunSetup(restart: false), "First-run setup did not open");
            await Task.Delay(200);
            var setup = Application.Current.Windows.OfType<SetupWindow>().Single();
            Check(controller.Settings.CornerStyle == "Windows", "Fresh setup did not default to Windows");
            void Choose(Window host, string style)
            {
                var choice = Walk(host).OfType<Button>().Single(b => Equals(b.Tag, "corner-" + style) && b.IsVisible);
                choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                host.UpdateLayout();
                Check(controller.Settings.CornerStyle == style && ContourBorder.GetProfile(host) == style,
                    "Corner style did not update live in " + host.GetType().Name);
                var tiles = Walk(host).OfType<CornerPicker>().Single(p => p.IsVisible).Children.Cast<Button>().ToArray();
                Check(tiles.Length == AppSettings.CornerStyles.Length && tiles.All(tile =>
                {
                    var sample = Walk(tile).OfType<ContourBorder>().Single(c => c.Name == "CornerSample");
                    var bounds = sample.TransformToAncestor(tile).TransformBounds(new Rect(sample.RenderSize));
                    return ContourBorder.GetProfile(tile) == "" && Equals(tile.Tag, "corner-" + ContourBorder.GetProfile(sample))
                        && bounds.Top >= 7 && bounds.Left >= 7 && bounds.Right <= tile.ActualWidth - 7;
                }), "Corner samples must have independent outlines and clear padding inside matching tiles");
            }
            Choose(setup, "Pill");
            var appearanceTiles = Walk(setup).OfType<Button>().Where(b => b.Tag is string tag &&
                (tag.StartsWith("setup-palette-") || tag.StartsWith("setup-theme-"))).ToArray();
            Check(appearanceTiles.Length == AppSettings.CaptureDeskPalettes.Length + (DesktopTools.Core.NewYear.InSeason(DateTime.Now) && !SystemParameters.HighContrast ? 4 : 3) &&
                appearanceTiles.All(b => ContourBorder.GetProfile(b) == ""), "Pill distorted the theme or palette previews");
            AutomationUiChecks.Save(setup, Path.Combine(previousDir, "corners-onboarding-pill.png"));
            Choose(setup, "Soft round");
            Choose(setup, "Squircle");
            Choose(setup, "Windows");
            await Task.Delay(200);
            AutomationUiChecks.Save(setup, Path.Combine(previousDir, "corners-onboarding.png"));
            var combo = Walk(setup).OfType<ComboBox>().Single(box => box.Items.Cast<object>().Any(v => Equals(v, "Top bar")));
            combo.SelectedItem = "Top bar";
            await Task.Delay(60);
            Check(controller.Settings.NavigationLayout == "Top bar", "Top bar selection did not persist in onboarding");

            var next = Field<Button>(setup, "next");
            for (int step = 0; step < 4; step++)
            {
                next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(120);
            }
            Check(controller.Settings.Setup.Step == 4, "Did not reach Ready step");
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            MainWindow? home = null;
            int layoutCount = 0;
            int sizeCount = 0;
            for (int i = 0; i < 100 && home == null; i++)
            {
                await Task.Delay(80);
                home = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(w => w.IsVisible);
            }
            if (home == null) throw new Exception("MainWindow did not appear after first-run onboarding");
            home.LayoutUpdated += (_, _) => layoutCount++;
            home.SizeChanged += (_, _) => sizeCount++;
            await Task.Delay(900);
            var monitor = MonitorService.GetForWindow(home);
            double expectedWidth = Math.Max(home.MinWidth, Math.Min(1280, monitor.WorkingArea.Width / monitor.ScaleX));
            double expectedHeight = Math.Max(home.MinHeight, Math.Min(800, monitor.WorkingArea.Height / monitor.ScaleY));
            Check(Math.Abs(home.ActualWidth - expectedWidth) <= 2 && Math.Abs(home.ActualHeight - expectedHeight) <= 2,
                $"First-run Home did not reach {expectedWidth}x{expectedHeight}: actual={home.ActualWidth:F1}x{home.ActualHeight:F1}");
            int beforeIdle = layoutCount;
            int beforeSizes = sizeCount;
            await Task.Delay(600);
            int idleLayouts = layoutCount - beforeIdle;
            int idleSizes = sizeCount - beforeSizes;
            Console.WriteLine($"After settle (first-run): idleLayouts={idleLayouts}, idleSizes={idleSizes}");
            var railAfterFirstRun = Field<Border>(home, "deskRail");
            var stripAfterFirstRun = Field<StackPanel>(home, "deskNavStrip");
            Check(DockPanel.GetDock(railAfterFirstRun) == Dock.Top && stripAfterFirstRun.Orientation == Orientation.Horizontal,
                $"First-run Top bar rail state wrong: dock={DockPanel.GetDock(railAfterFirstRun)}, orient={stripAfterFirstRun.Orientation}");
            Check(idleLayouts < 10 && idleSizes == 0,
                $"First-run Top bar oscillated after settling: idleLayouts={idleLayouts}, idleSizes={idleSizes}");

            var dh = Field<Grid>(home, "deskHome");
            var sc = dh.Children.OfType<ScrollViewer>().Single();
            var gal = Walk(dh).OfType<Grid>().Single(g => Equals(g.Tag, "desk-filmstrip"));
            var grp = (StackPanel)gal.Parent;
            int grpChanges = 0;
            grp.SizeChanged += (_, _) => grpChanges++;
            // Derive the Auto scrollbar threshold from the current DPI, text and work area.
            double threshold = Math.Round(home.ActualHeight + sc.ExtentHeight - sc.ViewportHeight);
            double initialGalleryHeight = gal.Height;
            foreach (double testHeight in new[] { threshold - 3, threshold - 1, threshold, threshold + 1 })
            {
                int gBefore = grpChanges;
                home.Height = testHeight;
                await Task.Delay(400);
                int delta = grpChanges - gBefore;
                Check(delta <= 2 && gal.Height == initialGalleryHeight,
                    $"Home gallery oscillated at height {testHeight}: {delta} SizeChanged events in 400ms");
            }
            home.Height = expectedHeight;
            foreach (double testWidth in new[] { 850, 900, 960, 1000, 1100, 1280 })
            {
                home.Width = testWidth;
                home.UpdateLayout();
                await Task.Delay(50);
                int wBefore = layoutCount;
                await Task.Delay(200);
                int wDelta = layoutCount - wBefore;
                Check(wDelta < 6, $"Layout oscillated at width {testWidth}: {wDelta} layouts in 200ms");
            }

            home.Width = 1180;
            home.Navigate("Settings");
            await Task.Delay(450);
            foreach (string profile in new[] { "Soft round", "Pill", "Squircle", "Windows" })
            {
                Choose(home, profile);
                await Task.Delay(200);
                AutomationUiChecks.Save(home, Path.Combine(previousDir, $"corners-{profile}.png"));
            }
            home.Navigate("Home");
            await Task.Delay(300);

            // Also test embedded setup switching from Left sidebar to Top bar
            Check(controller.UpdateSettings(s => s.NavigationLayout = "Left sidebar"), "Could not switch back to Left sidebar");
            await Task.Delay(80);
            Check(DockPanel.GetDock(railAfterFirstRun) == Dock.Left && stripAfterFirstRun.Orientation == Orientation.Vertical,
                "MainWindow did not sync back to Left sidebar on settings update");
            controller.OpenSetup(restart: true);
            await Task.Delay(150);
            var embedded = Application.Current.Windows.OfType<SetupWindow>().Single();
            var embeddedCombo = Walk(home).OfType<ComboBox>().Single(box => box.IsVisible && box.Items.Cast<object>().Any(v => Equals(v, "Top bar")));
            embeddedCombo.SelectedItem = "Top bar";
            await Task.Delay(60);
            var embeddedNext = Field<Button>(embedded, "next");
            for (int step = 0; step < 5; step++)
            {
                embeddedNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(100);
            }
            await Task.Delay(250);
            home.UpdateLayout();
            Check(DockPanel.GetDock(railAfterFirstRun) == Dock.Top && stripAfterFirstRun.Orientation == Orientation.Horizontal,
                $"Embedded onboarding did not sync Top bar: dock={DockPanel.GetDock(railAfterFirstRun)}, orient={stripAfterFirstRun.Orientation}");

            home.Close();
        }
        finally
        {
            Environment.CurrentDirectory = previousDir;
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
