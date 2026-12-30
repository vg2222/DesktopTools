using System.Threading;

namespace DesktopTools.Native;

internal static class ApplicationInstance
{
    // Keep this name compatible with already installed versions. The lifetime
    // of the handle is the signal, so no thread needs to wait on the mutex.
    internal const string Name = @"Local\DesktopTools.App";

    internal static Mutex? TryReserve(string name = Name)
    {
        var handle = new Mutex(false, name, out bool created);
        if (created) return handle;
        handle.Dispose();
        return null;
    }
}
