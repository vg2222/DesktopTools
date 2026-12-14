using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.UI;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Text.Json;

namespace DesktopTools.Extras;

public sealed partial class ScreenshotEditorView
{
    private AutoRedactOptions _redactOptions = new();
    private RedactionReviewState _reviewState = new();
    private RedactionStyle _redactionStyle;
    private CancellationTokenSource? _analysisCancellation;
    private readonly CancellationTokenSource _exportCancellation = new();
    internal CancellationToken ExportCancellationToken { get; private set; }
    private bool _reviewClosed, _reviewInitialized, _reviewBeforeOutput, _exporting;
    private long _reviewDocumentRevision;
    private int _resizeHandle = -1;
    private ListBox _findings = null!;
    private StackPanel _selectionActions = null!;
    private TextBlock _scanStatus = null!;
    private Border _detectionNotice = null!;
    private TextBlock _faceStatus = null!;
    private Button _faceDownload = null!;
    private CancellationTokenSource? _faceInstall;
    private Button _findButton = null!, _hideAllButton = null!, _acceptButton = null!, _ignoreButton = null!, _skipButton = null!, _cancelScan = null!;
    private readonly List<Button> _exportButtons = [];
    private Func<BitmapSource, ScreenshotExportAction, Task<bool>>? _exportAsync;
    private readonly HiddenDetailsOption _hiddenDetails = new();

    /// <summary>
    /// What the image's source file carries and whether the next saved copy leaves it out. Screenshots have no source file;
    /// Image tools passes the imported file's details and keeps the choice for that image's export.
    /// </summary>
    internal void ShowHiddenDetails(HiddenDetails? details, bool remove, Action<bool>? changed) => _hiddenDetails.Show(details, remove, changed);
    internal Func<BitmapSource, string, IReadOnlyCollection<string>, CancellationToken, Task<IReadOnlyList<SensitiveFinding>>> AnalyzeSensitiveData { get; set; }
        = (image, language, categories, token) => SensitiveDataAnalyzer.AnalyzeAsync(image, language, categories, token);

    private void InitializeRedaction(StackPanel properties, WrapPanel tools, Panel actions, AutoRedactOptions? options,
        bool automaticReview, Func<BitmapSource, ScreenshotExportAction, Task<bool>>? exportAsync)
    {
        _redactOptions = options == null ? new() : JsonSerializer.Deserialize<AutoRedactOptions>(JsonSerializer.Serialize(options))!;
        _redactOptions.Normalize(); _redactionStyle = Enum.Parse<RedactionStyle>(_redactOptions.Style);
        _reviewState = new(automaticReview); _reviewBeforeOutput = automaticReview; _exportAsync = exportAsync;
        ExportCancellationToken = _exportCancellation.Token;
        _exportButtons.AddRange(actions.Children.OfType<Button>());
        _findButton = Ui.Button(L.T("Check screenshot"), async () => await FindSensitiveDataAsync());
        _findButton.Margin = new Thickness(3, 1, 3, 1);
        _findButton.MinHeight = 32;
        _findButton.Padding = new Thickness(9, 5, 9, 5);
        Ui.Tip(_findButton, L.T("Check the screenshot, then hide all or choose areas."));
        _findButton.Name = "FindSensitiveData"; _findButton.Content = Ui.IconLabel("Shield", L.T("Check screenshot"), 15, textSize: 13); tools.Children.Add(_findButton);
        var pane = new StackPanel { Margin = new Thickness(0, 0, 0, 18) };
        pane.Children.Add(Ui.Text(L.T("Hide private data"), 16, true));
        _scanStatus = Ui.Text(L.T("Check the screenshot, then hide all or choose areas."), 12, muted: true);
        _scanStatus.Margin = new Thickness(0, 6, 0, 10); pane.Children.Add(_scanStatus);
        // Optional face finder (spec section 9): suggests faces like text findings once its pack is downloaded with licence consent.
        var faceRow = new StackPanel { Margin = new Thickness(0, 0, 0, 10), Visibility = FaceDetector.Pack == null ? Visibility.Collapsed : Visibility.Visible };
        _faceStatus = Ui.Text("", 11, muted: true); _faceStatus.TextWrapping = TextWrapping.Wrap; faceRow.Children.Add(_faceStatus);
        _faceDownload = Ui.Button(L.T("Download"), async () => await DownloadFaceFinderAsync()); _faceDownload.Name = "DownloadFaceFinder";
        _faceDownload.HorizontalAlignment = HorizontalAlignment.Left; _faceDownload.Margin = new Thickness(0, 6, 0, 0); faceRow.Children.Add(_faceDownload);
        RefreshFaceRow();
        _hideAllButton = Ui.Button(L.T("Hide all found"), () => HideSensitiveData(_reviewState.Findings.ToArray()), true);
        _hideAllButton.Name = "HideAllSensitiveData"; _hideAllButton.Content = Ui.IconLabel("Redaction", L.T("Hide all found"), primary: true);
        _hideAllButton.Margin = new Thickness(0, 0, 0, 8); pane.Children.Add(_hideAllButton);
        _acceptButton = Ui.Button(L.T("Hide selected"), AcceptSensitiveData); _acceptButton.Name = "AcceptSensitiveData";
        _ignoreButton = Ui.Button(L.T("Keep selected visible"), IgnoreSensitiveData); _ignoreButton.Name = "IgnoreSensitiveData";
        _selectionActions = new StackPanel();
        _acceptButton.Margin = new Thickness(0, 0, 0, 6); _ignoreButton.Margin = new Thickness(0);
        _selectionActions.Children.Add(_acceptButton); _selectionActions.Children.Add(_ignoreButton);
        _skipButton = Ui.Button(L.T("Keep remaining visible"), () => { _analysisCancellation?.Cancel(); _reviewState.SkipRemaining(); _scanStatus.Text = L.T("Remaining areas stay visible. Check the image before sharing."); RefreshFindings(); });
        _skipButton.Margin = new Thickness(0, 0, 0, 8);
        _cancelScan = Ui.Button(L.T("Cancel analysis"), () => { _analysisCancellation?.Cancel(); _reviewState.Invalidate(); _scanStatus.Text = L.T(_reviewState.RequiresScanToExport ? "Check cancelled. Check again or continue without checking." : "Check cancelled. Copy and Save still work."); RefreshFindings(); }); pane.Children.Add(_cancelScan);
        var manual = Ui.Button(L.T("Add cover manually"), () => { if (_showingOriginal) ToggleOriginal(); CommitText(); CancelGesture(); _tool = "Redaction"; Update(); });
        manual.SetResourceReference(BorderBrushProperty, "Muted");
        manual.BorderThickness = new Thickness(1);
        manual.Content = Ui.IconLabel("Redaction", L.T("Add cover manually")); manual.Margin = new Thickness(0, 0, 0, 8);
        var optionsPane = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
        optionsPane.Children.Add(Ui.Text(L.T("Text language"), 12, true));
        var languageChoice = new ComboBox { ItemsSource = LocalOcr.Languages, MinWidth = 140, Margin = new Thickness(0, 0, 0, 8) };
        languageChoice.SelectedItem = LocalOcr.SelectLanguage(LocalOcr.Languages, _redactOptions.Language);
        System.Windows.Automation.AutomationProperties.SetName(languageChoice, L.T("OCR language"));
        languageChoice.SelectionChanged += (_, _) =>
        {
            if (languageChoice.SelectedItem is not OcrLanguage language) return;
            _redactOptions.Language = language.Tag; _analysisCancellation?.Cancel(); _reviewState.Invalidate();
            _detectionNotice.Visibility = Visibility.Collapsed;
            _scanStatus.Text = L.T("Check the screenshot, then hide all or choose areas.");
            RefreshFindings();
        };
        optionsPane.Children.Add(languageChoice);
        optionsPane.Children.Add(Ui.Text(L.T("Mixed text is also checked with installed English and app-language OCR."), 11, muted: true));
        optionsPane.Children.Add(Ui.Text(L.T("Redaction style"), 12, true));
        var style = Ui.Choice(new[] { "Solid", "Pixelate", "Blur" }, _redactOptions.Style, _ => { });
        style.Name = "RedactionStyleChoice"; style.Margin = new Thickness(0, 4, 0, 8);
        var template = new DataTemplate(); var text = new FrameworkElementFactory(typeof(TextBlock)); text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding { Converter = new StyleLabelConverter() }); template.VisualTree = text; style.ItemTemplate = template;
        System.Windows.Automation.AutomationProperties.SetName(style, L.T("Redaction style"));
        style.SelectionChanged += (_, _) =>
        {
            _redactionStyle = Enum.Parse<RedactionStyle>((string)style.SelectedItem);
            var selected = _document.Items.FirstOrDefault(a => a.Id == _drawing.SelectedId);
            if (selected?.Kind == AnnotationKind.Redaction) { _document.Replace(selected with { RedactionStyle = _redactionStyle }); Update(); }
        };
        optionsPane.Children.Add(style);
        optionsPane.Children.Add(Ui.Text(L.T("Solid cover removes visible text. Blur and pixelation offer weaker hiding."), 11, muted: true));
        _findings = new ListBox { Name = "SensitiveFindings", SelectionMode = SelectionMode.Extended, MaxHeight = 160, Margin = new Thickness(0, 0, 0, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        System.Windows.Automation.AutomationProperties.SetName(_findings, L.T("Sensitive data"));
        _findings.SetResourceReference(BackgroundProperty, "Card"); _findings.SetResourceReference(ForegroundProperty, "Text"); _findings.BorderThickness = new Thickness(0);
        ScrollViewer.SetHorizontalScrollBarVisibility(_findings, ScrollBarVisibility.Disabled);
        var frame = new FrameworkElementFactory(typeof(Border)); frame.Name = "FindingFrame";
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(9)); frame.SetValue(Border.PaddingProperty, new Thickness(10)); frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        frame.SetValue(Border.BackgroundProperty, System.Windows.Media.Brushes.Transparent); frame.SetValue(Border.BorderBrushProperty, System.Windows.Media.Brushes.Transparent);
        var content = new FrameworkElementFactory(typeof(ContentPresenter)); content.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("Content") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent }); frame.AppendChild(content);
        var itemTemplate = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = frame };
        foreach (var property in new[] { ListBoxItem.IsSelectedProperty, ListBoxItem.IsKeyboardFocusWithinProperty })
        {
            var trigger = new Trigger { Property = property, Value = true };
            trigger.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("AccentOnSurface"), "FindingFrame"));
            if (property == ListBoxItem.IsSelectedProperty) trigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Selected"), "FindingFrame"));
            itemTemplate.Triggers.Add(trigger);
        }
        var itemStyle = new Style(typeof(ListBoxItem)); itemStyle.Setters.Add(new Setter(Control.TemplateProperty, itemTemplate)); _findings.ItemContainerStyle = itemStyle;
        _findings.SelectionChanged += (_, _) => { _drawing.SelectedFinding = (_findings.SelectedItem as ListBoxItem)?.Tag is SensitiveFinding f ? f.Id : null; RefreshReviewControls(); };
        pane.Children.Add(_findings);
        pane.Children.Add(_selectionActions);
        pane.Children.Add(_skipButton);
        // Detection is automatic and imperfect; say so every time a check has finished (below the list, so the list keeps its place).
        var noticeText = Ui.Text(L.T("Automatic detection can miss some private data, such as very small, blurred or unusual text, images and handwriting. Look through the picture yourself before you share it."), 11, muted: true);
        var noticeIcon = Ui.Icon("About", 15); noticeIcon.VerticalAlignment = VerticalAlignment.Top; noticeIcon.Margin = new Thickness(0, 1, 8, 0);
        var noticeRow = new DockPanel(); DockPanel.SetDock(noticeIcon, Dock.Left); noticeRow.Children.Add(noticeIcon); noticeRow.Children.Add(noticeText);
        _detectionNotice = new Border { Name = "DetectionNotice", Child = noticeRow, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
        _detectionNotice.SetResourceReference(Border.BackgroundProperty, "Field"); _detectionNotice.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        pane.Children.Add(_detectionNotice);
        pane.Children.Add(manual);
        pane.Children.Add(faceRow);
        _hiddenDetails.View.Margin = new Thickness(0, 10, 0, 4); pane.Children.Add(_hiddenDetails.View);
        var optionsButton = Ui.Button(L.T("Detection options"), () => optionsPane.Visibility = optionsPane.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible);
        optionsButton.SetResourceReference(BorderBrushProperty, "Muted");
        optionsButton.BorderThickness = new Thickness(1);
        optionsButton.Content = Ui.IconLabel("Settings", L.T("Detection options")); optionsButton.Margin = new Thickness(0, 8, 0, 0);
        pane.Children.Add(optionsButton); pane.Children.Add(optionsPane);
        // Two clearly separate jobs share the side panel: styling what you draw, and hiding private data.
        var drawPane = new StackPanel();
        foreach (var child in properties.Children.Cast<UIElement>().ToArray()) { properties.Children.Remove(child); drawPane.Children.Add(child); }
        var stylePane = BuildStylePane();
        var tabs = new Grid { Margin = new Thickness(0, 0, 0, 14) };
        for (int i = 0; i < (_hosted ? 2 : 3); i++) tabs.ColumnDefinitions.Add(new ColumnDefinition());
        var drawTab = new RadioButton { Content = L.T("Draw"), GroupName = "EditorPanel", Margin = new Thickness(0, 0, 3, 0) };
        var styleTab = new RadioButton { Content = L.T("Style"), GroupName = "EditorPanel", Margin = new Thickness(3, 0, 3, 0) };
        var privacyTab = new RadioButton { Content = L.T("Hide data"), GroupName = "EditorPanel", Margin = new Thickness(3, 0, 0, 0) };
        var tabList = new[] { drawTab, styleTab, privacyTab };
        var shownTabs = _hosted ? new[] { drawTab, privacyTab } : tabList;   // Style (frame, background, shadow) only applies to finished copies, not to Image tools
        for (int i = 0; i < tabList.Length; i++)
        {
            tabList[i].FontSize = 12; tabList[i].Padding = new Thickness(4, 8, 4, 7);
            if (shownTabs.Contains(tabList[i])) { Grid.SetColumn(tabList[i], Array.IndexOf(shownTabs, tabList[i])); tabs.Children.Add(tabList[i]); }
            string[] tabIcons = ["Draw", "Background", "Shield"];
            System.Windows.Automation.AutomationProperties.SetName(tabList[i], (string)tabList[i].Content);
            // Icon above the label: three equal tabs stay readable in every language, including long German or Polish words.
            var tabContent = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            var tabIcon = Ui.Icon(tabIcons[i], 17); tabIcon.HorizontalAlignment = HorizontalAlignment.Center; tabContent.Children.Add(tabIcon);
            var tabLabel = Ui.Text((string)tabList[i].Content, 12, true); tabLabel.Margin = new Thickness(0, 4, 0, 0); tabLabel.TextTrimming = TextTrimming.CharacterEllipsis; tabLabel.TextAlignment = TextAlignment.Center; tabContent.Children.Add(tabLabel);
            tabList[i].Content = tabContent; Ui.Tip(tabList[i], System.Windows.Automation.AutomationProperties.GetName(tabList[i]));
            Ui.StyleModeTab(tabList[i]);
        }
        void ShowPanel(int index)
        {
            FrameworkElement selected = index == 0 ? drawPane : index == 1 ? stylePane : pane;
            bool entering = selected.Visibility != Visibility.Visible && properties.IsLoaded;
            drawPane.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            stylePane.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
            pane.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;
            if (tabList[index].IsChecked != true) tabList[index].IsChecked = true;
            if (index == 1) RefreshStylePreview();
            if (entering) Motion.Transition(selected);
        }
        void ShowPrivacy(bool privacy) { if (privacy) ShowPanel(2); else if (pane.Visibility == Visibility.Visible) ShowPanel(0); }
        drawTab.Checked += (_, _) => { if (_tool == "Redaction") { _tool = "Pen"; Update(); } ShowPanel(0); };
        styleTab.Checked += (_, _) => ShowPanel(1);
        privacyTab.Checked += (_, _) => ShowPanel(2);
        _showPrivacyTab = ShowPrivacy;
        properties.Children.Add(tabs); properties.Children.Add(drawPane); if (!_hosted) properties.Children.Add(stylePane); properties.Children.Add(pane);
        ShowPanel(automaticReview ? 2 : 0);
        _reviewDocumentRevision = _document.Revision; _reviewInitialized = true;
        if (automaticReview) Loaded += async (_, _) => await FindSensitiveDataAsync();
        RefreshFindings();
    }

    internal async Task FindSensitiveDataAsync()
    {
        if (_reviewClosed || _reviewState.IsScanning || _exporting) return;
        _showPrivacyTab?.Invoke(true);
        if (_showingOriginal) ToggleOriginal(); CommitText(); CancelGesture(); UpdateRedactionReview();
        _analysisCancellation?.Cancel(); _analysisCancellation?.Dispose();
        var cancellation = new CancellationTokenSource(); _analysisCancellation = cancellation;
        long revision = _reviewState.BeginScan(), imageRevision = _document.Revision;
        HideReviewReminder();
        _detectionNotice.Visibility = Visibility.Collapsed;
        _scanStatus.Text = L.T("Analyzing this image locally…"); RefreshFindings(); StartScanEffect();
        try
        {
            var languages = LocalOcr.Languages; var language = LocalOcr.SelectLanguage(languages, _redactOptions.Language);
            if (language == null) { _reviewState.FailScan(revision); _scanStatus.Text = L.T("No Windows OCR languages are installed. Add a language pack in Windows Settings → Time & language → Language & region, then reopen this window."); return; }
            _scanStatus.Text = L.F($"Checking text ({language.Name})…");
            var image = _document.Export(); var crop = _document.Crop; var analyze = AnalyzeSensitiveData;
            var result = await Task.Run(() => analyze(image, language.Tag, _redactOptions.Categories, cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (_reviewClosed || imageRevision != _document.Revision) return;
            var full = result.Select(f => f with { Bounds = new(f.Bounds.X + crop.X, f.Bounds.Y + crop.Y, f.Bounds.Width, f.Bounds.Height) }).ToArray();
            if (!_reviewState.CompleteScan(revision, full)) return;
            _scanOverlay?.Complete(_styleStack, _styleCard);
            _scanStatus.Text = full.Length == 0 ? L.T("Nothing found. Check the image or add a cover manually.") : L.F($"Found areas: {full.Length}");
            RefreshFaceRow(afterCheck: true);
            _detectionNotice.Visibility = Visibility.Visible;
            string reminder = L.T("Check finished. Detection can miss some data, so look through the picture yourself before you share it.");
            if (Window.GetWindow(this) is MainWindow { IsActive: true, HasModal: false } host && IsVisible)
                host.ShowFeedback(reminder, 7, NotificationKind.Warning);
            else if (IsVisible && Window.GetWindow(this) is { IsActive: true })
                ShowReviewReminder(reminder);
            else _report(reminder);
        }
        catch (OperationCanceledException) { if (!_reviewClosed) _reviewState.FailScan(revision); }
        catch (SensitiveDataAnalysisException ex) { if (!_reviewClosed) { _reviewState.FailScan(revision); _scanStatus.Text = ex.Message; } }
        catch (Exception) { if (!_reviewClosed) { _reviewState.FailScan(revision); _scanStatus.Text = L.T("Could not analyze this image. Try again, add covers manually, or ignore this check."); } }
        finally { StopScanEffect(); if (!_reviewClosed) RefreshFindings(); }
    }

    private const int CoverPadding = 3;
    private void AcceptSensitiveData()
    {
        HideSensitiveData(SelectedFindings());
    }
    private void HideSensitiveData(IReadOnlyList<SensitiveFinding> selected)
    {
        if (selected.Count == 0 || _reviewState.IsScanning || _exporting) return;
        CommitText(); CancelGesture();
        _document.AddRange(selected.Select(f => new Annotation { Kind = AnnotationKind.Redaction, RedactionStyle = _redactionStyle, Points = [new(Math.Max(0, f.Bounds.X - CoverPadding), Math.Max(0, f.Bounds.Y - CoverPadding)), new(Math.Min(_image.PixelWidth, f.Bounds.X + f.Bounds.Width + CoverPadding), Math.Min(_image.PixelHeight, f.Bounds.Y + f.Bounds.Height + CoverPadding))] }).ToArray());
        _reviewDocumentRevision = _document.Revision; _reviewState.Resolve(selected.Select(f => f.Id).ToArray());
        _tool = "Select"; _drawing.SelectedId = null; // finished covers read as plain black bars, not as one selected box with handles
        _scanStatus.Text = L.F($"Hidden areas: {selected.Count}. Undo restores them."); RefreshFindings(); Update();
    }
    private SensitiveFinding[] SelectedFindings() => _findings.SelectedItems.OfType<ListBoxItem>().Select(i => (SensitiveFinding)i.Tag).ToArray();
    private void IgnoreSensitiveData()
    {
        _reviewState.Resolve(SelectedFindings().Select(f => f.Id).ToArray());
        _scanStatus.Text = _reviewState.HasUnresolved ? L.F($"Found areas: {_reviewState.Findings.Count}")
            : L.T("Remaining areas stay visible. Check the image before sharing.");
        RefreshFindings();
    }
    /// <summary>The face row under the check status: what the optional face finder adds, or how to get it.</summary>
    private void RefreshFaceRow(bool afterCheck = false)
    {
        if (_faceInstall != null) return;
        var state = FaceDetector.State;
        _faceStatus.Text = state switch
        {
            ModelPackState.Installed => afterCheck && FaceDetector.LastCheckSkipped ? L.T("Faces were not checked this time. Check the screenshot again.") : L.T("Faces are suggested too."),
            ModelPackState.Damaged => L.T("Faces were not checked: the face finder is damaged. Download it again."),
            _ => L.F($"Also suggest faces with the optional face finder ({ModelPacks.FormatSize(FaceDetector.Pack?.TotalBytes ?? 0)}).")
        };
        string label = L.T(state == ModelPackState.Damaged ? "Download again" : "Download");
        _faceDownload.Content = label; System.Windows.Automation.AutomationProperties.SetName(_faceDownload, label);
        _faceDownload.Visibility = state == ModelPackState.Installed ? Visibility.Collapsed : Visibility.Visible;
        _faceDownload.IsEnabled = true;
    }

    /// <summary>Licence window first; nothing downloads without consent. The next check then suggests faces too.</summary>
    private async Task DownloadFaceFinderAsync()
    {
        var pack = FaceDetector.Pack; var owner = Window.GetWindow(this);
        if (pack == null || owner == null || _faceInstall != null || _reviewClosed) return;
        var consents = ModelPacks.Consents();
        try { if (!consents.IsCurrent(pack, ModelPacks.LicenseText(pack)) && !ModelConsentWindow.Ask(owner, pack, consents)) { _faceStatus.Text = L.T("Download canceled."); return; } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _faceStatus.Text = L.T("Could not download the face finder: ") + ex.Message; return; }
        if (_reviewClosed) return;
        var cancellation = new CancellationTokenSource(); _faceInstall = cancellation; _faceDownload.IsEnabled = false;
        _faceStatus.Text = L.T("Downloading the face finder…");
        try
        {
            var progress = new Progress<double>(value => { if (_faceInstall == cancellation) _faceStatus.Text = L.F($"Downloading the face finder… {value:P0}"); });
            await ModelPacks.InstallAsync(pack, consents, progress, cancellation.Token);
            _faceInstall = null; if (_reviewClosed) return;
            RefreshFaceRow(); _faceStatus.Text = L.T("Face finder ready. Check the screenshot again to include faces.");
        }
        catch (OperationCanceledException) { _faceInstall = null; if (!_reviewClosed) RefreshFaceRow(); }
        catch (Exception ex) { _faceInstall = null; if (!_reviewClosed) { RefreshFaceRow(); _faceStatus.Text = L.T("Could not download the face finder: ") + ex.Message; } }
        finally { if (_faceInstall == cancellation) _faceInstall = null; cancellation.Dispose(); }
    }

    internal static string CategoryLabel(string category) => category switch
    { "face" => "Faces", "email" => "Email addresses", "phone" => "Phone numbers", "ip" => "IP addresses", "path" => "Local file paths", "credential" => "Keys, tokens and passwords", "username" => "Usernames", "account" => "Account IDs", "serial" => "Serial numbers", _ => "Sensitive data" };
    private void RefreshFindings()
    {
        _findings.Items.Clear();
        int number = 0;
        foreach (var finding in _reviewState.Findings)
        {
            var row = new StackPanel(); row.Children.Add(Ui.Text(L.F($"Area {++number}"), 12, true));
            row.Children.Add(Ui.Text(string.Join(", ", finding.Categories.Select(c => L.T(CategoryLabel(c)))), 11, muted: true));
            _findings.Items.Add(new ListBoxItem { Tag = finding, Content = row });
        }
        _drawing.Suggestions = _reviewState.Findings; _drawing.SelectedFinding = null;
        RefreshReviewControls();
    }
    private void RefreshReviewControls()
    {
        if (!_reviewInitialized || _reviewClosed) return;
        _findButton.IsEnabled = !_reviewState.IsScanning && !_exporting;
        _hideAllButton.IsEnabled = _reviewState.HasUnresolved && !_reviewState.IsScanning && !_exporting;
        _hideAllButton.Visibility = _reviewState.HasUnresolved ? Visibility.Visible : Visibility.Collapsed;
        _findings.Visibility = _reviewState.HasUnresolved ? Visibility.Visible : Visibility.Collapsed;
        _selectionActions.Visibility = _findings.SelectedItems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _skipButton.Margin = new Thickness(0, _findings.SelectedItems.Count > 0 ? 8 : 0, 0, 8);
        _acceptButton.IsEnabled = _ignoreButton.IsEnabled = _findings.SelectedItems.Count > 0 && !_reviewState.IsScanning && !_exporting;
        // "Continue without checking" exists only where a missing check blocks output; the ordinary editor never needs it.
        _skipButton.IsEnabled = !_reviewState.IsScanning && !_exporting && (_reviewState.RequiresScanToExport || _reviewState.HasUnresolved);
        _skipButton.Visibility = !_reviewState.IsScanning && (_reviewState.RequiresScanToExport || _reviewState.HasUnresolved) ? Visibility.Visible : Visibility.Collapsed;
        _skipButton.Content = L.T(_reviewState.RequiresScanToExport ? "Continue without checking" : "Keep remaining visible");
        _cancelScan.Visibility = _reviewState.IsScanning ? Visibility.Visible : Visibility.Collapsed;
        foreach (var button in _exportButtons) button.IsEnabled = _reviewState.CanExport && !_exporting;
        _drawing.InvalidateVisual();
    }
    private void UpdateRedactionReview()
    {
        if (!_reviewInitialized || _reviewClosed || _reviewDocumentRevision == _document.Revision) return;
        _reviewDocumentRevision = _document.Revision; _analysisCancellation?.Cancel(); _reviewState.Invalidate();
        if (_reviewState.NeedsScan) _scanStatus.Text = L.T(_reviewState.RequiresScanToExport ? "Image changed. Scan again or explicitly ignore this check."
            : "Image changed since the last check. Check again to look for new private data. Copy and Save still work.");
        RefreshFindings();
    }
    private void CloseRedactionReview()
    {
        _reviewClosed = true; _reviewState.Close();
        _exportCancellation.Cancel(); _exportCancellation.Dispose();
        _analysisCancellation?.Cancel(); _analysisCancellation?.Dispose(); _analysisCancellation = null;
        _faceInstall?.Cancel();
    }

    private static Point[] RedactionHandles(Rect r) => [r.TopLeft, new(r.X + r.Width / 2, r.Y), r.TopRight, new(r.Right, r.Y + r.Height / 2), r.BottomRight, new(r.X + r.Width / 2, r.Bottom), r.BottomLeft, new(r.X, r.Y + r.Height / 2)];
    private bool TryBeginRedactionResize(Point point)
    {
        if (_tool != "Select") return false;
        var selected = _document.Items.FirstOrDefault(a => a.Id == _drawing.SelectedId);
        if (selected?.Kind != AnnotationKind.Redaction || selected.Points.Count < 2) return false;
        var handles = RedactionHandles(new Rect(selected.Points[0], selected.Points[^1]));
        _resizeHandle = Array.FindIndex(handles, p => (p - point).Length <= _drawing.HandleRadius * 1.5);
        if (_resizeHandle < 0) return false;
        _movingOriginal = selected; _points.Add(point); _gesture = true; _drawing.Pending = selected; _surface.CaptureMouse(); return true;
    }
    private bool ResizeRedaction(Point point)
    {
        if (_resizeHandle < 0 || _movingOriginal == null) return false;
        var r = new Rect(_movingOriginal.Points[0], _movingOriginal.Points[^1]);
        double left = r.Left, right = r.Right, top = r.Top, bottom = r.Bottom;
        if (_resizeHandle is 0 or 6 or 7) left = Math.Min(point.X, right - 1);
        if (_resizeHandle is 2 or 3 or 4) right = Math.Max(point.X, left + 1);
        if (_resizeHandle is 0 or 1 or 2) top = Math.Min(point.Y, bottom - 1);
        if (_resizeHandle is 4 or 5 or 6) bottom = Math.Max(point.Y, top + 1);
        _drawing.Pending = _movingOriginal with { Points = [new(left, top), new(right, bottom)] }; _drawing.InvalidateVisual(); return true;
    }
    private sealed class StyleLabelConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => L.T(value?.ToString() switch { "Solid" => "Solid cover", "Pixelate" => "Pixelate", _ => "Blur" });
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => System.Windows.Data.Binding.DoNothing;
    }
}
