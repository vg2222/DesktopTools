using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.Presentation;

internal static class SnowVisibleChecks
{
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, in Header info, uint usage, out nint bits, nint section, uint offset);
    [StructLayout(LayoutKind.Sequential)] private struct Header
    {
        internal uint Size;
        internal int Width, Height;
        internal ushort Planes, Bits;
        internal uint Compression, ImageSize;
        internal int XResolution, YResolution;
        internal uint Colors, Important;
    }

    // Sample a fixed patch that stays inside our own opaque fixture throughout
    // the drag. Keep only change times, never an image of the desktop.
    private static void Observe(nint hwnd, int left, int top, int height, ConcurrentQueue<long> changes,
        ConcurrentQueue<long> polls, CancellationToken stop)
    {
        const int width = 168;
        var header = new Header { Size = (uint)Marshal.SizeOf<Header>(), Width = width, Height = -height, Planes = 1, Bits = 32 };
        var source = NativeMethods.GetDC(0);
        var dc = NativeMethods.CreateCompatibleDC(source);
        var dib = CreateDIBSection(dc, header, 0, out var bits, 0, 0);
        var old = NativeMethods.SelectObject(dc, dib);
        try
        {
            if (source == 0 || bits == 0 || dc == 0 || old == 0 || old == -1) throw new Exception("No test surface");
            int[] pixels = new int[width * height];
            long previous = 0;
            using var next = new AutoResetEvent(false);
            using var sampler = SnowMotionTimer.Start(3, () =>
            {
                try { next.Set(); } catch (ObjectDisposedException) { }
            });
            while (!stop.IsCancellationRequested)
            {
                if (!NativeMethods.GetWindowRect(hwnd, out var r) || left < r.Left + 20 || top < r.Top + 35 ||
                    left + width > r.Right - 20 || top + height > r.Bottom - 15 ||
                    WindowFromPoint(new(left, top)) != hwnd || WindowFromPoint(new(left + width - 1, top + height - 1)) != hwnd ||
                    WindowFromPoint(new(left + width / 2, top + height / 2)) != hwnd)
                    throw new Exception("The test patch was obscured");
                if (!NativeMethods.BitBlt(dc, 0, 0, width, height, source, left, top, 0x40CC0020))
                    throw new Exception("Cannot read the fixture patch");
                if (!GdiFlush()) throw new Exception("Cannot synchronize the test surface");
                long now = Stopwatch.GetTimestamp();
                polls.Enqueue(now);
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                long signature = 0;
                // The fixture is near-black. Ignore minor color fluctuations.
                for (int i = 0; i < pixels.Length; i++)
                {
                    int value = (pixels[i] >> 16) & 255;
                    if (value > 115) signature = unchecked(signature * 31 + i * 256 + value);
                }
                if (signature != previous && signature != 0) changes.Enqueue(now);
                previous = signature;
                next.WaitOne(8);
            }
        }
        finally
        {
            if (old != 0 && old != -1) NativeMethods.SelectObject(dc, old);
            if (dib != 0) NativeMethods.DeleteObject(dib);
            if (dc != 0) NativeMethods.DeleteDC(dc);
            if (source != 0) NativeMethods.ReleaseDC(0, source);
        }
    }

    internal static async Task RunAsync()
    {
        var failures = new List<string>();
        foreach (var display in MonitorService.GetAll())
        {
            var window = new Window
            {
                Width = 850, Height = 750, ShowInTaskbar = false, Topmost = true,
                WindowStartupLocation = WindowStartupLocation.Manual, Background = new SolidColorBrush(Color.FromRgb(9, 17, 26))
            };
            var overlay = new DesktopEffectsWindow(display, new DesktopEffectsWindow.Options { Snow = true, Density = 100, InFullscreen = true });
            using var cancel = new CancellationTokenSource();
            Task? observer = null;
            try
            {
                int x = (int)display.WorkingArea.Left + 80, y = (int)display.WorkingArea.Top + 95;
                int height = Math.Min(820, (int)display.WorkingArea.Height - 135);
                window.Show();
                var hwnd = new WindowInteropHelper(window).Handle;
                if (!NativeMethods.SetWindowPos(hwnd, 0, x, y, 850, height, 0x14)) throw new Exception("Fixture placement failed");
                overlay.Start();
                var scene = (Grid)overlay.Content;
                var field = scene.Children.OfType<SnowPlayfield>().Single();
                await Task.Delay(650);
                var bank = field.VisibleBank(hwnd) ?? throw new Exception("Missing fixture snow");
                bank.Grow(0, bank.Width, 35);
                bank.Paint();
                var changes = new ConcurrentQueue<long>();
                var polls = new ConcurrentQueue<long>();
                var uploads = new ConcurrentQueue<long>();
                overlay.PowderPresented += (_, _) => uploads.Enqueue(Stopwatch.GetTimestamp());
                observer = Task.Run(() => Observe(hwnd, x + 445, y + 46, height - 80, changes, polls, cancel.Token));
                await Task.Delay(100);
                overlay.DragChanged(hwnd, true);
                long start = Stopwatch.GetTimestamp();
                // Allow the snow to travel from above the title bar into the
                // client area. Keep moving throughout the measured half second.
                while (Stopwatch.GetElapsedTime(start).TotalSeconds < 1.02)
                {
                    double time = Stopwatch.GetElapsedTime(start).TotalSeconds;
                    int dx = (int)(160 * (1 - Math.Cos(time * 11)));
                    if (!NativeMethods.SetWindowPos(hwnd, 0, x + dx, y, 0, 0, 0x15)) throw new Exception("Drag failed");
                    await Task.Delay(6);
                }
                long still = Stopwatch.GetTimestamp();
                await Task.Delay(165);
                if (overlay.MovingLayer.Handle == 0) throw new Exception("Fixture stopped tracking before release");
                long release = Stopwatch.GetTimestamp();
                overlay.DragChanged(hwnd, false);
                await Task.Delay(510);
                long end = Stopwatch.GetTimestamp();

                // Isolate dirty uploads. With no background submissions a
                // successful call that never paints cannot masquerade as motion.
                var snow = scene.Children.OfType<Snowfall>().Single();
                var submit = snow.Present ?? throw new Exception("Missing native snow layer");
                snow.Present = _ => true;
                overlay.ClearSnow();
                if (!submit([])) throw new Exception("Cannot clear background flakes");
                await Task.Delay(120);
                field.Scatter(MonitorService.PhysicalToLocal(new Point(x + 529, y + 185), display), 45);
                await Task.Delay(60);
                long isolated = Stopwatch.GetTimestamp();
                await Task.Delay(500);
                long finish = Stopwatch.GetTimestamp();
                cancel.Cancel();
                await observer;
                void Measure(string name, long from, long to)
                {
                    double seconds = Stopwatch.GetElapsedTime(from, to).TotalSeconds;
                    long[] shown = changes.Where(t => t >= from && t < to).ToArray();
                    double rate = shown.Length / seconds;
                    var gaps = shown.Prepend(from).Zip(shown.Append(to), (a, b) => Stopwatch.GetElapsedTime(a, b).TotalMilliseconds).Order().ToArray();
                    double p95 = gaps[(int)(gaps.Length * .95)];
                    double samples = polls.Count(t => t >= from && t < to) / seconds;
                    double native = uploads.Count(t => t >= from && t < to) / seconds;
                    Console.WriteLine($"{display.Bounds.Size} {name}: {native:F1} native/s, {samples:F1} samples/s, {rate:F1} changed/s, " +
                        $"median {gaps[gaps.Length / 2]:F1}ms, p95 {p95:F1}ms, max {gaps[^1]:F1}ms");
                    if (native < 30 || samples < 40 || rate < Math.Min(50, samples * .72) || p95 > 38)
                        failures.Add($"{display.Bounds.Size} {name}");
                }
                Measure("dragging", start + Stopwatch.Frequency * 52 / 100, still);
                Measure("held still", still, release);
                Measure("released", release, end);
                Measure("powder alone", isolated, finish);
            }
            finally
            {
                cancel.Cancel();
                try { if (observer != null) await observer; }
                finally { overlay.Close(); window.Close(); }
            }
        }
        if (failures.Count > 0) throw new Exception("Visible snow stalled: " + string.Join(", ", failures));
    }
}
