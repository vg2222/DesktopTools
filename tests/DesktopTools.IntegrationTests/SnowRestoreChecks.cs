using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Extras;
using DesktopTools.Native;

internal static class SnowRestoreChecks
{
    internal static async Task RunAsync()
    {
        var overlay = new DesktopEffectsWindow(MonitorService.GetCurrent(true),
            new DesktopEffectsWindow.Options { Snow = true, InFullscreen = true });
        try
        {
            overlay.Start();
            await CheckOverlapAsync(((Grid)overlay.Content).Children.OfType<SnowPlayfield>().Single(), overlay);
        }
        finally { overlay.Close(); }
    }

    internal static async Task CheckOverlapAsync(SnowPlayfield field, DesktopEffectsWindow overlay)
    {
        var monitor = overlay.Display;
        Window Fixture(int width, int height) => new()
        {
            Topmost = true, Width = width, Height = height, Background = Brushes.DarkSlateBlue,
            WindowStartupLocation = WindowStartupLocation.Manual, Title = "Snow overlap check"
        };
        var rear = Fixture(480, 170);
        var front = Fixture(300, 240);
        nint Place(Window fixture, int x, int y)
        {
            fixture.Show();
            var handle = new WindowInteropHelper(fixture).Handle;
            if (!NativeMethods.SetWindowPos(handle, 0,
                (int)(monitor.WorkingArea.Left + x * monitor.ScaleX),
                (int)(monitor.WorkingArea.Top + y * monitor.ScaleY), 0, 0, 0x01 | 0x04 | 0x10))
                throw new Exception("Could not place restore fixture");
            return handle;
        }
        try
        {
            var back = Place(rear, 80, 240);
            var top = Place(front, 240, 145);
            await Task.Delay(550);
            var bank = field.VisibleBank(back) ?? throw new Exception("Missing rear snow");
            var original = field.VisibleBank(top) ?? throw new Exception("Missing foreground snow");
            bool Covered() => bank.Visual.Clip?.FillContains(new Point(230, -1)) == false;
            if (!Covered()) throw new Exception("Foreground fixture did not cover rear snow");
            // Simulate the shell changing the foreground before the hook's
            // out-of-context minimize and restore events reach the UI.
            var polling = new SnowWindowSurvey(monitor);
            polling.Update(0, top, 0, 0, force: true);
            front.WindowState = WindowState.Minimized;
            await Task.Delay(375);
            if (Covered() || field.VisibleBank(top) != null) throw new Exception("Minimize left a stale mask");
            polling.Update(.375, back, 0, 0, force: true);

            var watch = Stopwatch.StartNew();
            var notified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnMinimize(nint hwnd, bool minimizing)
            {
                if (hwnd == top && !minimizing) notified.TrySetResult();
            }
            SnowWindowFollower.MinimizeChanged += OnMinimize;
            try
            {
                front.WindowState = WindowState.Normal;
                await notified.Task.WaitAsync(TimeSpan.FromSeconds(1));
                await overlay.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                bool firstPass = Covered();
                double firstMask = watch.Elapsed.TotalMilliseconds;
                while (!Covered() && watch.ElapsedMilliseconds < 350) await Task.Delay(4);
                double covered = watch.Elapsed.TotalMilliseconds;
                while (original.Visual.Opacity < 1 && watch.ElapsedMilliseconds < 600) await Task.Delay(4);
                Console.WriteLine($"Restore overlap: first survey {firstMask:F1} ms, covered {covered:F1} ms, settled {watch.Elapsed.TotalMilliseconds:F1} ms");
                if (!firstPass) throw new Exception("Restored foreground body left rear snow visible on the first survey");
                polling.Update(.55, top, 0, 0, force: true);
                if (!polling.Restored.Contains(top))
                    throw new Exception("A foreground switch before the restore event skipped the fade");
                polling.MinimizeChanged(top, false);
                polling.Update(.56, top, 0, 0, notifiedOnly: true);
                if (polling.Restored.Contains(top)) throw new Exception("Late restore event restarted the fade");
                if (!Covered() || bank.Visual.Clip?.FillContains(new Point(65, -1)) != true ||
                    !ReferenceEquals(field.VisibleBank(top), original) || original.Visual.Opacity != 1)
                    throw new Exception("Restoring lost the saved ledge or masked the exposed section");
            }
            finally { SnowWindowFollower.MinimizeChanged -= OnMinimize; }
        }
        finally { front.Close(); rear.Close(); }
    }
}
