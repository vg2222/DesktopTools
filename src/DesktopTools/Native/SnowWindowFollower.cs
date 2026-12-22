using System.Runtime.InteropServices;

namespace DesktopTools.Native;

// Shared, out-of-context geometry notifications for all monitors.
internal static class SnowWindowFollower
{
    private delegate void WindowEvent(nint hook, uint type, nint hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint first, uint last, nint module,
        WindowEvent callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    private const uint LocationChange = 0x800B, MoveStart = 0x000A, MoveEnd = 0x000B,
        MinimizeStart = 0x0016, MinimizeEnd = 0x0017;
    private static readonly WindowEvent callback = OnLocation;
    [ThreadStatic] private static nint hook, moveHook, minimizeHook;
    [ThreadStatic] private static Action<nint>? subscribers;
    [field: ThreadStatic] internal static event Action<nint, bool>? DragChanged;
    [field: ThreadStatic] internal static event Action<nint, bool>? MinimizeChanged;

    internal static event Action<nint> Moved
    {
        add
        {
            if (subscribers == null)
            {
                hook = SetWinEventHook(LocationChange, LocationChange, 0, callback, 0, 0, 0);
                moveHook = SetWinEventHook(MoveStart, MoveEnd, 0, callback, 0, 0, 0);
                minimizeHook = SetWinEventHook(MinimizeStart, MinimizeEnd, 0, callback, 0, 0, 0);
            }
            subscribers += value;
        }
        remove
        {
            subscribers -= value;
            if (subscribers != null) return;
            if (hook != 0) UnhookWinEvent(hook);
            if (moveHook != 0) UnhookWinEvent(moveHook);
            if (minimizeHook != 0) UnhookWinEvent(minimizeHook);
            hook = moveHook = minimizeHook = 0;
        }
    }

    private static void OnLocation(nint h, uint type, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (hwnd == 0 || h == 0) return;
        if (h == hook && obj == 0 && child == 0) subscribers?.Invoke(hwnd);
        else if (h == moveHook) DragChanged?.Invoke(hwnd, type == MoveStart);
        else if (h == minimizeHook) MinimizeChanged?.Invoke(hwnd, type == MinimizeStart);
    }
}
