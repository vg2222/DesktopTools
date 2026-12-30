namespace DesktopTools.Core;

public sealed class AppSettings
{
    public bool NewYearTheme { get; set; } = true;
    public bool SnowInFullscreen { get; set; }
    public string[] SnowExcludedApps { get; set; } = [];
    public bool DesktopSnow { get; set; }
    public bool DesktopSnowPlay { get; set; }
    public bool DesktopWinterCountdown { get; set; }
    public string? WinterCountdownMonitor { get; set; }
    public int DesktopSnowDensity { get; set; } = 100;
    public bool WinterEffectsIntroduced { get; set; }
    public bool WinterEffectsPending { get; set; }
    public int WinterOfferPending { get; set; }
    public int WinterOfferSeen { get; set; }
    public int WinterLight { get; set; }
    public DateOnly LastWinterGift { get; set; }
    public int WinterGifts { get; set; }
    public AutoRedactOptions AutoRedact { get; set; } = new();
    public bool AutomaticUpdateChecks { get; set; } = true;
    public double UpdateCheckHours { get; set; } = 1;
    public bool AutomaticNewsChecks { get; set; } = true;
    public string[] ReadNewsIds { get; set; } = [];
    public string[] NotifiedNewsIds { get; set; } = [];
    public bool ClickIndicatorsEnabled { get; set; } = true;
    public bool KeystrokesEnabled { get; set; } = true;
    public bool StopwatchEnabled { get; set; } = true;
    public bool CountdownEnabled { get; set; } = true;
    public bool ScreenRulerEnabled { get; set; } = true;
    public bool ScreenBlackoutEnabled { get; set; } = true;
    public OnboardingProgress Setup { get; set; } = new();
    public int SetupExperienceVersion { get; set; }
    public bool UpgradeSetupRequired { get; set; }
    public double NotificationSeconds { get; set; } = 6;
    public string ScreenshotNotificationStyle { get; set; } = "Preview";
    public string ScreenshotEditorLayout { get; set; } = "B";
    public string MessageNotificationStyle { get; set; } = "Capsule";
    public string[] HomeFavorites { get; set; } = ["notes", "images", "aid-Stopwatch", "qr"];
    public string NavigationLayout { get; set; } = "Left sidebar";
    public string[] SidebarPages { get; set; } = ["Capture tools", "Record", "Screenshot library", "Files", "All tools", "Edit favorites", "Tool:editor", "Shortcuts"];
    // Number of stored routes preceding each divider. Home is fixed and is not counted.
    public int[] SidebarDividers { get; set; } = [0, 2];
    public bool ScreenRecorderEnabled { get; set; } = true;
    public bool RecordingRegion { get; set; }
    public bool RecordingMicrophone { get; set; }
    public string RecordingMicrophoneId { get; set; } = "";
    public bool RecordingSystemAudio { get; set; }
    public int RecordingFramesPerSecond { get; set; } = 30;
    public string RecordingQuality { get; set; } = "Balanced";
    public bool RecordingHardwareAcceleration { get; set; } = true;
    public bool VideoMuteOnOpen { get; set; }
    public bool TranslationEnabled { get; set; } = true;
    public bool ScreenTextEnabled { get; set; } = true;
    public string TranslationShortcut { get; set; } = "Ctrl+Alt+R";
    public string ScreenTextShortcut { get; set; } = "Ctrl+Alt+E";
    public string TranslationDirection { get; set; } = "en-ru";
    /// <summary>Prefer DirectML for supported models, with processor fallback.</summary>
    public string AiDevice { get; set; } = "GraphicsCard";
    /// <summary>Where optional AI model packs are kept; empty means the default folder in local app data.</summary>
    public string AiModelsFolder { get; set; } = "";
    /// <summary>"auto" uses the installed Windows readers; a language tag preserves an explicit choice.</summary>
    public string ScreenTextLanguage { get; set; } = "auto";
    /// <summary>Which engine reads screen text: "Windows" (Windows OCR, the default) or "Pack" (the optional OCR pack, spec section 8).</summary>
    /// <summary>"Auto" reads with the OCR pack once it is downloaded, else Windows OCR; "Windows" and "Pack" are explicit choices.
    /// Stored as TextReader: the earlier OcrEngine key only existed in 1.3.0 previews, where "Windows" was the untouched default.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("TextReader")]
    public string OcrEngine { get; set; } = "Auto";
    /// <summary>The OCR pack script group last chosen: "latin", "cyrillic" or "chinese-japanese"; empty follows the screen text language.</summary>
    public string OcrPackScript { get; set; } = "";
    /// <summary>Which transcript model to use: "Fast" (Whisper base, the default) or "Accurate" (Whisper small).</summary>
    public string TranscriptModel { get; set; } = "Fast";
    /// <summary>Which background-removal model Image tools uses: "Standard" (the bundled U2NetP, the default) or "Quality" (the optional BiRefNet-lite pack).</summary>
    public string BackgroundModel { get; set; } = "Standard";
    /// <summary>The spoken language of recordings to transcribe: "auto" detects it, otherwise a Whisper language code.</summary>
    public string TranscriptLanguage { get; set; } = "auto";
    /// <summary>Set once the user has read the note about recording and transcribing other people.</summary>
    public bool TranscriptNoticeAccepted { get; set; }
    /// <summary>Off by default. When on, finished screenshots are kept on this PC with the text found in them, so they can be searched.</summary>
    public bool QuickWheelEnabled { get; set; } = true;
    public string QuickWheelShortcut { get; set; } = "Ctrl+Alt+Q";
    public string[] QuickWheelItems { get; set; } = QuickWheelActions.Defaults;
    public bool TeleprompterEnabled { get; set; } = true;
    public string TeleprompterShortcut { get; set; } = "Ctrl+Alt+M";
    public string TeleprompterText { get; set; } = "";
    public double TeleprompterSpeed { get; set; } = 40;
    public double TeleprompterFontSize { get; set; } = 32;
    public bool TeleprompterTopmost { get; set; } = true;
    public bool WindowPinEnabled { get; set; } = true;
    public string WindowPinShortcut { get; set; } = "Ctrl+Alt+T";
    public bool EyedropperEnabled { get; set; } = true;
    public string EyedropperShortcut { get; set; } = "Ctrl+Alt+P";
    public bool QrCodesEnabled { get; set; } = true;
    public bool VideoEditorEnabled { get; set; } = true;
    public bool ImageToolsEnabled { get; set; } = true;
    public bool FileShelfEnabled { get; set; } = true;
    public bool FloatingNotesEnabled { get; set; } = true;
    public bool AudioControlsEnabled { get; set; } = true;
    public bool NotesTopmost { get; set; } = false;
    public bool FileShelfTopmost { get; set; } = true;

    public int Version { get; set; } = 1;
    public bool DrawingEnabled { get; set; } = true;
    public bool CaptureEnabled { get; set; } = true;
    internal static readonly string[] CaptureDeskPalettes = ["Original", "Cool Steel", "Warm Graphite", "Obsidian", "Ocean", "Forest", "Violet"];
    internal void SelectPalette(string name)
    {
        CaptureDeskPalette = name;
        ThemePreset = "Classic";
        UseCustomBackground = false;
    }

    public string CaptureDeskPalette { get; set; } = "Original";
    public string ThemePreset { get; set; } = "Classic";
    public string PrimaryColor { get; set; } = "#4F6D9A";
    public string BackgroundColor { get; set; } = "#F3F5FA";
    public bool UseCustomBackground { get; set; }
    public static readonly string[] CornerStyles = ["Windows", "Soft round", "Squircle", "Pill"];
    public string CornerStyle { get; set; } = CornerStyles[0];
    public bool ShowRecentTools { get; set; } = true;
    public bool Animations { get; set; } = true;
    public static readonly string[] AnimationStyles = ["Smooth", "Crisp", "Spring", "Gentle", "Minimal"];
    public string AnimationStyle { get; set; } = "Smooth";
    public string Theme { get; set; } = "Dark";
    public string Language { get; set; } = DesktopTools.Localization.L.SystemLanguage();
    public bool Transparency { get; set; } = true;
    public bool StartAtLogin { get; set; } = true;
    public bool TrayHintShown { get; set; }
    public string MonitorMode { get; set; } = "Cursor";
    public string DefaultTool { get; set; } = "Pen";
    public Dictionary<string, string> DrawingShortcuts { get; set; } = DrawingBindings.Defaults;
    public Dictionary<string, string> FeatureShortcuts { get; set; } = FeatureShortcutCatalog.Defaults;
    public Dictionary<string, bool> ShortcutEnabled { get; set; } = new();
    public double ArrowHeadSize { get; set; } = 1;
    public bool FillShapes { get; set; }
    public bool ShapeSnapping { get; set; } = true;
    public bool FreezeRegionBeforeSelection { get; set; } = true;
    public bool SmartRegionCaptureEnabled { get; set; } = true;
    public static readonly int[] CaptureDelays = [0, 3, 5, 10];
    public int CaptureDelaySeconds { get; set; }
    public string CaptureMonitorMode { get; set; } = "All";
    public string Color { get; set; } = "#FF2870FF";
    public double Thickness { get; set; } = 3;
    public double Opacity { get; set; } = 1;
    public double FontSize { get; set; } = 24;
    public bool IncludeAnnotations { get; set; } = true;
    public string CaptureOutput { get; set; } = CaptureAutoSave.Mode;
    public string SaveDirectory { get; set; } = "";
    /// <summary>"Date and time" (default) or "Smart": app, window title and date, see <see cref="SmartFileNames"/>.</summary>
    public string CaptureFileNames { get; set; } = "Date and time";
    public bool? HideMainWindowFromCapture { get; set; } = false;
    public string[] VisibleCaptureFeatures { get; set; } = [];
    public bool HideControlsFromCapture { get; set; }
    public string[] HiddenCaptureTools { get; set; } = [];
    public Dictionary<string, bool> CaptureVisibilityOverrides { get; set; } = new();
    public bool SharingWelcomeSeen { get; set; }
    public bool BlackoutSharingOnly { get; set; }
    public string DrawShortcut { get; set; } = "Ctrl+Alt+D";
    public string CaptureShortcut { get; set; } = "Ctrl+Alt+S";
    public string HidePaletteShortcut { get; set; } = "Ctrl+Alt+H";
    public double? PaletteX { get; set; }
    public double? PaletteY { get; set; }
    public bool LaserEnabled { get; set; } = true;
    public bool SpotlightEnabled { get; set; } = true;
    public bool FreezeEnabled { get; set; } = true;
    public string LaserMonitorMode { get; set; } = "All";
    public string SpotlightMonitorMode { get; set; } = "All";
    public string LaserColor { get; set; } = "#FFFF4545";
    public double LaserSize { get; set; } = 12;
    public double LaserFadeSeconds { get; set; } = 0.7;
    public double SpotlightRadius { get; set; } = 120;
    public double SpotlightDim { get; set; } = 0.65;
    public string LaserShortcut { get; set; } = "Ctrl+Alt+L";
    public string SpotlightShortcut { get; set; } = "Ctrl+Alt+O";
    public string FreezeShortcut { get; set; } = "Ctrl+Alt+F";
    public double ShortcutDisplaySeconds { get; set; } = 1.6;
    public bool ShortcutAnimations { get; set; } = true;
    public string ClickColor { get; set; } = "#63D0FF";
    public double ClickSize { get; set; } = 64;
    public double ClickDurationMilliseconds { get; set; } = 450;
    public double CountdownMinutes { get; set; } = 5;
    public double RulerLength { get; set; } = 600;
}
