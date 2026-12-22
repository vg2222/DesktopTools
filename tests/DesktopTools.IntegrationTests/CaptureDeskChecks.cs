using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.UI;

internal static class CaptureDeskChecks
{
    internal static async Task RunAsync(bool verifyNative = true)
    {
        using var controller = new AppController(true);
        Check(controller.UpdateSettings(s =>
        {
            s.Language = "en";
            s.Animations = false;
            s.Theme = "Dark";
            s.NewYearTheme = false; // Verify the exact colours of the standard palettes year-round.
            s.Transparency = true;
            s.FreezeRegionBeforeSelection = false;
            s.CaptureDeskPalette = "Original";
            s.ThemePreset = "Classic";
            s.UseCustomBackground = false;
            s.NavigationLayout = "Left sidebar";
            s.HomeFavorites = ["draw", "ocr", "notes"];
        }), "Could not set test preferences: " + controller.Status);
        DesktopTools.Localization.L.Use("en");
        controller.OpenMain();
        var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
        main.Width = 1120;
        main.Height = 680;
        main.UpdateLayout();
        try
        {
            Check(!MainWindow.DeskTabs.Any(tab => tab.Page is "Help" or "Profiles"),
                "A retired page is still available in the sidebar editor or setup");
            await CheckSidebarDragAsync(controller);
            await CheckNavigationKeyboardAsync(controller, main);
            Check(Thumbnails(main).Length == 0 && Walk(main).OfType<TextBlock>().Any(x => x.IsVisible && x.Text == "No screenshots yet"),
                "Empty history did not display its empty state");
            Save(Render(main), "capture-desk-empty.png");
            var liveCapture = ButtonOn(main, "nav-Capture tools");
            var savedDividers = controller.Settings.SidebarDividers;
            main.Navigate("SidebarEditor");
            main.UpdateLayout();
            Check(ReferenceEquals(liveCapture, ButtonOn(main, "nav-Capture tools")), "Editing replaced the live sidebar buttons");
            Click(ButtonOn(main, "sidebar-add-divider"));
            main.UpdateLayout();
            Check(controller.Settings.SidebarDividers.SequenceEqual(savedDividers.Append(controller.Settings.SidebarPages.Length)),
                "The new divider did not appear at the end of the sidebar");
            var divider = Walk(main).OfType<Button>().Last(b => b.Tag is string id && id.StartsWith("sidebar-item-Divider:"));
            AltArrow(divider, Key.Up);
            main.UpdateLayout();
            Check(controller.Settings.SidebarDividers.Last() == controller.Settings.SidebarPages.Length - 1,
                "The divider did not move above the last tool");
            Click(ButtonOn(main, ((string)divider.Tag).Replace("sidebar-item-", "sidebar-remove-")));
            main.UpdateLayout();
            Check(controller.Settings.SidebarDividers.SequenceEqual(savedDividers), "Removing a divider changed the other dividers");
            if (controller.Settings.SidebarPages.Contains("Tool:qr"))
            {
                Click(ButtonOn(main, "sidebar-remove-Tool:qr"));
                main.UpdateLayout();
            }
            Click(ButtonOn(main, "sidebar-add-Tool:qr"));
            main.UpdateLayout();
            Check(controller.Settings.SidebarPages.Contains("Tool:qr") && ButtonOn(main, "nav-Tool:qr").IsVisible,
                "Added tool was not persisted and displayed on the live rail while editing");
            Save(Render(main), "sidebar-editor.png");
            Click(ButtonOn(main, "sidebar-done"));
            main.UpdateLayout();
            Check(ButtonOn(main, "nav-Tool:qr").IsVisible, "Pinned tool is missing from the sidebar");
            main.Navigate("SidebarEditor");
            main.UpdateLayout();
            Click(ButtonOn(main, "sidebar-remove-Tool:qr"));
            main.UpdateLayout();
            Check(!controller.Settings.SidebarPages.Contains("Tool:qr"), "Removed tool was not persisted");
            Click(ButtonOn(main, "sidebar-done"));
            main.UpdateLayout();
            Click(ButtonOn(main, "edit-favorites"));
            main.UpdateLayout();
            Save(Render(main), "favorites-editor.png");
            var qrFavorite = Walk(main).OfType<CheckBox>().Single(box => Equals(box.Tag, "pin-favorite-qr"));
            var searchFavorites = Walk(main).OfType<TextBox>().Single(box => Equals(box.Tag, "favorites-search"));
            searchFavorites.Text = "QR";
            main.UpdateLayout();
            Check(qrFavorite.IsVisible && !Walk(main).OfType<Button>().Any(b => b.IsVisible && Equals(b.Tag, "favorite-row-draw")), "Favorites filter missed its target");
            Click(ButtonOn(main, "favorite-row-qr"));
            searchFavorites.Clear();
            Check(controller.Settings.HomeFavorites.Contains("qr"), "The dedicated favorites editor did not save its choice");
            var extra = Walk(main).OfType<CheckBox>().Where(box => box.Tag is string id && id.StartsWith("pin-favorite-") && box.IsChecked != true).Take(4).ToArray();
            foreach (var box in extra) box.IsChecked = true;
            main.UpdateLayout();
            Save(Render(main), "favorites-full.png");
            Check(controller.Settings.HomeFavorites.Length == 8 && qrFavorite.IsEnabled, "Full favorites lost removal actions");
            foreach (var box in extra) box.IsChecked = false;
            Click(ButtonOn(main, "nav-Home"));
            main.UpdateLayout();
            Check(ButtonOn(main, "launch-qr").IsVisible, "A new favorite is not directly available on Home");
            Click(ButtonOn(main, "desk-settings"));
            main.UpdateLayout();
            var layout = Walk(main).OfType<ComboBox>().Single(box => box.Items.Cast<object>().Any(value => Equals(value, "Top bar")));
            var rail = Walk(main).OfType<Border>().Single(border => Equals(border.Tag, "desk-navigation"));
            Check(DockPanel.GetDock(rail) == Dock.Left, "The default navigation moved from the left");
            layout.SelectedItem = "Top bar";
            Check(DockPanel.GetDock(rail) == Dock.Top && new SettingsStore(Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-settings")).Load().NavigationLayout == "Top bar",
                "Top navigation was not applied and persisted");
            Click(ButtonOn(main, "desk-notifications"));
            main.UpdateLayout();
            var preview = (ContextMenu)typeof(MainWindow).GetField("newsPreview", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(main)!;
            preview.UpdateLayout();
            Check(preview.IsOpen && preview.Items.OfType<MenuItem>().Any(), "The bell did not open a preview");
            Click(Walk(preview).OfType<Button>().Single(b => b.Name == "NewsViewAll" && b.IsVisible));
            Check(!preview.IsOpen, "View all left the bell menu open");
            main.UpdateLayout();
            Check(Walk(main).OfType<TextBlock>().Any(text => text.IsVisible && text.FontSize >= 24 && text.Text == "Notifications"),
                "Top navigation bell did not open Notifications");
            Click(ButtonOn(main, "nav-Home"));
            Save(Render(main), "capture-desk-top.png");
            Click(ButtonOn(main, "desk-settings"));
            main.UpdateLayout();
            Walk(main).OfType<ComboBox>().Single(box => box.Items.Cast<object>().Any(value => Equals(value, "Top bar"))).SelectedItem = "Left sidebar";
            Click(ButtonOn(main, "nav-Home"));
            main.UpdateLayout();
            Click(ButtonOn(main, "edit-favorites"));
            main.UpdateLayout();
            Walk(main).OfType<CheckBox>().Single(box => Equals(box.Tag, "pin-favorite-qr")).IsChecked = false;
            Check(!controller.Settings.HomeFavorites.Contains("qr"), "The dedicated favorites editor did not unpin its selection");
            main.Navigate("Shortcuts");
            var first = Render(main);
            main.Navigate("About");
            main.Width = 1080;
            var second = Render(main);
            main.Navigate("Home");
            main.Width = 1120;
            controller.CaptureHistory.Add(first);
            controller.CaptureHistory.Add(second);
            var thumbnails = CheckGallery(main, controller.CaptureHistory);
            CheckSelection(main, thumbnails[0], controller.CaptureHistory.Entries[0]);
            Click(thumbnails[1]);
            CheckSelection(main, thumbnails[1], controller.CaptureHistory.Entries[1]);

            Check(controller.UpdateSettings(s => s.Animations = true), "Could not enable motion for the integration check");
            thumbnails = CheckGallery(main, controller.CaptureHistory);
            Click(thumbnails[0]);
            Click(thumbnails[1]);
            await Task.Delay(Motion.HoverDuration + TimeSpan.FromMilliseconds(90));
            CheckSelection(main, thumbnails[1], controller.CaptureHistory.Entries[1]);
            Check(Motion.GetSelectionOpacity(thumbnails[0]) == 0 && Motion.GetSelectionOpacity(thumbnails[1]) == 1,
                "Rapid selection left the wrong gallery highlight");

            Check(controller.UpdateSettings(s => s.CaptureDeskPalette = "Cool Steel"), "Could not start an animated palette change");
            var animatingPalette = (SolidColorBrush)main.Resources["DeskShell"];
            Check(animatingPalette.HasAnimatedProperties == Motion.Enabled, "Palette transition did not follow Windows motion preferences");
            Check(controller.UpdateSettings(s => s.CaptureDeskPalette = "Warm Graphite"), "Could not retarget an active palette change");
            await Task.Delay(Motion.PaletteDuration + TimeSpan.FromMilliseconds(90));
            Check(((SolidColorBrush)main.Resources["DeskShell"]).Color.ToString() == "#FF171411", "Rapid palette change did not settle on the last theme");
            Check(controller.UpdateSettings(s => { s.Animations = false; s.CaptureDeskPalette = "Original"; }),
                "Could not restore the motion-free screenshot preferences");

            foreach (var (palette, expectedShell) in new[]
                { ("Original", "#FF141414"), ("Cool Steel", "#FF0B141E"), ("Warm Graphite", "#FF171411"), ("Obsidian", "#FF080809"),
                  ("Ocean", "#FF091C24"), ("Forest", "#FF112018"), ("Violet", "#FF1B1728") })
            {
                Click(ButtonOn(main, "desk-settings"));
                main.UpdateLayout();
                var choice = Walk(main).OfType<ComboBox>().Single(c => c.Items.Cast<object>().Any(value => Equals(value, "Cool Steel")));
                choice.SelectedItem = palette;
                Check(controller.Settings.CaptureDeskPalette == palette, "Palette selection did not update the controller");
                var brush = (SolidColorBrush)main.Resources["DeskShell"];
                Check(brush.Color.ToString() == expectedShell, $"{palette} failed to paint: {brush.Color}, frozen={brush.IsFrozen}, status={controller.Status}");
                var stored = new SettingsStore(Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-settings")).Load();
                Check(stored.CaptureDeskPalette == palette, "Palette did not survive reloading preferences");
                Check(stored.Theme == "Dark", "A Capture Desk palette overwrote the existing app theme");
                Click(ButtonOn(main, "nav-Home"));
                var cards = CheckGallery(main, controller.CaptureHistory);
                CheckSelection(main, cards[1], controller.CaptureHistory.Entries[1]);
                Save(Render(main), "capture-desk-" + palette.ToLowerInvariant().Replace(' ', '-') + ".png");
            }

            // Keep a real tool open while the application switches appearance and custom accent.
            var qr = new QrCodeWindow(_ => { });
            qr.Show();
            try
            {
                foreach (string mode in new[] { "Light", "Dark" })
                {
                    Check(controller.UpdateSettings(s => { s.Theme = mode; s.CaptureDeskPalette = "Forest"; }), "Could not switch appearance");
                    qr.UpdateLayout();
                    string expected = mode == "Light" ? "#FFEDF3E9" : "#FF112018";
                    var toolSurface = (Border)qr.Content;
                    Check(((SolidColorBrush)toolSurface.Background).Color.ToString() == expected, "Open utility kept its old background");
                    Check(((SolidColorBrush)main.Resources["DeskShell"]).Color.ToString() == expected, "Home and the utility disagree about appearance");
                }
                Check(controller.UpdateSettings(s => { s.ThemePreset = "Custom"; s.PrimaryColor = "#E8AC59"; }), "Could not customize the accent");
                var save = Walk(qr).OfType<Button>().Single(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Save PNG");
                Check(((SolidColorBrush)save.Background).Color.ToString() == "#FFE8AC59", "Utility ignored custom accent without a custom background");
                Check(((SolidColorBrush)main.Resources["DeskPrimary"]).Color == ((SolidColorBrush)save.Background).Color,
                    "Home and the utility disagree about the custom accent");
                Check(controller.UpdateSettings(s => s.PrimaryColor = "#112018"), "Could not match the accent to the surface");
                Check(((SolidColorBrush)save.Background).Color == ((SolidColorBrush)main.Resources["DeskShell"]).Color &&
                      ((SolidColorBrush)main.Resources["DeskFocus"]).Color != ((SolidColorBrush)save.Background).Color,
                    "The focus indicator disappeared when the custom accent matched the background");
                Check(controller.UpdateSettings(s => { s.CaptureDeskPalette = "Original"; s.ThemePreset = "Classic"; }), "Could not restore the preset");
            }
            finally { qr.Close(); }

            foreach (var (width, height) in new[] { (850, 540), (1280, 720), (1536, 864), (1920, 1080), (2560, 1440) })
            {
                main.Width = width;
                main.Height = height;
                main.UpdateLayout();
                foreach (var tag in new[] { "nav-Home", "nav-Capture tools", "nav-Record", "nav-Files", "nav-Edit favorites",
                    "nav-All tools", "launch-capture", "launch-record", "desk-open-library", "desk-settings" })
                {
                    var button = ButtonOn(main, tag);
                    var bounds = button.TransformToAncestor(main).TransformBounds(new Rect(button.RenderSize));
                    Check(button.ActualHeight >= 30 && bounds.Bottom <= main.ActualHeight + 1 && bounds.Right <= main.ActualWidth + 1, $"{tag} clipped at {width}×{height}");
                }
                foreach (var tag in new[] { "launch-ocr", "launch-draw", "launch-notes" })
                {
                    var button = ButtonOn(main, tag);
                    button.BringIntoView();
                    main.UpdateLayout();
                    var bounds = button.TransformToAncestor(main).TransformBounds(new Rect(button.RenderSize));
                    Check(button.ActualHeight >= 30 && bounds.Left >= -1 && bounds.Right <= main.ActualWidth + 1 && bounds.Bottom <= main.ActualHeight + 1,
                        $"{tag} could not be reached at {width}×{height}");
                }
            }

            // Rebuild once after the palette changes above, then exercise the warm path.
            main.Navigate("Home");
            main.UpdateLayout();
            var libraryLink = ButtonOn(main, "desk-open-library");
            Click(libraryLink);
            main.UpdateLayout();
            Check(LibraryEntries(main) == 2, "Library did not open the same capture history");
            Click(ButtonOn(main, "nav-Home"));
            main.UpdateLayout();
            Check(ReferenceEquals(libraryLink, ButtonOn(main, "desk-open-library")), "Home rebuilt during a warm round trip");
            Click(libraryLink);
            main.UpdateLayout();
            controller.CaptureHistory.Add(second);
            main.UpdateLayout();
            Check(LibraryEntries(main) == 3, "An open library did not refresh on capture");
            Click(ButtonOn(main, "nav-Home"));
            var selected = controller.CaptureHistory.Entries[2];
            CheckSelection(main, CheckGallery(main, controller.CaptureHistory)[2], selected);
            for (int i = 0; i < 5; i++) controller.CaptureHistory.Add(second);
            main.Width = 850;
            main.Height = 540;
            CheckGallery(main, controller.CaptureHistory);
            Click(ButtonOn(main, "desk-open-library"));
            main.UpdateLayout();
            Check(LibraryEntries(main) == 8, "Library lost captures beyond the three shown on Home");
            Click(Walk(main).OfType<Button>().Single(b => b.IsVisible && Equals(b.Content, "Clear recent screenshots")));
            Check(LibraryEntries(main) == 0 && controller.CaptureHistory.Entries.Count == 0, "Clear did not empty the open library");
            Click(ButtonOn(main, "nav-Home"));
            main.UpdateLayout();
            Check(Thumbnails(main).Length == 0 && Walk(main).OfType<TextBlock>().Any(x => x.IsVisible && x.Text == "No screenshots yet"),
                "Clearing history retained a capture on Home");
            if (verifyNative) await VerifyQuickToolsAsync(controller, main);
        }
        finally { main.Hide(); }
    }

    private static async Task CheckSidebarDragAsync(AppController controller)
    {
        const string qr = "Tool:qr";
        const string retired = "Retired page";
        var saved = controller.Settings.SidebarPages;
        var savedDividers = controller.Settings.SidebarDividers;
        var routes = MainWindow.DeskTabs.Skip(1).Select(tab => (tab.Page, tab.Label, tab.Icon)).ToArray();
        var initial = routes.Select(tab => tab.Page).Where(route => route != qr).ToList();
        initial.Insert(1, retired);
        Check(controller.UpdateSettings(s => { s.SidebarPages = initial.ToArray(); s.SidebarDividers = [0, 2]; }),
            "Could not seed the sidebar drag fixture");
        var editor = new SidebarEditor(controller, routes);
        var pinned = new ScrollViewer { Width = 260, Content = editor.Pinned, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var available = new ScrollViewer { Content = editor.Available };
        var body = new DockPanel();
        DockPanel.SetDock(pinned, Dock.Left);
        body.Children.Add(pinned);
        body.Children.Add(available);
        var window = new Window { Width = 580, Height = 330, ShowActivated = false, ShowInTaskbar = false, Content = body };
        window.Show();
        try
        {
            await System.Windows.Threading.Dispatcher.Yield();
            window.UpdateLayout();
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            void Begin(string id, DragCue cue)
            {
                typeof(SidebarEditor).GetField("moving", fields)!.SetValue(editor, id);
                typeof(SidebarEditor).GetField("cue", fields)!.SetValue(editor, cue);
            }
            Button Item(StackPanel panel, string id) => Walk(panel).OfType<Button>().Single(button => Equals(button.Tag, "sidebar-item-" + id));
            const string format = "DesktopTools.SidebarItem";
            var data = new DataObject(format, qr);

            var source = Item(editor.Available, qr);
            using (var cue = new DragCue(source))
            {
                Begin(qr, cue);
                Check(AdornerLayer.GetAdornerLayer(body).GetAdorners(body).Contains(cue), "Drag preview was not attached");
                var invalid = SendDrag(editor.Pinned, DragDrop.PreviewDragOverEvent, new DataObject(format, "Tool:notes"), new Point(15, 80));
                Check(!invalid.Handled, "A foreign drag payload reached the sidebar reorder handler");
                var recordRow = (DockPanel)Item(editor.Pinned, "Record").Parent;
                var insertion = recordRow.TranslatePoint(new Point(12, 4), editor.Pinned);
                var over = SendDrag(editor.Pinned, DragDrop.PreviewDragOverEvent, data, insertion);
                Check(over.Handled && over.Effects == DragDropEffects.Move, "Pinned list did not accept the drag");
                await System.Windows.Threading.Dispatcher.Yield();
                var drawing = VisualTreeHelper.GetDrawing(cue);
                Check(drawing is { Children.Count: 3 }, "The preview did not paint a slot marker and the dragged tool");

                Point edge = pinned.TranslatePoint(new Point(12, pinned.ActualHeight - 14), editor.Pinned);
                SendDrag(editor.Pinned, DragDrop.PreviewDragOverEvent, data, edge);
                var deadline = DateTime.UtcNow.AddSeconds(2);
                while (pinned.VerticalOffset == 0 && DateTime.UtcNow < deadline) await Task.Delay(30);
                Check(pinned.VerticalOffset > 0, "Hovering at the edge did not scroll the pinned list");
                SendDrag(editor.Pinned, DragDrop.PreviewDragLeaveEvent, data, edge);
                double offset = pinned.VerticalOffset;
                await Task.Delay(150);
                Check(pinned.VerticalOffset == offset && VisualTreeHelper.GetDrawing(cue) is null or { Children.Count: 0 },
                    "The drag continued scrolling or painting its cue after leaving");

                pinned.ScrollToTop();
                window.UpdateLayout();
                var drop = SendDrag(editor.Pinned, DragDrop.PreviewDropEvent, data, insertion);
                Check(drop.Handled && drop.Effects == DragDropEffects.Move &&
                    controller.Settings.SidebarPages.Take(4).SequenceEqual(new[] { "Capture tools", retired, qr, "Record" }),
                    "Dropping before a visible row miscounted a stored route without a visible row");
            }

            window.UpdateLayout();
            AltArrow(Item(editor.Pinned, qr), Key.Down);
            Check(controller.Settings.SidebarPages.Take(4).SequenceEqual(new[] { "Capture tools", retired, "Record", qr }),
                "Alt+Down did not move the pinned tool to the next visible row");
            window.UpdateLayout();
            AltArrow(Item(editor.Pinned, qr), Key.Up);
            Check(controller.Settings.SidebarPages.Take(4).SequenceEqual(new[] { "Capture tools", retired, qr, "Record" }),
                "Alt+Up did not restore the pinned tool to the previous visible row");
            window.UpdateLayout();
            using (var cue = new DragCue(Item(editor.Pinned, qr)))
            {
                Begin(qr, cue);
                var drop = SendDrag(editor.Available, DragDrop.PreviewDropEvent, data, new Point(12, 40));
                Check(drop.Handled && drop.Effects == DragDropEffects.Move &&
                    controller.Settings.SidebarPages.SequenceEqual(initial), "Dropping back into All tools did not unpin the tool");
            }
            window.UpdateLayout();
            using (var cue = new DragCue(Item(editor.Pinned, "Divider:0")))
            {
                Begin("Divider:0", cue);
                var files = (DockPanel)Item(editor.Pinned, "Files").Parent;
                var drop = SendDrag(editor.Pinned, DragDrop.PreviewDropEvent, new DataObject(format, "Divider:0"),
                    files.TranslatePoint(new Point(12, 4), editor.Pinned));
                Check(drop.Handled && drop.Effects == DragDropEffects.Move &&
                    controller.Settings.SidebarDividers.SequenceEqual(new[] { 2, 3 }),
                    "Dragging a divider across a hidden route did not place it before Files");
            }
            var reloaded = new SettingsStore(Path.Combine(Environment.CurrentDirectory, "artifacts", "smoke-settings")).Load();
            Check(reloaded.SidebarPages.SequenceEqual(initial) && reloaded.SidebarDividers.SequenceEqual(new[] { 2, 3 }),
                "Drag changes were lost after reloading settings");
        }
        finally
        {
            window.Close();
            Check(controller.UpdateSettings(s => { s.SidebarPages = saved; s.SidebarDividers = savedDividers; }),
                "Could not restore the sidebar fixture settings");
        }
    }

    private static async Task CheckNavigationKeyboardAsync(AppController controller, MainWindow main)
    {
        var pages = controller.Settings.SidebarPages.ToArray();
        var favorites = controller.Settings.HomeFavorites.ToArray();
        AltArrow(ButtonOn(main, "nav-Capture tools"), Key.Down, false);
        Check(controller.Settings.SidebarPages.SequenceEqual(pages), "Sidebar moved outside edit mode");
        AltArrow(ButtonOn(main, "launch-draw"), Key.Down);
        Check(controller.Settings.HomeFavorites.Take(2).SequenceEqual(new[] { "ocr", "draw" }),
            "Home favorites did not reorder with Alt+Down");
        main.UpdateLayout();
        AltArrow(ButtonOn(main, "launch-draw"), Key.Up);
        Check(controller.Settings.HomeFavorites.SequenceEqual(favorites), "Home favorites did not restore their order with Alt+Up");
        await System.Windows.Threading.Dispatcher.Yield();
    }

    private static DragEventArgs SendDrag(FrameworkElement target, RoutedEvent routedEvent, IDataObject data, Point point)
    {
        var constructor = typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var args = (DragEventArgs)constructor.Invoke([data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Move, target, point]);
        args.RoutedEvent = routedEvent;
        target.RaiseEvent(args);
        return args;
    }

    private static void AltArrow(Button target, Key key, bool reorder = true)
    {
        var keyboard = new SidebarTestKeyboard();
        var args = new KeyEventArgs(keyboard, PresentationSource.FromVisual(target), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(args, null);
        target.RaiseEvent(args);
        Check(args.Handled == reorder, "Unexpected navigation reorder handling");
    }

    private sealed class SidebarTestKeyboard() : KeyboardDevice(InputManager.Current)
    {
        protected override KeyStates GetKeyStatesFromSystem(Key key) => key == Key.LeftAlt ? KeyStates.Down : KeyStates.None;
    }

    private static async Task VerifyQuickToolsAsync(AppController controller, MainWindow main)
    {
        foreach (var (tag, textOnly) in new[] { ("launch-capture", false), ("launch-ocr", true) })
        {
            Click(ButtonOn(main, tag));
            await Task.Delay(45);
            var selection = Application.Current.Windows.OfType<SelectionWindow>().SingleOrDefault(window => window.IsVisible);
            Check(selection != null, $"{tag} did not open the native selection window");
            Check((bool)typeof(AppController).GetField("scanningText", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)! == textOnly,
                $"{tag} opened the wrong selection mode");
            selection!.Close();
            await Task.Delay(45);
            controller.OpenMain();
            main.UpdateLayout();
        }
        Click(ButtonOn(main, "launch-record"));
        await Task.Delay(45);
        var recorder = main.ActiveToolWorkspace as ScreenRecorderWindow;
        Check(recorder is { IsHosted: true, WorkspaceVisible: true, IsVisible: false }, "Recorder opened outside the workspace");
        main.Navigate("Home");
        controller.OpenScreenRecorder();
        Check(ReferenceEquals(recorder, main.ActiveToolWorkspace), "Recorder did not retain its workspace");
        recorder!.Close();
        controller.OpenMain();
        main.UpdateLayout();
        Click(ButtonOn(main, "launch-draw"));
        Check(controller.State == OverlayState.Draw, "Screen drawing shortcut did not start the drawing overlay");
        controller.ToggleDraw();
        controller.OpenMain();
        main.UpdateLayout();
        Click(ButtonOn(main, "launch-notes"));
        var notes = Application.Current.Windows.OfType<NotesWindow>().SingleOrDefault(window => window.IsHosted && window.WorkspaceVisible);
        Check(notes is { IsVisible: false } && ReferenceEquals(notes.WorkspaceOwner, main), "Notes shortcut did not open in the shared workspace");
        notes!.Close();
    }

    private static Button ButtonOn(MainWindow main, string tag) => Walk(main).OfType<Button>().Single(b => b.IsVisible && Equals(b.Tag, tag));
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    private static Button[] Thumbnails(MainWindow main) =>
        Walk(main).OfType<Button>().Where(button => button.IsVisible && Equals(button.Tag, "desk-thumbnail")).ToArray();
    private static int LibraryEntries(MainWindow main) =>
        Walk(main).OfType<Button>().Count(button => button.IsVisible && Equals(button.Tag, "capture-tile"));

    private static Button[] CheckGallery(MainWindow main, CaptureHistory history)
    {
        main.UpdateLayout();
        var cards = Thumbnails(main);
        Check(cards.Length == Math.Min(3, history.Entries.Count), "Home did not display up to three recent captures");
        for (int i = 0; i < cards.Length; i++)
        {
            var image = Walk(cards[i]).OfType<Image>().Single();
            Check(ReferenceEquals(image.Source, history.Entries[i].Thumbnail), "Home did not render gallery cards newest first");
            var bounds = cards[i].TransformToAncestor(main).TransformBounds(new Rect(cards[i].RenderSize));
            Check(cards[i].ActualWidth > 70 && bounds.Left >= -1 && bounds.Right <= main.ActualWidth + 1, "A gallery card was clipped horizontally");
        }
        return cards;
    }

    private static void CheckSelection(MainWindow main, Button card, CaptureHistoryEntry entry)
    {
        Check(Thumbnails(main).Single(candidate => AutomationProperties.GetItemStatus(candidate) == "Selected") == card,
            "The gallery did not mark the selected capture");
        var metadata = Walk(main).OfType<TextBlock>().Single(text => Equals(text.Tag, "desk-capture-metadata"));
        Check(metadata.Text == AutomationProperties.GetName(card) && metadata.Text.EndsWith($"{entry.PixelWidth} × {entry.PixelHeight}", StringComparison.Ordinal),
            "The selection bar did not show the selected original's metadata");
    }

    private static BitmapSource Render(MainWindow main)
    {
        main.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(main);
        bitmap.Freeze();
        return bitmap;
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        png.Save(output);
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
