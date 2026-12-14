using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopTools.Localization;
using DesktopTools.Native;

namespace DesktopTools.UI;

/// <summary>Explicit confirmation; closing, Escape and default Enter all cancel.</summary>
internal sealed class ConfirmationDialog : Window
{
    internal bool Accepted { get; private set; }
    internal ConfirmationDialog(string title, string message, string confirmLabel, string icon = "Warning", string? actionIcon = null)
    {
        Title = title; Width = 420; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var content = new StackPanel();
        var description = DialogPresentation.FocusDescription(message);
        content.Children.Add(description);
        var cancel = Ui.Button(L.T("Cancel"), Close);
        cancel.Name = "CancelConfirmation"; cancel.IsCancel = true; cancel.IsDefault = true;
        var confirm = Ui.Button(confirmLabel, () => { Accepted = true; Close(); }, true);
        if (actionIcon != null) confirm.Content = Ui.IconLabel(actionIcon, confirmLabel, primary: true);
        confirm.Name = "AcceptConfirmation";
        Content = DialogPresentation.FocusCard(this, title, icon, content, cancel, confirm);
        SourceInitialized += (_, _) => NativeWindowService.TryExcludeFromCapture(this, true, out _);
        Loaded += (_, _) => cancel.Focus();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
    }

    internal static bool Ask(Window owner, string title, string message, string confirmLabel)
    {
        var previousFocus = Keyboard.FocusedElement;
        var dialog = new ConfirmationDialog(title, message, confirmLabel) { Owner = owner };
        try { dialog.ShowDialog(); return dialog.Accepted; }
        finally { if (previousFocus is UIElement { IsVisible: true, IsEnabled: true } element) element.Focus(); }
    }
}
