using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;

namespace DesktopTools.Extras;

/// <summary>A local, single-clip editor. Edited playback uses the same render path as export.</summary>
internal sealed class VideoEditorWindow : ToolWorkspaceWindow, IUnsavedWork
{
    private readonly Action<string> report;
    private readonly Func<string, IReadOnlyList<RecordingMarker>> loadMarkers;
    private readonly StackPanel markerBar = new() { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 9) };
    private readonly MediaElement media = new()
    {
        LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual,
        Stretch = Stretch.Uniform, ScrubbingEnabled = true
    };
    private readonly DispatcherTimer playbackTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer seekTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly DispatcherTimer previewTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private bool previewPending, previewRendering;
    private int editRevision;
    private double? pendingSeek;
    private readonly Slider seek = new() { Minimum = 0, Maximum = 1, Margin = new Thickness(10, 0, 10, 0) };
    private readonly TextBlock clock = Ui.Text("0:00 / 0:00", 12, muted: true);
    private readonly TextBlock fileLabel = Ui.Text(L.T("Open a video to begin."), 12, muted: true);
    private readonly TextBlock previewLabel = Ui.Text(L.T("Original video"), 13, true);
    private readonly TextBlock status = Ui.Text(L.T("Trim, remove a section, crop, rotate, and save a copy."), 12, muted: true);
    private readonly Button empty;
    private readonly TextBlock keptDuration = Ui.Text("", 13, true);
    private readonly Border importSurface;
    private readonly DockPanel editorArea = new();
    private readonly TextBox trimStart = NumberBox(), trimEnd = NumberBox();
    private readonly TextBox cutStart = NumberBox(), cutEnd = NumberBox();
    private readonly TextBox cropX = NumberBox(), cropY = NumberBox(), cropWidth = NumberBox(), cropHeight = NumberBox();
    private readonly CheckBox removeSection, mute;
    private readonly ComboBox rotation, cropRatio, playbackSpeed, outputQuality;
    private ComboBox saveAs = null!, animationRate = null!, animationWidth = null!;
    private readonly TextBlock animationEstimate = Ui.Text("", 12, muted: true);
    private StackPanel animationOptionsPanel = null!;
    private readonly DispatcherTimer estimateTimer = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private CancellationTokenSource? estimateCancellation;
    private const string FormatMp4 = "MP4 video", FormatGif = "GIF animation", FormatWebp = "Animated WebP";
    private readonly Slider audioVolume = new() { Minimum = 0, Maximum = 200, Value = 100, TickFrequency = 5, IsSnapToTickEnabled = true };
    private readonly TextBlock audioVolumeLabel = Ui.Text("100%", 12, muted: true);
    private readonly Slider outputPercent = new() { Minimum = 10, Maximum = 100, Value = 100, TickFrequency = 1, IsSnapToTickEnabled = true };
    private readonly TextBlock outputSize = Ui.Text("", 12, muted: true);
    private readonly Grid editPanel = new();
    private readonly VideoTrimTimeline timeline = new();
    private readonly TransformHandles cropHandles = new() { Visibility = Visibility.Collapsed, DimOutsideSelection = true };
    private readonly Expander cropExpander;
    private readonly UniformGrid cutFields = new() { Columns = 2, Visibility = Visibility.Collapsed };
    private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100, Height = 3, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 5, 0, 5) };
    private readonly Button openButton, playButton, resetButton, previewButton, originalButton, exportButton, cancelButton, saveFrameButton;
    private readonly HashSet<string> scratchFiles = new(StringComparer.OrdinalIgnoreCase);
    private VideoInfo? source;
    private VideoEdit? savedEdit;
    public bool HasUnsavedChanges
    {
        get { if (source == null) return busy; try { return busy || ReadEdit() != savedEdit; } catch (ArgumentException) { return true; } }
    }
    public async Task<bool> SaveCopyAsync(Window owner) { await RenderAsync(false, owner); return !HasUnsavedChanges; }
    private CancellationTokenSource? operation;
    private CancellationTokenSource? thumbnailLoading;
    private Task thumbnailTask = Task.CompletedTask;
    private string? renderedPreview;
    private bool busy, closed, updating, playing, mediaOpened, seeking, showingEdited;
    private bool frameInspectorActive;
    private bool cropEditing;
    private Int32Rect appliedCrop;
    private readonly StackPanel cropActions = new();
    private readonly Button editCropButton;
    private readonly TranscriptStore? transcripts;
    private readonly TranscriptPanel? transcriptPanel;
    private readonly Action<string> showInspector;

    public VideoEditorWindow(Action<string> report, Func<string, IReadOnlyList<RecordingMarker>>? loadMarkers = null, TranscriptStore? transcripts = null, AppController? controller = null)
    {
        this.report = report; this.loadMarkers = loadMarkers ?? (_ => []); this.transcripts = transcripts;
        UseWorkspaceFrame = false;
        Title = L.T("Video Editor"); Width = 1120; Height = 740; MinWidth = 900; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; Background = Brushes.Transparent;
        UtilityWindowChrome.EnableBackdrop(this);

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = UtilityWindowChrome.Header(this, Title, Close, L.T("Close video editor"), allowMinimize: true, allowMaximize: true, icon: "Video");
        SetWorkspaceHeader(header); AddRow(root, header, 0);

        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        openButton = Ui.Button(L.T("Open video"), async () => await OpenAsync()); openButton.Content = Ui.IconLabel("Folder", L.T("Open video")); openButton.Tag = "import-video";
        DockPanel.SetDock(openButton, Dock.Right);
        fileLabel.TextTrimming = TextTrimming.CharacterEllipsis; fileLabel.TextWrapping = TextWrapping.NoWrap;
        fileLabel.VerticalAlignment = VerticalAlignment.Center;
        var mediaHeader = new StackPanel(); mediaHeader.Children.Add(toolbar);
        mediaHeader.Children.Add(new ScrollViewer { Content = markerBar, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled });

        var stage = new Grid { MinHeight = 140 };
        empty = Ui.ImportPrompt("Video", L.T("Open video"), L.T("Choose or drop a video to edit a copy."), async () => await OpenAsync()); empty.Tag = "import-video-empty";
        stage.Children.Add(media);
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        empty.VerticalAlignment = VerticalAlignment.Center;
        importSurface = MediaWorkspaceLayout.Stage(empty);
        importSurface.Margin = new Thickness(0, 0, 0, 4);
        stage.Children.Add(cropHandles); stage.SizeChanged += (_, _) => UpdateCropHandles();
        cropHandles.Changed += (rect, _) =>
        {
            if (source == null || cropHandles.Bounds.Width <= 0 || cropHandles.Bounds.Height <= 0) return;
            var bounds = cropHandles.Bounds;
            int x = Math.Clamp((int)Math.Round((rect.X - bounds.X) / bounds.Width * source.Width), 0, source.Width - 1);
            int y = Math.Clamp((int)Math.Round((rect.Y - bounds.Y) / bounds.Height * source.Height), 0, source.Height - 1);
            int right = Math.Clamp((int)Math.Round((rect.Right - bounds.X) / bounds.Width * source.Width), x + 1, source.Width);
            int bottom = Math.Clamp((int)Math.Round((rect.Bottom - bounds.Y) / bounds.Height * source.Height), y + 1, source.Height);
            updating = true; cropX.Text = x.ToString(); cropY.Text = y.ToString(); cropWidth.Text = (right - x).ToString(); cropHeight.Text = (bottom - y).ToString(); updating = false; CropChanged();
        };
        var stageFrame = new Border { Child = stage, Background = Brushes.Black, CornerRadius = new CornerRadius(12), Padding = new Thickness(4) };
        AutomationProperties.SetName(media, L.T("Video playback"));

        var playback = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        playback.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        playback.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        playback.ColumnDefinitions.Add(new ColumnDefinition());
        playback.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        playback.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        playButton = Ui.IconButton("Play", L.T("Play"), TogglePlayback); playButton.Margin = new Thickness(0, 0, 10, 0); playback.Children.Add(playButton);
        previewLabel.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(previewLabel, 1); playback.Children.Add(previewLabel);
        Grid.SetColumn(seek, 2); playback.Children.Add(seek);
        playbackSpeed = Ui.Choice(new[] { "0.5×", "0.75×", "1×", "1.25×", "1.5×", "2×" }, "1×",
            value => media.SpeedRatio = double.Parse(value.TrimEnd('×'), CultureInfo.InvariantCulture), translate: false);
        playbackSpeed.Width = playbackSpeed.MinWidth = 108; playbackSpeed.MinHeight = 38; playbackSpeed.Margin = new Thickness(0, 0, 12, 0); playbackSpeed.ToolTip = L.T("Preview playback speed; export keeps the original speed.");
        AutomationProperties.SetName(playbackSpeed, L.T("Preview speed")); Grid.SetColumn(playbackSpeed, 3); playback.Children.Add(playbackSpeed);
        clock.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(clock, 4); playback.Children.Add(clock);
        AutomationProperties.SetName(seek, L.T("Playback position"));

        var timing = new StackPanel();
        var trimHeading = new DockPanel();
        DockPanel.SetDock(keptDuration, Dock.Right);
        trimHeading.Children.Add(keptDuration);
        trimHeading.Children.Add(Ui.Text(L.T("Keep range"), 15, true));
        timing.Children.Add(trimHeading);
        var trimHint = Ui.Text(L.T("Drag the timeline ends to keep a range. Click inside it to move the playhead."), 12, muted: true);
        trimHint.Margin = new Thickness(0, 6, 0, 2);
        timing.Children.Add(trimHint);
        var trim = new UniformGrid { Columns = 2, Margin = new Thickness(-5, 12, -5, 0) };
        trim.Children.Add(Field(L.T("Start (seconds)"), trimStart)); trim.Children.Add(Field(L.T("End (seconds)"), trimEnd)); timing.Children.Add(trim);
        var markers = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 10) };
        foreach (var (label, box) in new[] { ("Start at playhead", trimStart), ("End at playhead", trimEnd) })
        {
            var target = box;
            var marker = Ui.Button(L.T(label), () =>
            {
                // The timeline tracks source time even when playing a trimmed copy.
                if (source != null) target.Text = timeline.Position.ToString("0.###", CultureInfo.CurrentCulture);
            });
            marker.Margin = new Thickness(3, 0, 3, 6); marker.MinHeight = 36; marker.Padding = new Thickness(4);
            marker.Content = Ui.Text(L.T(label), 12, true);
            markers.Children.Add(marker);
        }
        timing.Children.Add(markers);
        removeSection = Ui.Toggle(false, _ => Changed());
        timing.Children.Add(ToggleLabel(L.T("Remove a middle section"), removeSection));
        cutFields.Margin = new Thickness(-5, 12, -5, 0);
        cutFields.Children.Add(Field(L.T("Remove from (seconds)"), cutStart)); cutFields.Children.Add(Field(L.T("Remove to (seconds)"), cutEnd)); timing.Children.Add(cutFields);
        removeSection.Checked += (_, _) =>
        {
            cutFields.Visibility = Visibility.Visible;
            Motion.Reveal(cutFields);
            if (!updating) cutFields.BringIntoView();
        };
        removeSection.Unchecked += (_, _) => cutFields.Visibility = Visibility.Collapsed;

        var frame = new StackPanel();
        var crop = new UniformGrid { Columns = 2, Margin = new Thickness(-5, 0, -5, 0) };
        crop.Children.Add(Field(L.T("Crop X"), cropX)); crop.Children.Add(Field(L.T("Crop Y"), cropY));
        crop.Children.Add(Field(L.T("Width"), cropWidth)); crop.Children.Add(Field(L.T("Height"), cropHeight));
        rotation = Ui.Choice(new[] { "0°", "90°", "180°", "270°" }, "0°", _ => Changed(), translate: false);
        mute = Ui.Toggle(false, _ => Changed());
        var muteRow = ToggleLabel(L.T("Mute audio"), mute); muteRow.Margin = new Thickness(0, 0, 0, 12); frame.Children.Add(muteRow);
        var editorContent = new StackPanel(); editorContent.Children.Add(editPanel);
        var editorScroll = new ScrollViewer { Content = editorContent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SmoothScroll.Enable(editorScroll);

        var feedback = new StackPanel(); feedback.Children.Add(progress); feedback.Children.Add(status);
        resetButton = Ui.ActionButton("RotateLeft", L.T("Reset"), Reset, ButtonKind.Ghost);
        originalButton = Ui.ActionButton("Video", L.T("Show original"), ToggleBeforeAfter, ButtonKind.Ghost);
        previewButton = Ui.Button(L.T("Refresh preview"), async () => await RenderAsync(previewOnly: true));
        previewButton.Content = Ui.IconLabel("Refresh", L.T("Refresh preview"));
        exportButton = Ui.Button(L.T("Export MP4"), async () => await RenderAsync(previewOnly: false), true);
        cancelButton = Ui.ActionButton("Close", L.T("Cancel"), () => { previewPending = false; previewTimer.Stop(); operation?.Cancel(); }, ButtonKind.Ghost);
        var workspace = new Grid(); workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.7, GridUnitType.Star), MinWidth = 260 });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
        workspace.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 320, MaxWidth = 580 });
        AddRow(root, editorArea, 1);
        DockPanel.SetDock(mediaHeader, Dock.Top); editorArea.Children.Add(mediaHeader);
        exportButton.Content = Ui.IconLabel("Save", L.T("Export MP4"), primary: true); exportButton.MinHeight = 37;
        DockPanel.SetDock(exportButton, Dock.Right); toolbar.Children.Add(exportButton); toolbar.Children.Add(openButton);
        var identity = Ui.Icon("Video", 22); identity.Margin = new Thickness(4, 0, 9, 0); DockPanel.SetDock(identity, Dock.Left); toolbar.Children.Add(identity);
        toolbar.Children.Add(fileLabel);
        var viewer = new DockPanel();
        var previewBar = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        DockPanel.SetDock(originalButton, Dock.Right); previewBar.Children.Add(originalButton);
        var heading = Ui.Text(L.T("Preview"), 14, true); heading.VerticalAlignment = VerticalAlignment.Center; previewBar.Children.Add(heading);
        DockPanel.SetDock(previewBar, Dock.Top); viewer.Children.Add(previewBar);
        var timelineTools = new StackPanel();
        timelineTools.Children.Add(playback);
        AutomationProperties.SetName(timelineTools, L.T("Timeline"));
        timelineTools.Children.Add(timeline);
        var transportSurface = MediaWorkspaceLayout.Status(timelineTools);
        transportSurface.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(transportSurface, Dock.Bottom); editorArea.Children.Add(transportSurface);
        editorArea.Children.Add(workspace);
        viewer.Children.Add(stageFrame); workspace.Children.Add(MediaWorkspaceLayout.Panel(viewer));
        var splitter = new GridSplitter { Width = 10, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeWE };
        var splitterSurface = new FrameworkElementFactory(typeof(Grid)); splitterSurface.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var splitterHandle = new FrameworkElementFactory(typeof(Border), "Handle");
        splitterHandle.SetValue(Border.BackgroundProperty, new DynamicResourceExtension("Stroke"));
        splitterHandle.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        splitterHandle.SetValue(WidthProperty, 3d); splitterHandle.SetValue(HeightProperty, 42d);
        splitterHandle.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center); splitterHandle.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        splitterSurface.AppendChild(splitterHandle);
        var splitterTemplate = new ControlTemplate(typeof(GridSplitter)) { VisualTree = splitterSurface };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Accent"), "Handle"));
        splitterTemplate.Triggers.Add(hover); splitter.Template = splitterTemplate;
        Ui.Tip(splitter, L.T("Drag to resize editor settings"));
        AutomationProperties.SetName(splitter, L.T("Resize editor settings")); Grid.SetColumn(splitter, 1); workspace.Children.Add(splitter);
        var volumeHeading = new DockPanel(); DockPanel.SetDock(audioVolumeLabel, Dock.Right); volumeHeading.Children.Add(audioVolumeLabel);
        volumeHeading.Children.Add(Ui.Text(L.T("Audio volume"), 12, true)); frame.Children.Add(volumeHeading);
        audioVolume.Margin = new Thickness(0, 5, 0, 15); frame.Children.Add(audioVolume);
        AutomationProperties.SetName(audioVolume, L.T("Audio volume"));
        audioVolume.ValueChanged += (_, _) => { audioVolumeLabel.Text = $"{audioVolume.Value:0}%"; Changed(); };
        var rotateAction = Ui.IconButton("RotateRight", L.T("Clockwise rotation"), () => rotation.SelectedIndex = (rotation.SelectedIndex + 1) % 4);
        cropRatio = Ui.Choice(new[] { "Free", "Original", "1:1", "4:3", "16:9", "9:16" }, "Free", ApplyCropRatio);
        AutomationProperties.SetName(cropRatio, L.T("Aspect ratio"));
        var cropOptions = new StackPanel();
        var cropHelp = Ui.Text(L.T("Drag the handles to resize the crop or drag inside to move it."), 12, muted: true); cropHelp.Margin = new Thickness(0, 0, 0, 10); cropOptions.Children.Add(cropHelp);
        editCropButton = Ui.Button(L.T("Edit crop"), BeginCrop); editCropButton.Content = Ui.IconLabel("Crop", L.T("Edit crop")); editCropButton.Margin = new Thickness(0, 0, 0, 10); cropOptions.Children.Add(editCropButton);
        cropOptions.Children.Add(Field(L.T("Aspect ratio"), cropRatio));
        cropOptions.Children.Add(crop);
        cropExpander = new Expander { Header = Ui.IconLabel("Crop", L.T("Crop")), Content = cropOptions, IsExpanded = false, Margin = new Thickness(0, 0, 0, 8) }; frame.Children.Add(cropExpander);
        var rotationRow = new DockPanel();
        rotateAction.VerticalAlignment = VerticalAlignment.Bottom; rotateAction.Margin = new Thickness(8, 0, 0, 12);
        DockPanel.SetDock(rotateAction, Dock.Right); rotationRow.Children.Add(rotateAction);
        rotationRow.Children.Add(Field(L.T("Clockwise rotation"), rotation));
        frame.Children.Add(rotationRow);
        var applyCrop = Ui.Button(L.T("Apply crop"), ApplyCrop, true); applyCrop.Content = Ui.IconLabel("Check", L.T("Apply crop"), primary: true); applyCrop.Margin = new Thickness(0, 0, 0, 8); cropActions.Children.Add(applyCrop);
        var cropSecondary = new WrapPanel(); cropSecondary.Children.Add(Ui.Button(L.T("Reset crop"), ResetCrop)); cropSecondary.Children.Add(Ui.Button(L.T("Cancel"), CancelCrop)); cropActions.Children.Add(cropSecondary);
        var outputSettings = new StackPanel(); outputSettings.Children.Add(Ui.Text(L.T("Output size"), 13, true));
        var presets = new UniformGrid { Columns = 4, Margin = new Thickness(0, 8, 0, 8) };
        foreach (int percent in new[] { 25, 50, 75, 100 }) { int value = percent; var preset = Ui.Button($"{percent}%", () => outputPercent.Value = value); preset.Padding = new Thickness(8, 5, 8, 5); preset.MinWidth = 0; presets.Children.Add(preset); }
        outputSettings.Children.Add(presets); outputSettings.Children.Add(outputPercent); outputSettings.Children.Add(outputSize);
        outputQuality = Ui.Choice(new[] { "Standard", "High", "Maximum" }, "Standard", _ => Changed());
        outputSize.Margin = new Thickness(0, 8, 0, 14); outputSettings.Children.Add(Field(L.T("Export quality"), outputQuality));
        // Share as a short looping animation instead of a video: README images, bug reports, chat.
        saveAs = Ui.Choice(new[] { FormatMp4, FormatGif, FormatWebp }, FormatMp4, _ => AnimationChoiceChanged());
        outputSettings.Children.Add(Field(L.T("Save as"), saveAs));
        animationRate = Ui.Choice(new[] { "10", "15", "20", "25" }, "15", _ => AnimationChoiceChanged(), translate: false);
        animationWidth = Ui.Choice(new[] { "480", "640", "800", "1024", "Original" }, "640", _ => AnimationChoiceChanged());
        animationOptionsPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 7, 0, 0) };
        animationOptionsPanel.Children.Add(Field(L.T("Frames per second"), animationRate));
        animationOptionsPanel.Children.Add(Field(L.T("Maximum width"), animationWidth));
        animationEstimate.Margin = new Thickness(0, 8, 0, 0); animationEstimate.TextWrapping = TextWrapping.Wrap; animationOptionsPanel.Children.Add(animationEstimate);
        outputSettings.Children.Add(animationOptionsPanel);
        estimateTimer.Tick += async (_, _) => { estimateTimer.Stop(); await UpdateAnimationEstimateAsync(); };
        saveFrameButton = Ui.Button(L.T("Save current frame as PNG"), async () => await SaveFrameAsync());
        saveFrameButton.Content = Ui.IconLabel("Image", L.T("Save frame PNG"));
        Ui.Tip(saveFrameButton, L.T("Save current frame as PNG"));
        AutomationProperties.SetName(outputPercent, L.T("Output size")); outputPercent.ValueChanged += (_, _) => Changed();
        cropExpander.Expanded += (_, _) => { if (!frameInspectorActive) return; BeginCrop(); };
        cropExpander.Collapsed += (_, _) =>
        {
            cropHandles.Visibility = Visibility.Collapsed;
            if (cropEditing) CancelCrop();
        };
        var timingSection = new Border { Child = timing, Padding = new Thickness(6, 8, 6, 8) };
        var frameSection = MediaWorkspaceLayout.Section("Frame and sound", "Crop, rotate, or remove audio from the exported copy.", frame);
        var outputSection = MediaWorkspaceLayout.Section("Output", "Scale the final frame while keeping the source unchanged.", outputSettings);
        editPanel.Children.Add(timingSection); editPanel.Children.Add(frameSection); editPanel.Children.Add(outputSection);
        var tabButtons = new Dictionary<string, Button>();
        var inspectorTabs = new System.Windows.Controls.Primitives.UniformGrid { Columns = transcripts == null ? 3 : 2, Margin = new Thickness(-3, 0, -3, 12) };
        var exportActions = new StackPanel();
        if (transcripts != null)
        {
            transcriptPanel = new TranscriptPanel(controller, transcripts, () => media.Position, position =>
            {
                if (source == null) return;
                if (showingEdited) ShowOriginal();
                QueueSeek(position.TotalSeconds);
            }, report) { Visibility = Visibility.Collapsed };
        }
        string? lastInspector = null;
        void InspectorMode(string mode)
        {
            if (mode == "Transcript" && transcriptPanel == null) mode = "Timing";
            if (lastInspector == mode) return;
            if (cropEditing && mode != "Frame")
            {
                if (!CommitCrop()) return;
                Changed();
            }
            bool transcript = mode == "Transcript";
            editorScroll.Visibility = exportActions.Visibility = transcript ? Visibility.Collapsed : Visibility.Visible;
            if (transcriptPanel != null) transcriptPanel.Visibility = transcript ? Visibility.Visible : Visibility.Collapsed;
            frameInspectorActive = mode == "Frame";
            timingSection.Visibility = mode == "Timing" ? Visibility.Visible : Visibility.Collapsed;
            frameSection.Visibility = mode == "Frame" ? Visibility.Visible : Visibility.Collapsed;
            outputSection.Visibility = mode == "Output" ? Visibility.Visible : Visibility.Collapsed;
            MediaWorkspaceLayout.SelectTab(tabButtons, mode);
            SmoothScroll.ScrollToOffset(editorScroll, 0);
            if (lastInspector != null && lastInspector != mode)
                Motion.Transition(transcript ? transcriptPanel! : editPanel);
            lastInspector = mode;
            if (mode != "Frame") cropHandles.Visibility = Visibility.Collapsed;
            else if (cropExpander.IsExpanded && !cropEditing) cropExpander.IsExpanded = false;
        }
        var tabs = new List<(string, string, string)> { ("Timing", "Timer", "Timing"), ("Frame", "Crop", "Frame"), ("Output", "File", "Output") };
        if (transcriptPanel != null) tabs.Add(("Transcript", "Text", "Transcript"));
        foreach (var (key, icon, label) in tabs)
        {
            string selected = key; var button = MediaWorkspaceLayout.Tab(icon, label, () => InspectorMode(selected));
            button.Margin = new Thickness(3);
            tabButtons[key] = button; inspectorTabs.Children.Add(button);
        }
        var inspector = new DockPanel(); var inspectorCard = MediaWorkspaceLayout.Panel(inspector); Grid.SetColumn(inspectorCard, 2); workspace.Children.Add(inspectorCard);
        var inspectorTitle = Ui.Text(L.T("Edit video"), 14, true); inspectorTitle.Margin = new Thickness(0, 4, 0, 12); DockPanel.SetDock(inspectorTitle, Dock.Top); inspector.Children.Add(inspectorTitle);
        DockPanel.SetDock(cropActions, Dock.Bottom);
        inspector.Children.Add(cropActions);
        previewButton.Margin = new Thickness(0, 8, 0, 0); exportActions.Children.Add(previewButton);
        var utilityActions = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) }; foreach (var button in new[] { saveFrameButton, resetButton }) { button.Margin = new Thickness(0, 0, 6, 0); utilityActions.Children.Add(button); } exportActions.Children.Add(utilityActions);
        editorContent.Children.Add(exportActions); DockPanel.SetDock(inspectorTabs, Dock.Top); inspector.Children.Add(inspectorTabs);
        var inspectorBody = new Grid(); inspectorBody.Children.Add(editorScroll); if (transcriptPanel != null) inspectorBody.Children.Add(transcriptPanel); inspector.Children.Add(inspectorBody);
        var statusRow = new DockPanel();
        DockPanel.SetDock(cancelButton, Dock.Right);
        cancelButton.Margin = new Thickness(10, 0, 0, 0);
        statusRow.Children.Add(cancelButton);
        feedback.VerticalAlignment = VerticalAlignment.Center;
        statusRow.Children.Add(feedback);
        var feedbackSurface = MediaWorkspaceLayout.Status(statusRow); feedbackSurface.Margin = new Thickness(0, 10, 0, 0); AddRow(root, feedbackSurface, 2);
        InspectorMode("Timing"); showInspector = InspectorMode;
        // Keep the unloaded workspace measured, but out of the focus and hit-test paths.
        editorArea.Visibility = Visibility.Hidden;
        AddRow(root, importSurface, 1);
        root.KeyDown += (_, e) =>
        {
            if (e.Handled || source == null || busy || !mediaOpened ||
                System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.None ||
                e.OriginalSource is TextBoxBase or ButtonBase or ComboBox or Slider) return;
            if (e.Key == System.Windows.Input.Key.Space)
            {
                if (!e.IsRepeat) TogglePlayback();
                e.Handled = true;
            }
        };
        var card = Ui.Card(root, 20); card.Margin = new Thickness(0); card.CornerRadius = new CornerRadius(20); card.SetResourceReference(Border.BackgroundProperty, "GlassSurface"); card.SetResourceReference(Border.BorderBrushProperty, "GlassRim"); Content = card;
        MediaDrop.AttachTarget(card, MediaDropKind.Videos, ImportDropAsync, () => !busy && !closed);

        AutomationProperties.SetName(timeline, L.T("Keep range"));
        timeline.RangeChanged += (start, end) => { updating = true; trimStart.Text = start.ToString("0.###", CultureInfo.CurrentCulture); trimEnd.Text = end.ToString("0.###", CultureInfo.CurrentCulture); updating = false; Changed(); };
        timeline.CutChanged += (start, end) => { updating = true; cutStart.Text = start.ToString("0.###", CultureInfo.CurrentCulture); cutEnd.Text = end.ToString("0.###", CultureInfo.CurrentCulture); updating = false; Changed(); };
        timeline.SeekRequested += position => { if (source == null || busy) return; if (showingEdited) ShowOriginal(); QueueSeek(position); };
        timeline.SeekCompleted += ApplyPendingSeek;
        foreach (var input in new[] { trimStart, trimEnd, cutStart, cutEnd }) input.TextChanged += (_, _) => Changed();
        foreach (var input in new[] { cropX, cropY, cropWidth, cropHeight }) input.TextChanged += (_, _) => CropChanged();
        foreach (var input in new[] { cropWidth, cropHeight }) input.TextChanged += (_, _) => { if (!updating) cropRatio.SelectedItem = "Free"; };
        seek.ValueChanged += (_, _) =>
        {
            if (updating) return;
            QueueSeek(seek.Value);
        };
        seek.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => seeking = true));
        seek.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { seeking = false; ApplyPendingSeek(); }));
        playbackTimer.Tick += OnPlaybackTick;
        seekTimer.Tick += OnSeekTick;
        previewTimer.Tick += async (_, _) =>
        {
            previewTimer.Stop();
            if (!previewPending || cropEditing || busy || closed || !WorkspaceVisible || WorkspaceOwner.WindowState == WindowState.Minimized || source == null) return;
            try { ReadEdit(); } catch (ArgumentException) { return; }
            await RenderAsync(previewOnly: true);
        };
        media.MediaOpened += (_, _) =>
        {
            if (closed || source == null) return;
            mediaOpened = true;
            if (media.NaturalDuration.HasTimeSpan) seek.Maximum = Math.Max(.001, media.NaturalDuration.TimeSpan.TotalSeconds);
            ApplyPendingSeek(); RefreshEnabled(); UpdateClock();
        };
        media.MediaEnded += (_, _) => { CancelPendingSeek(); PausePlayback(); media.Position = TimeSpan.Zero; UpdatePosition(); };
        media.MediaFailed += (_, _) =>
        {
            if (closed) return;
            CancelPendingSeek(); PausePlayback(); mediaOpened = false; RefreshEnabled();
            status.Text = L.T("Windows could not play this video. You can still try exporting it.");
        };
        WorkspaceVisibility += () => { if (!WorkspaceVisible) { CancelPendingSeek(); PausePlayback(); PausePreview(); } else SchedulePreview(); };
        Closed += (_, _) =>
        {
            closed = true; previewTimer.Stop(); operation?.Cancel(); transcriptPanel?.Flush(); transcriptPanel?.Cancel(); transcriptPanel?.Detach(); thumbnailLoading?.Cancel(); ReleaseMedia(); playbackTimer.Tick -= OnPlaybackTick; seekTimer.Tick -= OnSeekTick;
            timeline.Thumbnails = Array.Empty<System.Windows.Media.Imaging.BitmapSource>();
            foreach (string path in scratchFiles) _ = DeleteScratchAsync(path);
        };
        RefreshEnabled();
    }

    private static TextBox NumberBox()
    {
        var box = new TextBox { MinWidth = 58, MinHeight = 38, Text = "0", FontSize = 14, Padding = new Thickness(8, 5, 8, 5) };
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        // Native TextBoxView owns text padding; the outer frame must not apply it twice.
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost"); host.SetValue(FocusableProperty, false);
        border.AppendChild(host); box.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = border }; return box;
    }
    private static StackPanel Field(string label, FrameworkElement input)
    {
        double inset = input is TextBox ? 5 : 0;
        var field = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(inset, 0, inset, 12) };
        if (input is ComboBox choice) { choice.MinWidth = 0; choice.MinHeight = 40; choice.FontSize = 14; }
        var caption = Ui.Text(label, 12, muted: true); caption.Margin = new Thickness(0, 0, 0, 6);
        field.Children.Add(caption); field.Children.Add(input); AutomationProperties.SetName(input, label); return field;
    }
    private static StackPanel ToggleLabel(string label, CheckBox toggle)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        toggle.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(toggle);
        var text = Ui.Text(label, 12); text.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(text);
        AutomationProperties.SetName(toggle, label); return row;
    }
    private static void AddRow(Grid grid, UIElement element, int row) { Grid.SetRow(element, row); grid.Children.Add(element); }

    private async Task OpenAsync()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = L.T("Open video"), Filter = L.T("Video files|*.mp4;*.mov;*.m4v;*.avi;*.wmv;*.mkv|All files|*.*"), CheckFileExists = true
        };
        if (dialog.ShowDialog(WorkspaceOwner) == true) await ImportDropAsync(new MediaDropItems([dialog.FileName]));
    }

    internal async Task<bool> ImportDropAsync(MediaDropItems items)
    {
        if (busy || closed || items.Paths.Count != 1) return false;
        if (HasUnsavedChanges && !MediaDrop.ConfirmReplacement(WorkspaceOwner)) return false;
        return await LoadAsync(items.Paths[0]);
    }

    private async Task SaveFrameAsync()
    {
        if (source == null || busy || !mediaOpened) return;
        string path = showingEdited && renderedPreview != null ? renderedPreview : source.Path;
        double position = media.Position.TotalSeconds;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = L.T("Save current frame as PNG"), Filter = L.T("PNG image|*.png"), DefaultExt = ".png", AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(source.Path) + "-frame-" + Math.Max(0, position).ToString("0.000", CultureInfo.InvariantCulture) + ".png",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(WorkspaceOwner) != true) return;
        var cancellation = BeginOperation(L.T("Saving frame…"), indeterminate: true);
        try
        {
            var frameSource = path == source.Path ? source : await VideoEditorService.ProbeAsync(path, cancellation.Token);
            await VideoEditorService.SaveFrameAsync(frameSource, Math.Clamp(position, 0, frameSource.Duration), dialog.FileName, cancellation.Token, overwrite: true);
            status.Text = L.T("Frame saved as PNG.");
        }
        catch (OperationCanceledException) { status.Text = L.T("Operation canceled."); }
        catch (Exception ex) { ShowError(ex); }
        finally { EndOperation(cancellation); }
    }

    internal async Task<bool> LoadAsync(string path)
    {
        if (busy || closed) return false;
        var cancellation = BeginOperation(L.T("Opening video…"), indeterminate: true);
        try
        {
            VideoInfo loaded = await VideoEditorService.ProbeAsync(path, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested(); if (closed) return false;
            new VideoEdit(0, loaded.Duration).Validate(loaded);
            source = loaded; fileLabel.Text = Path.GetFileName(loaded.Path);
            ShowRecordingMarkers(loaded.Path);
            if (transcriptPanel != null) _ = transcriptPanel.LoadVideoAsync(loaded);
            fileLabel.ToolTip = L.F($"{loaded.Width} × {loaded.Height} px · {loaded.Duration:0.###} seconds");
            bool firstLoad = importSurface.IsVisible;
            importSurface.Visibility = Visibility.Collapsed;
            editorArea.Visibility = Visibility.Visible;
            if (firstLoad) Motion.Reveal(editorArea);
            Reset();
            if ((Application.Current as App)?.Controller?.Settings.VideoMuteOnOpen == true) mute.IsChecked = true;
            savedEdit = ReadEdit();
            status.Text = L.T("Original loaded. The preview updates automatically after you edit.");
            timeline.Thumbnails = Array.Empty<System.Windows.Media.Imaging.BitmapSource>();
            thumbnailTask = LoadThumbnailsAsync(loaded);
            return true;
        }
        catch (OperationCanceledException) { if (!closed) status.Text = L.T("Operation canceled."); }
        catch (Exception ex) { ShowError(ex); }
        finally { EndOperation(cancellation); }
        return false;
    }
    /// <summary>Shows the Transcript tab, when the editor has one.</summary>
    internal void ShowTranscriptTab() => showInspector("Transcript");
    internal TranscriptPanel? Transcript => transcriptPanel;

    internal async Task LoadAndSeekAsync(string path, TimeSpan position)
    {
        if (source?.Path != path) await LoadAsync(path);
        if (source?.Path == path)
        {
            QueueSeek(position.TotalSeconds);
            if (WorkspaceVisible) ApplyPendingSeek();
        }
    }
    private void ShowRecordingMarkers(string path)
    {
        markerBar.Children.Clear();
        var markers = loadMarkers(path);
        timeline.Markers = markers; timeline.InvalidateVisual();
        markerBar.Visibility = markers.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (markers.Count == 0) return;
        var heading = Ui.Text($"{L.T("Recording markers")} · {markers.Count}", 12, true);
        heading.VerticalAlignment = VerticalAlignment.Center; heading.Margin = new Thickness(0, 0, 10, 0); markerBar.Children.Add(heading);
        foreach (var marker in markers)
        {
            var position = marker.Position;
            var chipContent = new StackPanel { Orientation = Orientation.Horizontal };
            var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(244, 174, 65)), VerticalAlignment = VerticalAlignment.Center };
            chipContent.Children.Add(dot);
            var label = Ui.Text($"{marker.Number}  {RecordingTime.Format(position, compact: true)}", 12, true);
            label.Margin = new Thickness(7, 0, 0, 0); chipContent.Children.Add(label);
            var chip = new Border { Child = chipContent, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 0, 7, 0), Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{L.T("Marker")} {marker.Number} · {RecordingTime.Format(position, compact: true)}" };
            chip.SetResourceReference(Border.BackgroundProperty, "Field"); chip.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            chip.MouseLeftButtonUp += (_, _) =>
            {
                if (showingEdited) ShowOriginal();
                QueueSeek(position.TotalSeconds);
            };
            markerBar.Children.Add(chip);
        }
    }

    private async Task LoadThumbnailsAsync(VideoInfo loaded)
    {
        thumbnailLoading?.Cancel();
        using var cancellation = new CancellationTokenSource();
        thumbnailLoading = cancellation;
        try
        {
            var thumbnails = await VideoEditorService.ThumbnailsAsync(loaded, cancellation.Token);
            if (!closed && !cancellation.IsCancellationRequested && ReferenceEquals(source, loaded))
            { timeline.Thumbnails = thumbnails; timeline.InvalidateVisual(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); } // Thumbnail failures must not block editing/export.
        finally { if (ReferenceEquals(thumbnailLoading, cancellation)) thumbnailLoading = null; }
    }

    private void Reset()
    {
        if (source == null) return;
        cropEditing = false; appliedCrop = new Int32Rect(0, 0, source.Width, source.Height);
        editRevision++; previewPending = false; previewTimer.Stop(); if (previewRendering) operation?.Cancel();
        updating = true;
        trimStart.Text = "0"; trimEnd.Text = source.Duration.ToString("R", CultureInfo.CurrentCulture);
        cutStart.Text = (source.Duration / 3).ToString("0.###", CultureInfo.CurrentCulture);
        cutEnd.Text = (source.Duration * 2 / 3).ToString("0.###", CultureInfo.CurrentCulture);
        cropX.Text = "0"; cropY.Text = "0";
        cropWidth.Text = source.Width.ToString(CultureInfo.CurrentCulture); cropHeight.Text = source.Height.ToString(CultureInfo.CurrentCulture);
        removeSection.IsChecked = false; mute.IsChecked = false; rotation.SelectedIndex = 0; outputPercent.Value = 100;
        audioVolume.Value = 100; outputQuality.SelectedItem = "Standard";
        cropRatio.SelectedItem = "Free"; cropHandles.KeepRatio = false;
        updating = false; InvalidatePreview(); RefreshEnabled();
        status.Text = L.T("Original video. Your source file stays unchanged.");
    }

    private void ApplyCropRatio(string value)
    {
        if (updating || source == null) return;
        cropHandles.KeepRatio = value != "Free";
        if (value == "Free") return;
        double ratio = value switch { "1:1" => 1, "4:3" => 4d / 3, "16:9" => 16d / 9, "9:16" => 9d / 16, _ => source.Width / (double)source.Height };
        int width = source.Width, height = Math.Max(2, (int)Math.Round(width / ratio));
        if (height > source.Height) { height = source.Height; width = Math.Max(2, (int)Math.Round(height * ratio)); }
        updating = true;
        cropX.Text = ((source.Width - width) / 2).ToString(CultureInfo.CurrentCulture);
        cropY.Text = ((source.Height - height) / 2).ToString(CultureInfo.CurrentCulture);
        cropWidth.Text = width.ToString(CultureInfo.CurrentCulture); cropHeight.Text = height.ToString(CultureInfo.CurrentCulture);
        updating = false; CropChanged();
    }

    private void BeginCrop()
    {
        if (source == null || closed || (busy && !previewRendering)) return;
        cropEditing = true; previewTimer.Stop();
        editRevision++; if (previewRendering) operation?.Cancel();
        InvalidatePreview(); RefreshEnabled(); QueueAnimationEstimate();
        previewLabel.Text = L.T("Editing crop"); status.Text = L.T("Adjust the frame on the original video, then choose Apply crop.");
    }
    private void CropChanged()
    {
        if (updating || source == null || closed) return;
        if (!cropEditing) BeginCrop();
        editRevision++; previewPending = true; previewTimer.Stop();
        if (previewRendering) operation?.Cancel();
        InvalidatePreview(); RefreshEnabled();
        previewLabel.Text = L.T("Editing crop"); status.Text = L.T("Adjust the frame on the original video, then choose Apply crop.");
    }
    private bool CommitCrop()
    {
        try
        {
            ReadEdit();
            appliedCrop = new Int32Rect(ReadPixels(cropX), ReadPixels(cropY), ReadPixels(cropWidth), ReadPixels(cropHeight));
            cropEditing = false; return true;
        }
        catch (ArgumentException ex) { ShowError(ex); return false; }
    }
    private void ApplyCrop() { if (source != null && CommitCrop()) Changed(); }
    private void SetCropFields(Int32Rect rect)
    {
        updating = true;
        try
        {
            cropX.Text = rect.X.ToString(CultureInfo.CurrentCulture); cropY.Text = rect.Y.ToString(CultureInfo.CurrentCulture);
            cropWidth.Text = rect.Width.ToString(CultureInfo.CurrentCulture); cropHeight.Text = rect.Height.ToString(CultureInfo.CurrentCulture);
            cropRatio.SelectedItem = "Free"; cropHandles.KeepRatio = false;
        }
        finally { updating = false; }
    }
    private void ResetCrop() { if (source == null) return; SetCropFields(new Int32Rect(0, 0, source.Width, source.Height)); CropChanged(); }
    private void CancelCrop() { if (source == null) return; SetCropFields(appliedCrop); cropEditing = false; Changed(); }

    private void Changed()
    {
        if (updating || source == null || closed) return;
        editRevision++; previewPending = true; if (previewRendering) operation?.Cancel();
        InvalidatePreview(); RefreshEnabled();
        previewLabel.Text = L.T(cropEditing ? "Editing crop" : "Preview pending");
        status.Text = L.T(cropEditing ? "Adjust the frame on the original video, then choose Apply crop." : "Showing the original while your changes are prepared. The preview updates automatically.");
        SchedulePreview();
    }

    private void SchedulePreview()
    {
        previewTimer.Stop();
        if (previewPending && !cropEditing && !busy && !closed && WorkspaceVisible && WorkspaceOwner.WindowState != WindowState.Minimized) previewTimer.Start();
    }
    private void PausePreview()
    {
        previewTimer.Stop();
        if (previewRendering) { previewPending = true; operation?.Cancel(); }
    }

    private void InvalidatePreview()
    {
        CancelPendingSeek();
        string? previous = renderedPreview; renderedPreview = null;
        if (source != null && (showingEdited || media.Source == null || media.Source.LocalPath != source.Path)) SetPlaybackSource(source.Path, source.Duration, edited: false);
        else PausePlayback();
        if (previous != null) _ = DeleteScratchAsync(previous);
    }

    private void ShowOriginal()
    {
        if (source == null || busy) return;
        previewPending = false; previewTimer.Stop();
        SetPlaybackSource(source.Path, source.Duration, edited: false);
        status.Text = L.T("Original video. Your source file stays unchanged."); RefreshEnabled();
    }
    private void ToggleBeforeAfter()
    {
        if (source == null || busy) return;
        if (showingEdited) { ShowOriginal(); return; }
        if (renderedPreview == null || !File.Exists(renderedPreview)) return;
        try
        {
            SetPlaybackSource(renderedPreview, ReadEdit().OutputDuration(source), edited: true);
            status.Text = L.T("Edited preview ready. Press Play to review before exporting.");
            RefreshEnabled();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private VideoEdit ReadEdit()
    {
        bool remove = removeSection.IsChecked == true;
        var edit = new VideoEdit(ReadSeconds(trimStart), ReadSeconds(trimEnd), remove,
            remove ? ReadSeconds(cutStart) : 0, remove ? ReadSeconds(cutEnd) : 0,
            ReadPixels(cropX), ReadPixels(cropY), ReadPixels(cropWidth), ReadPixels(cropHeight), Math.Max(0, rotation.SelectedIndex) * 90, mute.IsChecked == true, (int)outputPercent.Value,
            (int)audioVolume.Value, outputQuality.SelectedItem?.ToString() ?? "Standard");
        edit.Validate(source!); return edit;
    }
    private static double ReadSeconds(TextBox input)
    {
        if ((double.TryParse(input.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) ||
             double.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) && double.IsFinite(value)) return value;
        throw new ArgumentException(L.T("Enter a valid number of seconds."));
    }
    private static int ReadPixels(TextBox input)
    {
        if (int.TryParse(input.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) ||
            int.TryParse(input.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return value;
        throw new ArgumentException(L.T("Enter whole pixel crop coordinates and dimensions."));
    }

    private AnimatedFormat? SelectedAnimation => (saveAs?.SelectedItem as string) switch { FormatGif => AnimatedFormat.Gif, FormatWebp => AnimatedFormat.WebP, _ => null };
    private AnimatedOptions? ReadAnimationOptions() => SelectedAnimation is AnimatedFormat format
        ? new AnimatedOptions(format, int.Parse(animationRate.SelectedItem as string ?? "15", CultureInfo.InvariantCulture),
            animationWidth.SelectedItem as string is { } w && int.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) ? width : 0)
        : null;
    private void AnimationChoiceChanged()
    {
        if (saveAs == null || animationOptionsPanel == null) return;
        animationOptionsPanel.Visibility = SelectedAnimation == null ? Visibility.Collapsed : Visibility.Visible;
        string label = SelectedAnimation switch { AnimatedFormat.Gif => "Export GIF", AnimatedFormat.WebP => "Export WebP", _ => "Export MP4" };
        exportButton.Content = Ui.IconLabel("Save", L.T(label), primary: true);
        QueueAnimationEstimate();
    }
    private void QueueAnimationEstimate()
    {
        estimateCancellation?.Cancel();
        if (SelectedAnimation == null || source == null) { animationEstimate.Text = ""; return; }
        animationEstimate.Text = L.T("Estimating file size…");
        estimateTimer.Stop(); estimateTimer.Start();
    }
    private async Task UpdateAnimationEstimateAsync()
    {
        var options = ReadAnimationOptions(); var video = source;
        if (options == null || video == null || closed) return;
        estimateCancellation?.Cancel(); var cancellation = estimateCancellation = new CancellationTokenSource();
        try
        {
            var edit = ReadEdit();
            long bytes = await AnimatedExport.EstimateBytesAsync(video, edit, options, cancellation.Token);
            var (width, height) = AnimatedExport.FrameSize(video, edit, options);
            if (cancellation.IsCancellationRequested || closed) return;
            string size = bytes >= 1_048_576 ? $"{bytes / 1_048_576d:0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";
            animationEstimate.Text = L.F($"Up to about {size} · {width} × {height} px · {AnimatedExport.FrameCount(video, edit, options)} frames");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (!closed && !cancellation.IsCancellationRequested) animationEstimate.Text = L.T("The size could not be estimated."); }
    }

    private async Task RenderAsync(bool previewOnly, Window? dialogOwner = null)
    {
        if (source == null || busy || closed) return;
        if (cropEditing && !CommitCrop()) return;
        var originalSource = source;
        VideoEdit edit;
        try { edit = ReadEdit(); } catch (Exception ex) { ShowError(ex); return; }
        string output;
        if (previewOnly)
        {
            output = Path.Combine(Path.GetTempPath(), "DesktopTools-video-preview-" + Guid.NewGuid().ToString("N") + ".mp4");
            scratchFiles.Add(output);
        }
        else
        {
            var animation = ReadAnimationOptions();
            string extension = animation == null ? ".mp4" : AnimatedExport.Extension(animation.Format);
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = L.T(animation == null ? "Export MP4" : animation.Format == AnimatedFormat.Gif ? "Export GIF" : "Export WebP"),
                Filter = animation == null ? L.T("MP4 video|*.mp4") : animation.Format == AnimatedFormat.Gif ? L.T("GIF animation|*.gif") : L.T("Animated WebP|*.webp"),
                DefaultExt = extension, AddExtension = true, FileName = Path.GetFileNameWithoutExtension(source.Path) + "-edited" + extension, OverwritePrompt = true
            };
            if (dialog.ShowDialog(dialogOwner ?? WorkspaceOwner) != true) return;
            output = dialog.FileName;
        }
        if (closed || busy || !ReferenceEquals(source, originalSource)) return;
        int revision = editRevision;
        previewTimer.Stop(); previewPending = false; previewRendering = previewOnly;
        var cancellation = BeginOperation(previewOnly ? L.T("Preparing edited preview…") : L.T("Exporting video…"));
        if (previewOnly) previewLabel.Text = L.T("Updating preview…");
        bool keepPreview = false;
        try
        {
            var indicator = new Progress<double>(value =>
            {
                if (!closed && ReferenceEquals(operation, cancellation) && double.IsFinite(value)) progress.Value = Math.Clamp(value, 0, 100);
            });
            if (!previewOnly && ReadAnimationOptions() is { } animationOptions)
            {
                if (File.Exists(output)) File.Delete(output); // the save dialog already confirmed replacing it
                await AnimatedExport.ExportAsync(source, edit, output, animationOptions, indicator, cancellation.Token);
            }
            else await VideoEditorService.ExportAsync(source, edit, output, indicator, cancellation.Token);
            if (previewOnly) cancellation.Token.ThrowIfCancellationRequested();
            if (closed || (previewOnly && (revision != editRevision || !ReferenceEquals(source, originalSource)))) return;
            if (previewOnly)
            {
                string? previous = renderedPreview; renderedPreview = output;
                SetPlaybackSource(output, edit.OutputDuration(source), edited: true); keepPreview = true;
                if (previous != null) _ = DeleteScratchAsync(previous);
                status.Text = L.T("Edited preview ready. Press Play to review before exporting.");
            }
            else
            {
                savedEdit = edit; status.Text = L.F($"Saved video copy: {output}"); report(L.T("Video copy saved."));
                if (ReadAnimationOptions() == null) OfferRetimedCaptions(originalSource, edit, output);
            }
        }
        catch (OperationCanceledException) { if (!closed) status.Text = L.T("Operation canceled."); }
        catch (Exception ex) { ShowError(ex); }
        finally
        {
            if (previewOnly && !keepPreview) _ = DeleteScratchAsync(output);
            EndOperation(cancellation);
        }
    }

    /// <summary>After an MP4 export of a transcribed video, offers captions retimed to the copy and saves them next to it.</summary>
    private void OfferRetimedCaptions(VideoInfo original, VideoEdit edit, string output)
    {
        if (transcripts == null || closed) return;
        transcriptPanel?.Flush();
        var lines = transcriptPanel?.LinesFor(original.Path) ?? transcripts.Load(original.Path)?.Lines;
        if (lines == null || lines.Count == 0) return;
        var retimed = CaptionFiles.Retime(lines, edit, original);
        if (retimed.Count == 0) return;
        if (!TranscriptPanel.Confirm(WorkspaceOwner, L.T("Save captions for the copy?"), L.T("Captions are matched to the edited video and saved next to it."), L.T("Save captions"))) return;
        try
        {
            string? written = transcripts.WriteCaptionFile(output, retimed, path => TranscriptPanel.Confirm(WorkspaceOwner, L.T("Replace the caption file?"),
                L.F($"{Path.GetFileName(path)} is already next to the video and was not written by DesktopTools. Replace it with the new transcript?"), L.T("Replace")));
            if (written != null) status.Text += "\n" + L.F($"Captions saved: {written}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { status.Text += "\n" + L.F($"Captions could not be saved: {ex.Message}"); }
    }

    private CancellationTokenSource BeginOperation(string message, bool indeterminate = false)
    {
        CancelPendingSeek(); PausePlayback(); busy = true; operation = new CancellationTokenSource();
        status.Text = message; progress.Value = 0; progress.IsIndeterminate = indeterminate; progress.Visibility = Visibility.Visible;
        RefreshEnabled(); return operation;
    }
    private void EndOperation(CancellationTokenSource cancellation)
    {
        if (ReferenceEquals(operation, cancellation))
        {
            operation = null; busy = false; previewRendering = false;
            if (!showingEdited) previewLabel.Text = L.T(cropEditing ? "Editing crop" : previewPending ? "Preview pending" : "Original video");
            if (!closed) { progress.IsIndeterminate = false; progress.Visibility = Visibility.Collapsed; RefreshEnabled(); }
            SchedulePreview();
        }
        cancellation.Dispose();
    }
    private void ShowError(Exception ex)
    {
        if (closed) return;
        status.Text = L.F($"Video operation failed: {ex.Message}"); report(status.Text);
    }
    private void RefreshEnabled()
    {
        bool ready = source != null && !busy && !closed;
        if (source != null)
        {
            try
            {
                var edit = ReadEdit();
                var size = edit.OutputSize(source);
                outputSize.Text = $"{outputPercent.Value:0}% · {size.Width} × {size.Height} px";
                keptDuration.Text = FormatTime(edit.OutputDuration(source));
                AutomationProperties.SetName(keptDuration, L.T("Duration") + " " + keptDuration.Text);
            }
            catch (ArgumentException) { keptDuration.Text = outputSize.Text = "—"; }
        }
        empty.IsEnabled = openButton.IsEnabled = !busy && !closed; editPanel.IsEnabled = source != null && (!busy || previewRendering) && !closed;
        resetButton.IsEnabled = ready; previewButton.IsEnabled = ready; exportButton.IsEnabled = ready;
        saveFrameButton.IsEnabled = ready && mediaOpened;
        originalButton.IsEnabled = ready && (showingEdited || renderedPreview != null);
        string previewAction = L.T(showingEdited ? "Show original" : "Show edited");
        Ui.Tip(originalButton, previewAction);
        originalButton.Content = Ui.IconLabel("Video", previewAction, 16, false, 13);
        System.Windows.Automation.AutomationProperties.SetName(originalButton, previewAction);
        playButton.IsEnabled = ready && mediaOpened;
        seek.IsEnabled = ready && mediaOpened; cutFields.IsEnabled = removeSection.IsChecked == true;
        timeline.IsEnabled = editPanel.IsEnabled;
        cropActions.Visibility = cropEditing ? Visibility.Visible : Visibility.Collapsed;
        cropActions.IsEnabled = source != null && (!busy || previewRendering) && !closed;
        editCropButton.IsEnabled = ready && !cropEditing;
        editCropButton.Visibility = cropEditing ? Visibility.Collapsed : Visibility.Visible;
        foreach (var action in new[] { exportButton, previewButton, saveFrameButton, resetButton, originalButton })
            action.Visibility = cropEditing ? Visibility.Collapsed : Visibility.Visible;
        cropHandles.Visibility = cropEditing && frameInspectorActive && cropExpander.IsExpanded && !showingEdited ? Visibility.Visible : Visibility.Collapsed;
        cropHandles.IsEnabled = editPanel.IsEnabled && !showingEdited; UpdateCropHandles();
        if (source != null && double.TryParse(trimStart.Text, out double start) && double.TryParse(trimEnd.Text, out double end)) timeline.SetRange(source.Duration, start, end);
        timeline.CutStart = removeSection.IsChecked == true && double.TryParse(cutStart.Text, out double removedStart) ? removedStart : null;
        timeline.CutEnd = double.TryParse(cutEnd.Text, out double removedEnd) ? removedEnd : 0;
        cancelButton.IsEnabled = busy && !closed;
        cancelButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateCropHandles()
    {
        if (source == null || cropHandles.IsDragging || cropHandles.ActualWidth <= 0 || cropHandles.ActualHeight <= 0) return;
        double scale = Math.Min(cropHandles.ActualWidth / source.Width, cropHandles.ActualHeight / source.Height);
        var bounds = new Rect((cropHandles.ActualWidth - source.Width * scale) / 2, (cropHandles.ActualHeight - source.Height * scale) / 2, source.Width * scale, source.Height * scale);
        cropHandles.Bounds = bounds;
        if (int.TryParse(cropX.Text, out int x) && int.TryParse(cropY.Text, out int y) && int.TryParse(cropWidth.Text, out int width) && int.TryParse(cropHeight.Text, out int height) && width > 0 && height > 0)
            cropHandles.Selection = new Rect(bounds.X + Math.Clamp(x, 0, source.Width - 1) * scale, bounds.Y + Math.Clamp(y, 0, source.Height - 1) * scale, Math.Min(width, source.Width - Math.Clamp(x, 0, source.Width - 1)) * scale, Math.Min(height, source.Height - Math.Clamp(y, 0, source.Height - 1)) * scale);
        cropHandles.InvalidateVisual();
    }

    private void SetPlaybackSource(string path, double duration, bool edited)
    {
        ReleaseMedia(); showingEdited = edited;
        previewLabel.Text = edited ? L.T("Edited preview") : L.T("Original video");
        updating = true; seek.Maximum = Math.Max(.001, duration); seek.Value = 0; updating = false;
        media.Source = new Uri(Path.GetFullPath(path)); media.Pause(); UpdateClock();
    }
    private void TogglePlayback()
    {
        if (source == null || busy || !mediaOpened || !WorkspaceVisible) return;
        if (playing) PausePlayback();
        else { media.Play(); playing = true; playButton.Content = Ui.Icon("Pause"); Ui.Tip(playButton, L.T("Pause")); AutomationProperties.SetName(playButton, L.T("Pause")); playbackTimer.Start(); }
    }
    private void PausePlayback()
    {
        playbackTimer.Stop(); if (!playing) return;
        media.Pause(); playing = false;
        playButton.Content = Ui.Icon("Play"); Ui.Tip(playButton, L.T("Play")); AutomationProperties.SetName(playButton, L.T("Play"));
    }
    private void ReleaseMedia()
    {
        CancelPendingSeek(); PausePlayback(); mediaOpened = false; media.Close(); media.Source = null;
    }
    private void QueueSeek(double position)
    {
        if (source == null || busy || closed || !WorkspaceVisible || WorkspaceOwner.WindowState == WindowState.Minimized || !double.IsFinite(position)) return;
        pendingSeek = Math.Clamp(position, 0, seek.Maximum);
        updating = true; seek.Value = pendingSeek.Value; updating = false; UpdateClock();
        if (mediaOpened) seekTimer.Start();
    }
    private void OnSeekTick(object? sender, EventArgs args) => ApplyPendingSeek();
    private void ApplyPendingSeek()
    {
        seekTimer.Stop();
        if (closed || busy || !WorkspaceVisible || WorkspaceOwner.WindowState == WindowState.Minimized) { pendingSeek = null; return; }
        if (!mediaOpened || pendingSeek is not double position) return;
        pendingSeek = null;
        media.Position = TimeSpan.FromSeconds(Math.Clamp(position, 0, seek.Maximum));
    }
    private void CancelPendingSeek() { seekTimer.Stop(); pendingSeek = null; seeking = false; }
    private void OnPlaybackTick(object? sender, EventArgs e)
    {
        if (!WorkspaceVisible || !playing) { PausePlayback(); return; }
        if (!seeking && !timeline.IsScrubbing && pendingSeek == null) UpdatePosition();
    }
    private void UpdatePosition()
    {
        updating = true; seek.Value = Math.Clamp(media.Position.TotalSeconds, 0, seek.Maximum); updating = false; UpdateClock();
    }
    private void UpdateClock()
    {
        clock.Text = FormatTime(seek.Value) + " / " + FormatTime(seek.Maximum);
        double position = seek.Value;
        if (showingEdited && source != null)
        {
            try { var edit = ReadEdit(); position += edit.Start; if (edit.RemoveSection && position >= edit.CutStart) position += edit.CutEnd - edit.CutStart; }
            catch (ArgumentException) { }
        }
        timeline.Position = position; timeline.InvalidateVisual();
    }
    private static string FormatTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss", CultureInfo.CurrentCulture) : time.ToString(@"m\:ss", CultureInfo.CurrentCulture);
    }
    private static async Task DeleteScratchAsync(string path)
    {
        // Only caller-generated preview paths enter this method. WPF can release its file handle asynchronously.
        for (int attempt = 0; attempt < 30; attempt++)
        {
            try { File.Delete(path); return; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            await Task.Delay(200).ConfigureAwait(false);
        }
    }
}
