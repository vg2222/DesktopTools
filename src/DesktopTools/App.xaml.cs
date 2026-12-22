using DesktopTools.Localization;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using DesktopTools.UI;
using DesktopTools.Native;

namespace DesktopTools;

public partial class App : Application
{
    private const string AfterResetPrefix = "--after-reset=";
    private const string AfterLanguagePrefix = "--after-language=";
    private Mutex? mutex;
    private EventWaitHandle? activation;
    private RegisteredWaitHandle? wait;
    private readonly CancellationTokenSource documentLifetime = new();
    internal AppController? Controller { get; private set; }

    internal static int? ResetParentPid(string[] args)
    {
        string? argument = args.FirstOrDefault(value => value.StartsWith(AfterResetPrefix, StringComparison.Ordinal));
        return argument != null && int.TryParse(argument[AfterResetPrefix.Length..], out int pid) && pid > 0 ? pid : null;
    }

    internal static ProcessStartInfo CreateResetRelaunchStartInfo(string executable, int parentPid)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = true };
        start.ArgumentList.Add(AfterResetPrefix + parentPid);
        return start;
    }
    internal static int? LanguageParentPid(string[] args)
    {
        string? argument = args.FirstOrDefault(value => value.StartsWith(AfterLanguagePrefix, StringComparison.Ordinal));
        return argument != null && int.TryParse(argument[AfterLanguagePrefix.Length..], out int pid) && pid > 0 ? pid : null;
    }
    internal static ProcessStartInfo CreateLanguageRelaunchStartInfo(string executable, int parentPid)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = true };
        start.ArgumentList.Add(AfterLanguagePrefix + parentPid);
        return start;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        int? restartParentPid = ResetParentPid(e.Args) ?? LanguageParentPid(e.Args);
        if (restartParentPid is int parentPid)
        {
            try
            {
                using var parent = Process.GetProcessById(parentPid);
                if (!parent.WaitForExit(30_000))
                {
                    MessageBox.Show(L.T("DesktopTools could not finish restarting. Please open it again."),
                        "DesktopTools", MessageBoxButton.OK, MessageBoxImage.Error);
                    Shutdown(1); return;
                }
            }
            catch (ArgumentException) { } // The prior process has already exited.
        }

        bool smoke = e.Args.Contains("--smoke");
        var document = DocumentActivation.Parse(e.Args);
        if (!smoke)
        {
            mutex = new Mutex(true, "Local\\DesktopTools.App", out bool first);
            if (!first)
            {
                if (document != null)
                {
                    using var timeout = new CancellationTokenSource(6000);
                    try { DocumentActivation.SendAsync(document, timeout.Token).GetAwaiter().GetResult(); }
                    catch (Exception ex) when (ex is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
                    {
                        MessageBox.Show(L.T("Could not open the file in DesktopTools."), L.T("Text editor"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    Shutdown(); return;
                }
                try { using var existing = EventWaitHandle.OpenExisting("Local\\DesktopTools.Activate"); existing.Set(); } catch (WaitHandleCannotBeOpenedException) { }
                Shutdown(); return;
            }
            activation = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\DesktopTools.Activate");
            wait = ThreadPool.RegisterWaitForSingleObject(activation, (_, _) => Dispatcher.BeginInvoke(() => Controller?.OpenMain()), null, -1, false);
        }
        try
        {
            Controller = new AppController(smoke);
            if (!smoke && e.Args.Contains("--updated")) Controller.QueueWinterOffer();
            if (!smoke) _ = DocumentActivation.ListenAsync(path => Dispatcher.BeginInvoke(() => Controller.OpenDocument(path)), documentLifetime.Token);
            if (e.Args.Contains("--update-error") && !smoke) Controller.ShowBackgroundUpdateError();
            else
            {
                bool restartSetup = e.Args.Contains("--setup");
                if (smoke || !Controller.TryOpenFirstRunSetup(restartSetup))
                {
                    if (document == null && !e.Args.Contains("--startup")) Controller.OpenMain();
                    else if (!smoke) Controller.RestoreDesktopEffects();
                    if (!smoke) Controller.OpenSetup(restart: restartSetup);
                }
            }
            if (document != null) Controller.OpenDocument(document);
            if (!smoke) Controller.StartUpdateChecks();
            if (smoke) _ = Controller.RunSmokeAsync();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, L.T("DesktopTools could not start"), MessageBoxButton.OK, MessageBoxImage.Error); Shutdown(1); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        documentLifetime.Cancel();
        documentLifetime.Dispose();
        Controller?.Dispose();
        bool restart = Controller?.CompleteDataReset() == true;
        bool restartLanguage = Controller?.RestartForLanguage == true;
        bool restartImport = Controller?.CompleteDataImport() == true;
        wait?.Unregister(null);
        activation?.Dispose();
        mutex?.Dispose();
        base.OnExit(e);
        if (!restart && !restartLanguage && !restartImport) return;
        try
        {
            string executable = Environment.ProcessPath ?? throw new InvalidOperationException("DesktopTools executable path is unavailable.");
            var start = restart ? CreateResetRelaunchStartInfo(executable, Environment.ProcessId) : CreateLanguageRelaunchStartInfo(executable, Environment.ProcessId);
            if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Insert(0, Assembly.GetEntryAssembly()?.Location
                    ?? throw new InvalidOperationException("DesktopTools entry assembly path is unavailable."));
            _ = Process.Start(start) ?? throw new InvalidOperationException("Windows could not reopen DesktopTools.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(L.T("DesktopTools could not reopen automatically. Open it from the Start menu.") + "\n\n" + ex.Message,
                "DesktopTools", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
