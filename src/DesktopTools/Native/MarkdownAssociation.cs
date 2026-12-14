using System.Runtime.InteropServices;
using System.Text;

namespace DesktopTools.Native;

internal static class MarkdownAssociation
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int AssocQueryStringW(uint flags, uint query, string association,
        string? verb, [Out] StringBuilder output, ref uint length);

    internal static bool IsDefault()
    {
        // Ask the shell for the effective open handler, including Open With
        // selections. A registered candidate alone is not a default.
        const uint executable = 2;
        var path = new StringBuilder(32768);
        uint length = (uint)path.Capacity;
        return AssocQueryStringW(0, executable, ".md", "open", path, ref length) == 0 &&
            string.Equals(Path.GetFileName(path.ToString()), "DesktopTools.exe", StringComparison.OrdinalIgnoreCase);
    }
}
