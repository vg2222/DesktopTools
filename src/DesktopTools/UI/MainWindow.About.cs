using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Data;
using System.Windows.Media;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private static readonly Uri SupportPage = new("https://www.desktoptools.cc/support/");

    private Button CreateSupportButton(string label, ButtonKind kind = ButtonKind.Secondary)
    {
        var button = Ui.ActionButton("Heart", L.T(label), () => controller.OpenUpdateLink(SupportPage), kind);
        var content = (StackPanel)button.Content;
        var heart = (Shape)content.Children[0];
        heart.Width = heart.Height = kind == ButtonKind.Ghost ? 17 : 16;
        // Keep the heart in the danger accent so support stays recognisable; contrast themes use the text colour.
        if (SystemParameters.HighContrast) heart.SetBinding(Shape.FillProperty, new Binding(nameof(Button.Foreground)) { Source = button });
        else heart.SetResourceReference(Shape.FillProperty, "Danger");
        var text = (TextBlock)content.Children[1];
        text.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(Button.Foreground)) { Source = button });
        text.Margin = new Thickness(12, 0, 0, 0);
        if (kind == ButtonKind.Ghost)
        {
            // Use theme brushes for both glyph and label, including Windows contrast themes.
            button.ClearValue(BackgroundProperty);
            var style = new Style(typeof(Button), (Style)FindResource(typeof(Button)));
            style.Setters.Add(new Setter(BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("Muted")));
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(BackgroundProperty, new DynamicResourceExtension("Selected")));
            hover.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("Text")));
            style.Triggers.Add(hover);
            button.Style = style;
        }
        AutomationProperties.SetName(button, L.T("Support DesktopTools"));
        return button;
    }

    private void About()
    {
        var body = new StackPanel { MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Stretch };
        var brand = new StackPanel { Margin = new Thickness(0, 8, 0, 18) };
        brand.Children.Add(Ui.Text("DesktopTools", 30, true));
        var version = Ui.Text(typeof(MainWindow).Assembly.GetName().Version!.ToString(3), 13, true);
        version.Margin = new Thickness(0, 3, 0, 0);
        version.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        brand.Children.Add(version);
        var description = Ui.Text(L.T("An open-source toolkit for Windows."), 14, muted: true);
        description.Margin = new Thickness(0, 10, 0, 0);
        brand.Children.Add(description);
        var identity = new DockPanel();
        var icon = Ui.AppIcon(62);
        icon.Margin = new Thickness(0, 0, 20, 8);
        identity.Children.Add(icon);
        identity.Children.Add(brand);
        body.Children.Add(identity);
        var rows = new StackPanel();
        var license = Ui.ActionButton("File", "MIT", () => ShowLicense("License", "DesktopTools.License")); license.Tag = "about-license";
        rows.Children.Add(Ui.Row(L.T("License"), null, license));
        var components = Ui.ActionButton("File", L.T("Component licenses"), () => ShowLicense("Component licenses", "DesktopTools.ThirdPartyNotices")); components.Tag = "about-components";
        rows.Children.Add(Ui.Row(L.T("Components"), null, components));
        rows.Children.Add(Ui.Row(L.T("Source code"), null, Ui.ActionButton("File", "GitHub", () => controller.OpenUpdateLink(new Uri(DesktopTools.Updates.GitHubReleaseClient.RepositoryUrl)))));
        body.Children.Add(Ui.Card(rows));
        var support = CreateSupportButton("Support DesktopTools");
        support.Tag = "about-support";
        support.HorizontalAlignment = HorizontalAlignment.Left;
        support.Margin = new Thickness(0, 8, 0, 2);
        body.Children.Add(Ui.Group("Heart", L.T("Support DesktopTools"),
            L.T("Every feature is free. If DesktopTools helps you, you can support its development."), support));
        body.Children.Add(UpdateCard(preferences: false));
        page.Children.Add(body);
    }

    private void ShowLicense(string title, string resource)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
        if (stream == null) return;
        using var reader = new StreamReader(stream);
        var dialog = new Window { Title = L.T(title), Width = 760, Height = 580, MinWidth = 500, MinHeight = 360, Owner = this, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        dialog.WindowStyle = WindowStyle.None;
        System.Windows.Shell.WindowChrome.SetWindowChrome(dialog, new System.Windows.Shell.WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6) });
        var panel = new DockPanel { Margin = new Thickness(18) };
        var header = UtilityWindowChrome.Header(dialog, dialog.Title, dialog.Close, L.T("Close"), 18); DockPanel.SetDock(header, Dock.Top); panel.Children.Add(header);
        var close = Ui.Button(L.T("Close"), dialog.Close); close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 12, 0, 0); DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        panel.Children.Add(new TextBox { Text = reader.ReadToEnd(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Tag = "license-text" });
        dialog.SetResourceReference(BackgroundProperty, "Surface"); dialog.Content = panel; dialog.ShowDialog();
    }
}
