using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed class SharingWelcomeWindow : Window
{
    internal SharingWelcomeWindow(System.Func<bool> acknowledge)
    {
        Title = L.T("Screen sharing"); Width = 500; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false; Background = Brushes.Transparent;
        UtilityWindowChrome.EnableBackdrop(this);
        var body = new StackPanel();
        body.Children.Add(Ui.Text(L.T("Your tools can appear in screen shares"), 17, true));
        var explanation = Ui.Text(L.T("Drawing and audience effects stay visible. Recorder controls, drawing controls, notes, notifications and the teleprompter start hidden. Change each choice in Settings → Privacy."), 14);
        explanation.Margin = new Thickness(0, 10, 0, 0); body.Children.Add(explanation);
        var guidance = Ui.Text(L.T("Hiding depends on the recording or sharing app. These windows might still be visible. Check what your viewers see."), 13, muted: true);
        var inset = DialogPresentation.Panel(guidance, new Thickness(12), "Field");
        inset.Margin = new Thickness(0, 14, 0, 0); body.Children.Add(inset);
        var done = Ui.Button(L.T("Got it"), () => { if (acknowledge()) Close(); }, true);
        done.MinWidth = 104; done.Margin = new Thickness(0); done.HorizontalAlignment = HorizontalAlignment.Right; done.IsDefault = true;
        var card = UtilityWindowChrome.DialogCard(this, DialogPresentation.Header(this, Title, "Monitor", L.T("Close")), body,
            DialogPresentation.Footer(done), 24);
        card.SetResourceReference(Border.BackgroundProperty, "Surface"); Content = card;
        Loaded += (_, _) => done.Focus();
        Motion.WindowEntrance(this);
    }
}
