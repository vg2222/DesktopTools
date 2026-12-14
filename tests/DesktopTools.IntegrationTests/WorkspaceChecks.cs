using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.UI;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;

internal static class WorkspaceChecks
{
    private static readonly (string Key, string Launch, Type ToolType)[] Tools =
    [
        ("QR", "qr", typeof(QrCodeWindow)), ("Images", "images", typeof(ImageToolsWindow)),
        ("Video", "video", typeof(VideoEditorWindow)), ("Text", "translate", typeof(TextToolsWindow)),
        ("Notes", "notes", typeof(NotesWindow)), ("Files", "files", typeof(FileShelfWindow)),
        ("Audio", "audio", typeof(AudioControlsWindow)), ("StepGuide", "guide", typeof(StepGuideWindow))
    ];

    internal static async Task RunAsync(string repository)
    {
        string previous = Environment.CurrentDirectory;
        string fixtures = Path.Combine(previous, "workspace-" + Guid.NewGuid().ToString("N"));
        string samples = Path.Combine(repository, "artifacts", "local-ui-review", "home-preview-assets");
        string previews = Path.Combine(repository, "artifacts", "native-ui-review", "2.0.0");
        Directory.CreateDirectory(fixtures);
        Directory.CreateDirectory(previews);
        Environment.CurrentDirectory = fixtures;
        using var controller = new AppController(true);
        MainWindow? main = null;
        try
        {
            L.Use("en");
            Check(controller.UpdateSettings(s =>
            {
                s.Language = "en";
                s.Theme = "Dark";
                s.CaptureDeskPalette = "Original";
                s.Animations = false;
                s.NavigationLayout = "Left sidebar";
                s.SaveDirectory = Directory.CreateDirectory(Path.Combine(fixtures, "Screenshots")).FullName;
                s.SharingWelcomeSeen = true;
            }), "Could not set disposable workspace preferences");
            controller.OpenMain();
            main = Application.Current.Windows.OfType<MainWindow>().Single(window => window.IsVisible);
            main.Width = 1440;
            main.Height = 900;
            main.UpdateLayout();

            var historyFiles = new[] { "meeting-notes.png", "editor-toolbar.png", "release-checklist.png" };
            foreach (var (name, index) in historyFiles.Select((name, i) => (name, i)))
                controller.CaptureHistory.Add(ReadSample(samples, name, index));
            for (int i = 0; i < 10; i++)
                SaveBitmap(controller.CaptureHistory.Entries[i % 3].Thumbnail, Path.Combine(controller.Settings.SaveDirectory, $"Screenshot {i + 1:00}.png"));
            Check(Walk(main).OfType<Button>().Count(button => Equals(button.Tag, "desk-thumbnail") && button.IsVisible) == 3,
                "Home did not show the three disposable captures");
            Check(DockPanel.GetDock(Navigation(main)) == Dock.Left, "Home did not default to the sidebar");
            Save(main, previews, "home-sidebar");
            foreach (var destination in new[] { "Screenshot library", "Shortcuts", "Settings", "Notifications", "Feature:capture", "All tools" })
            {
                main.Navigate(destination);
                Save(main, previews, destination.Replace(':', '-').Replace(' ', '-').ToLowerInvariant());
            }
            main.Navigate("Home");
            var search = Field<TextBox>(main, "dashboardSearch");
            search.Text = "screenshot";
            main.UpdateLayout();
            Check(Walk(main).OfType<Button>().Count(b => b.IsVisible && Equals(b.Tag, "capture-tile")) == 3,
                "Search did not show all matching previews");
            Save(main, previews, "search");
            search.Clear();
            SetNavigation(main, "Top bar");
            Check(DockPanel.GetDock(Navigation(main)) == Dock.Top, "Home did not switch to the top bar");
            Check(new SettingsStore(Path.Combine(fixtures, "artifacts", "smoke-settings")).Load().NavigationLayout == "Top bar",
                "Home did not persist top navigation");
            Save(main, previews, "home-top");
            SetNavigation(main, "Left sidebar");
            Check(DockPanel.GetDock(Navigation(main)) == Dock.Left, "Home did not restore the sidebar");

            var workspaces = new Dictionary<string, (Grid Page, ToolWorkspaceWindow Tool)>();
            foreach (var (key, launch, type) in Tools)
                workspaces.Add(key, Open(main, key, launch, type));

            const string sampleUrl = "https://example.com/desktoptools";
            var (qrPage, qr) = Open(main, "QR", "qr", typeof(QrCodeWindow));
            Field<TextBox>(qr, "input").Text = sampleUrl;
            var qrPreview = Field<Image>(qr, "preview");
            await WaitFor(() => qrPreview.Source is BitmapSource && qrPreview.IsVisible, "Hosted QR did not generate a preview");
            Check(Walk(qrPage).Contains(qrPreview), "The generated code is missing from the workspace visual tree");
            Save(main, previews, "qr-generator");
            Click(main, "nav-Home");
            Click(main, "recent-Workspace:QR");
            Check(ReferenceEquals(main.ActiveToolWorkspace, qr) && Field<TextBox>(qr, "input").Text == sampleUrl,
                "Recent tools did not resume the retained workspace");

            var (_, imageWindow) = Open(main, "Images", "images", typeof(ImageToolsWindow));
            var image = (ImageToolsWindow)imageWindow;
            string imagePath = Path.Combine(samples, "foggy-inlet.jpg");
            if (!File.Exists(imagePath))
            {
                imagePath = Path.Combine(fixtures, "sample.png");
                SaveBitmap(ReadSample(samples, "foggy-inlet.jpg", 1), imagePath);
            }
            image.LoadImage(imagePath, ReadBitmap(imagePath));
            Save(main, previews, "image-editor");

            var (_, videoWindow) = Open(main, "Video", "video", typeof(VideoEditorWindow));
            var video = (VideoEditorWindow)videoWindow;
            string videoPath = await CreateVideoAsync(fixtures, historyFiles.Reverse().Select(name => Path.Combine(samples, name)));
            await video.LoadAsync(videoPath);
            await Field<Task>(video, "thumbnailTask").WaitAsync(TimeSpan.FromSeconds(15));
            await WaitFor(() => Field<bool>(video, "mediaOpened"), "Hosted Video Editor did not open the fixture");
            Save(main, previews, "video-editor");
            Click(main, "recent-Workspace:QR");
            Check(Walk(Field<StackPanel>(main, "railFooter")).OfType<Button>().First().Tag as string == "recent-Workspace:QR",
                "Reopening an existing tool did not move it to the front of Recent tools");
            foreach (var key in new[] { "Images", "QR", "Video" })
            {
                Click(main, "switch-" + key);
                Check(CheckDocked(main, key, workspaces[key].Tool.GetType()) == workspaces[key],
                    $"The workspace switcher did not return to the existing {key} workspace");
            }

            const string textValue = "Notes for a disposable workspace check.";
            var (_, text) = Open(main, "Text", "translate", typeof(TextToolsWindow));
            ((TextToolsWindow)text).SetSource(textValue);
            var (_, notes) = Open(main, "Notes", "notes", typeof(NotesWindow));
            Field<TextBox>(notes, "search").Text = "meeting";
            var (_, shelf) = Open(main, "Files", "files", typeof(FileShelfWindow));
            ((FileShelfWindow)shelf).AddPaths([imagePath]);
            var (_, guide) = Open(main, "StepGuide", "guide", typeof(StepGuideWindow));
            Field<TextBox>(guide, "titleInput").Text = "Release checklist";
            await ((StepGuideWindow)guide).FolderReady;
            for (int i = 0; i < 9; i++)
                ((StepGuideWindow)guide).ImportDrop(new MediaDropItems([], controller.CaptureHistory.Entries[i % 3].Thumbnail));
            main.Width = main.MinWidth; main.Height = main.MinHeight;
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            main.UpdateLayout();
            var stepPane = Field<ScrollViewer>(guide, "stepsScroll");
            var picker = Field<ScrollViewer>(guide, "galleryScroll");
            Check(stepPane.ScrollableHeight > 0 && stepPane.ScrollableWidth == 0 && stepPane.ViewportHeight >= 80 &&
                picker.ViewportHeight >= 60 && picker.ScrollableHeight > 0,
                $"Embedded guide lost scrolling at minimum size ({stepPane.ViewportWidth} x {stepPane.ViewportHeight}, picker {picker.ViewportHeight})");
            Save(main, previews, "guide-compact");
            main.Width = 1440; main.Height = 900;
            main.UpdateLayout();
            stepPane.ScrollToTop();
            foreach (var pick in Walk(picker).OfType<Button>().Where(b => AutomationProperties.GetName(b)
                .StartsWith("Select screenshot · ", StringComparison.Ordinal)).Take(2).ToArray())
                pick.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Save(main, previews, "guide-expanded");

            foreach (var (key, launch, type) in Tools)
            {
                var previousWorkspace = workspaces[key];
                var current = Open(main, key, launch, type);
                Check(current == previousWorkspace, $"{key} replaced its workspace after switching tools");
            }
            Check(Field<TextBox>(qr, "input").Text == sampleUrl && qrPreview.Source is BitmapSource, "QR lost its input or preview");
            Check(Field<BitmapSource>(image, "bitmap") != null, "Image Editor lost its loaded image");
            Check(Field<VideoInfo>(video, "source").Path == videoPath, "Video Editor lost its loaded clip");
            Check(Field<TextBox>(text, "source").Text == textValue, "Text Tools lost its source text");
            Check(Field<TextBox>(notes, "search").Text == "meeting", "Notes lost its filter");
            Check(((FileShelfWindow)shelf).Paths.SequenceEqual([imagePath]), "File Shelf lost its entry");
            Check(Field<TextBox>(guide, "titleInput").Text == "Release checklist", "Step Guide lost its draft");
            await CheckShelfDocking(main, workspaces["Files"].Page, (FileShelfWindow)shelf, imagePath);
            CheckRecentEditor(main, controller.CaptureHistory);
        }
        finally
        {
            main?.Hide();
            Environment.CurrentDirectory = previous;
        }
    }

    private static (Grid Page, ToolWorkspaceWindow Tool) Open(MainWindow main, string key, string launch, Type toolType)
    {
        Click(main, "nav-All tools");
        Click(main, "launch-" + launch);
        return CheckDocked(main, key, toolType);
    }

    private static (Grid Page, ToolWorkspaceWindow Tool) CheckDocked(MainWindow main, string key, Type toolType, bool hasFloated = false)
    {
        var page = Walk(main).OfType<Grid>().SingleOrDefault(grid => Equals(grid.Tag, "workspace-" + key) && grid.IsVisible);
        Check(page is { Children.Count: > 1 }, $"{key} did not open its content in Home's window");
        Check(PresentationSource.FromVisual(page!) == PresentationSource.FromVisual(main), $"{key} has a different presentation source");
        var tool = Application.Current.Windows.OfType<ToolWorkspaceWindow>().Single(window => window.GetType() == toolType);
        Check(tool.IsHosted && tool.WorkspaceVisible && ReferenceEquals(tool.WorkspaceOwner, main),
            $"{key} is missing its active workspace owner");
        Check(!tool.IsVisible && (hasFloated || new WindowInteropHelper(tool).Handle == IntPtr.Zero),
            $"{key} created its own native window while docked");
        Check(Walk(main).OfType<Grid>().Count(grid => grid.IsVisible && grid.Tag is string tag &&
            tag.StartsWith("workspace-", StringComparison.Ordinal)) == 1, $"{key} left another workspace visible");
        return (page!, tool);
    }

    private static async Task CheckShelfDocking(MainWindow main, Grid page, FileShelfWindow shelf, string path)
    {
        Click(main, "nav-Files");
        await UseShelfOption(main, "Open as floating shelf");
        Check(shelf.IsVisible && !shelf.IsHosted && new WindowInteropHelper(shelf).Handle != IntPtr.Zero,
            "Undocking File Shelf did not open its floating native window");
        Check(!page.IsVisible && shelf.Paths.SequenceEqual([path]), "Undocking File Shelf lost its contents or left the old workspace visible");
        await UseShelfOption(shelf, "Dock in DesktopTools");
        var redocked = CheckDocked(main, "Files", typeof(FileShelfWindow), hasFloated: true);
        Check(redocked == (page, shelf) && shelf.Paths.SequenceEqual([path]), "Redocking File Shelf lost its workspace or its contents");
    }

    private static async Task UseShelfOption(Window owner, string option)
    {
        var button = Walk(owner).OfType<Button>().Single(item =>
            item.IsVisible && AutomationProperties.GetName(item) == "File shelf options");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var menu = button.ContextMenu;
        MenuItem? command = null;
        await WaitFor(() =>
        {
            command = menu.Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, option));
            return menu.IsOpen && command != null;
        }, $"File Shelf did not offer '{option}'");
        command!.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.IsOpen = false;
        owner.UpdateLayout();
    }

    private static void CheckRecentEditor(MainWindow main, CaptureHistory history)
    {
        var bitmap = new WriteableBitmap(640, 360, 96, 96, PixelFormats.Bgra32, null);
        bitmap.Freeze();
        history.Add(bitmap);
        var fixture = history.Entries[0];
        fixture.Compress();
        Check(!ReferenceEquals(fixture.Image, fixture.Image), "Manual editor fixture was not PNG-compressed");
        Click(main, "nav-Home");
        var edit = Walk(main).OfType<Button>().Single(button => button.IsVisible && AutomationProperties.GetName(button) == "Edit");
        edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        main.UpdateLayout();
        var (page, tool) = CheckDocked(main, "Screenshot", typeof(ScreenshotEditorWindow));
        var view = ((ScreenshotEditorWindow)tool).View;
        Check(view.ToolCard.IsVisible && view.Backdrop.IsVisible && Walk(page).Contains(view),
            "The manual screenshot editor did not show its image canvas and annotation tools");
        Click(main, "nav-Home");
        edit = Walk(main).OfType<Button>().Single(button => button.IsVisible && AutomationProperties.GetName(button) == "Edit");
        edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        main.UpdateLayout();
        Check(CheckDocked(main, "Screenshot", typeof(ScreenshotEditorWindow)) == (page, tool),
            "Reopening the same recent capture replaced its editor after switching back to Home");
        Click(main, "nav-Home");
        var thumbnails = Walk(main).OfType<Button>().Where(button => button.IsVisible && Equals(button.Tag, "desk-thumbnail")).ToArray();
        thumbnails[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        edit = Walk(main).OfType<Button>().Single(button => button.IsVisible && AutomationProperties.GetName(button) == "Edit");
        edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        main.UpdateLayout();
        Check(CheckDocked(main, "Screenshot", typeof(ScreenshotEditorWindow)).Tool != tool,
            "The screenshot editor kept the first document when asked to open a different capture");
    }

    private static Border Navigation(MainWindow main) =>
        Walk(main).OfType<Border>().Single(border => Equals(border.Tag, "desk-navigation"));

    private static void SetNavigation(MainWindow main, string selection)
    {
        Click(main, "desk-settings");
        Walk(main).OfType<ComboBox>().Single(box => box.IsVisible && box.Items.Contains("Top bar")).SelectedItem = selection;
        Click(main, "nav-Home");
    }

    private static void Click(MainWindow main, string tag)
    {
        var button = Walk(main).OfType<Button>().SingleOrDefault(item => item.IsVisible && Equals(item.Tag, tag));
        Check(button is { IsEnabled: true }, $"Could not find enabled workspace action {tag}");
        button!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        main.UpdateLayout();
    }

    private static async Task<string> CreateVideoAsync(string fixtures, IEnumerable<string> samples)
    {
        var images = samples.Where(File.Exists).ToArray();
        if (images.Length == 0) return await VideoEditingChecks.FixtureAsync(fixtures, 640, 360);
        var file = await (await StorageFolder.GetFolderFromPathAsync(fixtures)).CreateFileAsync("Release walkthrough.mp4");
        var composition = new MediaComposition();
        foreach (string image in images)
            composition.Clips.Add(await MediaClip.CreateFromImageFileAsync(await StorageFile.GetFileFromPathAsync(image), TimeSpan.FromSeconds(3)));
        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        profile.Audio = null;
        var result = await composition.RenderToFileAsync(file, MediaTrimmingPreference.Precise, profile);
        composition.Clips.Clear();
        Check(result == TranscodeFailureReason.None, $"Sample video creation failed: {result}");
        return file.Path;
    }

    private static BitmapSource ReadSample(string directory, string name, int sample)
    {
        string path = Path.Combine(directory, name);
        if (File.Exists(path)) return ReadBitmap(path);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(Brushes.Gainsboro, null, new Rect(0, 0, 640, 360));
            Brush tone = new[] { Brushes.DarkSlateBlue, Brushes.DarkSlateGray, Brushes.DarkCyan }[sample];
            context.DrawRoundedRectangle(tone, null, new Rect(32, 30, 576, 70), 8, 8);
            for (int row = 0; row < 4; row++)
                context.DrawRoundedRectangle(Brushes.White, null, new Rect(32, 120 + 53 * row, 576, 43), 6, 6);
        }
        var bitmap = new RenderTargetBitmap(640, 360, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        bitmap.Freeze();
        return bitmap;
    }

    private static BitmapSource ReadBitmap(string path)
    {
        using var input = File.OpenRead(path);
        return BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    private static void Save(MainWindow main, string directory, string name)
    {
        main.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(main);
        SaveBitmap(bitmap, Path.Combine(directory, name + ".png"));
    }

    private static void SaveBitmap(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(path);
        encoder.Save(output);
    }

    private static async Task WaitFor(Func<bool> ready, string error)
    {
        for (int i = 0; i < 80 && !ready(); i++) await Task.Delay(50);
        Check(ready(), error);
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
