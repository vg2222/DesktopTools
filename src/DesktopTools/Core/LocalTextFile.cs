using System.IO;
using System.Text;

namespace DesktopTools.Core;

/// <summary>Strict, bounded text I/O. Only the editor buffer uses Windows line endings.</summary>
internal sealed class LocalTextFile
{
    internal const int MaxBytes = 1024 * 1024;
    internal string Text { get; private set; } = "";
    internal string? FileName { get; private set; }
    private Encoding encoding = new UTF8Encoding(false, true);
    private string newline = "\r\n";
    internal string EncodingName => encoding.WebName.ToUpperInvariant();
    internal string LineEnding => newline switch { "\r\n" => "CRLF", "\r" => "CR", _ => "LF" };
    private byte[] original = [];

    internal static bool IsSupported(string path)
    {
        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path.AsSpan(2).Contains(':') || Path.GetExtension(path).ToLowerInvariant() is not (".txt" or ".md" or ".log"))
            return false;
        if (new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable)) return false;
        var full = Path.GetFullPath(path);
        // Check each parent before querying its children: a junction can redirect even a metadata lookup.
        for (int end = full.IndexOf(Path.DirectorySeparatorChar, 3); end >= 0; end = full.IndexOf(Path.DirectorySeparatorChar, end + 1))
        {
            var parent = new DirectoryInfo(full[..end]);
            if (!parent.Exists || parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        }
        try { return (File.GetAttributes(full) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == 0; }
        catch (FileNotFoundException) { return true; } // A new Save As destination.
    }

    private static byte[] ReadBytes(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxBytes) throw new InvalidDataException();
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static string? Fingerprint(string path)
    {
        try
        {
            return IsSupported(path) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ReadBytes(path))) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        { return null; }
    }

    internal static bool NeedsSourceWarning(string path)
    {
        try
        {
            if (!IsSupported(path)) return true;
            var zone = Encoding.UTF8.GetString(ReadBytes(path + ":Zone.Identifier"));
            foreach (var line in zone.Split('\n'))
            {
                var parts = line.Split('=', 2);
                if (parts.Length == 2 && parts[0].Trim().Equals("ZoneId", StringComparison.OrdinalIgnoreCase))
                    return !int.TryParse(parts[1], out int id) || id is < 0 or >= 3;
            }
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        { return true; }
    }

    internal static LocalTextFile Read(string path)
    {
        if (!IsSupported(path)) throw new InvalidDataException();
        path = Path.GetFullPath(path);
        var file = new LocalTextFile { FileName = path, original = ReadBytes(path) };
        foreach (var encoding in new Encoding[] { new UTF8Encoding(true, true),
            new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true) })
        {
            if (!file.original.AsSpan().StartsWith(encoding.Preamble)) continue;
            file.encoding = encoding;
            break;
        }
        string text;
        try { text = file.encoding.GetString(file.original.AsSpan(file.encoding.Preamble.Length)); }
        catch (DecoderFallbackException e) { throw new InvalidDataException(null, e); }
        if (text.Contains('\0')) throw new InvalidDataException();
        file.newline = text.Contains("\r\n") ? "\r\n" : text.Contains('\n') ? "\n" : text.Contains('\r') ? "\r" : "\r\n";
        // Mixed endings cannot be round-tripped reliably through the WPF editor.
        if (text.Replace(file.newline, "").AsSpan().ContainsAny('\r', '\n')) throw new InvalidDataException();
        file.Text = text.Replace(file.newline, "\r\n");
        return file;
    }

    internal void Save(string path, string text)
    {
        if (!IsSupported(path) || text.Contains('\0') || text.Length > MaxBytes * 2) throw new InvalidDataException();
        path = Path.GetFullPath(path);
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", newline);
        if (encoding.GetByteCount(normalized) + encoding.Preamble.Length > MaxBytes) throw new InvalidDataException();
        byte[] bytes = [.. encoding.Preamble, .. encoding.GetBytes(normalized)];
        bool sameFile = string.Equals(FileName, path, StringComparison.OrdinalIgnoreCase);
        string temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
        {
            try { stream.Write(bytes); stream.Flush(true); }
            catch { stream.Dispose(); File.Delete(temp); throw; }
        }
        try
        {
            // Replace preserves the destination's named streams. Keep the download marker on copies too.
            if (!sameFile && FileName != null)
            {
                try
                {
                    var zone = ReadBytes(FileName + ":Zone.Identifier");
                    File.WriteAllBytes(temp + ":Zone.Identifier", zone);
                }
                catch (FileNotFoundException) { }
            }
            // Check as late as possible, including edits made while we wrote the temporary copy.
            if (sameFile && !original.AsSpan().SequenceEqual(ReadBytes(path))) throw new IOException();
            if (sameFile || File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { File.Delete(temp); }
        FileName = path;
        original = bytes;
        Text = text;
    }
}
