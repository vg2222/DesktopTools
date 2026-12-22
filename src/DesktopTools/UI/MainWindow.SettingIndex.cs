using DesktopTools.Core;
using DesktopTools.Native;
using DesktopTools.Localization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    // One entry supplies both the search destination and the scoped reset.
    private sealed record SettingLink(string Route, string Group, string Title, Action<AppSettings, AppSettings>? Reset = null);
    private static readonly SettingLink[] SettingLinks =
    [
        new("Appearance", "Navigation", "Corner style", (s, d) => s.CornerStyle = d.CornerStyle),
        new("Appearance", "Navigation", "Navigation layout", (s, d) => s.NavigationLayout = d.NavigationLayout),
        new("Appearance", "Navigation", "Recent tools", (s, d) => s.ShowRecentTools = d.ShowRecentTools),
        new("Appearance", "Navigation", "Left sidebar"),
        new("Appearance", "Theme", "Appearance", (s, d) => { s.Theme = d.Theme; s.NewYearTheme = d.NewYearTheme; }),
        new("Appearance", "Theme", "Palette", (s, d) => { s.CaptureDeskPalette = d.CaptureDeskPalette; s.ThemePreset = d.ThemePreset; }),
        new("Appearance", "Theme", "Primary color", (s, d) => s.PrimaryColor = d.PrimaryColor),
        new("Appearance", "Theme", "Use custom background", (s, d) => s.UseCustomBackground = d.UseCustomBackground),
        new("Appearance", "Theme", "Background color", (s, d) => s.BackgroundColor = d.BackgroundColor),
        new("Appearance", "Effects", "Animations", (s, d) => s.Animations = d.Animations),
        new("Appearance", "Effects", "Animation style", (s, d) => s.AnimationStyle = d.AnimationStyle),
        new("Appearance", "Effects", "Transparency", (s, d) => s.Transparency = d.Transparency),
        new("Appearance", "Effects", "Test animations"),
        new("Behavior", "Language", "Interface language"),
        new("Behavior", "App behavior", "Start at login", (s, d) => s.StartAtLogin = d.StartAtLogin),
        new("Behavior", "App behavior", "Active monitor", (s, d) => s.MonitorMode = d.MonitorMode),
        new("Behavior", "App behavior", "Close to system tray"),
        new("Behavior", "Preferences", "Restore defaults"),
        new("Behavior", "Preferences", "Export settings"),
        new("Behavior", "Preferences", "Import settings"),
        new("Behavior", "Preferences", "Reset all app data"),
        new("Privacy", "Screen sharing", "Hide main app", (s, d) => s.HideMainWindowFromCapture = d.HideMainWindowFromCapture),
        new("Privacy", "Screen sharing", "Hidden features"),
        new("Privacy", "Screen sharing", "Individual tool visibility"),
        new("Privacy", "Screen blackout", "Only hide from screen sharing (experimental)", (s, d) => s.BlackoutSharingOnly = d.BlackoutSharingOnly),
        new("Notifications", "Notifications", "Screenshot notifications", (s, d) => s.ScreenshotNotificationStyle = d.ScreenshotNotificationStyle),
        new("Notifications", "Notifications", "Text notifications", (s, d) => s.MessageNotificationStyle = d.MessageNotificationStyle),
        new("Notifications", "Notifications", "Display duration", (s, d) => s.NotificationSeconds = d.NotificationSeconds),
        new("Notifications", "Notifications", "Animations", (s, d) => s.Animations = d.Animations),
        new("Updates", "Updates", "Check automatically", (s, d) => s.AutomaticUpdateChecks = d.AutomaticUpdateChecks),
        new("Updates", "Updates", "Check interval", (s, d) => s.UpdateCheckHours = d.UpdateCheckHours),
        new("Diagnostics", "Diagnostics", "Diagnostics"),
        new("Feature:capture", "Capture behavior", "Freeze screen before selecting", (s, d) => s.FreezeRegionBeforeSelection = d.FreezeRegionBeforeSelection),
        new("Feature:capture", "Capture behavior", "Smart region capture", (s, d) => s.SmartRegionCaptureEnabled = d.SmartRegionCaptureEnabled),
        new("Feature:capture", "Capture behavior", "Capture displays", (s, d) => s.CaptureMonitorMode = d.CaptureMonitorMode),
        new("Feature:capture", "Capture behavior", "Capture delay", (s, d) => s.CaptureDelaySeconds = d.CaptureDelaySeconds),
        new("Feature:capture", "Capture behavior", "Include annotations", (s, d) => s.IncludeAnnotations = d.IncludeAnnotations),
        new("Feature:capture", "Capture behavior", "After capture", (s, d) => s.CaptureOutput = d.CaptureOutput),
        new("Feature:capture", "Capture behavior", "Save location", (s, d) => s.SaveDirectory = d.SaveDirectory),
        new("Feature:capture", "Capture behavior", "File names", (s, d) => s.CaptureFileNames = d.CaptureFileNames),
        new("Feature:capture", "Sensitive data", "Check screenshots before copying or saving", (s, d) => s.AutoRedact.Enabled = d.AutoRedact.Enabled),
        new("Feature:capture", "Sensitive data", "Default redaction style", (s, d) => s.AutoRedact.Style = d.AutoRedact.Style),
        new("Feature:capture", "Sensitive data", "OCR language", (s, d) => s.AutoRedact.Language = d.AutoRedact.Language),
        new("Feature:capture", "Capture again", "Last selected region"),
        new("Feature:draw", "Drawing defaults", "Default tool", (s, d) => s.DefaultTool = d.DefaultTool),
        new("Feature:draw", "Drawing defaults", "Color", (s, d) => s.Color = d.Color),
        new("Feature:draw", "Drawing defaults", "Arrowhead size", (s, d) => s.ArrowHeadSize = d.ArrowHeadSize),
        new("Feature:draw", "Drawing defaults", "Stroke thickness", (s, d) => s.Thickness = d.Thickness),
        new("Feature:draw", "Drawing defaults", "Opacity", (s, d) => s.Opacity = d.Opacity),
        new("Feature:draw", "Drawing defaults", "Text size", (s, d) => s.FontSize = d.FontSize),
        new("Feature:draw", "Drawing defaults", "Filled shapes", (s, d) => s.FillShapes = d.FillShapes),
        new("Feature:draw", "Drawing defaults", "Shape snapping", (s, d) => s.ShapeSnapping = d.ShapeSnapping),
        new("Feature:draw", "Drawing controls", "Palette position"),
        new("Feature:draw", "Drawing controls", "Hide controls from supported captures"),
        new("Feature:laser", "Laser pointer", "Color", (s, d) => s.LaserColor = d.LaserColor),
        new("Feature:laser", "Laser pointer", "Displays", (s, d) => s.LaserMonitorMode = d.LaserMonitorMode),
        new("Feature:laser", "Laser pointer", "Size", (s, d) => s.LaserSize = d.LaserSize),
        new("Feature:laser", "Laser pointer", "Fade duration", (s, d) => s.LaserFadeSeconds = d.LaserFadeSeconds),
        new("Feature:spotlight", "Cursor spotlight", "Displays", (s, d) => s.SpotlightMonitorMode = d.SpotlightMonitorMode),
        new("Feature:spotlight", "Cursor spotlight", "Radius", (s, d) => s.SpotlightRadius = d.SpotlightRadius),
        new("Feature:spotlight", "Cursor spotlight", "Background dimming", (s, d) => s.SpotlightDim = d.SpotlightDim),
        new("Feature:notes", "Floating notes", "Always on top", (s, d) => s.NotesTopmost = d.NotesTopmost),
        new("Feature:files", "File shelf", "Keep above other windows", (s, d) => s.FileShelfTopmost = d.FileShelfTopmost),
        new("Feature:translate", "Local translation", "Translation direction", (s, d) => s.TranslationDirection = d.TranslationDirection),
        new("Feature:ocr", "Scan screen text", "Screen text language", (s, d) => s.ScreenTextLanguage = d.ScreenTextLanguage),
        new("Feature:aid-Shortcut display", "Display", "Visible duration", (s, d) => s.ShortcutDisplaySeconds = d.ShortcutDisplaySeconds),
        new("Feature:aid-Shortcut display", "Display", "Animate shortcuts", (s, d) => s.ShortcutAnimations = d.ShortcutAnimations),
        new("Feature:aid-Click indicators", "Appearance", "Color", (s, d) => s.ClickColor = d.ClickColor),
        new("Feature:aid-Click indicators", "Appearance", "Diameter", (s, d) => s.ClickSize = d.ClickSize),
        new("Feature:aid-Click indicators", "Appearance", "Fade duration", (s, d) => s.ClickDurationMilliseconds = d.ClickDurationMilliseconds),
        new("Feature:aid-Countdown", "Defaults", "Duration", (s, d) => s.CountdownMinutes = d.CountdownMinutes),
        new("Feature:aid-Screen ruler", "Defaults", "Length", (s, d) => s.RulerLength = d.RulerLength),
    ];

    private static IEnumerable<SettingLink> SearchableSettings()
    {
        foreach (var link in SettingLinks) yield return link;
        foreach (string key in AppCapturePrivacy.FeatureGroups.Concat(AppCapturePrivacy.IndividualTools).Distinct())
            yield return new("Privacy", "Screen sharing", key);
        foreach (string category in AutoRedactOptions.AvailableCategories)
            yield return new("Feature:capture", "Sensitive data", DesktopTools.Extras.ScreenshotEditorView.CategoryLabel(category));
        for (int i = 1; i <= 8; i++)
            yield return new("Feature:wheel", "Quick actions wheel", L.F($"Slot {i}"));
    }

    private SettingLink? revealSetting;
    private void RevealOption(FrameworkElement row)
    {
        row.Loaded += (_, _) => { row.BringIntoView(); Motion.Transition(row); };
    }

    private void OpenSetting(SettingLink link)
    {
        featureSettingsQuery = "";
        revealSetting = link;
        if (link.Route.StartsWith("Feature:", StringComparison.Ordinal)) Navigate(link.Route);
        else { settingsTab = link.Route; Navigate("Settings"); }
        revealSetting = null;
    }

    private void BindSetting(string group, UIElement element)
    {
        if (element is not Grid row || row.Children.Count < 2) return;
        string title = AutomationProperties.GetName(row.Children[1]);
        var link = SettingLinks.FirstOrDefault(x => L.T(x.Group) == group && L.T(x.Title) == title &&
            (currentPage != "Settings" || x.Route == settingsTab));
        if (revealSetting is { } target && L.T(target.Group) == group &&
            (target.Route == "Feature:wheel" ? target.Title : L.T(target.Title)) == title) RevealOption(row);
        if (link == null) return;
        if (link.Title == "Interface language")
        {
            SetResetMenu(row, async () =>
            {
                if (!await controller.ChangeLanguageAsync(L.SystemLanguage())) Navigate("Settings");
            });
            return;
        }
        if (link.Title == "Hide controls from supported captures")
        {
            SetResetMenu(row, () => { Change(s => s.CaptureVisibilityOverrides.Remove("Drawing palette")); Navigate(currentPage); });
            return;
        }
        if (link.Reset is not { } reset) return;
        SetResetMenu(row, () =>
        {
            Change(s => reset(s, new AppSettings()));
            if (link.Title == "Default tool") controller.SetTool(controller.Settings.DefaultTool);
            if (link.Title == "Recent tools") RefreshRecentTools();
            Navigate(currentPage);
        });
    }

    private void SetResetMenu(FrameworkElement row, Action reset)
    {
        var menu = new ContextMenu();
        var item = new MenuItem { Header = L.T("Restore default"), Icon = Ui.Icon("Refresh", 15) };
        item.Click += (_, _) => reset();
        menu.Items.Add(item);
        row.ContextMenu = menu;
    }
}
