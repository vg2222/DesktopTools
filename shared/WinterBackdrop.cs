using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopTools.Presentation;

// Sits below controls so snow cannot intercept input or obscure form fields.
internal sealed class WinterBackdrop : Grid
{
    private static readonly Lazy<BitmapSource> Night = new(() => Load("backdrop"));
    private static readonly Lazy<BitmapSource> Day = new(() => Load("day"));
    private static BitmapSource Load(string name)
    {
        using var stream = typeof(WinterBackdrop).Assembly.GetManifestResourceStream($"DesktopTools.Winter.{name}.png")
            ?? throw new InvalidOperationException("Missing winter backdrop.");
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private readonly Border picture = new();
    private readonly Snowfall flakes = new() { PauseWhenInactive = true };
    private readonly Func<bool> enabled, dark, animate;
    private readonly double strength;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private (bool Show, bool Dark, bool Motion, Size Size)? last;

    internal static bool Season(DateTime date) => date.Month == 12 || date is { Month: 1, Day: <= 14 };

    internal WinterBackdrop(Func<bool> enabled, Func<bool> dark, Func<bool> animate, double strength)
    {
        this.enabled = enabled;
        this.dark = dark;
        this.animate = animate;
        this.strength = strength;
        IsHitTestVisible = false;
        ClipToBounds = true;
        Children.Add(picture);
        Children.Add(flakes);
        timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { Refresh(); timer.Start(); }
            else { timer.Stop(); last = null; }
        };
        SizeChanged += (_, _) => Refresh();
        Refresh();
    }

    internal void Refresh()
    {
        bool show = enabled() && Season(DateTime.Now) && !SystemParameters.HighContrast;
        bool night = dark(), motion = IsVisible && show && animate() && SystemParameters.ClientAreaAnimation;
        var state = (show, night, motion, RenderSize);
        if (last == state) return;
        last = state;
        flakes.Configure(motion, night);
        picture.Opacity = show ? strength : 0;
        if (!show) return;
        if (strength > 0)
        {
            var image = night ? Night.Value : Day.Value;
            if (picture.Background is not ImageBrush brush || brush.ImageSource != image)
                picture.Background = new ImageBrush(image) { Stretch = Stretch.Fill };
        }
    }
}
