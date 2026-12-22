using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopTools.Extras;

internal static class WinterImages
{
    internal static readonly Lazy<BitmapSource> Home = new(() => Load("home"));
    internal static readonly Lazy<BitmapSource> Polar = new(() => Load("polar"));
    internal static readonly Lazy<BitmapSource> Aurora = new(() => Load("aurora"));

    private static BitmapSource Load(string name)
    {
        using var stream = typeof(WinterImages).Assembly.GetManifestResourceStream($"DesktopTools.Winter.{name}.png")
            ?? throw new InvalidOperationException(name);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    internal static Brush Frame(BitmapSource image)
    {
        var brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        brush.Freeze();
        return brush;
    }
}
