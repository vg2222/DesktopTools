using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private static readonly string[] DashboardGroups = ["Capture tools", "Presentation tools", "Media tools", "Text tools", "Desktop utilities"];
    private TextBox? dashboardSearch;
    private sealed record DashboardTool(string Id, string Title, string Group, string Icon, string Detail, Action Launch, Func<bool> Enabled, string Settings);
    private static string NavigationIcon(string page) => page switch
    {
        "Capture tools" => "Capture", "Presentation tools" => "Present", "Media tools" => "Image", "Text tools" => "Text",
        "Desktop utilities" => "Utilities", "Diagnostics" => "Check", "News" => "Notifications", _ => page
    };
    private DashboardTool[] DashboardTools()
    {
        var tools = new List<DashboardTool>
        {
            new("capture", "Region capture", "Capture tools", "Capture", "Select, edit, and share a screenshot.", () => { HideImmediatelyForCapture(); _ = controller.CaptureAsync(); }, () => controller.Settings.CaptureEnabled, "Capture"),
            new("record", "Screen recorder", "Capture tools", "Record", "Record a monitor or region to MP4.", controller.OpenScreenRecorder, () => controller.Settings.ScreenRecorderEnabled, "Utilities"),
            new("pin", "Pin screenshot", "Capture tools", "Pin", "Pin above applications", controller.PinLast, () => controller.LastCapture != null, "Capture"),
            new("guide", "Step-by-step guide", "Capture tools", "Image", "Turn screenshots into one numbered guide.", controller.OpenStepGuide, () => controller.Settings.CaptureEnabled, "Capture"),
            new("draw", "Screen drawing", "Presentation tools", "Pen", "Annotate over any application.", () => { Hide(); controller.ToggleDraw(); }, () => controller.Settings.DrawingEnabled, "Draw"),
            new("laser", "Laser pointer", "Presentation tools", "Laser", "Guide attention with a laser, spotlight, or frozen screen.", () => { Hide(); controller.TogglePresentation("Laser"); }, () => controller.Settings.LaserEnabled, "Laser pointer"),
            new("spotlight", "Cursor spotlight", "Presentation tools", "Spotlight", "Presentation aids", () => { Hide(); controller.TogglePresentation("Spotlight"); }, () => controller.Settings.SpotlightEnabled, "Cursor spotlight"),
            new("freeze", "Freeze frame", "Presentation tools", "Freeze", "Screen drawing", () => _ = controller.FreezeAsync(), () => controller.Settings.DrawingEnabled && controller.Settings.FreezeEnabled, "Freeze frame"),
            new("prompter", "Teleprompter", "Presentation tools", "Text", "Presentation aids", controller.OpenTeleprompter, () => controller.Settings.TeleprompterEnabled, "Utilities"),
            new("images", "Image tools", "Media tools", "Image", "Resize, rotate, mirror and convert images.", controller.OpenImageTools, () => controller.Settings.ImageToolsEnabled, "Utilities"),
            new("video", "Video editor", "Media tools", "Video", "Trim, cut, crop, rotate and export MP4.", controller.OpenVideoEditor, () => controller.Settings.VideoEditorEnabled, "Utilities"),
            new("color", "Screen eyedropper", "Media tools", "Eyedropper", "Pick color", () => _ = controller.PickScreenColorAsync(), () => controller.Settings.EyedropperEnabled, "Utilities"),
            new("ocr", "Scan screen text", "Text tools", "Text", "Recognize text (OCR)", () => { HideImmediatelyForCapture(); _ = controller.CaptureAsync(textOnly: true); }, () => controller.Settings.ScreenTextEnabled, "Utilities"),
            new("translate", "Local translation", "Text tools", "Translate", "Review, copy or translate recognized text.", controller.OpenTextToolsWindow, () => controller.Settings.TranslationEnabled || controller.Settings.ScreenTextEnabled, "Utilities"),
            new("qr", "QR codes", "Text tools", "QR", "Create a code from text or a link.", controller.OpenQrCodes, () => controller.Settings.QrCodesEnabled, "Utilities"),
            new("automation", "Desktop Automation", "Desktop utilities", "Utilities", "Build and run local desktop actions.", controller.OpenAutomation, () => true, "Utilities"),
            new("notes", "Floating notes", "Desktop utilities", "Notes", "Keep notes and checklists above your work.", controller.OpenFloatingNotes, () => controller.Settings.FloatingNotesEnabled, "Utilities"),
            new("files", "File shelf", "Desktop utilities", "Folder", "Collect files for dragging between apps.", controller.OpenFileShelf, () => controller.Settings.FileShelfEnabled, "Utilities"),
            new("audio", "Audio controls", "Desktop utilities", "Audio", "Adjust volume and mute for individual apps.", controller.OpenAudioControls, () => controller.Settings.AudioControlsEnabled, "Utilities"),
            new("wheel", "Quick actions wheel", "Desktop utilities", "Utilities", "Open wheel", () => controller.OpenQuickWheel(), () => controller.Settings.QuickWheelEnabled, "Utilities"),
            new("window", "Pin active window", "Desktop utilities", "Pin", controller.Settings.WindowPinShortcut, () => Navigate("Feature:window"), () => controller.Settings.WindowPinEnabled, "Utilities")
        };
        foreach (string aid in AidNames)
        {
            var name = aid;
            tools.Add(new("aid-" + name, name, "Presentation tools", name is "Countdown" or "Stopwatch" ? "Timer" : "Present", "Presentation aids", () => Navigate(name), () => true, name));
        }
        return tools.Select(tool => tool with
        {
            Settings = "Feature:" + tool.Id,
            Enabled = () => DesktopTools.Core.FeatureAvailability.IsAvailable(controller.Settings, tool.Id) && tool.Enabled()
        }).ToArray();
    }
    private void DashboardHeading(string text)
    {
        var label = Ui.Text(L.T(text), 18, true); label.Margin = new Thickness(0, 18, 0, 12); page.Children.Add(label);
    }
    private static string GroupDescription(string group) => group switch
    {
        "Capture tools" => "Screenshots, recording and pinned captures",
        "Presentation tools" => "Drawing, laser, spotlight and presentation aids",
        "Media tools" => "Edit images and video, remove backgrounds",
        "Text tools" => "Screen OCR, translation and QR codes",
        _ => "Notes, file shelf, audio and quick actions"
    };
    private void DashboardCategory(string? group)
    {
        var breadcrumb = new TextBlock { Margin = new Thickness(0, 0, 0, 14), VerticalAlignment = VerticalAlignment.Center, Tag = "category-breadcrumb" };
        var home = new System.Windows.Documents.Hyperlink { TextDecorations = null, Cursor = System.Windows.Input.Cursors.Hand };
        home.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Muted");
        home.Inlines.Add(new System.Windows.Documents.InlineUIContainer(Ui.Icon("Home", 15)) { BaselineAlignment = BaselineAlignment.Center });
        home.Inlines.Add(new System.Windows.Documents.Run("  " + L.T("Home"))); home.Click += (_, _) => Navigate("Home");
        System.Windows.Automation.AutomationProperties.SetName(home, L.T("Home")); breadcrumb.Inlines.Add(home);
        breadcrumb.Inlines.Add(new System.Windows.Documents.Run("   /   " + L.T(group ?? "Edit favorites")));
        breadcrumb.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); page.Children.Add(breadcrumb);
        PageBanner(group ?? "Edit favorites", group == null ? "Use the star beside a tool to pin it here." : GroupDescription(group), NavigationIcon(group ?? "Star"));
        if ((group == "Capture tools") && controller.HasLockedPins)
        {
            // A locked (click-through) screenshot cannot be clicked, so offer the way back here as well.
            var lockedNotice = new StackPanel();
            lockedNotice.Children.Add(Ui.Text(L.T("A pinned screenshot is locked and ignores the mouse."), 14, true));
            var lockedActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            lockedActions.Children.Add(Ui.ActionButton("Pin", L.T("Unlock"), () => { controller.UnlockPinnedImages(); Navigate("Capture tools"); }, ButtonKind.Primary));
            lockedActions.Children.Add(Ui.ActionButton("Close", L.T("Close screenshot"), () => { controller.ClosePinnedImages(); Navigate("Capture tools"); }));
            lockedNotice.Children.Add(lockedActions);
            page.Children.Add(Ui.Card(lockedNotice, 16));
        }
        var categoryRows = new List<FrameworkElement>();
        foreach (var tool in DashboardTools().Where(t => group == null || t.Group == group)) { var row = DashboardRow(tool, stateRefreshers); categoryRows.Add(row); page.Children.Add(row); }
        Motion.Stagger(categoryRows);
    }
    private FrameworkElement DashboardRow(DashboardTool tool, List<Action> refreshers)
    {
        var row = new Grid { Margin = new Thickness(0, 10, 0, 0) }; row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var launch = Ui.Button(L.T(tool.Title), tool.Launch); launch.Tag = "launch-" + tool.Id; launch.Padding = new Thickness(12, 10, 12, 10); launch.MinHeight = 72; launch.HorizontalContentAlignment = HorizontalAlignment.Stretch; Motion.HoverLift(launch, 1);
        var contents = new DockPanel(); var art = ToolArtwork(tool.Id, tool.Icon, 48, plain: true); art.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(art, Dock.Left); contents.Children.Add(art);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; text.Children.Add(Ui.Text(L.T(tool.Title), 14, true)); text.Children.Add(Ui.Text(L.T(tool.Detail), 12, muted: true)); contents.Children.Add(text); launch.Content = contents;
        row.Children.Add(launch);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        void Refresh() => launch.IsEnabled = tool.Enabled();
        refreshers.Add(Refresh);
        Refresh();
        controls.Children.Add(Ui.IconButton("Settings", L.T("Feature settings") + ": " + L.T(tool.Title), () => Navigate(tool.Settings)));
        var favorite = Ui.IconButton("Star", L.T("Pin or unpin tool") + ": " + L.T(tool.Title), () => { }); favorite.Tag = "favorite-" + tool.Id;
        void Mark() { favorite.SetResourceReference(BackgroundProperty, controller.Settings.HomeFavorites.Contains(tool.Id) ? "Selected" : "Surface"); }
        favorite.Click += (_, _) => { var ids = controller.Settings.HomeFavorites.ToList(); if (!ids.Remove(tool.Id)) { if (ids.Count == 8) ids.RemoveAt(0); ids.Add(tool.Id); } Change(s => s.HomeFavorites = ids.ToArray()); Mark(); }; Mark(); controls.Children.Add(favorite);
        Grid.SetColumn(controls, 1); row.Children.Add(controls); return row;
    }
    private static FrameworkElement DashboardArt(string icon, double size)
    {
        var glyph = Ui.Icon(icon, size * .38);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent");
        var tile = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * .24),
            BorderThickness = new Thickness(1), Child = glyph, IsHitTestVisible = false
        };
        tile.SetResourceReference(Border.BackgroundProperty, "Selected");
        tile.SetResourceReference(Border.BorderBrushProperty, "GlassRim");
        return tile;
    }
}
