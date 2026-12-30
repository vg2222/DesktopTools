using System.Diagnostics;
using System.Windows.Threading;
using DesktopTools.Native;
using DesktopTools.Presentation;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;
using Particle = DesktopTools.Presentation.Snowfall.Particle;

namespace DesktopTools.Extras;

// Each display owns its existing falling-snow HWND and DIB on a separate
// dispatcher. A slow layout or an upload on another monitor cannot hold up
// the next powder frame. This thread never waits for the UI or the window hook.
internal sealed class SnowFramePump : IDisposable
{
    private readonly MonitorInfo monitor;
    private readonly SnowCloud cloud;
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private readonly object gate = new();
    private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Dispatcher? worker;
    private DesktopSnowLayer? layer;
    private Snowfall.FrameClock? clock;
    private Particle[] pending = [], current = [];
    private int pendingCount = -1, currentCount;
    private long lastFrame;
    private bool queued;
    private volatile bool fast, stopped;
    private volatile List<Edge> edges = [];
    internal nint Handle => layer?.Handle ?? 0;
    internal bool Animating => fast || cloud.Count > 0;
    internal event Action? Failed;
    internal event Action? Presented;
    internal event Action<DesktopSnowLayer, Particle>? PowderPresented;

    private SnowFramePump(MonitorInfo monitor, SnowCloud cloud)
    {
        this.monitor = monitor;
        this.cloud = cloud;
    }

    internal static SnowFramePump? TryCreate(MonitorInfo monitor, nint overlay, SnowCloud cloud, int interval)
    {
        var pump = new SnowFramePump(monitor, cloud);
        var thread = new Thread(() => pump.Run(overlay, interval))
        {
            IsBackground = true, Name = "DesktopTools falling snow"
        };
        thread.Start();
        if (!pump.ready.Task.Wait(TimeSpan.FromSeconds(2)) || !pump.ready.Task.Result)
        {
            pump.stopped = true;
            pump.worker?.BeginInvokeShutdown(DispatcherPriority.Send);
            return null;
        }
        pump.ui.ShutdownStarted += pump.Shutdown;
        return pump;
    }

    private void Run(nint overlay, int interval)
    {
        try
        {
            worker = Dispatcher.CurrentDispatcher;
            layer = DesktopSnowLayer.TryCreate(monitor, overlay);
            if (layer == null || stopped) return;
            clock = new Snowfall.FrameClock(worker, interval, DispatcherPriority.Input,
                tick => SnowMotionTimer.Start(interval, tick));
            clock.Tick += Render;
            ready.TrySetResult(true);
            Dispatcher.Run();
        }
        finally
        {
            ready.TrySetResult(false);
            clock?.Stop();
            layer?.Dispose();
        }
    }

    // Survey lists are replaced, never modified after publication.
    internal void UpdateEdges(List<Edge> next) => edges = next;

    internal bool Submit(ReadOnlySpan<Particle> flakes)
    {
        lock (gate)
        {
            if (stopped) return false;
            if (pending.Length < flakes.Length) Array.Resize(ref pending, Math.Max(flakes.Length, pending.Length * 2));
            flakes.CopyTo(pending);
            pendingCount = flakes.Length;
            RequestFrame();
            return true;
        }
    }

    internal void Wake()
    {
        if (fast || stopped) return;
        lock (gate) RequestFrame();
    }

    private void RequestFrame()
    {
        if (queued || fast || stopped) return;
        queued = true;
        worker!.InvokeAsync(Render, DispatcherPriority.Input);
    }

    private void Render()
    {
        lock (gate)
        {
            queued = false;
            if (stopped) return;
            if (pendingCount >= 0)
            {
                (current, pending) = (pending, current);
                currentCount = pendingCount;
                pendingCount = -1;
            }
        }
        long now = Stopwatch.GetTimestamp();
        double dt = fast ? Math.Min(.08, Stopwatch.GetElapsedTime(lastFrame, now).TotalSeconds) : 0;
        lastFrame = now;
        Span<Particle> powder = stackalloc Particle[SnowPowder.Limit];
        int count = cloud.Advance(dt, edges, monitor.Bounds.Width / monitor.ScaleX,
            monitor.Bounds.Height / monitor.ScaleY, powder);
        if (count > 0 && !fast)
        {
            fast = true;
            clock!.Start();
        }
        if (!layer!.Present(current.AsSpan(0, currentCount), powder[..count]))
        {
            clock!.Stop();
            fast = false;
            stopped = true;
            ui.InvokeAsync(() => Failed?.Invoke());
            return;
        }
        Presented?.Invoke();
        if (count > 0) PowderPresented?.Invoke(layer, powder[0]);
        else if (fast)
        {
            // Present the empty frame before sleeping. Recheck for a new
            // burst or a background frame that arrived during the upload.
            clock!.Stop();
            lock (gate)
            {
                fast = false;
                if (cloud.Count != 0 || pendingCount >= 0) RequestFrame();
            }
        }
    }

    internal void ClearPowder()
    {
        if (stopped) return;
        worker!.Invoke(() =>
        {
            if (fast) Render();
        });
    }

    private void Shutdown(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        ui.ShutdownStarted -= Shutdown;
        stopped = true;
        if (worker == null || worker.HasShutdownStarted) return;
        worker.Invoke(() =>
        {
            fast = false;
            clock?.Stop();
            layer?.Dispose();
            layer = null;
            worker.BeginInvokeShutdown(DispatcherPriority.Send);
        });
    }
}
