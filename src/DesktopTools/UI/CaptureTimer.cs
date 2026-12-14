using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Core;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed class CaptureTimer : StackPanel
{
    private readonly Button trigger;
    private readonly TextBlock value = Ui.Text("", 12, true);
    private readonly RotateTransform arrow = new(90);
    private readonly List<Button> presets = [];
    private bool opensUp;
    internal Border Options { get; }
    internal int Seconds { get; private set; }

    internal CaptureTimer(int initial)
    {
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        var divider = new Border { Width = 1, Height = 21, Margin = new Thickness(8, 0, 8, 0) };
        divider.SetResourceReference(Border.BackgroundProperty, "Divider");
        Children.Add(divider);

        var face = new StackPanel { Orientation = Orientation.Horizontal };
        face.Children.Add(Ui.Icon("Timer", 18));
        var title = Ui.Text(L.T("Timer"), 13, true);
        title.Margin = new Thickness(8, 0, 8, 0);
        face.Children.Add(title);
        value.TextAlignment = TextAlignment.Center;
        value.SetResourceReference(TextBlock.ForegroundProperty, "AccentText");
        var badge = new Border
        {
            Child = value, MinWidth = 34, Padding = new Thickness(7, 3, 7, 3),
            CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center
        };
        badge.SetResourceReference(Border.BackgroundProperty, "Accent");
        face.Children.Add(badge);
        var chevron = Ui.Icon("Chevron", 14);
        chevron.Margin = new Thickness(10, 0, 0, 0);
        chevron.RenderTransformOrigin = new Point(.5, .5);
        chevron.RenderTransform = arrow;
        face.Children.Add(chevron);
        trigger = Ui.Button(L.T("Timer"), Toggle, ButtonKind.Ghost);
        trigger.Name = "CaptureTimerTrigger";
        trigger.Content = face;
        Ui.SetGlyph(trigger, null);
        trigger.Padding = new Thickness(9, 4, 9, 4);
        trigger.Margin = new Thickness(2);
        Ui.Tip(trigger, L.T("Capture delay"));
        Children.Add(trigger);

        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (int seconds in AppSettings.CaptureDelays)
        {
            var button = Ui.Button(Label(seconds), () => { SelectDelay(seconds); CloseOptions(); });
            button.Tag = seconds;
            button.MinWidth = 53;
            button.MinHeight = 34;
            button.Padding = new Thickness(10, 5, 10, 5);
            button.Margin = new Thickness(2, 0, 2, 0);
            DesignTokens.SetButtonRadius(button, new CornerRadius(10));
            Ui.SetGlyph(button, null);
            choices.Children.Add(button);
            presets.Add(button);
        }
        Options = Ui.Card(choices, 6);
        Options.Name = "CaptureTimerOptions";
        Options.Visibility = Visibility.Collapsed;
        Options.HorizontalAlignment = HorizontalAlignment.Right;
        Options.Margin = new Thickness(0, 8, 0, 0);
        Options.Cursor = Cursors.Arrow;
        KeyboardNavigation.SetDirectionalNavigation(choices, KeyboardNavigationMode.Cycle);
        Options.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (!Options.IsKeyboardFocusWithin && !trigger.IsKeyboardFocused) CloseOptions(false);
        };
        trigger.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Down && !(opensUp && e.Key == Key.Up)) return;
            e.Handled = true;
            OpenOptions();
        };
        SelectDelay(AppSettings.CaptureDelays.Contains(initial) ? initial : 0);
    }

    private static string Label(int seconds) => seconds == 0 ? L.T("Off") : L.F($"{seconds}s");

    private void SelectDelay(int seconds)
    {
        Seconds = seconds;
        value.Text = Label(seconds);
        if (value.IsVisible) Motion.Transition(value);
        AutomationProperties.SetName(trigger, L.T("Capture delay") + " · " + value.Text);
        foreach (var button in presets)
        {
            bool selected = (int)button.Tag == seconds;
            button.SetResourceReference(Button.BackgroundProperty, selected ? "Accent" : "Field");
            button.SetResourceReference(Button.ForegroundProperty, selected ? "AccentText" : "Text");
            AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
        }
    }

    internal void SetOpensUp(bool above)
    {
        CloseOptions(false);
        opensUp = above;
        Options.Margin = above ? new Thickness(0, 0, 0, 8) : new Thickness(0, 8, 0, 0);
        arrow.BeginAnimation(RotateTransform.AngleProperty, null);
        arrow.Angle = above ? 270 : 90;
    }

    private void Toggle()
    {
        if (!CloseOptions()) OpenOptions();
    }

    private void OpenOptions()
    {
        Options.Visibility = Visibility.Visible;
        Motion.PopupEntrance(Options);
        Motion.Retarget(arrow, RotateTransform.AngleProperty, opensUp ? 90 : 270, Motion.IndicatorDuration, Motion.Enabled && Motion.AllowTransform);
        presets.Single(b => (int)b.Tag == Seconds).Focus();
    }

    internal bool CloseOptions(bool restoreFocus = true)
    {
        if (Options.Visibility != Visibility.Visible) return false;
        Options.Visibility = Visibility.Collapsed;
        Motion.Retarget(arrow, RotateTransform.AngleProperty, opensUp ? 270 : 90, Motion.IndicatorDuration, Motion.Enabled && Motion.AllowTransform);
        if (restoreFocus) trigger.Focus();
        return true;
    }
}
