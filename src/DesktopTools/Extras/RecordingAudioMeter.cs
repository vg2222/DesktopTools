using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal static class RecordingAudioMeter
{
    internal static double Smooth(double current, double peak)
    {
        double target = Math.Clamp(peak, 0, 1);
        double level = current + (target - current) * (target > current ? .8 : .18);
        return level < .001 ? 0 : level;
    }

    internal static ProgressBar Create(double height, Thickness margin)
    {
        var bar = NotificationSurface.CreateProgressBar(0, null);
        bar.Name = "";
        bar.SetResourceReference(Control.BackgroundProperty, "Hover");
        bar.Height = height;
        bar.Margin = margin;
        AutomationProperties.SetHelpText(bar, "");
        return bar;
    }
}
