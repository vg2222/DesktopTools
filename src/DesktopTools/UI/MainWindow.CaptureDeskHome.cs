using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using DesktopTools.Extras;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private readonly SemaphoreSlim deskPreviewGate = new(1, 1);
    private CancellationTokenSource? deskPreviewRequest;
    private Image? deskPreview, deskPreviewOutgoing;
    private Guid? selectedDeskCapture, firstDeskCapture;
    private Action? refreshDeskHistory, refreshDeskLibrary;

    private void Home()
    {
        var desk = new Grid();
        desk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65.5, GridUnitType.Star) });
        desk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(15) });
        desk.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34.5, GridUnitType.Star) });
        desk.Children.Add(BuildDeskHistory());
        AddDeskColumn(desk, BuildDeskQuickTools(), 2);
        deskHome.Children.Add(desk);
    }

    private Border BuildDeskHistory()
    {
        var panel = new Grid();
        for (int i = 0; i < 4; i++) panel.RowDefinitions.Add(new RowDefinition { Height = i == 2 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        panel.Children.Add(DeskText(L.T("Recent screenshots"), 28, bold: true));
        var metadata = DeskText("", 12, muted: true);
        metadata.FontFamily = new FontFamily("Consolas");
        metadata.Margin = new Thickness(0, 5, 0, 13);
        metadata.Tag = "desk-capture-metadata";
        Grid.SetRow(metadata, 1);
        panel.Children.Add(metadata);

        var preview = new Image { Stretch = Stretch.Uniform, Tag = "desk-capture-preview", Margin = new Thickness(6) };
        deskPreview = preview;
        var outgoing = new Image { Stretch = Stretch.Uniform, Margin = preview.Margin, Opacity = 0, IsHitTestVisible = false };
        deskPreviewOutgoing = outgoing;
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(outgoing, BitmapScalingMode.HighQuality);
        var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16) };
        empty.Children.Add(DeskIcon("Image", 34, "DeskMuted"));
        var emptyText = DeskText(L.T("No screenshots yet"), 14, muted: true);
        emptyText.TextAlignment = TextAlignment.Center;
        emptyText.Margin = new Thickness(0, 11, 0, 0);
        empty.Children.Add(emptyText);
        var previewContent = new Grid { ClipToBounds = true };
        previewContent.Children.Add(preview);
        previewContent.Children.Add(outgoing);
        previewContent.Children.Add(empty);
        var previewFrame = new Border { Child = previewContent, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        previewFrame.SetResourceReference(Border.BackgroundProperty, "DeskPreview");
        previewFrame.SetResourceReference(Border.BorderBrushProperty, "DeskStroke");
        Grid.SetRow(previewFrame, 2);
        panel.Children.Add(previewFrame);

        var thumbnails = new StackPanel { Orientation = Orientation.Horizontal };
        var filmstrip = new ScrollViewer
        {
            Content = thumbnails, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, 8, 0),
            Tag = "desk-filmstrip"
        };
        filmstrip.Resources[typeof(ScrollBar)] = FindResource("DeskFilmstripBar");
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0), MinHeight = 33 };
        var library = DeskAction("Open library", () => Navigate("Screenshot library"), trailing: "Chevron", size: 12);
        library.Tag = "desk-open-library";
        library.VerticalAlignment = VerticalAlignment.Center;
        library.MinHeight = 32;
        DockPanel.SetDock(library, Dock.Right);
        footer.Children.Add(library);
        footer.Children.Add(filmstrip);
        Grid.SetRow(footer, 3);
        panel.Children.Add(footer);

        var buttons = new Dictionary<Guid, Button>();
        Guid? displayedId = null;
        int fadeRevision = 0;
        void Select(CaptureHistoryEntry entry, bool animate)
        {
            selectedDeskCapture = entry.Id;
            foreach (var (id, button) in buttons)
            {
                bool selected = id == entry.Id;
                Motion.Retarget(button, Motion.SelectionOpacityProperty, selected ? 1 : 0,
                    Motion.HoverDuration, animate && Motion.Enabled && button.IsLoaded);
                AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
            }
            metadata.Text = DeskCaptureMetadata(entry);
            if (displayedId == entry.Id && preview.Source != null) return;
            displayedId = entry.Id;
            int revision = ++fadeRevision;
            // During rapid browsing, preserve the frame the user can see most clearly.
            var previous = outgoing.Source != null && outgoing.Opacity > .5 ? outgoing.Source : preview.Source;
            ResetOutgoingPreview(outgoing);
            preview.Source = entry.Thumbnail;
            if (animate && Motion.Enabled && previous != null)
            {
                // The incoming image is immediately visible under the outgoing image, with no background flash.
                outgoing.Source = previous;
                outgoing.Opacity = 1;
                var fade = Motion.Tween(1, 0, Motion.ContentDuration, Motion.InOut);
                fade.FillBehavior = FillBehavior.HoldEnd;
                fade.Completed += (_, _) =>
                {
                    if (revision == fadeRevision && ReferenceEquals(deskPreviewOutgoing, outgoing)) ResetOutgoingPreview(outgoing);
                };
                outgoing.BeginAnimation(OpacityProperty, fade);
            }
            _ = LoadDeskPreviewAsync(entry, preview);
        }

        void Refresh()
        {
            var entries = controller.CaptureHistory.Entries;
            var latest = entries.FirstOrDefault();
            var selected = selectedDeskCapture == firstDeskCapture ? latest : entries.FirstOrDefault(e => e.Id == selectedDeskCapture) ?? latest;
            firstDeskCapture = latest?.Id;
            selectedDeskCapture = selected?.Id;
            thumbnails.Children.Clear();
            buttons.Clear();
            foreach (var entry in entries)
            {
                var thumb = DeskButton(DeskCaptureMetadata(entry), () => Select(entry, animate: true));
                thumb.Tag = "desk-thumbnail";
                thumb.Width = 138;
                thumb.Height = 78;
                thumb.BorderThickness = new Thickness(2);
                thumb.Padding = new Thickness(3);
                thumb.Margin = new Thickness(0, 0, 7, 0);
                thumb.SetResourceReference(BackgroundProperty, "DeskPreview");
                thumb.SetResourceReference(BorderBrushProperty, "DeskStroke");
                var image = new Image { Source = entry.Thumbnail, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                thumb.Content = image;
                Ui.Tip(thumb, DeskCaptureMetadata(entry));
                buttons.Add(entry.Id, thumb);
                thumbnails.Children.Add(thumb);
            }
            empty.Visibility = selected == null ? Visibility.Visible : Visibility.Collapsed;
            metadata.Visibility = filmstrip.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
            if (selected == null)
            {
                deskPreviewRequest?.Cancel();
                displayedId = null;
                fadeRevision++;
                ResetOutgoingPreview(outgoing);
                preview.Source = null;
                return;
            }
            Select(selected, animate: false);
        }

        refreshDeskHistory = Refresh;
        Refresh();
        return DeskPanel(panel, "DeskRecentPanel");
    }

    private static string DeskCaptureMetadata(CaptureHistoryEntry entry) =>
        $"{entry.CreatedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}   |   {entry.PixelWidth}×{entry.PixelHeight}   |   PNG";

    private async Task LoadDeskPreviewAsync(CaptureHistoryEntry entry, Image preview)
    {
        deskPreviewRequest?.Cancel();
        var request = new CancellationTokenSource();
        deskPreviewRequest = request;
        try
        {
            // Serialize large decodes. Rapidly browsing the strip skips superseded requests.
            await deskPreviewGate.WaitAsync(request.Token);
            BitmapSource image;
            try { image = await Task.Run(() => entry.Image, request.Token); }
            finally { deskPreviewGate.Release(); }
            if (request.IsCancellationRequested || !ReferenceEquals(preview, deskPreview)) return;
            preview.Source = image;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is System.IO.IOException or FormatException or NotSupportedException)
        {
            // A thumbnail remains available if a full-size decode fails.
            System.Diagnostics.Trace.TraceWarning("Capture Desk preview decode failed: {0}", ex.GetType().Name);
        }
        finally
        {
            if (ReferenceEquals(deskPreviewRequest, request)) deskPreviewRequest = null;
            request.Dispose();
        }
    }

    private static void ResetOutgoingPreview(Image outgoing)
    {
        outgoing.BeginAnimation(OpacityProperty, null);
        outgoing.Opacity = 0;
        outgoing.Source = null;
    }

    private void ClearDeskPreview()
    {
        deskPreviewRequest?.Cancel();
        deskPreviewRequest = null;
        if (deskPreview != null) deskPreview.Source = null;
        if (deskPreviewOutgoing != null) ResetOutgoingPreview(deskPreviewOutgoing);
        deskPreview = deskPreviewOutgoing = null;
    }

    private void OnCaptureDeskHistoryChanged()
    {
        if (!IsVisible) return;
        if (currentPage == "Home") refreshDeskHistory?.Invoke();
        else if (currentPage is "Capture" or "Screenshot library") refreshDeskLibrary?.Invoke();
    }

    private Border BuildDeskQuickTools()
    {
        var panel = new DockPanel();
        var settings = DeskAction("Settings", () => Navigate("Settings"), leading: "Settings", size: 13);
        settings.Tag = "desk-settings";
        settings.MinHeight = 33;
        settings.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(settings, Dock.Bottom);
        panel.Children.Add(settings);

        var main = new StackPanel();
        var heading = DeskText(L.T("Quick tools"), 25, bold: true);
        heading.Margin = new Thickness(0, 0, 0, 15);
        main.Children.Add(heading);
        var capture = DeskText(L.T("Capture & record"), 14, muted: true);
        capture.Margin = new Thickness(0, 0, 0, 9);
        main.Children.Add(capture);
        var all = DashboardTools().ToDictionary(t => t.Id);
        AddTool(all["capture"], "Region", "DeskPrimary");
        AddTool(all["record"], "Camera", "DeskSecondary");
        var line = new Border { Height = 1, Margin = new Thickness(0, 13, 0, 13) };
        line.SetResourceReference(Border.BackgroundProperty, "DeskRule");
        main.Children.Add(line);
        var utilities = DeskText(L.T("Utilities"), 14, muted: true);
        utilities.Margin = new Thickness(0, 0, 0, 5);
        main.Children.Add(utilities);
        AddTool(all["ocr"], "ScanText");
        AddTool(all["draw"], "Pen");
        AddTool(all["notes"], "Notes");
        var toolScroller = new ScrollViewer
        {
            Content = main, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
        };
        SmoothScroll.Enable(toolScroller);
        panel.Children.Add(toolScroller);
        return DeskPanel(panel, "DeskToolsPanel");

        void AddTool(DashboardTool tool, string icon, string? face = null)
        {
            bool primary = face == "DeskPrimary";
            var button = DeskAction(tool.Title, tool.Launch, icon, face == null ? "Chevron" : null, face == null ? 14 : 16, primary);
            button.Tag = "launch-" + tool.Id;
            button.MinHeight = face == null ? 40 : 47;
            if (face != null) button.SetResourceReference(BackgroundProperty, face);
            if (primary)
            {
                button.SetResourceReference(ForegroundProperty, "DeskInk");
                button.SetResourceReference(BorderBrushProperty, "DeskFocus");
            }
            button.Margin = new Thickness(0, 0, 0, 2);
            main.Children.Add(button);
            void Refresh() => button.IsEnabled = tool.Enabled();
            Refresh();
            stateRefreshers.Add(Refresh);
        }
    }

    private static Button DeskAction(string label, Action click, string? leading = null, string? trailing = null, double size = 14, bool primary = false)
    {
        var text = L.T(label);
        var button = DeskButton(text, click);
        button.Padding = new Thickness(10, 3, 9, 3);
        var row = new DockPanel();
        string color = primary ? "DeskInk" : "DeskText";
        if (leading != null)
        {
            var icon = leading switch
            {
                "Region" => DeskLineIcon("M7,3 H3 V7 M17,3 H21 V7 M3,17 V21 H7 M17,21 H21 V17", color),
                "Camera" => DeskLineIcon("M3,6 H15 Q17,6 17,8 V17 Q17,19 15,19 H3 Q1,19 1,17 V8 Q1,6 3,6 Z M17,11 L23,7 V18 L17,14", color),
                "ScanText" => DeskLineIcon("M7,2 H2 V7 M17,2 H22 V7 M2,17 V22 H7 M17,22 H22 V17 M7,9 V7 H17 V9 M12,7 V17 M9,17 H15", color),
                _ => DeskIcon(leading, size <= 13 ? 17 : 21, color)
            };
            icon.Margin = new Thickness(0, 0, size <= 13 ? 7 : 12, 0);
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
        }
        if (trailing != null)
        {
            var arrow = DeskIcon(trailing, 13, "DeskMuted");
            arrow.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(arrow, Dock.Right);
            row.Children.Add(arrow);
        }
        var copy = DeskText(text, size, bold: size >= 14);
        copy.SetResourceReference(TextBlock.ForegroundProperty, color);
        row.Children.Add(copy);
        button.Content = row;
        return button;
    }

    private static Path DeskLineIcon(string data, string brush)
    {
        var icon = new Path { Data = Geometry.Parse(data), Stretch = Stretch.Uniform, Width = 21, Height = 21,
            StrokeThickness = 1.65, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
        icon.SetResourceReference(Shape.StrokeProperty, brush);
        return icon;
    }

    private static Border DeskPanel(UIElement child, string brush)
    {
        var panel = new Grid();
        var padding = new Border { Child = child, Padding = new Thickness(20, 17, 20, 15) };
        panel.Children.Add(padding);
        var rim = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(9), IsHitTestVisible = false, Opacity = 0 };
        rim.SetResourceReference(Border.BorderBrushProperty, "DeskPanelRim");
        panel.Children.Add(rim);
        var border = new Border { Child = panel, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) };
        border.MouseEnter += (_, _) => Motion.Retarget(rim, OpacityProperty,
            SystemParameters.HighContrast ? 0 : .42, Motion.HoverDuration, Motion.Enabled);
        border.MouseLeave += (_, _) => Motion.Retarget(rim, OpacityProperty, 0, Motion.HoverDuration, Motion.Enabled);
        border.SetResourceReference(Border.BackgroundProperty, brush);
        border.SetResourceReference(Border.BorderBrushProperty, "DeskPanelRim");
        return border;
    }
}
