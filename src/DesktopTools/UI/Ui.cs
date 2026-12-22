using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;
using DesktopTools.Native;
using DesktopTools.Localization;
using System.Windows.Data;
using System.Globalization;
using System.Xml.Linq;

namespace DesktopTools.UI;

internal enum ButtonKind { Secondary, Primary, Danger, Ghost }

internal static class Ui
{
    public static readonly DependencyProperty TrackPopupProperty = DependencyProperty.RegisterAttached("TrackPopup", typeof(bool), typeof(Ui),
        new PropertyMetadata(false, (element, args) =>
        {
            if (element is not ComboBox combo) return;
            bool enable = (bool)args.NewValue;
            AppCapturePrivacy.TrackCombo(combo, enable);
            combo.DropDownOpened -= OnComboDropDownOpened;
            if (enable) combo.DropDownOpened += OnComboDropDownOpened;
        }));
    private static void OnComboDropDownOpened(object? sender, EventArgs e)
    {
        if (sender is ComboBox combo && combo.Template?.FindName("PART_Popup", combo) is Popup popup && popup.Child is FrameworkElement surface)
            Motion.PopupEntrance(surface);
    }
    public static bool GetTrackPopup(DependencyObject element) => (bool)element.GetValue(TrackPopupProperty);
    public static void SetTrackPopup(DependencyObject element, bool value) => element.SetValue(TrackPopupProperty, value);
    /// <summary>Leading icon drawn by the button template beside plain text content; ignored once the content is replaced by something richer.</summary>
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached("Glyph", typeof(Geometry), typeof(Ui), new PropertyMetadata(null));
    public static Geometry? GetGlyph(DependencyObject element) => (Geometry?)element.GetValue(GlyphProperty);
    public static void SetGlyph(DependencyObject element, Geometry? value) => element.SetValue(GlyphProperty, value);
    public static readonly IMultiValueConverter GlyphVisibility = new GlyphVisibilityConverter();
    private sealed class GlyphVisibilityConverter : IMultiValueConverter
    {
        // Values: the glyph, then the button content. Shown only beside a non-empty text label.
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values.Length == 2 && values[0] is Geometry && values[1] is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
    public static TextBlock Text(string text, double size = 14, bool bold = false, bool muted = false)
    {
        var weight = !bold ? FontWeights.Normal : size >= 20 ? FontWeights.Bold : FontWeights.SemiBold;
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        block.SetResourceReference(TextBlock.FontFamilyProperty, size >= 20 ? "DisplayFont" : "BodyFont");
        block.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Muted" : "Text");
        return block;
    }
    public static FrameworkElement Icon(string name, double size = 19)
    {
        var path = new System.Windows.Shapes.Path { Data = ToolIcons.GeometryFor(name), Width = size, Height = size, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        path.SetResourceReference(Shape.FillProperty, "Text");
        return path;
    }
    public static Image AppIcon(double size = 40)
    {
        var image = new Image { Source = new BitmapImage(new Uri("pack://application:,,,/DesktopTools;component/Assets/Icons/AppIcon.png")), Width = size, Height = size, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    public static ImageSource AppWindowIcon() =>
        BitmapFrame.Create(new Uri("pack://application:,,,/DesktopTools;component/Assets/DesktopTools.ico"));

    private static readonly Lazy<(Geometry Shape, bool Muted)[]> AppMarkFacets = new(LoadAppMarkFacets);

    private static (Geometry Shape, bool Muted)[] LoadAppMarkFacets()
    {
        using var stream = typeof(Ui).Assembly.GetManifestResourceStream("DesktopTools.AppIcon")!;
        var svg = XElement.Load(stream);
        return svg.Elements(svg.Name.Namespace + "path")
            .Where(path => ((string?)path.Attribute("id"))?.StartsWith("mark-", StringComparison.Ordinal) == true)
            .Select(path =>
            {
                var geometry = Geometry.Parse((string)path.Attribute("d")!);
                geometry.Freeze();
                return (geometry, (string?)path.Attribute("id") == "mark-right");
            })
            .ToArray();
    }

    public static FrameworkElement AppMark(double width, string foreground, string shade)
    {
        var mark = new Canvas { Width = 18, Height = 18 };
        foreach (var (shape, muted) in AppMarkFacets.Value)
        {
            var path = new System.Windows.Shapes.Path { Data = shape };
            path.SetResourceReference(Shape.FillProperty, muted ? shade : foreground);
            Canvas.SetLeft(path, -7);
            Canvas.SetTop(path, -7);
            mark.Children.Add(path);
        }
        return new Viewbox { Width = width, Height = width, Child = mark, IsHitTestVisible = false };
    }
    public static Button Button(string label, Action action, bool primary = false)
    {
        var b = new Button { Content = label, BorderThickness = new Thickness(SystemParameters.HighContrast ? 1 : 0), Margin = new Thickness(0, 0, 8, 0) };
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(b, true);
        if (primary) { b.SetResourceReference(Control.BackgroundProperty, "Accent"); b.SetResourceReference(Control.ForegroundProperty, "AccentText"); }
        // Plain text buttons get a matching icon from their wording; the content stays the string.
        if (IconHints.For(label) is { } hint) SetGlyph(b, ToolIcons.GeometryFor(hint));
        Motion.ButtonFeedback(b); AutomationProperties.SetName(b, label); b.Click += (_, _) => action(); return b;
    }
    public static Button Button(string label, Action action, ButtonKind kind)
    {
        var b = Button(label, action, kind == ButtonKind.Primary);
        switch (kind)
        {
            case ButtonKind.Danger:
                b.BorderThickness = new Thickness(0); b.SetResourceReference(Control.BackgroundProperty, "Danger"); b.SetResourceReference(Control.ForegroundProperty, "DangerText"); break;
            case ButtonKind.Ghost:
                b.BorderThickness = new Thickness(0); b.Background = Brushes.Transparent; break;
        }
        return b;
    }
    /// <summary>Button with a leading icon so actions read at a glance instead of relying on tooltips.</summary>
    public static Button ActionButton(string icon, string label, Action action, ButtonKind kind = ButtonKind.Secondary, double textSize = 13)
    {
        var b = Button(label, action, kind);
        bool filled = kind is ButtonKind.Primary or ButtonKind.Danger;
        b.Content = IconLabel(icon, label, 15, filled, textSize, kind == ButtonKind.Danger ? "DangerText" : "AccentText");
        if (b.Content is StackPanel row && row.Children.Count == 2 && row.Children[1] is TextBlock text) text.FontWeight = FontWeights.SemiBold;
        b.Padding = new Thickness(14, 8, 16, 8);
        return b;
    }
    /// <summary>Titled settings block: tinted icon badge, heading, optional one-line help, then content.</summary>
    public static Border Group(string icon, string title, string? help, params UIElement[] content)
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var badge = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        badge.SetResourceReference(Border.BackgroundProperty, "Selected");
        var symbol = Icon(icon, 15); symbol.HorizontalAlignment = HorizontalAlignment.Center; symbol.VerticalAlignment = VerticalAlignment.Center;
        symbol.SetResourceReference(Shape.FillProperty, "AccentOnSurface"); badge.Child = symbol; DockPanel.SetDock(badge, Dock.Left); header.Children.Add(badge);
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(Text(title, 14, true));
        if (help != null) { var hint = Text(help, 12, muted: true); hint.Margin = new Thickness(0, 2, 0, 0); labels.Children.Add(hint); }
        header.Children.Add(labels); stack.Children.Add(header);
        foreach (var child in content) stack.Children.Add(child);
        var surface = new Border { Child = stack, Padding = new Thickness(20, 17, 20, 15), Margin = new Thickness(0, 0, 0, 14), CornerRadius = DesignTokens.PanelRadius, BorderThickness = new Thickness(1) };
        surface.SetResourceReference(Border.BackgroundProperty, "Card"); surface.SetResourceReference(Border.BorderBrushProperty, "Divider");
        AutomationProperties.SetName(surface, title);
        return surface;
    }
    /// <summary>Briefly swaps an icon button's glyph for a check mark to confirm a copy or save.</summary>
    public static void Flash(Button button, string icon = "Check")
    {
        var original = button.Content;
        var mark = Icon(icon, 19); button.Content = mark;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
        timer.Tick += (_, _) => { timer.Stop(); if (ReferenceEquals(button.Content, mark)) button.Content = original; };
        timer.Start();
    }
    /// <summary>Slider with its caption on the left and the live value on the right.</summary>
    public static StackPanel SliderField(string label, Slider slider, Func<double, string> format)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var value = Text(format(slider.Value), 12, true, muted: true); DockPanel.SetDock(value, Dock.Right); head.Children.Add(value);
        head.Children.Add(Text(label, 12));
        slider.ValueChanged += (_, _) => value.Text = format(slider.Value);
        AutomationProperties.SetName(slider, label);
        var field = new StackPanel(); field.Children.Add(head); field.Children.Add(SliderDrag.Wrap(slider)); return field;
    }
    public static Button IconButton(string icon, string label, Action action)
    {
        var b = Button("", action); b.Content = Icon(icon); b.Width = 36; b.Height = 36; b.MinHeight = 36; b.Padding = new Thickness(8); b.BorderThickness = new Thickness(0); b.Background = Brushes.Transparent;
        Tip(b, label); AutomationProperties.SetName(b, label); return b;
    }
    public static FrameworkElement IconLabel(string icon, string label, double size = 17, bool primary = false, double textSize = 12, string filledText = "AccentText")
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var symbol = Icon(icon, size); if (primary) symbol.SetResourceReference(Shape.FillProperty, filledText); content.Children.Add(symbol);
        var text = Text(label, textSize); if (primary) text.SetResourceReference(TextBlock.ForegroundProperty, filledText); text.Margin = new Thickness(8, 0, 0, 0); content.Children.Add(text); return content;
    }
    internal static void StyleModeTab(RadioButton tab)
    {
        tab.SetResourceReference(FrameworkElement.StyleProperty, "ModeTab");
        // Ui.Icon and Ui.Text normally own their colors. Selected tabs instead
        // need the contrast color of the tab, including for custom palettes.
        if (tab.Content is not Panel label) return;
        foreach (var child in label.Children)
        {
            if (child is Shape glyph)
                glyph.SetBinding(Shape.FillProperty, new Binding(nameof(Control.Foreground)) { Source = tab });
            else if (child is TextBlock text)
                text.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Control.Foreground)) { Source = tab });
        }
    }

    public static Button SearchClearButton(TextBox search)
    {
        var clear = IconButton("Close", L.T("Clear search"), () => { search.Clear(); search.Focus(); });
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.VerticalAlignment = VerticalAlignment.Center;
        clear.Margin = new Thickness(0, 0, 6, 0);
        clear.Width = clear.Height = clear.MinHeight = 32;
        clear.Content = Icon("Close", 13);
        void Refresh() => clear.Visibility = search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        search.TextChanged += (_, _) => Refresh();
        Refresh();
        return clear;
    }
    public static Border SearchEmptyState(string title, string detail)
    {
        var copy = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 400 };
        var badge = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(15), HorizontalAlignment = HorizontalAlignment.Center };
        badge.SetResourceReference(Border.BackgroundProperty, "Hover");
        var icon = Icon("Search", 22); icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
        icon.SetResourceReference(Shape.FillProperty, "Muted"); badge.Child = icon; copy.Children.Add(badge);
        var heading = Text(title, 16, true, muted: true); heading.TextAlignment = TextAlignment.Center; heading.HorizontalAlignment = HorizontalAlignment.Center;
        heading.Margin = new Thickness(0, 14, 0, 0); copy.Children.Add(heading);
        var explanation = Text(detail, 13, muted: true); explanation.TextAlignment = TextAlignment.Center; explanation.HorizontalAlignment = HorizontalAlignment.Center;
        explanation.Margin = new Thickness(0, 5, 0, 0); copy.Children.Add(explanation);
        var surface = new Border { Child = copy, MinHeight = 176, Padding = new Thickness(24), Margin = new Thickness(0, 8, 0, 0),
            CornerRadius = DesignTokens.PanelRadius, BorderThickness = new Thickness(1) };
        surface.SetResourceReference(Border.BackgroundProperty, "Card");
        surface.SetResourceReference(Border.BorderBrushProperty, "Divider");
        return surface;
    }
    public static Button ImportPrompt(string icon, string title, string detail, Action open)
    {
        var button = Button(title, open);
        button.HorizontalAlignment = HorizontalAlignment.Center; button.VerticalAlignment = VerticalAlignment.Center;
        button.Padding = new Thickness(32, 24, 32, 24); button.Margin = new Thickness(16);
        var content = new StackPanel { MaxWidth = 310 };
        var symbol = Icon(icon, 36); symbol.SetResourceReference(Shape.FillProperty, "AccentOnSurface"); symbol.HorizontalAlignment = HorizontalAlignment.Center; symbol.Margin = new Thickness(0, 0, 0, 14); content.Children.Add(symbol);
        var heading = Text(title, 18, true); heading.TextAlignment = TextAlignment.Center; content.Children.Add(heading);
        var caption = Text(detail, 12, muted: true); caption.TextAlignment = TextAlignment.Center; caption.Margin = new Thickness(0, 8, 0, 0); content.Children.Add(caption);
        button.Content = content;
        button.SetResourceReference(Control.BackgroundProperty, "Card");
        return button;
    }
    public static Border Card(UIElement child, double padding = 20)
    {
        var b = new ContourBorder { PanelShape = true, Crop = true, Child = child, Padding = new Thickness(padding), CornerRadius = DesignTokens.PanelRadius, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 14) };
        b.SetResourceReference(Border.BackgroundProperty, "Card"); b.SetResourceReference(Border.BorderBrushProperty, "Divider"); return b;
    }
    public static Border Shortcut(string gesture)
    {
        var keys = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var key in gesture.Split('+'))
        {
            var label = Text(key.Trim(), 11.5, true, true);
            label.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            var cap = new Border { Child = label, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 4, 0), CornerRadius = DesignTokens.CompactRadius, BorderThickness = new Thickness(1) };
            cap.SetResourceReference(Border.BackgroundProperty, "Field"); cap.SetResourceReference(Border.BorderBrushProperty, "Stroke"); keys.Children.Add(cap);
        }
        return new Border { Child = keys, VerticalAlignment = VerticalAlignment.Center };
    }
    public static Button ColorButton(string color, Action action)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), BorderBrush = Brush("Stroke"), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 9, 0) });
        content.Children.Add(Text(L.T("Choose color"), 13, true));
        var button = Button(L.T("Choose color"), action); button.Content = content; AutomationProperties.SetName(button, L.F($"Choose color, current {color}")); return button;
    }
    /// <summary>A setting: icon badge, title, optional help, and its control on the right. The icon follows the title unless one is named.</summary>
    public static Grid Row(string title, string? description, FrameworkElement control, string? icon = null)
    {
        var badge = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        badge.SetResourceReference(Border.BackgroundProperty, "Hover");
        var symbol = Icon(icon ?? IconHints.For(title) ?? "Settings", 15); symbol.HorizontalAlignment = HorizontalAlignment.Center; symbol.VerticalAlignment = VerticalAlignment.Center;
        badge.Child = symbol;
        // The badge lights up while the pointer is on its row, so it is clear which control a click will change.
        void Light(bool on)
        {
            badge.SetResourceReference(Border.BackgroundProperty, on ? "Selected" : "Hover");
            symbol.SetResourceReference(Shape.FillProperty, on ? "AccentOnSurface" : "Text");
        }
        var grid = new Grid { Margin = new Thickness(0, 9, 0, 9) };
        grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var labels = new StackPanel { Margin = new Thickness(44, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        labels.Children.Add(Text(title, 13.5, true));
        if (description != null) { var t = Text(description, 12, muted: true); t.Margin = new Thickness(0, 3, 0, 0); labels.Children.Add(t); }
        // Labels and control keep their positions in Children; the badge is appended so existing lookups are unaffected.
        // A control keeps its own height when the description wraps to several lines.
        if (control.VerticalAlignment == VerticalAlignment.Stretch) control.VerticalAlignment = VerticalAlignment.Center;
        if (control is Button && control.Margin == new Thickness(0, 0, 6, 0)) control.Margin = new Thickness(0);
        if (description != null && control.ToolTip == null && control is not TextBlock)
            Tip(control, title + "\n" + description);
        grid.Children.Add(labels); Grid.SetColumn(control, 1); grid.Children.Add(control); grid.Children.Add(badge);
        grid.Background = Brushes.Transparent; grid.MouseEnter += (_, _) => Light(true); grid.MouseLeave += (_, _) => Light(false); AutomationProperties.SetName(control, title); return grid;
    }
    public static CheckBox Toggle(bool value, Action<bool> changed)
    {
        var c = new CheckBox { IsChecked = value }; Motion.ToggleFeedback(c); c.Checked += (_, _) => changed(true); c.Unchecked += (_, _) => changed(false); return c;
    }
    /// <summary>The mark in front of a choice that runs an optional AI model, so people can see where the models are used.</summary>
    public const string AiMark = "★ ";
    /// <param name="aiChoices">Values that use an optional AI model; they are shown with <see cref="AiMark"/>.</param>
    public static ComboBox Choice(IEnumerable<string> choices, string selected, Action<string> changed, bool translate = true, IEnumerable<string>? aiChoices = null, Func<string, string>? display = null)
    {
        var c = new ComboBox { ItemsSource = choices.ToArray(), SelectedItem = selected, MinWidth = 176 };
        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty, new Binding { Converter = new ChoiceLabelConverter(aiChoices?.ToHashSet(StringComparer.Ordinal), display) });
        label.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        if (translate) c.ItemTemplate = new DataTemplate { VisualTree = label };
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is string v) changed(v); }; return c;
    }
    public static void ExcludePopup(Visual visual, Window? owningWindow = null)
    {
        var settings = (Application.Current as App)?.Controller?.Settings;
        Window? owner = owningWindow ?? PopupOwner(visual);
        bool exclude = settings == null || (owner != null ? AppCapturePrivacy.ShouldHidePopup(owner, settings) : settings.HideControlsFromCapture);
        if (PresentationSource.FromVisual(visual) is HwndSource source && !NativeWindowService.TryExcludeHandle(source.Handle, exclude, out var error))
            (Application.Current as App)?.Controller?.Report(error ?? "Could not hide a control popup from capture.");
    }
    internal static Window? PopupOwner(DependencyObject? element)
    {
        // Popup visuals live in a separate HWND; follow their placement/container chain.
        var visited = new HashSet<DependencyObject>();
        while (element != null && visited.Add(element))
        {
            if (element is ContextMenu menu) { element = menu.PlacementTarget; continue; }
            if (element is ToolTip tip) { element = tip.PlacementTarget; continue; }
            if (element is Popup popup) { element = popup.PlacementTarget ?? popup.TemplatedParent; continue; }
            if (Window.GetWindow(element) is Window owner) return owner;
            element = ItemsControl.ItemsControlFromItemContainer(element) ??
                (element is FrameworkElement framework ? framework.Parent ?? framework.TemplatedParent : null) ??
                (element is Visual ? VisualTreeHelper.GetParent(element) : null);
        }
        return null;
    }
    public static void Tip(FrameworkElement element, string label)
    {
        var tip = new ToolTip { Content = label };
        tip.Opened += (_, _) => Motion.PopupEntrance(tip.Template?.FindName("TipSurface", tip) as FrameworkElement);
        element.ToolTip = tip;
    }
    private sealed class ChoiceLabelConverter(HashSet<string>? ai, Func<string, string>? display) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is string text ? (ai?.Contains(text) == true ? AiMark : "") + L.T(display?.Invoke(text) ?? text) : "";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
