using DesktopTools.Localization;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Media;

namespace DesktopTools.Core;

public sealed class SettingsStore
{
    private readonly string _directory;
    private readonly string _path;
    private bool _futureSchema;
    private bool _preservationFailed;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    public string? RecoveryMessage { get; private set; }
    public bool IsNew { get; private set; }

    public SettingsStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools");
        _path = Path.Combine(_directory, "settings.json");
    }

    public AppSettings Load()
    {
        RecoveryMessage = null; _futureSchema = false; _preservationFailed = false;
        IsNew = false;
        try
        {
            var json = ReadPreferences();
            using var document = JsonDocument.Parse(json);
            var settings = ReadDocument(document.RootElement);
            if (settings == null)
            {
                _futureSchema = true;
                RecoveryMessage = L.T("Preferences were created by a newer DesktopTools version. Defaults are in use; the original file will not be changed.");
                return new();
            }
            // Upgrades can be launched manually after installation. A clean install
            // may already have the installer's language-only settings file.
            if ((settings.SetupExperienceVersion > 0 || settings.Setup.Status != SetupStatus.NotStarted) &&
                !document.RootElement.EnumerateObject().Any(p => p.Name.Equals(nameof(AppSettings.NewYearTheme), StringComparison.OrdinalIgnoreCase)))
            {
                settings.NewYearTheme = false;
                NewYear.QueueOffer(settings, DateTime.Now);
            }
            return settings;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            IsNew = true;
            return new();
        }
        catch (JsonException)
        {
            var backup = Path.Combine(_directory, $"settings.damaged-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            try
            {
                File.Move(_path, backup);
                RecoveryMessage = L.F($"Preferences could not be read. Defaults restored; the damaged file is retained at {backup}.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _preservationFailed = true;
                RecoveryMessage = L.T("Defaults are in use. The damaged preferences could not be backed up and remain unchanged; saving is disabled until they can be recovered. ") + ex.Message;
            }
            return new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A later autosave must never replace preferences we did not get to read.
            _preservationFailed = true;
            RecoveryMessage = L.T("Preferences could not be read: ") + ex.Message;
            return new();
        }
    }

    // Future schemas are opaque. Preserve them without trying to interpret fields from a newer release.
    internal static AppSettings? ReadDocument(JsonElement root)
    {
        if (HasFutureVersion(root)) return null;
        var settings = root.Deserialize<AppSettings>(Options) ?? throw new JsonException(L.T("Empty settings document."));
        if (settings.Version < 1) throw new JsonException(L.T("Unsupported settings version."));
        Validate(settings);
        return settings;
    }

    private string ReadPreferences()
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return File.ReadAllText(_path); }
            catch (IOException ex) when (attempt < 3 && (ex.HResult & 0xFFFF) is 32 or 33)
            {
                System.Threading.Thread.Sleep(10 << attempt);
            }
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (_preservationFailed) throw new InvalidOperationException(L.T("Saving is disabled to protect your preferences. Close the file and restart DesktopTools."));
        if (_futureSchema || settings.Version > 1) throw new InvalidOperationException(L.T("Cannot overwrite preferences from a newer DesktopTools version."));
        Validate(settings);
        Directory.CreateDirectory(_directory);
        var temporary = Path.Combine(_directory, $"settings-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(stream, settings, Options); stream.Flush(true); }
            CommitPreferences(temporary, _path, path =>
            {
                using var existing = JsonDocument.Parse(File.ReadAllText(path));
                if (HasFutureVersion(existing.RootElement))
                    throw new InvalidOperationException(L.T("Cannot overwrite preferences from a newer DesktopTools version."));
            });
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static void CommitPreferences(string temporary, string path, Action<string> validateExisting)
    {
        if (!File.Exists(path)) { File.Move(temporary, path); return; }
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                // Check again after each wait in case a newer app updated the file.
                validateExisting(path);
                File.Replace(temporary, path, null);
                return;
            }
            catch (IOException ex) when (attempt < 3 && (ex.HResult & 0xFFFF) is 32 or 33 or 1175)
            {
                // A short-lived reader can prevent Windows from removing the replaced file.
                System.Threading.Thread.Sleep(10 << attempt);
            }
        }
    }

    private static bool HasFutureVersion(JsonElement root) => root.ValueKind == JsonValueKind.Object &&
        root.EnumerateObject().Any(p => p.Name.Equals("Version", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt64(out var version) && version > 1);

    public static void Validate(AppSettings s)
    {
        s.DesktopSnowDensity = Math.Clamp(s.DesktopSnowDensity, 20, 200);
        s.SnowExcludedApps = SnowAppNames.Normalize(s.SnowExcludedApps);
        s.DesktopSnowPlay &= s.DesktopSnow;
        if (!s.DesktopWinterCountdown) s.WinterCountdownMonitor = null;
        s.WinterEffectsPending &= s.NewYearTheme && !s.WinterEffectsIntroduced;
        // Keep old seasonal preferences readable on rollback.
        s.WinterGifts = Math.Clamp(s.WinterGifts, 0, 24);
        s.WinterLight = Math.Clamp(s.WinterLight, 0, s.WinterGifts);
        s.AutoRedact ??= new(); s.AutoRedact.Normalize();
        s.Setup ??= new(); s.Setup.Validate(5);
        s.NotificationSeconds = Number(s.NotificationSeconds, 3, 30, 6);
        if (s.RecordingFramesPerSecond is not (24 or 30 or 60 or 90 or 120 or 144)) s.RecordingFramesPerSecond = 30;
        if (s.RecordingQuality is not ("Economy" or "Balanced" or "High")) s.RecordingQuality = "Balanced";
        if (s.ScreenshotEditorLayout is not ("A" or "B")) s.ScreenshotEditorLayout = "B";
        if (s.ScreenshotNotificationStyle is not ("Preview" or "Card" or "Capsule")) s.ScreenshotNotificationStyle = "Preview";
        if (s.MessageNotificationStyle is not ("Card" or "Capsule")) s.MessageNotificationStyle = "Capsule";
        s.HideMainWindowFromCapture ??= false;
        s.HiddenCaptureTools = (s.HiddenCaptureTools ?? []).Where(x => x is "Teleprompter" or "Countdown" or "Stopwatch" or "Screen ruler").Distinct().ToArray();
        s.VisibleCaptureFeatures = (s.VisibleCaptureFeatures ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().Take(32).ToArray();
        s.CaptureVisibilityOverrides = (s.CaptureVisibilityOverrides ?? new()).Where(p => !string.IsNullOrWhiteSpace(p.Key)).Take(32).ToDictionary(p => p.Key, p => p.Value);
        if (s.UpdateCheckHours is not (0 or .25 or .5 or 1 or 2 or 3 or 6 or 12 or 24 or 168)) s.UpdateCheckHours = 1;
        s.ReadNewsIds = ValidNewsIds(s.ReadNewsIds);
        s.NotifiedNewsIds = ValidNewsIds(s.NotifiedNewsIds);
        s.HomeFavorites = (s.HomeFavorites ?? new AppSettings().HomeFavorites).Where(x => !string.IsNullOrWhiteSpace(x) && x != "automation").Distinct().Take(8).ToArray();
        if (s.NavigationLayout != "Top bar") s.NavigationLayout = "Left sidebar";
        s.SidebarPages = (s.SidebarPages ?? new AppSettings().SidebarPages)
            .Where(page => !string.IsNullOrWhiteSpace(page) && page != "Home")
            .Distinct(StringComparer.Ordinal).ToArray();
        s.SidebarDividers = (s.SidebarDividers ?? new AppSettings().SidebarDividers)
            .Where(slot => slot >= 0 && slot <= s.SidebarPages.Length).Order().ToArray();
        // Keep dividers beside their original neighbours when removing retired pages.
        if (s.SidebarPages.Any(page => page is "Help" or "Profiles"))
            SidebarLayout.Store(s, SidebarLayout.Rows(s).Where(page => page is not ("Help" or "Profiles")));
        if (!DrawingBindings.Validate(s.DrawingShortcuts, out _)) s.DrawingShortcuts = DrawingBindings.Defaults;
        s.Version = 1;
        s.Language = DesktopTools.Localization.L.Normalize(s.Language);
        s.QuickWheelShortcut = Shortcut(s.QuickWheelShortcut, "Ctrl+Alt+Q");
        if (s.QuickWheelItems == null || s.QuickWheelItems.Length != 8 || s.QuickWheelItems.Any(x => !QuickWheelActions.Available.Contains(x))) s.QuickWheelItems = QuickWheelActions.Defaults;
        s.TeleprompterSpeed = Number(s.TeleprompterSpeed, 10, 180, 40); s.TeleprompterFontSize = Number(s.TeleprompterFontSize, 18, 64, 32);
        s.TeleprompterText ??= ""; if (s.TeleprompterText.Length > 50000) s.TeleprompterText = s.TeleprompterText[..50000];
        s.TeleprompterShortcut = Shortcut(s.TeleprompterShortcut, "Ctrl+Alt+M");
        s.CaptureDeskPalette = Known(s.CaptureDeskPalette, AppSettings.CaptureDeskPalettes);
        s.ThemePreset = Known(s.ThemePreset, "Classic", "Ocean", "Forest", "Violet", "Custom");
        if (s.CaptureDeskPalette == "Original" && s.ThemePreset is "Ocean" or "Forest" or "Violet")
        {
            s.CaptureDeskPalette = s.ThemePreset;
            s.ThemePreset = "Classic";
        }
        s.PrimaryColor = ValidColor(s.PrimaryColor, "#4F6D9A"); s.BackgroundColor = ValidColor(s.BackgroundColor, "#F4F5F7");
        s.Theme = Known(s.Theme, "System", "Light", "Dark");
        s.CornerStyle = Known(s.CornerStyle, AppSettings.CornerStyles);
        s.AnimationStyle = Known(s.AnimationStyle, AppSettings.AnimationStyles);
        s.AiDevice = Known(s.AiDevice, "Processor", "GraphicsCard");
        s.AiModelsFolder = (s.AiModelsFolder ?? "").Trim();
        if (s.AiModelsFolder.Length > 0 && (s.AiModelsFolder.Length > 240 || !Path.IsPathFullyQualified(s.AiModelsFolder) || s.AiModelsFolder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)) s.AiModelsFolder = "";
        s.OcrEngine = Known(s.OcrEngine, "Auto", "Windows", "Pack");
        s.OcrPackScript = Known(s.OcrPackScript, "", "latin", "cyrillic", "chinese-japanese");
        s.TranscriptModel = Known(s.TranscriptModel, "Fast", "Accurate");
        s.BackgroundModel = Known(s.BackgroundModel, "Standard", "Quality");
        s.TranscriptLanguage = Known(s.TranscriptLanguage, ["auto", .. WhisperDecoding.KnownLanguages]);
        s.MonitorMode = Known(s.MonitorMode, "Cursor", "Primary");
        s.LaserMonitorMode = Known(s.LaserMonitorMode, "All", "Selected");
        s.SpotlightMonitorMode = Known(s.SpotlightMonitorMode, "All", "Selected");
        s.DefaultTool = Known(s.DefaultTool, "Pen", "Highlighter", "Arrow", "Line", "Rectangle", "Ellipse", "Text", "Number", "Select", "Eraser", "Redaction");
        s.CaptureOutput = Known(s.CaptureOutput, "Clipboard", "Save", CaptureAutoSave.Mode);
        s.CaptureFileNames = Known(s.CaptureFileNames, "Date and time", "Smart");
        s.CaptureMonitorMode = Known(s.CaptureMonitorMode, "All", "Selected");
        s.CaptureDelaySeconds = AppSettings.CaptureDelays.Contains(s.CaptureDelaySeconds) ? s.CaptureDelaySeconds : 0;
        s.Color = ValidColor(s.Color, "#FF2870FF"); s.LaserColor = ValidColor(s.LaserColor, "#FFFF4545");
        s.ClickColor = ValidColor(s.ClickColor, "#63D0FF");
        s.ShortcutDisplaySeconds = Number(s.ShortcutDisplaySeconds, .5, 5, 1.6);
        s.ClickSize = Number(s.ClickSize, 24, 128, 64);
        s.ClickDurationMilliseconds = Number(s.ClickDurationMilliseconds, 150, 1500, 450);
        s.CountdownMinutes = Number(s.CountdownMinutes, 1, 120, 5);
        s.RulerLength = Number(s.RulerLength, 100, 1600, 600);
        s.ArrowHeadSize = Number(s.ArrowHeadSize, .5, 3, 1); s.Thickness = Number(s.Thickness, 1, 100, 3); s.Opacity = Number(s.Opacity, 0.05, 1, 1); s.FontSize = Number(s.FontSize, 8, 200, 24);
        s.LaserSize = Number(s.LaserSize, 2, 100, 12); s.LaserFadeSeconds = Number(s.LaserFadeSeconds, 0.1, 5, 0.7);
        s.SpotlightRadius = Number(s.SpotlightRadius, 20, 1000, 120); s.SpotlightDim = Number(s.SpotlightDim, 0.1, 0.95, 0.65);
        if (s.PaletteX.HasValue && !double.IsFinite(s.PaletteX.Value)) s.PaletteX = null;
        if (s.PaletteY.HasValue && !double.IsFinite(s.PaletteY.Value)) s.PaletteY = null;
        s.SaveDirectory ??= "";
        s.WindowPinShortcut = Shortcut(s.WindowPinShortcut, "Ctrl+Alt+T"); s.EyedropperShortcut = Shortcut(s.EyedropperShortcut, "Ctrl+Alt+P");
        s.TranslationShortcut = Shortcut(s.TranslationShortcut, "Ctrl+Alt+R"); s.ScreenTextShortcut = Shortcut(s.ScreenTextShortcut, "Ctrl+Alt+E");
        if (s.TranslationDirection == null || !System.Text.RegularExpressions.Regex.IsMatch(s.TranslationDirection, "^[a-z]{2}-[a-z]{2}$") ||
            s.TranslationDirection[..2] == s.TranslationDirection[3..]) s.TranslationDirection = "en-ru";
        if (string.IsNullOrWhiteSpace(s.ScreenTextLanguage) || s.ScreenTextLanguage.Length > 32) s.ScreenTextLanguage = "auto";
        s.DrawShortcut = Shortcut(s.DrawShortcut, "Ctrl+Alt+D"); s.CaptureShortcut = Shortcut(s.CaptureShortcut, "Ctrl+Alt+S");
        s.HidePaletteShortcut = Shortcut(s.HidePaletteShortcut, "Ctrl+Alt+H"); s.LaserShortcut = Shortcut(s.LaserShortcut, "Ctrl+Alt+L");
        s.SpotlightShortcut = Shortcut(s.SpotlightShortcut, "Ctrl+Alt+O"); s.FreezeShortcut = Shortcut(s.FreezeShortcut, "Ctrl+Alt+F");
        FeatureShortcutCatalog.Normalize(s);
    }
    private static string Known(string? value, params string[] choices) => choices.FirstOrDefault(c => c.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
    private static double Number(double value, double min, double max, double fallback) => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
    private static string Shortcut(string? value, string fallback) => string.IsNullOrWhiteSpace(value) || value.Length > 100 ? fallback : value.Trim();
    private static string[] ValidNewsIds(string[]? ids) => (ids ?? [])
        .Where(id => id is { Length: > 0 and <= 80 } && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
        .Distinct(StringComparer.Ordinal).TakeLast(50).ToArray();
    private static string ValidColor(string? value, string fallback)
    {
        try { return ColorConverter.ConvertFromString(value ?? "") is Color ? value! : fallback; }
        catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException) { return fallback; }
    }
}
