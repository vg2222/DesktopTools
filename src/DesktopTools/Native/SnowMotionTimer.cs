using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DesktopTools.Native;

// Use a local high-resolution timer only while particles or figures move.
// Changing the system timer resolution would also affect idle snowfall.
internal sealed class SnowMotionTimer : WaitHandle
{
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long due, int period, nint callback, nint state, bool resume);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateDCW(string driver, string device, nint output, nint initData);
    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(nint dc, int index);

    private RegisteredWaitHandle? registration;

    private SnowMotionTimer(SafeWaitHandle timer) => SafeWaitHandle = timer;

    internal static int Interval(MonitorInfo monitor)
    {
        var dc = CreateDCW("DISPLAY", monitor.Id, 0, 0);
        if (dc == 0) return 16;
        try
        {
            const int refreshRate = 116;
            int hz = GetDeviceCaps(dc, refreshRate);
            return hz < 30 ? 16 : Math.Clamp((int)Math.Round(1000d / hz), 8, 17);
        }
        finally { NativeMethods.DeleteDC(dc); }
    }

    internal static SnowMotionTimer? Start(int intervalMs, Action tick)
    {
        const uint highResolution = 2, synchronize = 0x100000, modifyState = 2;
        var handle = CreateWaitableTimerExW(0, 0, highResolution, synchronize | modifyState);
        long due = -intervalMs * TimeSpan.TicksPerMillisecond;
        if (handle.IsInvalid || !SetWaitableTimer(handle, due, intervalMs, 0, 0, false))
        {
            handle.Dispose();
            return null;
        }
        var timer = new SnowMotionTimer(handle);
        try
        {
            timer.registration = ThreadPool.RegisterWaitForSingleObject(timer,
                static (state, _) => ((Action)state!).Invoke(), tick, Timeout.Infinite, false);
            return timer;
        }
        catch
        {
            timer.Dispose();
            throw;
        }
    }

    protected override void Dispose(bool explicitDisposing)
    {
        if (explicitDisposing) registration?.Unregister(null);
        base.Dispose(explicitDisposing);
    }
}
