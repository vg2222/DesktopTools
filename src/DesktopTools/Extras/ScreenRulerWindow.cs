using DesktopTools.Localization;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopTools.UI;
using DesktopTools.Native;

namespace DesktopTools.Extras;

public sealed class ScreenRulerWindow : Window
{
    private readonly RulerMarks marks = new();
    private readonly Border strip;
    private readonly TextBlock label;
    private readonly Slider slider;
    private bool refreshing;
    private double length = 600;
    private bool vertical;
    public double Length { get => length; set { length = double.IsFinite(value) ? Math.Clamp(value, 100, 1600) : 600; FitToMonitor(); } }
    public bool IsVertical { get => vertical; set { vertical = value; FitToMonitor(); } }
    public ScreenRulerWindow()
    {
        Title = L.T("DesktopTools Ruler"); WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        Motion.WindowEntrance(this);
        var stack = new StackPanel();
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(Ui.ActionButton("RotateRight", L.T("Rotate"), () => IsVertical = !IsVertical));
        controls.Children.Add(Ui.ActionButton("Close", L.T("Close"), Close)); stack.Children.Add(controls);
        label = Ui.Text("", 12); label.Margin = new Thickness(0, 8, 0, 6); stack.Children.Add(label);
        slider = new Slider { Minimum = 100, Maximum = 1600, TickFrequency = 10, IsSnapToTickEnabled = true, Value = 600, ToolTip = L.T("Ruler length in logical pixels") };
        AutomationProperties.SetName(slider, L.T("Ruler length in logical pixels"));
        slider.ValueChanged += (_, _) => Length = slider.Value; stack.Children.Add(slider);
        strip = new Border { Child = marks, Margin = new Thickness(0, 10, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.SizeAll };
        strip.SetResourceReference(Border.BackgroundProperty, "Selected");
        marks.SetResourceReference(Control.ForegroundProperty, "Text");
        marks.SetResourceReference(Control.FontFamilyProperty, "MonoFont");
        Ui.Tip(strip, L.T("Drag to move"));
        AutomationProperties.SetHelpText(strip, L.T("Drag to move"));
        strip.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) { e.Handled = true; DragMove(); FitToMonitor(); } };
        stack.Children.Add(strip);
        var card = Ui.Card(stack, 12); card.Margin = new Thickness(0); card.SetResourceReference(Border.BackgroundProperty, "Surface"); Content = card;
        FitToMonitor();
    }
    internal void FitToMonitor()
    {
        if (refreshing) return;
        refreshing = true;
        try
        {
            nint handle = new WindowInteropHelper(this).Handle;
            var monitor = handle != 0 ? MonitorService.GetForWindow(this) : MonitorService.GetCurrent(primary: true);
            double maximum = Math.Max(100, Math.Min(1600, vertical
                ? monitor.WorkingArea.Height / monitor.ScaleY - 234
                : monitor.WorkingArea.Width / monitor.ScaleX - 104));
            double displayedLength = Math.Min(length, maximum);
            slider.Maximum = maximum; slider.Value = displayedLength;
            marks.Vertical = vertical;
            strip.Width = vertical ? 60 : displayedLength; strip.Height = vertical ? displayedLength : 60;
            Width = Math.Max(290, strip.Width + 26); Height = strip.Height + 126;
            label.Text = L.F($"{displayedLength:0} logical pixels · drag ruler to move");
            marks.InvalidateVisual();
            if (handle != 0)
            {
                UpdateLayout();
                MonitorService.KeepWindowInWorkingArea(this);
            }
        }
        finally { refreshing = false; }
    }
    private sealed class RulerMarks : Control
    {
        public bool Vertical { get; set; }
        protected override void OnRender(DrawingContext dc)
        {
            var pen = new Pen(Foreground, 1);
            double extent = Vertical ? ActualHeight : ActualWidth;
            for (int position = 0; position <= extent; position += 10)
            {
                int depth = position % 100 == 0 ? 24 : position % 50 == 0 ? 17 : 10;
                dc.DrawLine(pen, Vertical ? new Point(0, position) : new Point(position, 0), Vertical ? new Point(depth, position) : new Point(position, depth));
                if (position % 100 == 0)
                {
                    var text = new FormattedText(position.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), 11, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                    dc.DrawText(text, Vertical ? new Point(26, Math.Min(position + 2, Math.Max(0, extent - 14))) : new Point(Math.Min(position + 2, Math.Max(0, extent - text.Width)), 29));
                }
            }
        }
    }
}
