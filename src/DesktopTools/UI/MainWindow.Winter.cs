using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.Native;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private readonly DesktopEffectsWindow.Options winterOptions = new();
    private readonly List<DesktopEffectsWindow> winterEffects = [];
    private IReadOnlyList<MonitorInfo>? winterDisplays;
    private WinterEffectsMenu? effectsMenu;
    private Presentation.WinterBackdrop? winterBackground;
    private bool winterRestored;

    internal void RestoreWinterOptions()
    {
        if (winterRestored) return;
        winterRestored = true;
        var saved = controller.Settings;
        winterOptions.Snow = saved.DesktopSnow;
        winterOptions.Play = saved.DesktopSnowPlay && saved.DesktopSnow;
        winterOptions.Density = saved.DesktopSnowDensity;
        winterOptions.Countdown = saved.DesktopWinterCountdown;
        winterOptions.CountdownMonitor = saved.WinterCountdownMonitor;
        winterOptions.InFullscreen = saved.SnowInFullscreen;
        winterOptions.ExcludedApps = saved.SnowExcludedApps;
        if (winterOptions.Active) ShowDesktopEffects();
        Dispatcher.InvokeAsync(TryIntroduceWinterEffects, DispatcherPriority.ApplicationIdle);
    }

    private void TryIntroduceWinterEffects()
    {
        var s = controller.Settings;
        if (!IsVisible || controller.IsExiting || HasModal || !s.WinterEffectsPending ||
            !s.NewYearTheme || s.WinterEffectsIntroduced || !NewYear.InSeason(DateTime.Now) ||
            SystemParameters.HighContrast || NewYear.OfferDue(s, DateTime.Now) || !s.SharingWelcomeSeen) return;
        OpenEffectsMenu(() => winterBackground?.Refresh());
    }

    private void SaveWinterOptions()
    {
        if (controller.IsExiting) return;
        var saved = controller.Settings;
        if (saved.DesktopSnow == winterOptions.Snow && saved.DesktopSnowPlay == winterOptions.Play &&
            saved.DesktopSnowDensity == winterOptions.Density && saved.DesktopWinterCountdown == winterOptions.Countdown &&
            saved.WinterCountdownMonitor == winterOptions.CountdownMonitor && saved.SnowInFullscreen == winterOptions.InFullscreen) return;
        controller.UpdateSettings(s =>
        {
            s.DesktopSnow = winterOptions.Snow;
            s.DesktopSnowPlay = winterOptions.Play;
            s.DesktopSnowDensity = winterOptions.Density;
            s.DesktopWinterCountdown = winterOptions.Countdown;
            s.WinterCountdownMonitor = winterOptions.CountdownMonitor;
            s.SnowInFullscreen = winterOptions.InFullscreen;
        });
    }

    internal void StopDesktopEffects()
    {
        winterOptions.Stop();
        winterDisplays = null;
        foreach (var overlay in winterEffects.ToArray()) overlay.Close();
        winterBackground?.Refresh();
        effectsMenu?.Sync();
    }

    internal void RefreshDesktopDisplays()
    {
        winterDisplays = null;
        if (winterOptions.Active) ShowDesktopEffects();
    }

    private void ClearDesktopSnow()
    {
        foreach (var overlay in winterEffects) overlay.ClearSnow();
    }

    private void SyncPlayWindows()
    {
        if (controller.IsExiting || Dispatcher.HasShutdownStarted) return;
        foreach (var overlay in winterEffects) overlay.Refresh();
        effectsMenu?.Sync();
        SaveWinterOptions();
    }

    private void ShowDesktopEffects()
    {
        try
        {
            winterBackground?.Refresh();
            if (!winterOptions.Active) { StopDesktopEffects(); return; }
            // Reuse the same per-monitor fields when toggling the clock, changing
            // density or plugging in another display. Each has its own DIP space.
            winterDisplays ??= MonitorService.GetAll();
            if (!winterOptions.Countdown) winterOptions.CountdownMonitor = null;
            else if (!winterDisplays.Any(d => d.Id == winterOptions.CountdownMonitor))
                winterOptions.CountdownMonitor = (PresentationSource.FromVisual(this) != null
                    ? MonitorService.GetForWindow(this) : MonitorService.GetCurrent(true)).Id;
            bool Needed(MonitorInfo display) => winterOptions.Snow || display.Id == winterOptions.CountdownMonitor;
            foreach (var overlay in winterEffects.ToArray())
                if (!Needed(overlay.Display) || !winterDisplays.Contains(overlay.Display)) overlay.Close();
            foreach (var display in winterDisplays)
            {
                if (!Needed(display)) continue;
                var existing = winterEffects.Find(w => w.Display.Id == display.Id);
                if (existing != null) { existing.Refresh(); continue; }
                var overlay = new DesktopEffectsWindow(display, winterOptions, SyncPlayWindows, ClearDesktopSnow);
                winterEffects.Add(overlay);
                overlay.Closed += (_, _) => winterEffects.Remove(overlay);
                overlay.Start();
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            StopDesktopEffects();
            controller.Report(ex.Message);
        }
    }

    private void OpenEffectsMenu(Action refresh)
    {
        if (HasModal || effectsMenu != null) return;
        bool introduce = controller.Settings.WinterEffectsPending;
        effectsMenu = new WinterEffectsMenu(controller, winterOptions, ShowDesktopEffects,
            () => { StopDesktopEffects(); SaveWinterOptions(); }, refresh, SaveWinterOptions, introduce);
        effectsMenu.Closed += (_, _) => effectsMenu = null;
        ShowEmbeddedDialog(effectsMenu);
        if (introduce)
            controller.UpdateSettings(s => { s.WinterEffectsIntroduced = true; s.WinterEffectsPending = false; });
    }

    private FrameworkElement BuildWinterHeader(TextBlock title, ScrollViewer scroll, FrameworkElement content)
    {
        var header = new Grid { Margin = new Thickness(0, 0, 0, 24), Tag = "winter-header" };
        AutomationProperties.SetName(header, title.Text);
        var art = new Border { IsHitTestVisible = false, CornerRadius = new CornerRadius(17) };
        var shade = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 0)
        };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(67, 4, 17, 38), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(118, 4, 17, 38), .34));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 4, 17, 38), .55));
        shade.Freeze();
        header.Children.Add(art);
        var snow = new Presentation.Snowfall { PauseWhenInactive = true, Margin = new Thickness(12, 4, 12, 4) };
        header.Children.Add(snow);
        var textShade = new Border { CornerRadius = art.CornerRadius, Background = shade, IsHitTestVisible = false };
        header.Children.Add(textShade);
        bool? snowActive = null;
        var clock = new WinterCountdown(compact: false);
        var countdown = new Viewbox
        {
            Child = clock.BuildBanner(), HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center, Tag = "winter-banner-clock"
        };
        header.Children.Add(countdown);
        void FitArt()
        {
            // Use the outer width so showing a scrollbar cannot shrink the banner and hide the scrollbar again.
            double width = HomeContentWidth(scroll, content);
            art.Height = Math.Clamp(Math.Round(width * .18), 144, 212);
            countdown.Width = Math.Clamp(Math.Round(width * .405), 266, 374);
            countdown.Margin = new Thickness(Math.Clamp(Math.Round(width * .03), 16, 40), 0, 0, 0);
        }
        scroll.SizeChanged += (_, e) => { if (e.WidthChanged) FitArt(); };
        FitArt();
        title.Margin = new Thickness(0);
        header.Children.Add(title);
        bool? decorated = null;
        Button button = null!;
        button = Ui.Button(L.T("Effects"), () => OpenEffectsMenu(Refresh));
        Ui.SetGlyph(button, null);
        Ui.Tip(button, L.T("Desktop effects"));
        button.Tag = "desktop-effects";
        button.HorizontalAlignment = HorizontalAlignment.Right;
        DesignTokens.SetButtonRadius(button, new CornerRadius(10));
        header.Children.Add(button);
        void Refresh()
        {
            var now = DateTime.Now;
            bool show = NewYear.InSeason(now) && controller.Settings.NewYearTheme && !SystemParameters.HighContrast;
            if (show != decorated)
            {
                decorated = show;
                winterBackground?.Refresh();
                art.Visibility = countdown.Visibility = snow.Visibility = textShade.Visibility =
                    show ? Visibility.Visible : Visibility.Collapsed;
                title.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
                button.VerticalAlignment = show ? VerticalAlignment.Top : VerticalAlignment.Center;
                button.Margin = show ? new Thickness(0, 15, 15, 0) : new Thickness(0);
                button.Padding = show ? new Thickness(16, 7, 16, 7) : new Thickness(18, 8, 18, 8);
                button.BorderThickness = new Thickness(show || SystemParameters.HighContrast ? 1 : 0);
                if (show)
                {
                    art.Background ??= new ImageBrush(WinterImages.Home.Value) { Stretch = Stretch.UniformToFill };
                    button.Background = new SolidColorBrush(Color.FromArgb(184, 10, 26, 48));
                    button.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 196, 222, 248));
                    button.Foreground = new SolidColorBrush(Color.FromRgb(221, 234, 248));
                }
                else
                {
                    button.SetResourceReference(BackgroundProperty, "DeskShell");
                    button.SetResourceReference(BorderBrushProperty, "DeskStroke");
                    button.SetResourceReference(ForegroundProperty, "DeskText");
                }
            }
            if (show) clock.Update(now);
            bool play = show && Motion.Enabled && !winterOptions.Snow;
            if (snowActive != play) { snow.Configure(play, true, 115); snowActive = play; }
        }
        var ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        ticker.Tick += (_, _) => Refresh();
        header.IsVisibleChanged += (_, _) =>
        {
            if (header.IsVisible) { Refresh(); ticker.Start(); }
            else ticker.Stop();
        };
        Refresh();
        return header;
    }

}
