using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal sealed class RecordingHudWindow : Window
{
    private readonly TextBlock time = Ui.Text("00:00", 20, true);
    private readonly TextBlock state = Ui.Text(L.T("Starting recording"), 11, true, muted: true);
    private readonly Ellipse indicator = new() { Width = 9, Height = 9, Fill = Brushes.Goldenrod, Margin = new Thickness(0, 0, 9, 0) };
    private readonly Button pause, stop, marker;
    private readonly TextBlock sourceName;
    private readonly ProgressBar microphoneMeter = RecordingAudioMeter.Create(5, new Thickness(0));
    private readonly ProgressBar systemMeter = RecordingAudioMeter.Create(5, new Thickness(0));
    private readonly StackPanel meterRow = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 0) };
    private readonly string sourceLabel;
    private bool completed;
    private bool markerShortcutAvailable;
    private readonly ColumnDefinition timeColumn;
    private (bool Paused, bool Stopping, bool Suspended, bool Starting)? displayedState;

    internal RecordingHudWindow(string source, Action togglePause, Action requestStop, bool excludeFromCapture, MonitorInfo? display = null, Action? addMarker = null)
    {
        Title = L.T("Screen recorder"); Width = addMarker == null ? 420 : 468; Height = 72; ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual;
        MonitorInfo monitor;
        if (display != null) monitor = display;
        else
        {
            try { monitor = MonitorService.GetCurrent(); }
            catch (System.ComponentModel.Win32Exception) { monitor = MonitorService.GetCurrent(primary: true); }
        }
        var initial = BottomPlacement(monitor, new Size(Width, Height));
        Left = initial.Left / monitor.ScaleX; Top = initial.Top / monitor.ScaleY;
        Loaded += (_, _) =>
        {
            var bounds = BottomPlacement(monitor, new Size(ActualWidth, ActualHeight));
            NativeMethods.SetWindowPos(new WindowInteropHelper(this).Handle, new nint(-1),
                (int)bounds.X, (int)bounds.Y, (int)bounds.Width, (int)bounds.Height, 0x10);
        };
        var row = new Grid(); foreach (var width in new[] { 18d, 110, 1, double.NaN, addMarker == null ? 0 : 48, 48, 48 }) row.ColumnDefinitions.Add(new ColumnDefinition { Width = double.IsNaN(width) ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        timeColumn = row.ColumnDefinitions[1]; time.TextWrapping = TextWrapping.NoWrap;
        time.SetResourceReference(TextBlock.FontFamilyProperty, "BodyFont");
        System.Windows.Documents.Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        state.TextWrapping = TextWrapping.NoWrap; state.TextTrimming = TextTrimming.CharacterEllipsis;
        var clock = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        clock.Children.Add(state); clock.Children.Add(time);
        void Add(UIElement child, int column) { Grid.SetColumn(child, column); row.Children.Add(child); }
        Add(indicator, 0); Add(clock, 1);
        var divider = new Border { Width = 1, Height = 28 }; divider.SetResourceReference(Border.BackgroundProperty, "Stroke"); Add(divider, 2);
        sourceLabel = source; var name = sourceName = Ui.Text(source, 12); name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis; name.ToolTip = source;
        var label = new DockPanel { Margin = new Thickness(14, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; var icon = Ui.Icon("Monitor", 20); icon.Margin = new Thickness(0, 0, 9, 0); label.Children.Add(icon);
        var sourceStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; sourceStack.Children.Add(name);
        microphoneMeter.Width = systemMeter.Width = 46;
        microphoneMeter.ToolTip = L.T("Microphone activity"); systemMeter.ToolTip = L.T("System audio activity");
        AutomationProperties.SetName(microphoneMeter, L.T("Microphone activity")); AutomationProperties.SetName(systemMeter, L.T("System audio activity"));
        meterRow.Children.Add(microphoneMeter); systemMeter.Margin = new Thickness(8, 0, 0, 0); meterRow.Children.Add(systemMeter); meterRow.Visibility = Visibility.Collapsed;
        sourceStack.Children.Add(meterRow); label.Children.Add(sourceStack); Add(label, 3);
        marker = Ui.IconButton("Pin", L.T("Add marker"), () => addMarker?.Invoke());
        marker.Visibility = addMarker == null ? Visibility.Collapsed : Visibility.Visible;
        pause = Ui.IconButton("Pause", L.T("Pause"), togglePause); stop = Ui.IconButton("Stop", L.T("Stop"), requestStop);
        foreach (var button in new[] { marker, pause, stop }) { button.Width = button.Height = 42; button.Padding = new Thickness(9); button.Margin = new Thickness(3, 0, 3, 0); button.VerticalAlignment = VerticalAlignment.Center; DesignTokens.SetButtonRadius(button, new CornerRadius(14)); }
        marker.SetResourceReference(Control.BackgroundProperty, "Card");
        pause.SetResourceReference(Control.BackgroundProperty, "Card"); stop.Background = new SolidColorBrush(Color.FromRgb(222, 53, 65)); ((Shape)stop.Content).Fill = Brushes.White;
        Add(marker, 4); Add(pause, 5); Add(stop, 6);
        var card = Ui.Card(row, 0); card.Padding = new Thickness(17, 10, 10, 10); card.Margin = new Thickness(0); card.CornerRadius = new CornerRadius(23); card.BorderThickness = new Thickness(0); card.SetResourceReference(Border.BackgroundProperty, "Surface"); Content = card;
        card.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };
        SourceInitialized += (_, _) => NativeWindowService.TryExcludeFromCapture(this, excludeFromCapture, out _);
        Closing += (_, e) => { if (!completed) { e.Cancel = true; requestStop(); } };
        Motion.WindowEntrance(this);
    }
    internal void Update(TimeSpan elapsed, bool paused, bool stopping, bool sourceSuspended = false, bool starting = false)
    {
        string value = RecordingTime.Format(elapsed, compact: true);
        bool timeChanged = time.Text != value, stateChanged = displayedState != (paused, stopping, sourceSuspended, starting);
        if (!timeChanged && !stateChanged) return;
        time.Text = value;
        timeColumn.Width = new GridLength(110 + Math.Max(0, value.Length - 8) * 14);
        string label = L.T(stopping ? "Finishing" : starting ? "Starting recording" : paused ? "Paused" : "Recording");
        AutomationProperties.SetName(time, label + " " + value);
        if (!stateChanged) return;
        displayedState = (paused, stopping, sourceSuspended, starting);
        state.Text = label; state.ToolTip = label;
        indicator.Fill = stopping || paused || starting || sourceSuspended ? Brushes.Goldenrod : Brushes.IndianRed; Ui.Tip(time, label);
        pause.Content = Ui.Icon(paused ? "Play" : "Pause"); string action = L.T(paused ? "Resume" : "Pause"); Ui.Tip(pause, action); AutomationProperties.SetName(pause, action); pause.IsEnabled = stop.IsEnabled = !stopping; marker.IsEnabled = !paused && !stopping && !starting && !sourceSuspended;
        if (sourceSuspended || starting) pause.IsEnabled = false;
        sourceName.Text = sourceSuspended ? L.T("Source paused") : sourceLabel; sourceName.ToolTip = sourceSuspended ? L.T("Source window is minimized or hidden. Recording is paused.") : sourceLabel;
    }
    internal void Finish() { completed = true; Close(); }
    internal void SetMarkerShortcut(bool available) { markerShortcutAvailable = available; SetMarkerCount(0); }
    internal void SetMarkerCount(int count)
    {
        string label = L.T("Add marker") + (markerShortcutAvailable ? " (Ctrl+Alt+M)" : "") + (count > 0 ? $" · {count}" : "");
        Ui.Tip(marker, label);
        AutomationProperties.SetName(marker, label);
    }
    internal void UpdateMeters(double? microphone, double? systemAudio)
    {
        microphoneMeter.Visibility = microphone.HasValue ? Visibility.Visible : Visibility.Collapsed;
        systemMeter.Visibility = systemAudio.HasValue ? Visibility.Visible : Visibility.Collapsed;
        meterRow.Visibility = microphone.HasValue || systemAudio.HasValue ? Visibility.Visible : Visibility.Collapsed;
        microphoneMeter.Value = Math.Clamp(microphone ?? 0, 0, 1);
        systemMeter.Value = Math.Clamp(systemAudio ?? 0, 0, 1);
    }
    internal static Rect BottomPlacement(MonitorInfo monitor, Size size)
    {
        var area = monitor.WorkingArea;
        double width = Math.Min(size.Width * monitor.ScaleX, area.Width);
        double height = Math.Min(size.Height * monitor.ScaleY, area.Height);
        return new Rect(area.Left + (area.Width - width) / 2,
            Math.Max(area.Top, area.Bottom - height - 20 * monitor.ScaleY), width, height);
    }
}
