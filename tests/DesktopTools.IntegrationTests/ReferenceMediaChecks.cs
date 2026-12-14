using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Extras;
using DesktopTools.Localization;
using QRCoder;

internal static class ReferenceMediaChecks
{
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;
    private static System.Collections.Generic.IEnumerable<DependencyObject> Children(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Children(child)) yield return nested; }
    }
    private static void Render(Window window, string name)
    {
        window.UpdateLayout();
        var buttons = Children(window).OfType<Button>().Where(b => b.IsVisible && b.ActualWidth > 0).ToArray();
        var bounds = buttons.Select(button =>
        {
            var measured = button.TransformToAncestor(window).TransformBounds(new Rect(button.RenderSize));
            if (window is not QrCodeWindow || FindViewport(button) is not { } viewport) return measured;
            var clip = viewport.TransformToAncestor(window).TransformBounds(new Rect(viewport.RenderSize));
            if (measured.Left < clip.Left - 1 || measured.Right > clip.Right + 1)
                throw new InvalidOperationException(name + ": button escapes the QR viewport horizontally: " + AutomationProperties.GetName(button));
            return Rect.Intersect(measured, clip);
        }).ToArray();
        for (int i = 0; i < bounds.Length; i++)
        {
            if (bounds[i].Right > window.ActualWidth + 1 || bounds[i].Bottom > window.ActualHeight + 1)
                throw new InvalidOperationException(name + ": button escapes window: " + AutomationProperties.GetName(buttons[i]));
            for (int j = i + 1; j < bounds.Length; j++)
            {
                var overlap = Rect.Intersect(bounds[i], bounds[j]);
                if (!overlap.IsEmpty && overlap.Width > 1 && overlap.Height > 1) throw new InvalidOperationException(name + ": overlapping controls");
            }
        }
        var image = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32); image.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image)); using var output = File.Create(name + ".png"); encoder.Save(output);
    }

    private static ScrollContentPresenter? FindViewport(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent != null; parent = VisualTreeHelper.GetParent(parent))
            if (parent is ScrollContentPresenter viewport) return viewport;
        return null;
    }

    private static void CheckQrWorkspace(QrCodeWindow qr)
    {
        void CheckPreview()
        {
            qr.UpdateLayout();
            var preview = Field<Image>(qr, "preview");
            if (!preview.IsVisible || Math.Min(preview.ActualWidth, preview.ActualHeight) < 150)
                throw new InvalidOperationException("The compact QR preview is missing or too small to inspect");
            foreach (var control in new FrameworkElement[] { preview, Field<Button>(qr, "save"), Field<Button>(qr, "copy") })
            {
                var bounds = control.TransformToAncestor(qr).TransformBounds(new Rect(control.RenderSize));
                if (bounds.Left < -1 || bounds.Right > qr.ActualWidth + 1 || bounds.Top < -1 || bounds.Bottom > qr.ActualHeight + 1)
                    throw new InvalidOperationException("QR preview or export action is out of view: " + AutomationProperties.GetName(control));
            }
        }
        CheckPreview();
        qr.Width = qr.MinWidth; qr.Height = qr.MinHeight;
        var fileName = Field<TextBox>(qr, "fileName");
        fileName.BringIntoView(); CheckPreview();
        var viewport = FindViewport(fileName) ?? throw new InvalidOperationException("QR settings have no scroll viewport");
        var field = fileName.TransformToAncestor(viewport).TransformBounds(new Rect(fileName.RenderSize));
        if (field.Top < -1 || field.Bottom > viewport.ActualHeight + 1)
            throw new InvalidOperationException("The last QR setting could not scroll fully into view");
    }
    internal static Task CheckQrCorners()
    {
        const string payload = "https://example.com/qr?source=DesktopTools";
        foreach (var style in Enum.GetValues<QrCodeWindow.ModuleStyle>())
        foreach (var size in new[] { 256, 512, 1024, 2048 })
        {
            using var stream = new MemoryStream(QrCodeWindow.CreatePng(payload, size, Colors.Black, Colors.White,
                QRCodeGenerator.ECCLevel.M, style));
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (!QrResultsWindow.Decode(frame).Contains(payload))
                throw new InvalidOperationException($"Could not scan {style} at {size}px");
            if (size != 512) continue;
            using var data = QRCodeGenerator.GenerateQrCode(payload, QRCodeGenerator.ECCLevel.M, forceUtf8: true,
                eciMode: QRCodeGenerator.EciMode.Utf8);
            var matrix = data.ModuleMatrix;
            int scale = size / matrix.Count, offset = (size - scale * matrix.Count) / 2;
            var gray = new FormatConvertedBitmap(frame, PixelFormats.Gray8, null, 0);
            byte[] pixels = new byte[size * size];
            gray.CopyPixels(pixels, size, 0);
            int last = matrix.Count - 11;
            bool Styled(int x, int y) => pixels[(offset + y * scale) * size + offset + x * scale] > 0;
            bool rounded = style != QrCodeWindow.ModuleStyle.Square;
            foreach (var (x, y) in new[] { (4, 4), (last, 4), (4, last) })
                if (Styled(x, y) != rounded || Styled(x + 2, y + 2) != rounded)
                    throw new InvalidOperationException($"Finder at {x},{y} did not follow {style}");
            for (int y = 4; y < matrix.Count - 4; y++)
            for (int x = 4; x < matrix.Count - 4; x++)
            {
                if (!matrix[y][x] || (x < 11 && (y < 11 || y >= last)) || (x >= last && y < 11)) continue;
                bool exposed = !matrix[y - 1][x] && !matrix[y][x - 1];
                if (Styled(x, y) != (rounded && exposed))
                    throw new InvalidOperationException($"Incorrect exposed or joined corner at {x},{y} in {style}");
            }
        }
        var dense = string.Concat(Enumerable.Repeat("DesktopTools · Пример · 1234567890\n", 12));
        foreach (var style in Enum.GetValues<QrCodeWindow.ModuleStyle>())
        {
            using var stream = new MemoryStream(QrCodeWindow.CreatePng(dense, 512, Colors.Black, Colors.White,
                QRCodeGenerator.ECCLevel.H, style));
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (!QrResultsWindow.Decode(frame).Contains(dense))
                throw new InvalidOperationException($"Dense Unicode QR failed to scan for {style}");
        }
        return Task.CompletedTask;
    }

    internal static async Task RunAsync()
    {
        await CheckQrCorners();
        using var controller = new AppController(true);
        const string text = "https://example.com/qr?source=DesktopTools";
        var foreground = Color.FromRgb(15, 44, 75);
        var background = Color.FromRgb(255, 242, 211);
        foreach (var style in Enum.GetValues<QrCodeWindow.ModuleStyle>())
        foreach (var correction in new[] { QRCodeGenerator.ECCLevel.L, QRCodeGenerator.ECCLevel.M, QRCodeGenerator.ECCLevel.Q, QRCodeGenerator.ECCLevel.H })
        {
            byte[] png = QrCodeWindow.CreatePng(text, 512, foreground, background, correction, style);
            using var stream = new MemoryStream(png);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            if (!QrResultsWindow.Decode(frame).Contains(text))
                throw new InvalidOperationException($"QR failed to decode for {style} and {correction}");
            var pixel = new byte[4];
            var bitmap = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            bitmap.CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
            if (frame.PixelWidth != 512 || frame.PixelHeight != 512
                || !pixel.SequenceEqual(new byte[] { background.B, background.G, background.R, 255 }))
                throw new InvalidOperationException("The selected QR export size or opaque quiet zone color was lost");
            File.WriteAllBytes($"qr-decode-{style}-{correction}.png", png);
        }
        bool lowContrastRejected = false;
        try { QrCodeWindow.CreatePng(text, 512, Colors.White, Colors.LightYellow, QRCodeGenerator.ECCLevel.M, QrCodeWindow.ModuleStyle.Square); }
        catch (ArgumentException) { lowContrastRejected = true; }
        if (!lowContrastRejected) throw new InvalidOperationException("QR accepted foreground and background without adequate contrast");

        var pixels = Enumerable.Repeat((byte)245, 640 * 360 * 4).ToArray(); for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
        var sample = BitmapSource.Create(640, 360, 96, 96, PixelFormats.Bgra32, null, pixels, 640 * 4); sample.Freeze();
        foreach (var theme in new[] { "Dark", "Light" })
        {
            controller.Settings.Theme = theme; controller.Settings.Transparency = true; controller.ApplyTheme();
            foreach (var language in new[] { "ru", "en", "de", "fr", "es" })
            {
                L.Use(language);
                var qr = new QrCodeWindow(_ => { }) { Width = 680 }; qr.Show(); Field<TextBox>(qr, "input").Text = "https://example.com/Пример"; await Task.Delay(350);
                if (Field<Image>(qr, "preview").Source is not BitmapSource)
                    throw new InvalidOperationException("QR did not automatically generate after text change: " + Field<TextBlock>(qr, "status").Text);
                Field<ComboBox>(qr, "size").SelectedValue = 1024;
                Field<ComboBox>(qr, "style").SelectedValue = QrCodeWindow.ModuleStyle.Rounded;
                Field<ComboBox>(qr, "correction").SelectedValue = QRCodeGenerator.ECCLevel.H;
                if (Field<Button>(qr, "save").IsEnabled || Field<Button>(qr, "copy").IsEnabled || Field<Image>(qr, "preview").IsVisible)
                    throw new InvalidOperationException("QR exposed a stale code while its settings were being applied");
                await Task.Delay(350);
                var save = Field<Button>(qr, "save");
                if (Field<Image>(qr, "preview").Source is not BitmapSource { PixelWidth: 1024 } || !save.IsEnabled)
                    throw new InvalidOperationException("Changing QR output options did not refresh the preview and export");
                Render(qr, $"reference-qr-{theme}-{language}");
                CheckQrWorkspace(qr);
                Field<TextBox>(qr, "input").Clear(); if (Field<Button>(qr, "save").IsEnabled) throw new InvalidOperationException("QR retained stale export after clearing text"); qr.Close();
                foreach (var variant in new[] { "A", "B" })
                {
                    var editor = new ScreenshotEditorWindow(sample, _ => { }, _ => { }, editorLayout: variant) { Width = 860, Height = 580 }; editor.Show(); await Task.Delay(40); Render(editor, $"reference-screenshot-{variant}-{theme}-{language}"); editor.Close();
                }
                var color = new SampledColorWindow(Colors.DodgerBlue, _ => { }, sample, () => { }); color.Show(); await Task.Delay(40); Render(color, $"reference-color-{theme}-{language}"); color.Close();
            }
        }
    }
}
