using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.UI;

internal static class FinishPreviewChecks
{
    internal static async Task RunAsync(SetupWindow window, AppController controller, string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "artifacts", "native-ui-review", "2.0.0"));
        var action = (Button)typeof(SetupWindow).GetField("next", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var page = (Grid)window.Content;
        void Click() => action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Save(string frame)
        {
            page.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)page.ActualWidth, (int)page.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(page);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(folder.FullName, $"finish-{frame}.png"));
            png.Save(file);
        }
        bool Playing() => page.Children.OfType<GlassSuccessEffect>().Any();
        void CheckReady()
        {
            if (!window.IsVisible || !action.IsVisible || !action.IsHitTestVisible || Playing() ||
                controller.Settings.Setup.Status != SetupStatus.InProgress || controller.Settings.Setup.Step != 4)
                throw new Exception("Preview did not return to the ready state.");
        }
        CheckReady();
        Save("ready");
        Click();
        if (Motion.Enabled)
        {
            Click();
            if (page.Children.OfType<GlassSuccessEffect>().Count() != 1)
                throw new Exception("Repeated activation did not leave exactly one finish animation.");
            var timer = System.Diagnostics.Stopwatch.StartNew();
            foreach (var time in new[] { 180, 1180, 1640, 1820, 2060, 2420 })
            {
                await Task.Delay(Math.Max(1, time - (int)timer.ElapsedMilliseconds));
                Save(time.ToString());
            }
            while (Playing() && timer.ElapsedMilliseconds < 5000) await Task.Delay(30);
            await Task.Delay(60);
            CheckReady();
            Click();
            if (!Playing()) throw new Exception("Second preview playback did not start.");
            GlassSuccessEffect.Stop(page);
            await Task.Delay(60);
            CheckReady();
        }
        Motion.AppEnabled = false;
        Click();
        CheckReady();
        Console.WriteLine("PASS Setup animation preview replay, cleanup and reduced motion");
    }
}
