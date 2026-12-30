using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class LocalizationChecks
{
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static void Render(Window window, string name)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create("locale-" + name + ".png"); encoder.Save(stream);
    }
    public static async Task RunAsync()
    {
        try
        {
            foreach (var language in L.Languages)
            {
                using var controller = new AppController(true);
                L.Use(language); controller.OpenMain();
                var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
                foreach (var theme in new[] { "Light", "Dark" })
                {
                    controller.UpdateSettings(s => { s.Theme = theme; s.Animations = false; s.FreezeRegionBeforeSelection = true; });
                    main.Width = 800; main.Height = 560;
                    foreach (var page in new[] { "Home", "Draw", "Capture", "Utilities", "Present", "Shortcuts", "Settings", "About", "Click indicators", "Shortcut display", "Stopwatch", "Countdown", "Screen ruler", "Screen blackout" })
                    {
                        main.Navigate(page); await Task.Delay(20); main.UpdateLayout();
                        var text = Descendants(main).OfType<TextBlock>().Select(t => t.Text).ToArray();
                        if (text.Contains("Settings") && language != "en") throw new Exception("Untranslated navigation: " + language);
                        if (text.Any(t => t.Contains('\uFFFD'))) throw new Exception("Broken Unicode: " + language + "/" + page);
                        if (page == "Home")
                        {
                            var effects = Descendants(main).OfType<Button>().Single(b => b.Tag as string == "desktop-effects");
                            effects.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            await main.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded);
                            main.UpdateLayout();
                            if (!main.HasModal || !Descendants(main).OfType<TextBlock>().Any(t => t.Text == L.T("Play in the snow")))
                                throw new Exception("Desktop effects panel did not open: " + language);
                            const string brushHint = "Brush snow aside with the pointer or shake a window to knock it off.";
                            if ((language != "en" && L.T(brushHint) == brushHint) ||
                                !Descendants(main).OfType<TextBlock>().Any(t => t.Text == L.T(brushHint)))
                                throw new Exception("Missing pointer and window snow guidance: " + language);
                            var menu = Descendants(main).OfType<Border>().Single(x => x.Tag as string == "winter-menu");
                            var switches = Descendants(menu).OfType<CheckBox>().Where(c => c.IsVisible).ToArray();
                            var right = switches.Select(c => c.TranslatePoint(new Point(c.ActualWidth, 0), menu).X).ToArray();
                            if (right.Length < 4 || right.Max() - right.Min() > 1)
                                throw new Exception("Misaligned winter switches: " + language + "/" + theme);
                            Render(main, $"winter-{language}-{theme}");
                            // Only synthetic process names may appear in the saved previews.
                            var normal = menu.Child;
                            menu.Height = 552;
                            menu.Child = new SnowExceptionsView(["Game.exe", "Editor.exe"],
                                [new("Browser.exe", 1), new("Music.exe", 1), new("Notes.exe", 1), new("Player.exe", 1)], _ => true, () => { });
                            main.UpdateLayout();
                            var entry = Descendants(menu).OfType<TextBox>().Single(b => Equals(b.Tag, "snow-app-name"));
                            var hint = Descendants(menu).OfType<TextBlock>().Single(t => t.Text == L.T("Search or enter an .exe name"));
                            if (hint.ActualHeight > entry.ActualHeight || entry.ActualWidth < 140 ||
                                language != "en" && L.T("App exceptions") == "App exceptions")
                                throw new Exception($"App exceptions do not fit in {language}/{theme}");
                            Render(main, $"snow-apps-{language}-{theme}");
                            menu.Child = normal;
                            menu.Height = double.NaN;
                            main.UpdateLayout();
                            if (language == "en" && theme == "Light")
                            {
                                var weather = Descendants(main).OfType<CheckBox>().Single(c => c.Tag as string == "winter-snow");
                                try
                                {
                                    weather.IsChecked = true;
                                    await Task.Delay(150);
                                    var overlays = Application.Current.Windows.OfType<DesktopEffectsWindow>().ToArray();
                                    if (overlays.Length != MonitorService.GetAll().Count ||
                                        overlays.Any(w => !w.IsVisible || w.ShowActivated || w.ShowInTaskbar))
                                        throw new Exception("Unexpected desktop effects window state.");
                                    Render(overlays.Single(w => w.Display.Id == MonitorService.GetForWindow(main).Id), "snowfall");
                                    weather.IsChecked = false;
                                    if (Application.Current.Windows.OfType<DesktopEffectsWindow>().Any())
                                        throw new Exception("Snowfall window was not closed.");
                                }
                                finally { main.StopDesktopEffects(); }
                            }
                            Descendants(main).OfType<Button>().Single(b => b.Tag as string == "winter-close")
                                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            main.UpdateLayout();
                        }
                        if (page == "Capture")
                        {
                            if (!text.Contains(L.T("Smart region capture")) ||
                                !text.Contains(L.T("Frozen screen: windows only. Turn off Freeze screen before selecting for panels, images, and video.")))
                                throw new Exception("Frozen smart region guidance is missing: " + language);
                            var freeze = Descendants(main).OfType<CheckBox>().Single(c =>
                                System.Windows.Automation.AutomationProperties.GetName(c) == L.T("Freeze screen before selecting"));
                            freeze.IsChecked = false;
                            main.UpdateLayout();
                            if (!Descendants(main).OfType<TextBlock>().Any(t => t.Text == L.T("Point to a window or clear rectangular area, then click to capture. Drag to select your own region.")))
                                throw new Exception("Live smart region guidance did not refresh: " + language);
                            freeze = Descendants(main).OfType<CheckBox>().Single(c =>
                                System.Windows.Automation.AutomationProperties.GetName(c) == L.T("Freeze screen before selecting"));
                            freeze.IsChecked = true;
                            main.UpdateLayout();
                        }
                        if (page == "Settings")
                        {
                            var themes = Descendants(main).OfType<Button>().Where(b => b.Tag is string id && id.StartsWith("settings-theme-")).ToArray();
                            bool holiday = NewYear.InSeason(DateTime.Now) && !SystemParameters.HighContrast;
                            if (themes.Length != (holiday ? 4 : 3) || (holiday && !Equals(themes[0].Tag, "settings-theme-New Year theme")))
                                throw new Exception("Unexpected appearance choices: " + language);
                            themes[0].BringIntoView();
                            await Task.Delay(50);
                            Render(main, language + "-" + theme + "-Themes");
                            var styles = Descendants(main).OfType<ComboBox>().Single(c => Equals(c.Tag, "animation-style"));
                            if (!text.Contains(L.T("Animation style")) || !text.Contains(L.T("Test animations")) ||
                                !styles.Items.Cast<string>().SequenceEqual(AppSettings.AnimationStyles))
                                throw new Exception("Animation style selection or preview missing: " + language);
                            styles.BringIntoView(new Rect(0, 0, Math.Max(1, styles.ActualWidth), 320));
                            await Task.Delay(50);
                            Render(main, language + "-" + theme + "-Animations");
                        }
                        if (page == "About")
                        {
                            const string supportMessage = "Every feature is free. If DesktopTools helps you, you can support its development.";
                            if (!text.Contains(L.T(supportMessage)) || (language != "en" && L.T(supportMessage) == supportMessage))
                                throw new Exception("Untranslated support message: " + language);
                            var buttons = Descendants(main).OfType<Button>().ToArray();
                            foreach (var (tag, label) in new[] { ("about-support", "Support DesktopTools") })
                            {
                                var button = buttons.Single(b => b.Tag as string == tag);
                                if (button.Content is not StackPanel content ||
                                    content.Children.OfType<TextBlock>().Single().Text != L.T(label) ||
                                    (language != "en" && L.T(label) == label))
                                    throw new Exception("Untranslated support action: " + language + "/" + tag);
                            }
                        }
                        if (page is "Home" or "Settings" or "Utilities" or "Shortcuts" or "Capture" or "About") Render(main, language + "-" + theme + "-" + page);
                        if (page == "Capture")
                        {
                            var fileNames = Descendants(main).OfType<TextBlock>().FirstOrDefault(t => t.Text == L.T("File names"))
                                ?? throw new Exception("File names setting is missing: " + language);
                            fileNames.BringIntoView(new Rect(0, 0, Math.Max(1, fileNames.ActualWidth), 200)); await Task.Delay(20); main.UpdateLayout();
                            Render(main, language + "-" + theme + "-Capture-FileNames");
                        }
                    }
                    var combo = Ui.Choice(new[] { "Pen", "Arrow" }, "Pen", _ => { });
                    if (!Equals(combo.SelectedItem, "Pen")) throw new Exception("Translated stored choice");
                    var custom = Ui.Choice(new[] { "Settings" }, "Settings", _ => { }, false);
                    if (custom.ItemTemplate != null) throw new Exception("User-defined names translated");
                    var recorder = new ShortcutRecorderWindow("Ctrl+Alt+D", _ => true);
                    recorder.Show(); await Task.Delay(25); Render(recorder, language + "-" + theme + "-recorder"); recorder.Close();
                    var wheel = new QuickWheelWindow(QuickWheelActions.Defaults, _ => true, _ => { });
                    wheel.Show(); await Task.Delay(25); Render(wheel, language + "-" + theme + "-wheel"); wheel.Close();
                    foreach (var utility in new Window[] { new QrCodeWindow(_ => { }), new ImageToolsWindow(_ => { }), new TeleprompterWindow(new AppSettings { TeleprompterText = "Settings — Привет — Bonjour" }, _ => true), new AudioControlsWindow(_ => { }), new FileShelfWindow(_ => { }) })
                    {
                        utility.Show(); await Task.Delay(35); Render(utility, language + "-" + theme + "-" + utility.GetType().Name);
                        if (utility is FileShelfWindow shelf) shelf.Shutdown(); else utility.Close();
                    }
                    using (var notes = new FloatingNotesService(Path.Combine(Path.GetTempPath(), "DesktopTools-locale-notes-" + Guid.NewGuid()), _ => { }))
                    {
                        notes.Show();
                        var manager = (Window)typeof(FloatingNotesService).GetField("manager", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(notes)!;
                        Render(manager, language + "-" + theme + "-notes");
                    }
                    var blackout = new Window { Title = L.T("DesktopTools Blackout"), Tag = AppCapturePrivacy.PresentationSurface };
                    if (AppCapturePrivacy.IsControlWindow(blackout)) throw new Exception("Blackout privacy changed with language");
                    blackout.Close();
                    if (AppController.ClassifyNotification(L.T("Capture failed: ") + "native error") != NotificationKind.Error) throw new Exception("Error color lost");
                    if (AppController.ClassifyNotification(L.F($"{ "Ctrl+Alt+D" }: shortcut is unavailable. { "detail" } Your previous shortcuts are unchanged.")) != NotificationKind.Warning) throw new Exception("Warning color lost");
                }
                main.Hide();
            }
        }
        finally { L.Use("en"); }
    }
}
