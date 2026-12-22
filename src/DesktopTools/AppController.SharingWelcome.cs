using DesktopTools.Native;
using DesktopTools.Core;
using DesktopTools.UI;

namespace DesktopTools;

internal sealed partial class AppController
{
    private SharingWelcomeWindow? sharingWelcome;
    internal void QueueWinterOffer()
    {
        var now = DateTime.Now;
        if (!store.IsNew && NewYear.InSeason(now) && Settings.WinterOfferSeen < NewYear.Year(now))
            UpdateSettings(s => NewYear.QueueOffer(s, now));
    }

    internal void OpenStartupWelcome()
    {
        if (disposed || setupWindow != null || main is not { IsVisible: true, HasModal: false }) return;
        if (!Settings.SharingWelcomeSeen) { OpenSharingWelcome(); return; }
        if (!NewYear.OfferDue(Settings, DateTime.Now) || System.Windows.SystemParameters.HighContrast) return;
        int year = Settings.WinterOfferPending;
        bool answered = false;
        bool Answer(bool apply) => answered = UpdateSettings(s => NewYear.FinishOffer(s, year, apply));
        var welcome = new WinterWelcomeWindow(Settings.NewYearTheme, Answer);
        welcome.Closed += (_, _) =>
        {
            if (!answered && !disposed && main?.IsVisible == true) Answer(false);
        };
        main.ShowEmbeddedDialog(welcome);
    }

    internal void OpenSharingWelcome()
    {
        if (disposed || Settings.SharingWelcomeSeen || sharingWelcome != null || setupWindow != null || main?.IsVisible != true) return;
        sharingWelcome = new SharingWelcomeWindow(() => UpdateSettings(s => s.SharingWelcomeSeen = true)) { Owner = main };
        sharingWelcome.Closed += (_, _) =>
        {
            sharingWelcome = null;
            if (!disposed && main?.IsVisible == true) NativeWindowService.ShowForeground(main);
            if (!disposed && Settings.SharingWelcomeSeen) main?.Dispatcher.BeginInvoke(OpenStartupWelcome);
        };
        main.ShowEmbeddedDialog(sharingWelcome);
    }
}
