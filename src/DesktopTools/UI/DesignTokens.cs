using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DesktopTools.UI;

/// <summary>Shared dimensions and layered surfaces for controls, never capture pixels.</summary>
internal static class DesignTokens
{
    public static CornerRadius ControlRadius { get; } = new(12);
    public static CornerRadius CompactRadius { get; } = new(7);
    public static CornerRadius PopupRadius { get; } = new(13);
    public static CornerRadius PanelRadius { get; } = new(15);

    public static readonly DependencyProperty ButtonRadiusProperty = DependencyProperty.RegisterAttached("ButtonRadius", typeof(CornerRadius), typeof(DesignTokens), new FrameworkPropertyMetadata(ControlRadius));
    public static CornerRadius GetButtonRadius(DependencyObject value) => (CornerRadius)value.GetValue(ButtonRadiusProperty);
    public static void SetButtonRadius(DependencyObject value, CornerRadius radius) => value.SetValue(ButtonRadiusProperty, radius);
    internal const double ControlHeight = 36;
    internal const double CaptionButtonWidth = 46;
    internal const double CaptionButtonHeight = 36;

    internal static void ApplySurfaces(ResourceDictionary resources, bool transparency, bool animate)
    {
        var surface = WorkspaceTheme.Destination((SolidColorBrush)resources["Surface"]);
        if (!transparency || SystemParameters.HighContrast)
        {
            resources["GlassSurface"] = resources["Surface"];
            resources["GlassRim"] = resources["Stroke"];
            return;
        }

        static Color Lift(Color color, double amount, byte alpha) => Color.FromArgb(alpha,
            (byte)(color.R + (255 - color.R) * amount),
            (byte)(color.G + (255 - color.G) * amount),
            (byte)(color.B + (255 - color.B) * amount));

        bool dark = !WorkspaceTheme.UsesDarkInk(surface);
        byte highlightAlpha = dark ? (byte)205 : (byte)232;
        byte bodyAlpha = dark ? (byte)188 : (byte)218;
        byte depthAlpha = dark ? (byte)218 : (byte)240;

        var glass = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops = new GradientStopCollection
            {
                new(Lift(surface, dark ? .13 : .08, highlightAlpha), 0),
                new(Lift(surface, dark ? .05 : .025, bodyAlpha), .42),
                new(Lift(surface, .01, depthAlpha), 1)
            }
        };
        Set("GlassSurface", glass);
        var rim = new LinearGradientBrush(Color.FromArgb(dark ? (byte)92 : (byte)116, 255, 255, 255),
            WorkspaceTheme.Destination((SolidColorBrush)resources["Stroke"]), 70);
        Set("GlassRim", rim);

        void Set(string key, LinearGradientBrush brush)
        {
            if (animate && resources[key] is LinearGradientBrush previous &&
                previous.GradientStops.Count == brush.GradientStops.Count)
            {
                for (int i = 0; i < brush.GradientStops.Count; i++)
                {
                    var stop = brush.GradientStops[i];
                    var from = previous.GradientStops[i].Color;
                    if (from != stop.Color)
                        stop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(from, stop.Color, Motion.PaletteDuration)
                        { EasingFunction = Motion.InOut, FillBehavior = FillBehavior.Stop });
                }
            }
            if (brush.CanFreeze) brush.Freeze();
            resources[key] = brush;
        }
    }
}
