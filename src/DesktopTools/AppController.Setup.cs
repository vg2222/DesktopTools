using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DesktopTools.Core;
using DesktopTools.Native;
using DesktopTools.UI;

namespace DesktopTools;

internal sealed partial class AppController
{
    private SetupWindow? setupWindow;
    internal const int CurrentSetupExperience = 5;
    private readonly Queue<string> pendingDocuments = new();
    private bool openingDocument;

    internal void OpenDocument(string path)
    {
        if (disposed || pendingDocuments.Count >= 32) return;
        pendingDocuments.Enqueue(path);
        if (!ShowActiveFirstRunSetup()) DrainDocuments();
    }

    private void DrainDocuments()
    {
        if (openingDocument || disposed || setupWindow != null) return;
        openingDocument = true;
        try
        {
            while (!disposed && pendingDocuments.TryDequeue(out var path))
            {
                Extras.TextDocumentWindow.OpenFromShell(path);
            }
        }
        finally { openingDocument = false; }
    }
    internal void RevealHomeFromSetup(SetupWindow setup)
    {
        if (disposed || setup != setupWindow || !Motion.Enabled || setup.WindowState != WindowState.Normal) return;
        var home = EnsureMainWindow();
        if (home.IsVisible || home.Content is not FrameworkElement shell) return;
        var monitor = MonitorService.GetForWindow(setup);
        var work = monitor.WorkingArea;
        double width = Math.Max(home.MinWidth, Math.Min(home.Width, work.Width / monitor.ScaleX));
        double height = Math.Max(home.MinHeight, Math.Min(home.Height, work.Height / monitor.ScaleY));
        double left = Math.Clamp(setup.Left + (setup.ActualWidth - width) / 2, work.Left / monitor.ScaleX,
            Math.Max(work.Left / monitor.ScaleX, work.Right / monitor.ScaleX - width));
        double top = Math.Clamp(setup.Top + (setup.ActualHeight - height) / 2, work.Top / monitor.ScaleY,
            Math.Max(work.Top / monitor.ScaleY, work.Bottom / monitor.ScaleY - height));
        home.WindowStartupLocation = WindowStartupLocation.Manual;
        // Set final HWND bounds atomically before showing; animating Window.Left/Top/Width/Height
        // independently fights WM_WINDOWPOSCHANGED and can trap Height at setup's size.
        home.Left = left;
        home.Top = top;
        home.Width = width;
        home.Height = height;
        shell.Opacity = 0;
        home.Show();
        var duration = Motion.ScaleDuration(TimeSpan.FromMilliseconds(280));
        var ease = Motion.ActiveOut;
        Motion.Retarget(shell, UIElement.OpacityProperty, 1, duration, true, ease);
        if (Motion.AllowTransform && (shell.RenderTransform is null || shell.RenderTransform == Transform.Identity))
        {
            var scale = new ScaleTransform(.975, .975);
            shell.RenderTransformOrigin = new Point(.5, .5);
            shell.RenderTransform = scale;
            var sx = Motion.Tween(.975, 1, duration, ease);
            var sy = Motion.Tween(.975, 1, duration, ease);
            sx.Completed += (_, _) =>
            {
                if (ReferenceEquals(shell.RenderTransform, scale)) shell.ClearValue(UIElement.RenderTransformProperty);
            };
            scale.ScaleX = 1;
            scale.ScaleY = 1;
            Motion.StartAtCurrentFrame(scale, ScaleTransform.ScaleXProperty, sx);
            Motion.StartAtCurrentFrame(scale, ScaleTransform.ScaleYProperty, sy);
        }
    }
    internal bool RestartForLanguage { get; private set; }
    internal async Task<bool> ChangeLanguageAsync(string language)
    {
        language = DesktopTools.Localization.L.Normalize(language);
        if (Settings.Language == language) return true;
        if (IsBusy) { Report(DesktopTools.Localization.L.T("Finish the current operation before changing the language.")); return false; }
        using var documents = Extras.TextDocumentWindow.ReviewShutdown();
        if (documents == null) return false;
        try { await PrepareForShutdownAsync(); }
        catch (Exception ex) { Report(ex.Message); return false; }
        if (!TrySaveNotes() || !UpdateSettings(settings => settings.Language = language)) return false;
        RestartForLanguage = true;
        if (!smoke) documents.Shutdown();
        return true;
    }
    internal bool TryOpenFirstRunSetup(bool restart) =>
        (Settings.Setup.ShouldResume || Settings.UpgradeSetupRequired || Settings.SetupExperienceVersion < CurrentSetupExperience)
        && OpenSetupCore(restart, firstRun: true);

    internal bool ShowActiveFirstRunSetup()
    {
        if (setupWindow is not { FirstRun: true } active) return false;
        if (active.WindowState == WindowState.Minimized) active.WindowState = WindowState.Normal;
        var shortcutRecorder = active.OwnedWindows.OfType<ShortcutRecorderWindow>().FirstOrDefault(window => window.IsVisible);
        NativeWindowService.ShowForeground(shortcutRecorder ?? (Window)active);
        return true;
    }

    internal void OpenSetup(bool restart = false) => OpenSetupCore(restart, firstRun: false);

    private bool OpenSetupCore(bool restart, bool firstRun)
    {
        if (setupWindow != null)
        {
            if (!ShowActiveFirstRunSetup() && main != null) NativeWindowService.ShowForeground(main);
            return true;
        }
        bool updatedSetup = Settings.SetupExperienceVersion < CurrentSetupExperience;
        if (!restart && !updatedSetup && !Settings.Setup.ShouldResume && !Settings.UpgradeSetupRequired) return false;
        if (!firstRun && main?.IsVisible != true) OpenMain();
        if (!UpdateSettings(s =>
        {
            // A clean install may already have the installer's language-only settings file.
            if (updatedSetup && firstRun && !store.IsNew &&
                (s.SetupExperienceVersion > 0 || s.Setup.Status != SetupStatus.NotStarted))
                s.UpgradeSetupRequired = true;
            s.Setup.Status = SetupStatus.InProgress;
            if (restart || updatedSetup) s.Setup.Step = 0;
            s.SetupExperienceVersion = Math.Max(CurrentSetupExperience, s.SetupExperienceVersion);
        })) return false;
        // A previous interrupted run can leave the guidance embedded in Home.
        // The resumed wizard owns that guidance until completion or skip.
        if (firstRun) sharingWelcome?.Close();
        setupWindow = new SetupWindow(this, firstRun);
        setupWindow.Closed += (_, _) =>
        {
            setupWindow = null;
            // Let the modal host restore its layer before opening the next notice.
            System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (disposed) return;
                if (firstRun && Settings.UpgradeSetupRequired)
                {
                    if (!smoke)
                    {
                        using var documents = Extras.TextDocumentWindow.ReviewShutdown();
                        if (documents == null || !TrySaveNotes()) TryOpenFirstRunSetup(false);
                        else documents.Shutdown();
                    }
                    return;
                }
                if (firstRun) OpenMain();
                else if (main?.IsVisible == true) NativeWindowService.ShowForeground(main);
                StartUpdateChecks();
                DrainDocuments();
                OpenStartupWelcome();
            }));
        };
        if (firstRun) setupWindow.Show();
        else main!.ShowEmbeddedDialog(setupWindow);
        return true;
    }
}
