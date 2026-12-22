using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal static class AppearanceChoices
{
    internal static FrameworkElement Create(AppController controller, string tagPrefix, Action changed)
    {
        var choices = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 0, -4, 12) };
        var choicesByTheme = new Dictionary<string, (Button Button, FrameworkElement Check)>();
        const string holiday = "New Year theme";
        bool seasonal = NewYear.InSeason(DateTime.Now) && !SystemParameters.HighContrast;
        string Current() => seasonal && controller.Settings.NewYearTheme ? holiday : controller.Settings.Theme;
        void Mark()
        {
            foreach (var (name, choice) in choicesByTheme)
            {
                bool selected = Current() == name;
                bool animate = Motion.Enabled && choice.Check.IsVisible;
                Motion.Retarget(choice.Check, UIElement.OpacityProperty, selected ? 1 : 0, Motion.HoverDuration, animate);
                var scale = (ScaleTransform)choice.Check.RenderTransform;
                Motion.Retarget(scale, ScaleTransform.ScaleXProperty, selected ? 1 : .72, Motion.IndicatorDuration, animate);
                Motion.Retarget(scale, ScaleTransform.ScaleYProperty, selected ? 1 : .72, Motion.IndicatorDuration, animate);
                AutomationProperties.SetItemStatus(choice.Button, selected ? L.T("Selected") : "");
            }
        }
        string[] modes = seasonal ? [holiday, "System", "Light", "Dark"] : ["System", "Light", "Dark"];
        foreach (var name in modes)
        {
            var button = Ui.Button(L.T(name), () =>
            {
                if (Current() == name) return;
                if (controller.UpdateSettings(s =>
                {
                    if (seasonal) s.NewYearTheme = name == holiday;
                    if (name != holiday) s.Theme = name;
                }))
                {
                    Mark();
                    changed();
                }
            });
            button.Tag = tagPrefix + name;
            CornerPicker.UsePreviewFrame(button);
            button.Margin = new Thickness(4, 0, 4, 0);
            button.Padding = new Thickness(7);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var tile = new StackPanel();
            if (name == holiday)
            {
                var badge = Ui.Text(L.T("Seasonal"), 10.5, true);
                badge.Foreground = Brushes.White;
                var label = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(232, 15, 44, 71)), Child = badge,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(5), CornerRadius = new CornerRadius(6), Padding = new Thickness(6, 2, 6, 2)
                };
                tile.Children.Add(new Border
                {
                    Background = new ImageBrush(WinterImages.Home.Value) { Stretch = Stretch.UniformToFill },
                    CornerRadius = new CornerRadius(8), Height = 66, Child = label
                });
            }
            else
            {
                var light = new SolidColorBrush(Color.FromRgb(241, 243, 246));
                var dark = new SolidColorBrush(Color.FromRgb(27, 28, 31));
                var split = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, .4) };
                split.GradientStops.Add(new GradientStop(light.Color, .5));
                split.GradientStops.Add(new GradientStop(dark.Color, .5));
                var miniature = new DockPanel { Margin = new Thickness(8) };
                var rail = new Border { Width = 24, Background = Brushes.Gray, Opacity = .38, CornerRadius = new CornerRadius(4) };
                miniature.Children.Add(rail);
                var rows = new StackPanel { Margin = new Thickness(8, 2, 0, 0) };
                foreach (int height in new[] { 6, 14, 14 })
                    rows.Children.Add(new Border { Background = Brushes.Gray, Opacity = height == 6 ? .8 : .3,
                        Height = height, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 5) });
                miniature.Children.Add(rows);
                tile.Children.Add(new Border { Background = name == "System" ? split : name == "Light" ? light : dark,
                    CornerRadius = new CornerRadius(8), Height = 66, Child = miniature });
            }
            var caption = new DockPanel { Margin = new Thickness(5, 7, 5, 2) };
            var mark = Ui.Icon("Check", 15);
            mark.RenderTransformOrigin = new Point(.5, .5);
            mark.RenderTransform = new ScaleTransform();
            mark.IsHitTestVisible = false;
            choicesByTheme.Add(name, (button, mark));
            DockPanel.SetDock(mark, Dock.Right);
            caption.Children.Add(mark);
            var title = Ui.Text(L.T(name), 13, true);
            title.TextWrapping = TextWrapping.NoWrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            Ui.Tip(button, L.T(name));
            caption.Children.Add(title);
            tile.Children.Add(caption);
            button.Content = tile;
            choices.Children.Add(button);
        }
        Mark();
        return choices;
    }
}
