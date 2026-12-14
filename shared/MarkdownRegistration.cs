using System;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace DesktopTools.Native;

// Advertise a handler, never write Windows' protected UserChoice or the .md default value.
internal static class MarkdownRegistration
{
    private const string Id = "DesktopTools.Markdown";
    private const string Classes = @"Software\Classes\";
    private const string Options = Classes + @".md\OpenWithProgids";
    private const string Apps = @"Software\RegisteredApplications";
    private const string Capabilities = @"Software\DesktopTools\Capabilities";
    internal static string Command(string exe) => $"\"{exe}\" \"%1\"";

    internal static string? RegisteredExecutable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Classes + Id + @"\shell\open\command");
        if (key?.GetValue("") is not string command || !command.StartsWith("\"", StringComparison.Ordinal)) return null;
        int end = command.IndexOf('"', 1);
        if (end < 2) return null;
        string exe = command[1..end];
        return command == Command(exe) && System.IO.Path.IsPathFullyQualified(exe) &&
            string.Equals(System.IO.Path.GetFileName(exe), "DesktopTools.exe", StringComparison.OrdinalIgnoreCase) ? exe : null;
    }

    internal static void Register(string exe) => RegisterAt(Registry.CurrentUser, exe);

    internal static void RegisterAt(RegistryKey root, string exe)
    {
        using var type = root.CreateSubKey(Classes + Id);
        type.SetValue("", "DesktopTools Markdown");
        using (var icon = type.CreateSubKey("DefaultIcon")) icon.SetValue("", $"\"{exe}\",0");
        using (var command = type.CreateSubKey(@"shell\open\command")) command.SetValue("", Command(exe));
        using (var options = root.CreateSubKey(Options)) options.SetValue(Id, Array.Empty<byte>(), RegistryValueKind.None);
        using var capabilities = root.CreateSubKey(Capabilities);
        capabilities.SetValue("ApplicationName", "DesktopTools");
        capabilities.SetValue("ApplicationDescription", "DesktopTools Markdown");
        using (var types = capabilities.CreateSubKey("FileAssociations")) types.SetValue(".md", Id);
        using var apps = root.CreateSubKey(Apps);
        apps.SetValue("DesktopTools", Capabilities);
        NotifyExplorer(root);
    }

    internal static void Unregister(string exe) => UnregisterAt(Registry.CurrentUser, exe);

    internal static void UnregisterAt(RegistryKey root, string exe)
    {
        using (var command = root.OpenSubKey(Classes + Id + @"\shell\open\command"))
            if (!string.Equals(command?.GetValue("") as string, Command(exe), StringComparison.OrdinalIgnoreCase)) return;
        using (var options = root.OpenSubKey(Options, true)) options?.DeleteValue(Id, false);
        using (var apps = root.OpenSubKey(Apps, true))
            if (apps?.GetValue("DesktopTools") as string == Capabilities) apps.DeleteValue("DesktopTools", false);
        root.DeleteSubKeyTree(Capabilities, false);
        root.DeleteSubKeyTree(Classes + Id, false);
        const string app = Classes + @"Applications\DesktopTools.exe";
        using (var command = root.OpenSubKey(app + @"\shell\open\command"))
            if (string.Equals(command?.GetValue("") as string, Command(exe), StringComparison.OrdinalIgnoreCase))
                root.DeleteSubKeyTree(app, false);
        NotifyExplorer(root);
    }

    private static void NotifyExplorer(RegistryKey root)
    {
        if (root == Registry.CurrentUser)
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
