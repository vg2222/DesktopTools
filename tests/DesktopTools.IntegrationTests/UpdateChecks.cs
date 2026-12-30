using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.UI;
using DesktopTools.Updates;

internal static class UpdateChecks
{
    private static void Check(bool value, string error) { if (!value) throw new Exception(error); }
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    { yield return root; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child; }
    private static void Render(Window window, string path)
    {
        window.UpdateLayout(); var pixels = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); pixels.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(pixels)); using var output = File.Create(path); encoder.Save(output);
    }
    internal static async Task RunAsync()
    {
        string original = Environment.CurrentDirectory;
        string isolated = Path.Combine(original, "updates-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(isolated); Environment.CurrentDirectory = isolated;
        try
        {
            using var controller = new AppController(true);
            controller.UpdateSettings(s => { s.Animations = false; s.Language = "en"; s.Theme = "Dark"; });
            DesktopTools.Localization.L.Use("en");
            Check(controller.Settings.AutomaticUpdateChecks && controller.Settings.UpdateCheckHours == 1, "Default hourly checks missing");
            controller.OpenMain(); var main = Application.Current.Windows.OfType<MainWindow>().Single();
            string repo = GitHubReleaseClient.RepositoryUrl;
            var current = Version.Parse(AppController.CurrentVersion);
            string next = $"{current.Major}.{current.Minor}.{current.Build + 1}";
            string setup = $"DesktopTools-{next}-win-x64-setup.exe";
            string download = $"{repo}/releases/download/v{next}/";
            string json = JsonSerializer.Serialize(new { draft = false, prerelease = false, tag_name = "v" + next, assets = new[] {
                new { name = setup, size = 100, browser_download_url = download + setup },
                new { name = "SHA256SUMS.txt", size = 100, browser_download_url = download + "SHA256SUMS.txt" } } });
            using var http = new HttpClient(new FixtureHandler(json)); controller.UpdateClient.Dispose(); controller.UpdateClient = new GitHubReleaseClient(http);
            await controller.CheckForUpdatesAsync(); await Task.Delay(60); main.UpdateLayout();
            Check(controller.AvailableUpdate?.Version == next && !controller.CheckingUpdate, "Manual update check did not finish");
            var indicator = Walk(main).OfType<Button>().Single(b => Equals(b.Tag, "update-indicator")); Check(indicator.IsVisible, "Update missing from main navigation");
            var notice = Application.Current.Windows.OfType<NotificationWindow>().Single(); notice.UpdateLayout();
            Check(Walk(notice).OfType<Button>().Any(button => AutomationProperties.GetName(button) == "Update"),
                "Update notification did not show its short update action");
            notice.ActivateBody();
            await Task.Delay(30);
            Check(notice.IsVisible && Application.Current.Windows.OfType<ConfirmationDialog>().Count() == 0,
                "Update click opened a separate app dialog instead of confirming in the notification");
            Check(Walk(notice).OfType<Button>().Any(button => AutomationProperties.GetName(button) == "Download and update"),
                "Update notification did not show its confirmation action");
            Check(notice.Width >= 500 && Walk(notice).OfType<TextBlock>().Any(t => t.Text.Contains("restart as a portable app")),
                "Portable confirmation should describe the in-place restart and fit a wide card");
            Render(notice, Path.Combine(original, "update-confirmation.png"));
            Walk(notice).OfType<Button>().Single(button => AutomationProperties.GetName(button) == "Cancel")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(notice.IsVisible, "Cancelling notification confirmation dismissed the update offer");
            notice.UpdateLayout();
            Check(Walk(notice).OfType<Button>().Any(button => AutomationProperties.GetName(button) == "Update"),
                "Cancelling confirmation did not restore the short update action");
            Render(notice, Path.Combine(original, "update-available.png"));
            Uri? opened = null; controller.UpdateLinkLauncher = uri => opened = uri;
            controller.OpenUpdateNotes(); notice.UpdateLayout();
            Check(opened?.AbsoluteUri == repo + "/releases/tag/v" + next && notice.IsVisible, "Release notes closed notice or used wrong release");
            Check(Walk(notice).OfType<TextBlock>().Any(t => t.Text == "Release notes opened in browser."), "Release notes feedback missing");
            notice.Close(); Check(controller.AvailableUpdate != null && indicator.IsVisible, "Dismissing notification lost update access");
            indicator.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); main.UpdateLayout();
            var interval = Walk(main).OfType<ComboBox>().Single(c => Equals(c.Tag, "update-interval")); interval.SelectedItem = "Every 6 hours";
            var store = new SettingsStore(Path.Combine(isolated, "artifacts", "smoke-settings")); Check(store.Load().UpdateCheckHours == 6, "Update interval did not persist");
            interval.SelectedItem = "Every 15 minutes";
            Check(store.Load().UpdateCheckHours == .25, "15-minute update interval did not persist");
            interval.SelectedItem = "Every 30 minutes";
            Check(store.Load().UpdateCheckHours == .5, "30-minute update interval did not persist");
            controller.UpdateSettings(s => s.AutomaticUpdateChecks = false); Check(!store.Load().AutomaticUpdateChecks, "Automatic checks cannot be disabled");
            Render(main, Path.Combine(original, "update-settings.png"));
            foreach (string theme in new[] { "Dark", "Light" })
            {
                controller.UpdateSettings(s => s.Theme = theme);
                var progress = new NotificationWindow("Downloading update…", NotificationKind.Info) { HoldOpen = true }; progress.Show();
                try
                {
                    progress.UpdateMessage("Downloading update… 55%", .55, actions: []); progress.UpdateLayout();
                    Check(Walk(progress).OfType<ProgressBar>().Single().Value == .55, "Progress bar missing"); Render(progress, Path.Combine(original, "update-download-" + theme + ".png"));
                    progress.HoldOpen = false; progress.UpdateMessage("Update failed: connection interrupted. Try again.", kind: NotificationKind.Error, seconds: 30);
                    Check(progress.Kind == NotificationKind.Error && progress.IsVisible, "Failure state dismissed or not marked error");
                    progress.UpdateLayout();
                    var message = Walk(progress).OfType<TextBlock>().Single(t => t.Name == "NotificationMessage");
                    Check(((Border)progress.Content).Background is SolidColorBrush { Color.A: 255 } paper &&
                        message.Foreground is SolidColorBrush ink && Contrast(paper.Color, ink.Color) >= 4.5,
                        theme + " theme error message lacks sufficient contrast on its opaque surface");
                    await Task.Delay(900); Render(progress, Path.Combine(original, "update-error-" + theme + ".png"));
                }
                finally { progress.Close(); }
            }
            var offer = controller.AvailableUpdate;
            await controller.BeginBackgroundUpdateAsync();
            var confirmation = Application.Current.Windows.OfType<NotificationWindow>().Single();
            controller.AcceptUpdate(offer, manual: true);
            Check(confirmation.IsVisible && confirmation.HoldOpen, "Checking the same version interrupted confirmation");
            var absent = new GitHubReleaseClient(new HttpClient(new FixtureHandler(null))); controller.UpdateClient.Dispose(); controller.UpdateClient = absent;
            await controller.CheckForUpdatesAsync(); Check(controller.AvailableUpdate == null, "Unavailable public release leaves obsolete update state");
            Check(!confirmation.IsVisible, "Withdrawn release left a dead download confirmation open");
            controller.AcceptUpdate(offer, manual: false);
            Check(Application.Current.Windows.OfType<NotificationWindow>().Any(w => w.IsVisible), "Republished update stayed suppressed");
            controller.AcceptUpdate(null, manual: false);
            string quietStatus = controller.UpdateStatus;
            var seenStatuses = new List<string>(); controller.UpdateChanged += () => seenStatuses.Add(controller.UpdateStatus);
            controller.UpdateClient.Dispose(); controller.UpdateClient = new GitHubReleaseClient(new HttpClient(new FixtureHandler("invalid json")));
            await controller.CheckForUpdatesAsync(manual: false);
            Check(seenStatuses.All(status => status == quietStatus) && controller.UpdateStatus == quietStatus && !Application.Current.Windows.OfType<NotificationWindow>().Any(),
                "Failed automatic update check interrupted the user");
            string result = Path.Combine(isolated, "artifacts", "smoke-settings", "Updates", "update-error.txt"); Directory.CreateDirectory(Path.GetDirectoryName(result)!);
            File.WriteAllText(result, "Fixture install failed; previous app preserved."); controller.ShowBackgroundUpdateError();
            Check(main.WindowState == WindowState.Minimized && !File.Exists(result), "Installer error did not reopen minimized or consume its result");
            Check(Application.Current.Windows.OfType<NotificationWindow>().Single().Kind == NotificationKind.Error && controller.UpdateStatus.Contains("Fixture install failed"), "Installer failure was not surfaced");
        }
        finally { Environment.CurrentDirectory = original; }
    }
    private static double Contrast(Color a, Color b)
    {
        static double Linear(byte value) => value <= 10
            ? value / 3294.6
            : Math.Pow((value / 255d + .055) / 1.055, 2.4);
        static double Luminance(Color color) => .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
        double l1 = Luminance(a), l2 = Luminance(b);
        return (Math.Max(l1, l2) + .05) / (Math.Min(l1, l2) + .05);
    }

    private sealed class FixtureHandler(string? json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(json == null ? HttpStatusCode.NotFound : HttpStatusCode.OK) { Content = new StringContent(json ?? "") });
    }
}
