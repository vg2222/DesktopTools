using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.UI;
using DesktopTools.Updates;

internal static class NewsChecks
{
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static string Feed(params object[] items) => JsonSerializer.Serialize(new { schemaVersion = 1, items });
    private static object Item(string id, string kind = "news", string? safeVersion = null) => new
    {
        id, kind, publishedUtc = DateTimeOffset.UtcNow.AddMinutes(-5).ToString("O"),
        title = new { en = kind switch { "security" => "Important security fix", "warning" => "Low disk space", "error" => "Recording could not be saved", _ => "A new feature" } },
        message = new { en = kind switch { "security" => "Please install the corrected version.", "warning" => "Free up space before starting another recording.", "error" => "Choose a writable folder and try again.", _ => "Read the latest DesktopTools news." } },
        url = GitHubReleaseClient.RepositoryUrl + (kind == "security" ? "/security/advisories/GHSA-example" : ""),
        minimumSafeVersion = safeVersion
    };
    private static System.Collections.Generic.IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static void Render(FrameworkElement window, string path)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path); encoder.Save(output);
    }
    private static ContextMenu OpenBell(MainWindow main)
    {
        Walk(main).OfType<Button>().Single(b => Equals(b.Tag, "desk-notifications"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var menu = (ContextMenu)typeof(MainWindow).GetField("newsPreview", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
        menu.UpdateLayout();
        return menu;
    }

    private static void PressMenuKey(ContextMenu menu, Key key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu), 0, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        menu.RaiseEvent(args);
        Check(args.Handled, "The bell did not handle " + key);
    }
    internal static async Task RunAsync()
    {
        string original = Environment.CurrentDirectory;
        string isolated = Path.Combine(original, "news-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(isolated);
        Environment.CurrentDirectory = isolated;
        try
        {
            var bundled = AnnouncementClient.LoadBundled();
            Check(bundled.Items.Any(item => item.Id == "news-center-1-2-6") &&
                bundled.Items.Any(item => item.Id == "star-desktoptools-2026-09"), "Bundled announcements missing");
            foreach (string language in DesktopTools.Localization.L.Languages)
            {
                DesktopTools.Localization.L.Use(language);
                Check(bundled.Items.All(item => item.LocalTitle.Length > 0 && item.LocalMessage.Length > 0),
                    "Bundled news has no text in " + language);
                if (language != "en")
                    Check(DesktopTools.Localization.L.T("Latest announcements") != "Latest announcements" &&
                        DesktopTools.Localization.L.T("Security notice") != "Security notice" &&
                        DesktopTools.Localization.L.T("Mark all as read") != "Mark all as read" &&
                        DesktopTools.Localization.L.T("Unread") != "Unread",
                        "News UI labels are not localized in " + language);
            }
            DesktopTools.Localization.L.Use("en");
            string repo = GitHubReleaseClient.RepositoryUrl;
            object Rich(string target, int count = 1) => new
            {
                id = "normal-1", kind = "news", publishedUtc = DateTimeOffset.UtcNow.ToString("O"),
                title = new { en = "A new feature" },
                message = new { en = $"**Capture faster** with `Ctrl+Alt+S`. Read the [release notes]({repo}/releases).\n- Choose a delay\n- Select a region" },
                url = repo,
                buttons = Enumerable.Repeat(new { label = new { en = "View issues", ru = "Задачи" }, url = target }, count)
            };
            string ordinary = Feed(Rich(repo + "/issues"));
            const string paragraphs = "First paragraph\n\n- One\n- Two";
            var spaced = AnnouncementFeed.Parse(Encoding.UTF8.GetBytes(Feed(new
            {
                id = "release-spacing", kind = "news", publishedUtc = DateTimeOffset.UtcNow.ToString("O"),
                title = new { en = "Release" }, message = new { en = "\n" + paragraphs, ru = "\nОбновление" }
            }))).Items.Single();
            Check(spaced.LocalMessage == paragraphs, "Legacy title spacing changed the Markdown body");
            DesktopTools.Localization.L.Use("ru");
            Check(spaced.LocalMessage == "Обновление", "Translated announcement retained the legacy blank line");
            DesktopTools.Localization.L.Use("en");
            foreach (string target in new[] { "https://example.com", repo + "-copy", repo + "/../other", "file:///C:/test", "javascript:void(0)" })
                Check(AnnouncementFeed.RepositoryLink(target) == null, "Unexpected active link " + target);
            var untrusted = Ui.Text("[outside](https://example.com) ![image](https://example.com/p.png)");
            NewsContent.Format(untrusted, _ => throw new Exception("Untrusted link launched"));
            Check(!untrusted.Inlines.OfType<Span>().SelectMany(s => s.Inlines).OfType<Hyperlink>().Any(), "External link is clickable");
            Check(AnnouncementFeed.Parse(Encoding.UTF8.GetBytes(ordinary)).Items.Count == 1, "Valid feed rejected");
            foreach (string invalid in new[]
            {
                Feed(Rich("https://example.com")),
                Feed(Rich(repo, 4)),
                Feed(Item("repeat"), Item("repeat")),
                Feed(new { id = "external", kind = "news", publishedUtc = DateTimeOffset.UtcNow.ToString("O"), title = new { en = "Title" }, message = new { en = "Message" }, url = "https://example.com/redirect" }),
                Feed(Item("unsafe-version", "security", "not-a-version"))
            })
            {
                try { AnnouncementFeed.Parse(Encoding.UTF8.GetBytes(invalid)); throw new Exception("Unsafe feed accepted"); }
                catch (Exception ex) when (ex is InvalidDataException or FormatException or JsonException) { }
            }
            using var controller = new AppController(true);
            // This fixture checks the standard dark surface even when the seasonal theme is the default.
            controller.UpdateSettings(s => { s.Language = "en"; s.Theme = "Dark"; s.NewYearTheme = false; s.Animations = false; s.ReadNewsIds = []; s.NotifiedNewsIds = []; });
            Check(Application.Current.Resources["Surface"] is SolidColorBrush darkSurface && darkSurface.Color == Color.FromRgb(20, 20, 20),
                "Default dark app surface is not #141414");
            DesktopTools.Localization.L.Use("en");
            Uri? launched = null;
            controller.UpdateLinkLauncher = uri => launched = uri;
            void CheckRich(FrameworkElement host, bool popup = false)
            {
                var inlines = Walk(host).OfType<TextBlock>().SelectMany(t => t.Inlines.OfType<Span>()).SelectMany(s => s.Inlines).ToArray();
                Check(inlines.OfType<Run>().Any(r => r.Text == "Capture faster" && r.FontWeight == FontWeights.Bold), "Missing bold text");
                var hyperlink = inlines.OfType<Hyperlink>().Single();
                var action = Walk(host).OfType<Button>().Single(b => Equals(b.Tag, "news-link"));
                Check(action.IsVisible && action.ActualWidth > 0 && AutomationProperties.GetName(action) == "View issues", "Missing custom button");
                if (!popup)
                {
                    launched = null;
                    hyperlink.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
                    Check(launched?.AbsoluteUri == repo + "/releases", "Wrong inline link");
                }
                launched = null;
                action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(launched?.AbsoluteUri == repo + "/issues", "Wrong custom link");
            }
            var translated = AnnouncementFeed.Parse(Encoding.UTF8.GetBytes(Feed(Rich(repo + "/issues", 3)))).Items.Single();
            DesktopTools.Localization.L.Use("ru");
            Check(translated.Buttons.All(b => b.LocalLabel == "Задачи"), "Custom label translation missing");
            DesktopTools.Localization.L.Use("de");
            Check(translated.Buttons.All(b => b.LocalLabel == "View issues"), "English button fallback missing");
            var longLabels = translated with
            {
                Buttons = translated.Buttons.Select(b => new AnnouncementButton(
                    new System.Collections.Generic.Dictionary<string, string> { ["en"] = "Read all changes", ["de"] = "Alle Versionshinweise anzeigen" }, b.Url)).ToArray()
            };
            var longBanner = NotificationSurface.Create(longLabels.LocalMessage, NotificationKind.Info, "Card", () => { },
                actions: [("Open notifications", () => { })], newsTitle: longLabels.LocalTitle,
                presentNews: NewsContent.Presenter(longLabels, controller.UpdateLinkLauncher));
            longBanner.Measure(new Size(400, double.PositiveInfinity));
            longBanner.Arrange(new Rect(0, 0, 400, Math.Ceiling(longBanner.DesiredSize.Height)));
            var longButtons = Walk(longBanner).OfType<Button>().Where(b => Equals(b.Tag, "news-link")).ToArray();
            Check(longButtons.Length == 3 && longButtons.All(b =>
            {
                var bounds = b.TransformToAncestor(longBanner).TransformBounds(new Rect(b.RenderSize));
                return bounds.Left >= 0 && bounds.Right <= 400 && bounds.Bottom <= longBanner.ActualHeight && bounds.Height >= 28;
            }), "Translated buttons clipped in a narrow news banner");
            var wrapped = longButtons.Select(b => b.TransformToAncestor(longBanner).TransformBounds(new Rect(b.RenderSize))).ToArray();
            Check(wrapped.Zip(wrapped.Skip(1)).All(pair => Math.Abs(pair.First.Left - pair.Second.Left) <= 1
                && pair.Second.Top - pair.First.Bottom >= 7), "Wrapped news actions lost their alignment or spacing");
            DesktopTools.Localization.L.Use("en");
            controller.OpenMain(); var main = Application.Current.Windows.OfType<MainWindow>().Single();
            controller.NewsClient.Dispose(); controller.NewsClient = new AnnouncementClient(new HttpClient(new FixtureHandler(ordinary)));
            await controller.CheckNewsAsync(false); await Task.Delay(70);
            Check(controller.NewsItems.Single().Id == "normal-1" && controller.HasUnreadNews, "New announcement was not retained as unread");
            Check(Application.Current.Windows.OfType<NotificationWindow>().Any(n => n.Kind == NotificationKind.Info), "New announcement was not notified");
            var banner = Application.Current.Windows.OfType<NotificationWindow>().Single(n => n.Kind == NotificationKind.Info);
            Render(banner, Path.Combine(original, "news-rich-banner.png"));
            var bannerRow = Walk(banner).OfType<WrapPanel>().Single(p => p.Name == "NotificationActions");
            var positions = bannerRow.Children.Cast<Button>().Select(b => b.TransformToAncestor(bannerRow).TransformBounds(new Rect(b.RenderSize))).ToArray();
            Check(positions.Length == 3 && AutomationProperties.GetName(bannerRow.Children[0]) == "Open notifications"
                && Equals(((Button)bannerRow.Children[1]).Tag, "news-link") && AutomationProperties.GetName(bannerRow.Children[2]) == "Dismiss"
                && Math.Abs(positions[2].Left - positions[1].Right - 8) <= 1 && Math.Abs(positions[2].Top - positions[1].Top) <= 1
                && Math.Abs(positions[0].Top - positions[1].Top) <= 1 && Math.Abs(positions[0].Height - positions[1].Height) <= 1
                && Math.Abs(positions[1].Left - positions[0].Right - 8) <= 1, "News actions must share a baseline, height and gap");
            CheckRich(banner);
            main.Navigate("Home"); Render(main, Path.Combine(original, "news-home-dark.png"));
            var popup = OpenBell(main);
            await Task.Delay(60);
            Check(popup.IsOpen && controller.HasUnreadNews && Walk(popup).OfType<TextBlock>().Any(t => t.Text == "A new feature"),
                "Preview failed to show the incoming announcement or prematurely marked it read");
            Render(popup, Path.Combine(original, "news-dropdown-dark.png"));
            Check(Walk(popup).OfType<TextBlock>().Single(t => t.Name == "NewsUnreadCount").Text == "1" &&
                AutomationProperties.GetItemStatus(popup.Items.OfType<MenuItem>().Single()).Contains("Unread"),
                "The unread count and announcement's accessible state must agree");
            foreach (var row in popup.Items.OfType<MenuItem>())
            {
                var symbol = Walk(row).OfType<System.Windows.Shapes.Path>().Single(p => p.IsVisible && p.Data != null);
                for (DependencyObject? parent = symbol; parent != row; parent = VisualTreeHelper.GetParent(parent))
                {
                    if (parent is not FrameworkElement container) continue;
                    var bounds = symbol.TransformToVisual(container).TransformBounds(new Rect(symbol.RenderSize));
                    var available = new Rect(container.RenderSize);
                    available.Inflate(.5, .5);
                    Check(available.Contains(bounds), $"Notification icon clipped by {container.GetType().Name}: {bounds} in {available}");
                }
            }
            PressMenuKey(popup, Key.End);
            Check(Keyboard.FocusedElement is Button { Name: "NewsViewAll" }, "End did not reach View all");
            PressMenuKey(popup, Key.Home);
            Check(Keyboard.FocusedElement is Button { Name: "NewsMarkRead" }, "Home did not reach Mark all as read");
            Motion.AppEnabled = true;
            PressMenuKey(popup, Key.Down);
            Check(Keyboard.FocusedElement is MenuItem, "Down did not focus the first announcement");
            var focusedRow = (MenuItem)Keyboard.FocusedElement;
            var highlight = (Border)focusedRow.Template.FindName("Highlight", focusedRow);
            Check((double)highlight.GetAnimationBaseValue(UIElement.OpacityProperty) == 1,
                "The focused announcement has no highlight");
            await Task.Delay(260);
            Check(highlight.Opacity == 1, "The announcement highlight did not settle");
            Motion.AppEnabled = false;
            PressMenuKey(popup, Key.Tab);
            Check(Keyboard.FocusedElement is Hyperlink, "Tab skipped the inline announcement link");
            PressMenuKey(popup, Key.Tab);
            Check(Keyboard.FocusedElement is Button { Tag: "news-link" }, "Tab skipped the custom announcement button");
            CheckRich(popup, popup: true);
            Check(controller.HasUnreadNews, "Opening a custom button marked the whole feed read");
            popup.IsOpen = false;
            main.Navigate("Notifications"); main.UpdateLayout();
            Check(!controller.HasUnreadNews && Walk(main).OfType<TextBlock>().Any(t => t.Text == "A new feature"), "News page or read state missing");
            var itemTitle = Walk(main).OfType<TextBlock>().Single(t => t.Text == "A new feature");
            var detailsAction = Walk(main).OfType<Button>().Single(b => AutomationProperties.GetName(b) == "View details");
            var pageSubtitle = Walk(main).OfType<TextBlock>().Single(t => t.Text == "Announcements and important update notices.");
            double ItemX(FrameworkElement element) => element.TransformToAncestor(main).Transform(new Point()).X;
            double ItemY(FrameworkElement element) => element.TransformToAncestor(main).Transform(new Point()).Y;
            Check(Math.Abs(ItemX(detailsAction) - ItemX(itemTitle)) <= 1,
                "News details action is indented past the announcement text.");
            Check(ItemY(itemTitle) - ItemY(pageSubtitle) < 100,
                "The separate Check news row pushes announcements too far below the page description.");
            var pageTitle = Walk(main).OfType<TextBlock>().Single(t => t.Text == "Notifications" && t.FontSize >= 24);
            var checkAction = Walk(main).OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Check for notifications");
            double pageTitleCenter = ItemY(pageTitle) + pageTitle.ActualHeight / 2;
            double checkActionCenter = ItemY(checkAction) + checkAction.ActualHeight / 2;
            Check(Math.Abs(pageTitleCenter - checkActionCenter) < 35,
                "Check news should live beside the page title instead of in a separate row.");
            var autoCheckTitle = Walk(main).OfType<TextBlock>().Single(t => t.Text == "Check for notifications automatically");
            var autoCheckSwitch = Walk(main).OfType<CheckBox>().Single(c => AutomationProperties.GetName(c) == "Check for notifications automatically");
            Check(autoCheckSwitch.Template.FindName("ActiveTrack", autoCheckSwitch) is Border track &&
                track.Opacity == (autoCheckSwitch.IsChecked == true ? 1 : 0), "News switch fill disagrees with its initial state");
            double titleCenter = ItemY(autoCheckTitle) + autoCheckTitle.ActualHeight / 2;
            double switchCenter = ItemY(autoCheckSwitch) + autoCheckSwitch.ActualHeight / 2;
            Check(Math.Abs(titleCenter - switchCenter) <= 3,
                "Automatic news switch does not align with its title.");
            Check(!Walk(main).OfType<TextBlock>().Any(t => t.Text.StartsWith("Notifications are up to date.") && t.Visibility == Visibility.Visible),
                "Routine news status adds unnecessary page copy.");
            CheckRich(main);
            Render(main, Path.Combine(original, "news-page-dark.png"));
            controller.NewsClient.Dispose(); controller.NewsClient = new AnnouncementClient(new HttpClient(new FixtureHandler("", HttpStatusCode.NotFound)));
            await controller.CheckNewsAsync(false); main.UpdateLayout();
            Check(!Walk(main).OfType<TextBlock>().Any(t => t.Text.StartsWith("Saved notifications are available offline.") && t.Visibility == Visibility.Visible),
                "Bundled-news fallback status should not crowd the page.");
            var saved = new SettingsStore(Path.Combine(isolated, "artifacts", "smoke-settings")).Load();
            Check(saved.ReadNewsIds.Contains("normal-1") && saved.NotifiedNewsIds.Contains("normal-1"), "News read/notified state not persisted");
            main.Navigate("Home");
            string mixed = Feed(Item("normal-1"), Item("warning-1", "warning"), Item("error-1", "error"));
            controller.NewsClient.Dispose(); controller.NewsClient = new AnnouncementClient(new HttpClient(new FixtureHandler(mixed)));
            await controller.CheckNewsAsync(false); await Task.Delay(70);
            var preview = OpenBell(main);
            await Task.Delay(60);
            Check(!Application.Current.Windows.OfType<NotificationWindow>().Where(n => n.IsVisible).Any(n =>
                Walk(n).OfType<Button>().Any(b => Equals(b.Tag, "news-link"))), "Replacement banner retained an old link");
            Render(preview, Path.Combine(original, "news-mixed-dropdown.png"));
            var stories = preview.Items.OfType<MenuItem>().ToArray();
            Check(stories.Length == 3 && controller.HasUnreadNews && Equals(stories[^1].Tag, "normal-1") &&
                Walk(preview).OfType<TextBlock>().Single(t => t.Name == "NewsUnreadCount").Text == "2",
                "Mixed preview lost an announcement, sorted read items first, or reported the wrong unread count");
            Walk(preview).OfType<Button>().Single(b => b.Name == "NewsViewAll").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(main, Path.Combine(original, "news-mixed-page.png"));
            Check(!preview.IsOpen && !controller.HasUnreadNews, "View all did not close the preview and mark announcements read");

            main.Navigate("Home");
            controller.UpdateSettings(s => s.Theme = "Light");
            string overflowing = Feed(new
            {
                id = "long-story", kind = "news", publishedUtc = DateTimeOffset.UtcNow.ToString("O"),
                title = new { en = "A long announcement with a headline that wraps across multiple lines in the bell" },
                message = new { en = string.Join("\n", Enumerable.Repeat("- Another change", 24)) }
            }, Item("second"), Item("third"), Item("fourth"));
            controller.NewsClient.Dispose();
            controller.NewsClient = new AnnouncementClient(new HttpClient(new FixtureHandler(overflowing)));
            await controller.CheckNewsAsync(false); await Task.Delay(70);
            foreach (string language in new[] { "de", "pl", "ru" })
            {
                DesktopTools.Localization.L.Use(language);
                var translatedMenu = OpenBell(main);
                await Task.Delay(30);
                Render(translatedMenu, Path.Combine(original, $"news-dropdown-{language}.png"));
                var counter = Walk(translatedMenu).OfType<TextBlock>().Single(t => t.Name == "NewsUnreadCount");
                var mark = Walk(translatedMenu).OfType<Button>().Single(b => b.Name == "NewsMarkRead");
                Check(counter.TransformToAncestor(translatedMenu).Transform(new Point(counter.ActualWidth, 0)).X <
                    mark.TransformToAncestor(translatedMenu).Transform(new Point()).X, "Bell heading overlaps the read action in " + language);
                translatedMenu.IsOpen = false;
            }
            DesktopTools.Localization.L.Use("en");
            var longPreview = OpenBell(main);
            await Task.Delay(60);
            Render(longPreview, Path.Combine(original, "news-dropdown-light.png"));
            var scroll = Walk(longPreview).OfType<ScrollViewer>().Single(v => v.Name == "NewsFeed");
            var viewAll = Walk(longPreview).OfType<Button>().Single(b => b.Name == "NewsViewAll");
            var markRead = Walk(longPreview).OfType<Button>().Single(b => b.Name == "NewsMarkRead");
            double PreviewY(FrameworkElement element) => element.TransformToAncestor(longPreview).Transform(new Point()).Y;
            double footer = PreviewY(viewAll);
            Check(scroll.ScrollableHeight > 0 && footer >= PreviewY(scroll) + scroll.ActualHeight &&
                footer + viewAll.ActualHeight <= longPreview.ActualHeight && PreviewY(markRead) < PreviewY(scroll),
                "A long announcement hid a fixed bell action");
            scroll.ScrollToEnd(); longPreview.UpdateLayout();
            Check(scroll.VerticalOffset > 0 && Math.Abs(PreviewY(viewAll) - footer) < 1 &&
                Walk(longPreview).OfType<TextBlock>().Single(t => t.Name == "NewsUnreadCount").Text == "4",
                "The bell footer scrolled away or the count excluded announcements beyond the preview");
            markRead.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            Check(!controller.HasUnreadNews && controller.Settings.ReadNewsIds.Contains("fourth") &&
                longPreview.IsOpen && !Walk(longPreview).OfType<TextBlock>().Any(t => t.Name == "NewsUnreadCount"),
                "Mark all as read failed to refresh the open preview or ignored items beyond it");
            longPreview.IsOpen = false;
            foreach (string theme in new[] { "Dark", "Light" })
            {
                controller.UpdateSettings(s => s.Theme = theme);
                foreach (var kind in new[] { NotificationKind.Info, NotificationKind.Warning, NotificationKind.Error })
                {
                    var message = kind switch
                    {
                        NotificationKind.Warning => "Low disk space",
                        NotificationKind.Error => "Recording could not be saved",
                        _ => "Screenshot copied to the clipboard"
                    };
                    var surface = NotificationSurface.Create(message, kind, "Capsule", () => { });
                    surface.Measure(new Size(400, double.PositiveInfinity));
                    surface.Arrange(new Rect(0, 0, 400, Math.Ceiling(surface.DesiredSize.Height)));
                    Render(surface, Path.Combine(original, $"news-toast-{kind}-{theme}.png"));
                    if (kind == NotificationKind.Error)
                        Check(Walk(surface).OfType<System.Windows.Shapes.Path>().Any(p => p.Data != null &&
                            p.Data != ToolIcons.GeometryFor("Close") && p.Data != ToolIcons.GeometryFor("Chevron")),
                            "Error notification has no status symbol distinct from dismiss or the fallback arrow");
                }
            }
            controller.UpdateSettings(s => s.Theme = "Dark");
            foreach (var notice in Application.Current.Windows.OfType<NotificationWindow>().ToArray()) notice.Close();

            string urgent = Feed(Item("security-1", "security", "9.0.0"));
            controller.NewsClient.Dispose(); controller.NewsClient = new AnnouncementClient(new HttpClient(new FixtureHandler(urgent)));
            await controller.CheckNewsAsync(false); await Task.Delay(70);
            Check(controller.ActiveSecurityAlert?.Id == "security-1", "Affected installation did not retain the security alert");
            var warning = Application.Current.Windows.OfType<NotificationWindow>().Single();
            Render(warning, Path.Combine(original, "news-security-toast.png"));
            Check(warning.Kind == NotificationKind.Security && warning.HoldOpen, "Security notification is not persistent");
            Check(!Walk(warning).OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Update"),
                "Security alert offered installation before a fixed stable release existed");
            main.Navigate("Notifications"); Render(main, Path.Combine(original, "news-security-dark.png"));
            var fixedRelease = new GitHubRelease("9.0.0", new Uri(GitHubReleaseClient.RepositoryUrl + "/releases/tag/v9.0.0"),
                new Uri(GitHubReleaseClient.RepositoryUrl + "/releases/download/v9.0.0/DesktopTools-9.0.0-win-x64-setup.exe"),
                "DesktopTools-9.0.0-win-x64-setup.exe", 100,
                new Uri(GitHubReleaseClient.RepositoryUrl + "/releases/download/v9.0.0/SHA256SUMS.txt"));
            controller.AcceptUpdate(fixedRelease, false); await Task.Delay(50);
            Check(controller.SafeSecurityReleaseAvailable, "Stable fixed release did not activate emergency update path");
            Check(Walk(main).OfType<Button>().Any(b => b.IsVisible && AutomationProperties.GetName(b) == "Update"),
                "The open Notifications page did not refresh its security update action");
            var urgentNotice = Application.Current.Windows.OfType<NotificationWindow>().Single();
            Check(urgentNotice.Kind == NotificationKind.Security && urgentNotice.HoldOpen &&
                Walk(urgentNotice).OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Update"),
                "Emergency update notice lacks a safe update action");
            urgentNotice.ActivateBody(); urgentNotice.UpdateLayout();
            Check(Walk(urgentNotice).OfType<Button>().Any(b => AutomationProperties.GetName(b) == "Download and update"),
                "Emergency notice skipped the existing restart/download confirmation");
            Check(Application.Current.Windows.OfType<ConfirmationDialog>().Count() == 0, "Emergency update opened an unrelated dialog");
            Render(urgentNotice, Path.Combine(original, "news-emergency-confirmation.png"));
        }
        finally { Environment.CurrentDirectory = original; }
    }
    private sealed class FixtureHandler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json) });
    }
}
