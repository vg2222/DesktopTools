using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private readonly ResourceDictionary deskPageResources = new();

    private sealed record DeskPalette(string Base, string Header, string Panel, string Tools, string Preview,
        string Metal, string Edge, string Text, string Muted, string Primary, string PrimaryShadow);

    internal void ApplyCaptureDeskPalette()
    {
        var palette = controller.Settings.CaptureDeskPalette switch
        {
            "Cool Steel" => new DeskPalette("#0B141E", "#14212E", "#142332", "#203346", "#101B25", "#A4C8EB", "#8BAAC3", "#EDF4FA", "#BDCFDF", "#E2EDF7", "#B6C7D9"),
            "Warm Graphite" => new DeskPalette("#171411", "#2B2520", "#25211D", "#3B322B", "#1C1815", "#F0CB9F", "#AE9C88", "#F5F0E9", "#CDC3B9", "#FAF0E0", "#DDD0BE"),
            "Obsidian" => new DeskPalette("#080809", "#121213", "#141415", "#202022", "#09090A", "#E9EBF4", "#C2C5D0", "#FAFAFB", "#CECFD4", "#FFFFFF", "#D1D1D6"),
            _ => new DeskPalette("#111112", "#222223", "#1B1B1C", "#29292B", "#111112", "#DDDEE4", "#A9A9AE", "#F3F3F4", "#C6C6C9", "#F1F1F2", "#D0D0D2")
        };
        bool contrast = SystemParameters.HighContrast;
        bool glass = controller.Settings.Transparency && !contrast;
        bool animate = IsLoaded && Motion.Enabled;
        Color Read(string value) => (Color)ColorConverter.ConvertFromString(value);
        Color Tint(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
        var baseColor = Read(palette.Base);
        var header = Read(palette.Header);
        var panel = Read(palette.Panel);
        var tools = Read(palette.Tools);
        var metal = Read(palette.Metal);
        var edge = Read(palette.Edge);
        var text = Read(palette.Text);
        var muted = Read(palette.Muted);
        var stroke = Tint(edge, contrast ? (byte)255 : (byte)92);
        var face = contrast ? SystemColors.HighlightColor : Read(palette.Primary);
        var faceShade = contrast ? face : Read(palette.PrimaryShadow);
        if (contrast)
        {
            baseColor = header = panel = tools = SystemColors.WindowColor;
            text = muted = stroke = SystemColors.WindowTextColor;
        }

        Solid("DeskShell", baseColor);
        Solid("DeskText", text);
        Solid("DeskMuted", muted);
        Solid("DeskFocus", contrast ? SystemColors.WindowTextColor : Read(palette.Primary));
        Solid("DeskInk", contrast ? SystemColors.HighlightTextColor : Color.FromRgb(19, 20, 22));
        Solid("DeskPreview", contrast ? baseColor : Read(palette.Preview));
        Solid("DeskStroke", stroke);
        Solid("DeskRule", contrast ? stroke : Tint(edge, 63));
        Solid("DeskSecondary", contrast ? baseColor : Tint(metal, 28));
        Solid("DeskCard", panel);
        Solid("DeskField", tools);
        Solid("DeskHover", contrast ? baseColor : Tint(Color.Multiply(tools, 1.15f), 255));
        Solid("DeskSelected", contrast ? baseColor : Tint(Color.Multiply(tools, 1.30f), 255));
        Solid("DeskLogoShade", contrast ? text : Tint(metal, 135));
        Linear("DeskHeader", new(.22, 0), new(.88, 1), [(0, header), (1, baseColor)]);
        Linear("DeskPrimary", new(.12, 0), new(.85, 1), [(0, face), (1, faceShade)]);
        Linear("DeskRecentPanel", new(.14, 0), new(.76, 1), [(0, Tint(panel, glass ? (byte)205 : (byte)255)), (1, Tint(baseColor, glass ? (byte)236 : (byte)255))]);
        Linear("DeskToolsPanel", new(.9, 0), new(.29, 1), [(0, Tint(tools, glass ? (byte)198 : (byte)255)), (.55, Tint(panel, glass ? (byte)204 : (byte)255)), (1, Tint(tools, glass ? (byte)214 : (byte)255))]);
        Linear("DeskPanelRim", new(.83, 0), new(.22, 1), [(0, glass ? Tint(edge, (byte)(controller.Settings.CaptureDeskPalette == "Obsidian" ? 200 : 127)) : stroke), (.56, stroke), (1, glass ? Tint(edge, 58) : stroke)]);
        Linear("DeskWave", new(.31, .87), new(.68, .15), [(0, Tint(metal, 0)), (.35, Tint(metal, glass ? (byte)20 : (byte)0)), (.54, Tint(metal, glass ? (byte)62 : (byte)0)), (.68, Tint(metal, glass ? (byte)29 : (byte)0)), (1, Tint(metal, 0))]);
        Radial("DeskHalo", [(0, Tint(metal, glass ? (byte)63 : (byte)0)), (.5, Tint(metal, glass ? (byte)20 : (byte)0)), (1, Tint(metal, 0))]);
        ApplyDeskPageResources(deskPageResources);
        return;

        void Animate(Animatable target, DependencyProperty property, Color? previous, Color color)
        {
            if (animate && previous is { } from && from != color)
                target.BeginAnimation(property, new ColorAnimation(from, color, Motion.PaletteDuration) { EasingFunction = Motion.InOut, FillBehavior = FillBehavior.Stop });
        }

        void Solid(string key, Color color)
        {
            var previous = Resources[key] as SolidColorBrush;
            if (previous != null && (animate ? (Color)previous.GetAnimationBaseValue(SolidColorBrush.ColorProperty) : previous.Color) == color) return;
            // Resources can be frozen by WPF after lookup. Animate the replacement before sharing it.
            var brush = new SolidColorBrush(color);
            Animate(brush, SolidColorBrush.ColorProperty, previous?.Color, color);
            Resources[key] = brush;
        }

        void Gradient(string key, Func<GradientBrush> create, (double Offset, Color Color)[] stops)
        {
            var previous = Resources[key] as GradientBrush;
            if (previous != null && previous.GradientStops.Select(stop => animate
                ? (Color)stop.GetAnimationBaseValue(GradientStop.ColorProperty) : stop.Color).SequenceEqual(stops.Select(stop => stop.Color))) return;
            var brush = create();
            for (int i = 0; i < stops.Length; i++)
            {
                var (offset, color) = stops[i];
                var stop = new GradientStop(color, offset);
                Animate(stop, GradientStop.ColorProperty, previous?.GradientStops[i].Color, color);
                brush.GradientStops.Add(stop);
            }
            Resources[key] = brush;
        }

        void Linear(string key, Point start, Point end, (double, Color)[] stops) =>
            Gradient(key, () => new LinearGradientBrush { StartPoint = start, EndPoint = end }, stops);

        void Radial(string key, (double, Color)[] stops) => Gradient(key, () => new RadialGradientBrush
        {
            Center = new Point(.98, .07), GradientOrigin = new Point(.98, .07), RadiusX = .83, RadiusY = .9
        }, stops);
    }

    private void ApplyDeskPageResources(ResourceDictionary destination)
    {
        // Existing pages keep their shared controls with the same window-scoped palette as Home.
        foreach (var (key, token) in new[]
        {
            ("Surface", "DeskShell"), ("Shell", "DeskHeader"), ("Card", "DeskCard"), ("Field", "DeskField"),
            ("Hover", "DeskHover"), ("Selected", "DeskSelected"), ("Text", "DeskText"), ("Muted", "DeskMuted"),
            ("Accent", "DeskFocus"), ("AccentText", "DeskInk"), ("Stroke", "DeskStroke"), ("Divider", "DeskRule"),
            ("GlassSurface", "DeskRecentPanel"), ("GlassRim", "DeskPanelRim")
        })
        {
            var brush = Resources[token];
            if (!ReferenceEquals(destination[key], brush)) destination[key] = brush;
        }
    }
}
