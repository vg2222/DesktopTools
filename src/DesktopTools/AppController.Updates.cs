using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;
using DesktopTools.Updates;
using Microsoft.Win32;

namespace DesktopTools;

internal sealed partial class AppController
{
    internal static string CurrentVersion => typeof(AppController).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    internal GitHubReleaseClient UpdateClient { get; set; } = new();
    internal Action<Uri> UpdateLinkLauncher { get; set; } = uri => Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    private readonly CancellationTokenSource updateLifetime = new();
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private DateTimeOffset lastUpdateAttempt = DateTimeOffset.MinValue;
    private string? notifiedUpdate;
    private NotificationWindow? updateNotice;
    private bool updatePromptOpen;
    internal GitHubRelease? AvailableUpdate { get; private set; }
    internal bool CheckingUpdate { get; private set; }
    internal bool DownloadingUpdate { get; private set; }
    internal double UpdateDownloadProgress { get; private set; }
    internal string UpdateStatus { get; private set; } = "Check GitHub for updates.";
    internal event Action? UpdateChanged;
    private string UpdateDirectory => Path.Combine(smoke ? Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-settings") :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopTools"), "Updates");

    internal void StartUpdateChecks()
    {
        if (smoke || setupWindow != null || updateTimer.IsEnabled) return;
        ReleaseStartupNotices();
        InitializeNews();
        updateTimer.Tick += async (_, _) =>
        {
            if (Settings.AutomaticUpdateChecks && Settings.UpdateCheckHours > 0 &&
                DateTimeOffset.UtcNow - lastUpdateAttempt >= TimeSpan.FromHours(Settings.UpdateCheckHours))
                await CheckForUpdatesAsync(false);
            if (Settings.AutomaticNewsChecks && DateTimeOffset.UtcNow - lastNewsAttempt >= TimeSpan.FromHours(1))
                await CheckNewsAsync(false);
        };
        updateTimer.Start(); _ = CheckAfterStartupAsync();
    }
    private async Task CheckAfterStartupAsync()
    {
        try
        {
            await Task.Delay(10000, updateLifetime.Token);
            if (Settings.AutomaticUpdateChecks) await CheckForUpdatesAsync(false);
            if (Settings.AutomaticNewsChecks) await CheckNewsAsync(false);
        }
        catch (OperationCanceledException) { }
    }
    internal async Task CheckForUpdatesAsync(bool manual = true)
    {
        if (disposed || CheckingUpdate || DownloadingUpdate) return;
        string previousStatus = UpdateStatus;
        CheckingUpdate = true; lastUpdateAttempt = DateTimeOffset.UtcNow;
        if (manual) UpdateStatus = L.T("Checking GitHub…");
        UpdateChanged?.Invoke();
        try
        {
            var release = await UpdateClient.GetLatestAsync(updateLifetime.Token);
            if (disposed) return;
            AcceptUpdate(release, manual);
        }
        catch (OperationCanceledException) when (disposed) { }
        catch (Exception ex)
        {
            if (manual)
            {
                UpdateStatus = L.T("Could not check for updates. Try again later.");
                if (!disposed) Report(UpdateStatus + " " + ex.Message, NotificationKind.Warning);
            }
            else UpdateStatus = previousStatus;
        }
        finally { CheckingUpdate = false; if (!disposed) UpdateChanged?.Invoke(); }
    }
    internal void AcceptUpdate(GitHubRelease? release, bool manual)
    {
        if (release == null || !GitHubReleaseClient.IsNewer(release.Version, CurrentVersion))
        {
            AvailableUpdate = null;
            notifiedUpdate = null;
            if (!DownloadingUpdate && updateNotice?.Kind != NotificationKind.Error) DismissUpdateOffer();
            UpdateStatus = L.T(release == null ? "No public release is available yet." : "DesktopTools is up to date.");
        }
        else
        {
            bool confirmingSameVersion = updatePromptOpen && AvailableUpdate?.Version == release.Version;
            AvailableUpdate = release; UpdateStatus = L.T(SafeSecurityReleaseAvailable ? "Security update available" : "Update available") + " · " + release.Version;
            if (!confirmingSameVersion && (manual || notifiedUpdate != release.Version))
            {
                notifiedUpdate = release.Version;
                if (ActiveSecurityAlert == null || SafeSecurityReleaseAvailable) ShowUpdateNotice();
            }
        }
        NotifySecurityIfNeeded();
        UpdateChanged?.Invoke();
    }
    private void DismissUpdateOffer()
    {
        // Closing may animate. A replacement must not inherit the previous confirmation state.
        var old = updateNotice;
        updateNotice = null;
        updatePromptOpen = false;
        old?.Close();
    }
    private void ShowUpdateNotice()
    {
        DismissUpdateOffer();
        bool emergency = SafeSecurityReleaseAvailable && !IsSecuritySnoozed(ActiveSecurityAlert);
        var alert = ActiveSecurityAlert;
        string message = UpdateOfferMessage(emergency, alert?.LocalMessage);
        var actions = emergency && alert != null
            ? new (string Label, Action Run)[] { ("Update", () => _ = BeginBackgroundUpdateAsync()), ("View details", () => OpenNewsLink(alert)), ("Remind me later", SnoozeSecurityNotice) }
            : new (string Label, Action Run)[] { ("Update", () => _ = BeginBackgroundUpdateAsync()), ("Release notes", OpenUpdateNotes) };
        var notice = new NotificationWindow(message, emergency ? NotificationKind.Security : NotificationKind.Info, main, Settings.MessageNotificationStyle,
            actions: actions, seconds: Settings.NotificationSeconds, updateVersion: AvailableUpdate?.Version,
            presentNews: emergency && alert != null ? NewsContent.Presenter(alert, uri => OpenUpdateLink(uri)) : null);
        notice.HoldOpen = emergency;
        notice.ClickAction = () => _ = BeginBackgroundUpdateAsync();
        updateNotice = notice; notice.Closed += (_, _) => { if (ReferenceEquals(updateNotice, notice)) { updateNotice = null; updatePromptOpen = false; } }; notice.Show();
    }
    private string UpdateOfferMessage(bool emergency, string? detail) =>
        emergency && detail != null ? L.T("Security update available") + " · " + AvailableUpdate?.Version + "\n" + detail
        : L.T(SafeSecurityReleaseAvailable ? "Security update available" : "Update available");
    internal void OpenUpdateNotes()
    {
        if (AvailableUpdate == null) return;
        if (OpenUpdateLink(AvailableUpdate.NotesUrl))
            updateNotice?.UpdateMessage(L.T("Release notes opened in browser."), seconds: Math.Max(30, Settings.NotificationSeconds * 3));
    }
    internal bool OpenUpdateLink(Uri uri)
    {
        try { UpdateLinkLauncher(uri); return true; }
        catch (Exception ex) { Report(L.T("Could not open the browser.") + " " + ex.Message, NotificationKind.Warning); return false; }
    }
    internal Task BeginBackgroundUpdateAsync()
    {
        if (AvailableUpdate == null || DownloadingUpdate || disposed || updatePromptOpen) return Task.CompletedTask;
        if (ActiveSecurityAlert != null && !SafeSecurityReleaseAvailable) { OpenNews(); return Task.CompletedTask; }
        bool installed;
        try
        {
            installed = IsRunningInstalledCopy();
            string warning = installed
                ? "DesktopTools will download the update, close and restart. Unsaved edits and current drawings will be lost. Saved notes and settings will be kept."
                : "DesktopTools will update in this folder and restart as a portable app. Unsaved edits and drawings will be lost. Saved notes and settings will be kept.";
            if (updateNotice == null) ShowUpdateNotice();
            updatePromptOpen = true;
            updateNotice!.HoldOpen = true;
            updateNotice.ClickAction = null;
            updateNotice.UpdateMessage(L.T(warning), seconds: 30,
                actions: [("Download and update", () => _ = ConfirmBackgroundUpdateAsync(installed)), ("Cancel", CancelUpdatePrompt)]);
        }
        catch (Exception ex) { updatePromptOpen = false; ShowUpdateFailure(ex.Message, minimized: false); }
        return Task.CompletedTask;
    }
    private void CancelUpdatePrompt()
    {
        if (!updatePromptOpen) return;
        updatePromptOpen = false;
        if (updateNotice == null) return;
        bool emergency = SafeSecurityReleaseAvailable && !IsSecuritySnoozed(ActiveSecurityAlert);
        updateNotice.HoldOpen = emergency;
        updateNotice.ClickAction = () => _ = BeginBackgroundUpdateAsync();
        var alert = ActiveSecurityAlert;
        updateNotice.UpdateMessage(UpdateOfferMessage(emergency, alert?.LocalMessage),
            kind: emergency ? NotificationKind.Security : NotificationKind.Info,
            actions: emergency && alert != null
                ? [("Update", () => _ = BeginBackgroundUpdateAsync()), ("View details", () => OpenNewsLink(alert)), ("Remind me later", SnoozeSecurityNotice)]
                : [("Update", () => _ = BeginBackgroundUpdateAsync()), ("Release notes", OpenUpdateNotes)],
            presentNews: emergency && alert != null ? NewsContent.Presenter(alert, uri => OpenUpdateLink(uri)) : null);
    }
    private async Task ConfirmBackgroundUpdateAsync(bool installed)
    {
        if (!updatePromptOpen || DownloadingUpdate || disposed) return;
        updatePromptOpen = false;
        await DownloadAndInstallUpdateAsync(installed);
    }
    private async Task DownloadAndInstallUpdateAsync(bool installed)
    {
        var release = AvailableUpdate; if (release == null || DownloadingUpdate) return;
        DownloadingUpdate = true; UpdateDownloadProgress = 0; UpdateStatus = L.T("Downloading update…");
        if (updateNotice == null) ShowUpdateNotice();
        updateNotice!.HoldOpen = true;
        updateNotice.UpdateMessage(UpdateStatus, 0, actions: []); UpdateChanged?.Invoke();
        try
        {
            var progress = new Progress<double>(value =>
            {
                if (disposed || !DownloadingUpdate) return;
                UpdateDownloadProgress = value; UpdateStatus = L.T("Downloading update…") + " " + Math.Round(value * 100) + "%";
                updateNotice?.UpdateMessage(UpdateStatus, value); UpdateChanged?.Invoke();
            });
            if (!installed)
            {
                try { await Task.Run(() => PortablePackage.Validate(AppContext.BaseDirectory), updateLifetime.Token); }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
                {
                    throw new InvalidOperationException(L.T(PortablePackage.ManualUpdate), ex);
                }
                if (disposed) return;
            }
            string installer = await UpdateClient.DownloadInstallerAsync(release, UpdateDirectory, progress, updateLifetime.Token);
            if (disposed) return;
            // Do not close a capture selection/dialog or interrupt a native recording during finalization.
            if (IsBusy) throw new InvalidOperationException(L.T("Finish the current capture or dialog, then try updating again."));
            using var documents = Extras.TextDocumentWindow.ReviewShutdown();
            if (documents == null || !TrySaveNotes())
            {
                UpdateStatus = L.T(SafeSecurityReleaseAvailable ? "Security update available" : "Update available") + " · " + release.Version;
                UpdateDownloadProgress = 0;
                updateNotice?.Close();
                return;
            }
            UpdateStatus = L.T("Preparing background installation…"); updateNotice?.UpdateMessage(UpdateStatus, 1); UpdateChanged?.Invoke();
            await PrepareForShutdownAsync();
            var start = new ProcessStartInfo(installer) { UseShellExecute = false, CreateNoWindow = true };
            // A named event gives the installer time to unpack, validate this process and take a process handle.
            // Keep the app alive until that validation succeeds; the installer then waits for this app to exit.
            string readyName = "Local\\DesktopTools.Update." + Guid.NewGuid().ToString("N");
            using var handoffReady = new EventWaitHandle(false, EventResetMode.ManualReset, readyName);
            start.ArgumentList.Add(installed ? "--background-update" : "--portable-refresh");
            start.ArgumentList.Add("--wait-for-exit"); start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add("--ready-event"); start.ArgumentList.Add(readyName);
            using var process = Process.Start(start) ?? throw new InvalidOperationException(L.T("Could not start the update installer."));
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (!handoffReady.WaitOne(0))
            {
                if (process.HasExited || DateTime.UtcNow >= deadline) throw new InvalidOperationException(L.T("Setup could not prepare the update. DesktopTools is still running."));
                await Task.Delay(100, updateLifetime.Token);
            }
            if (!TrySaveNotes()) throw new InvalidOperationException(L.T("Could not save your changes"));
            documents.Shutdown();
        }
        catch (OperationCanceledException) when (disposed) { }
        catch (Exception ex) { if (!disposed) ShowUpdateFailure(ex.Message, minimized: false); }
        finally { DownloadingUpdate = false; if (!disposed) { if (updateNotice != null) updateNotice.HoldOpen = false; UpdateChanged?.Invoke(); } }
    }
    private bool IsRunningInstalledCopy()
    {
        using var registration = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\DesktopTools");
        return registration?.GetValue("InstallLocation") is string location &&
            string.Equals(Path.GetFullPath(Path.Combine(location, "DesktopTools.exe")), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
    }
    internal void ShowBackgroundUpdateError()
    {
        string result = Path.Combine(UpdateDirectory, "update-error.txt");
        string message = L.T("The background update could not be completed. Your previous installation was kept where possible.");
        try { if (File.Exists(result)) { if (new FileInfo(result).Length <= 16384) message = File.ReadAllText(result); File.Delete(result); } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        ShowUpdateFailure(message, minimized: true);
    }
    private void ShowUpdateFailure(string error, bool minimized)
    {
        UpdateStatus = L.T("Update failed") + ": " + error;
        if (minimized) { main ??= new MainWindow(this); main.WindowState = WindowState.Minimized; main.Show(); }
        else if (main == null) OpenMain();
        if (updateNotice == null)
        {
            updateNotice = new NotificationWindow(L.T("Update failed"), NotificationKind.Info, main, Settings.MessageNotificationStyle);
            var notice = updateNotice; notice.Closed += (_, _) => { if (ReferenceEquals(updateNotice, notice)) updateNotice = null; }; notice.Show();
        }
        updateNotice.HoldOpen = false;
        updateNotice.UpdateMessage(UpdateStatus, kind: NotificationKind.Error, seconds: 30,
            actions: [("Open DesktopTools", OpenMain)]);
        try { if (!smoke) System.Media.SystemSounds.Exclamation.Play(); } catch (InvalidOperationException) { }
        if (main != null) UserActivity.Flash(new WindowInteropHelper(main).Handle);
        UpdateChanged?.Invoke();
    }
    private void StopUpdateChecks()
    {
        updateTimer.Stop(); updateLifetime.Cancel(); updateNotice?.Close(); StopNewsChecks(); UpdateClient.Dispose();
    }
}
