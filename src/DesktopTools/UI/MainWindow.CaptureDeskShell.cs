using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using System.Windows.Shell;
using System.Windows.Threading;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private const double DeskHeaderHeight = 46;
    private const double DeskIndicatorWidth = 24;
    private static readonly (string Label, string Page)[] DeskTabs =
    [
        ("Home", "Home"), ("Capture", "Capture tools"), ("Present", "Presentation tools"),
        ("Media", "Media tools"), ("Text", "Text tools"), ("Utilities", "Desktop utilities")
    ];
    private readonly Grid deskHome = new();
    private readonly Border deskPageFrame = new();
    private readonly Border deskSearchFrame = new();
    private readonly StackPanel deskSearchResults = new();
    private readonly Grid deskNavigation = new();
    private readonly Border deskIndicator = new() { Width = DeskIndicatorWidth, Height = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
    private readonly TranslateTransform deskIndicatorOffset = new();
    private readonly ScaleTransform deskIndicatorScale = new(1, 1);
    private readonly List<Action> deskSearchRefreshers = [];
    private DashboardTool[] deskSearchMatches = [];
    private bool deskIndicatorPending;

    private Grid BuildCaptureDeskShell()
    {
        var root = new Grid { ClipToBounds = true };
        root.SetResourceReference(Panel.BackgroundProperty, "DeskShell");
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(DeskHeaderHeight) });
        root.RowDefinitions.Add(new RowDefinition());

        var body = new Grid { ClipToBounds = true };
        body.Children.Add(DeskMaterial());
        var layout = new Grid { Margin = new Thickness(15, 15, 15, 15), Resources = deskPageResources };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        body.Children.Add(layout);
        Grid.SetRow(body, 1);
        root.Children.Add(body);

        var notices = new StackPanel();
        newsHomeButton = Ui.Button(L.T("News"), () => Navigate("News"));
        newsHomeButton.Tag = "home-news";
        newsHomeButton.Margin = new Thickness(0, 0, 0, 7);
        notices.Children.Add(newsHomeButton);
        AddUpdateIndicator(notices);
        layout.Children.Add(notices);

        var content = new Grid();
        Grid.SetRow(content, 1);
        layout.Children.Add(content);
        content.Children.Add(deskHome);
        deskPageFrame.Child = scroller;
        deskPageFrame.CornerRadius = new CornerRadius(10);
        deskPageFrame.BorderThickness = new Thickness(1);
        deskPageFrame.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        deskPageFrame.SetResourceReference(Border.BackgroundProperty, "GlassSurface");
        content.Children.Add(deskPageFrame);

        var searchScroller = new ScrollViewer
        {
            Content = deskSearchResults, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(20, 17, 20, 20)
        };
        searchScroller.SetResourceReference(StyleProperty, "PageScroller");
        SmoothScroll.Enable(searchScroller);
        deskSearchFrame.Child = searchScroller;
        deskSearchFrame.CornerRadius = new CornerRadius(10);
        deskSearchFrame.BorderThickness = new Thickness(1);
        deskSearchFrame.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        deskSearchFrame.SetResourceReference(Border.BackgroundProperty, "GlassSurface");
        content.Children.Add(deskSearchFrame);
        root.Children.Add(BuildDeskHeader());
        return root;
    }

    private FrameworkElement BuildDeskHeader()
    {
        var bar = new Grid { Margin = new Thickness(15, 0, 3, 0) };
        for (int i = 0; i < 6; i++) bar.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 11, 0) };
        var logo = Ui.AppMark(25, "DeskText", "DeskLogoShade");
        logo.Margin = new Thickness(0, 0, 9, 0);
        brand.Children.Add(logo);
        brand.Children.Add(DeskText("DesktopTools", 14, bold: true));
        bar.Children.Add(brand);
        AddDeskColumn(bar, DeskHeaderRule(), 1);

        deskNavigation.MaxWidth = 535;
        for (int i = 0; i < DeskTabs.Length; i++)
        {
            var (label, route) = DeskTabs[i];
            deskNavigation.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var button = DeskButton(L.T(label), () => NavigateFromDesk(route));
            button.Tag = "nav-" + route;
            button.Content = DeskNavText(L.T(label));
            button.Padding = new Thickness(3, 0, 3, 0);
            button.Margin = new Thickness(0, 2, 0, 3);
            DesignTokens.SetButtonRadius(button, new CornerRadius(4));
            Ui.Tip(button, L.T(label));
            navigation.Add(route, button);
            AddDeskColumn(deskNavigation, button, i);
        }
        deskIndicator.SetResourceReference(Border.BackgroundProperty, "DeskText");
        var indicatorTransform = new TransformGroup();
        indicatorTransform.Children.Add(deskIndicatorScale);
        indicatorTransform.Children.Add(deskIndicatorOffset);
        deskIndicator.RenderTransform = indicatorTransform;
        deskIndicator.Opacity = 0;
        Grid.SetColumnSpan(deskIndicator, DeskTabs.Length);
        deskNavigation.Children.Add(deskIndicator);
        deskNavigation.SizeChanged += (_, _) => QueueDeskIndicator();
        bar.Children.Add(deskNavigation);
        Grid.SetColumn(deskNavigation, 2);
        deskNavigation.HorizontalAlignment = HorizontalAlignment.Left;
        bar.SizeChanged += (_, _) => deskNavigation.Width = Math.Min(535, Math.Max(0, bar.ColumnDefinitions[2].ActualWidth));

        var menu = DeskButton(L.T("More options"));
        menu.Tag = "desk-menu";
        var menuIcon = new Grid();
        menuIcon.Children.Add(DeskIcon("More", 16));
        newsBadge = new Border { Width = 5, Height = 5, CornerRadius = new CornerRadius(3),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 3, 5, 0), IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        menuIcon.Children.Add(newsBadge);
        menu.Content = menuIcon;
        menu.Width = 32;
        menu.Height = 30;
        menu.Padding = new Thickness(0);
        Ui.Tip(menu, L.T("More options"));
        menu.Click += (_, _) => OpenDeskMenu(menu);
        AddDeskColumn(bar, menu, 3);
        AddDeskColumn(bar, BuildDeskSearch(), 4);
        AddDeskColumn(bar, BuildDeskCaption(), 5);

        var frame = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1) };
        frame.SetResourceReference(Border.BackgroundProperty, "DeskHeader");
        frame.SetResourceReference(Border.BorderBrushProperty, "DeskRule");
        return frame;
    }

    private FrameworkElement BuildDeskCaption()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch, Margin = new Thickness(3, 0, 0, 0) };
        var minimize = Caption("Minimize", "Minimize", () => WindowState = WindowState.Minimized);
        var maximize = Caption("Maximize or restore", "Maximize", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized);
        var close = Caption("Close to system tray", "Close", CloseToTray);
        StateChanged += (_, _) => maximize.Content = WindowState == WindowState.Maximized
            ? DeskRestoreIcon()
            : DeskIcon("Maximize", 13);
        row.Children.Add(minimize);
        row.Children.Add(maximize);
        row.Children.Add(close);
        return row;

        Button Caption(string title, string icon, Action click)
        {
            var button = DeskButton(L.T(title), click);
            button.Width = 36;
            button.Padding = new Thickness(0);
            button.Content = DeskIcon(icon, 14);
            DesignTokens.SetButtonRadius(button, new CornerRadius(0));
            Ui.Tip(button, L.T(title));
            return button;
        }
    }

    private FrameworkElement BuildDeskSearch()
    {
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var divider = DeskHeaderRule();
        DockPanel.SetDock(divider, Dock.Left);
        row.Children.Add(divider);
        var field = new Grid { Width = 142, Height = 32, Margin = new Thickness(1, 0, 2, 0) };
        var search = new TextBox { Tag = "desk-search" };
        dashboardSearch = search;
        search.SetResourceReference(StyleProperty, "DeskSearch");
        WindowChrome.SetIsHitTestVisibleInChrome(search, true);
        AutomationProperties.SetName(search, L.T("Find a tool"));
        field.Children.Add(search);
        var icon = DeskIcon("Search", 15, "DeskMuted");
        icon.HorizontalAlignment = HorizontalAlignment.Left;
        icon.Margin = new Thickness(8, 0, 0, 0);
        field.Children.Add(icon);
        var hint = DeskText(L.T("Find a tool"), 13, muted: true);
        hint.Margin = new Thickness(30, 0, 6, 0);
        hint.IsHitTestVisible = false;
        hint.TextWrapping = TextWrapping.NoWrap;
        hint.TextTrimming = TextTrimming.CharacterEllipsis;
        field.Children.Add(hint);
        Motion.FieldFeedback(search, hint);
        var clear = DeskButton(L.T("Clear search"), () => { search.Clear(); search.Focus(); });
        clear.Width = 26;
        clear.Height = 28;
        clear.Padding = new Thickness(0);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.Margin = new Thickness(0, 0, 1, 0);
        clear.Content = DeskIcon("Close", 12, "DeskMuted");
        clear.Visibility = Visibility.Collapsed;
        clear.Tag = "search-clear-home";
        Ui.Tip(clear, L.T("Clear search"));
        field.Children.Add(clear);
        search.TextChanged += (_, _) =>
        {
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            clear.Visibility = search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            UpdateDeskContent();
            UpdateDeskSearch();
        };
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || deskSearchMatches.FirstOrDefault(t => t.Enabled()) is not { } match) return;
            search.Clear();
            match.Launch();
            e.Handled = true;
        };
        row.Children.Add(field);
        return row;
    }

    private void UpdateDeskContent()
    {
        bool search = !string.IsNullOrWhiteSpace(dashboardSearch?.Text);
        bool enteringSearch = search && deskSearchFrame.Visibility != Visibility.Visible;
        deskSearchFrame.Visibility = search ? Visibility.Visible : Visibility.Collapsed;
        if (enteringSearch) Motion.Transition(deskSearchFrame);
        deskHome.Visibility = !search && currentPage == "Home" ? Visibility.Visible : Visibility.Collapsed;
        deskPageFrame.Visibility = !search && currentPage != "Home" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateDeskSearch()
    {
        string query = dashboardSearch?.Text.Trim() ?? "";
        deskSearchResults.Children.Clear();
        deskSearchRefreshers.Clear();
        deskSearchMatches = query.Length == 0 ? [] : DashboardTools().Where(t =>
            $"{t.Title} {L.T(t.Title)} {t.Group} {L.T(t.Group)} {t.Detail} {L.T(t.Detail)}".Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        if (query.Length == 0) return;
        foreach (var tool in deskSearchMatches)
            deskSearchResults.Children.Add(DashboardRow(tool with { Launch = () => { dashboardSearch?.Clear(); tool.Launch(); } }, deskSearchRefreshers));
        if (deskSearchResults.Children.Count != 0)
        {
            deskSearchResults.Children.Insert(0, Ui.Text(L.T("Search results"), 20, true));
            return;
        }
        var empty = Ui.SearchEmptyState(L.T("No tools found"), L.T("Check the spelling or choose another category."));
        empty.Tag = "search-empty-home";
        deskSearchResults.Children.Add(empty);
    }

    private void RefreshDeskSearchState()
    {
        foreach (var refresh in deskSearchRefreshers) refresh();
    }

    private void NavigateFromDesk(string destination)
    {
        dashboardSearch?.Clear();
        Navigate(destination);
    }

    private string? ActiveDeskRoute()
    {
        if (navigation.ContainsKey(currentPage)) return currentPage;
        if (currentPage.StartsWith("Feature:", StringComparison.Ordinal))
            return DashboardTools().FirstOrDefault(t => t.Settings == currentPage)?.Group;
        if (AidNames.Contains(currentPage) || currentPage is "Laser pointer" or "Cursor spotlight" or "Freeze frame" or "Draw")
            return "Presentation tools";
        return currentPage switch { "Screenshot library" or "Capture" => "Capture tools", "Utilities" => "Desktop utilities", _ => null };
    }

    private void UpdateDeskNavigation()
    {
        string? active = ActiveDeskRoute();
        foreach (var (label, route) in DeskTabs)
        {
            var button = navigation[route];
            var text = (TextBlock)button.Content;
            text.Text = L.T(label);
            AutomationProperties.SetName(button, text.Text);
            AutomationProperties.SetItemStatus(button, route == active ? L.T("Selected") : "");
            Motion.Retarget(text, OpacityProperty, route == active ? 1 : .79,
                Motion.HoverDuration, Motion.Enabled && text.IsLoaded);
            text.FontWeight = route == active ? FontWeights.SemiBold : FontWeights.Medium;
        }
        QueueDeskIndicator();
    }

    private void QueueDeskIndicator()
    {
        if (deskIndicatorPending) return;
        deskIndicatorPending = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            deskIndicatorPending = false;
            var route = ActiveDeskRoute();
            var target = route == null ? null : navigation[route];
            bool animate = Motion.Enabled && IsLoaded;
            if (target is { ActualWidth: > 8 })
            {
                bool slide = animate && deskIndicator.Opacity > .04;
                double width = target.ActualWidth - 8;
                double x = target.TranslatePoint(new Point(4, 0), deskNavigation).X;
                Motion.Retarget(deskIndicatorScale, ScaleTransform.ScaleXProperty, width / DeskIndicatorWidth,
                    Motion.IndicatorDuration, slide, Motion.InOut);
                Motion.Retarget(deskIndicatorOffset, TranslateTransform.XProperty, x,
                    Motion.IndicatorDuration, slide, Motion.InOut);
            }
            Motion.Retarget(deskIndicator, OpacityProperty, target == null ? 0 : 1, Motion.HoverDuration, animate);
        }));
    }

    private void OpenDeskMenu(Button anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom, MinWidth = 176 };
        void Page(string label, string route) => Add(menu.Items, label, () => NavigateFromDesk(route));
        Page("Settings", "Settings");
        Page("News", "News");
        Page("Capture behavior", "Capture");
        Page("Profiles", "Profiles");
        Page("Shortcuts", "Shortcuts");
        Page("Help", "Help");
        Page("About", "About");
        Add(menu.Items, "Support", () => controller.OpenUpdateLink(SupportPage)).Tag = "desk-menu-support";
        var favorites = new MenuItem { Header = L.T("Pinned tools") };
        var tools = DashboardTools().ToDictionary(t => t.Id);
        foreach (string id in controller.Settings.HomeFavorites)
            if (tools.TryGetValue(id, out var tool)) Add(favorites.Items, tool.Title, tool.Launch).IsEnabled = tool.Enabled();
        if (favorites.Items.Count != 0) favorites.Items.Add(new Separator());
        Add(favorites.Items, "Edit favorites", () => NavigateFromDesk("Edit favorites"));
        menu.Items.Add(new Separator());
        menu.Items.Add(favorites);
        anchor.ContextMenu = menu;
        menu.IsOpen = true;

        static MenuItem Add(ItemCollection items, string label, Action click)
        {
            var item = new MenuItem { Header = L.T(label) };
            item.Click += (_, _) => click();
            items.Add(item);
            return item;
        }
    }

    private static TextBlock DeskNavText(string value)
    {
        var text = DeskText(value, 13);
        text.Opacity = .79;
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.TextAlignment = TextAlignment.Center;
        return text;
    }

    private static Border DeskHeaderRule()
    {
        var rule = new Border { Width = 1, Height = 19, Margin = new Thickness(5, 0, 5, 0) };
        rule.SetResourceReference(Border.BackgroundProperty, "DeskRule");
        return rule;
    }

    private static Grid DeskMaterial()
    {
        var material = new Grid { IsHitTestVisible = false };
        var halo = new Border();
        halo.SetResourceReference(Border.BackgroundProperty, "DeskHalo");
        var wave = new Path
        {
            Data = Geometry.Parse("M0,1000 C180,989 345,967 530,794 C700,636 796,304 1000,90 L1000,470 C825,508 772,806 596,926 C469,1013 265,1012 0,1000 Z"),
            Stretch = Stretch.Fill,
            Effect = new BlurEffect { Radius = 26, RenderingBias = RenderingBias.Performance }
        };
        wave.SetResourceReference(Shape.FillProperty, "DeskWave");
        material.Children.Add(halo);
        material.Children.Add(wave);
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

    private static Path DeskRestoreIcon()
    {
        var path = new Path
        {
            Data = Geometry.Parse("F0 M0,4 H9 V13 H0 Z M1,5 V12 H8 V5 Z M4,1 H13 V10 H10 V9 H12 V2 H5 V3 H4 Z"),
            Stretch = Stretch.Uniform, Width = 13, Height = 13, IsHitTestVisible = false
        };
        path.SetResourceReference(Shape.FillProperty, "DeskText");
        return path;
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
