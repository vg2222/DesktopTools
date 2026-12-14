using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;

namespace DesktopTools.UI;

internal sealed partial class SetupWindow : Window
{
    private static readonly string[] Steps = ["Appearance", "Tools", "Shortcuts", "Markdown", "Ready"];
    private readonly AppController controller;
    private StackPanel content = new();
    private readonly Grid steps = new();
    private readonly Grid body = new();
    private readonly Grid pageHost = new() { ClipToBounds = true };
    private readonly ScrollViewer scroll;
    private readonly Button back, next;
    private readonly SetupFinishVisual finishVisual = new();
    private readonly ControlTemplate finishActionTemplate;
    private FrameworkElement? firstRunPage;
    internal bool FirstRun { get; }
    internal bool PreviewFinish { get; init; }
    private bool finishing;
    private int renderedStep = -1;
    private Action? cancelEntrance;
    internal SetupWindow(AppController controller, bool firstRun = false)
    {
        this.controller = controller;
        ContourBorder.SetProfile(this, controller.Settings.CornerStyle);
        FirstRun = firstRun;
        if (firstRun) RoundedWindowRegion.SetProfile(this, controller.Settings.CornerStyle);
        Title = L.T("Initial setup");
        if (!FirstRun) Motion.WindowEntrance(this);
        WindowStyle = WindowStyle.None; Background = Brushes.Transparent;
        pageHost.VerticalAlignment = VerticalAlignment.Center;
        scroll = new ScrollViewer { Content = pageHost, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SmoothScroll.Enable(scroll); body.Children.Add(scroll);
        back = Ui.Button(L.T("Back"), () => _ = MoveAsync(-1), ButtonKind.Ghost); back.Tag = "setup-back";
        next = Ui.Button(L.T("Next"), () => _ = MoveAsync(1), true); next.Tag = "setup-next"; next.MinWidth = 116;
        next.IsDefault = true;
        next.Margin = new Thickness(0);
        var hitArea = new FrameworkElementFactory(typeof(Border));
        hitArea.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        hitArea.AppendChild(presenter);
        finishActionTemplate = new ControlTemplate(typeof(Button)) { VisualTree = hitArea };
        next.IsKeyboardFocusedChanged += (_, e) => finishVisual.SetKeyboardFocus((bool)e.NewValue);
        Content = BuildLayout();
        RenderStep();
    }
    private async Task MoveAsync(int direction)
    {
        if (finishing) return;
        if (TryLeaveSetupSidebar()) return;
        int step = controller.Settings.Setup.Step;
        if (step == 4 && direction > 0)
        {
            if (!PreviewFinish && !controller.UpdateSettings(s =>
                {
                    s.Setup.Status = SetupStatus.Completed;
                    s.UpgradeSetupRequired = false;
                    // The ready screen already includes the privacy warning and sharing controls.
                    s.SharingWelcomeSeen = true;
                })) return;
            finishing = true;
            if (FirstRun && Content is Grid surface && firstRunPage is { } page)
            {
                UpdateLayout();
                body.IsHitTestVisible = footer.IsHitTestVisible = false;
                next.IsDefault = false;
                AutomationProperties.SetName(next, L.T("Opening…"));
                await GlassSuccessEffect.PlaySetupAsync(surface, page, finishVisual);
                if (!IsVisible) return;
                if (PreviewFinish)
                {
                    finishing = false;
                    body.IsHitTestVisible = footer.IsHitTestVisible = true;
                    next.IsDefault = true;
                    AutomationProperties.SetName(next, L.T("Open DesktopTools"));
                    next.Focus();
                    return;
                }
                controller.RevealHomeFromSetup(this);
            }
            Close();
            return;
        }
        if (controller.UpdateSettings(s => s.Setup.Step = Math.Clamp(step + direction, 0, 4))) RenderStep(direction);
    }
    private void Change(Action<AppSettings> change)
    {
        if (!controller.UpdateSettings(change)) RenderStep();
    }

    private void RenderStep(int direction = 0)
    {
        int step = controller.Settings.Setup.Step; var s = controller.Settings;
        bool pageChanged = renderedStep >= 0 && step != renderedStep;
        cancelEntrance?.Invoke();
        cancelEntrance = null;
        pageHost.Children.Clear();
        if (pageChanged) content = new StackPanel();
        else content.Children.Clear();
        renderedStep = step;
        pageHost.VerticalAlignment = step == 4 ? VerticalAlignment.Center : VerticalAlignment.Top;
        content.Margin = step == 4 ? new Thickness(0) : new Thickness(2, 4, 12, 12);
        next.MinHeight = step == 4 ? 48 : 38;
        RenderProgress(step);
        back.Visibility = step > 0 ? Visibility.Visible : Visibility.Collapsed;
        bool restoreFocus = next.IsKeyboardFocused;
        if (step == 4)
        {
            finishSlot.Child = null;
            navigation.Children.Remove(next);
            finishSlot = new Border { Child = next, HorizontalAlignment = HorizontalAlignment.Center };
        }
        else if (finishSlot.Child == next)
        {
            finishSlot.Child = null;
            navigation.Children.Add(next);
        }
        next.IsDefault = true;
        string actionLabel = L.T(step == 4 ? "Open DesktopTools" : "Next");
        if (step == 4) next.Template = finishActionTemplate;
        else next.ClearValue(Control.TemplateProperty);
        next.Content = step == 4 ? finishVisual : FooterAction(actionLabel, true);
        back.Margin = step == 4 ? new Thickness(0) : new Thickness(0, 0, 12, 0);
        AutomationProperties.SetName(next, actionLabel);
        if (step != 4)
        {
            string title = step switch { 0 => "Make DesktopTools yours", 1 => "Explore your tools", 3 => "Try the Markdown editor", _ => "Your keyboard, your shortcuts" };
            var heading = Ui.Text(L.T(title), FirstRun ? 32 : 27, true);
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
            content.Children.Add(heading);
            var description = Ui.Text(L.T(step switch
            {
                0 => "Try a theme and see it change right here.",
                1 => "All tools are ready to open. None starts automatically; choose shortcuts on the next page.",
                3 => "Edit the example to see your changes in the preview. You can also open .txt and .log files.",
                _ => "Default shortcuts are on. Extra shortcuts are off until you enable them. Click any key combination to change it."
            }), 14, muted: true);
            description.Margin = new Thickness(0, 8, 0, 18);
            content.Children.Add(description);
        }
        if (step == 0)
        {
            content.Children.Add(Ui.Row(L.T("Interface language"), L.T("DesktopTools restarts automatically to apply the new language."),
                Ui.Choice(L.LanguageNames, L.LanguageNames[Array.IndexOf(L.Languages, s.Language)],
                    async name =>
                    {
                        if (!await controller.ChangeLanguageAsync(L.Languages[Array.IndexOf(L.LanguageNames, name)])) RenderStep();
                    }, translate: false)));
            content.Children.Insert(2, ThemeChoices());
            content.Children.Insert(3, PaletteChoices());
            content.Children.Insert(4, CornerPicker.CreateRow(controller));
            var customize = Ui.ActionButton("Pen", L.T("Edit"), EditSetupSidebar);
            sidebarButton = customize;
            customize.Tag = "setup-sidebar";
            customize.Margin = new Thickness(8, 0, 0, 0);
            customize.Visibility = s.NavigationLayout == "Left sidebar" ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(customize, L.T("Edit") + " · " + L.T("Left sidebar"));
            var layout = new StackPanel { Orientation = Orientation.Horizontal };
            layout.Children.Add(Ui.Choice(new[] { "Left sidebar", "Top bar" }, s.NavigationLayout, value =>
            {
                Change(x => x.NavigationLayout = value);
                customize.Visibility = controller.Settings.NavigationLayout == "Left sidebar" ? Visibility.Visible : Visibility.Collapsed;
            }));
            layout.Children.Add(customize);
            content.Children.Add(Ui.Row(L.T("Navigation layout"), null, layout));
            content.Children.Add(Ui.Row(L.T("Transparency"), L.T("Let a little desktop color show through floating windows."), Ui.Toggle(s.Transparency, value => Change(x => x.Transparency = value))));
            content.Children.Add(Ui.Row(L.T("Animations"), L.T("Smooth transitions when you open tools and change settings."), Ui.Toggle(s.Animations, value => Change(x => x.Animations = value))));
            content.Children.Add(Ui.Row(L.T("Start at login"), L.T("Keep your tools and shortcuts ready after you sign in."), Ui.Toggle(s.StartAtLogin, value => Change(x => x.StartAtLogin = value))));
        }
        else if (step == 1)
        {
            BuildTools();
        }
        else if (step == 2)
        {
            var availability = ShortcutCatalogView.AvailabilityNotice(controller, () => RenderStep());
            if (availability is not null) content.Children.Add(availability);
            BuildShortcuts();
        }
        else if (step == 3) BuildMarkdown();
        else
        {
            BuildReady();
        }
        SmoothScroll.ScrollToOffset(scroll, 0);
        pageHost.Children.Add(content);
        if (pageChanged && step == 4) RevealReady();
        else if (pageChanged) cancelEntrance = Motion.PresentPage(content, backwards: direction < 0, rapid: false);
        if (restoreFocus) next.Focus();
    }
    private static string FeatureIcon(string id) => id switch
    {
        "record" => "Monitor", "draw" => "Draw", "laser" => "Laser", "spotlight" => "Spotlight",
        "freeze" => "Freeze", "qr" => "QR", "notes" => "Notes", "prompter" => "Prompter", "audio" => "Audio",
        "images" => "Image", "video" => "Video", "color" => "Eyedropper", "files" => "Folder",
        "translate" => "Translate", "ocr" => "ScanText", "wheel" => "Utilities", "window" => "Pin",
        "aid-Click indicators" => "Click", "aid-Shortcut display" => "Shortcuts", "aid-Stopwatch" or "aid-Countdown" => "Timer",
        "aid-Screen ruler" => "Ruler", "aid-Screen blackout" => "Background", _ => "Capture"
    };
    private static string FeatureTitle(string id) => id switch
    {
        "capture" => "Region capture", "record" => "Screen recorder", "draw" => "Screen drawing", "laser" => "Laser pointer", "spotlight" => "Cursor spotlight",
        "freeze" => "Freeze frame", "prompter" => "Teleprompter", "images" => "Image tools", "video" => "Video editor", "color" => "Screen eyedropper",
        "ocr" => "Scan screen text", "translate" => "Local translation", "qr" => "QR codes", "notes" => "Floating notes", "files" => "File shelf",
        "audio" => "Audio controls", "wheel" => "Quick actions wheel", "window" => "Pin active window", _ => id.StartsWith("aid-", StringComparison.Ordinal) ? id[4..] : id
    };
    private static string FeatureDescription(string id) => id switch
    {
        "capture" => "Select, edit, and share a screenshot.", "record" => "Record a monitor or region to MP4.",
        "draw" => "Annotate over any application.", "images" => "Resize, rotate, mirror and convert images.",
        "video" => "Trim, cut, crop, rotate and export MP4.", "color" => "Pick a desktop pixel and copy HEX or RGB.",
        "ocr" => "Recognize a selected screen area without saving a screenshot.", "translate" => "Translate locally with offline language packs.",
        "qr" => "Create a code from text or a link.", "notes" => "Keep notes and checklists above your work.",
        "files" => "Collect files for dragging between apps.", "audio" => "Adjust volume and mute for individual apps.",
        "wheel" => "Hold the shortcut, point to an action, then release. Escape or the center cancels.",
        "prompter" => "Floating script with playback and adjustable speed.", "window" => "Focus any application window and use the shortcut to pin or unpin it.",
        "freeze" => "Annotate a still image; applications keep running underneath.", _ => "Guide attention with a laser, spotlight, or frozen screen."
    };
}
