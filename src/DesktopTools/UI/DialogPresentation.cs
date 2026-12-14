using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace DesktopTools.UI;

internal static class DialogPresentation
{
    internal sealed class FocusFrame(Border card) : Grid
    {
        internal Border Card { get; } = card;
    }

    internal static FocusFrame FocusCard(Window window, string title, string icon, UIElement body, params Button[] buttons)
    {
        // A single per-pixel alpha surface keeps the system frame and its smaller
        // shadow mask from showing through over another DesktopTools window.
        const double inset = 16;
        window.Width = 378 + 2 * inset;
        window.WindowStyle = WindowStyle.None;
        window.AllowsTransparency = true;
        window.Background = Brushes.Transparent;
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 7) };
        var top = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        var badge = Symbol(icon, 40, icon == "Warning" ? "Warning" : "AccentOnSurface");
        badge.CornerRadius = new CornerRadius(14);
        top.Children.Add(badge);
        var close = Ui.IconButton("Close", L.T("Close"), window.Close);
        close.Name = "CloseFocusDialog";
        close.Width = close.Height = close.MinHeight = 28;
        close.MinWidth = 0;
        close.Margin = new Thickness(0, -6, -6, 0);
        close.Background = Brushes.Transparent;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.VerticalAlignment = VerticalAlignment.Top;
        close.Content = Ui.Icon("Close", 14);
        top.Background = Brushes.Transparent;
        top.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed && !close.IsMouseOver)
                window.DragMove();
        };
        top.Children.Add(close);
        header.Children.Add(top);
        var heading = Ui.Text(title, 17, true);
        heading.TextAlignment = TextAlignment.Center;
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        heading.LineHeight = 23;
        heading.MaxHeight = 46;
        Ui.Tip(heading, title);
        header.Children.Add(heading);
        var actions = new Grid { Margin = new Thickness(0, 17, 0, 0) };
        foreach (var b in buttons)
        {
            int index = actions.ColumnDefinitions.Count;
            actions.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(b, index);
            Ui.SetGlyph(b, null);
            b.MinWidth = 0;
            b.MinHeight = 37;
            b.FontSize = 13;
            b.Margin = new Thickness(index == 0 ? 0 : 4, 0, index == buttons.Length - 1 ? 0 : 4, 0);
            b.Padding = new Thickness(6, 6, 6, 6);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            DesignTokens.SetButtonRadius(b, new CornerRadius(19));
            if (b.Content is string label)
            {
                var text = Ui.Text(label, 13, index == buttons.Length - 1);
                text.TextAlignment = TextAlignment.Center;
                text.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding("Foreground") { Source = b });
                b.Content = text;
            }
            if (index == buttons.Length - 1 && !SystemParameters.HighContrast)
            {
                // Blur a separate silhouette so the label and focus ring stay sharp.
                var halo = new Border
                {
                    Name = "PrimaryActionGlow", IsHitTestVisible = false,
                    Margin = b.Margin, CornerRadius = new CornerRadius(19),
                    Effect = new BlurEffect { Radius = 14 }, Opacity = .23
                };
                halo.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding(nameof(Button.Background)) { Source = b });
                halo.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding(nameof(Button.Visibility)) { Source = b });
                Grid.SetColumn(halo, index);
                actions.Children.Add(halo);
            }
            actions.Children.Add(b);
        }
        var card = UtilityWindowChrome.DialogCard(window, header, body, actions, 19);
        card.CornerRadius = new CornerRadius(28);
        card.Name = "FocusDialogCard";
        card.SetResourceReference(Border.BackgroundProperty, "Surface");
        card.SetResourceReference(Border.BorderBrushProperty, "Divider");
        var frame = new FocusFrame(card) { Margin = new Thickness(inset), UseLayoutRounding = true };
        if (!SystemParameters.HighContrast)
        {
            var shadow = new Border
            {
                CornerRadius = card.CornerRadius, IsHitTestVisible = false,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 13, ShadowDepth = 2, Direction = 270, Opacity = .42 }
            };
            // Only the blurred shadow should be black. Match the silhouette to
            // the card so antialiasing cannot leave a dark seam around the rim.
            shadow.SetResourceReference(Border.BackgroundProperty, "Surface");
            frame.Children.Add(shadow);
        }
        frame.Children.Add(card);
        return frame;
    }

    internal static TextBlock FocusDescription(string message)
    {
        var description = Ui.Text(message, 13.5, muted: true);
        description.LineHeight = 20;
        description.TextAlignment = TextAlignment.Center;
        description.Margin = new Thickness(12, 0, 12, 0);
        return description;
    }

    internal static DockPanel Header(Window window, string title, string icon, string closeLabel, string tone = "AccentOnSurface")
    {
        var header = UtilityWindowChrome.Header(window, title, window.Close, closeLabel, 18);
        var symbol = Symbol(icon, 34, tone);
        symbol.Margin = new Thickness(0, 0, 10, 0);
        symbol.IsHitTestVisible = false;
        DockPanel.SetDock(symbol, Dock.Left);
        header.Children.Insert(0, symbol);
        header.Margin = new Thickness(0, 0, 0, 12);
        return header;
    }

    internal static Border Symbol(string name, double size, string foreground)
    {
        var icon = Ui.Icon(name, Math.Round(size * .5));
        if (icon is Shape shape) shape.SetResourceReference(Shape.FillProperty, foreground);
        var badge = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(Math.Round(size * .29)),
            VerticalAlignment = VerticalAlignment.Center
        };
        if (foreground is "Warning" or "Danger" && !SystemParameters.HighContrast)
        {
            var tint = new Border { CornerRadius = badge.CornerRadius, Opacity = .13 };
            tint.SetResourceReference(Border.BackgroundProperty, foreground);
            badge.Child = new Grid { Children = { tint, icon } };
        }
        else
        {
            badge.Child = icon;
            badge.SetResourceReference(Border.BackgroundProperty, "Selected");
        }
        return badge;
    }

    internal static Border Panel(UIElement body, Thickness padding, string surface = "Card", string edge = "Divider")
    {
        var panel = new Border
        {
            Child = body, Padding = padding, CornerRadius = DesignTokens.PanelRadius,
            BorderThickness = new Thickness(1)
        };
        panel.SetResourceReference(Border.BackgroundProperty, surface);
        panel.SetResourceReference(Border.BorderBrushProperty, edge);
        return panel;
    }

    internal static WrapPanel Actions(params Button[] buttons)
    {
        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var button in buttons)
        {
            button.MinWidth = Math.Max(button.MinWidth, 88);
            button.Padding = new Thickness(13, 7, 13, 7);
            button.Margin = new Thickness(row.Children.Count == 0 ? 0 : 8, 4, 0, 0);
            DesignTokens.SetButtonRadius(button, new CornerRadius(10));
            row.Children.Add(button);
        }
        return row;
    }

    internal static Border Footer(UIElement actions)
    {
        var footer = new Border
        {
            Child = actions, Margin = new Thickness(0, 12, 0, 0),
            Padding = new Thickness(0, 10, 0, 0), BorderThickness = new Thickness(0, 1, 0, 0),
            SnapsToDevicePixels = true
        };
        TextOptions.SetTextFormattingMode(footer, TextFormattingMode.Ideal);
        footer.SetResourceReference(Border.BorderBrushProperty, "Divider");
        return footer;
    }
}
