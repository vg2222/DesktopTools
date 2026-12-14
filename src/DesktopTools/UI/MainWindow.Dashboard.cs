using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private static readonly string[] DashboardGroups = ["Capture tools", "Presentation tools", "Media tools", "Text tools", "Desktop utilities"];
    private TextBox? dashboardSearch;
    private sealed record DashboardTool(string Id, string Title, string Group, string Icon, string Detail, Action Launch, Func<bool> Enabled, string Settings);
    private static string NavigationIcon(string page) => page switch
    {
        "Capture tools" => "Capture", "Presentation tools" => "Present", "Media tools" => "Image", "Text tools" => "Text",
        "Desktop utilities" => "Utilities", "Diagnostics" => "Check", _ => page
    };
    private readonly List<string> recentLaunches = [];
    private Action? refreshRecentLaunches;

    private void ToolTipFor(Button button, DashboardTool tool)
    {
        var shortcuts = DesktopTools.Core.FeatureShortcutCatalog.All.Where(entry => entry.FeatureId == tool.Id)
            .Where(entry => DesktopTools.Core.FeatureShortcutCatalog.IsEnabled(controller.Settings, entry))
            .Select(entry => entry.Read(controller.Settings)).Where(value => !string.IsNullOrWhiteSpace(value));
        Ui.Tip(button, string.Join("  ·  ", new[] { L.T(tool.Title) }.Concat(shortcuts)) + "\n" + L.T(tool.Detail));
    }

    private void LaunchTool(DashboardTool tool)
    {
        if (controller.Settings.ShowRecentTools)
        {
            recentLaunches.Remove(tool.Id);
            recentLaunches.Insert(0, tool.Id);
            if (recentLaunches.Count > 3) recentLaunches.RemoveAt(3);
            refreshRecentLaunches?.Invoke();
        }
        tool.Launch();
    }

    private DashboardTool[] DashboardTools()
    {
        var tools = new List<DashboardTool>
        {
            new("capture", "Region capture", "Capture tools", "Capture", "Select, edit, and share a screenshot.", () => { HideImmediatelyForCapture(); _ = controller.CaptureAsync(); }, () => controller.Settings.CaptureEnabled, "Capture"),
            new("record", "Screen recorder", "Capture tools", "Record", "Record a monitor or region to MP4.", controller.OpenScreenRecorder, () => controller.Settings.ScreenRecorderEnabled, "Utilities"),
            new("pin", "Pin screenshot", "Capture tools", "Pin", "Pin above applications", controller.PinLast, () => controller.LastCapture != null, "Capture"),
            new("guide", "Step-by-step guide", "Capture tools", "Image", "Turn screenshots into one numbered guide.", controller.OpenStepGuide, () => controller.Settings.CaptureEnabled, "Capture"),
            new("draw", "Screen drawing", "Presentation tools", "Pen", "Annotate over any application.", () => { Hide(); controller.ToggleDraw(); }, () => controller.Settings.DrawingEnabled, "Draw"),
            new("laser", "Laser pointer", "Presentation tools", "Laser", "Guide attention with a laser, spotlight, or frozen screen.", () => { Hide(); controller.TogglePresentation("Laser"); }, () => controller.Settings.LaserEnabled, "Laser pointer"),
            new("spotlight", "Cursor spotlight", "Presentation tools", "Spotlight", "Presentation aids", () => { Hide(); controller.TogglePresentation("Spotlight"); }, () => controller.Settings.SpotlightEnabled, "Cursor spotlight"),
            new("freeze", "Freeze frame", "Presentation tools", "Freeze", "Screen drawing", () => _ = controller.FreezeAsync(), () => controller.Settings.DrawingEnabled && controller.Settings.FreezeEnabled, "Freeze frame"),
            new("prompter", "Teleprompter", "Presentation tools", "Text", "Presentation aids", controller.OpenTeleprompter, () => controller.Settings.TeleprompterEnabled, "Utilities"),
            new("images", "Image Editor", "Media tools", "Image", "Resize, rotate, mirror and convert images.", controller.OpenImageTools, () => controller.Settings.ImageToolsEnabled, "Utilities"),
            new("video", "Video Editor", "Media tools", "Video", "Trim, cut, crop, rotate and export MP4.", controller.OpenVideoEditor, () => controller.Settings.VideoEditorEnabled, "Utilities"),
            new("color", "Screen eyedropper", "Media tools", "Eyedropper", "Pick color", () => _ = controller.PickScreenColorAsync(), () => controller.Settings.EyedropperEnabled, "Utilities"),
            new("editor", "Text editor", "Text tools", "Text", "Markdown · TXT · LOG", () => new DesktopTools.Extras.TextDocumentWindow().Show(), () => true, "Text tools"),
            new("ocr", "Scan screen text", "Text tools", "Text", "Recognize text (OCR)", () => { HideImmediatelyForCapture(); _ = controller.CaptureAsync(textOnly: true); }, () => controller.Settings.ScreenTextEnabled, "Utilities"),
            new("translate", "Local translation", "Text tools", "Translate", "Review, copy or translate recognized text.", controller.OpenTextToolsWindow, () => controller.Settings.TranslationEnabled || controller.Settings.ScreenTextEnabled, "Utilities"),
            new("qr", "QR Generator", "Text tools", "QR", "Create a code from text or a link.", controller.OpenQrCodes, () => controller.Settings.QrCodesEnabled, "Utilities"),
            new("notes", "Notes", "Desktop utilities", "Notes", "Keep notes and checklists above your work.", controller.OpenFloatingNotes, () => controller.Settings.FloatingNotesEnabled, "Utilities"),
            new("files", "File shelf", "Desktop utilities", "Folder", "Collect files for dragging between apps.", controller.OpenFileShelf, () => controller.Settings.FileShelfEnabled, "Utilities"),
            new("audio", "Audio controls", "Desktop utilities", "Audio", "Adjust volume and mute for individual apps.", controller.OpenAudioControls, () => controller.Settings.AudioControlsEnabled, "Utilities"),
            new("wheel", "Quick actions wheel", "Desktop utilities", "Utilities", "Open wheel", () => controller.OpenQuickWheel(), () => controller.Settings.QuickWheelEnabled, "Utilities"),
            new("window", "Pin active window", "Desktop utilities", "Pin", controller.Settings.WindowPinShortcut, () => Navigate("Feature:window"), () => controller.Settings.WindowPinEnabled, "Utilities")
        };
        foreach (string aid in AidNames)
        {
            var name = aid;
            tools.Add(new("aid-" + name, name, "Presentation tools", name is "Countdown" or "Stopwatch" ? "Timer" : "Present", "Presentation aids", () => Navigate(name), () => true, name));
        }
        return tools.Select(tool => tool with
        {
            Launch = () => LaunchTool(tool),
            Settings = tool.Id == "editor" ? tool.Settings : "Feature:" + tool.Id,
            Enabled = () => tool.Id == "editor" || (DesktopTools.Core.FeatureAvailability.IsAvailable(controller.Settings, tool.Id) && tool.Enabled())
        }).ToArray();
    }
    private void DashboardHeading(string text)
    {
        var label = Ui.Text(L.T(text), 18, true); label.Margin = new Thickness(0, 18, 0, 12); page.Children.Add(label);
    }
    private void DashboardAllTools()
    {
        var title = DeskPageTitle("All tools"); title.Margin = new Thickness(0, 0, 0, 15); page.Children.Add(title);
        var tools = DashboardTools();
        foreach (var group in DashboardGroups)
        {
            DashboardHeading(group);
            page.Children.Add(ResponsiveToolGrid(tools.Where(tool => tool.Group == group).Select(tool => DashboardRow(tool, stateRefreshers))));
        }
    }
    private static string GroupDescription(string group) => group switch
    {
        "Capture tools" => "Screenshots, recording and pinned captures",
        "Presentation tools" => "Drawing, laser, spotlight and presentation aids",
        "Media tools" => "Edit images and video, remove backgrounds",
        "Text tools" => "Screen OCR, translation and QR codes",
        _ => "Notes, file shelf, audio and quick actions"
    };
    private void DashboardCategory(string group)
    {
        var breadcrumb = new TextBlock { Margin = new Thickness(0, 0, 0, 14), VerticalAlignment = VerticalAlignment.Center, Tag = "category-breadcrumb" };
        var home = new System.Windows.Documents.Hyperlink { TextDecorations = null, Cursor = System.Windows.Input.Cursors.Hand };
        home.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Muted");
        home.Inlines.Add(new System.Windows.Documents.InlineUIContainer(Ui.Icon("Home", 15)) { BaselineAlignment = BaselineAlignment.Center });
        home.Inlines.Add(new System.Windows.Documents.Run("  " + L.T("Home"))); home.Click += (_, _) => Navigate("Home");
        System.Windows.Automation.AutomationProperties.SetName(home, L.T("Home")); breadcrumb.Inlines.Add(home);
        breadcrumb.Inlines.Add(new System.Windows.Documents.Run("   /   " + L.T(group)));
        breadcrumb.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); page.Children.Add(breadcrumb);
        PageBanner(group, GroupDescription(group), NavigationIcon(group));
        if ((group == "Capture tools") && controller.HasLockedPins)
        {
            // A locked (click-through) screenshot cannot be clicked, so offer the way back here as well.
            var lockedNotice = new StackPanel();
            lockedNotice.Children.Add(Ui.Text(L.T("A pinned screenshot is locked and ignores the mouse."), 14, true));
            var lockedActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            lockedActions.Children.Add(Ui.ActionButton("Pin", L.T("Unlock"), () => { controller.UnlockPinnedImages(); Navigate("Capture tools"); }, ButtonKind.Primary));
            lockedActions.Children.Add(Ui.ActionButton("Close", L.T("Close screenshot"), () => { controller.ClosePinnedImages(); Navigate("Capture tools"); }));
            lockedNotice.Children.Add(lockedActions);
            page.Children.Add(Ui.Card(lockedNotice, 16));
        }
        var categoryRows = new List<FrameworkElement>();
        foreach (var tool in DashboardTools().Where(t => t.Group == group))
            categoryRows.Add(DashboardRow(tool, stateRefreshers));
        page.Children.Add(ResponsiveToolGrid(categoryRows));
    }

    private void EditFavorites()
    {
        var tools = DashboardTools();
        var byId = tools.ToDictionary(tool => tool.Id);
        var toggles = new Dictionary<string, CheckBox>();
        var tiles = new Dictionary<string, Button>();
        bool synchronizing = false;
        var pinned = Ui.Text("", 14, true);
        var selection = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetLiveSetting(pinned, System.Windows.Automation.AutomationLiveSetting.Polite);
        var done = Ui.ActionButton("Check", L.T("Done"), () => Navigate("Home"), ButtonKind.Primary);
        done.VerticalAlignment = VerticalAlignment.Center;
        done.MinHeight = 36;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(done, Dock.Right);
        header.Children.Add(done);
        var heading = new StackPanel();
        heading.Children.Add(Ui.Text(L.T("Edit favorites"), 30, true));
        heading.Children.Add(Ui.Text(L.T("Choose up to eight tools to pin on Home."), 13, muted: true));
        header.Children.Add(heading);
        page.Children.Add(header);
        var library = new StackPanel();
        var pinnedList = new DockPanel();
        DockPanel.SetDock(pinned, Dock.Top);
        pinnedList.Children.Add(pinned);
        pinnedList.Children.Add(new ScrollViewer { Content = selection, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var pinnedCard = DialogPresentation.Panel(pinnedList, new Thickness(16), "Field");
        pinnedCard.VerticalAlignment = VerticalAlignment.Top;
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(252) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var chooser = new ScrollViewer { Content = library, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(18, 0, 0, 0) };
        SmoothScroll.Enable(chooser);
        var catalog = new DockPanel();
        var search = new TextBox { Padding = new Thickness(36, 6, 40, 6), MinHeight = 38, Tag = "favorites-search" };
        var searchField = new Grid { Margin = new Thickness(18, 0, 0, 12) };
        var glass = Ui.Icon("Search", 16);
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.Margin = new Thickness(12, 0, 0, 0);
        glass.IsHitTestVisible = false;
        var hint = Ui.Text(L.T("Search"), 14, muted: true);
        hint.Margin = new Thickness(38, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        System.Windows.Automation.AutomationProperties.SetName(search, hint.Text);
        searchField.Children.Add(search);
        searchField.Children.Add(glass);
        searchField.Children.Add(hint);
        searchField.Children.Add(Ui.SearchClearButton(search));
        DockPanel.SetDock(searchField, Dock.Top);
        catalog.Children.Add(searchField);
        catalog.Children.Add(chooser);
        Grid.SetColumn(catalog, 1);
        columns.Children.Add(pinnedCard); columns.Children.Add(catalog);
        page.Children.Add(columns);
        columns.SetBinding(FrameworkElement.HeightProperty, new System.Windows.Data.Binding(nameof(FrameworkElement.ActualHeight))
            { Source = scroller, Converter = new FavoritesViewport() });
        var filters = new List<Func<string, bool>>();
        foreach (var group in tools.GroupBy(tool => tool.Group))
        {
            var rows = new List<FrameworkElement>();
            foreach (var tool in group)
            {
                var toggle = Ui.Toggle(false, enabled =>
                {
                    if (synchronizing) return;
                    var ids = controller.Settings.HomeFavorites.Where(byId.ContainsKey).ToList();
                    if (enabled && ids.Count < 8) ids.Add(tool.Id);
                    else if (!enabled) ids.Remove(tool.Id);
                    Change(settings => settings.HomeFavorites = ids.ToArray());
                });
                toggle.Tag = "pin-favorite-" + tool.Id;
                var row = new DockPanel();
                DockPanel.SetDock(toggle, Dock.Right);
                row.Children.Add(toggle);
                var label = Ui.IconLabel(tool.Icon, L.T(tool.Title), 17, textSize: 13);
                label.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(label);
                System.Windows.Automation.AutomationProperties.SetName(toggle, L.T("Pin or unpin tool") + " · " + L.T(tool.Title));
                var tile = Ui.Button(L.T(tool.Title), () => toggle.IsChecked = toggle.IsChecked != true);
                tile.Content = row;
                tile.Padding = new Thickness(12, 9, 12, 9);
                tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                tile.Focusable = false;
                tile.Tag = "favorite-row-" + tool.Id;
                tiles.Add(tool.Id, tile);
                tile.SetResourceReference(BackgroundProperty, "Field");
                toggle.Checked += (_, _) => tile.SetResourceReference(BackgroundProperty, "Selected");
                toggle.Unchecked += (_, _) => tile.SetResourceReference(BackgroundProperty, "Field");
                tile.Margin = new Thickness(0, 0, 8, 8);
                rows.Add(tile);
                toggles.Add(tool.Id, toggle);
            }
            var groupTitle = Ui.Text(L.T(group.Key), 16, true);
            groupTitle.Margin = new Thickness(0, library.Children.Count == 0 ? 0 : 20, 0, 0);
            library.Children.Add(groupTitle);
            var groupGrid = ResponsiveToolGrid(rows, compact: true);
            library.Children.Add(groupGrid);
            var names = group.Select(tool => $"{L.T(tool.Title)} {L.T(tool.Group)}").ToArray();
            filters.Add(query =>
            {
                bool any = false;
                for (int i = 0; i < rows.Count; i++)
                {
                    bool match = names[i].Contains(query, StringComparison.CurrentCultureIgnoreCase);
                    rows[i].Visibility = match ? Visibility.Visible : Visibility.Collapsed;
                    any |= match;
                }
                groupGrid.Visibility = groupTitle.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                return any;
            });
        }
        var empty = Ui.SearchEmptyState(L.T("No tools found"), L.T("Try a different search."));
        empty.Visibility = Visibility.Collapsed;
        library.Children.Add(empty);
        search.TextChanged += (_, _) =>
        {
            hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            string query = search.Text.Trim();
            bool found = false;
            foreach (var filter in filters) found |= filter(query);
            empty.Visibility = found ? Visibility.Collapsed : Visibility.Visible;
            chooser.ScrollToTop();
        };

        void Refresh()
        {
            var ids = controller.Settings.HomeFavorites.Where(byId.ContainsKey).ToArray();
            pinned.Text = (ids.Length == 0 ? L.T("No pinned tools") : L.T("Pinned tools")) + $"   {ids.Length} / 8";
            selection.Children.Clear();
            foreach (string id in ids)
            {
                var remove = Ui.ActionButton("Close", L.T(byId[id].Title), () => toggles[id].IsChecked = false);
                remove.Margin = new Thickness(0, 0, 0, 5);
                remove.HorizontalContentAlignment = HorizontalAlignment.Left;
                remove.SetResourceReference(BackgroundProperty, "Surface");
                selection.Children.Add(remove);
            }
            synchronizing = true;
            foreach (var (id, toggle) in toggles)
            {
                bool selected = ids.Contains(id);
                toggle.IsChecked = selected;
                tiles[id].IsEnabled = selected || ids.Length < 8;
            }
            synchronizing = false;
        }
        stateRefreshers.Add(Refresh);
        Refresh();
    }

    private sealed class FavoritesViewport : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type type, object parameter, System.Globalization.CultureInfo culture) =>
            Math.Max(280, (double)value - 144);
        public object ConvertBack(object value, Type type, object parameter, System.Globalization.CultureInfo culture) =>
            throw new NotSupportedException();
    }

    private static FrameworkElement ResponsiveToolGrid(IEnumerable<FrameworkElement> items, bool compact = false)
    {
        var list = items.ToList();
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var item in list) grid.Children.Add(item);
        void Reflow()
        {
            int cols = grid.ActualWidth >= 1360 ? 3 : grid.ActualWidth >= (compact ? 520 : 780) ? 2 : 1;
            if (grid.Columns != cols) grid.Columns = cols;
            for (int i = 0; i < list.Count; i++)
            {
                bool rightEdge = (i + 1) % cols == 0;
                list[i].Margin = compact ? new Thickness(0, 8, 8, 0) : new Thickness(0, 12, rightEdge ? 0 : 14, 0);
            }
        }
        grid.SizeChanged += (_, _) => Reflow();
        Reflow();
        return grid;
    }
    private FrameworkElement DashboardRow(DashboardTool tool, List<Action> refreshers, List<Button>? searchTargets = null)
    {
        var row = new Grid { Margin = new Thickness(0, 8, 0, 0) }; row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var launch = Ui.Button(L.T(tool.Title), tool.Launch); launch.Tag = "launch-" + tool.Id; launch.Padding = new Thickness(14, 10, 14, 10); launch.MinHeight = 62; launch.Margin = new Thickness(0); launch.HorizontalContentAlignment = HorizontalAlignment.Stretch; DesignTokens.SetButtonRadius(launch, DesignTokens.ControlRadius); launch.SetResourceReference(BackgroundProperty, "Card");
        searchTargets?.Add(launch);
        AttachToolDrop(launch, tool);
        var surface = new ContourBorder { CornerRadius = new CornerRadius(12) };
        surface.SetResourceReference(Border.BackgroundProperty, "Field");
        Grid.SetColumnSpan(surface, 2);
        row.Children.Add(surface);
        launch.Background = Brushes.Transparent;
        Grid.SetColumnSpan(launch, 2);
        launch.MinHeight = 70;
        var contents = new DockPanel { Margin = new Thickness(0, 0, 84, 0) };
        var iconBadge = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
        iconBadge.SetResourceReference(Border.BackgroundProperty, "Selected");
        var glyph = Ui.Icon(tool.Icon, 18); glyph.HorizontalAlignment = HorizontalAlignment.Center; glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.SetResourceReference(Shape.FillProperty, "AccentOnSurface");
        iconBadge.Child = glyph;
        DockPanel.SetDock(iconBadge, Dock.Left); contents.Children.Add(iconBadge);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Ui.Text(L.T(tool.Title), 14, true));
        var desc = Ui.Text(L.T(tool.Detail), 12, muted: true); desc.Margin = new Thickness(0, 2, 0, 0); text.Children.Add(desc);
        contents.Children.Add(text); launch.Content = contents;
        ToolTipFor(launch, tool);
        row.Children.Add(launch);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 10, 0) };
        void Refresh() => launch.IsEnabled = tool.Enabled();
        refreshers.Add(Refresh);
        Refresh();
        var settingsBtn = Ui.IconButton("Settings", L.T("Feature settings") + ": " + L.T(tool.Title), () => Navigate(tool.Settings));
        settingsBtn.Margin = new Thickness(0, 0, 4, 0);
        if (tool.Id != "editor") controls.Children.Add(settingsBtn);
        var favorite = Ui.IconButton("Star", L.T("Pin or unpin tool") + ": " + L.T(tool.Title), () => { }); favorite.Tag = "favorite-" + tool.Id; favorite.Margin = new Thickness(0);
        void Mark()
        {
            bool selected = controller.Settings.HomeFavorites.Contains(tool.Id);
            if (selected) favorite.SetResourceReference(BackgroundProperty, "Selected");
            else favorite.Background = Brushes.Transparent;
            favorite.IsEnabled = selected || controller.Settings.HomeFavorites.Length < 8;
            System.Windows.Automation.AutomationProperties.SetItemStatus(favorite, selected ? L.T("Selected") : "");
        }
        favorite.Click += (_, _) =>
        {
            var ids = controller.Settings.HomeFavorites.ToList();
            if (!ids.Remove(tool.Id) && ids.Count < 8) ids.Add(tool.Id);
            Change(s => s.HomeFavorites = ids.ToArray());
        };
        refreshers.Add(Mark);
        Mark();
        controls.Children.Add(favorite);
        if (searchTargets != null)
        {
            row.Margin = new Thickness(0, 4, 0, 0);
            launch.MinHeight = 54;
            launch.Padding = new Thickness(10, 7, 10, 7);
            iconBadge.Width = iconBadge.Height = 32;
            iconBadge.Margin = new Thickness(0, 0, 10, 0);
            iconBadge.CornerRadius = new CornerRadius(9);
            surface.CornerRadius = new CornerRadius(10);
            DesignTokens.SetButtonRadius(launch, surface.CornerRadius);
        }
        Grid.SetColumn(controls, 1); row.Children.Add(controls); return row;
    }
    private static FrameworkElement DashboardArt(string icon, double size)
    {
        var glyph = Ui.Icon(icon, size * .38);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentOnSurface");
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * .24),
            BorderThickness = new Thickness(1), Child = glyph, IsHitTestVisible = false
        };
        tile.SetResourceReference(Border.BackgroundProperty, "Selected");
        tile.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        return tile;
    }
}
