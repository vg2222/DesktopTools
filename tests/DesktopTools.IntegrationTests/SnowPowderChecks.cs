using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Extras;
using DesktopTools.Native;

internal static class SnowPowderChecks
{
    internal static async Task RunAsync()
    {
        var options = new DesktopEffectsWindow.Options { Snow = true, Density = 200, InFullscreen = true };
        var overlays = MonitorService.GetAll().Select(m => new DesktopEffectsWindow(m, options)).ToArray();
        var fields = overlays.Select(w => ((Grid)w.Content).Children.OfType<SnowPlayfield>().Single()).ToArray();
        var fixtures = new List<Window>();
        var handles = new List<nint>();
        var traces = overlays.Select(_ => new ConcurrentQueue<(long Stamp, double Y)>()).ToArray();
        var failures = new List<string>();
        const uint flags = 0x04 | 0x10;
        try
        {
            foreach (var overlay in overlays)
            {
                var area = overlay.Display.WorkingArea;
                var fixture = new Window
                {
                    Width = 860, Height = 580, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
                    Background = Brushes.DarkSlateBlue, WindowStartupLocation = WindowStartupLocation.Manual
                };
                fixtures.Add(fixture);
                fixture.Show();
                nint hwnd = new WindowInteropHelper(fixture).Handle;
                handles.Add(hwnd);
                if (!NativeMethods.SetWindowPos(hwnd, 0, (int)area.Left + 70, (int)area.Top + 125,
                    Math.Min((int)area.Width - 340, 900), Math.Min((int)area.Height - 150, 720), flags))
                    throw new Exception("Could not place powder fixture");
            }
            foreach (var overlay in overlays) overlay.Start();
            await Task.Delay(750);
            for (int i = 0; i < overlays.Length; i++)
            {
                var trace = traces[i];
                var display = overlays[i].Display;
                overlays[i].PowderPresented += (surface, particle) =>
                {
                    // Inspect only the renderer's own DIB after a successful Windows upload.
                    // Timer callbacks and simulation steps without rasterized snow do not count.
                    int x = (int)Math.Floor(particle.X * display.ScaleX);
                    int y = (int)Math.Floor(particle.Y * display.ScaleY);
                    if (surface.AlphaAt(x, y) > 0) trace.Enqueue((Stopwatch.GetTimestamp(), particle.Y));
                };
            }
            foreach (string source in new[] { "Window", "Scatter", "Full cloud" })
            {
                for (int i = 0; i < overlays.Length; i++)
                {
                    var overlay = overlays[i];
                    var field = fields[i];
                    if (source == "Window")
                    {
                        var bank = field.VisibleBank(handles[i]) ?? throw new Exception("Missing fixture bank");
                        bank.Grow(0, bank.Width, 35);
                        bank.Paint();
                        overlay.DragChanged(handles[i], true);
                        await Dispatcher.Yield(DispatcherPriority.Background);
                        if (!NativeMethods.GetWindowRect(handles[i], out var rect)) throw new Exception("Missing fixture");
                        for (int step = 1; step <= 4; step++)
                        {
                            if (!NativeMethods.SetWindowPos(handles[i], 0, rect.Left + step * 40, rect.Top, 0, 0, flags | 1))
                                throw new Exception("Could not shake fixture");
                            await Task.Delay(14);
                        }
                        overlay.DragChanged(handles[i], false);
                    }
                    else
                    {
                        int bursts = source == "Scatter" ? 1 : 5;
                        for (int n = 0; n < bursts; n++)
                            field.Scatter(new Point((405 + 125 * n) / overlay.Display.ScaleX, 230 / overlay.Display.ScaleY), 80);
                        if (bursts > 1 && field.Powder.Count != SnowPowder.Limit)
                            throw new Exception("Full powder budget was not exercised");
                    }
                }
                await Task.Delay(120);
                Console.WriteLine($"{source} active particles: {string.Join(", ", fields.Select(f => f.Powder.Count))}");
                if (fields.Any(f => f.Powder.Count == 0)) throw new Exception(source + " produced no particles");
                foreach (var trace in traces) trace.Clear();
                long start = Stopwatch.GetTimestamp();
                // Simulate load on the application dispatcher only. Keep the compositor and
                // other processes completely free. Never move or capture a user's window.
                for (int step = 0; step < 16; step++)
                {
                    Thread.Sleep(43);
                    await Dispatcher.Yield(DispatcherPriority.Background);
                }
                long end = Stopwatch.GetTimestamp();
                for (int i = 0; i < overlays.Length; i++)
                {
                    var frames = traces[i].ToArray().Where(t => t.Stamp >= start && t.Stamp <= end).ToArray();
                    var changed = frames.Where((sample, index) => index == 0 || sample.Y != frames[index - 1].Y).ToArray();
                    long prior = start;
                    var gaps = new List<double>();
                    foreach (var stamp in changed.Select(t => t.Stamp).Append(end))
                    {
                        gaps.Add(Stopwatch.GetElapsedTime(prior, stamp).TotalMilliseconds);
                        prior = stamp;
                    }
                    gaps.Sort();
                    double hz = changed.Length / Stopwatch.GetElapsedTime(start, end).TotalSeconds;
                    double p95 = gaps[(int)(gaps.Count * .95)];
                    int interval = SnowMotionTimer.Interval(overlays[i].Display);
                    Console.WriteLine($"{source} on {overlays[i].Display.Bounds.Size}, target {interval}ms, busy WPF: " +
                        $"{hz:F1} moved frames/s, median {gaps[gaps.Count/2]:F2}ms, p95 {p95:F2}ms, max {gaps[^1]:F2}ms");
                    if (hz < 1000d / interval * .72 || p95 > interval * 2.1 + 2 || gaps[^1] > 55)
                        failures.Add($"{source} display {i}");
                    if (source != "Full cloud")
                    {
                        overlays[i].ClearSnow();
                        if (fields[i].Powder.Count != 0 || overlays[i].PhysicsRunning) throw new Exception("Clear did not stop powder");
                    }
                }
                await Task.Delay(160);
            }
            long settle = Stopwatch.GetTimestamp();
            while (overlays.Any(w => w.PhysicsRunning) && Stopwatch.GetElapsedTime(settle).TotalSeconds < 4)
                await Task.Delay(35);
            if (overlays.Any(w => w.PhysicsRunning) || fields.Any(f => f.Powder.Count > 0))
                throw new Exception("The last natural landing left high-frequency rendering enabled");
            var layers = overlays.Select(w => w.FallingLayer).ToArray();
            foreach (var field in fields) field.Scatter(new Point(420, 260), 80);
            await Task.Delay(70);
            if (overlays.Any(w => !w.PhysicsRunning)) throw new Exception("A new burst did not restart after settling");
            options.Snow = false;
            options.Countdown = true;
            foreach (var overlay in overlays) overlay.Refresh();
            if (layers.Any(NativeMethods.IsWindow) || overlays.Any(w => w.PhysicsRunning || w.FallingLayer != 0))
                throw new Exception("Disabling snow during a burst retained a surface or timer");
            Console.WriteLine("PASS natural stop, restart and removal during a live burst");
            if (failures.Count > 0) throw new Exception("Falling snow waited on the app dispatcher: " + string.Join(", ", failures));
        }
        finally
        {
            foreach (var overlay in overlays) overlay.Close();
            foreach (var window in fixtures) window.Close();
        }
    }
}
