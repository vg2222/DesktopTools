using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class RecorderTrayLayoutChecks
{
    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        var recorder = new ScreenRecorderWindow(controller);
        TestDisplayPlacement.OnSecondary(recorder);
        try
        {
            recorder.Show(); await Task.Delay(130); recorder.UpdateLayout();
            T Field<T>(string name) => (T)typeof(ScreenRecorderWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(recorder)!;
            var quality = Field<ComboBox>("qualityChoice");
            var fps = Field<ComboBox>("fpsChoice");
            var inputs = Field<ComboBox>("microphoneChoice");
            if (inputs.Items.Count < 1 || inputs.SelectedValue is not string || inputs.ActualWidth < 220)
                throw new Exception("Recorder has no usable Windows default / named microphone selector.");
            double attack = RecordingAudioMeter.Smooth(0, 1);
            double release = RecordingAudioMeter.Smooth(attack, 0);
            if (attack < .7 || release >= attack || release <= attack / 2)
                throw new Exception("Recorder meter should react quickly and decay gradually.");
            var start = Field<Button>("start");
            var testRecording = Field<Button>("testRecording");
            var playTest = Field<Button>("playTest");
            if (recorder.Topmost) throw new Exception("Recorder setup should not stay above other applications.");
            if (quality.ActualWidth < 180 || fps.ActualWidth < 105 || Math.Abs(quality.PointToScreen(new Point()).Y - fps.PointToScreen(new Point()).Y) > 2)
                throw new Exception($"Quality and FPS controls do not fit side by side (quality {quality.ActualWidth:0}px, fps {fps.ActualWidth:0}px, window {recorder.ActualWidth:0}px).");
            if (testRecording.PointToScreen(new Point()).Y >= quality.PointToScreen(new Point()).Y)
                throw new Exception("The test clip action should sit with audio setup, not in the bottom recording controls.");
            if (start.PointToScreen(new Point()).Y <= fps.PointToScreen(new Point()).Y + fps.ActualHeight)
                throw new Exception("Recording controls overlap the quality settings.");
            Render(recorder, "recorder-redesign.png");
            controller.UpdateSettings(settings => settings.Theme = "Dark");
            await Task.Delay(60); recorder.UpdateLayout(); Render(recorder, "recorder-redesign-dark.png");
            playTest.Visibility = Visibility.Visible; recorder.UpdateLayout();
            if (testRecording.PointToScreen(new Point()).X + testRecording.ActualWidth > playTest.PointToScreen(new Point()).X + 1)
                throw new Exception("Test and playback actions overlap when a test clip is ready.");
        }
        finally { recorder.Close(); }

        controller.OpenScreenRecorder();
        var host = Application.Current.Windows.OfType<MainWindow>().Single();
        var hosted = host.ActiveToolWorkspace as ScreenRecorderWindow;
        if (hosted is not { IsHosted: true, WorkspaceVisible: true, IsVisible: false })
            throw new Exception("Recorder did not open inside the main window");
        var privacy = new DesktopTools.Core.AppSettings { HideMainWindowFromCapture = false };
        if (AppCapturePrivacy.ShouldHide(host, privacy) || !AppCapturePrivacy.ShouldHideFeature("Screen recorder", privacy))
            throw new Exception("Recorder setup inherited the floating HUD exclusion.");
        privacy.HideMainWindowFromCapture = true;
        if (!AppCapturePrivacy.ShouldHide(host, privacy))
            throw new Exception("Recorder setup ignored the main-window exclusion.");
        await Task.Delay(350);
        host.UpdateLayout();
        Render(host, "recorder-workspace.png");
        host.Navigate("Home");
        if (hosted.WorkspaceVisible) throw new Exception("Recorder stayed visible over Home");
        controller.OpenScreenRecorder();
        if (host.ActiveToolWorkspace != hosted) throw new Exception("Lost recorder on returning from Home");
        hosted.Close();
        host.Close();

        int chosen = 0;
        var tray = new TrayMenuPopup(() => chosen = 1, () => chosen = 2, () => chosen = 3, () => chosen = 4, () => chosen = 5);
        try
        {
            tray.IsOpen = true; await Task.Delay(130);
            var card = (FrameworkElement)tray.Child;
            if (card.ActualWidth < 250 || card.ActualHeight < 230) throw new Exception("Tray menu did not lay out.");
            Render(card, "tray-menu-redesign.png");
            var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(tray), Environment.TickCount, Key.Escape)
            {
                RoutedEvent = Keyboard.PreviewKeyDownEvent
            };
            card.RaiseEvent(escape);
            if (!escape.Handled || tray.IsOpen) throw new Exception("Escape did not dismiss the tray menu.");
            tray.IsOpen = true;
            await Task.Delay(130);
            if (!tray.IsOpen) throw new Exception("An older dismissal closed a quickly reopened tray menu.");
            var outside = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
            {
                RoutedEvent = Mouse.PreviewMouseDownOutsideCapturedElementEvent
            };
            card.RaiseEvent(outside);
            if (tray.IsOpen) throw new Exception("An outside mouse-down did not dismiss the tray menu.");
            tray.IsOpen = true;
            await Task.Delay(130);
            var action = ((Panel)((Border)card).Child).Children.OfType<Button>().First();
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Application.Current.Dispatcher.InvokeAsync(() => { });
            if (chosen != 1 || tray.IsOpen) throw new Exception("Tray action did not close the menu and run.");
            tray.IsOpen = true;
            await Task.Delay(130);
            var quit = ((Panel)((Border)card).Child).Children.OfType<Button>().Last();
            quit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (tray.IsVisible || Mouse.Captured == card) throw new Exception("Quit left the tray popup visible or holding capture.");
            await Application.Current.Dispatcher.InvokeAsync(() => { });
            if (chosen != 5) throw new Exception("Quit action was lost.");
        }
        finally { tray.Close(); }
    }

    private static void Render(FrameworkElement element, string name)
    {
        var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        image.Render(element);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(name); png.Save(file);
    }
}
