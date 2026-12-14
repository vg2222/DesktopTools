using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Extras;

internal static class ImageReviewChecks
{
    // Explicit, local-only inputs. Do not copy fixture images into source control.
    internal static async Task RunAsync(string[] paths)
    {
        using var controller = new AppController(true);
        controller.ApplyTheme();
        foreach (var path in paths)
        {
            using var stream = File.OpenRead(path);
            var source = BitmapFrame.Create(stream, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.OnLoad);
            source.Freeze();
            Console.WriteLine($"{source.PixelWidth}×{source.PixelHeight}");
            var layout = await LocalOcr.RecognizeWordsAsync(source, LocalOcr.AutomaticTag);
            Console.WriteLine(string.Join(" ", layout.Words.Select(w => w.Text)));
            if (Environment.GetEnvironmentVariable("DESKTOPTOOLS_OCR_SWEEP") == "1")
                foreach (var prep in new[] { "gray", "plain", "ink" })
                foreach (int scale in new[] { 2, 3, 4, 5 })
                    Console.WriteLine($"{prep}@{scale}: " + (await LocalOcr.ReadVariantAsync(source, "en-US", prep, scale, "hq")).ReplaceLineEndings(" "));
            var codes = await Task.Run(() => QrResultsWindow.Decode(source));
            if (codes.Length == 0) continue;
            Console.WriteLine($"Codes: {codes.Length}");
            await QrResultsWindow.ReadAsync(source, Console.WriteLine);
            var window = Application.Current.Windows.OfType<QrResultsWindow>().Single();
            try
            {
                var root = (DockPanel)((Border)window.Content).Child;
                var body = root.Children.OfType<Grid>().Single();
                var value = body.Children.OfType<TextBox>().Single();
                var preview = (Image)body.Children.OfType<Border>().Single().Child;
                var next = root.Children.OfType<DockPanel>().SelectMany(d => d.Children.OfType<StackPanel>())
                    .SelectMany(p => p.Children.OfType<Button>()).SingleOrDefault(b => Equals(b.Tag, "qr-next"));
                for (int i = 0; i < codes.Length; i++)
                {
                    await Task.Delay(280); window.UpdateLayout();
                    if (value.Text != codes[i] || preview.Source is not CroppedBitmap crop || crop.PixelWidth < 10)
                        throw new Exception("Mismatched QR text and preview");
                    var target = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    target.Render(window);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(target));
                    using var file = File.Create($"qr-review-{i}.png");
                    encoder.Save(file);
                    next?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                if (value.Text != codes[0]) throw new Exception("QR navigation did not wrap");
            }
            finally { window.Close(); }
        }
    }
}
