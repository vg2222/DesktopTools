using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;

namespace DesktopTools.UI;

// The header and widget share a clock, but the banner has room for display type.
internal sealed class WinterCountdown : StackPanel
{
    private static readonly Brush Gold = new SolidColorBrush(Color.FromRgb(248, 212, 154));
    private static readonly Brush Ice = new SolidColorBrush(Color.FromRgb(220, 234, 249));
    private static readonly Brush MutedIce = new SolidColorBrush(Color.FromRgb(168, 193, 221));
    private readonly TextBlock target;
    private readonly TextBlock? greetingYear;
    private readonly TextBlock[] digits = new TextBlock[4];
    private readonly int[] last = [-1, -1, -1, -1];
    private int targetYear;
    private bool celebrating;
    internal Border Target { get; }

    internal WinterCountdown(bool compact)
    {
        Orientation = Orientation.Horizontal;
        HorizontalAlignment = HorizontalAlignment.Center;
        Margin = new Thickness(0, compact ? 8 : 6, 0, 0);
        target = Label("", compact ? 16 : 18, Gold);
        if (!compact)
        {
            greetingYear = Label("", 54, Ice);
            greetingYear.Visibility = Visibility.Collapsed;
            greetingYear.Margin = new Thickness(0, 3, 0, 0);
            Typography.SetNumeralAlignment(greetingYear, FontNumeralAlignment.Tabular);
        }
        Target = new Border
        {
            Child = target,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        string[] units = [L.T("DAYS"), L.T("HOURS"), L.T("MINUTES"), L.T("SECONDS")];
        for (int i = 0; i < digits.Length; i++)
        {
            if (i > 0) Children.Add(Separator(compact));
            var column = new StackPanel { Width = compact ? 56 : 68 };
            digits[i] = Label("", compact ? 26 : 44, Ice);
            if (!compact) digits[i].FontWeight = FontWeights.Medium;
            digits[i].LineHeight = compact ? 31 : 52;
            digits[i].LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            Typography.SetNumeralAlignment(digits[i], FontNumeralAlignment.Tabular);
            column.Children.Add(digits[i]);
            string name = compact ? units[i] : L.Culture.TextInfo.ToTitleCase(units[i].ToLower(L.Culture));
            var unit = Label(name, compact ? 9 : 13, MutedIce);
            if (!compact) unit.FontWeight = FontWeights.Medium;
            unit.Margin = new Thickness(0, 1, 0, 0);
            column.Children.Add(new Viewbox { Child = unit, StretchDirection = StretchDirection.DownOnly,
                Height = compact ? 14 : 19, HorizontalAlignment = HorizontalAlignment.Center });
            Children.Add(column);
        }
    }

    private static FrameworkElement Separator(bool compact)
    {
        if (compact)
            return new Border { Width = 1, Height = 30, Margin = new Thickness(5, 0, 5, 0),
                Background = MutedIce, Opacity = .34, SnapsToDevicePixels = true, VerticalAlignment = VerticalAlignment.Center };
        var dots = new Grid { Width = 22, Height = 19, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 17, 0, 0) };
        for (int i = 0; i < 2; i++)
            dots.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2),
                Background = MutedIce, Opacity = .8, VerticalAlignment = i == 0 ? VerticalAlignment.Top : VerticalAlignment.Bottom });
        return dots;
    }

    internal Border BuildWidget()
    {
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(14, 0, 14, 0), Tag = "winter-widget-face" };
        face.Children.Add(new Viewbox { Child = Target, Height = 23, StretchDirection = StretchDirection.DownOnly });
        face.Children.Add(this);
        var shade = new LinearGradientBrush { StartPoint = new Point(.5, 0), EndPoint = new Point(.5, 1) };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(40, 6, 14, 30), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(153, 6, 17, 35), .30));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(190, 6, 17, 35), .62));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(219, 6, 17, 35), 1));
        shade.Freeze();
        var card = new Border
        {
            Tag = "winter-countdown-widget", Width = 300, Height = 144, CornerRadius = new CornerRadius(18),
            Margin = new Thickness(0, 64, 24, 0), HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top, Background = WinterImages.Frame(WinterImages.Home.Value),
            Child = new Border { Background = shade, CornerRadius = new CornerRadius(18),
                BorderBrush = new SolidColorBrush(Color.FromArgb(72, 179, 212, 244)), BorderThickness = new Thickness(1),
                Child = face }
        };
        return card;
    }

    internal FrameworkElement BuildBanner()
    {
        if (greetingYear == null) throw new InvalidOperationException("The desktop widget has its own layout.");
        var face = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, MinWidth = 338 };
        var heading = new Grid { Margin = new Thickness(11, 0, 11, 0) };
        heading.ColumnDefinitions.Add(new ColumnDefinition());
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i = 0; i <= 2; i += 2)
        {
            var glow = new LinearGradientBrush(Color.FromArgb(0, 245, 204, 148),
                Color.FromArgb(175, 245, 204, 148), new Point(i == 0 ? 0 : 1, .5), new Point(i == 0 ? 1 : 0, .5));
            glow.Freeze();
            var rule = new Border { Background = glow, Height = 1, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(rule, i);
            heading.Children.Add(rule);
        }
        Grid.SetColumn(Target, 1);
        Target.Margin = new Thickness(14, 0, 14, 0);
        heading.Children.Add(Target);
        face.Children.Add(heading);
        face.Children.Add(this);
        face.Children.Add(greetingYear);
        return face;
    }

    private static TextBlock Label(string text, double size, Brush color)
    {
        var label = Ui.Text(text, size, true);
        label.Foreground = color;
        label.FontWeight = FontWeights.SemiBold;
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.NoWrap;
        label.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        return label;
    }

    internal void Update(DateTime now)
    {
        var left = NewYear.Remaining(now);
        bool midnight = left == TimeSpan.Zero;
        int year = NewYear.Year(now);
        if (targetYear != year || celebrating != midnight)
        {
            targetYear = year;
            celebrating = midnight;
            if (greetingYear != null)
            {
                target.Text = midnight ? L.T("Happy New Year!") : L.F($"Countdown to {year}");
                greetingYear.Visibility = midnight ? Visibility.Visible : Visibility.Collapsed;
                greetingYear.Text = year.ToString(L.Culture);
            }
            else target.Text = midnight ? L.T("Happy New Year!") + " " + year : L.F($"Until {year}");
        }
        Visibility = midnight ? Visibility.Collapsed : Visibility.Visible;
        if (midnight) return;
        Span<int> values = stackalloc int[] { left.Days, left.Hours, left.Minutes, left.Seconds };
        for (int i = 0; i < values.Length; i++)
        {
            if (last[i] == values[i]) continue;
            last[i] = values[i];
            digits[i].Text = values[i].ToString("00", L.Culture);
        }
        AutomationProperties.SetName(this, NewYear.Caption(now));
    }
}
