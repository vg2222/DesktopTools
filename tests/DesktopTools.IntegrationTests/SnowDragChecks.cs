using System;
using System.Collections.Generic;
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

internal static class SnowDragChecks
{
    // Only reposition the harness's own windows. Measure the input queue as
    // well as how quickly the snow catches up with the last window position.
    internal static async Task RunAsync()
    {
        var monitor = MonitorService.GetCurrent(true);
        var fixtures = new List<Window>();
        var overlays = MonitorService.GetAll().Select(m => new DesktopEffectsWindow(m,
            new DesktopEffectsWindow.Options { Snow = true, InFullscreen = true })).ToArray();
        var overlay = overlays.Single(w => w.Display.Id == monitor.Id);
        var field = ((Grid)overlay.Content).Children.OfType<SnowPlayfield>().Single();
        using var process = Process.GetCurrentProcess();
        nint finalStrip = 0;
        int x = (int)monitor.WorkingArea.Left + 70, y = (int)monitor.WorkingArea.Top + 125;
        const int flags = 0x01 | 0x04 | 0x10;
        try
        {
            nint hwnd = 0;
            for (int i = 5; i >= 0; i--)
            {
                var w = new Window
                {
                    Width = i == 0 ? 420 : 660, Height = 290, Topmost = true, ShowInTaskbar = false,
                    Background = i == 0 ? Brushes.SlateGray : Brushes.DarkSlateBlue,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                fixtures.Add(w);
                w.Show();
                hwnd = new WindowInteropHelper(w).Handle;
                if (!NativeMethods.SetWindowPos(hwnd, 0, x + 80 * i, y + 39 * i, 0, 0, flags))
                    throw new Exception("Cannot place drag fixtures");
            }
            await Task.Delay(250);
            var baseline = await Measure(false);
            foreach (var w in overlays) w.Start();
            await Task.Delay(800);
            var active = await Measure(true);
            // Compare against a paired run on the same desktop. Give a busy
            // machine headroom but fail on the original sustained input stall.
            if (active.P95 > Math.Max(55, baseline.P95 * 4) && active.Total > baseline.Total * 3)
                throw new Exception("Window movement stalled the input queue with snowfall enabled");
            await MeasureShedding();
            await MeasureStrip();
            await VerifyCustomDrag();
            await VerifyDisplayEdge();
            // Close the overlay in the middle of a drag. The native HWND
            // belongs to the event thread and must not outlive its owner.
            foreach (var w in overlays) w.DragChanged(hwnd, true);
            finalStrip = overlay.MovingLayer.Handle;
            if (finalStrip == 0) throw new Exception("No live strip for shutdown test");

            async Task VerifyDisplayEdge()
            {
                if (!NativeMethods.SetWindowPos(hwnd, 0, x, y, 0, 0, flags)) throw new Exception("Cannot reset edge fixture");
                await Task.Delay(180);
                foreach (var w in overlays) w.DragChanged(hwnd, true);
                try
                {
                    var strip = overlay.MovingLayer.Handle;
                    if (strip == 0 || !NativeMethods.GetWindowRect(strip, out var initial))
                        throw new Exception("Missing drag strip before edge crossing");
                    int right = (int)monitor.Bounds.Right;
                    int width = initial.Right - initial.Left;
                    int top = Math.Max(y, (int)overlays.Max(w => w.Display.Bounds.Top) + 115);
                    if (top + 80 >= monitor.WorkingArea.Bottom) top = y;
                    // Leave the screen entirely and immediately reverse
                    // before WPF gets to run, keeping the very same HWND.
                    if (!NativeMethods.SetWindowPos(hwnd, 0, right + 10, top, 0, 0, flags))
                        throw new Exception("Cannot move fixture off the display");
                    long departure = Stopwatch.GetTimestamp();
                    while (NativeMethods.IsWindowVisible(strip))
                    {
                        if (Stopwatch.GetElapsedTime(departure).TotalMilliseconds > 40)
                            throw new Exception("A strip stayed visible after leaving its display");
                        System.Threading.Thread.Yield();
                    }
                    foreach (int visible in new[] { width / 2, width / 4, width * 3 / 4, width + 16 })
                    {
                        int left = right - visible;
                        if (!NativeMethods.SetWindowPos(hwnd, 0, x + left - initial.Left, top, 0, 0, flags))
                            throw new Exception("Cannot move fixture across display edge");
                        bool Aligned() => NativeMethods.IsWindowVisible(strip) && NativeMethods.GetWindowRect(strip, out var r) &&
                            r.Left == left && r.Right == Math.Min(right, left + width) && r.Top == initial.Top + top - y;
                        long start = Stopwatch.GetTimestamp();
                        while (!Aligned() && Stopwatch.GetElapsedTime(start).TotalMilliseconds < 40)
                            System.Threading.Thread.Yield();
                        if (!Aligned()) throw new Exception("Title-bar snow stalled or crossed the monitor edge");
                        await Task.Delay(50);
                        if (overlay.MovingLayer.Handle != strip || !Aligned())
                            throw new Exception("The next scene update dropped the cropped strip");
                        var neighbour = overlays.FirstOrDefault(w => w.Display.Bounds.Left == right &&
                            w.Display.Bounds.Top + 35 < top && w.Display.WorkingArea.Bottom > top + 20);
                        if (neighbour != null && visible < width && neighbour.Display.ScaleX == monitor.ScaleX &&
                            (!NativeMethods.GetWindowRect(neighbour.MovingLayer.Handle, out var other) ||
                             other.Left != right || other.Right != left + width))
                            throw new Exception("Snow did not meet at the seam of the two displays");
                    }
                    Console.WriteLine("PASS busy UI display edge, cropped movement and return");
                }
                finally { foreach (var w in overlays) w.DragChanged(hwnd, false); }
            }

            async Task VerifyCustomDrag()
            {
                // Custom title bars can move an HWND without entering the
                // system move/size loop. Do not send DragChanged here.
                await Task.Delay(180);
                var bank = field.VisibleBank(hwnd) ?? throw new Exception("Missing custom drag bank");
                var before = bank.Origin;
                if (!NativeMethods.GetWindowRect(hwnd, out var initial)) throw new Exception("Missing custom drag fixture");
                for (int step = 1; step <= 10; step++)
                {
                    if (!NativeMethods.SetWindowPos(hwnd, 0, initial.Left + 18 * step, initial.Top + 4 * step, 0, 0, flags))
                        throw new Exception("Cannot move custom drag fixture");
                    await Task.Delay(12);
                    if (step == 1 && VisualTreeHelper.GetParent(bank.Visual) == null)
                        throw new Exception("One location change started a drag");
                }
                var strip = overlay.MovingLayer.Handle;
                if (strip == 0 || !NativeMethods.GetWindowRect(strip, out var last))
                    throw new Exception("A custom title bar never acquired the fast strip");
                if (!NativeMethods.SetWindowPos(hwnd, 0, initial.Left + 20, initial.Top + 8, 0, 0, flags))
                    throw new Exception("Cannot reverse custom drag fixture");
                long start = Stopwatch.GetTimestamp();
                while (!NativeMethods.GetWindowRect(strip, out var current) ||
                    current.Left != last.Left - 160 || current.Top != last.Top - 32)
                {
                    if (Stopwatch.GetElapsedTime(start).TotalMilliseconds > 40)
                        throw new Exception("Custom drag stalled with a busy UI");
                    System.Threading.Thread.Yield();
                }
                await Task.Delay(260);
                if (NativeMethods.IsWindow(strip) ||
                    field.VisibleBank(hwnd) != bank || VisualTreeHelper.GetParent(bank.Visual) == null ||
                    Math.Abs(bank.Origin.X - before.X - 20 / monitor.ScaleX) > .5 ||
                    Math.Abs(bank.Origin.Y - before.Y - 8 / monitor.ScaleY) > .5)
                    throw new Exception("Custom drag lost the final position or leaked its native window");
                Console.WriteLine("PASS custom title bar, busy UI reversal and native strip cleanup");
            }

            async Task MeasureStrip()
            {
                var samples = new List<double>();
                int missed = 0, busyMissed = 0;
                for (int burst = 0; burst < 8; burst++)
                {
                    if (!NativeMethods.SetWindowPos(hwnd, 0, x, y, 0, 0, flags)) throw new Exception("Cannot reset moving fixture");
                    await Task.Delay(60);
                    foreach (var w in overlays) w.DragChanged(hwnd, true);
                    try
                    {
                        var strip = overlay.MovingLayer.Handle;
                        if (strip == 0 || !NativeMethods.GetWindowRect(strip, out var first))
                            throw new Exception("No native strip during the drag benchmark");
                        for (int step = 0; step < 6; step++)
                        {
                            int dx = (step % 2 == 0 ? 240 : 12) + step * 6;
                            int dy = (step % 2 == 0 ? 70 : -28);
                            if (!NativeMethods.SetWindowPos(hwnd, 0, x + dx, y + dy, 0, 0, flags))
                                throw new Exception("Cannot move strip benchmark fixture");
                            long start = Stopwatch.GetTimestamp();
                            // Sample the real layered HWND rather than the playfield
                            // model. No screen pixels or unrelated windows are read.
                            double Observe()
                            {
                                do
                                {
                                    if (NativeMethods.GetWindowRect(strip, out var current) &&
                                        current.Left == first.Left + dx && current.Top == first.Top + dy)
                                        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                                    System.Threading.Thread.Yield();
                                } while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 40);
                                return -1;
                            }
                            // Simulate a busy UI thread for the final reversal.
                            double delay = step == 5 ? Observe() : await Task.Run(Observe);
                            if (delay < 0)
                            {
                                if (step == 5) busyMissed++;
                                else missed++;
                            }
                            else samples.Add(delay);
                        }
                    }
                    finally { foreach (var w in overlays) w.DragChanged(hwnd, false); }
                }
                samples.Sort();
                Console.WriteLine($"Actual strip: {samples.Count}/48 aligned, {missed} late, {busyMissed} late with busy UI");
                if (samples.Count > 0) Console.WriteLine($"After SetWindowPos to strip HWND: median {samples[samples.Count/2]:F2} ms, " +
                    $"p95 {samples[(int)(samples.Count*.95)]:F2} ms, max {samples[^1]:F2} ms");
                if (busyMissed > 1 || missed > 2) throw new Exception("The moving strip waited for the WPF frame queue");
            }

            async Task MeasureShedding()
            {
                int interval = SnowMotionTimer.Interval(monitor);
                Console.WriteLine($"Motion interval on {monitor.Bounds.Size}: {interval} ms");
                var bank = field.VisibleBank(hwnd)!;
                bank.Grow(0, bank.Width, 30);
                bank.Paint();
                field.Powder.Clear();
                var samples = new System.Collections.Concurrent.ConcurrentQueue<double>();
                var watch = Stopwatch.StartNew();
                void Presented(DesktopSnowLayer layer, DesktopTools.Presentation.Snowfall.Particle p) => samples.Enqueue(watch.Elapsed.TotalMilliseconds);
                overlay.PowderPresented += Presented;
                try
                {
                    foreach (var w in overlays) w.DragChanged(hwnd, true);
                    for (int step = 0; step < 55; step++)
                    {
                        int dx = (int)(215 * (1 - Math.Cos(step * .15)));
                        if (!NativeMethods.SetWindowPos(hwnd, 0, x + dx, y + 15, 0, 0, flags))
                            throw new Exception("Cannot move the shedding fixture");
                        await Task.Delay(8);
                    }
                    await Task.Delay(250);
                }
                finally
                {
                    overlay.PowderPresented -= Presented;
                    foreach (var w in overlays) w.DragChanged(hwnd, false);
                }
                var times = samples.ToArray();
                if (times.Length < 12) throw new Exception("Shedding did not produce sustained native frames");
                var gaps = times.Zip(times.Skip(1), (a, b) => b - a).Order().ToArray();
                double rate = 1000 * gaps.Length / (times[^1] - times[0]);
                Console.WriteLine($"Window powder: {rate:F1} presentations/s, median {gaps[gaps.Length/2]:F2} ms, " +
                    $"p95 {gaps[(int)(gaps.Length*.95)]:F2} ms, max {gaps[^1]:F2} ms");
                if (rate < 1000d / interval * .65 || gaps[(int)(gaps.Length*.95)] > Math.Max(28, interval * 2.2))
                    throw new Exception("Window powder stalled while dragging");
            }

            async Task<(double P95, double Total)> Measure(bool snow)
            {
                var gaps = new List<double>();
                var moves = new List<double>();
                int updates = 0;
                var bank = field.VisibleBank(hwnd);
                if (snow && bank == null) throw new Exception("Drag fixture did not collect snow");
                var initial = bank?.Origin;
                void Changed() => updates++;
                if (bank != null) bank.PositionChanged += Changed;
                var first = process.TotalProcessorTime;
                var watch = Stopwatch.StartNew();
                try
                {
                    for (int burst = 0; burst < 8; burst++)
                    {
                        if (snow) foreach (var w in overlays) w.DragChanged(hwnd, true);
                        for (int step = 1; step <= 24; step++)
                        {
                            int dx = (burst % 2 == 0 ? step : 24 - step) * 21;
                            long start = Stopwatch.GetTimestamp();
                            if (!NativeMethods.SetWindowPos(hwnd, 0, x + dx, y + dx / 6, 0, 0, flags))
                                throw new Exception("Cannot move drag fixture");
                            moves.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                            await Dispatcher.Yield(DispatcherPriority.Input);
                            gaps.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                        }
                        if (snow)
                        {
                            var strip = overlay.MovingLayer.Handle;
                            foreach (var w in overlays) w.DragChanged(hwnd, false);
                            if (strip != 0 && NativeMethods.IsWindow(strip))
                                throw new Exception("A native strip survived its drag");
                        }
                        await Task.Delay(20);
                    }
                    double cpu = (process.TotalProcessorTime - first).TotalMilliseconds;
                    gaps.Sort();
                    moves.Sort();
                    Console.WriteLine($"HWND calls: {moves.Sum():F1}ms total, p95 {moves[(int)(moves.Count*.95)]:F2}ms");
                    var result = (gaps[(int)(gaps.Count * .95)], watch.Elapsed.TotalMilliseconds);
                    Console.WriteLine($"Snow {snow}: {gaps.Count} moves, {updates} bank positions, {watch.Elapsed.TotalMilliseconds:F0} ms, " +
                        $"{cpu:F0} CPU ms, input median {gaps[gaps.Count/2]:F2} ms, p95 {gaps[(int)(gaps.Count*.95)]:F2} ms, max {gaps[^1]:F2} ms");
                    if (bank == null) return result;
                    await Task.Delay(100);
                    if (initial == null || (bank.Origin - initial.Value).Length > .5 || updates == 0 ||
                        field.VisibleBank(hwnd) != bank || VisualTreeHelper.GetParent(bank.Visual) == null)
                        throw new Exception($"Moving under load lost the bank or its final position: {initial} to {bank.Origin}, " +
                            $"visible {field.VisibleBank(hwnd) == bank}, detached {VisualTreeHelper.GetParent(bank.Visual) == null}");
                    return result;
                }
                finally
                {
                    if (bank != null) bank.PositionChanged -= Changed;
                    if (snow) foreach (var w in overlays) w.DragChanged(hwnd, false);
                }
            }
        }
        finally
        {
            foreach (var w in overlays) w.Close();
            foreach (var w in fixtures) w.Close();
        }
        if (NativeMethods.IsWindow(finalStrip) || SnowWindowFollower.TrackingLocations ||
            overlays.Any(w => w.MovingLayer.Handle != 0 || w.PhysicsRunning))
            throw new Exception("Closing the overlays left active drag resources");
    }
}
