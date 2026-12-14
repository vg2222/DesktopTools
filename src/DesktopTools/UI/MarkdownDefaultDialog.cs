using System.Diagnostics;
using System.Windows;
using DesktopTools.Localization;
using DesktopTools.Native;

namespace DesktopTools.UI;

internal static class MarkdownDefaultDialog
{
    internal static void ChooseDefault(Window owner)
    {
        if (owner is DesktopTools.Extras.TextDocumentWindow && MarkdownAssociation.IsDefault()) return;
        var title = L.T("Default app for .md files");
        var prompt = new ConfirmationDialog(L.T("Open .md files in DesktopTools?"),
            L.T("Set DesktopTools as your default Markdown app in Windows Settings."), L.T("Open Settings"), "File") { Owner = owner };
        prompt.ShowDialog();
        if (!prompt.Accepted) return;
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.Equals(Path.GetFileName(exe), "DesktopTools.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            MarkdownRegistration.Register(exe!);
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=DesktopTools") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Security.SecurityException)
        {
            MessageBox.Show(owner, L.T("Could not open Windows Settings."), title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
