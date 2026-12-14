using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace DesktopTools.Updates;

// Walk the actual tree. Inventory keys are only compared, never used as paths.
// A mixed folder or a modified file requires a manual update to avoid data loss.
internal static class PortablePackage
{
    internal const string Inventory = "DesktopTools.portable.json";
    internal const string ManualUpdate = "This folder contains extra or changed files. Extract the latest portable ZIP into a new folder to update safely.";

    internal static void Validate(string folder)
    {
        var root = new DirectoryInfo(folder);
        var inventory = new FileInfo(Path.Combine(folder, Inventory));
        if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            !inventory.Exists || inventory.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            inventory.Length is <= 0 or > 4194304)
            throw new InvalidDataException(ManualUpdate);
        using var input = inventory.OpenRead();
        var files = JsonSerializer.Deserialize<Dictionary<string, string>>(input);
        if (files == null || !files.ContainsKey("DesktopTools.exe") || !files.ContainsKey("DesktopTools.dll") ||
            !files.ContainsKey("DesktopTools.runtimeconfig.json") || files.ContainsKey("Uninstall.exe"))
            throw new InvalidDataException(ManualUpdate);

        void Visit(DirectoryInfo directory)
        {
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException(ManualUpdate);
                if (entry is DirectoryInfo child)
                {
                    int before = files.Count;
                    Visit(child);
                    if (before == files.Count) throw new InvalidDataException(ManualUpdate);
                    continue;
                }
                var relative = Path.GetRelativePath(root.FullName, entry.FullName);
                if (relative == Inventory) continue;
                if (!files.Remove(relative, out string? expected)) throw new InvalidDataException(ManualUpdate);
                using var file = File.OpenRead(entry.FullName);
                if (!string.Equals(Convert.ToHexString(SHA256.HashData(file)), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException(ManualUpdate);
            }
        }
        Visit(root);
        if (files.Count != 0) throw new InvalidDataException(ManualUpdate);
    }
}
