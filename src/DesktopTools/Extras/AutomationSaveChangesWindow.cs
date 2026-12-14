using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using DesktopTools.Localization;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal enum AutomationSaveChoice { Cancel, Saved, Discard }

internal sealed class AutomationSaveChangesWindow : Window
{
    internal AutomationSaveChoice Choice { get; private set; }
    private bool saving;
    internal AutomationSaveChangesWindow(Func<string?> save, string? documentName = null)
    {
        Title = L.T("Save changes"); MinWidth = 300; MaxWidth = 620; MaxHeight = 520;
        SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;

        bool document = documentName != null;
        string heading = !string.IsNullOrWhiteSpace(documentName) ? L.F($"Save changes to {documentName}?") : Title;
        var body = new StackPanel();
        body.Children.Add(DialogPresentation.FocusDescription(document
            ? L.T("Your edits will be lost if you close this file without saving.")
            : L.T("Save automation before closing?")));
        var error = Ui.Text("", 13);
        var errorBox = DialogPresentation.Panel(error, new Thickness(12), "Field", "Danger");
        errorBox.Margin = new Thickness(0, 12, 0, 0);
        errorBox.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(errorBox, AutomationLiveSetting.Assertive);
        body.Children.Add(errorBox);
        void ShowError(string failure)
        {
            error.Text = failure;
            AutomationProperties.SetName(errorBox, failure);
            errorBox.Visibility = Visibility.Visible;
            Motion.Transition(errorBox);
        }

        var cancel = Ui.Button(L.T("Cancel"), Close, ButtonKind.Ghost); cancel.Name = "CancelAutomationSave"; cancel.IsCancel = true;
        var discard = Ui.Button(L.T("Don't save"), () => { Choice = AutomationSaveChoice.Discard; Close(); }); discard.Name = "DiscardAutomationSave";
        var confirm = Ui.Button(L.T("Save"), () => { }, true);
        confirm.Name = "SaveAutomationChanges"; confirm.IsDefault = true; confirm.Margin = new Thickness(0);
        confirm.Click += (_, _) =>
        {
            if (saving) return;
            saving = true;
            confirm.IsEnabled = cancel.IsEnabled = discard.IsEnabled = false;
            try
            {
                string? failure = save();
                if (failure == null) Choice = AutomationSaveChoice.Saved;
                else ShowError(failure);
            }
            catch (Exception e) { ShowError(e.Message); }
            finally
            {
                saving = false;
                confirm.IsEnabled = cancel.IsEnabled = discard.IsEnabled = true;
            }
            if (Choice == AutomationSaveChoice.Saved) Close();
        };
        Content = DialogPresentation.FocusCard(this, heading, "Save", body, cancel, discard, confirm);
        Closing += (_, e) => e.Cancel = saving;
        Loaded += (_, _) => confirm.Focus();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !saving) { e.Handled = true; Close(); } };
    }
}
