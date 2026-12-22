using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

// Exercise the real staging/backup/rollback transaction without touching host
// registration, shortcuts, running processes, or existing application folders.
internal static class PackageCycle
{
    internal static void Run(Type program, string oldZip, string newZip, string uninstaller)
    {
        var replace = program.GetMethod("ReplaceApplicationFiles", BindingFlags.NonPublic | BindingFlags.Static)!;
        var root = Directory.CreateTempSubdirectory("DesktopTools-cycle-");
        var target = Path.Combine(root.FullName, "Application");
        var settings = Path.Combine(root.FullName, "settings.json");
        string payload = Path.Combine(target, "DesktopTools.dll");
        string marker = Path.Combine(target, "VERSION.txt");
        static string Hash(Stream stream) { using (stream) return Convert.ToHexString(SHA256.HashData(stream)); }
        static string Expected(string zip)
        {
            using var archive = ZipFile.OpenRead(zip);
            return Hash(archive.Entries.Single(entry => entry.Name == "DesktopTools.dll").Open());
        }
        void Apply(string path, string version, bool fail = false)
        {
            Func<Stream> package = () => File.OpenRead(path);
            Func<Stream> removal = () => File.OpenRead(uninstaller);
            Action metadata = () => { if (fail) throw new IOException("Simulated registration failure"); };
            Action<List<(string, Action)>> rollback = _ => { };
            replace.Invoke(null, [target, Directory.Exists(target) ? target : null, version,
                new Progress<(int, string)>(), package, removal, metadata, rollback]);
        }
        void Verify(string version, string hash)
        {
            if (File.ReadAllText(marker) != version || Hash(File.OpenRead(payload)) != hash ||
                !File.Exists(Path.Combine(target, "DesktopTools.exe")) ||
                Hash(File.OpenRead(Path.Combine(target, "Uninstall.exe"))) != Hash(File.OpenRead(uninstaller)) ||
                File.ReadAllText(settings) != "{}" || root.GetDirectories().Length != 1)
                throw new InvalidDataException("Package transaction or cleanup mismatch");
        }
        try
        {
            File.WriteAllText(settings, "{}");
            string oldHash = Expected(oldZip), newHash = Expected(newZip);
            if (oldHash == newHash) throw new InvalidDataException("Expected different app builds");
            Apply(oldZip, "2.0.0"); Verify("2.0.0", oldHash);
            Console.WriteLine("PASS isolated 2.0.0 file installation");
            try { Apply(newZip, "2.1.0", true); throw new Exception("Missing simulated failure"); }
            catch (TargetInvocationException ex) when (ex.InnerException is IOException { Message: "Simulated registration failure" }) { }
            Verify("2.0.0", oldHash);
            Console.WriteLine("PASS failed replacement rolls back to original payload");
            Apply(newZip, "2.1.0"); Verify("2.1.0", newHash);
            Console.WriteLine("PASS isolated upgrade to 2.1.0");
            File.Delete(payload);
            Apply(newZip, "2.1.0"); Verify("2.1.0", newHash);
            Console.WriteLine("PASS same-version repair restores missing DLL");
            program.GetMethod("CheckInstalledTarget", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [target]);
            program.GetMethod("DeleteInstalledTarget", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [target]);
            if (Directory.Exists(target) || File.ReadAllText(settings) != "{}")
                throw new InvalidDataException("Uninstall retained the application or removed user settings");
            Console.WriteLine("PASS isolated removal of repaired payload with settings preserved");
        }
        finally
        {
            program.GetMethod("DeleteDirectoryTreeNoFollow", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [root.FullName]);
        }
    }
}
