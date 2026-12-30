using System.IO;

namespace DesktopTools.Core;

/// <summary>Finish writing a sibling file before making it visible at the chosen destination.</summary>
internal static class FileExport
{
    internal static void Write(string path, Action<Stream> encode, bool overwrite)
    {
        path = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(path)!, $".desktoptools-{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream) encode(stream);
            File.Move(temporary, path, overwrite);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
