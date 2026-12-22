using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopTools.Extras;

internal sealed partial class TextToolsWindow : ToolWorkspaceWindow
{
    private readonly AppController controller;
    private readonly Func<IReadOnlyList<string>> readMissingRuntime;
    private readonly TextBox source = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxLength = LocalTranslation.MaxCharacters };
    private readonly TextBox output = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock status = Ui.Text(L.T("Select text in an app, scan an area, or paste text here."), 13, muted: true);
    private readonly ResultStatus resultStatus;
    private readonly Border activity = new() { Height = 4, CornerRadius = new CornerRadius(2), Opacity = 0, Margin = new Thickness(0, 10, 0, 10) };
    private readonly Button translate, cancel, copy;
    private readonly ComboBox ocrLanguage, ocrEngine;
    private readonly Button ocrPackDownload;
    private readonly TextBlock ocrPackStatus = Ui.Text("", 12, muted: true);
    private readonly ProgressBar ocrPackProgress = new() { Minimum = 0, Maximum = 1, Height = 5, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    private const string WindowsEngine = "Windows OCR", PackEngine = "DesktopTools OCR pack";
    private readonly TranslationLanguagePicker languagePair;
    private readonly Button downloadPack, refreshLanguages;
    private readonly TextBlock packStatus = Ui.Text("", 12, muted: true);
    private readonly ProgressBar packProgress = new() { Minimum = 0, Maximum = 1, Height = 5, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    // Long passages translate sentence by sentence; this shows how far a translation has got (collapsed when idle).
    private readonly ProgressBar translateProgress = new() { Minimum = 0, Maximum = 1, Height = 5, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 6, 0, 0) };
    private static readonly TimeSpan TranslationTimeout = TimeSpan.FromMinutes(30);
    private Button scan = null!, copySource = null!;
    private CancellationTokenSource? operation;
    private bool closed, writingSource;
    private int sourceVersion;
    private bool synchronizingSettings;
    private readonly Grid fields = new();
    private readonly Border[] fieldCards = new Border[2];
    private readonly ReadingToolbar reading;
    private const int DefaultTextSize = 17;
    private readonly Grid glassHost = new();
    private readonly ScanOverlay resultGlass = new() { Margin = new Thickness(10, 2, 10, 10) };
    private readonly Image capturedArea = new() { Stretch = Stretch.Uniform, Margin = new Thickness(10, 4, 22, 10), Visibility = Visibility.Collapsed };
    private readonly TextBlock sourceHeading = Ui.Text(L.T("Source text"), 13, true);
    private readonly TextBlock resultHeading = Ui.Text(L.T("Translation"), 13, true);
    private FrameworkElement directionRow = null!, languageRow = null!;
    private bool ocrMode;
    private readonly RadioButton translationTab, screenshotTab;
    private readonly TextBlock modeDescription = Ui.Text("", 12, muted: true);
    private readonly TextBlock runtimeWarning = Ui.Text("", 12);
    private readonly Button runtimeHelp;
    private string lastDirection;
    internal bool IsProcessing => operation != null;
    public TextToolsWindow(AppController controller, Func<IReadOnlyList<string>>? readMissingRuntime = null)
    {
        this.controller = controller;
        this.readMissingRuntime = readMissingRuntime ?? VisualCppRuntime.FindMissingFiles;
        lastDirection = controller.Settings.TranslationDirection;
        Title = L.T("Text tools"); Width = 1120; Height = 780; MinWidth = 750; MinHeight = 520;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; Background = Brushes.Transparent;
        UtilityWindowChrome.EnableBackdrop(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var root = new DockPanel(); var header = UtilityWindowChrome.Header(this, L.T("Text tools"), Close, L.T("Close text tools"), 13, allowMinimize: true, allowMaximize: true, icon: "Translate"); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        var settings = new StackPanel();
        var modes = new Grid(); modes.ColumnDefinitions.Add(new ColumnDefinition()); modes.ColumnDefinitions.Add(new ColumnDefinition());
        translationTab = new RadioButton { Content = Ui.IconLabel("Translate", L.T("Translate text"), 17), GroupName = "TextMode", Tag = "text-mode-translate", Margin = new Thickness(0, 0, 4, 0) };
        screenshotTab = new RadioButton { Content = Ui.IconLabel("ScanText", L.T("Text from screenshot"), 17), GroupName = "TextMode", Tag = "text-mode-screenshot", Margin = new Thickness(4, 0, 0, 0) };
        foreach (var tab in new[] { translationTab, screenshotTab }) Ui.StyleModeTab(tab);
        System.Windows.Automation.AutomationProperties.SetName(translationTab, L.T("Translate text")); System.Windows.Automation.AutomationProperties.SetName(screenshotTab, L.T("Text from screenshot"));
        translationTab.Checked += (_, _) => { if (ocrMode) ShowMode(false); }; screenshotTab.Checked += (_, _) => { if (!ocrMode) ShowMode(true); };
        modes.Children.Add(translationTab); Grid.SetColumn(screenshotTab, 1); modes.Children.Add(screenshotTab);
        var modeSelector = MediaWorkspaceLayout.Status(modes);
        modeSelector.CornerRadius = new CornerRadius(17);
        modeSelector.Padding = new Thickness(4);
        reading = new ReadingToolbar(ZoomReading);
        reading.ShowScale(1, 12d / DefaultTextSize, 40d / DefaultTextSize);
        var commandBar = new DockPanel();
        DockPanel.SetDock(reading, Dock.Right);
        commandBar.Children.Add(reading);
        modeSelector.Margin = new Thickness(0, 4, 12, 6);
        commandBar.Children.Add(modeSelector);
        settings.Children.Add(commandBar);
        modeDescription.Margin = new Thickness(2, 0, 0, 8); settings.Children.Add(modeDescription);
        languagePair = new TranslationLanguagePicker(lastDirection, value =>
        {
            sourceVersion++;
            controller.UpdateSettings(s => s.TranslationDirection = value);
        });
        if (languagePair.Direction != lastDirection) lastDirection = languagePair.Direction;
        languagePair.Margin = new Thickness(0, 0, 0, 8);
        var translationSettings = new StackPanel(); translationSettings.Children.Add(languagePair);
        var packRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        downloadPack = Ui.Button(L.T("Download offline packs"), async () => await DownloadPacksAsync());
        downloadPack.Content = Ui.IconLabel("Folder", L.T("Download offline packs"));
        DockPanel.SetDock(downloadPack, Dock.Right); packRow.Children.Add(downloadPack);
        packStatus.TextWrapping = TextWrapping.Wrap; packStatus.VerticalAlignment = VerticalAlignment.Center;
        packStatus.Margin = new Thickness(0, 0, 12, 0); packRow.Children.Add(packStatus);
        translationSettings.Children.Add(packRow); translationSettings.Children.Add(packProgress);
        directionRow = translationSettings;
        // Windows OCR stays the default; the optional OCR pack is a second engine (spec section 8). The language list follows the engine.
        ocrEngine = Ui.Choice([WindowsEngine, PackEngine], LocalOcr.PackEngineChosen ? PackEngine : WindowsEngine,
            value => { if (!synchronizingSettings) controller.UpdateSettings(s => s.OcrEngine = value == PackEngine ? "Pack" : "Windows"); }, aiChoices: [PackEngine]);
        ocrEngine.Tag = "ocr-engine"; ocrEngine.MinWidth = 180;
        System.Windows.Automation.AutomationProperties.SetName(ocrEngine, L.T("Text reader"));
        var languages = LocalOcr.Choices();
        ocrLanguage = new ComboBox { ItemsSource = languages, MinWidth = 180, SelectedItem = LocalOcr.SelectChoice(languages, SavedOcrTag()) };
        ocrLanguage.SelectionChanged += (_, _) => { if (!synchronizingSettings && ocrLanguage.SelectedItem is OcrLanguage selected) SaveOcrChoice(selected); RefreshOcrPackStatus(); };
        var ocrChoices = new DockPanel();
        refreshLanguages = Ui.IconButton("Refresh", L.T("Refresh Windows OCR languages"), RefreshOcrLanguages);
        DockPanel.SetDock(refreshLanguages, Dock.Right); ocrChoices.Children.Add(refreshLanguages);
        ocrPackDownload = Ui.Button(L.T("Download"), async () => await DownloadOcrPackAsync());
        ocrPackDownload.Content = Ui.IconLabel("Save", L.T("Download")); ocrPackDownload.Tag = "ocr-pack-download"; ocrPackDownload.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(ocrPackDownload, Dock.Right); ocrChoices.Children.Add(ocrPackDownload);
        ocrChoices.Children.Add(ocrLanguage);
        var ocrSettings = new StackPanel();
        var pickers = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        pickers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.9, GridUnitType.Star) });
        pickers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        void Picker(int column, string title, string description, FrameworkElement control)
        {
            var group = new StackPanel { Margin = new Thickness(column == 0 ? 0 : 6, 0, column == 0 ? 6 : 0, 0) };
            var label = Ui.Text(title, 12, true);
            label.Margin = new Thickness(1, 0, 0, 5);
            Ui.Tip(group, description);
            group.Children.Add(label); group.Children.Add(control);
            Grid.SetColumn(group, column); pickers.Children.Add(group);
        }
        Picker(0, L.T("Text reader"), L.T("Windows OCR is built in. The DesktopTools OCR pack is an optional download that reads small text more accurately."), ocrEngine);
        Picker(1, L.T("Screen text language"), L.T("Uses installed Windows OCR language packs, or the OCR pack's alphabets."), ocrChoices);
        ocrSettings.Children.Add(pickers);
        ocrPackStatus.TextWrapping = TextWrapping.Wrap; ocrPackStatus.Tag = "ocr-pack-status"; ocrPackStatus.Margin = new Thickness(0, 0, 0, 8);
        ocrSettings.Children.Add(ocrPackStatus); ocrSettings.Children.Add(ocrPackProgress);
        languageRow = ocrSettings;
        var modeSettings = new Grid();
        modeSettings.Children.Add(directionRow);
        modeSettings.Children.Add(languageRow);
        var options = new ScrollViewer
        {
            Content = modeSettings, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false
        };
        settings.Children.Add(options);
        var preferences = Ui.IconButton("Settings", L.T("Settings"), () =>
            options.Visibility = options.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible);
        preferences.Visibility = Visibility.Collapsed;
        reading.Children.Insert(0, preferences);
        reading.FocusChanged += expanded =>
        {
            if (!IsHosted) header.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            preferences.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            options.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
            modeDescription.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        };
        root.SizeChanged += (_, e) => options.MaxHeight = Math.Clamp(e.NewSize.Height * .28, 90, 215);
        RefreshOcrPackStatus();
        DockPanel.SetDock(settings, Dock.Top); root.Children.Add(settings);
        var footer = new StackPanel(); activity.SetResourceReference(Border.BackgroundProperty, "AccentOnSurface"); footer.Children.Add(activity);
        resultStatus = new ResultStatus(status);
        footer.Children.Add(resultStatus);
        System.Windows.Automation.AutomationProperties.SetName(translateProgress, L.T("Translation progress")); footer.Children.Add(translateProgress);
        runtimeWarning.TextWrapping = TextWrapping.Wrap; runtimeWarning.Margin = new Thickness(0, 8, 0, 0);
        footer.Children.Add(runtimeWarning);
        runtimeHelp = Ui.Button(L.T("Open Microsoft Visual C++ Runtime download page"), OpenRuntimeHelp);
        runtimeHelp.HorizontalAlignment = HorizontalAlignment.Left; runtimeHelp.Margin = new Thickness(0, 8, 0, 0);
        footer.Children.Add(runtimeHelp);
        var actions = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        translate = Ui.Button(L.T("Translate"), async () => await TranslateAsync(), true);
        translate.MinWidth = 116; translate.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(translate, Dock.Right); actions.Children.Add(translate);
        cancel = Ui.IconButton("Close", L.T("Cancel"), () => operation?.Cancel()); cancel.Visibility = Visibility.Collapsed; DockPanel.SetDock(cancel, Dock.Right); actions.Children.Add(cancel);
        copy = Ui.IconButton("Copy", L.T("Copy result"), () => { if (Copy(ocrMode ? source.Text : output.Text)) Ui.Flash(copy!); }); copy.IsEnabled = false;
        scan = Ui.ActionButton("ScanText", L.T("Scan screen text"), async () => await controller.CaptureAsync(textOnly: true, textWorkspace: this));
        scan.HorizontalAlignment = HorizontalAlignment.Left; actions.Children.Add(scan);
        copySource = Ui.IconButton("Copy", L.T("Copy source"), () => { if (Copy(source.Text)) Ui.Flash(copySource!); });
        imageToggle = Ui.Button(L.T("Selected area"), ToggleTranslatedImage);
        Ui.SetGlyph(imageToggle, null);
        imageToggle.MinWidth = 94;
        imageToggle.Margin = new Thickness(8, 0, 0, 0);
        imageToggle.Visibility = Visibility.Collapsed;
        DockPanel.SetDock(imageToggle, Dock.Right);
        actions.Children.Insert(1, imageToggle);
        footer.Children.Add(actions);
        var footerSurface = DialogPresentation.Footer(footer);
        footerSurface.Margin = new Thickness(0, 12, 0, 0); footerSurface.Padding = new Thickness(0);
        DockPanel.SetDock(footerSurface, Dock.Bottom); root.Children.Add(footerSurface);
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); fields.RowDefinitions.Add(new RowDefinition());
        fields.ColumnDefinitions.Add(new ColumnDefinition()); fields.ColumnDefinitions.Add(new ColumnDefinition());
        for (int column = 0; column < 2; column++)
        {
            var surface = fieldCards[column] = new ContourBorder { PanelShape = true, CornerRadius = DesignTokens.PanelRadius, BorderThickness = new Thickness(1), IsHitTestVisible = false };
            surface.SetResourceReference(Border.BackgroundProperty, "Card");
            surface.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            surface.Margin = new Thickness(0, 0, column == 0 ? 12 : 0, 0);
            Grid.SetRowSpan(surface, 2); Grid.SetColumn(surface, column); fields.Children.Add(surface);
        }
        var leftHeading = new DockPanel { Margin = new Thickness(12, 4, 22, 0), MinHeight = 38 }; DockPanel.SetDock(copySource, Dock.Right); leftHeading.Children.Add(copySource); leftHeading.Children.Add(sourceHeading); fields.Children.Add(leftHeading);
        var rightHeading = new DockPanel { Margin = new Thickness(12, 4, 10, 0), MinHeight = 38 }; DockPanel.SetDock(copy, Dock.Right); rightHeading.Children.Add(copy); rightHeading.Children.Add(resultHeading); Grid.SetColumn(rightHeading, 1); fields.Children.Add(rightHeading);
        source.Margin = new Thickness(10, 2, 22, 10); Grid.SetRow(source, 1); fields.Children.Add(source);
        output.Margin = new Thickness(10, 2, 10, 10); Grid.SetRow(output, 1); Grid.SetColumn(output, 1); fields.Children.Add(output);
        Grid.SetRow(capturedArea, 1); fields.Children.Add(capturedArea); root.Children.Add(fields);
        Grid.SetRow(translationPicture, 1); fields.Children.Add(translationPicture);
        Grid.SetRow(pictureScroll, 1); Grid.SetColumnSpan(pictureScroll, 2); fields.Children.Add(pictureScroll);
        System.Windows.Automation.AutomationProperties.SetName(pictureScroll, L.T("Selected area"));
        pictureScroll.Content = pictureOverlay;
        pictureScroll.SizeChanged += (_, _) => SetPictureZoom(pictureZoom);
        pictureScroll.PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            ZoomReading(Math.Sign(e.Delta)); e.Handled = true;
        };
        Grid.SetRow(resultGlass, 1); Grid.SetColumn(resultGlass, 1); fields.Children.Add(resultGlass);
        System.Windows.Automation.AutomationProperties.SetName(capturedArea, L.T("Selected area"));
        glassHost.Children.Add(root);
        var card = Ui.Card(glassHost, 20); card.Margin = new Thickness(0); card.SetResourceReference(Border.BackgroundProperty, "GlassSurface"); card.SetResourceReference(Border.BorderBrushProperty, "GlassRim"); Content = card;
        source.VerticalContentAlignment = VerticalAlignment.Top; output.VerticalContentAlignment = VerticalAlignment.Top;
        source.Padding = output.Padding = new Thickness(12); source.FontSize = output.FontSize = DefaultTextSize;
        source.IsInactiveSelectionHighlightEnabled = output.IsInactiveSelectionHighlightEnabled = true;
        foreach (var box in new[] { source, output })
            box.PreviewMouseWheel += (_, e) =>
            {
                if (Keyboard.Modifiers != ModifierKeys.Control) return;
                ZoomReading(Math.Sign(e.Delta)); e.Handled = true;
            };
        System.Windows.Automation.AutomationProperties.SetName(source, L.T("Source text")); System.Windows.Automation.AutomationProperties.SetName(output, L.T("Translation"));
        System.Windows.Automation.AutomationProperties.SetName(languagePair, L.T("Translation direction")); System.Windows.Automation.AutomationProperties.SetName(ocrLanguage, L.T("Screen text language"));
        source.TextChanged += (_, _) =>
        {
            if (!writingSource)
            {
                // A correction in the OCR editor can reuse the same line positions.
                // Inserting or removing rows invalidates the mapping.
                if (!ocrMode || recognizedLayout == null ||
                    source.Text.ReplaceLineEndings("\n").Split('\n').Length != recognizedLayout.Words.Select(w => w.LineIndex).Distinct().Count())
                    recognizedLayout = null;
                Invalidate();
            }
            RefreshButtons();
        };
        controller.SettingsChanged += SettingsChanged;
        Closed += (_, _) => { closed = true; controller.SettingsChanged -= SettingsChanged; operation?.Cancel(); StopAnimation(); HideTranslatedImage(); recognizedLayout = null; source.Clear(); output.Clear(); capturedArea.Source = null; };
        WorkspaceVisibility += () => { if (WorkspaceVisible && !IsProcessing) RefreshOcrLanguages(); UpdateAnimation(); };
        Activated += (_, _) => { if (!IsProcessing) RefreshOcrLanguages(); };
        PreviewKeyDown += (_, e) => OnWorkspaceKeyDown(e);
        Motion.WindowEntrance(this); ShowMode(!controller.Settings.TranslationEnabled); RefreshButtons();
    }
    protected override void OnWorkspaceKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsProcessing) { operation?.Cancel(); e.Handled = true; return; }
        if (reading.Handle(e)) return;
        if (e.Key == Key.Escape && !IsHosted) { Close(); e.Handled = true; }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Enter && translate.IsEnabled)
        {
            e.Handled = true;
            if (!e.IsRepeat) _ = TranslateAsync();
        }
    }

    private void ZoomReading(int step)
    {
        if (pictureScroll.IsVisible)
        {
            SetPictureZoom(step == 0 ? 1 : pictureZoom * Math.Pow(1.25, step));
            return;
        }
        source.FontSize = output.FontSize = step == 0 ? DefaultTextSize : Math.Clamp(source.FontSize + 2 * step, 12, 40);
        UpdateReadingScale();
    }

    private void UpdateReadingScale()
    {
        if (pictureScroll.Visibility == Visibility.Visible) reading.ShowScale(pictureZoom, 1, 12);
        else reading.ShowScale(source.FontSize / DefaultTextSize, 12d / DefaultTextSize, 40d / DefaultTextSize);
    }

    private void ExpandSmallResult()
    {
        if (WorkspaceVisible && !reading.Expanded && source.ActualHeight is > 0 and < 145) reading.Toggle();
    }
    internal void ShowMode(bool ocr)
    {
        bool modeChanged = ocrMode != ocr;
        var focused = IsKeyboardFocusWithin ? Keyboard.FocusedElement as UIElement : null;
        if (modeChanged)
        {
            HideTranslatedImage();
            operation?.Cancel();
            ClearResultGlass();
        }
        ocrMode = ocr;
        translationTab.IsChecked = !ocr; screenshotTab.IsChecked = ocr;
        modeDescription.Text = L.T(ocr ? "Select an area of your screen, then copy the recognized text." : "Type or paste text, choose the languages, then translate.");
        scan.Visibility = ocr ? Visibility.Visible : Visibility.Collapsed; copySource.Visibility = ocr ? Visibility.Collapsed : Visibility.Visible;
        // Both settings panels are measured so switching modes leaves the editors in place.
        directionRow.Visibility = ocr ? Visibility.Hidden : Visibility.Visible;
        languageRow.Visibility = ocr ? Visibility.Visible : Visibility.Hidden;
        capturedArea.Visibility = ocr ? Visibility.Visible : Visibility.Collapsed;
        source.Visibility = pictureScroll.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
        output.Visibility = ocr ? Visibility.Collapsed : source.Visibility;
        Grid.SetColumn(source, ocr ? 1 : 0); source.Margin = new Thickness(10, 2, ocr ? 10 : 22, 10);
        sourceHeading.Text = L.T(ocr ? "Selected area" : "Source text"); resultHeading.Text = L.T(ocr ? "Recognized text" : "Translation");
        System.Windows.Automation.AutomationProperties.SetName(source, L.T(ocr ? "Recognized text" : "Source text")); RefreshButtons();
        RefreshRuntimeWarning();
        if (modeChanged && recognizedLayout != null)
        {
            string content = ocr || string.IsNullOrWhiteSpace(output.Text) ? source.Text : output.Text;
            if (!string.IsNullOrWhiteSpace(content)) ShowImageText(content);
        }
        if (!modeChanged || !WorkspaceVisible) return;
        Motion.Transition(ocr ? languageRow : directionRow);
        Motion.Transition(fields);
        if (focused is { IsVisible: false } or { IsEnabled: false }) source.Focus();
    }
    private bool Copy(string text) { try { if (!string.IsNullOrWhiteSpace(text)) { var copied = DesktopTools.Native.ClipboardService.SetText(text); if (copied.Success) { status.Text = L.T("Text copied."); MainWindow.ConfirmCopy(status, status.Text); return true; } controller.Report(L.T("Could not copy text: ") + copied.Error); } } catch (Exception ex) { controller.Report(L.T("Could not copy text: ") + ex.Message); } return false; }
    private void SettingsChanged()
    {
        if (closed) return;
        if (lastDirection != controller.Settings.TranslationDirection)
        {
            lastDirection = controller.Settings.TranslationDirection; Invalidate();
            languagePair.SetDirection(lastDirection);
        }
        string engine = LocalOcr.PackEngineChosen ? PackEngine : WindowsEngine;
        if (!Equals(ocrEngine.SelectedItem, engine))
        {
            synchronizingSettings = true;
            try { ocrEngine.SelectedItem = engine; } finally { synchronizingSettings = false; }
        }
        var shown = (ocrLanguage.ItemsSource as IEnumerable<OcrLanguage>)?.ToArray() ?? [];
        bool packShown = shown.Any(l => OcrPackPipeline.TryParseTag(l.Tag, out _));
        if (packShown != LocalOcr.PackEngineChosen) { operation?.Cancel(); RefreshOcrLanguages(); }
        else
        {
            var language = shown.FirstOrDefault(l => l.Tag == SavedOcrTag());
            if (language != null && !Equals(ocrLanguage.SelectedItem, language))
            {
                operation?.Cancel(); synchronizingSettings = true;
                try { ocrLanguage.SelectedItem = language; } finally { synchronizingSettings = false; }
            }
        }
        RefreshButtons(); UpdateAnimation();
    }
    private void RefreshOcrLanguages()
    {
        if (closed || IsProcessing) return;
        var languages = LocalOcr.Choices();
        synchronizingSettings = true;
        try
        {
            ocrLanguage.ItemsSource = languages;
            ocrLanguage.SelectedItem = LocalOcr.SelectChoice(languages, SavedOcrTag());
        }
        finally { synchronizingSettings = false; }
        // A temporary fallback (for example after removing a Windows language pack)
        // must not replace the saved choice just because the workspace was activated.
        RefreshOcrPackStatus();
    }
    /// <summary>The reading tag the settings point at: the pack's saved script group with the pack engine, else the Windows OCR language.</summary>
    private string SavedOcrTag() => controller.Settings.OcrEngine == "Pack" && OcrPackPipeline.TryParseKey(controller.Settings.OcrPackScript, out var script)
        ? OcrPackPipeline.Tag(script) : controller.Settings.ScreenTextLanguage;
    private void SaveOcrChoice(OcrLanguage selected)
    {
        if (OcrPackPipeline.TryParseTag(selected.Tag, out var script))
        {
            string key = OcrPackPipeline.Key(script);
            if (controller.Settings.OcrPackScript != key) controller.UpdateSettings(s => s.OcrPackScript = key);
        }
        else if (controller.Settings.ScreenTextLanguage != selected.Tag) controller.UpdateSettings(s => s.ScreenTextLanguage = selected.Tag);
    }
    private OcrPackScript? SelectedPackScript => ocrLanguage.SelectedItem is OcrLanguage language && OcrPackPipeline.TryParseTag(language.Tag, out var script) ? script : null;
    internal string OcrPackStatusText => ocrPackStatus.Text;
    private void RefreshOcrPackStatus()
    {
        if (closed || ocrPackDownload == null) return;
        var script = SelectedPackScript;
        var missing = script is { } chosen ? OcrPackEngine.MissingPacks(chosen) : [];
        ocrPackDownload.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ocrPackDownload.IsEnabled = !IsProcessing;
        refreshLanguages.Visibility = script == null ? Visibility.Visible : Visibility.Collapsed;
        ocrPackStatus.Visibility = script == null ? Visibility.Collapsed : Visibility.Visible;
        ocrPackStatus.Text = script == null ? ""
            : missing.Any(pack => ModelPacks.StateOf(pack) == ModelPackState.Damaged) ? L.T("The OCR pack is damaged. Download it again to use it.")
            : missing.Count > 0 ? L.F($"Not downloaded yet ({ModelPacks.FormatSize(missing.Sum(pack => pack.TotalBytes))}). Until then, text is read with Windows OCR.")
            : L.T("OCR pack ready. Text is read on this PC.");
    }
    /// <summary>Asks for each missing pack's licence in the consent window (text finder first), then downloads the accepted ones.</summary>
    private async Task DownloadOcrPackAsync()
    {
        if (closed || IsProcessing || SelectedPackScript is not { } script) return;
        var packs = OcrPackEngine.MissingPacks(script);
        if (packs.Count == 0) { RefreshOcrPackStatus(); return; }
        var consents = ModelPacks.Consents();
        try
        {
            foreach (var pack in packs)
                if (!ModelConsentWindow.Ask(this, pack, consents)) { status.Text = L.T("Download canceled."); return; }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { status.Text = L.T("Could not download the OCR pack: ") + ex.Message; return; }
        var cancellation = Begin(L.T("Downloading the OCR pack…"), TimeSpan.FromMinutes(30));
        ocrPackProgress.Visibility = Visibility.Visible; ocrPackProgress.Value = 0;
        try
        {
            for (int i = 0; i < packs.Count; i++)
            {
                int index = i;
                var progress = new Progress<double>(value => { if (!closed && operation == cancellation) ocrPackProgress.Value = (index + value) / packs.Count; });
                await ModelPacks.InstallAsync(packs[i], consents, progress, cancellation.Token);
            }
            if (!closed) status.Text = L.T("OCR pack ready. Text is read on this PC.");
        }
        catch (OperationCanceledException) { if (!closed) status.Text = L.T("Download canceled."); }
        catch (Exception ex) { if (!closed) status.Text = L.T("Could not download the OCR pack: ") + ex.Message; }
        finally
        {
            if (!closed) ocrPackProgress.Visibility = Visibility.Collapsed;
            End(cancellation);
            if (!closed) RefreshOcrLanguages();
        }
    }
    private void RefreshPackStatus()
    {
        if (closed) return;
        var missing = TranslationPacks.Missing(languagePair.Direction);
        packStatus.Text = missing.Count > 0
            ? L.F($"Offline packs needed: {missing.Sum(pack => pack.Files.Sum(file => file.Bytes)) / 1048576d:0} MB. Download once; your text stays on this PC.")
            : L.T(TranslationPacks.Route(languagePair.Direction).Length == 2 ? "Offline translation through English. Review the result." : "Offline packs ready. Your text stays on this PC.");
        downloadPack.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        downloadPack.IsEnabled = !IsProcessing;
    }
    private async Task DownloadPacksAsync()
    {
        if (closed || IsProcessing) return;
        var packs = TranslationPacks.Missing(languagePair.Direction);
        if (packs.Count == 0) return;
        // Each new pack's licence is accepted in the consent window first (spec 2.4); declining any of them downloads nothing.
        var consents = ModelPacks.Consents();
        try
        {
            foreach (var pack in packs)
                if (!ModelConsentWindow.Ask(this, TranslationPacks.ConsentPack(pack), consents)) { status.Text = L.T("Download canceled."); return; }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { status.Text = L.T("Could not download offline packs: ") + ex.Message; return; }
        var cancellation = Begin(L.T("Downloading offline packs…"), TimeSpan.FromMinutes(30));
        packProgress.Visibility = Visibility.Visible; packProgress.Value = 0;
        try
        {
            for (int i = 0; i < packs.Count; i++)
            {
                int index = i;
                var progress = new Progress<double>(value => { if (!closed && operation == cancellation) packProgress.Value = (index + value) / packs.Count; });
                await TranslationPacks.InstallAsync(packs[i].Direction, consents, progress, cancellation.Token);
            }
            if (!closed) status.Text = L.T("Offline packs ready. Your text stays on this PC.");
        }
        catch (OperationCanceledException) { if (!closed) status.Text = L.T("Processing canceled. You can try again."); }
        catch (Exception ex) { if (!closed) status.Text = L.T("Could not download offline packs: ") + ex.Message; }
        finally { if (!closed) packProgress.Visibility = Visibility.Collapsed; End(cancellation); }
    }
    private void ClearResultGlass()
    {
        resultStatus.Reset();
        resultGlass.Reset();
        GlassSuccessEffect.Stop(glassHost);
    }
    private void Invalidate()
    {
        sourceVersion++;
        HideTranslatedImage();
        operation?.Cancel();
        ClearResultGlass();
        output.Clear();
        if (!ocrMode && recognizedLayout != null) ShowImageText(source.Text);
        copy.IsEnabled = false;
        status.Text = !ocrMode ? L.T("Text changed. Translate when ready.")
            : string.IsNullOrWhiteSpace(source.Text) ? L.T("Select an area of your screen, then copy the recognized text.")
            : L.T("Text ready. Review and edit it before copying.");
    }
    internal void SetSource(string text)
    {
        recognizedLayout = null; capturedArea.Source = null; ShowMode(false); Invalidate(); writingSource = true; try { source.Text = text; } finally { writingSource = false; }
        status.Text = string.IsNullOrWhiteSpace(text) ? L.T("Selection unavailable. Paste text here or use Scan screen text.") : L.T("Review the source, then choose Translate."); RefreshButtons();
        if (!string.IsNullOrWhiteSpace(text) && text.Length <= LocalTranslation.MaxCharacters)
            _ = DetectSelectionAsync(text, sourceVersion);
    }

    private async Task DetectSelectionAsync(string text, int version)
    {
        var detected = await Task.Run(() => ScreenLanguage.Detect(text));
        if (closed || ocrMode || version != sourceVersion || IsProcessing) return;
        if (!ApplyDetectedLanguage(detected))
            status.Text = L.T("Check the source and target languages, then choose Translate.");
    }

    internal async Task TranslateAsync()
    {
        if (closed || !controller.Settings.TranslationEnabled || string.IsNullOrWhiteSpace(source.Text)) return;
        sourceVersion++;
        ShowMode(false);
        if (RefreshRuntimeWarning().Count > 0)
        {
            status.Text = L.T("Local translation is unavailable until Microsoft Visual C++ x64 is installed.");
            controller.Report(status.Text, NotificationKind.Warning);
            return;
        }
        if (TranslationPacks.Missing(languagePair.Direction).Count > 0) { status.Text = L.T("Download the offline language pack first."); return; }
        var input = source.Text; string language = languagePair.Direction;
        var cancellation = Begin(L.T("Translating locally…"), TranslationTimeout);
        resultGlass.StartRim(task: ScanTask.Translate);
        translateProgress.Value = 0; translateProgress.Visibility = Visibility.Visible;
        var progress = new Progress<double>(value => { if (!closed && operation == cancellation) translateProgress.Value = value; });
        try
        {
            var result = await LocalTranslation.TranslateAsync(input, language, cancellation.Token, null, progress); cancellation.Token.ThrowIfCancellationRequested();
            if (!closed && operation == cancellation)
            {
                output.Text = result; status.Text = L.T("Translation ready. Review it before use.");
                ExpandSmallResult();
                ShowImageText(result);
                if (!string.IsNullOrWhiteSpace(result))
                {
                    resultStatus.Ready();
                    if (WorkspaceVisible) resultGlass.Complete(glassHost, pictureScroll.IsVisible ? pictureScroll : output);
                }
            }
        }
        catch (OperationCanceledException) { if (!closed && operation == cancellation) status.Text = L.T("Processing canceled. You can try again."); }
        catch (Exception ex) { if (!closed && operation == cancellation) status.Text = L.T("Translation failed: ") + ex.Message; }
        finally { if (operation == cancellation) translateProgress.Visibility = Visibility.Collapsed; End(cancellation); }
    }
    private CancellationTokenSource Begin(string message, TimeSpan? timeout = null)
    {
        if (!ocrMode && recognizedLayout != null) ShowImageText(source.Text);
        else HideTranslatedImage();
        ClearResultGlass();
        operation?.Cancel(); output.Clear(); translateProgress.Visibility = Visibility.Collapsed; var next = new CancellationTokenSource(timeout ?? TimeSpan.FromMinutes(2)); operation = next; status.Text = message; RefreshButtons(); UpdateAnimation(); return next;
    }
    private void End(CancellationTokenSource completed)
    {
        if (operation == completed)
        {
            resultGlass.Stop();
            operation = null;
            if (!closed)
            {
                // The engine may have changed while this ran (the list is not rebuilt during an operation).
                bool packShown = (ocrLanguage.ItemsSource as IEnumerable<OcrLanguage>)?.Any(l => OcrPackPipeline.TryParseTag(l.Tag, out _)) == true;
                if (packShown != LocalOcr.PackEngineChosen) RefreshOcrLanguages();
                RefreshButtons(); UpdateAnimation();
            }
        }
        completed.Dispose();
    }
    private void RefreshButtons()
    {
        translate.IsEnabled = !closed && !IsProcessing && controller.Settings.TranslationEnabled && !string.IsNullOrWhiteSpace(source.Text);
        if (translate.IsEnabled) translate.IsEnabled = TranslationPacks.Missing(languagePair.Direction).Count == 0;
        languagePair.IsEnabled = refreshLanguages.IsEnabled = !IsProcessing; RefreshPackStatus();
        copy.IsEnabled = !IsProcessing && !string.IsNullOrWhiteSpace(ocrMode ? source.Text : output.Text); cancel.Visibility = IsProcessing ? Visibility.Visible : Visibility.Collapsed; ocrLanguage.IsEnabled = ocrEngine.IsEnabled = !IsProcessing;
        copySource.IsEnabled = !IsProcessing && !string.IsNullOrWhiteSpace(source.Text);
        scan.IsEnabled = !IsProcessing && controller.Settings.ScreenTextEnabled;
        if (ocrPackDownload != null) ocrPackDownload.IsEnabled = !IsProcessing;
    }
    private IReadOnlyList<string> RefreshRuntimeWarning()
    {
        var missing = ocrMode ? Array.Empty<string>() : readMissingRuntime();
        bool unavailable = missing.Count > 0;
        runtimeWarning.Text = unavailable
            ? L.T("Local translation needs Microsoft Visual C++ x64. Install it to use offline translation. Screen text scanning still works.")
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
    private void StopAnimation()
    {
        if (closed) ClearResultGlass();
        activity.BeginAnimation(OpacityProperty, null);
        activity.Opacity = IsProcessing && !closed ? .65 : 0;
    }
    private void UpdateAnimation()
    {
        resultGlass.UpdateLight();
        if (closed || !WorkspaceVisible || !IsProcessing || !Motion.Enabled) { StopAnimation(); return; }
        if (activity.HasAnimatedProperties) return;
        activity.Opacity = .65;
        activity.BeginAnimation(OpacityProperty, Motion.Tween(0, .65, Motion.HoverDuration));
    }
}
