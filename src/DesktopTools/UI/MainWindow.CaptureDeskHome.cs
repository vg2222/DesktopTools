using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopTools.Extras;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private Guid? selectedDeskCapture, firstDeskCapture;
    private Action? refreshDeskHistory, refreshDeskLibrary;

    private void Home()
    {
        var all = DashboardTools().ToDictionary(tool => tool.Id);
        var content = new StackPanel { MaxWidth = 1390, Margin = new Thickness(10, 8, 10, 24) };
        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var title = DeskPageTitle("Home");
        title.Margin = new Thickness(0, 0, 0, 24);
        content.Children.Add(BuildWinterHeader(title, scroll, content));
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 13) };
        var commands = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (id, label, icon) in new[] { ("capture", "Capture region", "Capture"), ("record", "Record screen", "Record") })
        {
            var tool = all[id];
            bool primary = id == "capture";
            var button = DeskAction(label, tool.Launch, icon, size: 14, primary: primary);
            ToolTipFor(button, tool);
            button.Tag = "launch-" + id;
            button.Margin = new Thickness(10, 0, 0, 0);
            button.MinHeight = 40;
            DesignTokens.SetButtonRadius(button, new CornerRadius(10));
            button.SetResourceReference(BackgroundProperty, primary ? "DeskPrimary" : "DeskShell");
            button.SetResourceReference(BorderBrushProperty, primary ? "DeskPrimary" : "DeskStroke");
            void Refresh() => button.IsEnabled = tool.Enabled();
            stateRefreshers.Add(Refresh);
            Refresh();
            commands.Children.Add(button);
        }
        var rule = DeskHeaderRule(); rule.Margin = new Thickness(13, 0, 6, 0); commands.Children.Add(rule);
        var library = DeskTextAction("View all", () => Navigate("Screenshot library")); library.Tag = "desk-open-library";
        commands.Children.Add(library);
        DockPanel.SetDock(commands, Dock.Right); header.Children.Add(commands);
        var recent = DeskText(L.T("Recent captures"), 25, bold: true); recent.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(recent);
        content.Children.Add(header);
        scroll.SetResourceReference(StyleProperty, "PageScroller");
        SmoothScroll.Enable(scroll);
        var history = BuildDeskHistory(scroll, content);
        content.Children.Add(history);
        var pinned = BuildDeskQuickTools(all, scroll, content); pinned.Margin = new Thickness(0, 24, 0, 0);
        content.Children.Add(pinned);
        var recentTools = new WrapPanel { Margin = new Thickness(0, 20, 0, 0), Tag = "home-recent-tools" };
        content.Children.Add(recentTools);
        void RefreshRecentLaunches()
        {
            recentTools.Children.Clear();
            if (controller.Settings.ShowRecentTools)
            {
                foreach (string id in recentLaunches)
                {
                    if (!all.TryGetValue(id, out var item) || !item.Enabled()) continue;
                    var button = DeskAction(item.Title, item.Launch, item.Icon);
                    button.Margin = new Thickness(0, 2, 8, 2);
                    ToolTipFor(button, item);
                    recentTools.Children.Add(button);
                }
            }
            recentTools.Visibility = recentTools.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var label = DeskText(L.T("Recent tools"), 13, bold: true, muted: true);
            label.VerticalAlignment = VerticalAlignment.Center;
            label.Margin = new Thickness(0, 0, 14, 0);
            recentTools.Children.Insert(0, label);
        }
        recentTools.Loaded += (_, _) => { refreshRecentLaunches = RefreshRecentLaunches; RefreshRecentLaunches(); };
        recentTools.Unloaded += (_, _) => { if (refreshRecentLaunches == RefreshRecentLaunches) refreshRecentLaunches = null; };
        deskHome.Children.Add(scroll);
    }

    private static double HomeContentWidth(ScrollViewer scroll, FrameworkElement content)
    {
        double outer = scroll.ActualWidth > 0 ? scroll.ActualWidth : 1000;
        return Math.Clamp(outer - content.Margin.Left - content.Margin.Right, 320, content.MaxWidth);
    }

    private FrameworkElement BuildDeskHistory(ScrollViewer scroll, FrameworkElement content)
    {
        var group = new StackPanel();
        var gallery = new Grid { Tag = "desk-filmstrip", Height = 219 };
        // Derive filmstrip height from the outer ScrollViewer width rather than the inner panel width.
        // Measuring inside the ScrollContentPresenter creates an Auto-scrollbar feedback loop whenever
        // showing the scrollbar shrinks width enough to drop ExtentHeight back below ViewportHeight.
        void FitGalleryHeight()
        {
            double nextHeight = Math.Clamp(Math.Round(HomeContentWidth(scroll, content) * .229), 178, 292);
            if (Math.Abs(gallery.Height - nextHeight) > .5) gallery.Height = nextHeight;
        }
        scroll.SizeChanged += (_, e) => { if (e.WidthChanged) FitGalleryHeight(); };
        gallery.Loaded += (_, _) => FitGalleryHeight();
        foreach (double width in new[] { 1.9, .97, 1.05 }) gallery.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
        group.Children.Add(gallery);

        CaptureHistoryEntry? selected = null;
        var toolbar = new DockPanel { MinHeight = 52, Margin = new Thickness(2, 0, 8, 0), LastChildFill = true };
        var commands = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        commands.Children.Add(DeskHeaderRule());
        commands.Children.Add(DeskAction("Edit", () => { if (selected is { } entry) controller.OpenRecentCapture(entry); }, "Pen", size: 13));
        commands.Children.Add(DeskAction("Copy", async () => { if (selected is { } entry) await controller.CopyAsync(entry.Image); }, "Copy", size: 13));
        commands.Children.Add(DeskAction("Save PNG", () =>
        {
            if (selected is not { } entry) return;
            controller.TrySaveImage(entry.Image, this, (dialog, owner) =>
            {
                if (controller.Settings.CaptureFileNames == AppController.SmartFileNamesChoice && entry.SuggestedName != null)
                    dialog.FileName = entry.SuggestedName;
                return dialog.ShowDialog(owner);
            });
        }, "Save", size: 13));
        var remove = Ui.IconButton("Close", L.T("Remove from recent"), () =>
        {
            if (selected is { } entry) controller.CaptureHistory.Remove(entry.Id);
        });
        remove.Tag = "desk-remove-recent";
        commands.Children.Add(remove);
        DockPanel.SetDock(commands, Dock.Right); toolbar.Children.Add(commands);
        var metadata = DeskText("", 15, bold: true); metadata.Tag = "desk-capture-metadata";
        metadata.VerticalAlignment = VerticalAlignment.Center; metadata.Margin = new Thickness(14, 0, 4, 0); metadata.TextWrapping = TextWrapping.NoWrap; metadata.TextTrimming = TextTrimming.CharacterEllipsis;
        toolbar.Children.Add(metadata);
        var selection = new ContourBorder { PanelShape = true, Child = toolbar, Margin = new Thickness(0, 10, 0, 0), CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(1) };
        selection.SetResourceReference(Border.BorderBrushProperty, "DeskRule"); selection.SetResourceReference(Border.BackgroundProperty, "DeskSecondary");
        group.Children.Add(selection);
        var buttons = new Dictionary<Guid, Button>();

        void Select(CaptureHistoryEntry entry, bool animate)
        {
            selected = entry;
            selectedDeskCapture = entry.Id;
            metadata.Text = DeskCaptureMetadata(entry);
            foreach (var (id, button) in buttons)
            {
                bool active = id == entry.Id;
                Motion.Retarget(button, Motion.SelectionOpacityProperty, active ? 1 : 0, Motion.HoverDuration, animate && Motion.Enabled && button.IsLoaded);
                AutomationProperties.SetItemStatus(button, active ? L.T("Selected") : "");
            }
        }

        void Refresh()
        {
            var entries = controller.CaptureHistory.Entries.Take(3).ToArray();
            var latest = entries.FirstOrDefault();
            selected = selectedDeskCapture == firstDeskCapture ? latest : entries.FirstOrDefault(entry => entry.Id == selectedDeskCapture) ?? latest;
            firstDeskCapture = latest?.Id;
            gallery.Children.Clear(); buttons.Clear();
            selection.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
            if (selected == null)
            {
                selectedDeskCapture = null;
                var message = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                message.Children.Add(DeskIcon("Capture", 29, "DeskMuted"));
                var text = DeskText(L.T("No screenshots yet"), 16, bold: true); text.Margin = new Thickness(0, 12, 0, 4); text.TextAlignment = TextAlignment.Center; message.Children.Add(text);
                message.Children.Add(DeskText(L.T("Your recent screenshots appear here until you quit."), 12, muted: true));
                var empty = new ContourBorder { PanelShape = true, Child = message, CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(1), Tag = "desk-capture-preview" };
                empty.SetResourceReference(Border.BackgroundProperty, "DeskEmptyGallery"); empty.SetResourceReference(Border.BorderBrushProperty, "DeskRule");
                Grid.SetColumnSpan(empty, 3); gallery.Children.Add(empty);
                return;
            }
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                var button = DeskButton(DeskCaptureMetadata(entry), () => Select(entry, animate: true));
                button.Tag = "desk-thumbnail"; button.Padding = new Thickness(2); button.Margin = new Thickness(i == 0 ? 0 : 14, 0, 0, 0);
                MediaDrop.AttachCaptureSource(button, entry);
                button.VerticalContentAlignment = VerticalAlignment.Stretch;
                DesignTokens.SetButtonRadius(button, new CornerRadius(15));
                button.SetResourceReference(BackgroundProperty, "DeskPreview"); button.SetResourceReference(BorderBrushProperty, "DeskStroke");
                var frame = new DockPanel { ClipToBounds = true };
                var image = new Image { Source = entry.Thumbnail, Stretch = Stretch.UniformToFill, Tag = i == 0 ? "desk-capture-preview" : null };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                frame.Children.Add(image);
                var cardClip = new ContourBorder { Child = frame, Crop = true, Inset = 2, CornerRadius = new CornerRadius(15) };
                button.Content = cardClip;
                Ui.Tip(button, DeskCaptureMetadata(entry));
                buttons.Add(entry.Id, button);
                Grid.SetColumn(button, i); gallery.Children.Add(button);
            }
            if (entries.Length == 1) Grid.SetColumnSpan(gallery.Children[0], 3);
            else if (entries.Length == 2) Grid.SetColumnSpan(gallery.Children[1], 2);
            Select(selected, animate: false);
        }
        refreshDeskHistory = Refresh;
        Refresh();
        return group;
    }

    private static string DeskCaptureName(CaptureHistoryEntry entry) => L.T("Screenshot") + " · " + entry.CreatedAt.ToString("t", CultureInfo.CurrentCulture);
    private FrameworkElement CaptureTiles(IEnumerable<CaptureHistoryEntry> entries, List<Button>? searchTargets = null)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-7, 0, -7, 0) };
        grid.SizeChanged += (_, e) => grid.Columns = Math.Clamp((int)(e.NewSize.Width / 280), 1, Math.Clamp(grid.Children.Count, 2, 5));
        foreach (var entry in entries)
        {
            var tile = DeskButton(DeskCaptureMetadata(entry), () => OpenSearchCapture(entry));
            searchTargets?.Add(tile);
            tile.Margin = new Thickness(7);
            tile.Padding = new Thickness(8);
            tile.Tag = "capture-tile";
            DesignTokens.SetButtonRadius(tile, new CornerRadius(14));
            tile.SetResourceReference(BackgroundProperty, "DeskSecondary");
            var stack = new StackPanel();
            var image = new Image { Source = entry.Thumbnail, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var mat = new ContourBorder { PanelShape = true, Crop = true, Height = searchTargets == null ? 156 : 100, Child = image, CornerRadius = new CornerRadius(8), ClipToBounds = true };
            mat.SetResourceReference(Border.BackgroundProperty, "DeskPreview");
            stack.Children.Add(mat);
            var caption = new DockPanel { Margin = new Thickness(6, 12, 6, 5) };
            var size = DeskText($"{entry.PixelWidth} × {entry.PixelHeight}", 12, muted: true);
            DockPanel.SetDock(size, Dock.Right);
            caption.Children.Add(size);
            caption.Children.Add(DeskText(entry.CreatedAt.ToLocalTime().ToString("g"), 13, bold: true));
            stack.Children.Add(caption);
            tile.Content = stack;
            MediaDrop.AttachCaptureSource(tile, entry);
            grid.Children.Add(tile);
        }
        return grid;
    }

    private void AttachToolDrop(Button target, DashboardTool tool)
    {
        if (tool.Id is not ("guide" or "images" or "video")) return;
        MediaDrop.AttachTarget(target, tool.Id == "video" ? MediaDropKind.Videos : MediaDropKind.Images, async items =>
        {
            tool.Launch();
            return ActiveToolWorkspace switch
            {
                StepGuideWindow guide when tool.Id == "guide" => guide.ImportDrop(items),
                ImageToolsWindow images when tool.Id == "images" => images.ImportDrop(items),
                VideoEditorWindow video when tool.Id == "video" => await video.ImportDropAsync(items),
                _ => false
            };
        }, tool.Enabled, tool.Id == "guide" ? 20 : 1);
    }
    private static string DeskCaptureMetadata(CaptureHistoryEntry entry) => $"{DeskCaptureName(entry)} · {entry.PixelWidth} × {entry.PixelHeight}";

    private void OnCaptureDeskHistoryChanged()
    {
        captureViews.Clear();
        if (!string.IsNullOrWhiteSpace(dashboardSearch?.Text)) UpdateDeskSearch();
        if (currentPage == "Home") refreshDeskHistory?.Invoke();
        else if (currentPage is "Capture" or "Screenshot library") refreshDeskLibrary?.Invoke();
    }

    private FrameworkElement BuildDeskQuickTools(Dictionary<string, DashboardTool> all, ScrollViewer scroll, FrameworkElement content)
    {
        var section = new StackPanel();
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 11) };
        var edit = DeskTextAction("Edit favorites", () => Navigate("Edit favorites")); edit.Tag = "edit-favorites";
        DockPanel.SetDock(edit, Dock.Right); heading.Children.Add(edit);
        heading.Children.Add(DeskText(L.T("Pinned tools"), 25, bold: true));
        section.Children.Add(heading);
        var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(-6, 0, -6, 0) };
        void FitColumns()
        {
            int cols = Math.Clamp((int)(HomeContentWidth(scroll, content) / 205), 1, 4);
            if (buttons.Columns != cols) buttons.Columns = cols;
        }
        scroll.SizeChanged += (_, e) => { if (e.WidthChanged) FitColumns(); };
        buttons.Loaded += (_, _) => FitColumns();
        section.Children.Add(buttons);
        foreach (var id in controller.Settings.HomeFavorites.Where(id => id is not ("capture" or "record") && all.ContainsKey(id)))
        {
            var tool = all[id];
            var button = DeskAction(tool.Title, tool.Launch, tool.Icon, size: 16);
            ToolTipFor(button, tool);
            button.Tag = (id is "images" or "video" ? "hub-" : "launch-") + id;
            button.MinHeight = 60; button.Margin = new Thickness(6, 0, 6, 12);
            button.Padding = new Thickness(16, 8, 16, 8);
            DesignTokens.SetButtonRadius(button, new CornerRadius(14));
            button.SetResourceReference(BackgroundProperty, "DeskSecondary");
            AttachToolDrop(button, tool);
            EnableFavoriteDrag(button, id);
            buttons.Children.Add(button);
            void Refresh() => button.IsEnabled = tool.Enabled();
            stateRefreshers.Add(Refresh); Refresh();
        }
        if (buttons.Children.Count == 0) section.Children.Add(DeskText(L.T("No pinned tools"), 13, muted: true));
        return section;
    }

    private static TextBlock DeskPageTitle(string label)
    {
        var title = DeskText(L.T(label), 47, bold: true);
        title.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        return title;
    }

    private static Button DeskTextAction(string label, Action click)
    {
        var button = DeskButton(L.T(label), click);
        button.Padding = new Thickness(6, 4, 6, 4);
        var copy = DeskText(L.T(label), 13); copy.TextDecorations = TextDecorations.Underline; button.Content = copy;
        return button;
    }

    private static Button DeskAction(string label, Action click, string? leading = null, string? trailing = null, double size = 13.5, bool primary = false)
    {
        var text = L.T(label);
        var button = DeskButton(text, click);
        button.Padding = new Thickness(12, 7, 12, 7);
        var row = new DockPanel();
        string color = primary ? "DeskInk" : "DeskText";
        if (leading != null)
        {
            var icon = DeskIcon(leading, size <= 13 ? 16 : 19, color);
            icon.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        }
        if (trailing != null)
        {
            var arrow = DeskIcon(trailing, 11.5, "DeskMuted");
            arrow.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(arrow, Dock.Right); row.Children.Add(arrow);
        }
        var copy = DeskText(text, size, bold: primary || size >= 13);
        copy.SetResourceReference(TextBlock.ForegroundProperty, color);
        copy.TextWrapping = TextWrapping.NoWrap; copy.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(copy); button.Content = row;
        return button;
    }
}
