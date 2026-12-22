using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DesktopTools.Core;

namespace DesktopTools.UI;

internal sealed record WorkspaceTheme(Color Surface, Color Accent)
{
    private Color Backdrop { get; init; } = Surface;
    private bool Holiday { get; init; }
    internal static WorkspaceTheme Preset(string name, bool dark)
    {
        var (night, day, bright, deep) = name switch
        {
            "Cool Steel" => ("#0B141E", "#EAF0F7", "#83B9F6", "#285E96"),
            "Warm Graphite" => ("#171411", "#F5F0E9", "#E3B87E", "#855420"),
            "Obsidian" => ("#080809", "#F0F0F2", "#E0E2EB", "#393D4A"),
            "Ocean" => ("#091C24", "#E6F3F4", "#5BD7D0", "#086F74"),
            "Forest" => ("#112018", "#EDF3E9", "#99D38E", "#386B37"),
            "Violet" => ("#1B1728", "#F2EEF9", "#B6A1F3", "#6744A4"),
            _ => ("#141414", "#F3F3F3", "#F5F5F5", "#252525")
        };
        return new(Parse(dark ? night : day), Parse(dark ? bright : deep));
    }

    internal static WorkspaceTheme Resolve(AppSettings settings, bool dark)
    {
        var theme = Preset(settings.CaptureDeskPalette, dark);
        var surface = settings.UseCustomBackground ? Parse(settings.BackgroundColor) : theme.Surface;
        var accent = settings.ThemePreset == "Custom" ? Parse(settings.PrimaryColor) : theme.Accent;
        if (!settings.NewYearTheme || !NewYear.InSeason(DateTime.Now) || SystemParameters.HighContrast)
            return new(surface, accent);
        bool day = UsesDarkInk(surface);
        var chrome = settings.UseCustomBackground ? surface : Mix(surface, Parse(day ? "#99AEC6" : "#081528"), day ? .30 : .65);
        var primary = settings.ThemePreset == "Custom" ? accent : Mix(accent, Parse(day ? "#18314C" : "#7D9FC0"), day ? .45 : .74);
        return new(chrome, primary) { Backdrop = surface, Holiday = true };
    }

    internal static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount), (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    private static Color Parse(string hex)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        return Color.FromRgb(color.R, color.G, color.B);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value) => value <= 10 ? value / 3294.6 : Math.Pow((value / 255d + .055) / 1.055, 2.4);
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    // The crossover is where black and white have equal WCAG contrast.
    internal static bool UsesDarkInk(Color color) => Luminance(color) > .179;

    internal static Color Destination(SolidColorBrush brush) =>
        (Color)brush.GetAnimationBaseValue(SolidColorBrush.ColorProperty);

    // WPF interpolates scRGB in linear light. Locate the contrast crossover on
    // the same eased timeline, so opposing text and surface colors never blend.
    private static TimeSpan? InkSwitch(Color from, Color to)
    {
        if (UsesDarkInk(from) == UsesDarkInk(to)) return null;
        double progress = (.179 - Luminance(from)) / (Luminance(to) - Luminance(from));
        double low = 0, high = 1;
        for (int i = 0; i < 10; i++)
        {
            double middle = (low + high) / 2;
            if (Motion.InOut.Ease(middle) < progress) low = middle;
            else high = middle;
        }
        return Motion.PaletteDuration * high;
    }

    internal void Apply(ResourceDictionary resources, bool transparency, bool animate = false)
    {
        bool highContrast = SystemParameters.HighContrast;
        bool holiday = Holiday && !highContrast;
        var chrome = Surface;
        var accent = Accent;
        animate &= Motion.Enabled;
        TimeSpan? Switch(string key, Color target) =>
            animate && resources[key] is SolidColorBrush old ? InkSwitch(old.Color, target) : null;
        var inkSwitch = Switch("Surface", Surface);
        var accentSwitch = Switch("Accent", accent);
        var ink = UsesDarkInk(Surface) ? Colors.Black : Colors.White;
        bool light = ink == Colors.Black;
        // Mid-tone custom surfaces can lose white text when lifted toward white.
        var layer = !light && Luminance(Surface) > .08 ? Colors.Black : Colors.White;
        var panel = Mix(chrome, layer, holiday ? (light ? .16 : .025) : (light ? .68 : .046));
        var field = Mix(chrome, layer, holiday ? (light ? .30 : .052) : (light ? .9 : .085));
        double background = light ? Luminance(chrome) : Math.Max(Luminance(chrome), Luminance(field));
        Color Readable(Color preferred)
        {
            for (int step = 0; step < 20; step++)
            {
                var candidate = Mix(preferred, ink, step / 20d);
                double foreground = Luminance(candidate);
                double ratio = light ? (background + .05) / (foreground + .05) : (foreground + .05) / (background + .05);
                if (ratio >= 4.5) return candidate;
            }
            return ink;
        }
        void Set(string key, Color value, Color accessible, TimeSpan? switchAt = null)
        {
            var brush = new SolidColorBrush(highContrast ? accessible : value);
            if (animate && resources[key] is SolidColorBrush previous && previous.Color != value)
            {
                ColorAnimationBase animation = switchAt is { } time
                    ? new ColorAnimationUsingKeyFrames
                    {
                        KeyFrames = { new DiscreteColorKeyFrame(previous.Color, TimeSpan.Zero), new DiscreteColorKeyFrame(value, time) }
                    }
                    : new ColorAnimation(previous.Color, value, Motion.PaletteDuration) { EasingFunction = Motion.InOut };
                animation.FillBehavior = FillBehavior.Stop;
                // BeginAnimation exposes the destination until WPF's next timing
                // tick. Initialize the clock synchronously so another theme change
                // in the same frame samples the displayed color, not the destination.
                AnimationClock clock = animation.CreateClock();
                brush.ApplyAnimationClock(SolidColorBrush.ColorProperty, clock);
                clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
            }
            else brush.Freeze();
            resources[key] = brush;
        }

        Set("BackdropBase", Backdrop, SystemColors.WindowColor);
        Set("Surface", chrome, SystemColors.WindowColor);
        Set("Shell", Mix(chrome, layer, holiday ? .01 : light ? .35 : .025), SystemColors.WindowColor);
        Set("Card", panel, SystemColors.WindowColor);
        Set("Field", field, SystemColors.WindowColor);
        Set("Text", Readable(holiday ? Parse(light ? "#17283B" : "#C5D1DE") : Mix(ink, Surface, .052)), SystemColors.WindowTextColor, inkSwitch);
        Set("Muted", Readable(holiday ? Parse(light ? "#405367" : "#9AAFC4") : Mix(ink, Surface, light ? .40 : .29)), SystemColors.WindowTextColor, inkSwitch);
        Set("Stroke", Mix(chrome, ink, holiday ? .15 : light ? .18 : .19), SystemColors.WindowTextColor);
        Set("Divider", Mix(chrome, ink, .12), SystemColors.WindowTextColor);
        Set("Hover", Mix(panel, ink, holiday ? .055 : .07), SystemColors.WindowColor);
        Set("Selected", Mix(panel, accent, light ? .13 : .11), SystemColors.WindowColor);
        Set("Accent", accent, SystemColors.HighlightColor);
        Set("AccentOnSurface", Readable(accent), SystemColors.WindowTextColor, inkSwitch);
        Set("AccentText", UsesDarkInk(accent) ? Colors.Black : Colors.White, SystemColors.HighlightTextColor, accentSwitch);
        var danger = Readable(Parse(light ? "#B42325" : "#FF9090"));
        Set("Danger", danger, SystemColors.WindowTextColor, inkSwitch);
        Set("DangerText", UsesDarkInk(danger) ? Colors.Black : Colors.White, SystemColors.WindowColor, inkSwitch);
        Set("Warning", Readable(Parse(light ? "#8A5100" : "#FFC56B")), SystemColors.WindowTextColor, inkSwitch);
        DesignTokens.ApplySurfaces(resources, transparency, animate);
    }
}
