using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private Grid? modalRoot;
    private readonly List<FrameworkElement> modalLayers = [];
    internal bool HasModal => modalLayers.Count != 0;

    internal void ShowEmbeddedDialog(Window dialog, bool wait = false)
    {
        DismissFeedback(immediate: true);
        if (modalRoot == null)
        {
            var shell = (UIElement)Content;
            Content = null;
            // ClipContent now tracks the outer grid. Keeping the old shell clip
            // would crop Home to the window size at the first dialog opening.
            shell.ClearValue(UIElement.ClipProperty);
            modalRoot = new Grid(); modalRoot.Children.Add(shell); Content = modalRoot;
            modalRoot.SizeChanged += (_, _) => UtilityWindowChrome.ClipContent(this);
        }
        var previous = modalLayers.LastOrDefault() ?? (FrameworkElement)modalRoot.Children[0];
        var previousFocus = Keyboard.FocusedElement;
        previous.IsEnabled = false;
        var layer = new Grid { Tag = "app-modal" };
        if (SystemParameters.HighContrast) layer.SetResourceReference(Panel.BackgroundProperty, SystemColors.WindowBrushKey);
        else
        {
            var shade = new SolidColorBrush(Color.FromArgb(153, 0, 0, 0));
            layer.Background = shade;
            Motion.ModalBackdropEnter(shade);
        }
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(layer, true);
        var content = (FrameworkElement)dialog.Content;
        dialog.Content = null;
        content.Margin = new Thickness(28);
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = VerticalAlignment.Center;
        void SizeDialog(object? sender, SizeChangedEventArgs? args)
        {
            content.MaxWidth = Math.Max(1, ActualWidth - 56);
            if (double.IsFinite(dialog.Width)) content.Width = Math.Min(dialog.Width, content.MaxWidth);
            content.MaxHeight = Math.Max(1, ActualHeight - 76);
            if (dialog.SizeToContent == SizeToContent.Manual) content.Height = Math.Min(dialog.Height, content.MaxHeight);
        }
        SizeDialog(null, null); SizeChanged += SizeDialog;
        layer.Children.Add(content); modalRoot.Children.Add(layer); modalLayers.Add(layer);
        Motion.ModalEntrance(content);
        controller.RefreshModalInput();
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(layer, KeyboardNavigationMode.Cycle);
        dialog.Owner = this;
        DesktopTools.Presentation.WindowDismissal.Attach(dialog, () => Motion.Enabled, layer,
            DesktopTools.Presentation.WindowDismissStyle.Modal, () => Motion.DurationScale, () => Motion.AllowTransform);
        var frame = new DispatcherFrame();
        void OnOwnerVisibility(object sender, DependencyPropertyChangedEventArgs args) { if (!IsVisible) dialog.Close(); }
        IsVisibleChanged += OnOwnerVisibility;
        dialog.Closed += (_, _) =>
        {
            SizeChanged -= SizeDialog; IsVisibleChanged -= OnOwnerVisibility;
            modalRoot.Children.Remove(layer); modalLayers.Remove(layer);
            controller.RefreshModalInput();
            previous.IsEnabled = true;
            if (previousFocus is UIElement { IsVisible: true, IsEnabled: true } focus) Keyboard.Focus(focus);
            frame.Continue = false;
            Dispatcher.InvokeAsync(TryIntroduceWinterEffects, DispatcherPriority.ApplicationIdle);
        };
        layer.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource != layer || modalLayers.LastOrDefault() != layer ||
                dialog is SetupWindow { FirstRun: true }) return;
            e.Handled = true;
            dialog.Close();
        };
        layer.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            if (dialog is SetupWindow setup && setup.TryLeaveSetupSidebar()) return;
            dialog.Close();
        };
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (modalLayers.LastOrDefault() != layer || layer.IsKeyboardFocusWithin) return;
            content.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }));
        if (wait) Dispatcher.PushFrame(frame);
    }
}
