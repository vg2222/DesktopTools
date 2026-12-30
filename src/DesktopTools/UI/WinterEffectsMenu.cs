using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.Presentation;

namespace DesktopTools.UI;

internal sealed class WinterEffectsMenu : Window
{
    private readonly AppController controller;
    private readonly DesktopEffectsWindow.Options options;
    private readonly Action apply, refreshHome, save;
    private readonly Snowfall snow = new() { PauseWhenInactive = true };
    private readonly StackPanel seasonal = new();
    private readonly CheckBox snowfall, play, fullscreen, countdown;
    private readonly TextBlock playControls;
    private readonly Button stop;
    private bool syncing;

    internal WinterEffectsMenu(AppController controller, DesktopEffectsWindow.Options options,
        Action apply, Action stopAll, Action refreshHome, Action save, bool introduce)
    {
        this.controller = controller;
        this.options = options;
        options.InFullscreen = controller.Settings.SnowInFullscreen;
        this.apply = apply;
        this.save = save;
        this.refreshHome = refreshHome;
        Title = L.T("Desktop effects");
        Width = 580;
        SizeToContent = SizeToContent.Height;
        ShowInTaskbar = false;
        var root = new DockPanel();
        var panel = new ContourBorder { PanelShape = true, Child = root, CornerRadius = new CornerRadius(22),
            BorderThickness = new Thickness(1), Tag = "winter-menu" };
        var header = new DockPanel { Margin = new Thickness(21, 12, 12, 10) };
        var close = Ui.IconButton("Close", L.T("Close"), Close);
        close.Margin = new Thickness(0);
        close.Tag = "winter-close";
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(Ui.Text(Title, 21, true));
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var footer = new DockPanel { Margin = new Thickness(21, 12, 20, 17) };
        stop = Ui.Button(L.T("Stop all effects"), stopAll);
        Compact(stop);
        stop.Tag = "winter-stop";
        stop.Margin = new Thickness(14, 0, 0, 0);
        DockPanel.SetDock(stop, Dock.Right);
        footer.Children.Add(stop);
        footer.Children.Add(Ui.Text(L.T("Desktop effects may appear in screenshots and recordings."), 12, muted: true));
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var body = new StackPanel { Margin = new Thickness(16, 0, 16, 0) };
        var preview = new Grid { Height = 108, Background = WinterImages.Frame(WinterImages.Home.Value) };
        preview.Children.Add(snow);
        body.Children.Add(new ContourBorder { PanelShape = true, Crop = true, CornerRadius = DesignTokens.PanelRadius,
            Child = preview, Margin = new Thickness(0, 0, 0, 6), Visibility = SystemParameters.HighContrast ? Visibility.Collapsed : Visibility.Visible });
        if (introduce)
        {
            var intro = Ui.Text(L.T("Turn on snowfall here. Your choices are saved for next time."), 13, true);
            intro.Tag = "winter-intro";
            intro.Margin = new Thickness(12, 6, 12, 6);
            body.Children.Add(intro);
        }
        // A background timer can be delayed by continuous desktop rendering.
        // Persist once per drag, including a lost capture or a closing dialog.
        bool densityChanged = false;
        void CommitDensity()
        {
            if (!densityChanged) return;
            densityChanged = false;
            save();
        }
        Closed += (_, _) => CommitDensity();
        snowfall = Switch("Snowfall", "winter-snow", options.Snow, on =>
        {
            options.Snow = on;
            if (!on) options.Play = false;
        });
        body.Children.Add(Setting("Snowfall", snowfall, Range("Snow density", 20, 200, 10, options.Density, "%", value =>
        {
            options.Density = value;
            densityChanged = true;
            PreviewSnow();
            if (options.Snow) apply();
        }, CommitDensity)));
        var sweepHint = Ui.Text(L.T("Brush snow aside with the pointer or shake a window to knock it off."), 12, muted: true);
        sweepHint.Margin = new Thickness(12, 0, 12, 5);
        body.Children.Add(sweepHint);
        fullscreen = Switch("Snow in fullscreen apps", "winter-fullscreen", options.InFullscreen, on =>
        {
            options.InFullscreen = on;
        });
        body.Children.Add(Setting("Snow in fullscreen apps", fullscreen));
        var exceptionRow = new DockPanel { MinHeight = 35, Margin = new Thickness(12, 0, 12, 3) };
        var exceptionLabel = Ui.Text("", 14, true);
        Button manage = null!;
        manage = Ui.Button(L.T("Manage"), OpenExceptions);
        Compact(manage);
        manage.Tag = "winter-exceptions";
        manage.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(manage, Dock.Right);
        exceptionRow.Children.Add(manage);
        void UpdateCount()
        {
            int count = options.ExcludedApps.Length;
            exceptionLabel.Text = L.T("App exceptions") + (count > 0 ? $"  ({count})" : "");
            AutomationProperties.SetName(manage, L.T("Manage") + " · " + exceptionLabel.Text);
        }
        UpdateCount();
        exceptionRow.Children.Add(exceptionLabel);
        body.Children.Add(exceptionRow);
        play = Switch("Play in the snow", "winter-play", options.Play, on =>
        {
            options.Play = on;
            if (on) options.Snow = true;
        });
        var playCard = new StackPanel();
        playCard.Children.Add(Setting("Play in the snow", play, inset: 11));
        var roll = Ui.Text(L.T("Roll snow along a window or the bottom of the screen to grow a snowball. Stack three to build a snowman."), 13, muted: true);
        roll.Margin = new Thickness(11, 0, 11, 0);
        playCard.Children.Add(roll);
        playControls = Ui.Text(L.T("Double-click to change the scarf. Right-click to remove a figure. With snow selected, Delete clears all and Esc ends play."), 12, muted: true);
        playControls.Margin = new Thickness(11, 5, 11, 0);
        playCard.Children.Add(playControls);
        var playPanel = new ContourBorder { PanelShape = true, CornerRadius = DesignTokens.PanelRadius, Child = playCard,
            Padding = new Thickness(0, 2, 0, 12), Margin = new Thickness(0, 5, 0, 5), BorderThickness = new Thickness(1) };
        playPanel.SetResourceReference(Border.BackgroundProperty, "Card");
        playPanel.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        body.Children.Add(playPanel);
        countdown = Switch("New Year countdown", "winter-countdown", options.Countdown, on => options.Countdown = on);
        body.Children.Add(Setting("New Year countdown", countdown));
        body.Children.Add(seasonal);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false });
        panel.SetResourceReference(Border.BackgroundProperty, "Surface");
        panel.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        void OpenExceptions()
        {
            void Back()
            {
                panel.Child = root;
                panel.Height = double.NaN;
                manage.Focus();
            }
            bool Commit(string[] names)
            {
                if (!controller.UpdateSettings(s => s.SnowExcludedApps = names)) return false;
                options.ExcludedApps = controller.Settings.SnowExcludedApps;
                UpdateCount();
                if (options.Snow) apply();
                return true;
            }
            panel.Height = 552;
            panel.Child = new SnowExceptionsView(options.ExcludedApps, SnowAppFilter.RunningApps(controller.IsSmoke), Commit, Back);
        }
        Closing += (_, _) => (panel.Child as SnowExceptionsView)?.ReleasePreviews();
        Content = panel;
        Sync();
        RenderSeason();
        var today = DateTime.Today;
        var calendar = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        calendar.Tick += (_, _) =>
        {
            if (today != DateTime.Today) { today = DateTime.Today; RenderSeason(); }
        };
        Window? host = null;
        void FitPreview(object? sender, SizeChangedEventArgs? args)
        {
            double height = host?.ActualHeight ?? 800;
            preview.Height = Math.Clamp(height - 550, 44, 118);
            header.Margin = new Thickness(21, height < 620 ? 6 : 12, 12, height < 620 ? 4 : 10);
            footer.Margin = new Thickness(21, height < 620 ? 7 : 12, 20, height < 620 ? 9 : 17);
        }
        panel.Loaded += (_, _) =>
        {
            host = GetWindow(panel);
            if (host != null) host.SizeChanged += FitPreview;
            FitPreview(null, null);
            calendar.Start();
        };
        panel.Unloaded += (_, _) =>
        {
            calendar.Stop();
            if (host != null) host.SizeChanged -= FitPreview;
            host = null;
        };
        Closed += (_, _) => calendar.Stop();
    }

    internal static void Compact(Button button)
    {
        Ui.SetGlyph(button, null);
        button.MinHeight = button.Height = 28;
        button.Padding = new Thickness(11, 3, 11, 3);
        button.FontSize = 12;
        button.VerticalAlignment = VerticalAlignment.Center;
        DesignTokens.SetButtonRadius(button, DesignTokens.CompactRadius);
    }

    private void PreviewSnow() => snow.Configure(Motion.Enabled && !options.Snow, true, options.Density);

    internal void Sync()
    {
        syncing = true;
        snowfall.IsChecked = options.Snow;
        play.IsChecked = options.Play;
        playControls.Visibility = options.Play ? Visibility.Visible : Visibility.Collapsed;
        fullscreen.IsChecked = options.InFullscreen;
        countdown.IsChecked = options.Countdown;
        stop.IsEnabled = options.Active;
        syncing = false;
        PreviewSnow();
    }

    private CheckBox Switch(string label, string tag, bool initial, Action<bool> set)
    {
        var toggle = Ui.Toggle(initial, on =>
        {
            if (syncing) return;
            set(on);
            apply();
            save();
            Sync();
        });
        toggle.Tag = tag;
        AutomationProperties.SetName(toggle, L.T(label));
        return toggle;
    }

    private static FrameworkElement Range(string name, int min, int max, int step, int initial, string unit, Action<int> set, Action commit)
    {
        var row = new DockPanel { Width = 184, Margin = new Thickness(10, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
        var number = Ui.Text(initial + unit, 12, true, true);
        number.Width = 49;
        number.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(number, Dock.Right);
        row.Children.Add(number);
        var slider = new Slider { Minimum = min, Maximum = max, Value = initial, TickFrequency = step,
            IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, Tag = "winter-density" };
        Ui.Tip(slider, L.T(name));
        AutomationProperties.SetName(slider, L.T(name));
        var drag = SliderDrag.Wrap(slider);
        slider.ValueChanged += (_, e) =>
        {
            number.Text = (int)e.NewValue + unit;
            set((int)e.NewValue);
            if (!drag.IsMouseCaptureWithin) commit();
        };
        drag.LostMouseCapture += (_, _) => commit();
        row.Children.Add(drag);
        return row;
    }

    private static FrameworkElement Setting(string name, CheckBox toggle, FrameworkElement? adjustment = null, double inset = 12)
    {
        var row = new DockPanel { MinHeight = 38, Margin = new Thickness(inset, 0, inset, 0) };
        DockPanel.SetDock(toggle, Dock.Right);
        row.Children.Add(toggle);
        if (adjustment != null)
        {
            DockPanel.SetDock(adjustment, Dock.Right);
            row.Children.Add(adjustment);
        }
        row.Children.Add(Ui.Text(L.T(name), 14, true));
        return row;
    }

    private void RenderSeason()
    {
        seasonal.Children.Clear();
        if (!NewYear.InSeason(DateTime.Now) || SystemParameters.HighContrast) return;
        var saved = controller.Settings;
        var theme = Ui.Toggle(saved.NewYearTheme, on =>
        {
            if (controller.UpdateSettings(s => s.NewYearTheme = on)) refreshHome();
            RenderSeason();
        });
        AutomationProperties.SetName(theme, L.T("New Year theme"));
        var dates = Ui.Text(L.T("December 1 – January 14"), 12, muted: true);
        dates.Margin = new Thickness(8, 0, 16, 0);
        seasonal.Children.Add(Setting("New Year theme", theme, dates));
    }
}
