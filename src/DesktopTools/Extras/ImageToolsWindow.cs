using DesktopTools.Localization;
using DesktopTools.Core;
using DesktopTools.Native;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal sealed class ImageToolsWindow : ToolWorkspaceWindow, IUnsavedWork
{
    private readonly Action<string> report;
    private readonly Func<IReadOnlyList<string>> readMissingRuntime;
    private readonly TextBlock runtimeWarning = Ui.Text("", 12);
    private readonly Button runtimeHelp;
    private readonly Image preview;
    private readonly Grid previewStage = new();
    private readonly ScanOverlay removalGlass = new();
    private readonly ImageEditCanvas editCanvas = new() { Margin = new Thickness(12) };
    private readonly Slider previewZoom = new() { Minimum = 1, Maximum = 4, Value = 1, Width = 112, SmallChange = .1, LargeChange = .5 };
    private readonly ScrollViewer imageScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
    private readonly TextBlock status = Ui.Text(L.T("Open a PNG, JPEG, or BMP to begin."), 12, muted: true);
    private readonly TextBox width = MediaWorkspaceLayout.NumericField();
    private readonly TextBox height = MediaWorkspaceLayout.NumericField();
    private readonly CheckBox aspect = Ui.Toggle(true, _ => { });
    private readonly DockPanel edits = new();
    private BitmapSource? bitmap;
    private string original = "";
    private bool updating;
    private ImageEditHistory? history;
    private BitmapSource? originalImage;
    private BitmapSource? savedImage;
    private BitmapSource? backgroundBefore;
    private BitmapSource? backgroundAfter;
    private bool IsComparisonAvailable => bitmap != null && touchMasks.ContainsKey(bitmap) && backgroundBefore != null;
    // Touch-up brush (spec section 9): each removal result and each touch-up of it keeps its full-size mask, so a stroke recomposes
    // the image the removal started from. Any other edit or a new image drops them; undoing past the removal turns the brush off.
    private readonly Dictionary<BitmapSource, BackgroundMask> touchMasks = new(ReferenceEqualityComparer.Instance);
    private byte[]? touchSource;
    private readonly StackPanel touchUpPanel = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 14, 0, 0) };
    private readonly Slider brushSize = new() { Minimum = 4, Maximum = 200, Value = 24, TickFrequency = 1, IsSnapToTickEnabled = true, MinWidth = 40, Margin = new Thickness(0, 0, 12, 0) };
    private readonly Button restoreBrush, eraseBrush;
    private bool? brushRestores;
    private BackgroundMask? strokeMask;
    private byte[]? strokePixels;
    private WriteableBitmap? strokeBitmap;
    private Point strokeLast;
    internal bool CanTouchUp => bitmap != null && removal == null && touchSource != null && touchMasks.ContainsKey(bitmap);
    public bool HasUnsavedChanges => removal != null || annotateView?.HasEdits == true || (bitmap != null && !ReferenceEquals(bitmap, savedImage ?? originalImage));
    public Task<bool> SaveCopyAsync(Window owner)
    {
        if (removal != null) return Task.FromResult(false);
        Export(owner); return Task.FromResult(!HasUnsavedChanges);
    }
    private BitmapSource? encodedPreview;
    private readonly Button undoButton, redoButton, originalButton;
    private bool showingOriginal;
    private readonly TextBox cropX = MediaWorkspaceLayout.NumericField("0"), cropY = MediaWorkspaceLayout.NumericField("0");
    private readonly TextBox cropWidth = MediaWorkspaceLayout.NumericField(), cropHeight = MediaWorkspaceLayout.NumericField();
    private string outputFormat = "PNG";
    private readonly Slider quality = new() { Minimum = 1, Maximum = 100, Value = 92, Width = 100, IsSnapToTickEnabled = true, TickFrequency = 1, IsEnabled = false };
    private readonly TextBlock sizeInfo = Ui.Text(L.T("Estimate export size before saving."), 12, muted: true);
    private bool estimating;
    private CheckBox? compare;
    private int revision;
    private CancellationTokenSource? removal;
    private bool closed;
    private readonly Button removeBackground, cancelRemoval;
    private readonly ComboBox outputChoice;
    private readonly ComboBox cropRatio;
    private readonly Slider reductionSlider;
    private readonly WrapPanel openControls;
    private readonly Button export;
    private readonly TextBlock fileIdentity = Ui.Text("", 13, true);
    private string activeMode = "Size";
    private readonly Button emptyImport;
    private readonly Border canvas;
    private readonly Button extractButton;
    private readonly Func<AutoRedactOptions>? getAutoRedact;
    // Background model choice (spec section 9): the bundled model, or the optional high-quality pack downloaded after licence consent.
    private const string BuiltInModel = "Built-in", QualityModel = "High quality (optional download)";
    private readonly ComboBox backgroundModel;
    private readonly TextBlock backgroundModelStatus = Ui.Text("", 11, muted: true);
    private readonly Func<string>? getBackgroundModel;
    private readonly Action<string>? setBackgroundModel;
    private string unsavedBackgroundModel = "Standard";
    private readonly Action<string>? translate;
    private readonly Action<BitmapSource, OcrLayout>? translateLayout;
    private Grid rootGrid = null!, workspace = null!, viewer = null!;
    private Panel modeStrip = null!;
    private readonly ContentControl annotateModes = new();
    private Border commandBar = null!, previewCard = null!, inspectorCard = null!;
    private Action<string> selectMode = _ => { };
    private string lastModeBeforeAnnotate = "Size", modeBeforeText = "Size";
    private ScreenshotEditorView? annotateView;
    private TextSelectionView? textView;
    internal ScreenshotEditorView? AnnotateView => annotateView;
    internal TextSelectionView? TextView => textView;
    internal BitmapSource? CurrentBitmap => bitmap;
    internal DockPanel Inspector => edits;
    internal FrameworkElement ModeStrip => modeStrip;
    internal string ActiveMode => activeMode;
    internal bool CanUndoImage => history?.CanUndo == true;


    public ImageToolsWindow(Action<string> report, Func<IReadOnlyList<string>>? readMissingRuntime = null, Func<AutoRedactOptions>? getAutoRedact = null, Action<string>? translate = null,
        Func<string>? getBackgroundModel = null, Action<string>? setBackgroundModel = null, Action<BitmapSource, OcrLayout>? translateLayout = null)
    {
        this.getBackgroundModel = getBackgroundModel; this.setBackgroundModel = setBackgroundModel;
        this.translateLayout = translateLayout;
        this.getAutoRedact = getAutoRedact; this.translate = translate; this.report = report; this.readMissingRuntime = readMissingRuntime ?? VisualCppRuntime.FindMissingFiles; preview = editCanvas.Image;
        UseWorkspaceFrame = false;
        Title = L.T("Image Editor"); Width = 1120; Height = 740; MinWidth = 900; MinHeight = 560;
        ResizeMode = ResizeMode.CanResize; WindowStyle = WindowStyle.None; UtilityWindowChrome.EnableBackdrop(this); Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new Grid(); rootGrid = root;
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(annotateModes, 2); root.Children.Add(annotateModes);
        Button Icon(string symbol, string label, Action action)
        {
            var button = Ui.IconButton(symbol, L.T(label), action); button.Width = button.Height = 34; button.MinHeight = 34; button.Margin = new Thickness(3, 0, 3, 0);
            button.BorderThickness = new Thickness(1); button.SetResourceReference(Control.BorderBrushProperty, "Stroke"); button.SetResourceReference(Control.BackgroundProperty, "Field"); return button;
        }
        var header = UtilityWindowChrome.Header(this, L.T("Image Editor"), Close, L.T("Close image tools"), 13, allowMinimize: true, allowMaximize: true, icon: "Image");
        header.Margin = new Thickness(0, 0, 0, 12);
        openControls = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var previewTools = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var openImage = Ui.ActionButton("Folder", L.T("Open image"), Open);
        openImage.Tag = "import-image";
        openImage.Margin = new Thickness(0);
        Ui.Tip(openImage, L.T("Open image") + " (Ctrl+O)");
        openControls.Children.Add(openImage);
        undoButton = Icon("Undo", "Undo", () => { history?.Undo(); if (history != null) SetImage(history.Current); });
        redoButton = Icon("Redo", "Redo", () => { history?.Redo(); if (history != null) SetImage(history.Current); });
        RefreshHistoryButtons();
        Ui.Tip(undoButton, L.T("Undo") + " (Ctrl+Z)");
        Ui.Tip(redoButton, L.T("Redo") + " (Ctrl+Y)");
        previewTools.Children.Add(undoButton); previewTools.Children.Add(redoButton);
        originalButton = Ui.ActionButton("Image", L.T("Show original"), ToggleOriginalPreview);
        originalButton.Padding = new Thickness(9, 5, 9, 5);
        originalButton.MinHeight = 34;
        originalButton.Margin = new Thickness(3, 0, 3, 0);
        originalButton.IsEnabled = false;
        ShowOriginalState(false);
        previewTools.Children.Add(originalButton);
        extractButton = Icon("ScanText", "Extract text", ExtractText); extractButton.IsEnabled = false; previewTools.Children.Add(extractButton);
        var more = Icon("More", "More options", () => { }); var menu = new ContextMenu();
        var reset = new MenuItem { Header = L.T("Reset"), Icon = Ui.Icon("Refresh", 15) };
        reset.Click += (_, _) => { if (annotateView != null) selectMode(lastModeBeforeAnnotate); Edit(() => originalImage!); };
        menu.Items.Add(reset);
        menu.Opened += (_, _) =>
        {
            reset.IsEnabled = removal == null && bitmap != null && !ReferenceEquals(bitmap, originalImage);
            Motion.PopupEntrance(menu.Template?.FindName("MenuSurface", menu) as FrameworkElement);
        };
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        more.ContextMenu = menu; more.Click += (_, _) => { menu.PlacementTarget = more; menu.IsOpen = true; }; previewTools.Children.Add(more);
        var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(openControls, Dock.Right); toolbar.Children.Add(openControls);
        var identity = Ui.Icon("Image", 22); identity.Margin = new Thickness(4, 0, 9, 0); DockPanel.SetDock(identity, Dock.Left); toolbar.Children.Add(identity);
        fileIdentity.VerticalAlignment = VerticalAlignment.Center; fileIdentity.TextTrimming = TextTrimming.CharacterEllipsis;
        fileIdentity.Text = L.T("Open an image to begin."); toolbar.Children.Add(fileIdentity);
        Grid.SetRow(toolbar, 1); root.Children.Add(toolbar);
        root.Children.Add(header);

        var sizeRow = new StackPanel();
        foreach (var field in new[] { width, height, cropX, cropY, cropWidth, cropHeight }) field.Margin = new Thickness(0);
        var dimensions = new Grid(); dimensions.ColumnDefinitions.Add(new ColumnDefinition()); dimensions.ColumnDefinitions.Add(new ColumnDefinition());
        void Dimension(TextBox input, string label, int column)
        {
            input.Width = double.NaN;
            var field = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 5, 0, column == 0 ? 5 : 0, 0) };
            var caption = Ui.Text(L.T(label), 12, muted: true); caption.Margin = new Thickness(0, 0, 0, 6); field.Children.Add(caption); field.Children.Add(input);
            Grid.SetColumn(field, column); dimensions.Children.Add(field);
        }
        Dimension(width, "Width", 0); Dimension(height, "Height", 1); sizeRow.Children.Add(dimensions);
        static DockPanel InspectorLabel(string symbol, string label, bool bold = false)
        {
            var icon = Ui.Icon(symbol, 14);
            icon.Margin = new Thickness(0, 0, 6, 0);
            var text = Ui.Text(L.T(label), 12, bold);
            text.TextAlignment = TextAlignment.Center;
            return new DockPanel { VerticalAlignment = VerticalAlignment.Center, Children = { icon, text } };
        }
        var ratio = Ui.Button(L.T("Keep aspect ratio"), () => aspect.IsChecked = aspect.IsChecked != true);
        ratio.Content = InspectorLabel("Lock", "Keep aspect ratio"); ratio.Margin = new Thickness(0, 10, 0, 14);
        void UpdateRatio()
        {
            bool locked = aspect.IsChecked == true;
            ratio.SetResourceReference(Control.BackgroundProperty, locked ? "Selected" : "Field");
            ratio.SetResourceReference(Control.BorderBrushProperty, locked ? "AccentOnSurface" : "Stroke");
            ratio.BorderThickness = new Thickness(1);
            System.Windows.Automation.AutomationProperties.SetItemStatus(ratio, locked ? L.T("Selected") : "");
            editCanvas.KeepRatio = locked;
        }
        aspect.Checked += (_, _) => UpdateRatio(); aspect.Unchecked += (_, _) => UpdateRatio(); UpdateRatio(); sizeRow.Children.Add(ratio);
        void TransformRow(string label, Button first, Button second)
        {
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(Ui.Text(L.T(label), 12, muted: true));
            var controls = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-3, 6, -3, 0) };
            foreach (var button in new[] { first, second }) { button.Width = double.NaN; button.Height = double.NaN; button.MinHeight = 36; button.Margin = new Thickness(3, 0, 3, 0); button.HorizontalContentAlignment = HorizontalAlignment.Center; controls.Children.Add(button); }
            row.Children.Add(controls); sizeRow.Children.Add(row);
        }
        Button Labeled(string symbol, string label, Action action)
        {
            var button = Ui.Button(L.T(label), action);
            button.Content = InspectorLabel(symbol, label, bold: true);
            button.Padding = new Thickness(6, 5, 6, 5);
            return button;
        }
        TransformRow("Rotation", Labeled("RotateLeft", "Rotate left", () => Edit(() => ImageTransforms.Rotate(bitmap!, -90))),
            Labeled("RotateRight", "Rotate 90°", () => Edit(() => ImageTransforms.Rotate(bitmap!))));
        TransformRow("Mirror", Labeled("FlipHorizontal", "Mirror horizontal", () => Edit(() => ImageTransforms.Mirror(bitmap!, true))),
            Labeled("FlipVertical", "Mirror vertical", () => Edit(() => ImageTransforms.Mirror(bitmap!, false))));
        var applySize = Ui.ActionButton("Check", L.T("Apply size"), ResizeImage);
        applySize.Margin = new Thickness(0, 14, 0, 0);
        foreach (var field in new[] { width, height }) field.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { ResizeImage(); e.Handled = true; } };
        var cropRow = new StackPanel();
        var cropGuide = Ui.Text(L.T("Drag the handles to resize the crop or drag inside to move it."), 12, muted: true);
        cropGuide.Margin = new Thickness(0, 0, 0, 12); cropRow.Children.Add(cropGuide);
        cropRow.Children.Add(Ui.Text(L.T("Aspect ratio"), 12, muted: true));
        cropRatio = Ui.Choice(new[] { "Free", "Original", "1:1", "4:3", "16:9", "9:16" }, "Free", value =>
        {
            if (bitmap == null) return;
            editCanvas.KeepRatio = value != "Free";
            if (value == "Free") return;
            double ratioValue = value switch { "1:1" => 1, "4:3" => 4d / 3, "16:9" => 16d / 9, "9:16" => 9d / 16, _ => bitmap.PixelWidth / (double)bitmap.PixelHeight };
            int w = bitmap.PixelWidth, h = Math.Max(1, (int)Math.Round(w / ratioValue));
            if (h > bitmap.PixelHeight) { h = bitmap.PixelHeight; w = Math.Max(1, (int)Math.Round(h * ratioValue)); }
            editCanvas.ResizePreview = false;
            editCanvas.SetSelection(new Int32Rect((bitmap.PixelWidth - w) / 2, (bitmap.PixelHeight - h) / 2, w, h)); editCanvas.ShowHandles(true);
        });
        cropRatio.Tag = "crop-ratio"; cropRatio.Margin = new Thickness(0, 6, 0, 14); cropRow.Children.Add(cropRatio);
        var cropGrid = new Grid(); cropGrid.ColumnDefinitions.Add(new ColumnDefinition()); cropGrid.ColumnDefinitions.Add(new ColumnDefinition());
        cropGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); cropGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void CropField(TextBox input, string label, int row, int column)
        {
            var group = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 5, 0, column == 0 ? 5 : 0, 10) };
            var caption = Ui.Text(L.T(label), 12, muted: true); caption.Margin = new Thickness(0, 0, 0, 5);
            group.Children.Add(caption); group.Children.Add(input);
            Grid.SetRow(group, row); Grid.SetColumn(group, column); cropGrid.Children.Add(group);
        }
        CropField(cropX, "Crop X", 0, 0); CropField(cropY, "Crop Y", 0, 1);
        CropField(cropWidth, "Crop width", 1, 0); CropField(cropHeight, "Crop height", 1, 1);
        cropRow.Children.Add(cropGrid);
        var applyCrop = Ui.ActionButton("Check", L.T("Apply crop"), CropImage, ButtonKind.Primary);
        var resetCrop = Ui.Button(L.T("Reset crop"), ResetCrop); resetCrop.Tag = "reset-image-crop";
        var cropActions = DialogPresentation.Actions(resetCrop, applyCrop);
        foreach (var field in new[] { cropX, cropY, cropWidth, cropHeight })
            field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { CropImage(); e.Handled = true; } };
        cropRow.Children.Add(cropActions);
        var sizePanel = new StackPanel(); sizePanel.Children.Add(sizeRow);
        var reduction = new DockPanel { Margin = new Thickness(0, 14, 0, 0) }; var reductionCaption = Ui.Text(L.T("Reduce size"), 12); reductionCaption.Margin = new Thickness(0, 0, 0, 8); DockPanel.SetDock(reductionCaption, Dock.Top); reduction.Children.Add(reductionCaption);
        var reductionValue = Ui.Text("100%", 12);
        reductionSlider = new Slider { Minimum = 10, Maximum = 100, Value = 100, MinWidth = 40, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 12, 0), Tag = "image-reduction" };
        System.Windows.Automation.AutomationProperties.SetName(reductionSlider, L.T("Reduce size"));
        reductionSlider.ValueChanged += (_, _) =>
        {
            reductionValue.Text = $"{reductionSlider.Value:0}%";
            if (bitmap == null || updating) return;
            editCanvas.ResizePreview = true;
            editCanvas.SetSelection(new Int32Rect(0, 0, Math.Max(1, (int)Math.Round(bitmap.PixelWidth * reductionSlider.Value / 100)), Math.Max(1, (int)Math.Round(bitmap.PixelHeight * reductionSlider.Value / 100)))); editCanvas.ShowHandles(true);
        };
        DockPanel.SetDock(reductionValue, Dock.Right); reduction.Children.Add(reductionValue); reduction.Children.Add(reductionSlider); sizePanel.Children.Add(reduction);
        sizePanel.Children.Add(applySize);
        var formatRow = new StackPanel();
        outputChoice = Ui.Choice(new[] { "PNG", "JPEG", "BMP" }, outputFormat, v => { outputFormat = v; quality.IsEnabled = v == "JPEG"; ChangedOutput(); }); outputChoice.Width = double.NaN;
        formatRow.Children.Add(outputChoice); var qualityLabel = Ui.Text(L.T("JPEG quality"), 12); qualityLabel.Margin = new Thickness(0, 16, 0, 8); formatRow.Children.Add(qualityLabel); var qualityRow = new DockPanel(); formatRow.Children.Add(qualityRow);
        var qualityValue = Ui.Text("92", 12); DockPanel.SetDock(qualityValue, Dock.Right); qualityRow.Children.Add(qualityValue); quality.Width = double.NaN; quality.Margin = new Thickness(0, 0, 12, 0); qualityRow.Children.Add(quality);
        quality.ValueChanged += (_, _) => { qualityValue.Text = ((int)quality.Value).ToString(); ChangedOutput(); };
        var estimateSize = Ui.Button(L.T("Estimate size"), async () => await Estimate()); estimateSize.Content = Ui.IconLabel("Search", L.T("Estimate size")); estimateSize.Margin = new Thickness(0, 16, 0, 0); formatRow.Children.Add(estimateSize);
        var backgroundRow = new StackPanel();
        runtimeWarning.TextWrapping = TextWrapping.Wrap;
        runtimeWarning.Margin = new Thickness(0, 0, 0, 8);
        backgroundRow.Children.Add(runtimeWarning);
        runtimeHelp = Ui.Button(L.T("Open Microsoft Visual C++ Runtime download page"), OpenRuntimeHelp);
        runtimeHelp.HorizontalAlignment = HorizontalAlignment.Left;
        runtimeHelp.Margin = new Thickness(0, 0, 0, 10);
        backgroundRow.Children.Add(runtimeHelp);
        var modelRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        backgroundModel = Ui.Choice([BuiltInModel, QualityModel], (getBackgroundModel?.Invoke() ?? unsavedBackgroundModel) == "Quality" ? QualityModel : BuiltInModel, value =>
        {
            string chosen = value == QualityModel ? "Quality" : "Standard";
            if (setBackgroundModel != null) setBackgroundModel(chosen); else unsavedBackgroundModel = chosen;
            RefreshBackgroundModelStatus();
        }, aiChoices: [QualityModel]);
        System.Windows.Automation.AutomationProperties.SetName(backgroundModel, L.T("Background model"));
        // Label above the choice: long model names (Russian, German) would otherwise squeeze the label out of a side-by-side row.
        var modelLabel = Ui.Text(L.T("Model"), 12); modelLabel.Margin = new Thickness(0, 0, 0, 6); DockPanel.SetDock(modelLabel, Dock.Top); modelRow.Children.Add(modelLabel);
        backgroundModel.HorizontalAlignment = HorizontalAlignment.Stretch; modelRow.Children.Add(backgroundModel);
        backgroundRow.Children.Add(modelRow);
        backgroundModelStatus.TextWrapping = TextWrapping.Wrap; backgroundModelStatus.Margin = new Thickness(0, 0, 0, 10); backgroundRow.Children.Add(backgroundModelStatus);
        RefreshBackgroundModelStatus();
        removeBackground = Ui.Button(L.T("Remove background"), async () => await RemoveBackgroundAsync());
        var removeLabel = new StackPanel { Orientation = Orientation.Horizontal }; removeLabel.Children.Add(Ui.Icon("Background", 17)); var removeText = Ui.Text(L.T("Remove background"), 12); removeText.Margin = new Thickness(8, 0, 0, 0); removeLabel.Children.Add(removeText); removeBackground.Content = removeLabel;
        backgroundRow.Children.Add(removeBackground);
        touchUpPanel.Children.Add(Ui.Text(L.T("Touch up"), 12));
        var touchHelp = Ui.Text(L.T("Paint over the image to bring back or remove parts. Each stroke is one undo step."), 11, muted: true); touchHelp.TextWrapping = TextWrapping.Wrap; touchHelp.Margin = new Thickness(0, 4, 0, 6); touchUpPanel.Children.Add(touchHelp);
        var brushes = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(-3, 0, -3, 10) };
        restoreBrush = Labeled("Pen", "Restore", () => ChooseBrush(true)); eraseBrush = Labeled("Eraser", "Erase", () => ChooseBrush(false));
        foreach (var button in new[] { restoreBrush, eraseBrush }) { button.Width = double.NaN; button.MinHeight = 34; button.Margin = new Thickness(3, 0, 3, 0); button.HorizontalContentAlignment = HorizontalAlignment.Center; brushes.Children.Add(button); }
        touchUpPanel.Children.Add(brushes);
        var brushRow = new DockPanel(); var brushCaption = Ui.Text(L.T("Brush size"), 12); brushCaption.Margin = new Thickness(0, 0, 0, 6); DockPanel.SetDock(brushCaption, Dock.Top); brushRow.Children.Add(brushCaption);
        var brushValue = Ui.Text("24 px", 12); DockPanel.SetDock(brushValue, Dock.Right); brushRow.Children.Add(brushValue); brushRow.Children.Add(brushSize);
        System.Windows.Automation.AutomationProperties.SetName(brushSize, L.T("Brush size"));
        brushSize.ValueChanged += (_, _) => { brushValue.Text = $"{brushSize.Value:0} px"; editCanvas.BrushDiameter = brushSize.Value; };
        touchUpPanel.Children.Add(brushRow); backgroundRow.Children.Add(touchUpPanel); ShowBrushChoice();
        editCanvas.BrushStarted += BeginStroke; editCanvas.BrushMoved += ContinueStroke; editCanvas.BrushEnded += EndStroke;
        cancelRemoval = Icon("Close", "Cancel", () => removal?.Cancel()); cancelRemoval.Visibility = Visibility.Collapsed;
        var comparisonPosition = new Slider { Minimum = 0, Maximum = 1, Value = .5, Width = 160, Margin = new Thickness(12, 0, 0, 0) };
        compare = Ui.Toggle(false, v =>
        {
            bool active = v && IsComparisonAvailable;
            preview.Source = active ? bitmap : encodedPreview ?? bitmap;
            editCanvas.SetComparison(active ? backgroundBefore : null, comparisonPosition.Value, L.T("Before"), L.T("After"));
            editCanvas.ShowHandles(!active && activeMode == "Crop");
            UpdateTouchUp();
        });
        compare.IsEnabled = false;
        comparisonPosition.ValueChanged += (_, _) => { if (compare.IsChecked == true && IsComparisonAvailable) editCanvas.SetComparison(backgroundBefore, comparisonPosition.Value, L.T("Before"), L.T("After")); };
        editCanvas.ComparisonMoved += value => comparisonPosition.Value = value;
        var compareRow = new DockPanel { Margin = new Thickness(0, 16, 0, 8) }; DockPanel.SetDock(compare, Dock.Right); compareRow.Children.Add(compare); compareRow.Children.Add(Ui.Text(L.T("Compare before and after"), 12)); backgroundRow.Children.Add(compareRow);
        var compareHelp = Ui.Text(L.T("Drag the divider. Before is on the left; after is on the right."), 11, muted: true); compareHelp.TextWrapping = TextWrapping.Wrap; backgroundRow.Children.Add(compareHelp);
        comparisonPosition.Width = double.NaN; comparisonPosition.Margin = new Thickness(0, 8, 0, 0); backgroundRow.Children.Add(comparisonPosition);

        var tabButtons = new Dictionary<string, RadioButton>();
        var rowHost = new Grid { VerticalAlignment = VerticalAlignment.Top };
        var sizeSection = MediaWorkspaceLayout.Section("Dimensions", "", sizePanel);
        var cropSection = MediaWorkspaceLayout.Section("Crop", "Choose a ratio, then drag the frame or enter exact coordinates.", cropRow);
        var formatContent = new StackPanel(); formatContent.Children.Add(formatRow); sizeInfo.Margin = new Thickness(0, 10, 0, 0); formatContent.Children.Add(sizeInfo);
        var formatSection = MediaWorkspaceLayout.Section("Export settings", "Choose the file type and review its estimated size.", formatContent);
        var backgroundSection = MediaWorkspaceLayout.Section("Background", "Remove the background locally and compare the result with the source.", backgroundRow);
        rowHost.Children.Add(sizeSection); rowHost.Children.Add(cropSection); rowHost.Children.Add(formatSection); rowHost.Children.Add(backgroundSection);
        export = Ui.ActionButton("Save", L.T("Export image"), Export, ButtonKind.Primary);
        Ui.Tip(export, L.T("Export image") + " (Ctrl+S)");
        export.IsEnabled = false;
        void Mode(string mode)
        {
            bool changing = activeMode != mode && rowHost.IsLoaded;
            if (mode != "Annotate") { lastModeBeforeAnnotate = mode; if (annotateView != null) LeaveAnnotate(); }   // leaving Annotate bakes the drawing into the picture first
            if (showingOriginal) ToggleOriginalPreview();
            activeMode = mode;
            if (mode == "Background") RefreshRuntimeWarning();
            sizeSection.Visibility = mode == "Size" ? Visibility.Visible : Visibility.Collapsed; formatSection.Visibility = mode == "Format" ? Visibility.Visible : Visibility.Collapsed;
            backgroundSection.Visibility = mode == "Background" ? Visibility.Visible : Visibility.Collapsed; cropSection.Visibility = mode == "Crop" ? Visibility.Visible : Visibility.Collapsed;
            foreach (var (key, button) in tabButtons) button.IsChecked = key == mode;
            if (compare != null && mode != "Background") compare.IsChecked = false;
            editCanvas.ResizePreview = mode == "Size"; editCanvas.KeepRatio = mode == "Size" && aspect.IsChecked == true; editCanvas.ResetSelection(); editCanvas.ShowHandles(mode is "Size" or "Crop");
            if (bitmap != null) editCanvas.SetSelection(new Int32Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
            if (mode == "Crop") { cropRatio.SelectedItem = "Free"; editCanvas.KeepRatio = false; }
            if (mode == "Annotate") EnterAnnotate();
            else if (changing) Motion.Transition(rowHost);
            UpdateTouchUp();
        }
        selectMode = Mode;
        var tabStrip = new StackPanel();
        void TabRow(params (string Key, string Symbol, string Label)[] tabs)
        {
            var row = new Grid();
            double preferred = 0;
            foreach (var (key, symbol, label) in tabs)
            {
                var content = InspectorLabel(symbol, label);
                var button = new RadioButton
                {
                    Content = content, GroupName = "ImageToolMode", Tag = key, Margin = new Thickness(3),
                    Padding = new Thickness(3, 6, 3, 6), MinHeight = 34
                };
                Ui.StyleModeTab(button);
                System.Windows.Automation.AutomationProperties.SetName(button, L.T(label));
                button.Checked += (_, _) => { if (activeMode != key) Mode(key); };
                tabButtons[key] = button;
                Grid.SetColumn(button, row.Children.Count);
                row.Children.Add(button);
                content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double width = content.DesiredSize.Width + 16;
                preferred += width;
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width, GridUnitType.Star) });
            }
            // In a narrow inspector, preserve full localized names before decorative icons.
            row.SizeChanged += (_, e) =>
            {
                foreach (RadioButton tab in row.Children)
                    ((DockPanel)tab.Content).Children[0].Visibility = e.NewSize.Width < preferred ? Visibility.Collapsed : Visibility.Visible;
            };
            tabStrip.Children.Add(row);
        }
        TabRow(("Size", "Utilities", "Resize"), ("Crop", "Crop", "Crop"), ("Format", "File", "Output"));
        TabRow(("Background", "Background", "Background"), ("Annotate", "Pen", "Annotate"));
        export.Margin = new Thickness(6, 0, 0, 0);
        openControls.Children.Add(export);
        modeStrip = tabStrip; tabStrip.IsEnabled = false;
        commandBar = MediaWorkspaceLayout.Status(tabStrip);
        commandBar.Padding = new Thickness(5);
        commandBar.Margin = new Thickness(0, 0, 0, 10);
        var inspectorScroll = new ScrollViewer { Content = rowHost, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SmoothScroll.Enable(inspectorScroll);
        rowHost.Margin = new Thickness(0, 0, 4, 0); edits.Children.Add(inspectorScroll); edits.IsEnabled = false; Mode("Size");
        var stage = previewStage; imageScroll.Content = editCanvas;
        canvas = new Border { Child = imageScroll, CornerRadius = new CornerRadius(10), ClipToBounds = true };
        canvas.SetResourceReference(Border.BackgroundProperty, "Surface");
        stage.Children.Add(canvas);
        stage.Children.Add(removalGlass);
        emptyImport = Ui.ImportPrompt("Image", L.T("Open image"), L.T("Choose or drop a PNG, JPEG, BMP, or screenshot."), Open);
        emptyImport.Tag = "import-image-empty"; stage.Children.Add(emptyImport);
        void Zoom()
        {
            editCanvas.Handles.EndDrag(true);
            bool enlarged = previewZoom.Value > 1.001;
            imageScroll.HorizontalScrollBarVisibility = imageScroll.VerticalScrollBarVisibility = enlarged ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
            editCanvas.Width = Math.Max(1, canvas.ActualWidth * previewZoom.Value);
            editCanvas.Height = Math.Max(1, canvas.ActualHeight * previewZoom.Value);
        }
        canvas.SizeChanged += (_, _) => Zoom(); previewZoom.ValueChanged += (_, _) => Zoom();
        var zoomTools = new StackPanel { Orientation = Orientation.Horizontal };
        var fit = Ui.IconButton("Maximize", L.T("Fit preview"), () => { previewZoom.Value = 1; imageScroll.ScrollToHome(); });
        fit.IsEnabled = false;
        previewZoom.ValueChanged += (_, _) => fit.IsEnabled = previewZoom.Value > 1.001;
        zoomTools.Children.Add(fit);
        zoomTools.Children.Add(previewZoom); var zoomValue = Ui.Text("1×", 12); zoomValue.Margin = new Thickness(8, 0, 0, 0); zoomValue.Width = 34; zoomTools.Children.Add(zoomValue);
        previewZoom.ValueChanged += (_, _) => zoomValue.Text = $"{previewZoom.Value:0.0}×";
        System.Windows.Automation.AutomationProperties.SetName(previewZoom, L.T("Preview zoom"));
        cancelRemoval.HorizontalAlignment = HorizontalAlignment.Right; cancelRemoval.VerticalAlignment = VerticalAlignment.Bottom; cancelRemoval.Margin = new Thickness(12); stage.Children.Add(cancelRemoval);
        viewer = new Grid { Margin = new Thickness(0, 0, 16, 0) }; viewer.RowDefinitions.Add(new RowDefinition()); viewer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var previewFrame = MediaWorkspaceLayout.Stage(stage);
        viewer.Children.Add(previewFrame);
        status.TextWrapping = TextWrapping.Wrap;
        System.Windows.Automation.AutomationProperties.SetLiveSetting(status, System.Windows.Automation.AutomationLiveSetting.Polite);
        var canvasBar = new DockPanel();
        DockPanel.SetDock(zoomTools, Dock.Right); canvasBar.Children.Add(zoomTools);
        status.Margin = new Thickness(0, 0, 12, 0); canvasBar.Children.Add(status);
        var statusSurface = MediaWorkspaceLayout.Status(canvasBar);
        statusSurface.Margin = new Thickness(0, 10, 0, 0); Grid.SetRow(statusSurface, 1); viewer.Children.Add(statusSurface);
        workspace = new Grid();
        workspace.ColumnDefinitions.Add(new ColumnDefinition());
        workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
        workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        workspace.RowDefinitions.Add(new RowDefinition());
        var previewPanel = new DockPanel();
        var previewBar = new DockPanel { MinHeight = 32, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(previewTools, Dock.Right); previewBar.Children.Add(previewTools);
        var heading = Ui.Text(L.T("Preview"), 14, true); heading.VerticalAlignment = VerticalAlignment.Center; previewBar.Children.Add(heading);
        DockPanel.SetDock(previewBar, Dock.Top); previewPanel.Children.Add(previewBar); previewPanel.Children.Add(viewer);
        viewer.Margin = new Thickness(0);
        previewCard = MediaWorkspaceLayout.Panel(previewPanel); previewCard.Margin = new Thickness(0, 0, 12, 0); workspace.Children.Add(previewCard);
        var inspector = new DockPanel();
        var inspectorTitle = Ui.Text(L.T("Edit image"), 14, true); inspectorTitle.Margin = new Thickness(0, 4, 0, 12);
        DockPanel.SetDock(inspectorTitle, Dock.Top); inspector.Children.Add(inspectorTitle);
        DockPanel.SetDock(commandBar, Dock.Top); inspector.Children.Add(commandBar); inspector.Children.Add(edits);
        inspectorCard = MediaWorkspaceLayout.Panel(inspector); Grid.SetColumn(inspectorCard, 1); workspace.Children.Add(inspectorCard);
        workspace.RowDefinitions.Clear();
        Grid.SetRow(workspace, 3); root.Children.Add(workspace);
        editCanvas.Margin = new Thickness(0);
        editCanvas.SelectionChanged += (rect, _) =>
        {
            updating = true;
            if (activeMode == "Crop")
            {
                cropX.Text = rect.X.ToString(); cropY.Text = rect.Y.ToString();
                cropWidth.Text = rect.Width.ToString(); cropHeight.Text = rect.Height.ToString();
            }
            else if (activeMode == "Size")
            {
                width.Text = rect.Width.ToString(); height.Text = rect.Height.ToString();
                if (editCanvas.ResizePreview && bitmap != null) reductionSlider.Value = Math.Clamp(rect.Width * 100d / bitmap.PixelWidth, 10, 100);
            }
            updating = false; status.Text = L.F($"{rect.Width} × {rect.Height} px");
        };
        var card = Ui.Card(root, 14); card.Margin = new Thickness(0); card.SetResourceReference(Border.BackgroundProperty, "GlassSurface"); card.SetResourceReference(Border.BorderBrushProperty, "GlassRim"); Content = card;
        MediaDrop.AttachTarget(card, MediaDropKind.Images, items => Task.FromResult(ImportDrop(items)), CanImport);
        sizeInfo.TextWrapping = TextWrapping.Wrap;
        Closed += (_, _) => { menu.IsOpen = false; annotateView?.Dispose(); annotateView = null; textView?.Cancel(); textView = null; };
        System.Windows.Automation.AutomationProperties.SetName(width, L.T("Image width in pixels"));
        System.Windows.Automation.AutomationProperties.SetName(height, L.T("Image height in pixels"));
        System.Windows.Automation.AutomationProperties.SetName(aspect, L.T("Keep aspect ratio"));
        System.Windows.Automation.AutomationProperties.SetName(preview, L.T("Image preview"));
        width.TextChanged += (_, _) => SyncRatio(true); height.TextChanged += (_, _) => SyncRatio(false);
        aspect.Checked += (_, _) => SyncRatio(true);
        root.PreviewKeyDown += (_, e) =>
        {
            if (e.Handled || e.IsRepeat || removal != null || textView != null || annotateView != null ||
                e.OriginalSource is System.Windows.Controls.Primitives.TextBoxBase || editCanvas.IsMouseCaptureWithin) return;
            var command = (Keyboard.Modifiers, e.Key) switch
            {
                (ModifierKeys.Control, Key.O) => openImage,
                (ModifierKeys.Control, Key.S) => export,
                (ModifierKeys.Control, Key.Z) => undoButton,
                (ModifierKeys.Control, Key.Y) or (ModifierKeys.Control | ModifierKeys.Shift, Key.Z) => redoButton,
                _ => null
            };
            if (command?.IsEnabled != true) return;
            e.Handled = true;
            command.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        Motion.WindowEntrance(this);
        removeBackground.IsEnabled = false;
        Closed += (_, _) => { closed = true; removal?.Cancel(); revision++; DropTouchUp(); preview.Source = null; bitmap = null; originalImage = null; savedImage = null; backgroundBefore = null; backgroundAfter = null; editCanvas.SetComparison(null, .5); encodedPreview = null; history = null; };
    }
    private void SyncRatio(bool fromWidth)
    {
        if (updating || bitmap == null || aspect.IsChecked != true) return;
        if (!int.TryParse(fromWidth ? width.Text : height.Text, out var value) || value < 1 || value > ImageTransforms.MaxDimension) return;
        updating = true;
        if (fromWidth) height.Text = Math.Max(1, (int)Math.Round((double)value * bitmap.PixelHeight / bitmap.PixelWidth)).ToString();
        else width.Text = Math.Max(1, (int)Math.Round((double)value * bitmap.PixelWidth / bitmap.PixelHeight)).ToString();
        updating = false;
    }
    private void Open()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Images|*.png;*.jpg;*.jpeg;*.bmp") };
        if (dialog.ShowDialog(WorkspaceOwner) == true) ImportDrop(new MediaDropItems([dialog.FileName]));
    }
    private bool CanImport() => !closed && removal == null && textView == null;
    internal bool ImportDrop(MediaDropItems items)
    {
        if (!CanImport() || (items.Image == null && items.Paths.Count != 1)) return false;
        try
        {
            string path = items.Image != null ? "" : items.Paths[0];
            var loaded = items.Image ?? ImageTransforms.Load(path);
            if (HasUnsavedChanges && !MediaDrop.ConfirmReplacement(WorkspaceOwner)) return false;
            if (annotateView != null) selectMode(lastModeBeforeAnnotate);
            LoadImage(path, loaded);
            return true;
        }
        catch (Exception ex) { Error(ex); return false; }
    }
    /// <summary>Whether this image's next export leaves out hidden details. Set in the Hide private data panel or the export dialog; never saved.</summary>
    internal bool RemoveHiddenDetails { get; private set; }
    private HiddenDetails? sourceDetails;
    internal void LoadImage(string path, BitmapSource loaded) { RemoveHiddenDetails = false; sourceDetails = path.Length == 0 ? ImageHiddenDetails.Describe(loaded) : ImageHiddenDetails.Describe(path); original = path; originalImage = savedImage = loaded; backgroundBefore = backgroundAfter = null; DropTouchUp(); history = new ImageEditHistory(loaded); SetImage(loaded); }
    private void SetImage(BitmapSource image)
    {
        // A touch-up stroke (or its undo) on a same-size picture keeps the zoom and scroll the user set to work on edges.
        if (bitmap == null) canvas.Background = Checkerboard();
        bool keepView = bitmap != null && touchMasks.ContainsKey(image) && image.PixelWidth == bitmap.PixelWidth && image.PixelHeight == bitmap.PixelHeight;
        originalImage ??= image; history ??= new ImageEditHistory(image);
        if (!keepView) { previewZoom.Value = 1; imageScroll.ScrollToHome(); }
        undoButton.IsEnabled = history.CanUndo; redoButton.IsEnabled = history.CanRedo; ChangedOutput();
        bitmap = image; showingOriginal = false; originalButton.IsEnabled = originalImage != null; ShowOriginalState(false); modeStrip.IsEnabled = extractButton.IsEnabled = true;
        if (compare != null) { compare.IsChecked = false; compare.IsEnabled = touchMasks.ContainsKey(image) && backgroundBefore != null; } preview.Source = image; emptyImport.Visibility = Visibility.Collapsed; edits.IsEnabled = export.IsEnabled = true; updating = true;
        fileIdentity.Text = string.IsNullOrEmpty(original) ? L.T("Image") : Path.GetFileName(original);
        removeBackground.IsEnabled = removal == null;
        if (activeMode == "Crop") cropRatio.SelectedItem = "Free";
        width.Text = image.PixelWidth.ToString(); height.Text = image.PixelHeight.ToString(); cropX.Text = cropY.Text = "0"; cropWidth.Text = image.PixelWidth.ToString(); cropHeight.Text = image.PixelHeight.ToString(); reductionSlider.Value = 100; updating = false; editCanvas.ResetSelection();
        status.Text = L.F($"{fileIdentity.Text} · {image.PixelWidth} × {image.PixelHeight} px · Original preserved");
        UpdateTouchUp();
    }
    private void Edit(Func<BitmapSource> transform)
    {
        if (bitmap == null) return;
        try { var next = transform(); history!.Apply(next); DropTouchUp(); SetImage(next); } catch (Exception ex) { Error(ex); }
    }
    private void ResizeImage()
    {
        if (!int.TryParse(width.Text, out int w) || !int.TryParse(height.Text, out int h)) { status.Text = L.T("Enter whole pixel dimensions."); return; }
        Edit(() => ImageTransforms.Resize(bitmap!, w, h));
    }
    private void Export() => Export(WorkspaceOwner);
    private void Export(Window owner)
    {
        if (bitmap == null) return;
        if (annotateView != null) selectMode(lastModeBeforeAnnotate);
        if (showingOriginal) ToggleOriginalPreview();
        var dialog = new ImageExportDialog(bitmap, original, outputFormat, (int)quality.Value, removeHiddenDetails: RemoveHiddenDetails, sourceDetails: sourceDetails) { Owner = owner }; dialog.ShowDialog();
        RemoveHiddenDetails = dialog.RemoveHiddenDetails;
        if (dialog.SavedPath == null) return;
        savedImage = bitmap; status.Text = L.T("Saved copy: ") + dialog.SavedPath; report(L.T("Image copy saved."));
    }
    private void ResetCrop()
    {
        if (bitmap == null) return;
        cropRatio.SelectedItem = "Free"; editCanvas.KeepRatio = false; editCanvas.ResizePreview = false;
        editCanvas.SetSelection(new Int32Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight)); editCanvas.ShowHandles(true);
    }
    private void CropImage()
    {
        if (!int.TryParse(cropX.Text, out int x) || !int.TryParse(cropY.Text, out int y) || !int.TryParse(cropWidth.Text, out int w) || !int.TryParse(cropHeight.Text, out int h)) { status.Text = L.T("Enter whole pixel crop coordinates and dimensions."); return; }
        Edit(() => ImageTransforms.Crop(bitmap!, new Int32Rect(x, y, w, h)));
    }
    private void ToggleOriginalPreview()
    {
        if (bitmap == null || originalImage == null) return;
        if (annotateView != null) selectMode(lastModeBeforeAnnotate);   // bake the drawing, then compare on the normal canvas
        showingOriginal = !showingOriginal;
        if (showingOriginal && compare?.IsChecked == true) compare.IsChecked = false;
        preview.Source = showingOriginal ? originalImage : encodedPreview ?? bitmap;
        editCanvas.ShowHandles(!showingOriginal && (activeMode is "Size" or "Crop"));
        ShowOriginalState(showingOriginal); UpdateTouchUp();
        status.Text = L.T(showingOriginal ? "Viewing original. Edits are still in your working copy." : "Viewing edited working copy. Export saves a separate file.");
    }
    /// <summary>The button shows what its next click does: the picture while editing, the pen while looking at the original (same as the screenshot editor).</summary>
    private void ShowOriginalState(bool original)
    {
        string label = L.T(original ? "Show edited" : "Show original");
        Ui.Tip(originalButton, label); System.Windows.Automation.AutomationProperties.SetName(originalButton, label);
        originalButton.Content = Ui.IconLabel(original ? "Draw" : "Image", label, 15);
        if (original) originalButton.SetResourceReference(Control.BackgroundProperty, "Selected"); else originalButton.SetResourceReference(Control.BackgroundProperty, "Field");
    }
    private void RefreshHistoryButtons() { undoButton.IsEnabled = history?.CanUndo == true; redoButton.IsEnabled = history?.CanRedo == true; }

    private void EnterAnnotate()
    {
        if (bitmap == null || removal != null || annotateView != null) return;
        var view = new ScreenshotEditorView(bitmap, _ => { }, report, applyToImage: true, autoRedact: getAutoRedact?.Invoke(), hosted: true);
        view.ShowHiddenDetails(sourceDetails, RemoveHiddenDetails, remove => RemoveHiddenDetails = remove);
        if (translate != null) view.TranslateRequested += translate;
        if (translateLayout != null) view.TranslateLayoutRequested += translateLayout;
        view.CloseRequested += () => selectMode(lastModeBeforeAnnotate);
        annotateView = view; Grid.SetColumnSpan(view, 2); workspace.Children.Add(view);
        commandBar.Child = null; annotateModes.Content = modeStrip;
        previewCard.Visibility = inspectorCard.Visibility = edits.Visibility = Visibility.Collapsed;
        undoButton.IsEnabled = redoButton.IsEnabled = false;
    }

    /// <summary>Takes the embedded editor away; drawings and covers become one step of the picture's history.</summary>
    private void LeaveAnnotate()
    {
        var view = annotateView; if (view == null) return;
        annotateView = null; workspace.Children.Remove(view);
        annotateModes.Content = null; commandBar.Child = modeStrip;
        previewCard.Visibility = inspectorCard.Visibility = edits.Visibility = Visibility.Visible;
        BitmapSource? result = null;
        try { if (view.HasEdits) result = view.RenderResult(); } finally { view.Dispose(); }
        if (result != null) Edit(() => result); else RefreshHistoryButtons();
    }

    private void ExtractText()
    {
        if (bitmap == null || removal != null || textView != null) return;
        modeBeforeText = activeMode;
        if (annotateView != null) LeaveAnnotate();
        if (showingOriginal) ToggleOriginalPreview();
        textView = new TextSelectionView(bitmap, report, translate, BackToEditing, translateLayout: translateLayout);
        Grid.SetRow(textView, 3); rootGrid.Children.Add(textView);
        workspace.Visibility = modeStrip.Visibility = Visibility.Collapsed;
        openControls.IsEnabled = false;
        undoButton.IsEnabled = redoButton.IsEnabled = originalButton.IsEnabled = extractButton.IsEnabled = false;   // the picture behind the text view must not change
        _ = textView.RecognizeAsync();
    }

    private void BackToEditing()
    {
        var view = textView; if (view == null) return;
        textView = null; view.Cancel(); rootGrid.Children.Remove(view);
        workspace.Visibility = modeStrip.Visibility = Visibility.Visible;
        openControls.IsEnabled = true;
        originalButton.IsEnabled = extractButton.IsEnabled = true; RefreshHistoryButtons();
        selectMode(modeBeforeText);
    }
    private void ChangedOutput() { revision++; encodedPreview = null; if (compare?.IsChecked != true && !showingOriginal) preview.Source = bitmap; sizeInfo.Text = L.T("Export changed. Choose Estimate size."); }
    private async Task Estimate()
    {
        if (bitmap == null || estimating) return;
        estimating = true; int version = revision; var image = bitmap; string format = outputFormat; int q = (int)quality.Value;
        sizeInfo.Text = L.T("Calculating…");
        try
        {
            long originalBytes = File.Exists(original) ? new FileInfo(original).Length : 0;
            byte[] encoded = await Task.Run(() => ImageTransforms.Encode(image, format, q));
            long bytes = encoded.LongLength;
            if (version == revision)
            {
                using var stream = new MemoryStream(encoded); var decoded = new BitmapImage(); decoded.BeginInit(); decoded.CacheOption = BitmapCacheOption.OnLoad; decoded.StreamSource = stream; decoded.EndInit(); decoded.Freeze(); encodedPreview = decoded;
                if (compare?.IsChecked != true && !showingOriginal) preview.Source = decoded;
            }
            if (version == revision) sizeInfo.Text = L.F($"Export: {bytes / 1024d:0.0} KB") + (originalBytes > 0 ? L.F($" · Original: {originalBytes / 1024d:0.0} KB · {(bytes < originalBytes ? L.T("smaller") : L.T("not smaller"))}") : "");
        }
        catch (Exception ex) { if (version == revision) sizeInfo.Text = L.T("Estimate failed: ") + ex.Message; }
        finally { estimating = false; }
    }
    internal async Task RemoveBackgroundAsync()
    {
        if (bitmap == null || removal != null || closed) return;
        if (RefreshRuntimeWarning().Count > 0)
        {
            status.Text = L.T("Background removal is unavailable until Microsoft Visual C++ x64 is installed.");
            report(status.Text);
            return;
        }
        var model = backgroundModel.SelectedItem as string == QualityModel ? BackgroundModel.Quality : BackgroundModel.Standard;
        var pack = model == BackgroundModel.Quality && BackgroundRemovalService.QualityState != ModelPackState.Installed ? BackgroundRemovalService.QualityPack : null;
        var consents = ModelPacks.Consents();
        if (pack != null)
        {
            // Nothing downloads without the licence window; declining keeps the image and the choice.
            try { if (!consents.IsCurrent(pack, ModelPacks.LicenseText(pack)) && !ModelConsentWindow.Ask(this, pack, consents)) { status.Text = L.T("Download canceled."); return; } }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { status.Text = L.T("Could not download the high-quality model: ") + ex.Message; return; }
            if (closed || bitmap == null || removal != null) return;
        }
        var input = bitmap; int version = ++revision;
        GlassSuccessEffect.Stop(previewStage);
        var cancellation = new CancellationTokenSource(); removal = cancellation;
        edits.IsEnabled = false; openControls.IsEnabled = false; removeBackground.IsEnabled = false; backgroundModel.IsEnabled = false; cancelRemoval.Visibility = Visibility.Visible; UpdateTouchUp();
        try
        {
            if (pack != null)
            {
                status.Text = L.T("Downloading the high-quality model…");
                var progress = new Progress<double>(value => { if (!closed && removal == cancellation) status.Text = L.F($"Downloading the high-quality model… {value:P0}"); });
                try { await ModelPacks.InstallAsync(pack, consents, progress, cancellation.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException) { if (!closed) status.Text = L.T("Could not download the high-quality model: ") + ex.Message; return; }
                cancellation.Token.ThrowIfCancellationRequested();
                if (!closed) RefreshBackgroundModelStatus();
            }
            status.Text = L.T("Removing background locally…");
            removalGlass.StartRim(12, 2, ScanTask.Cutout);
            var removed = await BackgroundRemovalService.RemoveWithMaskAsync(input, model, cancellation.Token);
            var result = removed.Image;
            cancellation.Token.ThrowIfCancellationRequested();
            if (closed || revision != version) return;
            var mask = BackgroundMask.FromModel(removed.Mask, removed.MaskWidth, removed.MaskHeight, result.PixelWidth, result.PixelHeight);
            backgroundBefore = input; backgroundAfter = result; history!.Apply(result);
            DropTouchUp(); touchSource = Bgra(input); touchMasks[result] = mask; SetImage(result); outputChoice.SelectedItem = "PNG";
            status.Text = L.T("Background removed. Check fine edges; Undo restores the image. Export PNG keeps transparency.");
            removalGlass.Complete(previewStage, previewStage);
        }
        catch (OperationCanceledException) { if (!closed) status.Text = L.T("Background removal canceled. The image is unchanged."); }
        catch (Exception ex) { if (!closed) Error(ex); }
        finally
        {
            removalGlass.Stop();
            removal = null; cancellation.Dispose();
            if (!closed) { edits.IsEnabled = bitmap != null; openControls.IsEnabled = true; removeBackground.IsEnabled = bitmap != null; backgroundModel.IsEnabled = true; cancelRemoval.Visibility = Visibility.Collapsed; RefreshBackgroundModelStatus(); UpdateTouchUp(); }
        }
    }

    private static byte[] Bgra(BitmapSource image)
    {
        var pixels = new byte[checked(image.PixelWidth * image.PixelHeight * 4)];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, image.PixelWidth * 4, 0); return pixels;
    }
    private void DropTouchUp() { EndStroke(); touchMasks.Clear(); touchSource = null; }
    private void ChooseBrush(bool restore) { brushRestores = brushRestores == restore ? null : restore; ShowBrushChoice(); UpdateTouchUp(); }
    private void ShowBrushChoice()
    {
        foreach (var (button, on) in new[] { (restoreBrush, brushRestores == true), (eraseBrush, brushRestores == false) })
        {
            button.SetResourceReference(Control.BackgroundProperty, on ? "Selected" : "Field"); button.SetResourceReference(Control.BorderBrushProperty, on ? "AccentOnSurface" : "Stroke");
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, on ? L.T("Selected") : "");
        }
    }
    /// <summary>Shows the Touch up controls while the shown image is a removal result or a touch-up of it; the canvas paints only in Background with a brush chosen.</summary>
    private void UpdateTouchUp()
    {
        if (closed) return;
        bool available = CanTouchUp;
        touchUpPanel.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        editCanvas.BrushDiameter = brushSize.Value;
        editCanvas.BrushActive = available && brushRestores != null && activeMode == "Background" && compare?.IsChecked != true && !showingOriginal && annotateView == null && textView == null;
    }
    private void BeginStroke(Point point)
    {
        if (!CanTouchUp || brushRestores == null || strokeMask != null) return;
        var image = bitmap!;
        strokeMask = touchMasks[image].Clone(); strokePixels = Bgra(image);
        strokeBitmap = new WriteableBitmap(image.PixelWidth, image.PixelHeight, image.DpiX, image.DpiY, PixelFormats.Bgra32, null);
        strokeBitmap.WritePixels(new Int32Rect(0, 0, image.PixelWidth, image.PixelHeight), strokePixels, image.PixelWidth * 4, 0);
        preview.Source = strokeBitmap; strokeLast = point; PaintAt(point);
    }
    private void ContinueStroke(Point point)
    {
        if (strokeMask == null) return;
        double radius = brushSize.Value / 2, step = Math.Max(1, radius / 4), distance = (point - strokeLast).Length;
        for (double travelled = step; travelled < distance; travelled += step) PaintAt(strokeLast + (point - strokeLast) * (travelled / distance));
        PaintAt(point); strokeLast = point;
    }
    private void PaintAt(Point point)
    {
        if (strokeMask == null || strokePixels == null || strokeBitmap == null || touchSource == null) return;
        var touched = strokeMask.Paint(point.X, point.Y, brushSize.Value / 2, brushRestores == true);
        if (touched.Width == 0 || touched.Height == 0) return;
        strokeMask.Compose(touchSource, strokePixels, touched);
        strokeBitmap.WritePixels(touched, strokePixels, strokeMask.Width * 4, touched.X, touched.Y);
    }
    /// <summary>A finished stroke becomes one step of the picture's history; the original stays untouched.</summary>
    private void EndStroke()
    {
        var mask = strokeMask; var pixels = strokePixels; var image = bitmap;
        strokeMask = null; strokePixels = null; strokeBitmap = null;
        if (mask == null || pixels == null || image == null || closed) return;
        var result = BitmapSource.Create(mask.Width, mask.Height, image.DpiX, image.DpiY, PixelFormats.Bgra32, null, pixels, mask.Width * 4); result.Freeze();
        history!.Apply(result); touchMasks[result] = mask; SetImage(result);
    }
    /// <summary>Paints one stroke through the same path as the mouse (used by the checks).</summary>
    internal void PaintStroke(bool restore, params Point[] points)
    {
        var chosen = brushRestores; brushRestores = restore;
        try { BeginStroke(points[0]); foreach (var point in points.Skip(1)) ContinueStroke(point); EndStroke(); }
        finally { brushRestores = chosen; UpdateTouchUp(); }
    }

    /// <summary>Shown under the model choice while High quality is chosen: its download size, damage, or that it is ready.</summary>
    private void RefreshBackgroundModelStatus()
    {
        if (closed) return;
        bool quality = backgroundModel.SelectedItem as string == QualityModel;
        backgroundModelStatus.Visibility = quality ? Visibility.Visible : Visibility.Collapsed;
        if (!quality) return;
        var pack = BackgroundRemovalService.QualityPack;
        backgroundModelStatus.Text = BackgroundRemovalService.QualityState switch
        {
            ModelPackState.Installed => L.T("High-quality model ready."),
            ModelPackState.Damaged => L.T("The high-quality model is damaged. Download it again."),
            _ => L.F($"Not downloaded yet ({ModelPacks.FormatSize(pack?.TotalBytes ?? 0)}).")
        };
    }
    private static Brush Checkerboard()
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(220, 223, 228)), null, new Rect(0, 0, 16, 16));
            var darker = new SolidColorBrush(Color.FromRgb(180, 185, 193));
            context.DrawRectangle(darker, null, new Rect(0, 0, 8, 8)); context.DrawRectangle(darker, null, new Rect(8, 8, 8, 8));
        }
        drawing.Freeze(); var brush = new DrawingBrush(drawing) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 16, 16) }; brush.Freeze(); return brush;
    }
    private void Error(Exception ex) { status.Text = L.T("Image operation failed: ") + ex.Message; }
    private IReadOnlyList<string> RefreshRuntimeWarning()
    {
        var missing = readMissingRuntime();
        bool unavailable = missing.Count > 0;
        runtimeWarning.Text = unavailable
            ? L.T("Background removal needs Microsoft Visual C++ x64. Other image editing tools still work.")
                + "\n" + L.T("Missing files: ") + string.Join(", ", missing)
            : "";
        runtimeWarning.Visibility = runtimeHelp.Visibility = unavailable ? Visibility.Visible : Visibility.Collapsed;
        return missing;
    }
    private void OpenRuntimeHelp()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(VisualCppRuntime.HelpUri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { status.Text = L.T("Could not open the Microsoft download page. Use this link: ") + VisualCppRuntime.HelpUri.AbsoluteUri + "\n" + ex.Message; }
    }
}
