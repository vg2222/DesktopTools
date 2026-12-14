using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

internal static class PortableUpdateChecks
{
    internal static void Run(Type program)
    {
        var replace = program.GetMethod("ReplaceApplicationFiles", BindingFlags.NonPublic | BindingFlags.Static)!;
        var root = Directory.CreateTempSubdirectory("DesktopTools-portable-test-");
        string target = Path.Combine(root.FullName, "Portable"), next = Path.Combine(root.FullName, "DesktopTools-win-x64");
        string zip = Path.Combine(root.FullName, "update.zip");
        static void Package(string path, string version)
        {
            Directory.CreateDirectory(path);
            var inventory = new Dictionary<string, string>();
            foreach (var name in new[] { "DesktopTools.exe", "DesktopTools.dll", "DesktopTools.runtimeconfig.json", @"Assets\sample.txt" })
            {
                string file = Path.Combine(path, name);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, version);
                inventory[name] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
            }
            File.WriteAllText(Path.Combine(path, "DesktopTools.portable.json"), JsonSerializer.Serialize(inventory));
        }
        void Apply(bool fail = false)
        {
            Func<Stream> payload = () => File.OpenRead(zip);
            Action commit = () => { if (fail) throw new IOException("Rollback test"); };
            Action<List<(string, Action)>> rollback = _ => { };
            replace.Invoke(null, [target, target, "2.0.1", new Progress<(int, string)>(), payload, null, commit, rollback]);
        }
        void Verify(string version)
        {
            if (File.ReadAllText(Path.Combine(target, "DesktopTools.exe")) != version ||
                File.ReadAllText(Path.Combine(target, "Assets", "sample.txt")) != version ||
                File.Exists(Path.Combine(target, "Uninstall.exe")) || File.Exists(Path.Combine(target, "VERSION.txt")) ||
                root.GetDirectories().Length != 2) throw new Exception("Portable transaction did not preserve the expected files");
        }
        try
        {
            Package(target, "old"); Package(next, "new");
            ZipFile.CreateFromDirectory(next, zip, CompressionLevel.Fastest, true);
            string personal = Path.Combine(target, "notes.txt");
            File.WriteAllText(personal, "keep");
            try { Apply(); throw new Exception("Mixed folder accepted"); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
            Verify("old");
            if (File.ReadAllText(personal) != "keep") throw new Exception("Personal file was changed");
            File.Delete(personal);
            string asset = Path.Combine(target, "Assets", "sample.txt");
            File.WriteAllText(asset, "modified");
            try { Apply(); throw new Exception("Modified file accepted"); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { }
            if (File.ReadAllText(asset) != "modified") throw new Exception("Modified file was lost");
            File.WriteAllText(asset, "old");
            try { Apply(true); throw new Exception("Unexpected success"); }
            catch (TargetInvocationException e) when (e.InnerException is IOException { Message: "Rollback test" }) { }
            Verify("old");
            Apply(); Verify("new");
            Console.WriteLine("PASS portable update, preservation of personal files and rollback");
        }
        finally { root.Delete(true); }
    }
}
