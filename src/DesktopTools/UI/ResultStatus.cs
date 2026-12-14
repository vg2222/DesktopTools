using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace DesktopTools.UI;

/// <summary>Persistent, non-color feedback for reading and translation, outside the document.</summary>
internal sealed class ResultStatus : DockPanel
{
    private readonly TextBlock message;
    private readonly Border mark = DialogPresentation.Symbol("Check", 24, "AccentOnSurface");

    internal ResultStatus(TextBlock message)
    {
        this.message = message;
        mark.Name = "ResultReady";
        mark.Margin = new Thickness(0, 0, 8, 0);
        mark.Visibility = Visibility.Collapsed;
        MinHeight = mark.Height;
        Children.Add(mark);
        Children.Add(message);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
    }

    internal void Ready()
    {
        mark.Visibility = Visibility.Visible;
        message.FontWeight = FontWeights.Medium;
        message.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        if (!IsVisible) return;
        Motion.Reveal(mark);
        UIElementAutomationPeer.FromElement(message)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    internal void Reset()
    {
        mark.Visibility = Visibility.Collapsed;
        message.FontWeight = FontWeights.Normal;
        message.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
    }
}
