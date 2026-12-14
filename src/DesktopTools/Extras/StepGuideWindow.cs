using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Localization;
using DesktopTools.Core;
using DesktopTools.Native;
using DesktopTools.UI;
using Microsoft.Win32;

namespace DesktopTools.Extras;

internal sealed class StepGuideWindow : ToolWorkspaceWindow
{
    private sealed class Entry(BitmapSource image, string caption = "", string? sourcePath = null)
    {
        internal BitmapSource Image { get; set; } = image;
        internal string Caption { get; set; } = caption;
        internal string? SourcePath { get; } = sourcePath;
    }
    private readonly List<Entry> steps = new();
    private readonly UniformGrid rows = new() { Columns = 3, VerticalAlignment = VerticalAlignment.Top };
    private readonly UniformGrid recentTiles = new() { Columns = 2 };
    private readonly UniformGrid folderTiles = new() { Columns = 2 };
    private readonly TextBlock folderLabel = Ui.Text("", 11, muted: true);
    private readonly TextBox titleInput = MediaWorkspaceLayout.NumericField(L.T("Step-by-step guide"));
    private readonly TextBlock status = Ui.Text("", 12, muted: true);
    private readonly TextBlock empty = Ui.Text(L.T("Add screenshots to create a numbered guide."), 15, muted: true);
    private readonly Button export;
    private readonly Func<BitmapSource?> latestCapture;
    private readonly Func<IReadOnlyList<CaptureHistoryEntry>> recentCaptures;
    private readonly Action<string> report;
    private readonly Func<AutoRedactOptions>? getAutoRedact;
    private readonly Button customColorButton;
    private readonly ScrollViewer stepsScroll = new();
    private readonly ScrollViewer galleryScroll = new();
    private readonly Button undoRemoval;
    private (Entry Step, int Index)? removed;
    private int columns = 3;
    private string backgroundMode;
    private string customExportColor = "#32405A";
    private string? selectedFolder;
    private readonly RadioButton folderTab = new() { Content = L.T("Folder") };
    private readonly RadioButton recentTab = new() { Content = L.T("Recent") };
    private readonly TextBlock folderMessage = Ui.Text("", 12, muted: true);
    private readonly TextBlock recentMessage = Ui.Text(L.T("No recent captures in this session."), 12, muted: true);
    private readonly Button addSelection;
    private readonly Button defaultFolder;
    private bool customFolder;
    private readonly List<(Button Button, string? Path, CaptureHistoryEntry? Capture)> selection = [];
    private CancellationTokenSource? folderLoad;
    internal Task FolderReady { get; private set; } = Task.CompletedTask;
    private Entry? draggedStep;

    internal StepGuideWindow(Func<BitmapSource?> latestCapture, Func<IReadOnlyList<CaptureHistoryEntry>> recentCaptures, string screenshotFolder, Action<string> report, Func<AutoRedactOptions>? getAutoRedact = null)
    {
        this.latestCapture = latestCapture; this.recentCaptures = recentCaptures; this.report = report; this.getAutoRedact = getAutoRedact;
        backgroundMode = Application.Current.Resources["Surface"] is SolidColorBrush surface && surface.Color.R < 100 ? "Dark" : "Light";
        titleInput.MaxLength = 120; titleInput.MinHeight = 40;
        Title = L.T("Step-by-step guide"); Tag = "Step-by-step guide";
        Width = 1200; Height = 790; MinWidth = 900; MinHeight = 560;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize;
        Background = Brushes.Transparent; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UtilityWindowChrome.EnableBackdrop(this);
        var layout = new DockPanel();
        var header = UtilityWindowChrome.Header(this, Title, Close, L.T("Close"), 19, allowMinimize: true, allowMaximize: true, icon: "Image");
        DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
        var intro = Ui.Text(L.T("Drop screenshots into Guide steps. Drag steps to reorder them."), 13, muted: true);
        intro.Margin = new Thickness(0, 0, 0, 14); DockPanel.SetDock(intro, Dock.Top); layout.Children.Add(intro);
        var settings = new Grid();
        settings.ColumnDefinitions.Add(new ColumnDefinition());
        settings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.5, GridUnitType.Star), MinWidth = 100 });
        settings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.65, GridUnitType.Star), MinWidth = 120 });
        var titleGroup = Labeled(L.T("Guide title"), titleInput); titleGroup.Margin = new Thickness(0, 0, 12, 0); settings.Children.Add(titleGroup);
        var columnChoice = Ui.Choice(new[] { "1", "2", "3", "4", "5", "6" }, "3", value => { columns = int.Parse(value); Refresh(); }, translate: false);
        var columnGroup = Labeled(L.T("Steps per row"), columnChoice); columnGroup.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(columnGroup, 1); settings.Children.Add(columnGroup);
        customColorButton = Ui.Button(L.T("Choose color"), ChooseCustomColor);
        customColorButton.Visibility = Visibility.Collapsed;
        customColorButton.Margin = new Thickness(6, 0, 0, 0);
        customColorButton.Padding = new Thickness(6);
        UpdateCustomColorButton();
        var backgroundChoice = Ui.Choice(new[] { L.T("Dark"), L.T("Light"), L.T("Custom") }, L.T(backgroundMode), value =>
        {
            backgroundMode = value == L.T("Custom") ? "Custom" : value == L.T("Dark") ? "Dark" : "Light";
            customColorButton.Visibility = backgroundMode == "Custom" ? Visibility.Visible : Visibility.Collapsed;
            if (backgroundMode == "Custom") ChooseCustomColor();
        }, translate: false);
        var backgroundRow = new DockPanel();
        DockPanel.SetDock(customColorButton, Dock.Right);
        backgroundRow.Children.Add(customColorButton); backgroundRow.Children.Add(backgroundChoice);
        var backgroundGroup = Labeled(L.T("Export background"), backgroundRow);
        Grid.SetColumn(backgroundGroup, 2); settings.Children.Add(backgroundGroup);
        var settingsSurface = DialogPresentation.Panel(settings, new Thickness(12), "Card");
        settingsSurface.Margin = new Thickness(0, 0, 0, 14);
        DockPanel.SetDock(settingsSurface, Dock.Top); layout.Children.Add(settingsSurface);
        var bottom = new DockPanel();
        export = Ui.Button(L.T("Export guide PNG"), Export, true); export.Content = Ui.IconLabel("Image", L.T("Export guide PNG"), primary: true);
        DockPanel.SetDock(export, Dock.Right); bottom.Children.Add(export);
        var toggleSettings = Ui.ActionButton("Settings", L.T("Settings"), () =>
        {
            settingsSurface.Visibility = settingsSurface.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        });
        toggleSettings.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(toggleSettings, Dock.Left); bottom.Children.Add(toggleSettings);
        status.TextWrapping = TextWrapping.NoWrap; status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.SetBinding(ToolTipProperty, new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = status });
        status.VerticalAlignment = VerticalAlignment.Center; bottom.Children.Add(status);
        var footer = DialogPresentation.Footer(bottom);
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        bool compact = false;
        layout.SizeChanged += (_, e) =>
        {
            bool shortWindow = e.NewSize.Height < 510;
            if (compact == shortWindow) return;
            compact = shortWindow;
            intro.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            toggleSettings.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            settingsSurface.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            footer.Margin = new Thickness(0, compact ? 4 : 12, 0, 0);
            footer.Padding = new Thickness(0, compact ? 4 : 10, 0, 0);
        };
        var workspace = new Grid();
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(292), MinWidth = 230, MaxWidth = 480 });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 255 });
        workspace.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            var picker = workspace.ColumnDefinitions[0];
            picker.MaxWidth = Math.Clamp(e.NewSize.Width - 263, picker.MinWidth, 480);
        };
        var source = new DockPanel();
        var sourceHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 9) };
        var addFiles = Ui.ActionButton("Plus", L.T("Add files"), AddFiles, ButtonKind.Primary);
        addFiles.Margin = new Thickness(4, 0, 0, 0); addFiles.Padding = new Thickness(8, 5, 8, 5);
        DockPanel.SetDock(addFiles, Dock.Right); sourceHeader.Children.Add(addFiles);
        sourceHeader.Children.Add(Ui.Text(L.T("Screenshots"), 15, true));
        DockPanel.SetDock(sourceHeader, Dock.Top); source.Children.Add(sourceHeader);
        var tabs = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 5) };
        foreach (var tab in new[] { folderTab, recentTab })
        {
            Ui.StyleModeTab(tab);
            tab.Padding = new Thickness(4, 4, 4, 4); tab.MinHeight = 32;
            tabs.Children.Add(tab);
        }
        folderTab.Margin = new Thickness(0, 0, 3, 0);
        recentTab.Margin = new Thickness(3, 0, 0, 0);
        DockPanel.SetDock(tabs, Dock.Top); source.Children.Add(tabs);
        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var refresh = Ui.IconButton("Refresh", L.T("Refresh"), () =>
        {
            if (folderTab.IsChecked == true) LoadFolder(selectedFolder ?? screenshotFolder);
            else RefreshRecent();
        });
        refresh.Width = refresh.Height = refresh.MinHeight = 32;
        refresh.Margin = new Thickness(4, 0, 0, 0); refresh.Padding = new Thickness(7);
        DockPanel.SetDock(refresh, Dock.Right); tools.Children.Add(refresh);
        defaultFolder = Ui.IconButton("Undo", L.T("Use default") + " · " + L.T("Screenshot folder"), () =>
        {
            customFolder = false;
            LoadFolder(screenshotFolder);
        });
        defaultFolder.Width = defaultFolder.Height = defaultFolder.MinHeight = 32;
        defaultFolder.Margin = new Thickness(0); defaultFolder.Padding = new Thickness(7);
        DockPanel.SetDock(defaultFolder, Dock.Right); tools.Children.Add(defaultFolder);
        var chooseFolder = Ui.Button(L.T("Choose screenshot folder"), ChooseFolder);
        chooseFolder.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var folderFace = new DockPanel();
        var icon = Ui.Icon("Folder", 15); icon.Margin = new Thickness(0, 0, 7, 0);
        var more = Ui.Icon("Chevron", 13); more.Margin = new Thickness(5, 0, 0, 0);
        DockPanel.SetDock(more, Dock.Right); folderFace.Children.Add(more); folderFace.Children.Add(icon);
        folderLabel.TextWrapping = TextWrapping.NoWrap; folderLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        folderLabel.FontSize = 12; folderLabel.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        folderFace.Children.Add(folderLabel); chooseFolder.Content = folderFace;
        var addLatest = Ui.ActionButton("Capture", L.T("Add latest capture"), AddLatest);
        foreach (var button in new[] { chooseFolder, addLatest })
        {
            button.Margin = new Thickness(0); button.Padding = new Thickness(7, 4, 7, 4); button.MinHeight = 32;
        }
        var context = new Grid(); context.Children.Add(chooseFolder); context.Children.Add(addLatest);
        tools.Children.Add(context); DockPanel.SetDock(tools, Dock.Top); source.Children.Add(tools);
        addSelection = Ui.Button(L.T("Add selected"), AddSelected, true);
        addSelection.Visibility = Visibility.Collapsed; addSelection.Margin = new Thickness(0, 5, 0, 0);
        DockPanel.SetDock(addSelection, Dock.Bottom); source.Children.Add(addSelection);
        var gallery = new StackPanel();
        var files = new StackPanel(); files.Children.Add(folderMessage); files.Children.Add(folderTiles);
        var recent = new StackPanel(); recent.Children.Add(recentMessage); recent.Children.Add(recentTiles);
        gallery.Children.Add(files); gallery.Children.Add(recent);
        void SwitchSource()
        {
            bool folder = folderTab.IsChecked == true;
            files.Visibility = chooseFolder.Visibility = folder ? Visibility.Visible : Visibility.Collapsed;
            recent.Visibility = addLatest.Visibility = folder ? Visibility.Collapsed : Visibility.Visible;
            defaultFolder.Visibility = folder && customFolder ? Visibility.Visible : Visibility.Collapsed;
            if (!folder) RefreshRecent();
            SmoothScroll.ScrollToOffset(galleryScroll, 0);
        }
        folderTab.Checked += (_, _) => SwitchSource();
        recentTab.Checked += (_, _) => SwitchSource();
        folderTab.IsChecked = true;
        ConfigureScroller(galleryScroll, gallery, L.T("Screenshots"));
        source.Children.Add(galleryScroll);
        galleryScroll.ScrollChanged += (_, e) =>
        {
            if (e.OriginalSource == galleryScroll && e.ViewportWidthChange != 0)
                recentTiles.Columns = folderTiles.Columns = Math.Clamp((int)(e.ViewportWidth / 102), 1, 3);
        };
        var sourceSurface = DialogPresentation.Panel(source, new Thickness(12), "Card");
        sourceSurface.Margin = new Thickness(0, 0, 6, 0); workspace.Children.Add(sourceSurface);
        var splitter = new GridSplitter { Width = 8, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext, ResizeDirection = GridResizeDirection.Columns,
            ShowsPreview = true, Cursor = Cursors.SizeWE, Background = Brushes.Transparent };
        var grip = new Border { Width = 2, CornerRadius = new CornerRadius(1), HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 40, 0, 40), IsHitTestVisible = false };
        grip.SetResourceReference(Border.BackgroundProperty, "Divider");
        ToolTipService.SetToolTip(splitter, L.T("Drag to resize screenshot picker"));
        Grid.SetColumn(splitter, 1); workspace.Children.Add(splitter);
        Grid.SetColumn(grip, 1); workspace.Children.Add(grip);
        var builder = new DockPanel();
        var builderSurface = DialogPresentation.Panel(builder, new Thickness(12), "Card");
        builderSurface.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(builderSurface, 2); workspace.Children.Add(builderSurface);
        var builderHeading = Ui.Text(L.T("Guide steps"), 16, true);
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        undoRemoval = Ui.IconButton("Undo", L.T("Restore removed step"), RestoreStep);
        var first = MoveButton(L.T("First step"), -90, () => SmoothScroll.ScrollToOffset(stepsScroll, 0));
        var last = MoveButton(L.T("Last step"), 90, () => SmoothScroll.ScrollToOffset(stepsScroll, stepsScroll.ScrollableHeight));
        foreach (var button in new[] { undoRemoval, first, last })
        {
            button.Width = button.Height = button.MinHeight = 30;
            button.Padding = new Thickness(6); button.Margin = new Thickness(2, 0, 0, 0);
            button.IsEnabled = false; actions.Children.Add(button);
        }
        DockPanel.SetDock(actions, Dock.Right); toolbar.Children.Add(actions);
        toolbar.Children.Add(builderHeading);
        DockPanel.SetDock(toolbar, Dock.Top); builder.Children.Add(toolbar);
        var grid = new Grid();
        ConfigureScroller(stepsScroll, rows, L.T("Guide steps"));
        stepsScroll.ScrollChanged += (_, e) =>
        {
            if (e.OriginalSource != stepsScroll) return;
            if (e.ViewportWidthChange != 0) FitColumns();
            first.IsEnabled = stepsScroll.VerticalOffset > 0;
            last.IsEnabled = stepsScroll.VerticalOffset < stepsScroll.ScrollableHeight;
        };
        grid.Children.Add(stepsScroll);
        empty.Margin = new Thickness(16); empty.TextAlignment = TextAlignment.Center;
        empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center;
        empty.IsHitTestVisible = false; grid.Children.Add(empty);
        builder.Children.Add(grid);
        MediaDrop.AttachTarget(builderSurface, MediaDropKind.Images, items => Task.FromResult(ImportDrop(items)), maximumFiles: 20);
        layout.Children.Add(workspace);
        var card = Ui.Card(layout, 14); card.Margin = new Thickness(0);
        card.SetResourceReference(Border.BackgroundProperty, "GlassSurface"); Content = card;
        Closed += (_, _) => folderLoad?.Cancel();
        LoadFolder(screenshotFolder, initial: true);
        Refresh(); Motion.WindowEntrance(this);
    }

    private static void ConfigureScroller(ScrollViewer viewer, FrameworkElement content, string label)
    {
        viewer.Content = content;
        viewer.Background = Brushes.Transparent;
        viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        viewer.PanningMode = PanningMode.VerticalOnly;
        viewer.SetResourceReference(StyleProperty, "PageScroller");
        // Use the shared thumb and hover states, with a larger grab area in the guide.
        var barStyle = new Style(typeof(ScrollBar), (Style)Application.Current.FindResource(typeof(ScrollBar)));
        barStyle.Setters.Add(new Setter(WidthProperty, 17d));
        viewer.Resources[typeof(ScrollBar)] = barStyle;
        System.Windows.Automation.AutomationProperties.SetName(viewer, label);
        SmoothScroll.Enable(viewer);
    }

    // Only the exported PNG must use the exact column count. Keep editing controls reachable.
    private void FitColumns() => rows.Columns = Math.Clamp((int)(stepsScroll.ViewportWidth / 222), 1, columns);

    private void RestoreStep()
    {
        if (removed is not { } item || steps.Count >= 20) return;
        int index = Math.Min(item.Index, steps.Count);
        steps.Insert(index, item.Step);
        removed = null;
        Refresh(restoring: true);
        Reveal(index);
    }

    private void Reveal(int index)
    {
        if (index < 0 || index >= rows.Children.Count) return;
        var card = (FrameworkElement)rows.Children[index];
        Dispatcher.InvokeAsync(() =>
        {
            if (card.IsVisible) card.BringIntoView(new Rect(0, 0, card.ActualWidth, Math.Min(card.ActualHeight, stepsScroll.ViewportHeight)));
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static StackPanel Labeled(string label, FrameworkElement control)
    {
        var group = new StackPanel();
        var heading = Ui.Text(label, 12, true); heading.Margin = new Thickness(0, 0, 0, 6);
        group.Children.Add(heading); group.Children.Add(control); return group;
    }

    private void UpdateCustomColorButton()
    {
        var contents = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        contents.Children.Add(new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(customExportColor)),
            BorderBrush = Ui.Brush("Stroke"), BorderThickness = new Thickness(1)
        });
        Ui.Tip(customColorButton, L.T("Choose color") + " · " + customExportColor);
        customColorButton.Content = contents;
    }

    private void ChooseCustomColor()
    {
        var picker = new ColorPickerWindow(customExportColor, value =>
        {
            customExportColor = value; UpdateCustomColorButton(); return true;
        }) { Owner = WorkspaceOwner };
        picker.ShowDialog();
    }

    private void RefreshRecent()
    {
        recentTiles.Children.Clear();
        var entries = recentCaptures();
        selection.RemoveAll(item => item.Capture != null && !entries.Contains(item.Capture));
        recentMessage.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var entry in entries)
        {
            var tile = SourceTile(entry.Thumbnail, entry.CreatedAt.ToLocalTime().ToString("t", L.Culture), () => PrepareImage(entry.Image));
            MediaDrop.AttachCaptureSource(tile, entry);
            recentTiles.Children.Add(Selectable(tile, null, entry));
        }
        UpdateSelection();
    }

    private static Button SourceTile(BitmapSource image, string caption, Action add)
    {
        var tile = Ui.Button(caption, add);
        tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        tile.HorizontalAlignment = HorizontalAlignment.Stretch;
        tile.Margin = new Thickness(0); tile.Padding = new Thickness(5);
        tile.BorderThickness = new Thickness(1);
        tile.SetResourceReference(BorderBrushProperty, "Stroke");
        var content = new StackPanel();
        var preview = new Image { Source = image, Height = 78, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        content.Children.Add(preview);
        var label = Ui.Text(caption, 10, muted: true); label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis; content.Children.Add(label);
        tile.Content = content; ToolTipService.SetToolTip(tile, caption); return tile;
    }

    private void ChooseFolder()
    {
        var dialog = new OpenFolderDialog { Title = L.T("Choose screenshot folder") };
        if (selectedFolder != null) dialog.InitialDirectory = selectedFolder;
        if (dialog.ShowDialog(WorkspaceOwner) != true) return;
        customFolder = true;
        LoadFolder(dialog.FolderName);
    }

    private Grid Selectable(Button tile, string? path, CaptureHistoryEntry? capture)
    {
        var cell = new Grid { Margin = new Thickness(0, 0, 6, 7) };
        cell.Children.Add(tile);
        var select = new Button { Cursor = Cursors.Hand };
        string label = L.T("Select screenshot") + " · " + tile.ToolTip;
        Ui.Tip(select, label);
        System.Windows.Automation.AutomationProperties.SetName(select, label);
        Motion.ButtonFeedback(select);
        select.BorderThickness = new Thickness(1);
        select.SetResourceReference(BorderBrushProperty, "Stroke");
        select.Width = select.Height = select.MinHeight = 26;
        select.Padding = new Thickness(5); select.Margin = new Thickness(0, 3, 3, 0);
        select.VerticalAlignment = VerticalAlignment.Top; select.HorizontalAlignment = HorizontalAlignment.Right;
        ResetSelectionButton(select);
        int existing = selection.FindIndex(item => capture != null ? item.Capture == capture :
            string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0) selection[existing] = (select, path, capture);
        select.Click += (_, _) =>
        {
            if (selection.RemoveAll(item => item.Button == select) != 0)
            {
                ResetSelectionButton(select);
            }
            else if (steps.Count + selection.Count < 20) selection.Add((select, path, capture));
            else { status.Text = L.T("A guide can contain up to 20 screenshots."); return; }
            UpdateSelection();
        };
        cell.Children.Add(select);
        return cell;
    }

    private static void ResetSelectionButton(Button button)
    {
        button.Content = Ui.Icon("Plus", 14);
        button.SetResourceReference(BackgroundProperty, "Card");
        System.Windows.Automation.AutomationProperties.SetItemStatus(button, "");
    }

    private void UpdateSelection()
    {
        for (int i = 0; i < selection.Count; i++)
        {
            var button = selection[i].Button;
            button.SetResourceReference(BackgroundProperty, "Accent");
            var number = Ui.Text((i + 1).ToString(L.Culture), 11, true);
            number.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
            button.Content = number;
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, L.T("Step") + " " + number.Text);
        }
        addSelection.Visibility = selection.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        addSelection.Content = L.T("Add selected") + " (" + selection.Count + ")";
    }

    private void AddSelected()
    {
        string? failure = null;
        foreach (var item in selection.ToArray())
        {
            if (steps.Count >= 20) { failure = L.T("A guide can contain up to 20 screenshots."); break; }
            if (item.Capture != null) steps.Add(new Entry(item.Capture.Image));
            else if (!TryAddFile(item.Path!, refresh: false, fromDrop: false)) { failure = status.Text; continue; }
            selection.Remove(item);
            ResetSelectionButton(item.Button);
        }
        UpdateSelection(); Refresh();
        if (failure != null) status.Text = failure;
    }

    internal static string ResolveGuideFolder(string? configured, Func<string> windowsScreenshots) =>
        Directory.Exists(configured) ? configured : windowsScreenshots();

    private void LoadFolder(string path, bool initial = false)
    {
        folderLoad?.Cancel();
        var request = new CancellationTokenSource();
        folderLoad = request;
        FolderReady = PopulateFolderAsync(path, initial, request);
    }

    private async Task PopulateFolderAsync(string path, bool initial, CancellationTokenSource request)
    {
        var token = request.Token;
        folderTiles.Children.Clear();
        defaultFolder.Visibility = customFolder && folderTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (!string.Equals(selectedFolder, path, StringComparison.OrdinalIgnoreCase))
        {
            selection.RemoveAll(item => item.Path != null);
            UpdateSelection();
        }
        folderLabel.Text = L.T("Screenshot folder");
        ToolTipService.SetToolTip(folderLabel, null);
        folderMessage.Text = "…"; folderMessage.Visibility = Visibility.Visible;
        try
        {
            var result = await Task.Run(() =>
            {
                string directory = ResolveGuideFolder(path, () => ScreenshotDirectory.Resolve(null));
                var images = new List<(string Path, BitmapSource Thumbnail)>();
                if (!Directory.Exists(directory)) return (directory, images);
                var paths = Directory.EnumerateFiles(directory)
                    .Where(file => { token.ThrowIfCancellationRequested(); return IsImage(file); })
                    .OrderByDescending(File.GetLastWriteTimeUtc).Take(48);
                foreach (string file in paths)
                {
                    token.ThrowIfCancellationRequested();
                    try { images.Add((file, LoadFile(file, 256))); }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FormatException) { }
                }
                return (directory, images);
            }, token);
            token.ThrowIfCancellationRequested();
            selectedFolder = result.directory;
            folderLabel.Text = Path.GetFileName(Path.TrimEndingDirectorySeparator(selectedFolder)) is { Length: > 0 } name ? name : selectedFolder;
            ToolTipService.SetToolTip(folderLabel, selectedFolder);
            foreach (var (file, thumbnail) in result.images)
            {
                var tile = SourceTile(thumbnail, Path.GetFileName(file), () => PrepareFile(file));
                MediaDrop.AttachFileSource(tile, file);
                folderTiles.Children.Add(Selectable(tile, file, null));
            }
            selection.RemoveAll(item => item.Path != null && !result.images.Any(image =>
                string.Equals(item.Path, image.Path, StringComparison.OrdinalIgnoreCase)));
            UpdateSelection();
            folderMessage.Text = L.T("No screenshots found in this folder.");
            folderMessage.Visibility = result.images.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (initial && result.images.Count == 0 && recentCaptures().Count > 0) recentTab.IsChecked = true;
            if (folderTab.IsChecked == true) SmoothScroll.ScrollToOffset(galleryScroll, 0);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            if (!token.IsCancellationRequested)
            {
                selectedFolder = path;
                selection.RemoveAll(item => item.Path != null);
                UpdateSelection();
                folderMessage.Text = L.T("Could not open screenshot folder: ") + ex.Message;
            }
        }
        finally
        {
            if (folderLoad == request) folderLoad = null;
            request.Dispose();
        }

        static bool IsImage(string file) => Path.GetExtension(file).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp";
    }

    private static BitmapSource LoadFile(string path, int decodeWidth = 0)
    {
        var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
        image.UriSource = new Uri(path); if (decodeWidth > 0) image.DecodePixelWidth = decodeWidth;
        image.EndInit(); image.Freeze(); return image;
    }

    private void PrepareImage(BitmapSource image, string? sourcePath = null)
    {
        if (steps.Count >= 20) { status.Text = L.T("A guide can contain up to 20 screenshots."); return; }
        var editor = new ScreenshotEditorWindow(image, result =>
        {
            steps.Add(new Entry(result, sourcePath: sourcePath)); Refresh();
        }, report, applyToImage: true, applyLabel: "Add edited image", offerOriginal: true, autoRedact: getAutoRedact?.Invoke())
        { Owner = WorkspaceOwner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        editor.ShowDialog();
    }

    private void PrepareFile(string path)
    {
        try { PrepareImage(LoadFile(path), Path.GetFullPath(path)); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException)
        { status.Text = L.T("Could not open screenshot: ") + Path.GetFileName(path); }
    }

    private void EditStep(Entry step)
    {
        var editor = new ScreenshotEditorWindow(step.Image, result =>
        {
            if (!steps.Contains(step)) return;
            step.Image = result; Refresh();
        }, report, applyToImage: true, applyLabel: "Apply to step", autoRedact: getAutoRedact?.Invoke())
        { Owner = WorkspaceOwner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        editor.ShowDialog();
    }

    private void AddFile(string path, bool refresh = true) => TryAddFile(path, refresh, fromDrop: false);

    private bool TryAddFile(string path, bool refresh, bool fromDrop)
    {
        if (steps.Count >= 20) { status.Text = L.T("A guide can contain up to 20 screenshots."); return false; }
        try
        {
            var image = fromDrop ? ImageTransforms.Load(path) : LoadFile(path);
            steps.Add(new Entry(image, sourcePath: Path.GetFullPath(path)));
            if (refresh) Refresh();
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException or UnauthorizedAccessException
            or ArgumentException or FormatException or System.Runtime.InteropServices.ExternalException)
        {
            status.Text = L.T("Could not open screenshot: ") + Path.GetFileName(path);
            return false;
        }
    }

    internal bool ImportDrop(MediaDropItems items)
    {
        int before = steps.Count;
        if (before >= 20) { status.Text = L.T("A guide can contain up to 20 screenshots."); return false; }
        if (items.Image is { } bitmap)
        {
            steps.Add(new Entry(bitmap));
            Refresh();
            return true;
        }

        string? failure = null;
        foreach (string path in items.Paths)
        {
            if (!TryAddFile(path, refresh: false, fromDrop: true)) failure = status.Text;
            if (steps.Count == 20) break;
        }
        Refresh();
        if (failure != null) status.Text = failure;
        if (steps.Count == 20 && items.Paths.Count > steps.Count - before)
            status.Text = L.T("A guide can contain up to 20 screenshots.");
        return steps.Count > before;
    }

    private void AddFiles()
    {
        var dialog = new OpenFileDialog { Title = L.T("Add screenshots"), Filter = L.T("Images|*.png;*.jpg;*.jpeg;*.bmp|All files|*.*"), Multiselect = true, CheckFileExists = true };
        if (selectedFolder != null) dialog.InitialDirectory = selectedFolder;
        if (dialog.ShowDialog(WorkspaceOwner) != true) return;
        if (dialog.FileNames.Length == 1) { PrepareFile(dialog.FileNames[0]); return; }
        foreach (string path in dialog.FileNames) AddFile(path, refresh: false);
        Refresh();
    }
    private void AddLatest()
    {
        var image = latestCapture();
        if (image == null) { status.Text = L.T("Capture a screenshot first."); return; }
        PrepareImage(image);
    }
    private void Move(int index, int delta)
    {
        int target = index + delta;
        if (target < 0 || target >= steps.Count) return;
        (steps[index], steps[target]) = (steps[target], steps[index]); Refresh(); Reveal(target);
    }
    private void Move(Entry step, Entry target)
    {
        int from = steps.IndexOf(step), to = steps.IndexOf(target);
        if (from < 0 || to < 0 || from == to) return;
        steps.RemoveAt(from); steps.Insert(to, step); Refresh(); Reveal(to);
    }
    private static Button MoveButton(string label, int angle, Action action)
    {
        var button = Ui.IconButton("Chevron", label, action);
        if (button.Content is UIElement glyph)
        {
            glyph.RenderTransformOrigin = new Point(.5, .5);
            glyph.RenderTransform = new RotateTransform(angle);
        }
        return button;
    }
    private void Refresh(bool restoring = false)
    {
        var previous = rows.Children.OfType<FrameworkElement>().Select(card => card.Tag).ToArray();
        int previousColumns = rows.Columns;
        FitColumns();
        bool changedColumns = previousColumns != rows.Columns;
        rows.Children.Clear();
        undoRemoval.IsEnabled = removed != null && steps.Count < 20;
        empty.Visibility = steps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (previous.Length > 0 && empty.IsVisible) Motion.Transition(empty);
        export.IsEnabled = steps.Count > 0;
        for (int i = 0; i < steps.Count; i++)
        {
            int index = i; var step = steps[i];
            var detail = new StackPanel();
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var controls = new StackPanel { Orientation = Orientation.Horizontal };
            var up = MoveButton(L.T("Move up"), -90, () => Move(index, -1)); up.IsEnabled = i > 0;
            var down = MoveButton(L.T("Move down"), 90, () => Move(index, 1)); down.IsEnabled = i < steps.Count - 1;
            var remove = Ui.IconButton("Close", L.T("Remove step"), () => { removed = (step, index); steps.Remove(step); Refresh(); });
            var edit = Ui.IconButton("Pen", L.T("Edit image"), () => EditStep(step));
            foreach (var button in new[] { edit, up, down, remove })
            {
                button.Width = button.Height = button.MinHeight = 28;
                button.Margin = new Thickness(0, 0, 2, 0); button.Padding = new Thickness(5);
            }
            controls.Children.Add(edit); controls.Children.Add(up); controls.Children.Add(down); controls.Children.Add(remove);
            DockPanel.SetDock(controls, Dock.Right); bar.Children.Add(controls);
            var number = Ui.Text((i + 1).ToString(L.Culture), 14, true);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = new Border { Child = number, Width = 28, Height = 28, CornerRadius = new CornerRadius(14), HorizontalAlignment = HorizontalAlignment.Left };
            badge.SetResourceReference(Border.BackgroundProperty, "Selected");
            number.SetResourceReference(TextBlock.ForegroundProperty, "AccentOnSurface");
            System.Windows.Automation.AutomationProperties.SetName(badge, L.T("Step") + " " + (i + 1));
            bar.Children.Add(badge);
            detail.Children.Add(bar);
            var caption = MediaWorkspaceLayout.NumericField(step.Caption);
            caption.MaxLength = 500; caption.Height = 74;
            caption.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            caption.PreviewMouseWheel += (_, e) =>
            {
                // Let the card list take over when the caption has no more text in this direction.
                if (e.Delta > 0 ? caption.VerticalOffset > 0 : caption.VerticalOffset + caption.ViewportHeight < caption.ExtentHeight - .5) return;
                var wheel = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    { RoutedEvent = Mouse.PreviewMouseWheelEvent, Source = stepsScroll };
                stepsScroll.RaiseEvent(wheel);
                e.Handled = true;
            };
            caption.TextWrapping = TextWrapping.Wrap;
            caption.AcceptsReturn = true; caption.Margin = new Thickness(0, 8, 0, 0);
            caption.TextChanged += (_, _) => step.Caption = caption.Text;
            System.Windows.Automation.AutomationProperties.SetName(caption, L.T("Step caption") + " " + (i + 1));
            var thumbnail = new Image { Source = step.Image, Stretch = Stretch.Uniform,
                Height = columns == 1 ? 240 : columns == 2 ? 166 : columns == 3 ? 118 : 100 };
            RenderOptions.SetBitmapScalingMode(thumbnail, BitmapScalingMode.HighQuality);
            var frame = new Border { Child = thumbnail, Padding = new Thickness(5), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            frame.SetResourceReference(Border.BackgroundProperty, "Field"); frame.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            Point? dragStart = null;
            Ui.Tip(frame, L.T("Edit image"));
            frame.PreviewMouseLeftButtonDown += (_, e) => dragStart = e.GetPosition(frame);
            frame.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (dragStart == null) return;
                dragStart = null; e.Handled = true;
                EditStep(step);
            };
            frame.MouseLeave += (_, _) => dragStart = null;
            frame.PreviewMouseMove += (_, e) =>
            {
                if (dragStart == null || e.LeftButton != MouseButtonState.Pressed) return;
                var now = e.GetPosition(frame);
                if (Math.Abs(now.X - dragStart.Value.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(now.Y - dragStart.Value.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                dragStart = null;
                draggedStep = step;
                try { DragDrop.DoDragDrop(frame, new DataObject("DesktopToolsGuideStep", "move"), DragDropEffects.Move); }
                finally { draggedStep = null; }
            };
            detail.Children.Add(frame);
            var captionLabel = Ui.Text(L.T("Step caption"), 11, muted: true);
            captionLabel.Margin = new Thickness(0, 10, 0, 0);
            detail.Children.Add(captionLabel); detail.Children.Add(caption);
            var surface = DialogPresentation.Panel(detail, new Thickness(8), "Field");
            surface.Margin = new Thickness(0, 0, 8, 8); surface.AllowDrop = true; surface.VerticalAlignment = VerticalAlignment.Top;
            surface.DragOver += (_, e) =>
            {
                if (draggedStep == null) return;
                e.Effects = DragDropEffects.Move; e.Handled = true;
            };
            surface.Drop += (_, e) =>
            {
                if (draggedStep is not { } dragged) return;
                e.Handled = true; e.Effects = DragDropEffects.Move;
                Move(dragged, step);
            };
            surface.Tag = step;
            rows.Children.Add(surface);
            if (rows.IsVisible && !changedColumns && (index >= previous.Length || previous[index] != step))
                Motion.Transition(surface);
        }
        if (steps.Count > previous.Length && !restoring) Reveal(steps.Count - 1);
        if (changedColumns && rows.IsVisible && steps.Count > 0) Motion.Transition(rows);
        status.Text = steps.Count == 0 ? "" : steps.Count + " / 20 " + L.T("steps");
    }
    private void Export()
    {
        if (steps.Count == 0) return;
        var dialog = new SaveFileDialog { Title = L.T("Export guide PNG"), Filter = "PNG image|*.png", DefaultExt = ".png", AddExtension = true, FileName = "DesktopTools-guide" };
        if (dialog.ShowDialog(WorkspaceOwner) != true) return;
        try
        {
            if (steps.Any(step => step.SourcePath != null && string.Equals(step.SourcePath, Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase)))
            { status.Text = L.T("Choose a different file to keep the original screenshot."); return; }
            Cursor = System.Windows.Input.Cursors.Wait;
            Color background = backgroundMode switch
            {
                "Dark" => Color.FromRgb(6, 6, 6),
                "Custom" => (Color)ColorConverter.ConvertFromString(customExportColor),
                _ => Colors.White
            };
            background.A = 255;
            StepGuideComposer.Save(steps.Select(step => new GuideStep(step.Image, step.Caption)).ToArray(), titleInput.Text, dialog.FileName,
                new GuideLayoutOptions(columns, background));
            status.Text = L.T("Guide saved: ") + dialog.FileName; report(status.Text);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        { status.Text = L.T("Could not export guide: ") + ex.Message; }
        finally { Cursor = null; }
    }
}
