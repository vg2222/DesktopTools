using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.Presentation;

namespace DesktopTools.UI;

internal sealed class WinterWelcomeWindow : Window
{
    internal WinterWelcomeWindow(bool active, Func<bool, bool> answer)
    {
        Title = L.T("New Year theme");
        Width = 532;
        SizeToContent = SizeToContent.Height;
        ShowInTaskbar = false;
        var zoom = new ScaleTransform(1, 1, .64, .5);
        var picture = new ImageBrush(WinterImages.Home.Value)
        {
            Stretch = Stretch.UniformToFill, RelativeTransform = zoom
        };
        var scene = new Border
        {
            Height = 178, Background = picture, CornerRadius = new CornerRadius(14),
            Child = new WinterBackdrop(() => true, () => true, () => Motion.Enabled, 0)
            { Margin = new Thickness(5) }
        };
        var copy = new StackPanel { Margin = new Thickness(14, 18, 14, 12) };
        copy.Children.Add(Ui.Text(Title, 24, true));
        var description = Ui.Text(L.T("Enjoy a snowy mountain view and a New Year countdown through January 14."), 14, muted: true);
        description.Margin = new Thickness(0, 6, 0, 19);
        copy.Children.Add(description);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        void Choose(bool apply) { if (answer(apply)) Close(); }
        if (!active)
        {
            var keep = Ui.Button(L.T("Keep my theme"), () => Choose(false));
            Ui.SetGlyph(keep, null);
            keep.Tag = "winter-keep";
            keep.Margin = new Thickness(0, 4, 8, 0);
            actions.Children.Add(keep);
        }
        var accept = Ui.Button(active ? L.T("Got it") : L.T("Apply theme"), () => Choose(true), true);
        Ui.SetGlyph(accept, null);
        accept.Tag = "winter-apply";
        accept.Margin = new Thickness(0, 4, 0, 0);
        actions.Children.Add(accept);
        copy.Children.Add(actions);
        var body = new StackPanel();
        body.Children.Add(scene);
        body.Children.Add(copy);
        var card = new Border
        {
            Padding = new Thickness(10), CornerRadius = new CornerRadius(22), BorderThickness = new Thickness(1),
            Child = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }
        };
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "DeskStroke");
        Content = card;
        scene.Loaded += (_, _) =>
        {
            if (!Motion.Enabled || !Motion.AllowTransform) return;
            var settle = new DoubleAnimation(1.13, 1, TimeSpan.FromSeconds(2.4 * Motion.DurationScale))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop
            };
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
        };
    }
}
