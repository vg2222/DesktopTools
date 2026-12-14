using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Localization;
using DesktopTools.Updates;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private Border? newsBadge;
    private Button? newsHomeButton, newsCheckButton;
    private Button? notificationUpdate;
    private bool renderedSafeSecurityRelease;
    private StackPanel? newsContent;
    private TextBlock? newsStatusText;
    private ContextMenu? newsPreview;
    private ResourceDictionary? newsPreviewTemplates;

    private void ToggleNewsPreview(Button anchor)
    {
        if (newsPreview is { IsOpen: true }) { newsPreview.IsOpen = false; return; }
        var menu = new ContextMenu
        {
            PlacementTarget = anchor, Placement = PlacementMode.Custom, Width = 432, MaxHeight = 532, Tag = "news-preview",
            CustomPopupPlacementCallback = (popup, target, _) =>
            [
                new CustomPopupPlacement(new Point(target.Width - popup.Width, target.Height + 8), PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(target.Width - popup.Width, -popup.Height - 8), PopupPrimaryAxis.Horizontal)
            ]
        };
        ContourBorder.SetProfile(menu, controller.Settings.CornerStyle);
        menu.Resources.MergedDictionaries.Add(deskPageResources);
        menu.Resources.MergedDictionaries.Add(newsPreviewTemplates ??= new ResourceDictionary
            { Source = new Uri("/DesktopTools;component/UI/NewsPreview.xaml", UriKind.Relative) });
        menu.Template = (ControlTemplate)menu.Resources["NewsPreviewTemplate"];
        AutomationProperties.SetName(menu, L.T("Notifications"));
        var viewAll = Ui.Button(L.T("View all"), () => OpenNewsPreviewPage(menu));
        viewAll.Name = "NewsViewAll";
        var chevron = Ui.Icon("Chevron", 12);
        chevron.Margin = new Thickness(7, 0, 0, 0);
        viewAll.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children = { Ui.Text(L.T("View all"), 13, true), chevron }
        };
        var nudge = new TranslateTransform();
        chevron.RenderTransform = nudge;
        void UpdateChevron()
        {
            bool active = viewAll.IsMouseOver || viewAll.IsKeyboardFocusWithin;
            Motion.Retarget(nudge, TranslateTransform.XProperty,
                active && Motion.Enabled && Motion.AllowTransform ? 3 * Motion.TravelScale : 0,
                Motion.ScaleDuration(Motion.HoverDuration), Motion.Enabled && Motion.AllowTransform);
        }
        viewAll.MouseEnter += (_, _) => UpdateChevron();
        viewAll.MouseLeave += (_, _) => UpdateChevron();
        viewAll.IsKeyboardFocusWithinChanged += (_, _) => UpdateChevron();
        viewAll.Margin = new Thickness(0);
        viewAll.MinHeight = 37;
        DesignTokens.SetButtonRadius(viewAll, new CornerRadius(14));
        menu.Resources["NewsViewAll"] = viewAll;
        menu.Opened += (_, _) =>
        {
            if (menu.Template.FindName("NewsFeed", menu) is ScrollViewer feed) SmoothScroll.Enable(feed);
            Motion.PopupEntrance(menu.Template.FindName("MenuSurface", menu) as FrameworkElement);
        };
        menu.PreviewKeyDown += (_, e) => NavigateNewsPreview(menu, viewAll, e);
        menu.Closed += (_, _) => { if (newsPreview == menu) newsPreview = null; };
        newsPreview = menu;
        FillNewsPreview(menu);
        menu.IsOpen = true;
    }

    private void OpenNewsPreviewPage(ContextMenu menu)
    {
        menu.IsOpen = false;
        NavigateFromDesk("Notifications");
    }

    private static void NavigateNewsPreview(ContextMenu menu, Button viewAll, KeyEventArgs e)
    {
        // Arrow keys move by announcement. Tab also reaches inline links and custom actions.
        if (e.Key == Key.Tab && e.KeyboardDevice.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            var request = new TraversalRequest(e.KeyboardDevice.Modifiers == ModifierKeys.Shift
                ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next);
            e.Handled = Keyboard.FocusedElement switch
            {
                ContentElement link => link.MoveFocus(request),
                UIElement element => element.MoveFocus(request),
                _ => menu.MoveFocus(request)
            };
            return;
        }
        if (e.Key is not (Key.Home or Key.End or Key.Up or Key.Down) || e.KeyboardDevice.Modifiers != ModifierKeys.None) return;
        var targets = menu.Items.OfType<MenuItem>().Cast<Control>().Append(viewAll).ToList();
        if (menu.Resources["NewsHeading"] is Panel header)
            targets.InsertRange(0, header.Children.OfType<Button>());
        int current = targets.FindIndex(target => target.IsKeyboardFocusWithin);
        int next = e.Key switch
        {
            Key.Home => 0,
            Key.End => targets.Count - 1,
            Key.Up => current <= 0 ? targets.Count - 1 : current - 1,
            _ => (current + 1) % targets.Count
        };
        targets[next].Focus();
        e.Handled = true;
    }

    private void FillNewsPreview(ContextMenu menu)
    {
        var ordinary = controller.NewsItems.Where(item => !item.IsSecurity).ToArray();
        bool Unread(Announcement item) => !controller.Settings.ReadNewsIds.Contains(item.Id);
        int unread = ordinary.Count(Unread);
        var heading = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(Ui.Text(L.T("Notifications"), 17, true));
        DockPanel.SetDock(title, Dock.Left);
        heading.Children.Add(title);
        if (unread > 0)
        {
            var count = Ui.Text(unread.ToString(L.Culture), 12, true);
            count.Name = "NewsUnreadCount";
            count.TextAlignment = TextAlignment.Center;
            count.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
            var badge = new Border
            {
                Child = count, CornerRadius = new CornerRadius(11), MinWidth = 22, Height = 22,
                Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(9, 0, 0, 0)
            };
            badge.SetResourceReference(Border.BackgroundProperty, "Accent");
            string status = L.T("Unread") + " · " + count.Text;
            AutomationProperties.SetName(count, status);
            Ui.Tip(badge, status);
            title.Children.Add(badge);

            var markRead = Ui.Button(L.T("Mark all as read"), controller.MarkNewsRead, ButtonKind.Ghost);
            markRead.Name = "NewsMarkRead";
            markRead.Content = new TextBlock { Text = L.T("Mark all as read"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            markRead.FontSize = 12;
            markRead.Padding = new Thickness(10, 7, 10, 7);
            markRead.MinHeight = 32;
            markRead.Margin = new Thickness(8, 0, 0, 0);
            markRead.HorizontalAlignment = HorizontalAlignment.Right;
            markRead.SetResourceReference(ForegroundProperty, "AccentOnSurface");
            heading.Children.Add(markRead);
        }
        bool headerFocused = menu.Resources["NewsHeading"] is Panel { IsKeyboardFocusWithin: true };
        menu.Resources["NewsHeading"] = heading;
        var previous = menu.Items.OfType<MenuItem>().FirstOrDefault(row => row.IsKeyboardFocusWithin)?.Tag;
        menu.Items.Clear();
        void Open() => OpenNewsPreviewPage(menu);
        void Add(Announcement announcement) => AddNewsPreviewRow(menu, announcement.LocalTitle, announcement.LocalMessage,
            Open, announcement, !announcement.IsSecurity && Unread(announcement));
        if (controller.ActiveSecurityAlert is { } security) Add(security);
        if (controller.AvailableUpdate is { } update)
            AddNewsPreviewRow(menu, L.T("Update available") + " · " + update.Version, null, () =>
            {
                menu.IsOpen = false;
                settingsTab = "Updates";
                NavigateFromDesk("Settings");
            });
        foreach (var item in ordinary.OrderByDescending(Unread).Take(3)) Add(item);
        if (menu.Items.Count == 0)
            AddNewsPreviewRow(menu, L.T("No announcements yet. Check again later."), null, Open, empty: true);
        if (previous != null || headerFocused)
        {
            var rows = menu.Items.OfType<MenuItem>();
            (rows.FirstOrDefault(row => Equals(row.Tag, previous)) ?? rows.First()).Focus();
        }
    }

    private void AddNewsPreviewRow(ContextMenu menu, string title, string? detail, Action click,
        Announcement? announcement = null, bool unread = false, bool empty = false)
    {
        void OpenLink(Uri uri)
        {
            menu.IsOpen = false;
            controller.OpenUpdateLink(uri);
        }

        var severity = NotificationSurface.Severity(NotificationSurface.AnnouncementKind(announcement?.Kind ?? "news"));
        string icon = announcement != null ? severity.Icon : empty ? "Notifications" : "Refresh";
        var header = new DockPanel();
        var symbol = new Grid { Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Top };
        symbol.Children.Add(DialogPresentation.Symbol(icon, 32, severity.Brush));
        if (unread)
        {
            var dot = new Border
            {
                Width = 11, Height = 11, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -2, -2, 0)
            };
            dot.SetResourceReference(Border.BackgroundProperty, "AccentOnSurface");
            dot.SetResourceReference(Border.BorderBrushProperty, "Card");
            symbol.Children.Add(dot);
        }
        DockPanel.SetDock(symbol, Dock.Left);
        header.Children.Add(symbol);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var firstLine = new DockPanel();
        if (announcement != null)
        {
            var date = Ui.Text(announcement.PublishedUtc.ToLocalTime().ToString("d", L.Culture), 11.5, muted: true);
            date.Margin = new Thickness(10, 2, 0, 0);
            date.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(date, Dock.Right);
            firstLine.Children.Add(date);
        }
        var label = Ui.Text(title, 14, !empty, muted: empty);
        label.LineHeight = 19;
        if (announcement != null) NewsContent.Format(label, OpenLink);
        firstLine.Children.Add(label);
        copy.Children.Add(firstLine);
        TextBlock? text = null;
        if (!string.IsNullOrEmpty(detail))
        {
            text = Ui.Text(detail, 13, muted: true);
            text.Margin = new Thickness(0, 4, 0, 0);
            text.LineHeight = 18;
            NewsContent.Format(text, OpenLink);
            copy.Children.Add(text);
        }
        if (announcement is { Buttons.Count: > 0 })
        {
            var actions = new WrapPanel();
            NewsContent.AddButtons(actions, announcement, OpenLink, compact: true);
            copy.Children.Add(actions);
        }
        header.Children.Add(copy);
        var row = new MenuItem
        {
            Header = header, Tag = announcement?.Id ?? icon, IsTabStop = true,
            Template = (ControlTemplate)menu.Resources["NewsRowTemplate"]
        };
        void UpdateHighlight()
        {
            if (row.Template.FindName("Highlight", row) is not Border highlight) return;
            bool active = row.IsMouseOver || row.IsKeyboardFocusWithin;
            Motion.Retarget(highlight, UIElement.OpacityProperty, active ? 1 : 0,
                Motion.ScaleDuration(active ? Motion.PressDuration : Motion.HoverDuration), Motion.Enabled);
        }
        row.Loaded += (_, _) => UpdateHighlight();
        row.MouseEnter += (_, _) => UpdateHighlight();
        row.MouseLeave += (_, _) => UpdateHighlight();
        row.IsKeyboardFocusWithinChanged += (_, _) => UpdateHighlight();
        KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Continue);
        AutomationProperties.SetName(row, label.Text);
        if (text != null) AutomationProperties.SetHelpText(row, text.Text);
        if (announcement != null) AutomationProperties.SetItemStatus(row,
            unread ? L.T("Unread") + " · " + L.T(severity.Label) : L.T(severity.Label));
        row.Click += (_, _) => click();
        menu.Items.Add(row);
    }

    private void OnNewsChanged() => Dispatcher.BeginInvoke(new Action(() => { RefreshNewsUi(); RefreshUpdateUi(); }));
    private void RefreshNewsUi()
    {
        bool security = controller.ActiveSecurityAlert != null;
        if (newsPreview is { IsOpen: true } menu) FillNewsPreview(menu);
        if (newsBadge != null)
        {
            newsBadge.Visibility = security || controller.HasUnreadNews ? Visibility.Visible : Visibility.Collapsed;
            newsBadge.SetResourceReference(Border.BackgroundProperty, security ? "Warning" : "AccentOnSurface");
        }
        if (newsHomeButton != null)
        {
            newsHomeButton.Visibility = currentPage == "Home" && (security || controller.HasUnreadNews) ? Visibility.Visible : Visibility.Collapsed;
            if (newsHomeButton.Visibility == Visibility.Visible)
            {
                string title = security ? L.T("Security notice") + " · " + controller.ActiveSecurityAlert!.LocalTitle :
                    controller.NewsItems.First(item => !item.IsSecurity && !controller.Settings.ReadNewsIds.Contains(item.Id)).LocalTitle;
                newsHomeButton.Content = Ui.IconLabel(security ? "Shield" : "Notifications", title);
                newsHomeButton.SetResourceReference(Control.BackgroundProperty, "Field");
                newsHomeButton.SetResourceReference(Control.BorderBrushProperty, security ? "Warning" : "Stroke");
                newsHomeButton.BorderThickness = new Thickness(1);
            }
            else newsHomeButton.Content = L.T("Notifications");
        }
        if (currentPage == "Notifications") RenderNewsContent();
    }
    private void News()
    {
        newsContent = null;
        controller.MarkNewsRead();
        RefreshNewsUi();
        newsStatusText = Ui.Text("", 12, muted: true);
        newsStatusText.Margin = new Thickness(0, 0, 0, 10);
        newsStatusText.Visibility = Visibility.Collapsed;
        page.Children.Add(newsStatusText);
        notificationUpdate = Ui.ActionButton("Refresh", L.T("Update"), () => _ = controller.BeginBackgroundUpdateAsync(), ButtonKind.Primary);
        notificationUpdate.Tag = "notifications-update";
        notificationUpdate.HorizontalAlignment = HorizontalAlignment.Left;
        notificationUpdate.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(notificationUpdate);
        RefreshNotificationUpdate();
        newsContent = new StackPanel(); page.Children.Add(newsContent);
        var preference = new Grid();
        preference.ColumnDefinitions.Add(new ColumnDefinition());
        preference.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        preference.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        preference.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        preference.Children.Add(Ui.Text(L.T("Check for notifications automatically"), 14, true));
        var toggle = Ui.Toggle(controller.Settings.AutomaticNewsChecks, enabled => Change(settings => settings.AutomaticNewsChecks = enabled));
        toggle.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(toggle, 1); preference.Children.Add(toggle);
        System.Windows.Automation.AutomationProperties.SetName(toggle, L.T("Check for notifications automatically"));
        var description = Ui.Text(L.T("Checks once an hour while DesktopTools is running."), 12, muted: true);
        description.Margin = new Thickness(0, 4, 0, 0);
        Grid.SetRow(description, 1); preference.Children.Add(description);
        var preferenceCard = Ui.Card(preference, 18);
        preferenceCard.Margin = new Thickness(0, 4, 0, 0);
        page.Children.Add(preferenceCard);
        RenderNewsContent();
    }
    private FrameworkElement NewsCheckAction()
    {
        newsCheckButton = Ui.Button(L.T("Check for notifications"), async () => await controller.CheckNewsAsync());
        newsCheckButton.Content = Ui.IconLabel("Refresh", L.T("Check for notifications"), 16, textSize: 13);
        newsCheckButton.MinHeight = 36;
        newsCheckButton.Padding = new Thickness(14, 8, 14, 8);
        newsCheckButton.Margin = new Thickness(0);
        newsCheckButton.HorizontalAlignment = HorizontalAlignment.Center;
        newsCheckButton.VerticalAlignment = VerticalAlignment.Center;
        newsCheckButton.SetResourceReference(Control.BackgroundProperty, "Selected");
        newsCheckButton.BorderThickness = new Thickness(0);
        Ui.Tip(newsCheckButton, L.T("Check for notifications"));
        return newsCheckButton;
    }
    private void RefreshNotificationUpdate()
    {
        if (notificationUpdate == null) return;
        notificationUpdate.Visibility = controller.AvailableUpdate != null && controller.ActiveSecurityAlert == null
            ? Visibility.Visible : Visibility.Collapsed;
        notificationUpdate.IsEnabled = !controller.DownloadingUpdate;
    }

    private void RenderNewsContent()
    {
        if (newsContent == null || currentPage != "Notifications") return;
        renderedSafeSecurityRelease = controller.SafeSecurityReleaseAvailable;
        newsContent.Children.Clear();
        if (newsStatusText != null)
        {
            bool failedManualCheck = controller.NewsStatus == L.T("Could not check for notifications. Showing saved announcements.");
            newsStatusText.Text = !controller.CheckingNews && failedManualCheck ? controller.NewsStatus : "";
            newsStatusText.Visibility = newsStatusText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        if (newsCheckButton != null)
        {
            newsCheckButton.IsEnabled = !controller.CheckingNews;
            newsCheckButton.Content = Ui.IconLabel("Refresh", L.T(controller.CheckingNews ? "Checking notifications…" : "Check for notifications"), 16, textSize: 13);
        }
        RefreshNotificationUpdate();
        var security = controller.ActiveSecurityAlert;
        if (security != null) newsContent.Children.Add(NewsCard(security, urgent: true));
        var ordinary = controller.NewsItems.Where(item => !item.IsSecurity).ToArray();
        if (ordinary.Length == 0 && security == null)
            newsContent.Children.Add(Ui.Card(Ui.Text(L.T("No announcements yet. Check again later."), 13, muted: true), 18));
        foreach (var item in ordinary) newsContent.Children.Add(NewsCard(item, urgent: false));
    }
    private FrameworkElement NewsCard(Announcement item, bool urgent)
    {
        var body = new StackPanel();
        var severity = NotificationSurface.Severity(NotificationSurface.AnnouncementKind(item.Kind));
        var status = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Ui.Icon(severity.Icon, 15);
        icon.Margin = new Thickness(0, 0, 6, 0);
        icon.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, severity.Brush);
        status.Children.Add(icon);
        var label = Ui.Text(L.T(severity.Label), 12, true);
        label.SetResourceReference(TextBlock.ForegroundProperty, severity.Brush);
        status.Children.Add(label);
        var date = Ui.Text(item.PublishedUtc.ToLocalTime().ToString("d", L.Culture), 12, muted: true);
        date.Margin = new Thickness(10, 0, 0, 0);
        status.Children.Add(date);
        body.Children.Add(status);
        void OpenLink(Uri uri) => controller.OpenUpdateLink(uri);
        var title = Ui.Text(item.LocalTitle, 17, true);
        NewsContent.Format(title, OpenLink);
        title.TextWrapping = TextWrapping.Wrap;
        title.Margin = new Thickness(0, 7, 0, 6); body.Children.Add(title);
        var message = Ui.Text(item.LocalMessage, 14);
        message.LineHeight = 21;
        NewsContent.Format(message, OpenLink);
        body.Children.Add(message);
        if (urgent)
        {
            var detail = Ui.Text(controller.SafeSecurityReleaseAvailable
                ? L.T("A fixed update is ready. DesktopTools will ask before downloading or restarting.")
                : L.T("A fixed update is not available yet. Check for updates or read the details."), 12, muted: true);
            detail.TextWrapping = TextWrapping.Wrap; detail.Margin = new Thickness(0, 10, 0, 0); body.Children.Add(detail);
        }
        var actions = new WrapPanel();
        if (urgent)
            actions.Children.Add(Ui.Button(L.T(controller.SafeSecurityReleaseAvailable ? "Update" : "Check for updates"),
                () => { if (controller.SafeSecurityReleaseAvailable) _ = controller.BeginBackgroundUpdateAsync(); else _ = controller.CheckForUpdatesAsync(); }, true));
        if (item.Url != null && !item.Buttons.Any(b => b.Url == item.Url))
        {
            var details = Ui.Button(L.T("View details"), () => controller.OpenNewsLink(item));
            actions.Children.Add(details);
        }
        NewsContent.AddButtons(actions, item, OpenLink);
        if (actions.Children.Count > 0) body.Children.Add(actions);
        var card = Ui.Card(body, 18); card.Margin = new Thickness(0, 0, 0, 12);
        if (urgent) { card.SetResourceReference(Border.BackgroundProperty, "Field"); card.SetResourceReference(Border.BorderBrushProperty, "Warning"); card.BorderThickness = new Thickness(1); }
        return card;
    }
}
