#if SETUP
using System.IO;
using System.Security.Cryptography;

namespace DesktopTools.Installer;

internal static partial class Program
{
    // Run in the published single-file host. Use the same embedded streams,
    // staging and rename operations as a fresh install, but no host metadata.
    private static void VerifyStaging(string uninstallHash)
    {
        var root = Directory.CreateTempSubdirectory("DesktopTools-package-");
        try
        {
            string target = Path.Combine(root.FullName, "Programs", Product);
            RunWhileAppClosed(@"Local\DesktopTools.Verify." + Guid.NewGuid().ToString("N"), () =>
            {
                CheckApplicationAvailable(null);
                ReplaceApplicationFiles(target, null, Version, new Progress<(int, string)>(),
                    () => OpenResource("DesktopTools.Payload.zip"),
                    () => OpenResource("DesktopTools.Uninstall.exe"),
                    () => { }, _ => { });
            });
            using var removal = File.OpenRead(Path.Combine(target, "Uninstall.exe"));
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(removal)), uninstallHash, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(Path.Combine(target, "DesktopTools.dll")) ||
                ReadInstalledVersionFromFolder(target) != Version)
                throw new InvalidDataException("Staged application files do not match the setup package.");
        }
        finally { DeleteDirectoryTreeNoFollow(root.FullName); }
    }
}
#endif
