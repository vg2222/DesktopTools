using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Shell;
using DesktopTools.Extras;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private const double DeskHeaderHeight = 64;
    private Grid? deskShellRoot;
    private Border? feedback;
    private string? feedbackMessage;
    private NotificationKind feedbackKind;
    private int feedbackCount;
    private double feedbackRemaining;
    private readonly System.Diagnostics.Stopwatch feedbackClock = new();

    private void RestartFeedback(double seconds)
    {
        feedbackRemaining = double.IsFinite(seconds) ? Math.Clamp(seconds, 3, 30) : 5;
        feedbackClock.Restart();
        feedbackTimer.Interval = TimeSpan.FromMilliseconds(200);
        feedbackTimer.Start();
    }
    private readonly System.Windows.Threading.DispatcherTimer feedbackTimer = new();

    internal void DismissFeedback(bool immediate = false)
    {
        feedbackTimer.Stop();
        feedbackClock.Stop();
        if (feedback is not { } active) return;
        feedback = null;
        if (immediate || !Motion.Enabled || !active.IsVisible)
        {
            if (active.Parent is Grid host) host.Children.Remove(active);
            return;
        }
        active.IsHitTestVisible = false;
        Motion.InAppToastExit(active, () =>
        {
            if (active.Parent is Grid host) host.Children.Remove(active);
        });
    }

    private Thickness FeedbackMargin() => new(24, DeskNavigationAtTop ? 60 : 14, 24, 0);

    internal static void ConfirmCopy(FrameworkElement source, string message)
    {
        if (source.IsVisible && Window.GetWindow(source) is MainWindow { IsActive: true, HasModal: false } host)
            host.ShowFeedback(message, host.controller.Settings.NotificationSeconds);
    }

    internal void ShowFeedback(string message, double seconds, NotificationKind kind = NotificationKind.Info)
    {
        if (feedback != null && feedbackMessage == message && feedbackKind == kind &&
            feedback.Child is Grid existing && existing.Children[1] is TextBlock label)
        {
            label.Text = message + "  \u00D7" + ++feedbackCount;
            AutomationProperties.SetName(feedback, label.Text);
            Motion.Transition(label);
            RestartFeedback(seconds);
            return;
        }
        DismissFeedback(immediate: true);
        feedbackMessage = message;
        feedbackKind = kind;
        feedbackCount = 1;
        var host = deskShellRoot ?? Content as Grid;
        if (host == null) return;
        // Clear any leftover exiting toast cards immediately so only one pill is ever shown.
        foreach (var stale in host.Children.OfType<Border>().Where(b => b.Name == "WorkspaceFeedback").ToArray())
            host.Children.Remove(stale);
        var card = NotificationSurface.CreateInAppToast(message, kind);
        feedback = card;
        card.Name = "WorkspaceFeedback";
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Top;
        card.Margin = FeedbackMargin();
        card.MaxWidth = 440;
        card.Cursor = Cursors.Hand;
        NoticeInteraction.Attach(card, () => DismissFeedback(), () => DismissFeedback());
        Grid.SetRow(card, host.RowDefinitions.Count > 1 ? 1 : 0);
        Panel.SetZIndex(card, 120);
        AutomationProperties.SetName(card, message);
        AutomationProperties.SetLiveSetting(card, kind == NotificationKind.Warning ? AutomationLiveSetting.Assertive : AutomationLiveSetting.Polite);
        host.Children.Add(card);
        Motion.InAppToastEnter(card);
        RestartFeedback(seconds);
    }
    private readonly Dictionary<string, TextBlock> deskNavLabels = [];
    private readonly List<Border> deskNavRules = [];
    internal static readonly (string Label, string Page, string Icon, bool StartsGroup)[] DeskTabs =
    [
        ("Home", "Home", "Home", false), ("Capture", "Capture tools", "Capture", true),
        ("Record", "Record", "Record", false), ("Files", "Files", "Folder", true),
        ("Favorites", "Edit favorites", "Star", false), ("All tools", "All tools", "Utilities", false),
        ("Screenshot library", "Screenshot library", "Image", false), ("Shortcuts", "Shortcuts", "Shortcuts", false),
        ("Media tools", "Media tools", "Video", false), ("Text tools", "Text tools", "Text", false),
        ("Presentation tools", "Presentation tools", "Present", false),
        ("Image Editor", "Tool:images", "Image", false), ("Video Editor", "Tool:video", "Video", false),
        ("QR Generator", "Tool:qr", "QR", false), ("Notes", "Tool:notes", "Notes", false),
        ("Step-by-step guide", "Tool:guide", "Image", false), ("Audio controls", "Tool:audio", "Audio", false),
        ("Local translation", "Tool:translate", "Translate", false), ("Teleprompter", "Tool:prompter", "Text", false),
        ("Desktop utilities", "Desktop utilities", "Utilities", false), ("Settings", "Settings", "Settings", false),
        ("Region capture", "Tool:capture", "Capture", false), ("Pin screenshot", "Tool:pin", "Pin", false),
        ("Screen drawing", "Tool:draw", "Pen", false), ("Laser pointer", "Tool:laser", "Laser", false),
        ("Cursor spotlight", "Tool:spotlight", "Spotlight", false), ("Freeze frame", "Tool:freeze", "Freeze", false),
        ("Screen eyedropper", "Tool:color", "Eyedropper", false), ("Scan screen text", "Tool:ocr", "Text", false),
        ("Text editor", "Tool:editor", "Text", false), ("Quick actions wheel", "Tool:wheel", "Utilities", false)
    ];
    private readonly Grid deskHome = new();
    private readonly ContourBorder deskPageFrame = new() { PanelShape = true };
    private readonly ContourBorder deskSearchFrame = new() { PanelShape = true, Visibility = Visibility.Collapsed };
    private readonly Grid searchShade = new() { Background = new SolidColorBrush(Color.FromArgb(154, 0, 0, 0)), Visibility = Visibility.Collapsed };
    private Button? searchLauncher;
    private IInputElement? priorSearchFocus;
    private readonly StackPanel deskSearchResults = new();
    private readonly ScrollViewer searchScroller = new();
    private readonly List<Button> searchTargets = [];
    private readonly StackPanel deskNavStrip = new();
    private readonly Border deskRail = new();
    private readonly List<Action> deskSearchRefreshers = [];
    private DashboardTool[] deskSearchMatches = [];
    private CaptureHistoryEntry[] deskCaptureMatches = [];

    private Grid BuildCaptureDeskShell()
    {
        var root = new Grid { ClipToBounds = true };
        deskShellRoot = root;
        root.SetResourceReference(Panel.BackgroundProperty, "BackdropBase");
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(DeskHeaderHeight) });
        root.RowDefinitions.Add(new RowDefinition());

        // Home already has live snow over the illustrated clock. Animating
        // the whole shell underneath it would repaint every translucent card.
        winterBackground = new Presentation.WinterBackdrop(() => controller.Settings.NewYearTheme,
            () => controller.Dark, () => Motion.Enabled && !winterOptions.Snow && !deskHome.IsVisible, .36);
        deskHome.IsVisibleChanged += (_, _) => winterBackground.Refresh();
        Grid.SetRowSpan(winterBackground, 2);
        root.Children.Add(winterBackground);

        var workspace = new DockPanel();
        workspace.Children.Add(BuildDeskRail());
        var body = new Grid { ClipToBounds = true };
        body.Children.Add(DeskMaterial());
        var layout = new Grid { Margin = new Thickness(21, 17, 21, 17), Resources = deskPageResources };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        body.Children.Add(layout);
        workspace.Children.Add(body);
        Grid.SetRow(workspace, 1);
        root.Children.Add(workspace);

        var notices = new StackPanel();
        newsHomeButton = Ui.Button(L.T("Notifications"), () => Navigate("Notifications"));
        newsHomeButton.Tag = "home-news";
        newsHomeButton.Margin = new Thickness(0, 0, 0, 10);
        notices.Children.Add(newsHomeButton);
        AddUpdateIndicator(notices);
        layout.Children.Add(notices);

        var content = new Grid { ClipToBounds = true };
        Grid.SetRow(content, 1);
        layout.Children.Add(content);
        content.Children.Add(deskHome);

        deskPageFrame.Child = scroller;
        deskPageFrame.CornerRadius = new CornerRadius(12);
        deskPageFrame.BorderThickness = new Thickness(1);
        deskPageFrame.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        deskPageFrame.SetResourceReference(Border.BackgroundProperty, "GlassSurface");
        content.Children.Add(deskPageFrame);
        content.Children.Add(deskToolHost);

        searchScroller.Content = deskSearchResults;
        searchScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        searchScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        searchScroller.Padding = new Thickness(16, 12, 16, 16);
        searchScroller.SetResourceReference(StyleProperty, "PageScroller");
        SmoothScroll.Enable(searchScroller);
        var palette = new DockPanel();
        var input = new DockPanel { Margin = new Thickness(16, 16, 16, 0) };
        var dismiss = Ui.Button(L.T("Close"), CloseSearch, ButtonKind.Ghost);
        dismiss.Content = Ui.Shortcut("Esc");
        dismiss.Padding = new Thickness(4);
        dismiss.Margin = new Thickness(8, 0, 0, 0);
        Ui.Tip(dismiss, L.T("Close"));
        DockPanel.SetDock(dismiss, Dock.Right);
        input.Children.Add(dismiss);
        input.Children.Add(BuildDeskSearch());
        DockPanel.SetDock(input, Dock.Top);
        palette.Children.Add(input);
        palette.Children.Add(searchScroller);
        deskSearchFrame.Child = palette;
        deskSearchFrame.MaxWidth = 640;
        deskSearchFrame.MaxHeight = 500;
        // Keep the search field still as results shrink to a single match.
        deskSearchFrame.VerticalAlignment = VerticalAlignment.Top;
        searchShade.SizeChanged += (_, e) => deskSearchFrame.Margin = new Thickness(
            32, Math.Clamp(Math.Round(e.NewSize.Height * .13), 32, 132), 32, 24);
        deskSearchFrame.SetResourceReference(Border.BackgroundProperty, "Surface");
        KeyboardNavigation.SetTabNavigation(deskSearchFrame, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(deskSearchFrame, KeyboardNavigationMode.Cycle);
        deskSearchFrame.CornerRadius = new CornerRadius(18);
        deskSearchFrame.BorderThickness = new Thickness(1);
        deskSearchFrame.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        readingHeader = BuildDeskHeader();
        root.Children.Add(readingHeader);
        searchShade.Children.Add(deskSearchFrame);
        searchShade.PreviewKeyDown += SearchArrowKey;
        searchShade.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource != searchShade) return;
            CloseSearch();
            e.Handled = true;
        };
        Grid.SetRowSpan(searchShade, 2);
        WindowChrome.SetIsHitTestVisibleInChrome(searchShade, true);
        root.Children.Add(searchShade);
        feedbackTimer.Tick += (_, _) =>
        {
            double elapsed = feedbackClock.Elapsed.TotalSeconds;
            feedbackClock.Restart();
            if (feedback == null || feedback.IsMouseOver || feedback.IsMouseCaptured) return;
            feedbackRemaining -= elapsed;
            if (feedbackRemaining <= 0) DismissFeedback();
        };
        IsVisibleChanged += (_, _) => { if (!IsVisible) DismissFeedback(immediate: true); };
        Closed += (_, _) => DismissFeedback(immediate: true);
        return root;
    }

    private FrameworkElement BuildDeskHeader()
    {
        var bar = new Grid { Margin = new Thickness(21, 0, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var identity = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var logo = Ui.AppMark(23, "DeskText", "DeskLogoShade");
        logo.Margin = new Thickness(0, 0, 11, 0);
        identity.Children.Add(logo);
        var brandLabel = DeskText("DesktopTools", 21, bold: true); brandLabel.FontWeight = FontWeights.Bold;
        identity.Children.Add(brandLabel);
        identity.IsHitTestVisible = false;
        bar.Children.Add(identity);
        string prompt = L.T("Search tools, captures, and commands");
        searchLauncher = DeskButton(prompt, OpenSearch);
        searchLauncher.Margin = new Thickness(24, 0, 24, 0);
        searchLauncher.MaxWidth = 620;
        searchLauncher.Height = 40;
        searchLauncher.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        searchLauncher.SetResourceReference(BackgroundProperty, "Field");
        var searchRow = new DockPanel();
        var shortcut = Ui.Shortcut("Ctrl+K");
        DockPanel.SetDock(shortcut, Dock.Right);
        searchRow.Children.Add(shortcut);
        searchRow.Children.Add(DeskIcon("Search", 15, "DeskMuted"));
        var label = DeskText(prompt, 14, muted: true);
        label.Margin = new Thickness(10, 0, 8, 0);
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        searchRow.Children.Add(label);
        searchLauncher.Content = searchRow;
        AddDeskColumn(bar, searchLauncher, 1);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var bell = DeskButton(L.T("Notifications"));
        bell.Click += (_, _) => ToggleNewsPreview(bell);
        bell.Tag = "desk-notifications";
        var bellIcon = new Grid { Width = 26, Height = 26 };
        bellIcon.Children.Add(DeskIcon("Notifications", 20));
        newsBadge = new Border
        {
            Width = 11, Height = 11, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = false, Visibility = Visibility.Collapsed
        };
        newsBadge.SetResourceReference(Border.BorderBrushProperty, "DeskShell");
        bellIcon.Children.Add(newsBadge);
        bell.Content = bellIcon;
        bell.Width = bell.Height = 40;
        bell.Padding = new Thickness(0);
        bell.Margin = new Thickness(6, 0, 8, 0);
        Ui.Tip(bell, L.T("Notifications"));
        actions.Children.Add(bell);
        actions.Children.Add(DeskHeaderRule());

        var settings = DeskAction("Settings", () => NavigateFromDesk("Settings"), "Settings", size: 14);
        settings.Tag = "desk-settings";
        settings.Height = 40;
        settings.Padding = new Thickness(9, 0, 9, 0);
        settings.Margin = new Thickness(8, 0, 4, 0);
        actions.Children.Add(settings);
        var more = DeskButton(L.T("More options"));
        more.Tag = "desk-menu";
        more.Content = DeskIcon("More", 18);
        more.Width = more.Height = 38;
        more.Padding = new Thickness(0);
        more.Margin = new Thickness(0, 0, 10, 0);
        more.Click += (_, _) => OpenDeskMenu(more);
        actions.Children.Add(more);

        AddDeskColumn(bar, actions, 2);
        AddDeskColumn(bar, BuildDeskCaption(), 3);

        var frame = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1) };
        frame.SetResourceReference(Border.BackgroundProperty, "DeskTopBar");
        frame.SetResourceReference(Border.BorderBrushProperty, "DeskRule");
        return frame;
    }

    private FrameworkElement BuildDeskRail()
    {
        foreach (var (label, route, icon, _) in DeskTabs)
        {
            var button = DeskButton(L.T(label), () =>
            {
                if (currentPage == "SidebarEditor" && route != "Home") return;
                if (route == "Record") controller.OpenScreenRecorder();
                else if (route == "Files") controller.OpenFileShelf();
                else if (route.StartsWith("Tool:", StringComparison.Ordinal))
                {
                    var tool = DashboardTools().Single(t => t.Id == route[5..]);
                    if (tool.Enabled()) tool.Launch(); else NavigateFromDesk(tool.Settings);
                }
                else NavigateFromDesk(route);
            });
            button.Tag = "nav-" + route;
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(DeskIcon(icon, 19));
            var text = DeskNavText(L.T(label)); text.Margin = new Thickness(11, 0, 0, 0);
            deskNavLabels.Add(route, text); row.Children.Add(text); button.Content = row;
            DesignTokens.SetButtonRadius(button, new CornerRadius(11));
            navigation.Add(route, button);
        }
        BuildRailLayout();
        deskRail.Tag = "desk-navigation";
        deskRail.SetResourceReference(Border.BackgroundProperty, "DeskNavigationSurface");
        deskRail.SetResourceReference(Border.BorderBrushProperty, "DeskRule");
        SizeChanged += (_, _) => FitDeskRail();
        FitDeskRail();
        return deskRail;
    }

    private bool DeskNavigationAtTop => currentPage != "SidebarEditor" && controller.Settings.NavigationLayout == "Top bar";
    private (bool Top, bool Compact, bool Editor, bool Tight)? fittedRailMode;
    private void SyncNavigationFromSettings()
    {
        if (fittedRailMode is { } mode && mode.Top != DeskNavigationAtTop)
            UpdateDeskNavigation();
        else
            FitDeskRail();
    }

    private void FitDeskRail(bool force = false)
    {
        bool top = DeskNavigationAtTop;
        bool editor = currentPage == "SidebarEditor";
        // Use the window width so the presence of a scrollbar cannot change this decision.
        bool narrow = (ActualWidth > 0 ? ActualWidth : Width) < 1000;
        bool compact = !editor && !top && narrow;
        bool tight = top && narrow;
        var mode = (top, compact, editor, tight);
        if (!force && fittedRailMode == mode) return;
        fittedRailMode = mode;
        DockPanel.SetDock(deskRail, top ? Dock.Top : Dock.Left);
        deskRail.Width = top ? double.NaN : compact ? 64 : editor ? 252 : 218;
        FitRailLayout(top, compact);
        deskRail.BorderThickness = top ? new Thickness(0, 0, 0, 1) : new Thickness(0);
        deskNavStrip.Margin = top ? new Thickness(12, 6, 12, 6) : new Thickness(9, 20, 10, 12);
        deskNavStrip.HorizontalAlignment = top ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        deskNavStrip.Orientation = top ? Orientation.Horizontal : Orientation.Vertical;
        foreach (var (_, route, _, _) in DeskTabs)
        {
            deskNavLabels[route].Margin = new Thickness(tight ? 6 : 11, 0, 0, 0);
            deskNavLabels[route].Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            var button = navigation[route];
            button.Cursor = editor && route != "Home" ? Cursors.SizeAll : Cursors.Hand;
            button.Margin = top ? new Thickness(2, 0, 2, 0) : new Thickness(0, 0, 0, 4);
            double padding = tight ? 6 : compact ? 8 : 13;
            button.Padding = new Thickness(padding, 4, padding, 4);
            button.HorizontalContentAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            button.MinHeight = top ? 38 : 43;
        }
        foreach (var divider in deskNavRules)
        {
            divider.Width = top ? 1 : double.NaN;
            divider.Height = top ? 20 : 1;
            divider.Margin = top ? new Thickness(tight ? 4 : 8, 0, tight ? 4 : 8, 0) : new Thickness(9, 5, 9, 9);
        }
        if (feedback != null) feedback.Margin = FeedbackMargin();
    }

    private FrameworkElement BuildDeskCaption()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
        var divider = DeskHeaderRule();
        divider.Margin = new Thickness(0, 0, 2, 0);
        row.Children.Add(divider);
        var minimize = Caption("Minimize", "Minimize", () => DesktopTools.Native.NativeWindowService.Minimize(this));
        var maximize = Caption("Maximize or restore", "Maximize", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        var close = Caption("Close to system tray", "Close", CloseToTray);
        StateChanged += (_, _) => maximize.Content = WindowState == WindowState.Maximized
            ? DeskIcon("Window", 12)
            : DeskIcon("Maximize", 12);
        row.Children.Add(minimize);
        row.Children.Add(maximize);
        row.Children.Add(close);
        return row;

        Button Caption(string title, string icon, Action click)
        {
            var button = DeskButton(L.T(title), click);
            button.Width = 44;
            button.Height = DeskHeaderHeight - 1;
            button.Padding = new Thickness(0);
            button.Content = DeskIcon(icon, 12.5);
            DesignTokens.SetButtonRadius(button, new CornerRadius(0));
            Ui.Tip(button, L.T(title));
            return button;
        }
    }

    private FrameworkElement BuildDeskSearch()
    {
        var field = new Grid { Height = 42, VerticalAlignment = VerticalAlignment.Center };
        var search = new TextBox { Tag = "desk-search" };
        dashboardSearch = search;
        search.SetResourceReference(StyleProperty, "DeskSearch");
        WindowChrome.SetIsHitTestVisibleInChrome(search, true);
        AutomationProperties.SetName(search, L.T("Search tools, captures, and commands"));
        field.Children.Add(search);
        var icon = DeskIcon("Search", 14, "DeskMuted");
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(13, 0, 0, 0);
        icon.IsHitTestVisible = false;
        field.Children.Add(icon);
        var hint = DeskText(L.T("Search tools, captures, and commands"), 15, muted: true);
        hint.Margin = new Thickness(38, 0, 10, 0);
        hint.IsHitTestVisible = false;
        hint.TextWrapping = TextWrapping.NoWrap;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        field.Children.Add(hint);
        Motion.FieldFeedback(search, hint);
        var clear = DeskButton(L.T("Clear search"), () => { search.Clear(); search.Focus(); });
        clear.Width = 26;
        clear.Height = 26;
        clear.Padding = new Thickness(0);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.Margin = new Thickness(0, 0, 4, 0);
        clear.Content = DeskIcon("Close", 11, "DeskMuted");
        clear.Visibility = Visibility.Collapsed;
        clear.Tag = "search-clear-home";
        DesignTokens.SetButtonRadius(clear, new CornerRadius(6));
        Ui.Tip(clear, L.T("Clear search"));
        field.Children.Add(clear);
        search.TextChanged += (_, _) =>
        {
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (search.Text.Length != 0 && !searchShade.IsVisible) { OpenSearch(); return; }
            UpdateDeskSearch(typing: true);
        };
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            if (deskSearchMatches.FirstOrDefault(t => t.Enabled()) is { } tool) { CloseSearch(); tool.Launch(); }
            else if (deskCaptureMatches.FirstOrDefault() is { } capture) OpenSearchCapture(capture);
            else return;
            e.Handled = true;
        };
        var host = new Border { Child = field, Tag = field, VerticalAlignment = VerticalAlignment.Center };
        return host;
    }

    private void SearchArrowKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Up or Key.Down) || Keyboard.Modifiers != ModifierKeys.None || dashboardSearch == null) return;
        // Navigate commands and captures in display order. Tab still reaches
        // the adjacent settings, favorite, clear, and dismiss controls.
        int index = Keyboard.FocusedElement is Button button ? searchTargets.IndexOf(button) : -1;
        if (index < 0 && !dashboardSearch.IsKeyboardFocused) return;
        int step = e.Key == Key.Down ? 1 : -1;
        if (index == -1 && step < 0) index = searchTargets.Count;
        for (index += step; index >= 0 && index < searchTargets.Count; index += step)
        {
            var target = searchTargets[index];
            if (!target.IsEnabled || !target.IsVisible) continue;
            if (!target.Focus()) continue;
            target.BringIntoView();
            e.Handled = true;
            return;
        }
        e.Handled = dashboardSearch.Focus();
    }

    private void OpenSearch()
    {
        if (searchShade.Visibility != Visibility.Visible)
        {
            priorSearchFocus = Keyboard.FocusedElement;
            deskSearchFrame.Visibility = searchShade.Visibility = Visibility.Visible;
            UpdateDeskSearch();
            if (searchShade.Background is SolidColorBrush shade && !shade.IsFrozen)
            {
                if (Motion.Enabled) Motion.ModalBackdropEnter(shade);
                else shade.BeginAnimation(Brush.OpacityProperty, null);
            }
            Motion.SearchEntrance(deskSearchFrame);
        }
        dashboardSearch?.Focus();
        dashboardSearch?.SelectAll();
    }

    private void CloseSearch()
    {
        if (searchShade.Visibility != Visibility.Visible) return;
        deskSearchFrame.Visibility = searchShade.Visibility = Visibility.Collapsed;
        Motion.ResetSearchEntrance(deskSearchFrame);
        dashboardSearch?.Clear();
        UpdateDeskSearch();
        if (priorSearchFocus is UIElement { IsVisible: true } element) element.Focus();
        else searchLauncher?.Focus();
        priorSearchFocus = null;
    }

    private void UpdateDeskContent()
    {
        deskHome.Visibility = currentPage == "Home" ? Visibility.Visible : Visibility.Collapsed;
        deskPageFrame.Visibility = currentPage != "Home" && !IsToolWorkspace ? Visibility.Visible : Visibility.Collapsed;
        deskToolHost.Visibility = IsToolWorkspace ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool showingDefaultTools;

    private void UpdateDeskSearch(bool typing = false)
    {
        string query = dashboardSearch?.Text.Trim() ?? "";
        void ClearRows()
        {
            deskSearchResults.Children.Clear();
            searchTargets.Clear();
            deskSearchRefreshers.Clear();
        }
        if (searchShade.Visibility != Visibility.Visible)
        {
            ClearRows();
            Motion.SearchResultsChanged(deskSearchResults, false);
            deskSearchMatches = [];
            deskCaptureMatches = [];
            return;
        }
        SmoothScroll.ScrollToOffset(searchScroller, 0);
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var matches = DashboardTools().Where(t =>
        {
            var terms = $"{t.Title} {L.T(t.Title)} {t.Group} {L.T(t.Group)} {t.Detail} {L.T(t.Detail)}";
            return words.All(word => terms.Contains(word, StringComparison.CurrentCultureIgnoreCase));
        }).OrderByDescending(t => L.T(t.Title).StartsWith(query, StringComparison.CurrentCultureIgnoreCase))
          .ThenByDescending(t => controller.Settings.HomeFavorites.Contains(t.Id)).Take(query.Length == 0 ? 5 : 40).ToArray();
        CaptureHistoryEntry[] capturesFound = query.Length == 0 ? [] : controller.CaptureHistory.Entries.Where(entry =>
            DeskCaptureMetadata(entry).Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        if (typing && showingDefaultTools == (query.Length == 0) &&
            matches.Select(tool => tool.Id).SequenceEqual(deskSearchMatches.Select(tool => tool.Id)) &&
            capturesFound.SequenceEqual(deskCaptureMatches)) return;

        showingDefaultTools = query.Length == 0;
        deskSearchMatches = matches;
        deskCaptureMatches = capturesFound;
        ClearRows();
        Motion.SearchResultsChanged(deskSearchResults, typing);
        if (deskSearchMatches.Length != 0 || deskCaptureMatches.Length != 0)
        {
            var heading = Ui.Text(L.T(query.Length == 0 ? "Tools" : "Search results"), 13, true, muted: true);
            heading.Margin = new Thickness(4, 0, 0, 4);
            deskSearchResults.Children.Add(heading);
            foreach (var tool in deskSearchMatches)
                deskSearchResults.Children.Add(DashboardRow(tool with { Launch = () => { CloseSearch(); tool.Launch(); } },
                    deskSearchRefreshers, searchTargets));
            if (deskCaptureMatches.Length != 0)
            {
                var captures = DeskText(L.T("Recent captures"), 13, bold: true, muted: true); captures.Margin = new Thickness(4, 14, 0, 4);
                deskSearchResults.Children.Add(captures);
                deskSearchResults.Children.Add(CaptureTiles(deskCaptureMatches, searchTargets));
            }
            return;
        }
        var empty = Ui.SearchEmptyState(L.T("No tools found"), L.T("Check the spelling or choose another category."));
        empty.Tag = "search-empty-home";
        deskSearchResults.Children.Add(empty);
    }

    private void OpenSearchCapture(CaptureHistoryEntry entry)
    {
        CloseSearch();
        controller.OpenRecentCapture(entry);
    }

    private void RefreshDeskSearchState()
    {
        foreach (var refresh in deskSearchRefreshers) refresh();
    }

    private void NavigateFromDesk(string destination)
    {
        CloseSearch();
        Navigate(destination);
    }

    private string? ActiveDeskRoute()
    {
        if (navigation.TryGetValue(currentPage, out var link) && link.Parent != null) return currentPage;
        if (IsToolWorkspace)
        {
            string? pinned = currentPage switch
            {
                "Workspace:Recorder" => "Record",
                "Workspace:Images" => "Tool:images", "Workspace:Video" => "Tool:video",
                "Workspace:Text" => "Tool:translate", "Workspace:StepGuide" => "Tool:guide",
                "Workspace:QR" => "Tool:qr", "Workspace:Files" => "Files",
                "Workspace:Notes" => "Tool:notes", "Workspace:Audio" => "Tool:audio", _ => null
            };
            if (pinned != null && navigation[pinned].Parent != null) return pinned;
            return DeskNavigationAtTop ? "All tools" : null;
        }
        if (currentPage == "Screenshot library") return "Home";
        if (currentPage == "Capture") return "Capture tools";
        if (DashboardGroups.Contains(currentPage) || currentPage.StartsWith("Feature:", StringComparison.Ordinal) || AidNames.Contains(currentPage)) return "All tools";
        return null;
    }

    private Button? lastRailSelection;
    private void UpdateDeskNavigation()
    {
        string? active = ActiveDeskRoute();
        var next = active == null ? null : navigation.GetValueOrDefault(active);
        if (Motion.Enabled && next is { IsVisible: true } && lastRailSelection is { IsVisible: true } previous &&
            previous != next && next.Template?.FindName("SelectionPlate", next) is Border plate)
        {
            Motion.Transition(plate);
        }
        lastRailSelection = next;
        foreach (var button in railFooter.Children.OfType<Button>())
        {
            bool selected = Equals(button.Tag, "recent-" + currentPage);
            AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
            if (selected) button.SetResourceReference(BackgroundProperty, "DeskSelected");
            else button.Background = Brushes.Transparent;
        }
        foreach (var (label, route, _, _) in DeskTabs)
        {
            var button = navigation[route];
            bool selected = route == active;
            var text = deskNavLabels[route]; text.Text = L.T(label);
            text.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            AutomationProperties.SetName(button, text.Text);
            AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
            Motion.Retarget(text, OpacityProperty, selected ? 1 : .9, Motion.HoverDuration, Motion.Enabled && text.IsLoaded);
            Motion.Retarget(button, Motion.NavigationFillProperty, selected ? 1 : 0, Motion.IndicatorDuration,
                Motion.Enabled && button.IsVisible, Motion.InOut);
        }
        FitDeskRail();
    }

    private void OpenDeskMenu(Button anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom, MinWidth = 210 };
        menu.Resources.MergedDictionaries.Add(deskPageResources);
        void Page(string label, string route, string icon) => Add(menu.Items, label, icon, () => NavigateFromDesk(route));
        Page("Capture behavior", "Capture", "Capture");
        Add(menu.Items, "Left sidebar", "Pen", () => NavigateFromDesk("SidebarEditor")).Tag = "edit-navigation";
        Page("Shortcuts", "Shortcuts", "Shortcuts");
        menu.Items.Add(new Separator());
        Page("About", "About", "About");
        Add(menu.Items, "Support", "Star", () => controller.OpenUpdateLink(SupportPage)).Tag = "desk-menu-support";
        menu.Opened += (_, _) => Motion.PopupEntrance(menu.Template?.FindName("MenuSurface", menu) as FrameworkElement);
        anchor.ContextMenu = menu;
        menu.IsOpen = true;

        static MenuItem Add(ItemCollection items, string label, string icon, Action click)
        {
            var item = new MenuItem { Header = L.T(label), Icon = DeskIcon(icon, 14, "DeskMuted") };
            item.Click += (_, _) => click();
            items.Add(item);
            return item;
        }
    }

    private static TextBlock DeskNavText(string value)
    {
        var text = DeskText(value, 15);
        text.Opacity = .72;
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.TextAlignment = TextAlignment.Center;
        return text;
    }

    private static Border DeskHeaderRule()
    {
        var rule = new Border { Width = 1, Height = 18, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
        rule.SetResourceReference(Border.BackgroundProperty, "DeskRule");
        return rule;
    }

    private static Grid DeskMaterial()
    {
        var material = new Grid { IsHitTestVisible = false };
        var halo = new Border();
        halo.SetResourceReference(Border.BackgroundProperty, "DeskHalo");
        material.Children.Add(halo);
        return material;
    }

    private static TextBlock DeskText(string value, double size, bool bold = false, bool muted = false)
    {
        var text = Ui.Text(value, size, bold);
        text.SetResourceReference(TextBlock.ForegroundProperty, muted ? "DeskMuted" : "DeskText");
        return text;
    }

    private static FrameworkElement DeskIcon(string name, double size, string brush = "DeskText")
    {
        var icon = Ui.Icon(name, size);
        icon.SetResourceReference(Shape.FillProperty, brush);
        return icon;
    }

    private static Button DeskButton(string label, Action? action = null)
    {
        var button = new Button();
        button.SetResourceReference(StyleProperty, "DeskButton");
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        AutomationProperties.SetName(button, label);
        Motion.ButtonFeedback(button);
        if (action != null) button.Click += (_, _) => action();
        return button;
    }

    private static void AddDeskColumn(Grid grid, UIElement child, int column)
    {
        Grid.SetColumn(child, column);
        grid.Children.Add(child);
    }
}
