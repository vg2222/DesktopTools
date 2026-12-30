using System.IO;

namespace DesktopTools.Core;

// Use the image name across restarts, installs and versioned app folders.
// Neither the executable path nor any window titles belong in preferences.
internal static class SnowAppNames
{
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

    internal static string? Parse(string? value, bool allowBareName = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var name = Path.GetFileName(value.Trim().Trim('"'));
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        else if (!allowBareName || name.Contains('.')) return null;
        if (name.Length is 0 or > 251 || name.Trim() != name || name.EndsWith('.') ||
            name.IndexOfAny(Invalid) >= 0) return null;
        return name + ".exe";
    }

    internal static string[] Normalize(IEnumerable<string>? names) =>
        (names ?? []).Select(name => Parse(name)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}
