using DesktopTools.Core;
using DesktopTools.Localization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.UI;
using QRCoder;

namespace DesktopTools.Extras;

public sealed class QrCodeWindow : ToolWorkspaceWindow
{
    internal enum ModuleStyle { Square, Soft, Rounded, ExtraRound }
    private static readonly (ModuleStyle Value, string Label)[] Styles =
    [
        (ModuleStyle.Square, "Square"), (ModuleStyle.Soft, "Soft corners"),
        (ModuleStyle.Rounded, "Rounded corners"), (ModuleStyle.ExtraRound, "Extra round")
    ];

    private readonly TextBox input = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Height = 72, MaxLength = 7089 };
    private readonly Image preview = new() { Stretch = Stretch.Uniform, MaxWidth = 360, MaxHeight = 360, Margin = new Thickness(18) };
    private readonly Grid previewStage = new();
    private readonly StackPanel emptyPreview = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock status = Ui.Text(L.T("Enter text or paste a link to create a QR code."), 13, muted: true);
    private readonly Button copy;
    private readonly Button save;
    private readonly Action<string> report;
    private byte[]? png;
    private readonly TextBox fileName = new() { Text = L.T("QR code"), MaxLength = 100 };
    private readonly ComboBox size = OptionBox(512, (256, "256 × 256"), (512, "512 × 512"), (1024, "1024 × 1024"), (2048, "2048 × 2048"));
    private readonly ComboBox correction = OptionBox(QRCodeGenerator.ECCLevel.M, (QRCodeGenerator.ECCLevel.L, "L · 7%"), (QRCodeGenerator.ECCLevel.M, "M · 15%"), (QRCodeGenerator.ECCLevel.Q, "Q · 25%"), (QRCodeGenerator.ECCLevel.H, "H · 30%"));
    private readonly ComboBox style = OptionBox(ModuleStyle.Square, Styles);
    private Color foreground = Colors.Black;
    private Color background = Colors.White;
    private readonly System.Windows.Threading.DispatcherTimer generateDelay = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public QrCodeWindow(Action<string> report)
    {
        this.report = report;
        UseWorkspaceFrame = false;
        Title = L.T("QR Generator") + " · DesktopTools"; Width = 860; Height = 560; MinWidth = 660; MinHeight = 510;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.CanResize;
        WindowStyle = WindowStyle.None; UtilityWindowChrome.EnableBackdrop(this); Background = Brushes.Transparent;
        var root = new DockPanel();
        var header = UtilityWindowChrome.Header(this, L.T("QR Generator"), Close, L.T("Close QR code"), 15, allowMinimize: true, icon: "QR");
        header.Margin = new Thickness(26, 18, 22, 4); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);

        var columns = new Grid { Margin = new Thickness(14) };
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(.92, GridUnitType.Star), MinWidth = 316 });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.08, GridUnitType.Star) });
        var editor = new StackPanel { Margin = new Thickness(0, 0, 7, 0) };
        var settingsScroll = new ScrollViewer { Content = editor, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        SmoothScroll.Enable(settingsScroll);
        var settings = MediaWorkspaceLayout.Panel(settingsScroll, 12);
        columns.Children.Add(settings);
        editor.Children.Add(Heading("Content"));
        input.ToolTip = L.T("Enter text or paste a link for the QR code");
        editor.Children.Add(Field("Link or text", input));
        editor.Children.Add(MediaWorkspaceLayout.Rule()); editor.Children.Add(Heading("Design"));

        var foregroundButton = ColorButton("QR foreground", () => foreground, value => foreground = value);
        var backgroundButton = ColorButton("Background", () => background, value => background = value);
        editor.Children.Add(Pair(foregroundButton, "QR foreground", backgroundButton, "Background"));
        var styles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
        styles.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) styles.Columns = e.NewSize.Width < 460 ? 2 : 4;
        };
        var styleChoices = new Dictionary<ModuleStyle, Button>();
        foreach (var (value, label) in Styles)
        {
            var button = Ui.Button(L.T(label), () => style.SelectedValue = value);
            button.MinWidth = 0; button.Margin = new Thickness(2); button.Padding = new Thickness(4, 6, 4, 6);
            var sample = MarkerSample(value);
            sample.SetBinding(System.Windows.Shapes.Shape.FillProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
            button.Content = new StackPanel
            {
                Children = { sample, new TextBlock { Text = L.T(label), FontSize = 12, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } }
            };
            DesignTokens.SetButtonRadius(button, new CornerRadius(10));
            styles.Children.Add(button); styleChoices.Add(value, button);
        }
        void RefreshStyle()
        {
            foreach (var (value, button) in styleChoices)
            {
                bool selected = Equals(value, style.SelectedValue);
                button.SetResourceReference(BackgroundProperty, selected ? "Accent" : "Field");
                button.SetResourceReference(ForegroundProperty, selected ? "AccentText" : "Text");
                AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
            }
        }
        style.SelectionChanged += (_, _) => RefreshStyle(); RefreshStyle();
        editor.Children.Add(Field("Corner style", MediaWorkspaceLayout.Panel(styles, 2)));
        editor.Children.Add(Field("Error correction", correction));
        editor.Children.Add(MediaWorkspaceLayout.Rule());
        var exportHeading = new DockPanel();
        var reset = Ui.Button(L.T("Reset"), () =>
        {
            foreground = Colors.Black; background = Colors.White;
            RefreshSwatch(foregroundButton, foreground); RefreshSwatch(backgroundButton, background);
            correction.SelectedValue = QRCodeGenerator.ECCLevel.M; style.SelectedValue = ModuleStyle.Square; size.SelectedValue = 512;
            fileName.Text = L.T("QR code"); SchedulePreview();
        });
        reset.BorderThickness = new Thickness(0); reset.Background = Brushes.Transparent;
        reset.MinHeight = 24; reset.Padding = new Thickness(8, 2, 8, 2); reset.Margin = new Thickness(0);
        DockPanel.SetDock(reset, Dock.Right); exportHeading.Children.Add(reset); exportHeading.Children.Add(Heading("PNG settings"));
        editor.Children.Add(exportHeading);
        editor.Children.Add(Pair(size, "PNG size", fileName, "File name"));

        copy = Ui.ActionButton("Copy", L.T("Copy image"), CopyImage);
        save = Ui.ActionButton("Save", L.T("Save PNG"), SavePng, ButtonKind.Primary);
        var actions = DialogPresentation.Actions(copy, save);
        copy.IsEnabled = save.IsEnabled = false;
        status.TextWrapping = TextWrapping.Wrap; status.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);

        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(preview, L.T("Generated QR code preview"));
        previewStage.Children.Add(preview);
        var blankIcon = Ui.Icon("QR", 38); blankIcon.HorizontalAlignment = HorizontalAlignment.Center; emptyPreview.Children.Add(blankIcon);
        var blankTitle = Ui.Text(L.T("Your preview appears here"), 14, true, muted: true);
        blankTitle.HorizontalAlignment = HorizontalAlignment.Center; blankTitle.Margin = new Thickness(0, 12, 0, 0); emptyPreview.Children.Add(blankTitle);
        previewStage.Children.Add(emptyPreview);
        var stage = MediaWorkspaceLayout.Stage(previewStage);
        var previewColumn = new DockPanel();
        var previewLabel = Heading("Preview"); DockPanel.SetDock(previewLabel, Dock.Top); previewColumn.Children.Add(previewLabel);
        var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        footer.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged) return;
            double pairWidth = copy.DesiredSize.Width + save.DesiredSize.Width - save.Margin.Left + 8;
            bool stacked = pairWidth > e.NewSize.Width;
            actions.Orientation = stacked ? Orientation.Vertical : Orientation.Horizontal;
            save.Margin = new Thickness(stacked ? 0 : 8, 4, 0, 0);
        };
        status.Margin = new Thickness(0, 0, 0, 6);
        footer.Children.Add(status);
        footer.Children.Add(actions);
        DockPanel.SetDock(footer, Dock.Bottom); previewColumn.Children.Add(footer);
        previewColumn.Children.Add(stage);
        var proof = MediaWorkspaceLayout.Panel(previewColumn, 14);
        Grid.SetColumn(proof, 2); columns.Children.Add(proof);
        root.Children.Add(columns);

        input.TextChanged += (_, _) => SchedulePreview();
        generateDelay.Tick += (_, _) => { generateDelay.Stop(); Generate(); }; Closed += (_, _) => generateDelay.Stop();
        foreach (var option in new[] { size, correction, style }) option.SelectionChanged += (_, _) => SchedulePreview(immediate: true);
        var card = Ui.Card(root, 0); card.Margin = new Thickness(0); card.SetResourceReference(Border.BackgroundProperty, "Surface"); card.SetResourceReference(Border.BorderBrushProperty, "Stroke"); Content = card;
        Motion.WindowEntrance(this); input.Loaded += (_, _) => input.Focus();
    }

    private static TextBlock Heading(string label)
    {
        var heading = Ui.Text(L.T(label), 16, true); heading.Margin = new Thickness(0, 1, 0, 9); return heading;
    }

    private static ComboBox OptionBox<T>(T selected, params (T Value, string Label)[] options)
    {
        return new ComboBox
        {
            ItemsSource = options.Select(option => new KeyValuePair<T, string>(option.Value, L.T(option.Label))).ToArray(),
            DisplayMemberPath = "Value", SelectedValuePath = "Key", SelectedValue = selected
        };
    }

    private static StackPanel Field(string label, FrameworkElement control)
    {
        var field = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        var title = Ui.Text(L.T(label), 13, true);
        title.Margin = new Thickness(0, 0, 0, 6);
        AutomationProperties.SetName(control, title.Text);
        field.Children.Add(title);
        field.Children.Add(control);
        return field;
    }

    private static Grid Pair(FrameworkElement left, string leftLabel, FrameworkElement right, string? rightLabel)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(Field(leftLabel, left));
        FrameworkElement rightField = rightLabel == null ? right : Field(rightLabel, right);
        rightField.VerticalAlignment = VerticalAlignment.Bottom;
        if (rightLabel == null) rightField.Margin = new Thickness(0, 0, 0, 12);
        Grid.SetColumn(rightField, 2);
        grid.Children.Add(rightField);
        return grid;
    }

    private Button ColorButton(string label, Func<Color> current, Action<Color> change)
    {
        var button = Ui.Button(L.T(label), () => { });
        button.HorizontalContentAlignment = HorizontalAlignment.Left;
        button.Margin = new Thickness(0);
        button.Padding = new Thickness(10, 6, 10, 6);
        RefreshSwatch(button, current());
        button.Click += (_, _) => new ColorPickerWindow(ColorHex(current()), selected =>
        {
            var value = (Color)ColorConverter.ConvertFromString(selected);
            change(Color.FromRgb(value.R, value.G, value.B));
            RefreshSwatch(button, current());
            SchedulePreview(immediate: true);
            return true;
        }) { Owner = WorkspaceOwner }.ShowDialog();
        return button;
    }

    private static string ColorHex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    private static void RefreshSwatch(Button button, Color color)
    {
        var swatch = new Border { Width = 17, Height = 17, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 7, 0) };
        swatch.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(swatch);
        var hex = Ui.Text(ColorHex(color), 13);
        hex.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        content.Children.Add(hex);
        button.Content = content;
        AutomationProperties.SetItemStatus(button, ColorHex(color));
    }

    private void SchedulePreview(bool immediate = false)
    {
        generateDelay.Stop();
        png = null;
        // A scannable preview must always represent the current input. Hide
        // the previous code until the debounced encoding has completed.
        preview.Visibility = Visibility.Hidden;
        status.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        copy.IsEnabled = save.IsEnabled = false;
        if (string.IsNullOrWhiteSpace(input.Text))
        {
            preview.Source = null;
            emptyPreview.Visibility = Visibility.Visible;
            status.Text = L.T("Enter text or paste a link to create a QR code.");
            return;
        }
        emptyPreview.Visibility = Visibility.Collapsed;
        status.Text = L.T("Updating preview…");
        generateDelay.Interval = TimeSpan.FromMilliseconds(immediate ? 16 : 250);
        generateDelay.Start();
    }

    public static byte[] CreatePng(string text, int pixels = 512) =>
        CreatePng(text, pixels, Colors.Black, Colors.White, QRCodeGenerator.ECCLevel.M, ModuleStyle.Square);

    internal static byte[] CreatePng(string text, int pixels, Color dark, Color light, QRCodeGenerator.ECCLevel errorCorrection, ModuleStyle moduleStyle)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException(L.T("Enter text or a link first."), nameof(text));
        // Bound work before encoding; even numeric QR payloads cannot exceed 7,089 characters.
        if (text.Length > 7089) throw new ArgumentException(L.T("This text is too long for one QR code. Shorten it and try again."), nameof(text));
        if (pixels is not (256 or 512 or 1024 or 2048)) throw new ArgumentOutOfRangeException(nameof(pixels));
        if ((Luminance(light) + .05) / (Luminance(dark) + .05) < 4.5)
            throw new ArgumentException(L.T("Choose a darker foreground and a lighter background so the code can be scanned."));

        using var data = QRCodeGenerator.GenerateQrCode(text, errorCorrection, forceUtf8: true, eciMode: QRCodeGenerator.EciMode.Utf8);
        int modules = data.ModuleMatrix.Count, scale = pixels / modules, offset = (pixels - modules * scale) / 2;
        var buffer = new int[pixels * pixels]; Array.Fill(buffer, OpaquePixel(light));
        int foregroundPixel = OpaquePixel(dark);
        var matrix = data.ModuleMatrix;
        var radii = CornerRadii(moduleStyle);
        int backgroundPixel = OpaquePixel(light);
        // Keep single-pixel modules at full contrast.
        var corner = CornerMask(scale > 1 ? scale * radii.Cell : 0, foregroundPixel, backgroundPixel);
        // Integer modules plus quiet zone, centered without interpolation at the requested pixel size.
        for (int y = 0; y < modules; y++) for (int x = 0; x < modules; x++)
        {
            if (!matrix[y][x]) continue;
            int start = (offset + y * scale) * pixels + offset + x * scale;
            for (int dy = 0; dy < scale; dy++)
                buffer.AsSpan(start + dy * pixels, scale).Fill(foregroundPixel);

            // The four-module quiet zone guarantees neighbours on all sides.
            if (corner.Length == 0) continue;
            RoundCorners(buffer, pixels, start, scale, corner,
                !matrix[y - 1][x], !matrix[y + 1][x], !matrix[y][x - 1], !matrix[y][x + 1]);
        }

        if (scale > 1 && radii.Outer > 0)
        {
            // Draw each finder as three continuous shapes. The center scan line
            // retains the standard 1:1:3:1:1 ratio and the separator stays clear.
            int near = offset + 4 * scale, far = offset + (modules - 11) * scale;
            void Layer(int inset, double radius, int fill, int outside)
            {
                var mask = CornerMask(scale * radius, fill, outside);
                int width = (7 - 2 * inset) * scale;
                foreach (var (left, top) in new[] { (near, near), (far, near), (near, far) })
                {
                    int start = (top + inset * scale) * pixels + left + inset * scale;
                    for (int row = 0; row < width; row++)
                        buffer.AsSpan(start + row * pixels, width).Fill(fill);
                    RoundCorners(buffer, pixels, start, width, mask);
                }
            }
            Layer(0, radii.Outer, foregroundPixel, backgroundPixel);
            Layer(1, radii.Inner, backgroundPixel, foregroundPixel);
            Layer(2, radii.Center, foregroundPixel, backgroundPixel);
        }
        var bitmap = BitmapSource.Create(pixels, pixels, 96, 96, PixelFormats.Bgra32, null, buffer, pixels * 4); bitmap.Freeze();
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream(); encoder.Save(stream); return stream.ToArray();
    }

    private static double Luminance(Color color)
    {
        static double Linear(double channel) => channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055, 2.4);
        return .2126 * Linear(color.R / 255.0) + .7152 * Linear(color.G / 255.0) + .0722 * Linear(color.B / 255.0);
    }

    private static int OpaquePixel(Color color) => unchecked((int)0xFF000000) | (color.R << 16) | (color.G << 8) | color.B;

    private static (double Cell, double Outer, double Inner, double Center) CornerRadii(ModuleStyle style) => style switch
    {
        ModuleStyle.Soft => (.20, .75, .35, .35),
        ModuleStyle.Rounded => (.36, 1.4, .75, .85),
        ModuleStyle.ExtraRound => (.50, 2.1, 1.25, 1.5),
        _ => default
    };

    private static System.Windows.Shapes.Path MarkerSample(ModuleStyle style)
    {
        var radii = CornerRadii(style);
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        foreach (var (inset, radius) in new[] { (0, radii.Outer), (1, radii.Inner), (2, radii.Center) })
            geometry.Children.Add(new RectangleGeometry(new Rect(inset, inset, 7 - 2 * inset, 7 - 2 * inset), radius, radius));
        geometry.Freeze();
        return new System.Windows.Shapes.Path
        {
            Data = geometry, Width = 24, Height = 24, Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 5)
        };
    }

    private readonly record struct CornerPixel(int X, int Y, int Color);

    private static CornerPixel[] CornerMask(double radius, int inside, int outside)
    {
        if (radius <= 0) return [];
        var mask = new List<CornerPixel>();
        for (int y = 0; y < radius; y++)
        for (int x = 0; x < radius; x++)
        {
            // Subpixel corners fit in a single pixel. Use the exact uncovered
            // area there so even small exports distinguish the softer styles.
            double dx = Math.Max(0, radius - x - .5), dy = Math.Max(0, radius - y - .5);
            double blend = radius <= 1 ? radius * radius * (1 - Math.PI / 4) :
                Math.Clamp(Math.Sqrt(dx * dx + dy * dy) - radius + .5, 0, 1);
            if (blend <= 0) continue;
            int Channel(int shift)
            {
                int a = (inside >> shift) & 255, b = (outside >> shift) & 255;
                return (int)Math.Round(a + (b - a) * blend) << shift;
            }
            mask.Add(new CornerPixel(x, y, unchecked((int)0xFF000000) | Channel(16) | Channel(8) | Channel(0)));
        }
        return mask.ToArray();
    }

    private static void RoundCorners(int[] buffer, int stride, int start, int side, CornerPixel[] mask,
        bool top = true, bool bottom = true, bool left = true, bool right = true)
    {
        if ((!top && !bottom) || (!left && !right)) return;
        foreach (var (x, y, color) in mask)
        {
            int upper = start + y * stride, lower = start + (side - 1 - y) * stride;
            int mirror = side - 1 - x;
            if (top && left) buffer[upper + x] = color;
            if (top && right) buffer[upper + mirror] = color;
            if (bottom && left) buffer[lower + x] = color;
            if (bottom && right) buffer[lower + mirror] = color;
        }
    }

    private void Generate()
    {
        try
        {
            bool firstPreview = preview.Source == null;
            png = CreatePng(input.Text, (int)(size.SelectedValue ?? 512), foreground, background,
                (QRCodeGenerator.ECCLevel)(correction.SelectedValue ?? QRCodeGenerator.ECCLevel.M),
                (ModuleStyle)(style.SelectedValue ?? ModuleStyle.Square));
            using var stream = new MemoryStream(png);
            var bitmap = new BitmapImage(); bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
            preview.Source = bitmap; preview.Visibility = Visibility.Visible;
            emptyPreview.Visibility = Visibility.Collapsed; copy.IsEnabled = save.IsEnabled = true;
            status.Text = L.F($"Ready · {bitmap.PixelWidth} × {bitmap.PixelHeight} PNG. Scan to check before sharing.");
            if (firstPreview) Motion.Transition(previewStage);
        }
        catch (QRCoder.Exceptions.DataTooLongException) { ShowError(L.T("This text is too long for one QR code. Shorten it and try again.")); }
        catch (ArgumentException ex) { ShowError(ex.Message.Split('\n')[0]); }
        catch (Exception ex) { ShowError(L.F($"Could not generate QR code: {ex.Message}")); }
    }

    private void ShowError(string message)
    {
        png = null; preview.Source = null; emptyPreview.Visibility = Visibility.Visible;
        copy.IsEnabled = save.IsEnabled = false; status.Text = message;
        status.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        Motion.Transition(previewStage); Motion.Transition(status);
    }

    private void CopyImage()
    {
        if (png == null || preview.Source is not BitmapSource bitmap) return;
        try { var copied = DesktopTools.Native.ClipboardService.SetImage(bitmap); if (!copied.Success) throw new InvalidOperationException(copied.Error); status.Text = L.T("QR image copied."); MainWindow.ConfirmCopy(status, status.Text); Motion.Transition(status); }
        catch (Exception ex) { status.Text = L.F($"Could not copy image: {ex.Message}"); report(status.Text); }
    }

    private string ExportFileName()
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = new string(fileName.Text.Where(character => !invalid.Contains(character)).ToArray()).Trim().TrimEnd('.');
        return name.Length == 0 ? L.T("QR code.png") : name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? name : name + ".png";
    }

    private void SavePng()
    {
        if (png is not { } image) return;
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = L.T("PNG image (*.png)|*.png"), DefaultExt = ".png", AddExtension = true, FileName = ExportFileName() };
        if (dialog.ShowDialog(WorkspaceOwner) != true) return;
        try { FileExport.Write(dialog.FileName, stream => stream.Write(image), overwrite: true); status.Text = L.T("QR image saved."); Motion.Transition(status); }
        catch (Exception ex) { status.Text = L.F($"Could not save image: {ex.Message}"); report(status.Text); }
    }
}
