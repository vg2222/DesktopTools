using DesktopTools.Localization;
using DesktopTools.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DesktopTools.UI;

internal sealed class CornerPicker : UniformGrid
{
    internal static Grid CreateRow(AppController controller)
    {
        var picker = new CornerPicker(controller);
        var row = Ui.Row(L.T("Corner style"), null, picker);
        row.SizeChanged += (_, e) => picker.Columns = e.NewSize.Width < 670 ? 2 : AppSettings.CornerStyles.Length;
        return row;
    }

    private CornerPicker(AppController controller)
    {
        Columns = AppSettings.CornerStyles.Length;
        Tag = "corner-picker";
        AutomationProperties.SetName(this, L.T("Corner style"));
        var refresh = new List<Action>();
        foreach (var style in AppSettings.CornerStyles)
        {
            var choice = Ui.Button(L.T(style), () =>
            {
                if (controller.Settings.CornerStyle == style) return;
                if (controller.UpdateSettings(s => s.CornerStyle = style))
                    foreach (var mark in refresh) mark();
            });
            choice.Tag = "corner-" + style;
            choice.Padding = new Thickness(9, 9, 9, 8);
            choice.Margin = new Thickness(3);
            choice.BorderThickness = new Thickness(1.5);
            choice.MinWidth = 110;
            Ui.SetGlyph(choice, null);
            // Only the sample changes shape. A capsule around the entire tile
            // would squeeze both the sample and the selected caption.
            UsePreviewFrame(choice);
            var stack = new StackPanel();
            var preview = new ContourBorder
            {
                Name = "CornerSample", Width = 86, Height = 36, CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 0, 7), HorizontalAlignment = HorizontalAlignment.Center
            };
            ContourBorder.SetProfile(preview, style);
            preview.SetResourceReference(Border.BackgroundProperty, "Accent");
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (double width in new[] { 42d, 26d })
            {
                var line = new Border { Width = width, Height = 3, Margin = new Thickness(0, 2, 0, 2),
                    CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, Opacity = width == 42 ? .9 : .5 };
                line.SetResourceReference(Border.BackgroundProperty, "AccentText");
                lines.Children.Add(line);
            }
            preview.Child = lines;
            stack.Children.Add(preview);
            var caption = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var tick = Ui.Icon("Check", 13);
            tick.Margin = new Thickness(0, 0, 4, 0);
            caption.Children.Add(tick);
            caption.Children.Add(Ui.Text(L.T(style), 12, true));
            stack.Children.Add(caption);
            choice.Content = stack;
            void Mark()
            {
                bool active = controller.Settings.CornerStyle == style;
                tick.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                choice.SetResourceReference(Button.BorderBrushProperty, active ? "AccentOnSurface" : "Divider");
                choice.SetResourceReference(Button.BackgroundProperty, active ? "Selected" : "Field");
                AutomationProperties.SetItemStatus(choice, active ? L.T("Selected") : "");
            }
            refresh.Add(Mark);
            Mark();
            Children.Add(choice);
        }
    }

    internal static void UsePreviewFrame(Button tile)
    {
        ContourBorder.SetProfile(tile, "");
        DesignTokens.SetButtonRadius(tile, new CornerRadius(14));
    }
}
