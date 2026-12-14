using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.Presentation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopTools.UI;

internal sealed class TrayMenuPopup : Window
{
    private readonly List<UIElement> lockedPinActions = [];
    private readonly List<Button> actions = [];
    private readonly Border card;
    private readonly Func<bool>? hasLockedPins;
    internal FrameworkElement Child => card;
    internal bool IsOpen
    {
        get => IsVisible && !WindowDismissal.IsDismissing(this);
        set
        {
            if (value) Open();
            else Dismiss();
        }
    }

    internal TrayMenuPopup(Action open, Action recorder, Action pinScreenshot, Action quickActions, Action quit,
        Action? unlockPins = null, Action? closePins = null, Func<bool>? hasLockedPins = null)
    {
        this.hasLockedPins = hasLockedPins;
        Title = "DesktopTools";
        Width = 268;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Transparent;

        var content = new StackPanel();
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(3, 1, 0, 12) };
        title.Children.Add(Ui.AppIcon(26));
        var name = Ui.Text("DesktopTools", 15, true); name.VerticalAlignment = VerticalAlignment.Center;
        name.Margin = new Thickness(9, 0, 0, 0); title.Children.Add(name); content.Children.Add(title);

        AddAction("Home", "Open DesktopTools", open, true);
        AddAction("Record", "Screen recorder", recorder);
        AddAction("Pin", "Pin screenshot", pinScreenshot);
        if (unlockPins != null) lockedPinActions.Add(AddAction("Pin", "Unlock pinned screenshots", unlockPins, accent: true));
        if (closePins != null) lockedPinActions.Add(AddAction("Close", "Close pinned screenshots", closePins));
        AddAction("More", "Quick actions", quickActions);

        var divider = new Border { Height = 1, Margin = new Thickness(4, 9, 4, 8) };
        divider.SetResourceReference(Border.BackgroundProperty, "Stroke"); content.Children.Add(divider);
        AddAction("Close", "Quit", quit, immediate: true);

        card = new Border { Child = content, Padding = new Thickness(10), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "Card");
        card.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        Content = card;
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        Deactivated += (_, _) => Dismiss();
        Closed += (_, _) => ReleasePointer();
        PreviewKeyDown += OnKeyDown;
        card.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent,
            new MouseButtonEventHandler((_, _) => Dismiss()), handledEventsToo: true);
        card.PreviewMouseUp += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(CapturePointer));
        foreach (var action in lockedPinActions) action.Visibility = Visibility.Collapsed;

        Button AddAction(string icon, string label, Action action, bool primary = false, bool accent = false, bool immediate = false)
        {
            var button = Ui.Button(L.T(label), () =>
            {
                if (!IsOpen) return;
                // Quit can start WPF shutdown before another animation frame is drawn.
                if (immediate)
                {
                    using (WindowDismissal.Suppress()) Dismiss();
                }
                else Dismiss();
                Application.Current.Dispatcher.BeginInvoke(action);
            }, primary);
            button.Content = Ui.IconLabel(icon, L.T(label), 17, primary);
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Margin = new Thickness(0, 2, 0, 2);
            button.MinHeight = 39;
            if (accent) { button.SetResourceReference(Control.BackgroundProperty, "Selected"); button.SetResourceReference(Control.BorderBrushProperty, "Accent"); }
            content.Children.Add(button);
            actions.Add(button);
            return button;
        }
    }

    private void Open()
    {
        if (IsOpen) return;
        var pinVisibility = hasLockedPins?.Invoke() == true ? Visibility.Visible : Visibility.Collapsed;
        foreach (var action in lockedPinActions) action.Visibility = pinVisibility;
        bool above = PositionAtTray();
        WindowDismissal.Cancel(this);
        if (!IsVisible) Show();
        Activate();
        NativeWindowService.RestoreForeground(new WindowInteropHelper(this).Handle);
        Ui.ExcludePopup(card, this);
        Motion.PopupEntrance(card, above);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!IsOpen) return;
            actions[0].Focus();
            CapturePointer();
        }));
    }

    private bool PositionAtTray()
    {
        if (!NativeMethods.GetCursorPos(out var cursor)) return true;
        try
        {
            var monitor = MonitorService.GetCurrent();
            var work = monitor.WorkingArea;
            card.Measure(new Size(Width, double.PositiveInfinity));
            double width = Width * monitor.ScaleX;
            double height = card.DesiredSize.Height * monitor.ScaleY;
            double x = Math.Clamp(cursor.X - width + 10, work.Left, Math.Max(work.Left, work.Right - width));
            double above = cursor.Y - height - 8;
            double y = Math.Clamp(above < work.Top ? cursor.Y + 8 : above, work.Top, Math.Max(work.Top, work.Bottom - height));
            var handle = new WindowInteropHelper(this).EnsureHandle();
            NativeMethods.SetWindowPos(handle, 0, (int)x, (int)y, 0, 0, 0x0001 | 0x0004 | 0x0010);
            return y < cursor.Y;
        }
        catch (System.ComponentModel.Win32Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        return true;
    }

    private void Dismiss()
    {
        if (!IsOpen) return;
        WindowDismissal.Hide(this, () => Motion.Enabled);
        ReleasePointer();
    }

    private void CapturePointer()
    {
        if (IsOpen && IsActive && Mouse.Captured == null) Mouse.Capture(card, CaptureMode.SubTree);
    }

    private void ReleasePointer()
    {
        if (Mouse.Captured == card || (Mouse.Captured is Button button && actions.Contains(button)))
            Mouse.Capture(null);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (!IsOpen) { e.Handled = true; return; }
        if (e.Key == Key.Escape)
        {
            Dismiss();
            e.Handled = true;
            return;
        }
        if (e.Key is not (Key.Home or Key.End or Key.Up or Key.Down)) return;
        var visible = actions.Where(button => button.IsVisible && button.IsEnabled).ToList();
        int current = visible.IndexOf(Keyboard.FocusedElement as Button ?? actions[0]);
        int next = e.Key switch
        {
            Key.Home => 0,
            Key.End => visible.Count - 1,
            Key.Up => (current < 0 ? visible.Count - 1 : (current + visible.Count - 1) % visible.Count),
            _ => (current + 1) % visible.Count
        };
        visible[next].Focus();
        e.Handled = true;
    }
}
