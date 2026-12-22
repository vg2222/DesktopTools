using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.Native;

namespace DesktopTools.UI;

internal sealed class PaletteWindow : Window
{
    private readonly AppController controller;
    private readonly MonitorInfo monitor;
    private readonly Dictionary<string, Button> tools = [];
    private readonly Button undo;
    private readonly Button redo;
    private readonly Button swatch;
    private readonly List<Action> syncControls = [];
    private readonly WrapPanel contextual = new();
    private bool syncing;
    private readonly Button interact;
    public PaletteWindow(AppController controller, MonitorInfo monitor)
    {
        this.controller = controller; this.monitor = monitor;
        Title = L.T("Drawing tools"); WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
        AllowsTransparency = true; Background = Brushes.Transparent;
        double availableWidth = Math.Max(220, monitor.WorkingArea.Width / monitor.ScaleX - 44);
        var layout = new StackPanel { MaxWidth = availableWidth };
        var top = new WrapPanel(); var bottom = new WrapPanel();
        var grip = Ui.Icon("More", 16);
        grip.RenderTransformOrigin = new Point(.5, .5); grip.RenderTransform = new RotateTransform(90);
        var handle = new Border
        {
            Child = grip, Width = 24, Height = 36, CornerRadius = new CornerRadius(6),
            Margin = new Thickness(0, 0, 5, 0), Background = Brushes.Transparent, Cursor = Cursors.SizeAll
        };
        Ui.Tip(handle, L.T("Drag drawing tools"));
        handle.MouseLeftButtonDown += (_, e) => { if (e.ButtonState != MouseButtonState.Pressed) return; DragMove(); ClampPosition(); controller.UpdateSettings(s => { s.PaletteX = Left - monitor.Bounds.X / monitor.ScaleX; s.PaletteY = Top - monitor.Bounds.Y / monitor.ScaleY; }); };
        top.Children.Add(handle);
        var select = Ui.Button(L.T("Select"), () => controller.SetTool("Select")); Ui.Tip(select, L.T("Select, move or resize (V)")); tools["Select"] = select; top.Children.Add(select);
        foreach (var (name, key) in new[] { ("Pen", "P"), ("Highlighter", "H"), ("Arrow", "A"), ("Line", "L"), ("Rectangle", "R"), ("Ellipse", "O"), ("Text", "T"), ("Number", "N"), ("Eraser", "E") })
        {
            var b = Ui.IconButton(name, L.F($"{L.T(name)} ({key})"), () => controller.SetTool(name)); tools[name] = b; top.Children.Add(b);
        }
        undo = Ui.IconButton("Undo", L.T("Undo (Ctrl+Z)"), controller.Document.Undo); redo = Ui.IconButton("Redo", L.T("Redo (Ctrl+Y)"), controller.Document.Redo); top.Children.Add(undo); top.Children.Add(redo);
        bottom.Children.Add(Ui.IconButton("Capture", L.T("Capture region"), () => _ = controller.CaptureAsync()));
        bottom.Children.Add(Ui.IconButton("Clear", L.T("Clear all · undoable"), controller.Document.Clear));
        bottom.Children.Add(Ui.Button(L.T("Duplicate"), controller.DuplicateSelected));
        interact = Ui.Button(L.T("Interact"), () => controller.Interact()); bottom.Children.Add(interact); bottom.Children.Add(Ui.Button(L.T("Switch monitor"), controller.ChooseMonitor));
        bottom.Children.Add(Ui.Button(L.T("Hide palette"), controller.TogglePalette)); bottom.Children.Add(Ui.IconButton("Close", L.T("Hide annotations (Esc)"), () => controller.HideAnnotations(animateControls: true)));
        var toolSurface = DialogPresentation.Panel(top, new Thickness(4), "Card");
        layout.Children.Add(toolSurface);
        var quick = new WrapPanel { Margin = new Thickness(4, 6, 4, 0), Tag = "drawing-quick" };
        foreach (var color in new[] { "#2870FF", "#FF4545", "#FF963C", "#FFCF32", "#37C978", "#AE78FF", "#FFFFFF", "#161719" })
        {
            var dot = ColorPickerWindow.ColorDot(color, () => controller.UpdateSettings(s => s.Color = color));
            quick.Children.Add(dot);
            syncControls.Add(() => ColorPickerWindow.Mark(dot, color, controller.Settings.Color));
        }
        swatch = Ui.Button("", controller.PickColor, ButtonKind.Ghost);
        swatch.Width = swatch.Height = swatch.MinHeight = 32;
        swatch.MinWidth = 0;
        swatch.Padding = new Thickness(3);
        swatch.Margin = new Thickness(1, 0, 10, 0);
        Ui.Tip(swatch, L.T("Custom color"));
        System.Windows.Automation.AutomationProperties.SetName(swatch, L.T("Custom color"));
        quick.Children.Add(swatch);
        quick.Children.Add(Adjustment("Thickness", 1, 24, 1, () => controller.Settings.Thickness,
            v => controller.UpdateSettings(s => s.Thickness = v), v => L.F($"{v:0.#} px")));
        quick.Children.Add(Adjustment("Opacity", 5, 100, 5, () => controller.Settings.Opacity * 100,
            v => controller.UpdateSettings(s => s.Opacity = v / 100), v => $"{v:0}%"));
        layout.Children.Add(quick);
        layout.Children.Add(contextual);
        var arrow = Adjustment("Arrowhead size", .5, 3, .25, () => controller.Settings.ArrowHeadSize,
            v => controller.UpdateSettings(s => s.ArrowHeadSize = v), v => $"{v:0.##}×");
        var font = Adjustment("Font size", 8, 100, 1, () => controller.Settings.FontSize,
            v => controller.UpdateSettings(s => s.FontSize = v), v => L.F($"{v:0} px"));
        var fill = Option("Filled shapes", () => controller.Settings.FillShapes, v => controller.UpdateSettings(s => s.FillShapes = v));
        var snap = Option("Shape snapping", () => controller.Settings.ShapeSnapping, v => controller.UpdateSettings(s => s.ShapeSnapping = v));
        foreach (var item in new[] { arrow, font, fill, snap }) contextual.Children.Add(item);
        syncControls.Add(() =>
        {
            var tool = controller.Tool;
            arrow.Visibility = tool == "Arrow" ? Visibility.Visible : Visibility.Collapsed;
            font.Visibility = tool is "Text" or "Number" ? Visibility.Visible : Visibility.Collapsed;
            fill.Visibility = tool is "Ellipse" or "Rectangle" ? Visibility.Visible : Visibility.Collapsed;
            snap.Visibility = tool is "Arrow" or "Line" or "Rectangle" or "Ellipse" ? Visibility.Visible : Visibility.Collapsed;
        });
        SizeChanged += (_, _) => { if (IsLoaded && double.IsFinite(Left) && double.IsFinite(Top)) ClampPosition(); };
        var commandBar = new Border { Child = bottom, Margin = new Thickness(4, 7, 4, 0) };
        layout.Children.Add(commandBar);
        var card = Ui.Card(layout, 8); card.Margin = new Thickness(0); card.CornerRadius = new CornerRadius(16);
        card.SetResourceReference(Border.BackgroundProperty, "Surface"); Content = card;
        SourceInitialized += (_, _) => ApplyExclusion();
        Loaded += (_, _) =>
        {
            Left = monitor.Bounds.X / monitor.ScaleX + (controller.Settings.PaletteX ?? 28); Top = monitor.Bounds.Y / monitor.ScaleY + (controller.Settings.PaletteY ?? 28); ClampPosition();
        };
        AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((sender, e) =>
        {
            if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
            {
                controller.CancelActiveTool();
                e.Handled = true;
                return;
            }
            if (e.OriginalSource is Slider && e.Key is Key.Left or Key.Right or Key.Home or Key.End or
                Key.Up or Key.Down or Key.PageUp or Key.PageDown) return;
            controller.ForwardKey(sender, e);
        }), true);
        Deactivated += (_, _) => controller.CheckDrawingFocus();
        controller.Document.Changed += Refresh; Closed += (_, _) => controller.Document.Changed -= Refresh;
    }
    private void ClampPosition()
    {
        var r = monitor.WorkingArea; double minX = r.Left / monitor.ScaleX, minY = r.Top / monitor.ScaleY;
        Left = Math.Clamp(Left, minX, Math.Max(minX, r.Right / monitor.ScaleX - ActualWidth)); Top = Math.Clamp(Top, minY, Math.Max(minY, r.Bottom / monitor.ScaleY - ActualHeight));
    }
    public void ApplyExclusion()
    {
        NativeWindowService.ApplyBackdrop(this, controller.Dark, controller.Settings.Transparency);
        if (!NativeWindowService.TryExcludeFromCapture(this, AppCapturePrivacy.ShouldHideFeature("Drawing palette", controller.Settings), out var error)) controller.Report(error ?? L.T("Controls capture exclusion is unavailable. Use Hide palette."));
    }
    public void Refresh()
    {
        foreach (var (name, button) in tools) { if (name == controller.Tool) button.SetResourceReference(BackgroundProperty, "Selected"); else button.Background = Brushes.Transparent; Ui.Tip(button, L.F($"{L.T(name)} ({controller.Settings.DrawingShortcuts[name]})")); }
        Ui.Tip(undo, L.F($"Undo ({controller.Settings.DrawingShortcuts["Undo"]})")); Ui.Tip(redo, L.F($"Redo ({controller.Settings.DrawingShortcuts["Redo"]})"));
        undo.IsEnabled = controller.Document.CanUndo; redo.IsEnabled = controller.Document.CanRedo;
        var sample = (Color)ColorConverter.ConvertFromString(controller.Settings.Color);
        swatch.Content = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(sample), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = "+", FontSize = 17, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Foreground = sample.R*.21 + sample.G*.72 + sample.B*.07 > 150 ? Brushes.Black : Brushes.White } };
        syncing = true;
        try { foreach (var refresh in syncControls) refresh(); }
        finally { syncing = false; }
        interact.Content = L.F($"Interact · {controller.Settings.DrawingShortcuts["Interact"]}");
    }

    private FrameworkElement Option(string label, Func<bool> read, Action<bool> set)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(9, 5, 12, 0) };
        var toggle = Ui.Toggle(read(), v => { if (!syncing) set(v); });
        System.Windows.Automation.AutomationProperties.SetName(toggle, L.T(label));
        row.Children.Add(toggle);
        var text = Ui.Text(L.T(label), 12);
        text.Margin = new Thickness(6, 0, 0, 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);
        syncControls.Add(() => toggle.IsChecked = read());
        return row;
    }

    private FrameworkElement Adjustment(string label, double min, double max, double step, Func<double> read,
        Action<double> set, Func<double, string> format)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(7, 0, 4, 0) };
        var slider = new Slider { Minimum = min, Maximum = Math.Max(max, read()), TickFrequency = step,
            SmallChange = step, LargeChange = step*3, IsSnapToTickEnabled = true, Value = read(), Width = 96, Tag = label };
        var drag = SliderDrag.Wrap(slider);
        var display = Ui.Text(format(read()), 12, true);
        display.MinWidth = 42;
        display.VerticalAlignment = VerticalAlignment.Center;
        display.Margin = new Thickness(6, 0, 0, 0);
        var title = Ui.Text(L.T(label), 12, muted: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 6, 0);
        System.Windows.Automation.AutomationProperties.SetName(slider, L.T(label));
        row.Children.Add(title);
        row.Children.Add(drag);
        row.Children.Add(display);
        slider.ValueChanged += (_, _) =>
        {
            display.Text = format(slider.Value);
            if (!syncing && !drag.IsMouseCaptured) set(slider.Value);
        };
        // One preference write per drag. The readout follows every pointer move.
        drag.LostMouseCapture += (_, _) =>
        {
            if (!syncing && Math.Abs(slider.Value - read()) > .001) set(slider.Value);
        };
        syncControls.Add(() =>
        {
            if (drag.IsMouseCaptured) return;
            slider.Maximum = Math.Max(max, read());
            slider.Value = read();
        });
        return row;
    }
}
