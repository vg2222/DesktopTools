using System.Diagnostics;
using System.IO;
using System.Reflection;
using DesktopTools.Updates;

namespace DesktopTools.Installer;

internal static partial class Program
{
    private static string PortableTarget(Process source)
    {
        string? executable = source.MainModule?.FileName;
        if (executable == null || !string.Equals(Path.GetFileName(executable), "DesktopTools.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The update must be started by DesktopTools.");
        string target = ValidatePath(Path.GetDirectoryName(executable)!);
        CheckPortableTarget(target);
        return target;
    }

    private static void CheckPortableTarget(string target)
    {
        ValidatePath(target);
        string? installed = GetRegisteredInstallDir();
        if (installed != null && (SameOrWithin(target, installed) || SameOrWithin(installed, target)))
            throw new InvalidOperationException("The portable folder overlaps an installed copy.");
        PortablePackage.Validate(target);
        var current = AssemblyName.GetAssemblyName(Path.Combine(target, "DesktopTools.dll"));
        if (current.Name != Product || DecideSetupMode(NormalizeVersion(current.Version), Version) != SetupMode.Update)
            throw new InvalidOperationException("A newer DesktopTools package is required.");
    }

    private static void RefreshPortable(string target, IProgress<(int, string)> progress)
    {
        CheckPortableTarget(target);
        CheckApplicationAvailable(target);
        ReplaceApplicationFiles(target, target, Version, progress,
            () => OpenResource("DesktopTools.Payload.zip"), null, () => { }, _ => { });
    }
}
