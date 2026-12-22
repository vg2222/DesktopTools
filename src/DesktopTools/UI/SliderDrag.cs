using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopTools.UI;

internal static class SliderDrag
{
    internal static Border Wrap(Slider slider)
    {
        var hitArea = new Border { Background = Brushes.Transparent, Child = slider, MinHeight = 32 };
        void SetFromPointer(MouseEventArgs e)
        {
            if (slider.Template.FindName("PART_Track", slider) is not Track track || track.ActualWidth <= 0) return;
            double raw = track.ValueFromPoint(e.GetPosition(track));
            if (!double.IsFinite(raw)) return;
            if (slider.IsSnapToTickEnabled && slider.TickFrequency > 0)
                raw = slider.Minimum + Math.Round((raw - slider.Minimum) / slider.TickFrequency) * slider.TickFrequency;
            slider.Value = Math.Clamp(raw, slider.Minimum, slider.Maximum);
        }
        hitArea.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!hitArea.CaptureMouse()) return;
            // Handle the whole drag here, before the Slider's one-shot track click.
            // Keep keyboard focus cues available when the user tabs back to the control.
            if (slider.Template.FindName("FocusRing", slider) is UIElement ring) ring.Opacity = 0;
            SetFromPointer(e);
            e.Handled = true;
        };
        hitArea.PreviewMouseMove += (_, e) =>
        {
            if (!hitArea.IsMouseCaptured) return;
            if (e.LeftButton != MouseButtonState.Pressed) { hitArea.ReleaseMouseCapture(); return; }
            SetFromPointer(e);
            e.Handled = true;
        };
        hitArea.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!hitArea.IsMouseCaptured) return;
            SetFromPointer(e);
            hitArea.ReleaseMouseCapture();
            e.Handled = true;
        };
        void RestoreFocusCue()
        {
            if (slider.Template.FindName("FocusRing", slider) is UIElement ring) ring.ClearValue(UIElement.OpacityProperty);
        }
        slider.GotKeyboardFocus += (_, _) => RestoreFocusCue();
        slider.PreviewKeyDown += (_, _) => RestoreFocusCue();
        hitArea.Unloaded += (_, _) => { if (hitArea.IsMouseCaptured) hitArea.ReleaseMouseCapture(); };
        return hitArea;
    }
}
