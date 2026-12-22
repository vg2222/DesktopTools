using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace DesktopTools.UI;

internal sealed class ColorPickerWindow : Window
{
    internal static readonly string[] Swatches = ["#2563EB", "#60A5FA", "#7C3AED", "#C084FC", "#DB2777", "#FB7185", "#EF4444", "#F97316", "#FBBF24", "#FDE047", "#16A34A", "#4ADE80", "#0D9488", "#22D3EE", "#FFFFFF", "#94A3B8", "#475569", "#17181C"];
    internal static Button ColorDot(string hex, Action choose)
    {
        var button = Ui.Button("", choose, ButtonKind.Ghost);
        button.Width = button.Height = button.MinHeight = 32;
        button.MinWidth = 0;
        button.Margin = button.Padding = new Thickness(0);
        button.Tag = hex;
        var dot = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Parse(hex)), BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(52, 126, 137, 152)) };
        var ring = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = dot };
        ring.SetResourceReference(Border.BorderBrushProperty, "Text");
        button.Content = ring;
        AutomationProperties.SetName(button, L.F($"Choose {hex}"));
        Ui.Tip(button, hex);
        return button;
    }

    private static Color Parse(string value) => (Color)ColorConverter.ConvertFromString(value);

    internal static void Mark(Button button, string hex, string selected)
    {
        bool active = hex.Equals(selected, StringComparison.OrdinalIgnoreCase) ||
            selected.Length == 9 && selected.StartsWith("#FF", StringComparison.OrdinalIgnoreCase) &&
            selected.AsSpan(3).Equals(hex.AsSpan(1), StringComparison.OrdinalIgnoreCase);
        ((Border)button.Content).BorderThickness = new Thickness(active ? 1.5 : 0);
        AutomationProperties.SetItemStatus(button, active ? L.T("Selected") : "");
    }

    public ColorPickerWindow(string current, Func<string, bool> save)
    {
        Title = L.T("Choose color");
        Width = 392;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Motion.WindowEntrance(this);
        var content = new StackPanel();
        var title = DialogPresentation.Header(this, Title, "Color", L.T("Close"));
        var spectrum = new ColorSpectrum { Height = 156, Margin = new Thickness(0, 0, 0, 6) };
        content.Children.Add(spectrum);
        var hue = new Slider { Minimum = 0, Maximum = 359.99, SmallChange = 1, LargeChange = 15, Tag = "color-hue" };
        if (!SystemParameters.HighContrast) hue.Opacity = 0;
        hue.GotKeyboardFocus += (_, _) => hue.Opacity = 1;
        hue.LostKeyboardFocus += (_, _) => hue.Opacity = SystemParameters.HighContrast ? 1 : 0;
        AutomationProperties.SetName(hue, L.T("Color hue"));
        var hueBar = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        hueBar.Children.Add(SliderDrag.Wrap(hue));
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, .5), EndPoint = new Point(1, .5) };
        for (int i = 0; i <= 6; i++) gradient.GradientStops.Add(new GradientStop(ColorSpectrum.FromHsv(i*60%360, 1, 1), i/6d));
        gradient.Freeze();
        hueBar.Children.Add(new Border { Background = gradient, Height = 12, CornerRadius = new CornerRadius(6),
            Margin = new Thickness(8, 0, 8, 0), IsHitTestVisible = false });
        var handle = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), IsHitTestVisible = false,
            Child = new Border { CornerRadius = new CornerRadius(8), BorderBrush = Brushes.White, BorderThickness = new Thickness(3) } };
        hueBar.Children.Add(handle);
        void MoveHandle()
        {
            handle.RenderTransform = new TranslateTransform(Math.Max(0, hueBar.ActualWidth-18)*hue.Value/hue.Maximum, 0);
            handle.Background = new SolidColorBrush(ColorSpectrum.FromHsv(hue.Value, 1, 1));
        }
        hueBar.SizeChanged += (_, _) => MoveHandle();
        content.Children.Add(hueBar);

        var input = new TextBox { Text = current, Tag = "color-hex", VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(input, L.T("Hex color"));
        input.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        var palette = new System.Windows.Controls.Primitives.UniformGrid { Columns = 9, Margin = new Thickness(0, 0, 0, 12) };
        var buttons = new List<Button>();
        foreach (var color in Swatches)
        {
            var dot = ColorDot(color, () => input.Text = color);
            buttons.Add(dot);
            palette.Children.Add(dot);
        }
        content.Children.Add(palette);
        var original = Ui.Button("", () => input.Text = current);
        Color initial;
        try { initial = Parse(current); }
        catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException)
        {
            initial = Colors.Black;
        }
        original.Background = new SolidColorBrush(initial);
        original.Width = 40;
        original.Margin = original.Padding = new Thickness(0);
        AutomationProperties.SetName(original, L.F($"Choose {current}"));
        Ui.Tip(original, current);
        var preview = new Border { Width = 40, Background = new SolidColorBrush(initial), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Margin = new Thickness(4, 0, 10, 0) };
        preview.SetResourceReference(Border.BorderBrushProperty, "Stroke");
        var field = new DockPanel { MinHeight = 38 };
        field.Children.Add(original);
        field.Children.Add(preview);
        field.Children.Add(input);
        content.Children.Add(field);
        var error = Ui.Text(L.T("Use a color like #2563EB or #FF2563EB."), 12);
        error.Margin = new Thickness(0, 6, 0, 0);
        error.SetResourceReference(TextBlock.ForegroundProperty, "Danger");
        AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Polite);
        content.Children.Add(error);
        string selected = current;
        var apply = Ui.Button(L.T("Use color"), () => { if (save(selected)) Close(); }, true);
        apply.IsDefault = true;
        apply.Margin = new Thickness(0);
        var cancel = Ui.Button(L.T("Cancel"), Close);
        cancel.IsCancel = true;
        bool syncing = false;
        void SyncFromText()
        {
            string value = input.Text.Trim();
            if (value.Length is 3 or 4 or 6 or 8 && value.All(Uri.IsHexDigit)) value = "#" + value;
            Color color;
            try { color = Parse(value); }
            catch (Exception ex) when (ex is FormatException or ArgumentException or NotSupportedException)
            {
                apply.IsEnabled = false;
                error.Visibility = Visibility.Visible;
                return;
            }
            selected = color.A == 255 ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : color.ToString();
            preview.Background = new SolidColorBrush(color);
            apply.IsEnabled = true;
            error.Visibility = Visibility.Collapsed;
            foreach (var b in buttons) Mark(b, (string)b.Tag, selected);
            if (syncing) return;
            syncing = true;
            spectrum.SetColor(color);
            hue.Value = spectrum.Hue;
            syncing = false;
        }
        spectrum.Changed += color =>
        {
            if (syncing) return;
            syncing = true;
            var alpha = ((SolidColorBrush)preview.Background).Color.A;
            input.Text = (alpha == 255 ? "#" : $"#{alpha:X2}") + $"{color.R:X2}{color.G:X2}{color.B:X2}";
            syncing = false;
        };
        hue.ValueChanged += (_, _) => { MoveHandle(); if (!syncing) spectrum.Hue = hue.Value; };
        input.TextChanged += (_, _) => SyncFromText();
        SyncFromText();
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(cancel);
        actions.Children.Add(apply);
        var card = UtilityWindowChrome.DialogCard(this, title, content, DialogPresentation.Footer(actions), 20);
        card.CornerRadius = new CornerRadius(16);
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        Content = card;
    }
}
