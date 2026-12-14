using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal interface IUnsavedWork
{
    bool HasUnsavedChanges { get; }
    Task<bool> SaveCopyAsync(Window owner);
}

internal sealed class SaveBeforeDisableDialog : Window
{
    internal bool Saved { get; private set; }
    private bool saving;
    internal SaveBeforeDisableDialog(Func<Task<bool>> save)
    {
        Title = L.T("Save changes"); Width = 420; SizeToContent = SizeToContent.Height; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;

        var body = new StackPanel();
        var message = DialogPresentation.FocusDescription(L.T("Save a copy before disabling this editor. Cancel keeps your work open."));
        message.LineHeight = 21;
        body.Children.Add(message);
        var error = Ui.Text("", 13);
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
        var errorRow = new DockPanel();
        var symbol = DialogPresentation.Symbol("Error", 32, "Danger");
        symbol.Margin = new Thickness(0, 0, 10, 0);
        symbol.VerticalAlignment = VerticalAlignment.Top;
        errorRow.Children.Add(symbol); errorRow.Children.Add(error);
        var problem = DialogPresentation.Panel(errorRow, new Thickness(12), "Field", "Danger");
        problem.Margin = new Thickness(0, 12, 0, 0);
        problem.Visibility = Visibility.Collapsed;
        body.Children.Add(problem);
        var cancel = Ui.Button(L.T("Cancel"), Close); cancel.IsCancel = true; cancel.IsDefault = true;
        var confirm = Ui.ActionButton("Save", L.T("Save copy"), () => { }, ButtonKind.Primary);
        confirm.Name = "SaveBeforeDisable"; confirm.Margin = new Thickness(0);
        confirm.Click += async (_, _) =>
        {
            if (saving) return;
            problem.Visibility = Visibility.Collapsed;
            saving = true; confirm.IsEnabled = cancel.IsEnabled = false;
            try { Saved = await save(); }
            catch (Exception ex)
            {
                error.Text = ex.Message;
                problem.Visibility = Visibility.Visible;
                UIElementAutomationPeer.FromElement(error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            finally { saving = false; confirm.IsEnabled = cancel.IsEnabled = true; }
            if (Saved) Close();
            else cancel.Focus();
        };
        Content = DialogPresentation.FocusCard(this, Title, "Save", body, cancel, confirm);
        Closing += (_, e) => e.Cancel = saving;
        Loaded += (_, _) => cancel.Focus();
    }
    internal static bool Prepare(Window window)
    {
        if (window is not IUnsavedWork { HasUnsavedChanges: true } work) return true;
        var owner = window is ToolWorkspaceWindow tool ? tool.WorkspaceOwner : window;
        owner.Show(); owner.Activate();
        SaveBeforeDisableDialog? dialog = null;
        dialog = new SaveBeforeDisableDialog(() => work.SaveCopyAsync(dialog!)) { Owner = owner };
        dialog.ShowDialog(); return dialog.Saved && !work.HasUnsavedChanges;
    }
}
