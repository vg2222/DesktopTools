using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Extras;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class EditorChromeChecks
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static Button Caption(Window window, string label) => Walk(window)
        .OfType<Button>().SingleOrDefault(button => button.IsVisible && AutomationProperties.GetName(button) == L.T(label))
        ?? throw new Exception(window.GetType().Name + " has no " + label + " caption control");

    private static void CheckEmbedded(MainWindow main, ToolWorkspaceWindow tool)
    {
        Check(tool.IsHosted && tool.WorkspaceVisible && ReferenceEquals(tool.WorkspaceOwner, main),
            tool.GetType().Name + " did not share the main window");
        Check(!tool.IsVisible && new WindowInteropHelper(tool).Handle == IntPtr.Zero,
            tool.GetType().Name + " created independent window chrome");
        Caption(main, "Close to system tray");
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Render(Window window, string name)
    {
        window.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth), (int)Math.Ceiling(window.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(name); encoder.Save(stream);
    }

    internal static Task RunAsync()
    {
        using var controller = new AppController(true);
        controller.UpdateSettings(settings =>
        {
            settings.Animations = false;
            settings.VideoEditorEnabled = true;
            settings.ImageToolsEnabled = true;
        });
        MainWindow? main = null;
        try
        {
            controller.OpenVideoEditor();
            var video = Application.Current.Windows.OfType<VideoEditorWindow>().Single();
            main = Application.Current.Windows.OfType<MainWindow>().Single(window => window.IsVisible);
            main.WindowState = WindowState.Normal;
            main.UpdateLayout();
            CheckEmbedded(main, video);
            Render(main, "editor-chrome-video.png");
            var maximize = Caption(main, "Maximize or restore");
            Click(maximize);
            Check(main.WindowState == WindowState.Maximized, "Shared caption did not maximize the video workspace");
            Click(maximize);
            Check(main.WindowState == WindowState.Normal, "Shared caption did not restore the video workspace");
            Click(maximize);
            Click(Caption(main, "Minimize"));
            Check(main.WindowState == WindowState.Minimized, "Shared minimize did not work in the video workspace");
            controller.OpenVideoEditor();
            Check(main.WindowState == WindowState.Maximized, "Reopening the video workspace lost the shell's maximized state");
            CheckEmbedded(main, video);

            controller.OpenImageTools();
            var image = Application.Current.Windows.OfType<ImageToolsWindow>().Single();
            CheckEmbedded(main, image);
            Check(main.WindowState == WindowState.Maximized, "Switching to Image Editor changed the main window state");
            Render(main, "editor-chrome-image.png");
            Click(Caption(main, "Maximize or restore"));
            Check(main.WindowState == WindowState.Normal, "Shared caption did not restore the image workspace");
            Click(Caption(main, "Minimize"));
            Check(main.WindowState == WindowState.Minimized, "Shared minimize did not work in the image workspace");
            controller.OpenImageTools();
            Check(main.WindowState == WindowState.Normal, "Reopening the image workspace changed its restored window state");
            Click(Caption(main, "Close to system tray"));
            Check(!main.IsVisible, "Closing from the image workspace did not hide the main window");
            controller.OpenImageTools();
            Check(main.IsVisible && ReferenceEquals(main.ActiveToolWorkspace, image), "Reopening after hiding lost the image workspace");

            var qr = new QrCodeWindow(_ => { });
            try
            {
                qr.Show();
                Click(Caption(qr, "Minimize"));
                Check(qr.WindowState == WindowState.Minimized, "Feature window minimize button did not work");
                NativeWindowService.ShowForeground(qr);
                Check(qr.WindowState == WindowState.Normal, "Feature window could not be restored from the app");
            }
            finally { qr.Close(); }

            Window[] additional =
            [
                new TextToolsWindow(controller),
                new NotesWindow(Array.Empty<FloatingNote>(), () => { }, _ => { }, _ => { }, () => true, false),
                new AudioControlsWindow(_ => { }),
                new FileShelfWindow(_ => { })
            ];
            foreach (var window in additional)
            {
                try
                {
                    Check(window.ShowInTaskbar, window.GetType().Name + " cannot be restored from the taskbar");
                    window.Show();
                    Caption(window, "Minimize");
                }
                finally
                {
                    if (window is FileShelfWindow shelf) shelf.Shutdown();
                    else window.Close();
                }
            }
        }
        finally
        {
            main?.Hide();
        }
        return Task.CompletedTask;
    }
}
