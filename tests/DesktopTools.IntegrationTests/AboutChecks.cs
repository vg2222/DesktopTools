using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopTools;
using DesktopTools.UI;
using DesktopTools.Localization;

internal static class AboutChecks
{
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    { yield return root; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child; }
    private static Button FindButton(Window window, string tag) => Walk(window).OfType<Button>().Single(b => b.Tag as string == tag);
    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        controller.UpdateSettings(s => s.Animations = false);
        controller.OpenMain();
        var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        L.Use("en");
        main.Width = 860;
        main.Height = 560;
        main.Navigate("About");
        main.UpdateLayout();
        var supportUri = new Uri("https://www.desktoptools.cc/support/");
        var openedLinks = new List<Uri>();
        controller.UpdateLinkLauncher = openedLinks.Add;
        var support = FindButton(main, "about-support");
        if (!support.IsVisible || !support.Focusable || support.ActualHeight < 30)
            throw new Exception("Support action is unavailable at minimum window size");
        support.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var menu = FindButton(main, "desk-menu");
        menu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var supportItem = menu.ContextMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Tag, "desk-menu-support"));
        supportItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.ContextMenu.IsOpen = false;
        if (!openedLinks.SequenceEqual(new[] { supportUri, supportUri }))
            throw new Exception("Both support actions must open the official support page");
        foreach (var language in L.Languages)
        foreach (var theme in new[] { "Light", "Dark" })
        {
            L.Use(language); controller.UpdateSettings(s => s.Theme = theme); main.Width = 1120; main.Height = 800;
            main.Navigate("About"); await Task.Delay(35); main.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32); bmp.Render(main);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using (var file = File.Create($"about-{language}-{theme}.png")) png.Save(file);
        }
        L.Use("en");
        main.Width = 860; main.Height = 560;
        main.Navigate("About"); main.UpdateLayout(); bool openedLicense = false;
        var licenseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        licenseTimer.Tick += (_, _) =>
        {
            var window = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Owner == main && Walk(w).OfType<TextBox>().Any(t => t.Tag as string == "license-text"));
            if (window == null) return;
            licenseTimer.Stop(); var text = Walk(window).OfType<TextBox>().Single(t => t.Tag as string == "license-text"); openedLicense = text.IsReadOnly && text.Text.Contains("Inter 4.1"); window.Close();
        };
        licenseTimer.Start(); try { FindButton(main, "about-components").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } finally { licenseTimer.Stop(); }
        if (!openedLicense) throw new Exception("Component notices could not be opened from About");
        foreach (string resource in new[] { "DesktopTools.License", "DesktopTools.ThirdPartyNotices" })
        { using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream(resource); if (stream == null || stream.Length < 100) throw new Exception("Bundled license missing"); }
        main.Hide();
    }
}
