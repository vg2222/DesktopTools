using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;
using ZXing;

namespace DesktopTools.Extras;

internal sealed class QrResultsWindow : Window
{
    private sealed record Code(string Value, Int32Rect Bounds);
    internal static string[] Decode(BitmapSource image) => Locate(image).Select(code => code.Value).Distinct().ToArray();

    private static Code[] Locate(BitmapSource image)
    {
        var bitmap = new FormatConvertedBitmap(image, PixelFormats.Gray8, null, 0);
        var pixels = new byte[checked(bitmap.PixelWidth * bitmap.PixelHeight)];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth, 0);
        var reader = new BarcodeReaderGeneric
        {
            Options = new ZXing.Common.DecodingOptions { PossibleFormats = [BarcodeFormat.QR_CODE], TryHarder = true, TryInverted = true }
        };
        var luminance = new RGBLuminanceSource(pixels, bitmap.PixelWidth, bitmap.PixelHeight, RGBLuminanceSource.BitmapFormat.Gray8);
        return (reader.DecodeMultiple(luminance) ?? []).Where(x => !string.IsNullOrEmpty(x.Text))
            .Select(x => new Code(x.Text, Crop(x.ResultPoints))).OrderBy(x => x.Bounds.X).ThenBy(x => x.Bounds.Y).ToArray();

        Int32Rect Crop(ResultPoint[]? points)
        {
            if (points is not { Length: >= 3 }) return new(0, 0, image.PixelWidth, image.PixelHeight);
            // ZXing returns bottom-left, top-left and top-right finder centres.
            // Include the inferred fourth corner, finder edges and a quiet margin.
            var fourth = new ResultPoint(points[0].X + points[2].X - points[1].X, points[0].Y + points[2].Y - points[1].Y);
            var corners = points.Take(3).Append(fourth).ToArray();
            double module = points.OfType<ZXing.QrCode.Internal.FinderPattern>().Select(p => (double)p.EstimatedModuleSize).DefaultIfEmpty(3).Max();
            double inset = Math.Max(6, module * 6);
            int x = Math.Max(0, (int)Math.Floor(corners.Min(p => p.X) - inset));
            int y = Math.Max(0, (int)Math.Floor(corners.Min(p => p.Y) - inset));
            int right = Math.Min(image.PixelWidth, (int)Math.Ceiling(corners.Max(p => p.X) + inset));
            int bottom = Math.Min(image.PixelHeight, (int)Math.Ceiling(corners.Max(p => p.Y) + inset));
            return new(x, y, right - x, bottom - y);
        }
    }

    internal static Uri? WebLink(string value) =>
        !value.Any(char.IsControl) && Uri.TryCreate(value, UriKind.Absolute, out var link) &&
        link.Scheme is "http" or "https" && link.Host.Length > 0 && link.UserInfo.Length == 0 ? link : null;

    internal static async Task ReadAsync(BitmapSource image, Action<string> report)
    {
        try
        {
            var results = await Task.Run(() => Locate(image));
            if (Application.Current?.Dispatcher.HasShutdownStarted != false) return;
            if (results.Length == 0) { report(L.T("No QR code found.")); return; }
            new QrResultsWindow(image, results, report).Show();
        }
        catch (Exception ex) { report(L.T("Capture failed: ") + ex.Message); }
    }

    private QrResultsWindow(BitmapSource image, Code[] results, Action<string> report)
    {
        Title = L.T("Read QR"); Width = 780; Height = 448; MinWidth = 540; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowStyle = WindowStyle.None;
        UtilityWindowChrome.EnableBackdrop(this);
        var root = new DockPanel();
        SetResourceReference(BackgroundProperty, "Surface");
        var title = UtilityWindowChrome.Header(this, Title, Close, L.T("Close"), 19, icon: "QR");
        DockPanel.SetDock(title, Dock.Top); root.Children.Add(title);
        int index = 0;
        var preview = new Image { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.NearestNeighbor);
        var counter = Ui.Text("", 14, true);
        counter.Margin = new Thickness(14, 0, 14, 0);
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        Button Arrow(int step)
        {
            var button = Ui.IconButton("Chevron", L.T(step < 0 ? "Back" : "Next"), () => Select(index + step));
            button.Tag = step < 0 ? "qr-previous" : "qr-next";
            button.Width = button.Height = 36; button.Margin = new Thickness(0);
            var glyph = (FrameworkElement)button.Content;
            glyph.RenderTransformOrigin = new Point(.5, .5);
            if (step < 0) glyph.RenderTransform = new RotateTransform(180);
            return button;
        }
        var value = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top, FontSize = 15, Padding = new Thickness(14) };
        var body = new Grid { Margin = new Thickness(0, 12, 0, 18) };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.85, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        var frame = new Border { Child = preview, CornerRadius = new CornerRadius(14), Padding = new Thickness(14), Margin = new Thickness(0, 0, 16, 0) };
        frame.SetResourceReference(Border.BackgroundProperty, "Field");
        body.Children.Add(frame); Grid.SetColumn(value, 1); body.Children.Add(value);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var open = Ui.Button(L.T("Open link"), () =>
        {
            if (WebLink(results[index].Value) is not { } link) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) { report(ex.Message); }
        });
        actions.Children.Add(open);
        actions.Children.Add(Ui.Button(L.T("Copy"), async () =>
        {
            var result = await ClipboardService.SetTextAsync(results[index].Value);
            report(result.Success ? L.T("Text copied.") : L.T("Could not copy text: ") + result.Error);
        }, true));
        var footer = new DockPanel();
        if (results.Length > 1)
        {
            navigation.Children.Add(Arrow(-1)); navigation.Children.Add(counter); navigation.Children.Add(Arrow(1));
            footer.Children.Add(navigation);
        }
        footer.Children.Add(actions);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer); root.Children.Add(body);
        void Select(int position)
        {
            index = (position + results.Length) % results.Length;
            var code = results[index];
            counter.Text = $"QR {index + 1} / {results.Length}";
            value.Text = code.Value; value.ScrollToHome();
            preview.Source = new CroppedBitmap(image, code.Bounds);
            open.Visibility = WebLink(value.Text) == null ? Visibility.Collapsed : Visibility.Visible;
            if (IsLoaded) Motion.Transition(body);
        }
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; return; }
            if (results.Length < 2 || Keyboard.Modifiers != ModifierKeys.None || e.Key is not (Key.Left or Key.Right)) return;
            Select(index + (e.Key == Key.Left ? -1 : 1)); e.Handled = true;
        };
        Select(0);
        Content = new Border { Child = root, Padding = new Thickness(22) };
    }
}
