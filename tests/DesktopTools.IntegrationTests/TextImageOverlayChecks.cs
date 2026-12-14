using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Core;
using DesktopTools.Extras;

internal static class TextImageOverlayChecks
{
    public static void Run()
    {
        var installed = new[] { new OcrLanguage("ja-JP", "日本語"), new OcrLanguage("ru-RU", "Русский"), new OcrLanguage("en-US", "English") };
        var choices = LocalOcr.WindowsChoices(installed);
        if (LocalOcr.SelectChoice(choices, new AppSettings().ScreenTextLanguage)?.Tag != "auto" ||
            LocalOcr.SelectChoice(choices, "ru-RU")?.Tag != "ru-RU" || LocalOcr.WindowsChoices([]).Count != 0)
            throw new Exception("Automatic OCR lost the default, a saved manual choice, or the no-engine state.");
        if (LocalOcr.OtherAlphabet(installed, "en-US")?.Tag != "ru-RU" || LocalOcr.OtherAlphabet(installed, "ru-RU")?.Tag != "en-US" ||
            LocalOcr.OtherAlphabet([installed[2]], "en-US") != null)
            throw new Exception("Automatic OCR did not pair the installed Latin and Cyrillic readers.");
        var image = new RenderTargetBitmap(300, 100, 144, 144, PixelFormats.Pbgra32);
        var layout = new OcrLayout(300, 100, [
            new("One", new Rect(10, 10, 75, 20), 0),
            new("Two", new Rect(15, 18, 75, 20), 1),
            new("Three", new Rect(240, 85, 60, 15), 2)
        ]);
        string? copied = null;
        var selectionLayer = TextSelectionView.SelectionLayer(image, layout, text => copied = text);
        selectionLayer.Measure(new Size(300, 100));
        selectionLayer.Arrange(new Rect(0, 0, 300, 100));
        var clear = new RenderTargetBitmap(300, 100, 96, 96, PixelFormats.Pbgra32);
        clear.Render(selectionLayer);
        var pixels = new byte[300 * 100 * 4];
        clear.CopyPixels(pixels, 300 * 4, 0);
        if (pixels.Any(b => b != 0) || copied != null) throw new Exception("Idle OCR layer changed the image or clipboard.");
        const string longLine = "Troisième ligne nettement plus longue que son emplacement initial.";
        var overlay = TextImageOverlay.Create(layout, "Uno\r\nDos\r\n" + longLine, text => copied = text);
        var lines = overlay.Children.OfType<Button>().ToArray();
        if (lines.Length != 3 || copied != null) throw new Exception("Overlapping OCR boxes lost lines or copied text before activation.");
        var bounds = lines.Select(line => new Rect(Canvas.GetLeft(line), Canvas.GetTop(line), line.Width, line.Height)).ToArray();
        for (int i = 0; i < bounds.Length; i++)
        {
            if (!new Rect(0, 0, 300, 100).Contains(bounds[i]) || bounds.Take(i).Any(other =>
                Rect.Intersect(other, bounds[i]) is { Width: > 0, Height: > 0 }))
                throw new Exception("A line was clipped or covered another copy target.");
        }
        lines[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (copied != longLine || !AutomationProperties.GetName(lines[2]).Contains(longLine))
            throw new Exception("The complete translated line was unavailable to copy or accessibility tools.");

        OcrLayout? sent = null;
        var view = new TextSelectionView(image, _ => { }, _ => throw new Exception("Lost the image during translation."),
            translateLayout: (original, selection) => { if (original == image) sent = selection; });
        view.ShowForTest(layout);
        view.Model!.SetOverride(1, "Fixed");
        view.Model.SelectLine(1);
        view.TranslateText();
        if (sent?.Words.Count != 1 || sent.Words[0].Text != "Fixed" || sent.Words[0].Bounds != layout.Words[1].Bounds)
            throw new Exception("Translation lost the selected line, original pixel coordinates or corrections.");
        Console.WriteLine("PASS In-image OCR and translation preserve copy targets, full lines and edited selections.");
    }
}
