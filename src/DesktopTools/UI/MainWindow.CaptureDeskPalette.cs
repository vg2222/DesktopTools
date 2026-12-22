using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private readonly ResourceDictionary deskPageResources = new();

    internal void ApplyCaptureDeskPalette()
    {
        winterBackground?.Refresh();
        var resources = Application.Current.Resources;
        Color Read(string key) => WorkspaceTheme.Destination((SolidColorBrush)resources[key]);
        static Color Tint(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
        bool contrast = SystemParameters.HighContrast;
        bool glass = controller.Settings.Transparency && !contrast;
        bool winterGlass = glass && controller.Settings.NewYearTheme && Core.NewYear.InSeason(DateTime.Now);
        Brush WinterSurface(string key, double opacity)
        {
            var source = (SolidColorBrush)resources[key];
            if (!winterGlass) return source;
            // Follow the shared palette transition without fading text, icons or captured pixels.
            var tint = new SolidColorBrush { Opacity = opacity };
            BindingOperations.SetBinding(tint, SolidColorBrush.ColorProperty,
                new Binding(nameof(SolidColorBrush.Color)) { Source = source, Mode = BindingMode.OneWay });
            return tint;
        }
        Resources["DeskTopBar"] = WinterSurface("Shell", .72);
        Resources["DeskNavigationSurface"] = WinterSurface("Surface", .70);
        Resources["DeskEmptyGallery"] = WinterSurface("Surface", .36);
        var baseColor = Read("Surface");
        var panel = Read("Card");
        var face = Read("Accent");
        var edge = Read("Text");
        var stroke = Read("Stroke");
        // Share the actual brushes, including their transition clocks, with utility
        // windows. Only the dashboard-specific gradients need local animation.
        bool animate = IsLoaded && Motion.Enabled;
        Resources["DeskShell"] = Resources["DeskPreview"] = resources["Surface"];
        Resources["DeskText"] = resources["Text"];
        Resources["DeskMuted"] = resources["Muted"];
        Resources["DeskFocus"] = Resources["DeskLogoShade"] = resources["AccentOnSurface"];
        Resources["DeskInk"] = resources["AccentText"];
        Resources["DeskStroke"] = resources["Stroke"];
        Resources["DeskRule"] = resources["Divider"];
        Resources["DeskSecondary"] = Resources["DeskField"] = resources["Field"];
        Resources["DeskCard"] = resources["Card"];
        Resources["DeskHover"] = resources["Hover"];
        Resources["DeskSelected"] = resources["Selected"];
        // Keep header ink and its surface on the same theme clock, including
        // changes made while an embedded editor is being attached.
        Resources["DeskHeader"] = resources["Shell"];
        Resources["DeskPrimary"] = resources["Accent"];
        Linear("DeskRecentPanel", new(0, 0), new(0, 1), [(0, Tint(panel, glass ? (byte)228 : (byte)255)), (1, Tint(baseColor, glass ? (byte)242 : (byte)255))]);
        Linear("DeskPanelRim", new(0, 0), new(0, 1), [(0, glass ? Tint(edge, 72) : stroke), (.5, stroke), (1, glass ? Tint(edge, 36) : stroke)]);
        Radial("DeskHalo", [(0, Tint(face, glass ? (byte)8 : (byte)0)), (.55, Tint(face, glass ? (byte)3 : (byte)0)), (1, Tint(face, 0))]);
        ApplyDeskPageResources(deskPageResources);
        return;

        void Animate(Animatable target, DependencyProperty property, Color? previous, Color color)
        {
            if (animate && previous is { } from && from != color)
                Motion.StartAtCurrentFrame(target, property, new ColorAnimation(from, color, Motion.PaletteDuration) { EasingFunction = Motion.InOut, FillBehavior = FillBehavior.Stop });
        }

        void Gradient(string key, Func<GradientBrush> create, (double Offset, Color Color)[] stops)
        {
            var previous = Resources[key] as GradientBrush;
            if (previous != null && previous.GradientStops.Count == stops.Length &&
                previous.GradientStops.Select((stop, i) => (animate || !stop.HasAnimatedProperties) &&
                    (Color)stop.GetAnimationBaseValue(GradientStop.ColorProperty) == stops[i].Color).All(equal => equal)) return;
            var brush = create();
            for (int i = 0; i < stops.Length; i++)
            {
                var (offset, color) = stops[i];
                var stop = new GradientStop(color, offset);
                Animate(stop, GradientStop.ColorProperty, previous != null && i < previous.GradientStops.Count
                    ? previous.GradientStops[i].Color : null, color);
                brush.GradientStops.Add(stop);
            }
            Resources[key] = brush;
        }

        void Linear(string key, Point start, Point end, (double, Color)[] stops) =>
            Gradient(key, () => new LinearGradientBrush { StartPoint = start, EndPoint = end }, stops);

        void Radial(string key, (double, Color)[] stops) => Gradient(key, () => new RadialGradientBrush
        {
            Center = new Point(.85, .04), GradientOrigin = new Point(.85, .04), RadiusX = .75, RadiusY = .55
        }, stops);
    }

    private void ApplyDeskPageResources(ResourceDictionary destination)
    {
        foreach (var (key, token) in new[]
        {
            ("Surface", "DeskShell"), ("Shell", "DeskHeader"), ("Card", "DeskCard"), ("Field", "DeskField"),
            ("Hover", "DeskHover"), ("Selected", "DeskSelected"), ("Text", "DeskText"), ("Muted", "DeskMuted"),
            ("Accent", "DeskPrimary"), ("AccentOnSurface", "DeskFocus"), ("AccentText", "DeskInk"), ("Stroke", "DeskStroke"), ("Divider", "DeskRule"),
            ("GlassSurface", "DeskRecentPanel"), ("GlassRim", "DeskPanelRim")
        })
        {
            var brush = Resources[token];
            if (!ReferenceEquals(destination[key], brush)) destination[key] = brush;
        }
    }
}
