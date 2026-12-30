using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace DesktopTools.Native;

// Shared, out-of-context geometry notifications for all monitors.
internal static class SnowWindowFollower
{
    private delegate void WindowEvent(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module,
        WindowEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    private const uint LocationChange = 0x800B, MoveStart = 0x000A, MoveEnd = 0x000B,
        MinimizeStart = 0x0016, MinimizeEnd = 0x0017, Destroy = 0x8001, Show = 0x8002, Hide = 0x8003;
    [ThreadStatic] private static Listener? listener;
    [ThreadStatic] private static Action<nint>? subscribers;
    [field: ThreadStatic] internal static event Action<nint, bool>? DragChanged;
    [field: ThreadStatic] internal static event Action<nint, bool>? MinimizeChanged;
    [field: ThreadStatic] internal static event Action<nint, bool>? VisibilityChanged;
    internal static bool TrackingLocations => listener?.Tracking == true;
    internal static Dispatcher? StripDispatcher => listener?.Pump;
    // Both subscription and delivery happen on the hook thread. Only the
    // small native drag window may use this path, never a WPF visual.
    [field: ThreadStatic] internal static event Action<nint>? StripMoved;

    internal static event Action<nint> Moved
    {
        add
        {
            listener ??= new Listener();
            subscribers += value;
        }
        remove
        {
            subscribers -= value;
            if (subscribers != null) return;
            listener?.Dispose();
            listener = null;
        }
    }

    // Out-of-context WinEvents use the installing thread's message queue.
    // Sharing it with WPF makes input wait on every desktop location change,
    // even for events that are filtered out. Keep one pump for all displays.
    private sealed class Listener : IDisposable
    {
        private readonly Dispatcher owner = Dispatcher.CurrentDispatcher;
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Dispatcher? worker;
        private readonly object gate = new();
        private readonly HashSet<nint> moved = [];
        private List<(uint Type, nint Handle)> pending = [], batch = [];
        private bool scheduled;
        private volatile bool stopped, tracking;
        internal bool Tracking => tracking;
        internal Dispatcher? Pump => tracking && !stopped ? worker : null;

        internal Listener()
        {
            var thread = new Thread(Listen) { IsBackground = true, Name = "DesktopTools snow window events" };
            thread.Start();
            owner.ShutdownStarted += Shutdown;
            // A caller can move a window immediately after subscribing. Never
            // wait indefinitely on startup: the survey polls until hooks work.
            ready.Task.Wait(TimeSpan.FromMilliseconds(250));
        }

        private void Listen()
        {
            WindowEvent callback = Receive;
            var hooks = new nint[4];
            try
            {
                lock (gate)
                {
                    if (stopped) return;
                    worker = Dispatcher.CurrentDispatcher;
                }
                hooks[0] = SetWinEventHook(LocationChange, LocationChange, 0, callback, 0, 0, 0);
                hooks[1] = SetWinEventHook(MoveStart, MoveEnd, 0, callback, 0, 0, 0);
                hooks[2] = SetWinEventHook(MinimizeStart, MinimizeEnd, 0, callback, 0, 0, 0);
                hooks[3] = SetWinEventHook(Destroy, Hide, 0, callback, 0, 0, 0);
                tracking = hooks[0] != 0;
                ready.TrySetResult();
                Dispatcher.Run();
            }
            finally
            {
                tracking = false;
                ready.TrySetResult();
                foreach (var hook in hooks)
                    if (hook != 0) UnhookWinEvent(hook);
                GC.KeepAlive(callback);
            }
        }

        private void Receive(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time)
        {
            if (stopped || hwnd == 0 || hook == 0 || (type >= Destroy && (obj != 0 || child != 0))) return;
            if (type == LocationChange) StripMoved?.Invoke(hwnd);
            // The desktop's own transparent layers also emit location events.
            if (type is LocationChange or Show &&
                ((NativeMethods.GetWindowLongPtr(hwnd, -20).ToInt64() & 0x20) != 0 ||
                 (NativeMethods.GetWindowLongPtr(hwnd, -16).ToInt64() & 0x40000000) != 0)) return;
            lock (gate)
            {
                if (type == LocationChange && (moved.Count >= 128 || !moved.Add(hwnd))) return;
                if (pending.Count >= 256 && type >= Destroy) return;
                pending.Add((type, hwnd));
                if (scheduled) return;
                scheduled = true;
            }
            owner.InvokeAsync(Deliver, DispatcherPriority.Render);
        }

        private void Deliver()
        {
            lock (gate)
            {
                (pending, batch) = (batch, pending);
                moved.Clear();
            }
            try
            {
                foreach (var (type, hwnd) in batch)
                {
                    if (stopped) break;
                    if (type == LocationChange) subscribers?.Invoke(hwnd);
                    else if (type is MoveStart or MoveEnd) DragChanged?.Invoke(hwnd, type == MoveStart);
                    else if (type is MinimizeStart or MinimizeEnd) MinimizeChanged?.Invoke(hwnd, type == MinimizeStart);
                    else VisibilityChanged?.Invoke(hwnd, type == Show);
                }
            }
            finally
            {
                batch.Clear();
                // Post only after the previous invocation has fully unwound.
                // A nested dispatcher frame must never reenter this batch.
                lock (gate)
                {
                    scheduled = !stopped && pending.Count != 0;
                    // Under a sustained external drag, let pending pointer
                    // messages and physics run between successive batches.
                    if (scheduled) owner.InvokeAsync(Deliver, DispatcherPriority.Input);
                }
            }
        }

        private void Shutdown(object? sender, EventArgs args) => Dispose();

        public void Dispose()
        {
            if (stopped) return;
            owner.ShutdownStarted -= Shutdown;
            lock (gate)
            {
                stopped = true;
                worker?.BeginInvokeShutdown(DispatcherPriority.Send);
            }
        }
    }
}
