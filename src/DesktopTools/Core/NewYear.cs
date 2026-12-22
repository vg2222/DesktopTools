namespace DesktopTools.Core;

public static class NewYear
{
    public static void QueueOffer(AppSettings settings, DateTime local)
    {
        if (InSeason(local) && settings.WinterOfferSeen < Year(local))
            settings.WinterOfferPending = Year(local);
    }

    public static bool OfferDue(AppSettings settings, DateTime local) =>
        InSeason(local) && settings.WinterOfferPending == Year(local) && settings.WinterOfferSeen < Year(local);

    public static void FinishOffer(AppSettings settings, int year, bool apply)
    {
        if (apply)
        {
            settings.NewYearTheme = true;
            settings.WinterEffectsPending = !settings.WinterEffectsIntroduced;
        }
        settings.WinterOfferSeen = year;
        settings.WinterOfferPending = 0;
    }

    public static string Caption(DateTime local)
    {
        var left = Remaining(local);
        return left == TimeSpan.Zero ? Localization.L.T("Happy New Year!") + " " + local.Year
            : $"{Year(local)}   \u00b7   {left.Days} {Localization.L.T("days")}  {left:hh\\:mm\\:ss}";
    }
    public static bool InSeason(DateTime local) => local.Month == 12 || local is { Month: 1, Day: <= 14 };
    public static int Year(DateTime local) => local.Month == 1 && local.Day <= 14 ? local.Year : local.Year + 1;
    public static TimeSpan Remaining(DateTime local)
    {
        var midnight = new DateTime(Year(local), 1, 1);
        return local >= midnight ? TimeSpan.Zero : midnight - local;
    }

}
