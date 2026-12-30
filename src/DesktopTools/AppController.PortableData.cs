using System.IO;
using System.Windows;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.UI;

namespace DesktopTools;

internal sealed partial class AppController
{
    private string? importArchive;

    private static string DataRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools");

    internal void RequestSettingsExport(Window owner)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = L.T("Export settings"), Filter = L.T("DesktopTools data") + " (*.zip)|*.zip", DefaultExt = ".zip", AddExtension = true, OverwritePrompt = true,
            FileName = $"DesktopTools-data-{DateTime.Now:yyyyMMdd}.zip"
        };
        if (dialog.ShowDialog(owner) == true) TryExportSettings(dialog.FileName, DataRoot);
    }

    internal bool TryExportSettings(string zipPath, string dataRoot)
    {
        if (!TrySaveNotes()) return false;
        try
        {
            PortableData.Export(dataRoot, zipPath, typeof(AppController).Assembly.GetName().Version?.ToString(3) ?? "unknown", overwrite: true);
            Report(L.T("Settings exported to ") + Path.GetFileName(zipPath));
            return true;
        }
        catch (Exception ex) { Report(L.T("Could not export settings: ") + ex.Message, NotificationKind.Warning); return false; }
    }

    internal async void RequestSettingsImport(Window owner)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = L.T("Import settings"), Filter = L.T("DesktopTools data") + " (*.zip)|*.zip", CheckFileExists = true };
        if (dialog.ShowDialog(owner) != true) return;
        PortableData.Summary summary;
        try { summary = PortableData.Validate(dialog.FileName); }
        catch (InvalidDataException ex) { Report(L.T("This file cannot be imported: ") + ex.Message, NotificationKind.Warning); return; }
        string contents = string.Join(", ", new[]
        {
            summary.HasSettings ? L.T("settings and shortcuts") : null,
            summary.Notes > 0 ? L.T("notes") : null,
            summary.HasLegacyData ? L.T("data from earlier versions") : null
        }.Where(part => part != null));
        if (!ConfirmationDialog.Ask(owner, L.T("Import settings"),
                L.F($"Replace your current data ({contents}) with the data in this file? DesktopTools restarts to apply it. A backup of the current data stays in the DesktopTools data folder."),
                L.T("Import and restart"))) return;
        using var documents = Extras.TextDocumentWindow.ReviewShutdown();
        if (documents == null) return;
        try { await PrepareForShutdownAsync(); }
        catch (Exception ex) { Report(ex.Message, NotificationKind.Error); return; }
        if (disposed || !TrySaveNotes()) return;
        importArchive = dialog.FileName;
        documents.Shutdown();
    }

    /// <summary>Runs after the app has stopped using its files. Returns true when the app should reopen.</summary>
    internal bool CompleteDataImport(string? dataRoot = null)
    {
        if (importArchive == null) return false;
        try { PortableData.Import(importArchive, dataRoot ?? DataRoot); return true; }
        catch (Exception ex)
        {
            MessageBox.Show(L.T("This file cannot be imported: ") + ex.Message, L.T("DesktopTools"), MessageBoxButton.OK, MessageBoxImage.Error);
            return true; // reopen with the data that is still in place
        }
    }
}
