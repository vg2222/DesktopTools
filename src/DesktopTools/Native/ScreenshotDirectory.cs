using System.Runtime.InteropServices;
using DesktopTools.Core;

namespace DesktopTools.Native;

internal static class ScreenshotDirectory
{
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);

    internal static string Resolve(string? chosen)
    {
        if (!string.IsNullOrWhiteSpace(chosen)) return chosen;
        var id = new Guid("b7bede81-df94-4682-a7d8-57a52620b86f");
        // KF_FLAG_DONT_VERIFY: a fresh account may not have created Screenshots yet.
        int hr = SHGetKnownFolderPath(in id, 0x4000, 0, out var path);
        try
        {
            return CaptureAutoSave.ResolveDirectory(null,
                Environment.GetFolderPath(Environment.SpecialFolder.MyPictures, Environment.SpecialFolderOption.DoNotVerify),
                hr >= 0 ? Marshal.PtrToStringUni(path) : null);
        }
        finally { Marshal.FreeCoTaskMem(path); }
    }
}
