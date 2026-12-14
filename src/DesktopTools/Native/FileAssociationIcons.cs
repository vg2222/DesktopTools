using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace DesktopTools.Native;

internal static class FileAssociationIcons
{
    private const uint FileAttributeNormal = 0x80;
    private const uint UseFileAttributes = 0x10;
    private const uint Icon = 0x100;
    private const uint SystemIconIndex = 0x4000;

    internal static Task<Dictionary<string, BitmapSource?>> ReadAsync(string[] extensions)
    {
        var result = new TaskCompletionSource<Dictionary<string, BitmapSource?>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try
            {
                Marshal.ThrowExceptionForHR(CoInitializeEx(0, 2)); // COINIT_APARTMENTTHREADED
                try
                {
                    var genericIndex = SHGetFileInfo("DesktopTools", FileAttributeNormal, out var generic,
                        (uint)Marshal.SizeOf<ShellFileInfo>(), UseFileAttributes | SystemIconIndex) != 0 ? (int?)generic.IconIndex : null;
                    result.SetResult(extensions.ToDictionary(extension => extension, extension => Read(extension, genericIndex), StringComparer.OrdinalIgnoreCase));
                }
                finally { CoUninitialize(); }
            }
            catch (Exception ex) { result.SetException(ex); }
        }) { IsBackground = true, Name = "File Shelf shell icons" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
        return result.Task;
    }

    private static BitmapSource? Read(string extension, int? genericIndex)
    {
        // The shell looks up the file type using only the extension.
        nint result = SHGetFileInfo(extension, FileAttributeNormal, out var info,
            (uint)Marshal.SizeOf<ShellFileInfo>(), UseFileAttributes | Icon);
        if (info.Icon == 0) return null;
        try
        {
            if (result == 0 || info.IconIndex == genericIndex) return null;
            var source = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or ExternalException) { return null; }
        finally { DestroyIcon(info.Icon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public nint Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(nint reserved, uint flags);

    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();
}
