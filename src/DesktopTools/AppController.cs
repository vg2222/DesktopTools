using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Text.Json;
using System.Diagnostics;
using Microsoft.Win32;
using DesktopTools.Core;
using DesktopTools.Native;
using DesktopTools.UI;
using DesktopTools.Extras;
using Forms = System.Windows.Forms;

namespace DesktopTools;

internal sealed partial class AppController : IDisposable
{
    private readonly SettingsStore store;
    private readonly HotkeyService hotkeys = new();
    private IReadOnlyDictionary<string, string> unavailableShortcuts = new Dictionary<string, string>();
    internal IReadOnlyDictionary<string, string> UnavailableShortcuts => unavailableShortcuts;
    internal IReadOnlyDictionary<string, string> RegisteredShortcuts => hotkeys.RegisteredHotkeys;
    private readonly EscapeKeyService escape = new();
    private QuickWheelWindow? quickWheel;
    public void OpenQuickWheel(bool held = false)
    {
        if (!Settings.QuickWheelEnabled || IsBusy || quickWheel != null) return;
        uint? key = held && HotkeyGesture.TryParse(Settings.QuickWheelShortcut, out var gesture, out _) ? gesture.VirtualKey : null;
        nint previous = NativeWindowService.GetForegroundWindowHandle();
        bool Available(string action) => FeatureAvailability.IsWheelAvailable(Settings, action);
        quickWheel = new QuickWheelWindow(Settings.QuickWheelItems, Available, action =>
        {
            quickWheel = null; UpdateEscape();
            if (disposed || action == null) return;
            NativeWindowService.RestoreForeground(previous);
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                if (disposed || !Available(action)) return;
                switch(action)
                {
                    case "Draw": ToggleDraw(); break; case "Capture": _ = CaptureAsync(); break;
                    case "Laser": TogglePresentation("Laser"); break; case "Spotlight": TogglePresentation("Spotlight"); break; case "Freeze": _ = FreezeAsync(); break;
                    case "File shelf": OpenFileShelf(); break; case "Notes": OpenFloatingNotes(); break; case "Audio": OpenAudioControls(); break;
                    case "Text tools": OpenTextToolsWindow(); break; case "Scan screen text": _ = CaptureAsync(textOnly: true); break; case "Screen recorder": OpenScreenRecorder(); break; case "Video editor": OpenVideoEditor(); break; case "QR codes": OpenQrCodes(); break; case "Image tools": OpenImageTools(); break; case "Eyedropper": _ = PickScreenColorAsync(); break; case "Teleprompter": OpenTeleprompter(); break;
                }
            });
        }, key);
        quickWheel.Show(); quickWheel.Activate(); UpdateEscape();
    }
    private bool scanningText;
    private bool pickingColor;
    private readonly WindowPinService windowPins = new();
    private readonly Dictionary<string, Window> utilityWindows = new();
    private void OpenUtility(string key, Func<Window> create)
    {
        if (!utilityWindows.TryGetValue(key, out var window)) { window = create(); utilityWindows[key] = window; window.Closed += (_, _) => utilityWindows.Remove(key); }
        NativeWindowService.ShowForeground(window);
    }
    private T OpenWorkspace<T>(string key, string title, Func<T> create) where T : ToolWorkspaceWindow
    {
        if (!utilityWindows.TryGetValue(key, out var existing))
        {
            existing = create();
            utilityWindows.Add(key, existing);
            existing.Closed += (_, _) => utilityWindows.Remove(key);
        }
        var tool = (T)existing;
        PresentWorkspace(key, title, tool);
        return tool;
    }

    private void PresentWorkspace(string key, string title, ToolWorkspaceWindow tool)
    {
        if (State == OverlayState.Draw) Interact(false);
        var host = EnsureMainWindow();
        host.ShowToolWorkspace(key, title, tool);
        NativeWindowService.ShowForeground(host);
    }
    public void OpenTeleprompter() { if (Settings.TeleprompterEnabled) OpenUtility("Teleprompter", () => new TeleprompterWindow(Settings, UpdateSettings)); }
    private void ToggleTeleprompter()
    {
        if (!Settings.TeleprompterEnabled) return;
        if (utilityWindows.TryGetValue("Teleprompter", out var window)) ((TeleprompterWindow)window).TogglePlayback(); else OpenTeleprompter();
    }
    public void OpenQrCodes() { if (Settings.QrCodesEnabled) OpenWorkspace("QR", "QR Generator", () => new QrCodeWindow(Report)); }
    public void OpenScreenRecorder()
        => OpenScreenRecorder(null);
    internal void OpenScreenRecorder(Func<Window, string?>? chooseOutput)
    {
        if (!Settings.ScreenRecorderEnabled) return;
        try { OpenWorkspace("Recorder", "Screen recorder", () => new ScreenRecorderWindow(this, chooseOutput)); }
        catch (Exception ex) { Report(L.T("Recorder unavailable. Install Microsoft Visual C++ x64 Runtime and the Windows Media Feature Pack if required. ") + ex.Message); }
    }
    private bool preparingQuit;
    private IDisposable? exitSuppression;
    internal bool IsExiting => exitSuppression != null || disposed;

    private async Task QuitAsync()
    {
        if (preparingQuit || IsExiting) return;
        using var documents = TextDocumentWindow.ReviewShutdown();
        if (documents == null || !TrySaveNotes()) return;
        preparingQuit = true;
        try
        {
            await PrepareForShutdownAsync();
            await AiRuntime.ReleaseForExitAsync();
            if (!TrySaveNotes()) { preparingQuit = false; return; }
        }
        catch (Exception ex)
        {
            preparingQuit = false;
            Report(ex.Message, NotificationKind.Error);
            return;
        }
        if (disposed) return;
        // Shutdown closes WPF windows before OnExit. Keep dismissal disabled
        // through that pass, including the main window's close-to-tray handler.
        exitSuppression = DesktopTools.Presentation.WindowDismissal.Suppress();
        if (tray != null) tray.Visible = false;
        documents.Shutdown();
    }
    private async Task PrepareForShutdownAsync()
    {
        if (utilityWindows.TryGetValue("Recorder", out var window)) await ((ScreenRecorderWindow)window).StopAsync();
        // A reset or import deletes or replaces app data; a model or translation download must have closed its files first.
        if (!await ModelPacks.StopDownloadsAsync(TimeSpan.FromSeconds(10)))
            throw new InvalidOperationException(L.T("Wait for the current download to finish, then try again."));
    }
    internal RecordingMarkerStore RecordingMarkers { get; }
    internal TranscriptStore Transcripts { get; }
    public void OpenVideoEditor() { if (Settings.VideoEditorEnabled) OpenWorkspace("Video", "Video Editor", () => new VideoEditorWindow(Report, RecordingMarkers.Load, Transcripts, this)); }
    /// <summary>Opens the video editor on a recording with its Transcript tab showing. Nothing is transcribed until the user asks.</summary>
    internal async void OpenVideoEditorForTranscript(string path)
    {
        if (!Settings.VideoEditorEnabled) return;
        try
        {
            OpenVideoEditor();
            if (utilityWindows.TryGetValue("Video", out var window) && window is VideoEditorWindow editor)
            {
                editor.ShowTranscriptTab();
                await editor.LoadAndSeekAsync(path, TimeSpan.Zero);
            }
        }
        catch (Exception ex) { Report(L.T("Could not open the recording for a transcript: ") + ex.Message); }
    }
    internal async void OpenVideoEditorAt(string path, TimeSpan position)
    {
        if (!Settings.VideoEditorEnabled) return;
        try
        {
            OpenVideoEditor();
            if (utilityWindows.TryGetValue("Video", out var window) && window is VideoEditorWindow editor)
                await editor.LoadAndSeekAsync(path, position);
        }
        catch (Exception ex) { Report(L.T("Could not open recording marker: ") + ex.Message); }
    }
    internal TextToolsWindow? OpenTextTools()
    {
        if (!Settings.TranslationEnabled && !Settings.ScreenTextEnabled) return null;
        return OpenWorkspace("Text", "Text Tools", () => new TextToolsWindow(this));
    }
    private int textRequestVersion;
    internal void OpenTextToolsForTranslation(string text)
    {
        if (disposed || !Settings.TranslationEnabled) return;
        textRequestVersion++;
        OpenTextTools()?.SetSource(text);
    }

    private async void TranslateEditorLayout(BitmapSource image, OcrLayout layout)
    {
        // Editors can outlive a settings change or a pending selection request.
        if (disposed || !Settings.TranslationEnabled) return;
        textRequestVersion++;
        try
        {
            if (OpenTextTools() is { } target) await target.TranslateLayoutAsync(image, layout);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!disposed) Report(L.T("Translation failed: ") + ex.Message); }
    }
    public void OpenTextToolsWindow() { textRequestVersion++; OpenTextTools(); }
    public async Task TranslateSelectionAsync()
    {
        if (IsBusy || !Settings.TranslationEnabled) return;
        int version = ++textRequestVersion;
        nint foreground = NativeWindowService.GetForegroundWindowHandle();
        string? text = await SelectedTextService.ReadAsync(foreground);
        if (!disposed && !IsBusy && version == textRequestVersion && Settings.TranslationEnabled) OpenTextTools()?.SetSource(text ?? "");
    }
    public void OpenImageTools() { if (Settings.ImageToolsEnabled) OpenWorkspace("Images", "Image Editor", () => new ImageToolsWindow(Report, getAutoRedact: () => Settings.AutoRedact, translate: Settings.TranslationEnabled ? OpenTextToolsForTranslation : null,
            getBackgroundModel: () => Settings.BackgroundModel, setBackgroundModel: value => UpdateSettings(s => s.BackgroundModel = value),
            translateLayout: Settings.TranslationEnabled ? TranslateEditorLayout : null)); }
    public void OpenStepGuide() { if (Settings.CaptureEnabled) OpenWorkspace("StepGuide", "Step-by-step guide", () => new StepGuideWindow(() => LastCapture, () => CaptureHistory.Entries, Settings.SaveDirectory, Report, () => Settings.AutoRedact)); }
    public void ToggleWindowPin()
    {
        if (!Settings.WindowPinEnabled) return;
        try { Report(L.T(windowPins.ToggleForeground() ? "Window pinned above other windows." : "Window unpinned.")); }
        catch (Exception ex) { Report(L.T("Could not pin window: ") + ex.Message); }
    }
    public async Task PickScreenColorAsync()
    {
        if (IsBusy || !Settings.EyedropperEnabled) return;
        IsBusy = true; pickingColor = true; using var cancellation = new CancellationTokenSource(); captureCancellation = cancellation; UpdateEscape();
        try { var color = await ScreenEyedropperWindow.PickSampleAsync(cancellation.Token); if (color != null && !disposed) { if (utilityWindows.TryGetValue("Sample", out var previous)) previous.Close(); OpenWorkspace("Sample", "Sampled color", () => new SampledColorWindow(color.Color, Report, color.Pixels, () => _ = PickScreenColorAsync())); } }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Report(L.T("Could not sample screen color: ") + ex.Message); }
        finally { captureCancellation = null; pickingColor = false; IsBusy = false; UpdateEscape(); }
    }
    private Window? controlDialog;
    private FileShelfWindow? fileShelf;
    private FloatingNotesService? floatingNotes;
    // WPF ignores Closing cancellation during Shutdown. Flush pending edits after asynchronous waits too.
    private bool TrySaveNotes() => floatingNotes?.TryFlush() != false;
    private AudioControlsWindow? audioControls;
    public void OpenFileShelf()
    {
        if (!Settings.FileShelfEnabled) return;
        fileShelf ??= new FileShelfWindow(Report, ToggleFileShelfPresentation);
        if (fileShelf.IsVisible) fileShelf.Hide();
        PresentWorkspace("Files", "File shelf", fileShelf);
    }
    private void ToggleFileShelfPresentation(FileShelfWindow shelf)
    {
        if (!shelf.IsHosted) { OpenFileShelf(); return; }
        main?.UndockWorkspace("Files", shelf);
        shelf.Topmost = Settings.FileShelfTopmost;
        NativeWindowService.ShowForeground(shelf);
    }
    public void OpenFloatingNotes()
    {
        if (!Settings.FloatingNotesEnabled) return;
        floatingNotes ??= new FloatingNotesService(smoke ? Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-notes") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools", "notes"), Report);
        floatingNotes.PresentManager = notes => PresentWorkspace("Notes", "Notes", notes);
        floatingNotes.DefaultTopmost = Settings.NotesTopmost; floatingNotes.Show();
    }
    public void OpenAudioControls()
    {
        if (!Settings.AudioControlsEnabled) return;
        if (audioControls == null) { audioControls = new AudioControlsWindow(Report); audioControls.Closed += (_, _) => audioControls = null; }
        PresentWorkspace("Audio", "Audio controls", audioControls);
    }
    private readonly OverlayStateMachine machine = new();
    private readonly Forms.NotifyIcon? tray;
    private readonly System.Drawing.Icon? trayIcon;
    private TrayMenuPopup? trayMenu;
    private readonly bool smoke;
    internal bool IsSmoke => smoke;
    private MainWindow? main;
    private OverlayWindow? overlay;
    private Window? captureNotice;
    private Window? statusNotice;
    private SelectionWindow? selector;
    private PresentationSession? presentation;
    private Window? presentationControls;
    private string? presentationMode;
    private BitmapSource? frozenFrame;
    private nint previousForeground;
    private bool disposed;
    private CancellationTokenSource? captureCancellation;
    private (MonitorInfo Monitor, Rect Region)? lastRegion;
    public CaptureHistory CaptureHistory { get; } = new();
    public PresentationHudService Hud { get; }
    public bool CanRepeatCapture => lastRegion.HasValue;
    public AppSettings Settings { get; private set; }
    public AnnotationDocument Document { get; } = new();
    public string Tool { get; private set; }
    public PaletteWindow? Palette { get; private set; }
    public OverlayState State => machine.State;
    private bool busy;
    public bool IsBusy { get => busy; private set => busy = value; }
    public BitmapSource? LastCapture { get; private set; }
    public event Action? SettingsChanged;
    public event Action<string>? StatusChanged;
    public string Status { get; private set; } = "";
    public bool Dark => Settings.Theme == "Dark" || (Settings.Theme == "System" && !SystemUsesLight());
    private static bool trimHandlerRegistered;
    private static void RegisterTrimOnClose()
    {
        if (trimHandlerRegistered) return; trimHandlerRegistered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.UnloadedEvent, new RoutedEventHandler((sender, e) => { if (ReferenceEquals(sender, e.OriginalSource)) MemoryTrimmer.Request(); }));
    }
    public AppController(bool smoke)
    {
        this.smoke = smoke; AppCapturePrivacy.Initialize();
        Transcripts = new TranscriptStore(smoke ? Path.Combine(Environment.CurrentDirectory, "smoke-transcripts") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools", "transcripts"));
        RecordingMarkers = new RecordingMarkerStore(smoke ? Path.Combine(Environment.CurrentDirectory, "smoke-recording-markers") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools", "recording-markers"));
        store = new SettingsStore(smoke ? Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-settings") : null);
        Settings = store.Load(); L.Use(Settings.Language); Tool = Settings.DefaultTool; LocalOcr.ApplySettings(Settings); ModelPacks.ApplySettings(Settings); AiRuntime.PreferredDevice = Settings.AiDevice;
        AiRuntime.GraphicsCardFallback = _ => Application.Current?.Dispatcher.BeginInvoke(() =>
            Report(L.T("The graphics card could not run an AI model, so DesktopTools uses the processor until you restart it."), NotificationKind.Warning));
        LocalOcr.ChooseEngine = (engine, script) => UpdateSettings(s => { s.OcrEngine = engine; s.OcrPackScript = script; });
        Hud = new PresentationHudService(Report, () => Settings.HideControlsFromCapture)
        { IsAvailable = id => FeatureAvailability.IsAvailable(Settings, id) };
        Hud.Changed += UpdateEscape;
        ApplyHudSettings();
        escape.Pressed += CancelActiveTool;
        ApplyTheme();
        // Every closed window (editor, text tools, notices) is a good moment to give its memory back.
        RegisterTrimOnClose();
        MemoryTrimmer.Request();
        hotkeys.Pressed += HandleHotkey;
        if (!smoke)
        {
            unavailableShortcuts = hotkeys.RegisterAvailable(Bindings(Settings));
            if (unavailableShortcuts.Count > 0)
                Report(L.T("A shortcut is unavailable. Open Shortcuts to choose another binding."), NotificationKind.Warning);
        }
        if (store.RecoveryMessage != null) Report(store.RecoveryMessage);
        if (!smoke)
        {
            trayIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
            tray = new Forms.NotifyIcon { Icon = trayIcon ?? System.Drawing.SystemIcons.Application, Text = "DesktopTools", Visible = true };
            tray.MouseClick += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left) { if (trayMenu != null) trayMenu.IsOpen = false; OpenMain(); }
                else if (e.Button == Forms.MouseButtons.Right)
                {
                    trayMenu ??= new TrayMenuPopup(OpenMain, OpenScreenRecorder, PinLast, () => OpenQuickWheel(), () => _ = QuitAsync(), UnlockPinnedImages, ClosePinnedImages, () => HasLockedPins);
                    trayMenu.IsOpen = !trayMenu.IsOpen;
                }
            };
            tray.BalloonTipClicked += (_, _) => OpenMain();
            if (Settings.StartAtLogin && store.RecoveryMessage == null)
            {
                try { StartupService.SetEnabled(true); } catch (Exception ex) { Report(ex.Message, NotificationKind.Error); }
            }
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemEvents.UserPreferenceChanged += PreferenceChanged;
        }
    }
    private static Dictionary<string, string> Bindings(AppSettings s) => FeatureShortcutCatalog.Bindings(s);
    internal void RetryShortcuts()
    {
        if (smoke || disposed) return;
        unavailableShortcuts = hotkeys.RegisterAvailable(Bindings(Settings));
        Report(L.T(unavailableShortcuts.Count == 0
            ? "All enabled shortcuts are ready."
            : "A shortcut is unavailable. Open Shortcuts to choose another binding."),
            unavailableShortcuts.Count == 0 ? NotificationKind.Info : NotificationKind.Warning);
        SettingsChanged?.Invoke();
    }
    private void HandleHotkey(string action)
    {
        if (IsBusy || main?.HasModal == true || setupWindow is { FirstRun: true, IsVisible: true }) return;
        switch (action) { case "Translate": _ = TranslateSelectionAsync(); break; case "ScreenText": _ = CaptureAsync(textOnly: true); break; case "QuickWheel": OpenQuickWheel(true); break; case "Teleprompter": ToggleTeleprompter(); break; case "PinWindow": ToggleWindowPin(); break; case "Eyedropper": _ = PickScreenColorAsync(); break; case "Draw": ToggleDraw(); break; case "Capture": _ = CaptureAsync(); break; case "HidePalette": TogglePalette(); break; case "Laser": TogglePresentation("Laser"); break; case "Spotlight": TogglePresentation("Spotlight"); break; case "Freeze": _ = FreezeAsync(); break; default: HandleFeatureHotkey(action); break; }
    }
    public bool UpdateSettings(Action<AppSettings> update)
    {
        var candidate = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(Settings))!; update(candidate);
        return ReplaceSettings(candidate);
    }
    private bool ReplaceSettings(AppSettings candidate)
    {
        if (candidate.NewYearTheme && !Settings.NewYearTheme && !candidate.WinterEffectsIntroduced &&
            NewYear.InSeason(DateTime.Now)) candidate.WinterEffectsPending = true;
        try
        {
            if (!candidate.FloatingNotesEnabled && floatingNotes != null && !floatingNotes.TryFlush()) return false;
            foreach (var (key, enabled) in new[] { ("Images", candidate.ImageToolsEnabled), ("Video", candidate.VideoEditorEnabled) })
                if (!enabled && utilityWindows.TryGetValue(key, out var editor) && !SaveBeforeDisableDialog.Prepare(editor)) return false;
            if (!DrawingBindings.Validate(candidate.DrawingShortcuts, out var drawingError)) { Report(drawingError!, NotificationKind.Warning); return false; }
            foreach (var binding in Bindings(candidate).Values)
                if (DrawingBindings.TryParse(binding, out var key, out var modifiers, out _) && DrawingBindings.Find(candidate.DrawingShortcuts, key, modifiers) is { } action)
                { Report(L.F($"Shortcut conflict: {binding} is already used by drawing action {action}."), NotificationKind.Warning); return false; }
            // Validate the requested binding before load-time repair can clear a conflict.
            if (!FeatureShortcutCatalog.TryValidate(candidate, out var requestedShortcutError)) { Report(requestedShortcutError!, NotificationKind.Warning); return false; }
            SettingsStore.Validate(candidate);
            if (!FeatureShortcutCatalog.TryValidate(candidate, out var shortcutError)) { Report(shortcutError!, NotificationKind.Warning); return false; }
            var oldBindings = Bindings(Settings); var newBindings = Bindings(candidate);
            bool bindingsChanged = oldBindings.Count != newBindings.Count || oldBindings.Any(pair => !newBindings.TryGetValue(pair.Key, out var value) || value != pair.Value);
            var previousFailures = unavailableShortcuts;
            IReadOnlyDictionary<string, string>? nextFailures = null;
            if (!smoke && bindingsChanged)
            {
                if (previousFailures.Count == 0)
                {
                    if (!hotkeys.TryReplace(newBindings, out string? error)) { Report(error ?? L.T("Shortcut conflict. Previous bindings kept.")); return false; }
                    nextFailures = new Dictionary<string, string>();
                }
                else
                {
                    nextFailures = hotkeys.RegisterAvailable(newBindings);
                    string? newlyFailed = nextFailures.Keys.FirstOrDefault(action =>
                        !previousFailures.ContainsKey(action) ||
                        !oldBindings.TryGetValue(action, out string? previous) ||
                        !newBindings.TryGetValue(action, out string? current) || previous != current);
                    if (newlyFailed is not null)
                    {
                        unavailableShortcuts = hotkeys.RegisterAvailable(oldBindings);
                        Report(L.F($"{newBindings[newlyFailed]}: shortcut is unavailable. {nextFailures[newlyFailed]} Your previous shortcuts are unchanged."), NotificationKind.Warning);
                        return false;
                    }
                }
            }
            try
            {
                if (!smoke && candidate.StartAtLogin != Settings.StartAtLogin) StartupService.SetEnabled(candidate.StartAtLogin);
                if (!candidate.WindowPinEnabled && Settings.WindowPinEnabled) windowPins.RestoreAll();
                store.Save(candidate);
            }
            catch
            {
                if (!smoke && bindingsChanged)
                {
                    if (previousFailures.Count == 0) hotkeys.TryReplace(oldBindings, out _);
                    else unavailableShortcuts = hotkeys.RegisterAvailable(oldBindings);
                }
                if (!smoke && candidate.StartAtLogin != Settings.StartAtLogin) StartupService.SetEnabled(Settings.StartAtLogin);
                throw;
            }
            if (nextFailures is not null) unavailableShortcuts = nextFailures;
            bool textFeatureDisabled = (Settings.TranslationEnabled && !candidate.TranslationEnabled) || (Settings.ScreenTextEnabled && !candidate.ScreenTextEnabled);
            bool monitorChanged = candidate.MonitorMode != Settings.MonitorMode;
            bool themeChanged = candidate.Theme != Settings.Theme || candidate.NewYearTheme != Settings.NewYearTheme ||
                candidate.Transparency != Settings.Transparency || candidate.ThemePreset != Settings.ThemePreset || candidate.PrimaryColor != Settings.PrimaryColor || candidate.BackgroundColor != Settings.BackgroundColor || candidate.UseCustomBackground != Settings.UseCustomBackground || candidate.Animations != Settings.Animations;
            bool cornersChanged = candidate.CornerStyle != Settings.CornerStyle;
            bool deskPaletteChanged = candidate.CaptureDeskPalette != Settings.CaptureDeskPalette;
            bool exclusionChanged = candidate.HideControlsFromCapture != Settings.HideControlsFromCapture || candidate.HideMainWindowFromCapture != Settings.HideMainWindowFromCapture || !candidate.VisibleCaptureFeatures.SequenceEqual(Settings.VisibleCaptureFeatures) || !candidate.HiddenCaptureTools.SequenceEqual(Settings.HiddenCaptureTools) || !candidate.CaptureVisibilityOverrides.OrderBy(p => p.Key).SequenceEqual(Settings.CaptureVisibilityOverrides.OrderBy(p => p.Key));
            bool presentationChanged = candidate.LaserColor != Settings.LaserColor || candidate.LaserSize != Settings.LaserSize || candidate.LaserFadeSeconds != Settings.LaserFadeSeconds || candidate.SpotlightRadius != Settings.SpotlightRadius || candidate.SpotlightDim != Settings.SpotlightDim || candidate.LaserMonitorMode != Settings.LaserMonitorMode || candidate.SpotlightMonitorMode != Settings.SpotlightMonitorMode;
            Settings = candidate;
            if (cornersChanged)
                foreach (Window window in Application.Current.Windows)
                {
                    if (window is MainWindow or SetupWindow) ContourBorder.SetProfile(window, Settings.CornerStyle);
                    if (window is MainWindow or SetupWindow { FirstRun: true })
                    {
                        RoundedWindowRegion.SetProfile(window, Settings.CornerStyle);
                        // Only the Windows profile can use the native acrylic mask.
                        // A simultaneous theme update reapplies the backdrop below.
                        if (!themeChanged && !deskPaletteChanged && new System.Windows.Interop.WindowInteropHelper(window).Handle != IntPtr.Zero)
                            NativeWindowService.ApplyBackdrop(window, Dark, Settings.Transparency);
                    }
                }
            if (!Settings.QuickWheelEnabled) quickWheel?.Close();
            if (!Settings.EyedropperEnabled && pickingColor) captureCancellation?.Cancel();
            if (!Settings.TeleprompterEnabled && utilityWindows.Remove("Teleprompter", out var prompter)) prompter.Close();
            if (!Settings.QrCodesEnabled && utilityWindows.TryGetValue("QR", out var qr)) qr.Close();
            if (!Settings.CaptureEnabled && utilityWindows.TryGetValue("StepGuide", out var guide)) guide.Close();
            if (!Settings.ScreenRecorderEnabled && utilityWindows.TryGetValue("Recorder", out var recorderWindow)) recorderWindow.Close();
            if (!Settings.VideoEditorEnabled && utilityWindows.TryGetValue("Video", out var videoTool)) videoTool.Close();
            if (!Settings.ImageToolsEnabled && utilityWindows.TryGetValue("Images", out var imageTool)) imageTool.Close();
            if (!Settings.FileShelfEnabled) { fileShelf?.Shutdown(); fileShelf = null; }
            else if (fileShelf != null) fileShelf.Topmost = Settings.FileShelfTopmost;
            if (!Settings.FloatingNotesEnabled) { floatingNotes?.Dispose(); floatingNotes = null; }
            else if (floatingNotes != null) floatingNotes.DefaultTopmost = Settings.NotesTopmost;
            if (!Settings.AudioControlsEnabled) audioControls?.Close();
            Motion.AppEnabled = Settings.Animations;
            Motion.Style = Settings.AnimationStyle;
            ApplyHudSettings(); if (themeChanged || deskPaletteChanged) ApplyTheme();
            if (exclusionChanged) { Palette?.ApplyExclusion(); foreach (Window window in Application.Current.Windows) AppCapturePrivacy.Apply(window, Settings); }
            if (!Settings.DrawingEnabled || monitorChanged) RemoveOverlay();
            if (monitorChanged) StopPresentation();
            if ((!Settings.CaptureEnabled && !scanningText) || (!Settings.ScreenTextEnabled && scanningText)) { captureCancellation?.Cancel(); selector?.Close(); }
            if (textFeatureDisabled && utilityWindows.TryGetValue("Text", out var textTool)) textTool.Close();
            if ((!Settings.LaserEnabled && presentationMode == "Laser") || (!Settings.SpotlightEnabled && presentationMode == "Spotlight")) StopPresentation();
            else if (presentationChanged && presentation != null && presentationMode != null)
            {
                string mode = presentationMode; StopPresentation(); TogglePresentation(mode);
            }
            if (!Settings.FreezeEnabled && frozenFrame != null) { frozenFrame = null; overlay?.SetFrozen(null); }
            LocalOcr.ApplySettings(Settings); ModelPacks.ApplySettings(Settings); AiRuntime.PreferredDevice = Settings.AiDevice;
            SettingsChanged?.Invoke();
            if (Palette != null) Palette.Refresh(); return true;
        }
        catch (Exception ex) { Report(L.T("Settings could not be saved: ") + ex.Message); return false; }
    }
    private void ApplyHudSettings()
    {
        Hud.ShortcutDisplaySeconds = Settings.ShortcutDisplaySeconds; Hud.ShortcutAnimations = Settings.ShortcutAnimations;
        Hud.ClickColor = Settings.ClickColor; Hud.ClickSize = Settings.ClickSize; Hud.ClickDurationMilliseconds = Settings.ClickDurationMilliseconds;
        Hud.CountdownMinutes = Settings.CountdownMinutes; Hud.RulerLength = Settings.RulerLength;
        Hud.BlackoutSharingOnly = Settings.BlackoutSharingOnly;
        Hud.ApplyAvailability();
    }
    public void RecordShortcut(string current, Action<AppSettings, string> set, bool drawing = false)
    {
        bool wasBusy = IsBusy; IsBusy = true;
        escape.SetEnabled(false);
        hotkeys.DispatchSuspended = true;
        try
        {
            var dialog = new ShortcutRecorderWindow(current, value =>
            {
                if (drawing)
                {
                    var candidate = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(Settings))!;
                    set(candidate, value);
                    if (!DrawingBindings.Validate(candidate.DrawingShortcuts, out var validationError)) { Report(validationError!, NotificationKind.Warning); return false; }
                }
                bool saved = UpdateSettings(s => set(s, value));
                return saved;
            }, () => Status, drawing, value =>
            {
                var candidate = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(Settings))!;
                set(candidate, value);
                if (!FeatureShortcutCatalog.TryValidate(candidate, out var catalogError)) return catalogError;
                if (!DrawingBindings.Validate(candidate.DrawingShortcuts, out var error)) return error;
                foreach (var binding in Bindings(candidate).Values)
                    if (DrawingBindings.TryParse(binding, out var key, out var modifiers, out _) && DrawingBindings.Find(candidate.DrawingShortcuts, key, modifiers) is { } action)
                        return L.F($"Shortcut conflict: {binding} is already used by drawing action {action}.");
                // An existing unavailable binding must not prevent changing a different one.
                // ReplaceSettings checks newly requested bindings when the user saves.
                return smoke || unavailableShortcuts.Count > 0 || hotkeys.TryValidate(Bindings(candidate), out error) ? null : error;
            }) { Owner = main };
            dialog.SourceInitialized += (_, _) => NativeWindowService.TryExcludeFromCapture(dialog, Settings.HideControlsFromCapture, out _);
            if (setupWindow is { FirstRun: true, IsVisible: true } firstRun)
            {
                dialog.Owner = firstRun;
                dialog.ShowDialog();
                return;
            }
            if (main == null) OpenMain();
            dialog.Embedded = true;
            main!.ShowEmbeddedDialog(dialog, wait: true);
        }
        finally
        {
            if (!smoke)
            {
                if (unavailableShortcuts.Count > 0) unavailableShortcuts = hotkeys.RegisterAvailable(Bindings(Settings));
                else if (!hotkeys.TryReplace(Bindings(Settings), out var error))
                {
                    unavailableShortcuts = hotkeys.RegisterAvailable(Bindings(Settings));
                    Report(error ?? L.T("Could not restore shortcuts."));
                }
            }
            hotkeys.DispatchSuspended = false;
            IsBusy = wasBusy; UpdateEscape();
        }
    }
    public void OpenMain()
    {
        if (ShowActiveFirstRunSetup()) return;
        if (State == OverlayState.Draw) Interact(false);
        NativeWindowService.ShowForeground(EnsureMainWindow());
        if (!smoke)
            Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, OpenStartupWelcome);
    }
    private MainWindow EnsureMainWindow()
    {
        if (main == null) { main = new MainWindow(this); main.Closed += (_, _) => main = null; main.IsVisibleChanged += (_, e) => { if (e.NewValue is false) MemoryTrimmer.Request(); }; }
        return main;
    }
    internal void RestoreDesktopEffects()
    {
        if (Settings.DesktopSnow || Settings.DesktopWinterCountdown)
            EnsureMainWindow().RestoreWinterOptions();
    }
    public void RecordDrawingShortcut(string action) => RecordShortcut(Settings.DrawingShortcuts[action], (s, value) => s.DrawingShortcuts[action] = value, true);
    internal void ShowFirstTrayHint()
    {
        if (disposed || Settings.TrayHintShown) return;
        if (tray != null)
        {
            tray.BalloonTipTitle = L.T("DesktopTools is still open");
            tray.BalloonTipText = L.T("DesktopTools is in the system tray. Click this notification or the tray icon to open it again.");
            tray.BalloonTipIcon = Forms.ToolTipIcon.Info;
            try { tray.ShowBalloonTip(8000); }
            catch (InvalidOperationException) { return; }
        }
        UpdateSettings(s => s.TrayHintShown = true);
    }
    public void Report(string message) => Report(message, ClassifyNotification(message));
    internal static NotificationKind ClassifyNotification(string message)
    {
        string text = L.EnglishHint(message).ToLowerInvariant();
        if (new[] { "failed", "could not", "cannot", "error", "access denied" }.Any(text.Contains)) return NotificationKind.Error;
        if (new[] { "warning:", "conflict", "unavailable", "busy", "recovered", "already exists", "capture a screenshot first" }.Any(text.Contains)) return NotificationKind.Warning;
        return NotificationKind.Info;
    }
    private List<(string Message, NotificationKind Kind)>? startupNotices = [];

    private void ReleaseStartupNotices()
    {
        var pending = startupNotices;
        startupNotices = null;
        if (pending is not { Count: > 0 }) return;
        Report(string.Join("\n", pending.Select(item => item.Message).Distinct()), pending.Max(item => item.Kind));
    }

    public void Report(string message, NotificationKind kind, double? seconds = null)
    {
        Status = message; StatusChanged?.Invoke(message);
        if (smoke || string.IsNullOrWhiteSpace(message) || message == L.T("Screenshot copied to clipboard.")) return;
        if (startupNotices != null)
        {
            if (startupNotices.Count < 16) startupNotices.Add((message, kind));
            return;
        }
        // Embedded feedback shares the main window's capture policy. Keep file
        // paths and arbitrary tool output in the separate notification window.
        if (seconds == null && kind == NotificationKind.Info && IsWorkspaceFeedback(message) &&
            TryWorkspaceFeedback(message)) return;
        if (seconds == null && statusNotice is NotificationWindow current &&
            current.TryRepeat(message, kind, Settings.NotificationSeconds)) return;
        statusNotice?.Close();
        main?.DismissFeedback();
        var notice = new NotificationWindow(message, kind, main, Settings.MessageNotificationStyle, seconds: seconds ?? Settings.NotificationSeconds);
        notice.Closed += (_, _) => { if (statusNotice == notice) statusNotice = null; };
        statusNotice = notice; notice.Show();
    }
    internal static bool IsWorkspaceFeedback(string message) => L.Source(message) is
        "Notification preview" or "Text copied." or "Image copied to the clipboard." or "Color copied."
        or "PNG saved." or "Pinned screenshots unlocked." or "Window pinned above other windows." or "Window unpinned."
        or "Report copied. Your user name, computer name, paths, e-mail and IP addresses were replaced.";

    private bool TryWorkspaceFeedback(string message)
    {
        if (IsBusy || main is not { IsActive: true, IsVisible: true, HasModal: false, WindowState: not WindowState.Minimized })
            return false;
        main.ShowFeedback(message, Settings.NotificationSeconds);
        return true;
    }

    public void DuplicateSelected() => overlay?.DuplicateSelected();
    public void SetTool(string tool) { overlay?.CommitText(); Tool = tool; Palette?.Refresh(); }
    public void PickColor() => PickColorValue(false);
    public void PickLaserColor() => PickColorValue(true);
    private void PickColorValue(bool laser)
    {
        var dialog = new ColorPickerWindow(laser ? Settings.LaserColor : Settings.Color, value => UpdateSettings(s => { if (laser) s.LaserColor = value; else s.Color = value; })) { Owner = Palette?.IsVisible == true ? Palette : main, Tag = "Drawing palette" };
        ShowControlDialog(dialog);
    }
    public void ShowControlDialog(Window window)
    {
        bool wasBusy = IsBusy; IsBusy = true; controlDialog = window;
        if (Palette?.IsVisible == true) { window.Owner ??= Palette; window.Topmost = true; }
        UpdateEscape();
        PrepareControlSurface(window);
        window.Loaded += (_, _) => { if (window.Content is FrameworkElement content) Motion.Reveal(content); };
        window.SourceInitialized += (_, _) => { NativeWindowService.TryExcludeFromCapture(window, Settings.HideControlsFromCapture, out _); NativeWindowService.ApplyBackdrop(window, Dark, Settings.Transparency); };
        window.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { window.Close(); e.Handled = true; } };
        try { window.ShowDialog(); } finally { controlDialog = null; IsBusy = wasBusy; if (State == OverlayState.Draw) { overlay?.Activate(); Palette?.Show(); } UpdateEscape(); }
    }
    private void EnsureOverlay(MonitorInfo? selectedMonitor = null)
    {
        var monitor = selectedMonitor ?? MonitorService.GetCurrent(Settings.MonitorMode == "Primary");
        if (SameMonitor(overlay?.Monitor, monitor)) return;
        if (overlay != null) RemoveOverlay();
        overlay = new OverlayWindow(this, monitor); overlay.Show(); Palette = new PaletteWindow(this, monitor) { Owner = overlay };
        overlay.IsVisibleChanged += (_, _) => UpdateEscape();
    }
    // Geometry and scale are part of session identity, not just the display device name.
    internal static bool SameMonitor(MonitorInfo? session, MonitorInfo target) => session == target;
    public void ToggleDraw()
    {
        if (!Settings.DrawingEnabled || IsBusy) return;
        try
        {
            var monitor = MonitorService.GetCurrent(Settings.MonitorMode == "Primary");
            if (State == OverlayState.Draw && SameMonitor(overlay?.Monitor, monitor)) { Interact(); return; }
            if (State != OverlayState.Draw) previousForeground = NativeWindowService.GetForegroundWindowHandle();
            StopPresentation();
            EnsureOverlay(monitor); machine.ToggleDraw(); overlay!.Show(); overlay.Mode(true); ShowPalette(); Palette!.Refresh(); UpdateEscape();
        }
        catch (Exception ex) { RemoveOverlay(); Report(L.T("Could not start drawing: ") + ex.Message); }
    }
    public void Interact(bool restoreFocus = true)
    {
        if (State != OverlayState.Draw) return;
        overlay?.CommitText(); overlay?.CancelPending(); machine.ToggleDraw(); Palette?.Hide(); overlay?.Mode(false); if (restoreFocus) NativeWindowService.RestoreForeground(previousForeground); UpdateEscape();
    }
    public void CheckDrawingFocus() => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        if (State != OverlayState.Draw || overlay?.IsActive == true || Palette?.IsActive == true || IsBusy) return;
        if (overlay != null && !SameMonitor(overlay.Monitor, MonitorService.GetCurrent())) return;
        Interact(false);
    });
    public void HideAnnotations() => HideAnnotations(animateControls: false);
    internal void HideAnnotations(bool animateControls)
    {
        frozenFrame = null; overlay?.SetFrozen(null);
        bool ownedFocus = State == OverlayState.Draw && (overlay?.IsActive == true || Palette?.IsActive == true);
        selector?.Close(); overlay?.CancelPending(); machine.Hide();
        if (Palette is { } palette && animateControls) DesktopTools.Presentation.WindowDismissal.Hide(palette, () => Motion.Enabled);
        else Palette?.Hide();
        overlay?.Hide(); if (ownedFocus) NativeWindowService.RestoreForeground(previousForeground); UpdateEscape();
    }
    internal void CancelActiveTool()
    {
        if (quickWheel != null) { quickWheel.Close(); return; }
        if (controlDialog != null) { controlDialog.Close(); return; }
        if (Hud.IsBlackoutVisible) { Hud.ToggleBlackout(); return; }
        if (selector?.DismissTimer() == true) return;
        if (captureCancellation != null) { captureCancellation.Cancel(); selector?.Close(); return; }
        if (selector != null) { selector.Close(); return; }
        if (overlay?.HasPending == true) { overlay.CancelPending(); return; }
        StopPresentation(); HideAnnotations(animateControls: true);
    }
    internal void RefreshModalInput() => UpdateEscape();
    private void UpdateEscape()
    {
        if (!smoke && !disposed) escape.SetEnabled(main?.HasModal != true && (quickWheel != null || controlDialog != null || IsBusy || presentation != null || Hud.IsBlackoutVisible || State is OverlayState.Draw or OverlayState.Interact));
    }
    public void ChooseMonitor()
    {
        var monitors = MonitorService.GetAll(); var panel = new StackPanel();
        var choice = new ComboBox { ItemsSource = monitors, DisplayMemberPath = "Id", SelectedItem = monitors.FirstOrDefault(m => m.Id == overlay?.Monitor.Id) ?? monitors.First(), MinWidth = 260 };
        panel.Children.Add(Ui.Row(L.T("Drawing monitor"), L.T("Switching starts a fresh annotation session."), choice));
        var dialog = new Window { Title = L.T("Choose monitor"), Content = Ui.Card(panel), SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize, Owner = Palette, WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false };
        MonitorInfo? selected = null; panel.Children.Add(Ui.Button(L.T("Start new session"), () => { selected = choice.SelectedItem as MonitorInfo; dialog.Close(); }, true)); ShowControlDialog(dialog);
        if (selected == null) return; RemoveOverlay(); EnsureOverlay(selected); machine.ToggleDraw(); overlay!.Mode(true); ShowPalette(); Palette!.Refresh();
    }
    private void RemoveOverlay()
    {
        selector?.Close(); Palette?.Close(); Palette = null; overlay?.Close(); overlay = null; frozenFrame = null; machine.Disable(); Document.Reset();
    }
    private void ShowPalette()
    {
        if (Palette is not { } palette) return;
        DesktopTools.Presentation.WindowDismissal.Cancel(palette); palette.Show();
    }
    public void TogglePalette()
    {
        if (State != OverlayState.Draw || Palette == null) return;
        if (Palette.IsVisible && !DesktopTools.Presentation.WindowDismissal.IsDismissing(Palette))
        { overlay?.Activate(); DesktopTools.Presentation.WindowDismissal.Hide(Palette, () => Motion.Enabled); }
        else ShowPalette();
    }
    public void ForwardKey(object sender, System.Windows.Input.KeyEventArgs e) => overlay?.KeyPressed(sender, e);
    public async Task CaptureAsync(bool repeat = false, bool textOnly = false, TextToolsWindow? textWorkspace = null)
    {
        if (IsBusy || (textOnly ? !Settings.ScreenTextEnabled : !Settings.CaptureEnabled)) return;
        captureNotice?.Close();
        BitmapSource? textImage = null, qrImage = null; bool translateCapture = false;
        bool autoReviewOpened = false; scanningText = textOnly; if (textOnly) textRequestVersion++;
        nint captureForeground = State == OverlayState.Draw ? previousForeground : NativeWindowService.GetForegroundWindowHandle();
        IsBusy = true; using var cancellation = new CancellationTokenSource(); captureCancellation = cancellation;
        overlay?.CommitText(); overlay?.CancelPending(); StopPresentation(); machine.BeginCapture(); Palette?.Hide(); UpdateEscape();
        try
        {
            var monitor = Settings.CaptureMonitorMode == "All" ? MonitorService.GetVirtualDesktop() : MonitorService.GetCurrent(Settings.MonitorMode == "Primary");
            bool sameSession = SameMonitor(overlay?.Monitor, monitor);
            BitmapSource? matchingFrozenFrame = !textOnly && sameSession ? frozenFrame : null;
            bool smartCapture = Settings.SmartRegionCaptureEnabled && !textOnly && matchingFrozenFrame == null;
            BitmapSource? selectionFrame = null;
            IReadOnlyList<SmartRegionWindow>? selectionWindows = null;
            if (!repeat && !textOnly && Settings.FreezeRegionBeforeSelection)
            {
                selectionFrame = matchingFrozenFrame;
                if (selectionFrame == null)
                {
                    using (new HiddenWindowsScope())
                    {
                        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
                        await Task.Delay(45, cancellation.Token);
                        NativeWindowService.SynchronizeDesktop();
                        cancellation.Token.ThrowIfCancellationRequested();
                        if (smartCapture) selectionWindows = SmartRegionDetector.SnapshotWindows(monitor.Bounds);
                        selectionFrame = CaptureService.Capture(monitor);
                    }
                }
            }
            Rect? rect;
            var action = RegionAction.Screenshot;
            int delay = textOnly ? 0 : Settings.CaptureDelaySeconds;
            var selectionDisplays = MonitorService.GetAll();
            if (repeat)
            {
                if (lastRegion is not { } previous || !SameMonitor(previous.Monitor, monitor)) { Report(L.T("Select a new region first. The capture display or layout has changed.")); return; }
                rect = previous.Region;
            }
            else
            {
                selector = new SelectionWindow(monitor, textOnly, selectionFrame, smartCapture, selectionWindows);
                if (!textOnly) selector.EnableActions(Settings);
                var selection = selector;
                selection.Show(); selection.Activate(); rect = await selection.Result; selector = null;
                action = selection.ActionMode;
                delay = selection.DelaySeconds;
            }
            if (rect == null) return;
            NotificationWindow? countdown = null;
            for (int seconds = delay; seconds > 0; seconds--)
            {
                var message = L.F($"Capturing in {seconds}… Press Esc to cancel.");
                if (seconds == delay)
                {
                    Report(message, NotificationKind.Info, delay + 2);
                    countdown = statusNotice as NotificationWindow;
                }
                else
                {
                    Status = message;
                    StatusChanged?.Invoke(message);
                }
                if (countdown is { IsVisible: true } && ReferenceEquals(statusNotice, countdown))
                    countdown.UpdateMessage(message, (delay - seconds + 1d) / delay);
                await Task.Delay(1000, cancellation.Token);
            }
            cancellation.Token.ThrowIfCancellationRequested();
            if (delay > 0)
            {
                if (ReferenceEquals(statusNotice, countdown)) countdown?.Close();
                if (!selectionDisplays.SequenceEqual(MonitorService.GetAll()))
                {
                    Report(L.T("Select a new region first. The capture display or layout has changed."));
                    return;
                }
                selectionFrame = matchingFrozenFrame = null;
            }
            BitmapSource desktop;
            if (selectionFrame != null) desktop = selectionFrame;
            else using (new HiddenWindowsScope()) { await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render); await Task.Delay(45, cancellation.Token); NativeWindowService.SynchronizeDesktop(); desktop = matchingFrozenFrame ?? CaptureService.Capture(monitor); }
            if (disposed) return;
            var r = rect.Value;
            var pixels = RegionPixelBounds(r, monitor, desktop.PixelWidth, desktop.PixelHeight);
            int x = pixels.X, y = pixels.Y, right = pixels.X + pixels.Width, bottom = pixels.Y + pixels.Height;
            if (textOnly || action != RegionAction.Screenshot)
            {
                var crop = new CroppedBitmap(desktop, pixels); crop.Freeze();
                if (action == RegionAction.Qr) qrImage = crop;
                else { textImage = crop; translateCapture = action == RegionAction.Translate; }
                return;
            }
            var inkMonitor = overlay?.Monitor;
            bool includeInk = Settings.IncludeAnnotations && machine.CaptureHasVisibleInk &&
                inkMonitor != null && (sameSession || monitor.Id == "VirtualDesktop");
            var offset = inkMonitor == null ? new Vector() : inkMonitor.Bounds.TopLeft - monitor.Bounds.TopLeft;
            var capturedImage = CaptureComposition.Composite(desktop, includeInk ? Document.Items : [], inkMonitor?.ScaleX ?? 1, inkMonitor?.ScaleY ?? 1, offset, new Int32Rect(x, y, right - x, bottom - y));
            lastRegion = (monitor, r); autoReviewOpened = Settings.AutoRedact.Enabled;
            pendingCaptureWindow = DescribeCapturedWindow(monitor, pixels, desktop.PixelWidth, desktop.PixelHeight);
            statusNotice?.Close();
            await HandleCapturedImageAsync(capturedImage);
        }
        catch (OperationCanceledException) { statusNotice?.Close(); Report(L.T("Capture cancelled.")); }
        catch (Exception ex) { Report(L.T("Capture failed: ") + ex.Message); }
        finally
        {
            selector?.Close(); selector = null; captureCancellation = null; pendingCaptureWindow = null; machine.EndCapture(); IsBusy = false; UpdateEscape();
            if (overlay != null) { if (State == OverlayState.Hidden) overlay.Hide(); else { overlay.Show(); overlay.Mode(State == OverlayState.Draw); } }
            if (State == OverlayState.Draw) Palette?.Show();
            else if (!disposed && !autoReviewOpened) NativeWindowService.RestoreForeground(captureForeground);
            scanningText = false;
            if (!disposed && !cancellation.IsCancellationRequested && qrImage != null)
                await QrResultsWindow.ReadAsync(qrImage, Report);
            if (!disposed && !cancellation.IsCancellationRequested && textImage != null && Settings.ScreenTextEnabled)
            {
                var shown = textImage;
                if (translateCapture && OpenTextTools() is { } tools) await tools.RecognizeAndTranslateAsync(shown);
                else if (textWorkspace != null) await textWorkspace.RecognizeScreenAsync(shown);
                else
                {
                    if (utilityWindows.TryGetValue("ScreenText", out var previous)) previous.Close();
                    OpenWorkspace("ScreenText", "Extract text", () => new ScreenTextWindow(shown, Report,
                        Settings.TranslationEnabled ? OpenTextToolsForTranslation : null,
                        Settings.TranslationEnabled ? TranslateEditorLayout : null));
                }
            }
        }
    }
    internal static Int32Rect RegionPixelBounds(Rect region, MonitorInfo monitor, int pixelWidth, int pixelHeight)
    {
        // A physical-pixel border may pass through WPF host DIPs and monitor DIPs.
        // Remove only floating-point noise near whole pixels before floor/ceiling.
        static double ExactEdge(double value)
        {
            double whole = Math.Round(value);
            return Math.Abs(value - whole) <= 1e-7 ? whole : value;
        }
        int x = Math.Clamp((int)Math.Floor(ExactEdge(region.X * monitor.ScaleX)), 0, pixelWidth - 1);
        int y = Math.Clamp((int)Math.Floor(ExactEdge(region.Y * monitor.ScaleY)), 0, pixelHeight - 1);
        int right = Math.Clamp((int)Math.Ceiling(ExactEdge(region.Right * monitor.ScaleX)), x + 1, pixelWidth);
        int bottom = Math.Clamp((int)Math.Ceiling(ExactEdge(region.Bottom * monitor.ScaleY)), y + 1, pixelHeight);
        return new Int32Rect(x, y, right - x, bottom - y);
    }
    internal void OpenRecentCapture(CaptureHistoryEntry entry) => EditScreenshot(() => entry.Image, entry.Id);
    public async Task CopyAsync(BitmapSource image)
    {
        // Automatic captures already have an actionable preview. A user clicking
        // Copy in a workspace instead needs a short confirmation in that window.
        if (await TryCopyAsync(image) && !disposed)
            TryWorkspaceFeedback(L.T("Screenshot copied to clipboard."));
    }
    internal async Task<bool> TryCopyAsync(BitmapSource image, CancellationToken cancellationToken = default,
        Action<DataObject>? writeClipboard = null)
    {
        if (writeClipboard == null)
        {
            // Own writer: waits for a busy clipboard instead of failing after a second, and names the program in the way.
            ClipboardResult result;
            try { result = await ClipboardService.SetImageAsync(image, 4000, cancellationToken); }
            catch (OperationCanceledException) { return false; }
            if (result.Success) { Report(L.T("Screenshot copied to clipboard.")); return true; }
            Report(L.T("Clipboard is busy. Your screenshot is retained; use Save PNG. ") + result.Error);
            return false;
        }
        Exception? last = null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (cancellationToken.IsCancellationRequested) return false;
            try
            {
                var data = new DataObject(); data.SetImage(image);
                using var stream = new MemoryStream(); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); encoder.Save(stream); stream.Position = 0;
                data.SetData("PNG", stream);
                writeClipboard(data);
                Report(L.T("Screenshot copied to clipboard.")); return true;
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                last = ex;
                try { await Task.Delay(80, cancellationToken); }
                catch (OperationCanceledException) { return false; }
            }
        }
        Report(L.T("Clipboard is busy. Your screenshot is retained; use Save PNG. ") + last?.Message);
        return false;
    }
    public void SaveLast() => SaveLast((dialog, owner) => dialog.ShowDialog(owner));
    internal void SaveLast(Func<SaveFileDialog, Window, bool?> showDialog)
    {
        var image = LastCapture;
        if (image == null) { Report(L.T("Capture a screenshot first.")); return; }
        TrySaveImage(image, EnsureMainWindow(), showDialog, window: WindowFor(image));
    }
    internal bool TrySaveImage(BitmapSource image, Window owner, Func<SaveFileDialog, Window, bool?> showDialog,
        CancellationToken cancellationToken = default, WindowDescription? window = null)
    {
        if (cancellationToken.IsCancellationRequested) return false;
        bool wasBusy = IsBusy; IsBusy = true;
        var dialog = new SaveFileDialog { Filter = L.T("PNG image|*.png"), FileName = SuggestedSaveName(image, window, DateTime.Now), DefaultExt = ".png", InitialDirectory = Directory.Exists(Settings.SaveDirectory) ? Settings.SaveDirectory : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
        try
        {
            // A notification can expire inside the native dialog's nested message loop.
            // Explicitly own it with the persistent main window, even when hidden in the tray.
            _ = new System.Windows.Interop.WindowInteropHelper(owner).EnsureHandle();
            if (showDialog(dialog, owner) != true || cancellationToken.IsCancellationRequested) return false;
            ImageOutput.WritePng(dialog.FileName, image, overwrite: true);
            UpdateSettings(s => s.SaveDirectory = Path.GetDirectoryName(dialog.FileName)!); Report(L.T("Saved ") + Path.GetFileName(dialog.FileName));
            return true;
        }
        catch (Exception ex) { Report(L.T("Could not save PNG: ") + ex.Message); return false; }
        finally { IsBusy = wasBusy; if (!IsBusy && State == OverlayState.Draw) overlay?.Activate(); }
    }
    private void ShowCaptureNotice(string? title = null, string? savedPath = null)
    {
        captureNotice?.Close();
        var image = LastCapture;
        var menu = new ContextMenu();
        NotificationWindow? notice = null;
        void Edit() { if (image != null) EditScreenshot(() => image, null, image); }
        void Pin() => PinImage(image);
        string? EnsureSaved()
        {
            if (ExistingCapturePath(savedPath) is { } path) return path;
            if (image == null) return null;
            string? selected = null;
            if (!TrySaveImage(image, EnsureMainWindow(), (dialog, owner) =>
                {
                    if (dialog.ShowDialog(owner) != true) return false;
                    selected = dialog.FileName;
                    return true;
                }, window: WindowFor(image))) return null;
            savedPath = ExistingCapturePath(selected);
            if (savedPath != null && notice?.IsVisible == true)
                notice.UpdateMessage(title ?? L.T("Screenshot ready"), actions: NotificationSurface.ScreenshotActions(Edit, FileAction, Pin, true));
            return savedPath;
        }
        void Add(string label, string icon, Func<Task> run)
        {
            var item = new MenuItem { Header = label, Icon = Ui.Icon(icon, 15) };
            item.Click += async (_, _) =>
            {
                if (notice == null || notice.HoldOpen) return;
                notice.HoldOpen = true;
                try { await run(); }
                catch (Exception ex) { Report(label + " · " + ex.Message, NotificationKind.Warning); }
                finally { notice.HoldOpen = false; }
            };
            menu.Items.Add(item);
        }
        if (image != null)
        {
            Add(L.T("Copy image"), "Image", () => CopyAsync(image));
            Add(L.T("Copy original PNG path"), "Copy", async () =>
            {
                if (EnsureSaved() is not { } path) return;
                var result = await ClipboardService.SetTextAsync(path);
                Report(result.Success ? L.T("Text copied.") : L.T("Could not copy text: ") + result.Error);
            });
            menu.Items.Add(new Separator());
            menu.Items.Add(CaptureShareMenu.Create(image, EnsureSaved, () => CopyAsync(image), error => Report(error, NotificationKind.Warning)));
        }
        void FileAction()
        {
            if (savedPath != null) RevealInFolder(savedPath);
            else EnsureSaved();
        }
        notice = new NotificationWindow(title ?? L.T("Screenshot ready"), NotificationKind.Info, main,
            Settings.ScreenshotNotificationStyle, image,
            NotificationSurface.ScreenshotActions(Edit, FileAction, Pin, savedPath != null), Settings.NotificationSeconds,
            overflow: image == null ? null : menu);
        captureNotice = notice;
        notice.Closed += (_, _) => { if (captureNotice == notice) captureNotice = null; };
        notice.Show();
    }
    internal static string? ExistingCapturePath(string? path) =>
        path != null && Path.IsPathFullyQualified(path) && File.Exists(path) ? Path.GetFullPath(path) : null;
    private void RevealInFolder(string path)
    {
        try
        {
            // The path is passed as one quoted argument; a missing file opens its folder instead.
            if (File.Exists(path)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { ArgumentList = { "/select," + path } })?.Dispose();
            else if (Path.GetDirectoryName(path) is { } folder && Directory.Exists(folder)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
            else Report(L.T("The saved screenshot is no longer there."));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { Report(L.T("Could not open the folder: ") + ex.Message); }
    }
    private readonly List<PinnedImageWindow> pinnedImages = [];
    internal bool HasLockedPins => pinnedImages.Any(pin => pin.IsLocked);
    /// <summary>Makes every click-through screenshot interactive again.</summary>
    public void UnlockPinnedImages()
    {
        var locked = pinnedImages.Where(pin => pin.IsLocked).ToArray();
        foreach (var pin in locked) pin.SetLocked(false);
        if (locked.Length > 0) Report(L.T("Pinned screenshots unlocked."));
    }
    /// <summary>Closes the screenshots that are click-through (they cannot be closed by clicking them).</summary>
    public void ClosePinnedImages() { foreach (var pin in pinnedImages.Where(pin => pin.IsLocked).ToArray()) pin.Close(); }
    private void ShowPinLockedNotice()
    {
        if (smoke) return;
        statusNotice?.Close();
        var notice = new NotificationWindow(L.T("The screenshot is locked: clicks pass through it. To unlock it, right-click the DesktopTools icon in the tray and choose Unlock pinned screenshots."),
            NotificationKind.Info, main, Settings.MessageNotificationStyle,
            actions: new (string, Action)[] { (L.T("Unlock"), UnlockPinnedImages), (L.T("Close screenshot"), ClosePinnedImages) }, seconds: 14);
        notice.Closed += (_, _) => { if (statusNotice == notice) statusNotice = null; };
        statusNotice = notice; notice.Show();
    }
    public void PinLast() => PinImage(LastCapture);
    private void PinImage(BitmapSource? image)
    {
        if (!FeatureAvailability.IsAvailable(Settings, "pin")) return;
        if (image == null) { Report(L.T("Capture a screenshot first.")); return; }
        var window = new PinnedImageWindow(image, Report);
        pinnedImages.Add(window);
        window.Locked += _ => ShowPinLockedNotice();
        window.Closed += (_, _) => pinnedImages.Remove(window);
        window.SourceInitialized += (_, _) => NativeWindowService.ApplyBackdrop(window, Dark, Settings.Transparency);
        NativeWindowService.ShowForeground(window);
    }
    public void RedactLast()
    {
        if (LastCapture == null) { Report(L.T("Capture a screenshot first.")); return; }
        var image = LastCapture;
        EditScreenshot(() => image, null, image);
    }
    private void EditScreenshot(Func<BitmapSource> readSource, Guid? captureId, BitmapSource? existingImage = null)
    {
        if (utilityWindows.TryGetValue("Screenshot", out var existing) && existing is ScreenshotEditorWindow oldEditor)
        {
            PresentWorkspace("Screenshot", "Edit screenshot", oldEditor);
            if (captureId.HasValue ? captureId == screenshotEditingCaptureId : ReferenceEquals(screenshotEditingSource, existingImage)) return;
            if (oldEditor.View.HasWorkingEdits && !ConfirmationDialog.Ask(oldEditor.WorkspaceOwner,
                L.T("Replace pending edits?"), L.T("Opening a different screenshot closes the copy you are editing."), L.T("Open screenshot"))) return;
            oldEditor.Close();
        }
        ScreenshotEditorWindow? window = null;
        var source = readSource();
        screenshotEditingCaptureId = captureId;
        screenshotEditingSource = source;
        OpenWorkspace("Screenshot", "Edit screenshot", () => window = new ScreenshotEditorWindow(source, _ => { }, Report, autoRedact: Settings.AutoRedact,
            exportAsync: (image, action) => ExportReviewedImageAsync(image, action, window!.WorkspaceOwner, cancellationToken: window.ExportCancellationToken),
            translate: Settings.TranslationEnabled ? OpenTextToolsForTranslation : null,
            translateLayout: Settings.TranslationEnabled ? TranslateEditorLayout : null));
        window!.Closed += (_, _) => { screenshotEditingCaptureId = null; screenshotEditingSource = null; };
    }
    private Guid? screenshotEditingCaptureId;
    private BitmapSource? screenshotEditingSource;
    public void TogglePresentation(string mode)
    {
        if (IsBusy || (mode == "Laser" ? !Settings.LaserEnabled : !Settings.SpotlightEnabled)) return;
        try
        {
        var monitor = MonitorService.GetCurrent(Settings.MonitorMode == "Primary");
            bool allMonitors = (mode == "Laser" ? Settings.LaserMonitorMode : Settings.SpotlightMonitorMode) == "All";
            if (presentationMode == mode && (allMonitors || SameMonitor(presentation?.ActiveMonitor, monitor))) { StopPresentation(); return; }
        HideAnnotations(); StopPresentation(); presentationMode = mode;
            presentation = new PresentationSession(mode, Settings, allMonitors, monitor);
            presentation.Failed += message => { StopPresentation(); Report(message); };
            presentation.Show();
        var stop = Ui.Button(L.T(mode == "Laser" ? "Stop laser" : "Stop spotlight"), StopPresentation); stop.Margin = new Thickness(0);
            presentationControls = new Window { Tag = "Drawing palette", Title = L.T(mode), Content = Ui.Card(stop, 8), SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = monitor.WorkingArea.Left / monitor.ScaleX + 24, Top = monitor.WorkingArea.Top / monitor.ScaleY + 24 };
        PrepareControlSurface(presentationControls);
            presentationControls.SourceInitialized += (_, _) => { NativeWindowService.TryExcludeFromCapture(presentationControls, true, out _); NativeWindowService.ApplyBackdrop(presentationControls, Dark, Settings.Transparency); }; presentationControls.Show(); UpdateEscape();
        }
        catch (Exception ex) { StopPresentation(); Report(L.T("Could not start presentation: ") + ex.Message); }
    }
    private static void PrepareControlSurface(Window window)
    {
        Motion.WindowEntrance(window);
        // A single rounded surface owns these pixels; no differently rounded DWM backplate.
        if (window.WindowStyle == WindowStyle.None) { window.AllowsTransparency = true; window.Background = Brushes.Transparent; }
        if (window.Content is Border card) { card.Margin = new Thickness(0); card.CornerRadius = new CornerRadius(window.WindowStyle == WindowStyle.None ? 16 : 0); card.SetResourceReference(Border.BackgroundProperty, "Surface"); }
    }
    public void StopPresentation() { presentation?.Close(); presentation = null; presentationControls?.Close(); presentationControls = null; presentationMode = null; UpdateEscape(); }
    public async Task FreezeAsync()
    {
        if (!Settings.DrawingEnabled || !Settings.FreezeEnabled || IsBusy) return;
        using var cancellation = new CancellationTokenSource();
        try
        {
        var monitor = MonitorService.GetCurrent(Settings.MonitorMode == "Primary");
        if (frozenFrame != null && SameMonitor(overlay?.Monitor, monitor)) { frozenFrame = null; overlay?.SetFrozen(null); Report(L.T("Live desktop restored.")); return; }
        if (main?.IsVisible == true)
        {
            using (DesktopTools.Presentation.WindowDismissal.Suppress())
                DesktopTools.Presentation.WindowDismissal.Hide(main, () => Motion.Enabled);
        }
        if (State != OverlayState.Draw) previousForeground = NativeWindowService.GetForegroundWindowHandle();
        HideAnnotations(); StopPresentation(); IsBusy = true; captureCancellation = cancellation; UpdateEscape();
            BitmapSource image;
            using (new HiddenWindowsScope()) { await Task.Delay(45, cancellation.Token); NativeWindowService.SynchronizeDesktop(); image = CaptureService.Capture(monitor); }
            if (disposed) return;
            EnsureOverlay(monitor); frozenFrame = image; overlay!.SetFrozen(image);
            machine.ToggleDraw(); overlay.Show(); overlay.Mode(true); ShowPalette(); Palette!.Refresh();
            string hint = FeatureShortcutCatalog.Bindings(Settings).TryGetValue("Freeze", out string? shortcut)
                ? L.F($"Screen frozen. Press Esc or {shortcut} to stop freeze frame.")
                : L.T("Screen frozen. Press Esc to stop freeze frame.");
            Report(hint, NotificationKind.Info, 5);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Report(L.T("Freeze frame failed: ") + ex.Message); }
        finally { captureCancellation = null; IsBusy = false; UpdateEscape(); }
    }
    private static bool SystemUsesLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
    }
    public void ApplyTheme()
    {
        bool dark = Dark; Motion.AppEnabled = Settings.Animations; Motion.Style = Settings.AnimationStyle;
        var theme = WorkspaceTheme.Resolve(Settings, dark);
        theme.Apply(Application.Current.Resources, Settings.Transparency,
            Application.Current.Windows.OfType<Window>().Any(w => w.IsVisible));
        main?.ApplyCaptureDeskPalette();
        // Embedded dialogs have no HWND. Their brushes update through resources on the main window.
        foreach (Window w in Application.Current.Windows) { if (!w.AllowsTransparency && new System.Windows.Interop.WindowInteropHelper(w).Handle != IntPtr.Zero) NativeWindowService.ApplyBackdrop(w, dark, Settings.Transparency && !SystemParameters.HighContrast); }
    }
    private void DisplayChanged(object? sender, EventArgs e) => Application.Current.Dispatcher.BeginInvoke(() => { if (disposed) return; main?.RefreshDesktopDisplays(); quickWheel?.Close(); captureCancellation?.Cancel(); Hud.StopAll(); RemoveOverlay(); StopPresentation(); lastRegion = null; Report(L.T("Display configuration changed. Activate a tool to use the updated layout.")); });
    private void PreferenceChanged(object sender, UserPreferenceChangedEventArgs e) => Application.Current.Dispatcher.BeginInvoke(() => { if (!disposed) ApplyTheme(); });
    public async Task RunSmokeAsync()
    {
        try
        {
            await Task.Delay(600); var folder = Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke"); Directory.CreateDirectory(folder);
            foreach (var theme in new[] { "Light", "Dark" })
            {
                Settings.Theme = theme; ApplyTheme(); main!.Navigate("Home"); await Task.Delay(250); main.UpdateLayout();
                var image = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32); image.Render(main);
                using var stream = File.Create(Path.Combine(folder, $"home-{theme.ToLowerInvariant()}.png")); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); encoder.Save(stream);
            }
            foreach (var page in new[] { "Draw", "Capture", "Present", "Shortcuts", "Settings", "About" }) { main!.Navigate(page); main.UpdateLayout(); }
            File.WriteAllText(Path.Combine(folder, "result.txt"), "PASS: main window constructed, both themes rendered, all pages constructed. Native interaction/sharing not tested.");
            Application.Current.Shutdown();
        }
        catch (Exception ex) { Directory.CreateDirectory("artifacts"); File.WriteAllText("artifacts/smoke-error.txt", ex.ToString()); Application.Current.Shutdown(1); }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        using var immediateExit = exitSuppression ?? DesktopTools.Presentation.WindowDismissal.Suppress();
        CloseScreenshotReviews();
        SystemEvents.DisplaySettingsChanged -= DisplayChanged;
        SystemEvents.UserPreferenceChanged -= PreferenceChanged;
        if (exitSuppression == null) AiRuntime.ReleaseAll();
        MemoryTrimmer.Shutdown();
        StopUpdateChecks();
        trayMenu?.Close(); setupWindow?.Close(); quickWheel?.Close(); captureCancellation?.Cancel(); windowPins.Dispose(); foreach (var utility in utilityWindows.Values.ToArray()) utility.Close(); fileShelf?.Shutdown(); floatingNotes?.Dispose(); audioControls?.Close(); Hud.Dispose(); selector?.Close(); StopPresentation(); RemoveOverlay(); CaptureHistory.Clear(); captureNotice?.Close(); statusNotice?.Close(); tray?.Dispose(); trayIcon?.Dispose(); hotkeys.Dispose(); escape.Dispose();
    }
}
