using DesktopTools.Core;
using DesktopTools.Localization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesktopTools.UI;
internal sealed partial class MainWindow
{
    private static string SectionIcon(string title)
    {
        foreach (var (label, icon) in new[] {
            ("Appearance", "Color"), ("Theme", "Color"), ("Effects", "Spotlight"), ("Language", "Translate"),
            ("App behavior", "Behavior"), ("Preferences", "Options"), ("Notifications", "Notifications"),
            ("Screen sharing", "Shield"), ("Individual tool visibility", "Window"), ("Screen recorder", "Monitor"),
            ("Image Editor", "Image"), ("Video Editor", "Video"), ("Text tools", "Translate"),
            ("File shelf", "Folder"), ("Floating notes", "Notes"), ("Audio controls", "Audio"),
            ("Quick actions wheel", "Utilities"), ("Teleprompter", "Prompter"), ("Pin active window", "Pin"),
            ("QR Generator", "QR"), ("Screen eyedropper", "Eyedropper"), ("Screen blackout", "Shield"),
            ("Display", "Monitor"), ("Controls", "Interact"), ("Availability", "Check"), ("Defaults", "Options"),
            ("Drawing defaults", "Pen"),
            ("Drawing controls", "Pen"), ("Capture behavior", "Capture"), ("Latest screenshot", "Image"),
            ("Capture again", "Capture"), ("Recent screenshots", "Image"), ("Laser pointer", "Laser"),
            ("Cursor spotlight", "Spotlight"), ("Freeze frame", "Freeze"), ("Using the stopwatch", "Timer"),
            ("Optional models", "Star"), ("Translation packs", "Translate") })
            if (title.Equals(L.T(label), StringComparison.CurrentCultureIgnoreCase)) return icon;
        if (title.Contains(L.T("Shortcut"), StringComparison.CurrentCultureIgnoreCase)) return "Shortcuts";
        if (title.Contains(L.T("Theme"), StringComparison.CurrentCultureIgnoreCase)) return "Image";
        if (title.Contains(L.T("Screen sharing"), StringComparison.CurrentCultureIgnoreCase)) return "Shield";
        return "Settings";
    }
    private void PageBanner(string title, string description, string icon)
    {
        var panel = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        panel.ColumnDefinitions.Add(new ColumnDefinition()); panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
        copy.Children.Add(Ui.Text(L.T(title), 24, true)); var detail = Ui.Text(L.T(description), 13, muted: true); detail.Margin = new Thickness(0, 5, 0, 0); copy.Children.Add(detail); panel.Children.Add(copy);
        var art = title == "Notifications" ? NewsCheckAction() :
            DashboardGroups.Contains(title) ? DashboardArt(NavigationIcon(title), 46) : ToolArtwork(title, icon, 46);
        art.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(art, 1); panel.Children.Add(art); page.Children.Add(panel);
    }
    private static FrameworkElement ToolArtwork(string id, string icon, double size = 56, bool plain = false)
    {
        // Standalone tool symbols, intentionally different from Home's small category scenes.
        icon = id switch
        {
            "record" => "Monitor", "Diagnostics" => "Check", "ocr" => "ScanText", "translate" => "Translate", "prompter" => "Prompter", "freeze" => "Freeze",
            "aid-Click indicators" => "Click", "aid-Shortcut display" => "Shortcuts", "aid-Stopwatch" => "Timer",
            "aid-Countdown" => "Timer", "aid-Screen ruler" => "Ruler", "aid-Screen blackout" => "Shield", _ => icon
        };
        if (plain)
        {
            var symbol = Ui.Icon(icon, 30);
            symbol.HorizontalAlignment = HorizontalAlignment.Center;
            symbol.VerticalAlignment = VerticalAlignment.Center;
            return new Grid { Width = size + 8, Height = size + 8, IsHitTestVisible = false, Tag = "tool-artwork", Children = { symbol } };
        }
        var layout = new Grid { Width = size + 8, Height = size + 8, IsHitTestVisible = false, Tag = "tool-artwork" };
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * .31) };
        tile.SetResourceReference(Border.BackgroundProperty, "Selected");
        var glyph = Ui.Icon(icon, size * .45); glyph.HorizontalAlignment = HorizontalAlignment.Center; glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "AccentOnSurface");
        tile.Child = glyph; layout.Children.Add(tile);
        return layout;
    }
    private FrameworkElement CaptureDeskPaletteCards()
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 6, 0, 2) };
        foreach (var paletteName in AppSettings.CaptureDeskPalettes.Append("Custom"))
        {
            var settings = controller.Settings;
            bool selected = (settings.ThemePreset == "Custom" ? "Custom" : settings.CaptureDeskPalette) == paletteName;
            var theme = paletteName == "Custom"
                ? WorkspaceTheme.Resolve(settings, controller.Dark)
                : WorkspaceTheme.Preset(paletteName, controller.Dark);
            var surface = new SolidColorBrush(theme.Surface);
            var panelBrush = new SolidColorBrush(WorkspaceTheme.Mix(theme.Surface, Colors.White, controller.Dark ? .10 : .85));
            var accentBrush = new SolidColorBrush(theme.Accent);

            var content = new StackPanel();
            var preview = new Border { Height = 56, CornerRadius = new CornerRadius(7), Background = surface, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(7) };
            preview.SetResourceReference(Border.BorderBrushProperty, "Stroke");
            var inner = new Grid();
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            inner.Children.Add(new Border { Background = panelBrush, CornerRadius = new CornerRadius(4) });
            var right = new StackPanel();
            right.Children.Add(new Border { Height = 12, Background = accentBrush, CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 0, 5) });
            right.Children.Add(new Border { Height = 23, Background = panelBrush, CornerRadius = new CornerRadius(3) });
            Grid.SetColumn(right, 2);
            inner.Children.Add(right);
            preview.Child = inner;
            content.Children.Add(preview);

            var labelRow = new DockPanel();
            if (selected)
            {
                var check = Ui.Icon("Check", 13);
                check.SetResourceReference(Shape.FillProperty, "AccentOnSurface");
                DockPanel.SetDock(check, Dock.Right);
                labelRow.Children.Add(check);
            }
            labelRow.Children.Add(Ui.Text(L.T(paletteName), 12.5, true));
            content.Children.Add(labelRow);

            var button = Ui.Button(L.T(paletteName), () => SelectWorkspacePalette(paletteName));
            System.Windows.Automation.AutomationProperties.SetItemStatus(button, selected ? L.T("Selected") : "");
            button.Content = content;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(10);
            button.Margin = new Thickness(0, 0, 8, 6);
            DesignTokens.SetButtonRadius(button, new CornerRadius(10));
            if (selected)
            {
                button.SetResourceReference(BackgroundProperty, "Selected");
                button.SetResourceReference(BorderBrushProperty, "AccentOnSurface");
            }
            grid.Children.Add(button);
        }
        grid.SizeChanged += (_, _) =>
        {
            int cols = grid.ActualWidth < 680 ? 2 : 4;
            if (grid.Columns != cols) grid.Columns = cols;
        };
        return grid;
    }

}
