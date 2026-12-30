using DesktopTools.Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace DesktopTools.Native;

// Shared by the display overlays on their UI thread. Only the foreground
// process is queried during playback. The app picker takes a separate snapshot.
internal sealed class SnowAppFilter
{
    private nint lastWindow;
    private uint lastProcess;
    private string[]? lastNames;
    private bool excluded;

    internal bool Pauses(nint active, nint overlay, string[] names)
    {
        if (names.Length == 0 || active == 0) return false;
        if (NativeMethods.GetWindowThreadProcessId(active, out uint pid) == 0 || pid == 0) return false;
        if (active != lastWindow || pid != lastProcess || names != lastNames)
        {
            lastWindow = active;
            lastProcess = pid;
            lastNames = names;
            string name = Path.GetFileName(NativeWindowService.ProcessImagePath(pid));
            excluded = name.Length != 0 && names.Contains(name, StringComparer.OrdinalIgnoreCase);
        }
        if (!excluded || NativeMethods.IsIconic(active) || !NativeMethods.IsWindowVisible(active)) return false;
        // Re-evaluate the monitor even if the foreground HWND hasn't changed.
        nint display = NativeMethods.MonitorFromWindow(active, 0);
        return display != 0 && display == NativeMethods.MonitorFromWindow(overlay, 0);
    }

    internal static SnowApp[] RunningApps(bool ownProcessOnly = false)
    {
        var windows = new Dictionary<uint, (nint Handle, long Area)>();
        var buffer = new char[128];
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            const int toolWindow = 0x80, noActivate = 0x08000000;
            if (!NativeMethods.IsWindowVisible(hwnd) ||
                (NativeMethods.GetWindowLongPtr(hwnd, -20).ToInt64() & (toolWindow | noActivate)) != 0 ||
                NativeMethods.DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                return true;
            int length = NativeMethods.GetClassName(hwnd, buffer, buffer.Length);
            if (new string(buffer, 0, length) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                return true;
            if (NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == 0 ||
                (ownProcessOnly && pid != Environment.ProcessId) ||
                !NativeMethods.GetWindowRect(hwnd, out var r)) return true;
            long area = NativeMethods.IsIconic(hwnd) ? 0 : (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (!windows.TryGetValue(pid, out var old) || old.Area < area) windows[pid] = (hwnd, area);
            return true;
        }, 0);
        var apps = new Dictionary<string, SnowApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pid, window) in windows.OrderByDescending(w => w.Value.Area))
        {
            string path = NativeWindowService.ProcessImagePath(pid);
            if (SnowAppNames.Parse(path) is { } name)
                apps.TryAdd(name, new SnowApp(name, window.Handle, pid, path));
        }
        return apps.Values.OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}

// Paths and live window handles are scoped to this visit to the picker.
internal sealed record SnowApp(string Name, nint Handle = 0, uint ProcessId = 0, string? ImagePath = null)
{
    internal (string Label, BitmapSource? Icon) ReadDetails()
    {
        string label = Path.GetFileNameWithoutExtension(Name);
        if (string.IsNullOrEmpty(ImagePath) || ImagePath.StartsWith(@"\\", StringComparison.Ordinal)) return (label, null);
        try
        {
            var file = FileVersionInfo.GetVersionInfo(ImagePath);
            string? description = file.FileDescription?.Trim();
            if (!string.IsNullOrEmpty(description)) label = description;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(ImagePath);
            if (icon != null)
            {
                var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
                    BitmapSizeOptions.FromWidthAndHeight(32, 32));
                source.Freeze();
                return (label, source);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.ExternalException) { }
        return (label, null);
    }
}
