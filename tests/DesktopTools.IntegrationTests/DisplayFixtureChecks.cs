using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopTools;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class DisplayFixtureChecks
{
    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        controller.ApplyTheme();
        var screens = MonitorService.GetAll();
        foreach (var screen in screens)
        {
            var work = screen.WorkingArea;
            var tile = new Window { Width = 260, Height = 180, Topmost = true, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = Brushes.Blue };
            try
            {
                tile.Show();
                var span = new Rect(work.Left + 120, work.Top + 120, 300, 210);
                MonitorService.PlaceWindow(tile, screen with { Bounds = span });
                await Task.Delay(200);
                var patch = new Rect(span.X + 80, span.Y + 50, 64, 64);
                var local = MonitorService.PhysicalToLocal(patch.TopLeft, screen);
                var region = new Rect(local.X, local.Y, 64 / screen.ScaleX, 64 / screen.ScaleY);
                var px = AppController.RegionPixelBounds(region, screen, (int)screen.Bounds.Width, (int)screen.Bounds.Height);
                if (Math.Abs(px.X + screen.Bounds.X - patch.X) > 1 || Math.Abs(px.Y + screen.Bounds.Y - patch.Y) > 1 ||
                    Math.Abs(px.Width - 64) > 1 || Math.Abs(px.Height - 64) > 1) throw new Exception("Crop drift");
                var area = screen with { Bounds = patch };
                var before = CaptureService.Capture(area);
                tile.Background = Brushes.Red;
                await Task.Delay(140);
                NativeWindowService.SynchronizeDesktop();
                var after = CaptureService.Capture(area);
                byte[] a = new byte[64 * 64 * 4], b = new byte[a.Length];
                before.CopyPixels(a, 256, 0); after.CopyPixels(b, 256, 0);
                if (a[0] < 210 || a[2] > 45 || b[2] < 210 || b[0] > 45) throw new Exception("Live fixture color mismatch");
                Console.WriteLine($"{screen.Id}: {screen.Bounds} @ {screen.ScaleX:P0} live pixels");
            }
            finally { tile.Close(); }
        }
        Console.WriteLine($"Physical displays tested: {screens.Count}");
    }
}
