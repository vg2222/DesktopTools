using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using DesktopTools.Localization;

namespace DesktopTools.Core;

/// <summary>
/// Moves settings, shortcuts, notes and data from earlier versions between computers as one zip file. Nothing leaves the PC:
/// the user saves the archive wherever they like. Import validates everything first and keeps a backup of what it replaces.
/// </summary>
public static class PortableData
{
    public const string Format = "desktoptools-portable-data";
    public const int FormatVersion = 1;
    private const long MaximumTotalBytes = 64L * 1024 * 1024;
    private const int MaximumEntries = 5000;
    // Keep the original file and manifest names so older backups still round-trip.
    private static readonly string[] Files = ["settings.json", "automation.json"];
    private static readonly string[] Folders = ["notes", "profiles"];

    public sealed record Summary(string AppVersion, DateTime CreatedUtc, int Notes, int Profiles, bool HasSettings, bool HasAutomation)
    {
        public bool HasLegacyData => HasAutomation || Profiles > 0;
    }

    public static Summary Export(string dataRoot, string zipPath, string appVersion, bool overwrite = false)
    {
        if (!overwrite && File.Exists(zipPath)) throw new IOException("An archive with this name already exists.");
        string temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(zipPath))!, $".desktoptools-{Guid.NewGuid():N}.tmp");
        int notes = 0, profiles = 0; bool settings = false, automation = false;
        try
        {
            using (var zip = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                foreach (string name in Files)
                {
                    string path = Path.Combine(dataRoot, name);
                    if (!File.Exists(path)) continue;
                    zip.CreateEntryFromFile(path, name, CompressionLevel.Optimal);
                    if (name == "settings.json") settings = true; else automation = true;
                }
                foreach (string folder in Folders)
                {
                    string root = Path.Combine(dataRoot, folder);
                    if (!Directory.Exists(root)) continue;
                    foreach (string path in ManagedFiles(root))
                    {
                        zip.CreateEntryFromFile(path, folder + "/" + Path.GetFileName(path), CompressionLevel.Optimal);
                        if (folder == "notes") notes++; else profiles++;
                    }
                }
                var manifest = zip.CreateEntry("manifest.json");
                using var writer = new StreamWriter(manifest.Open());
                writer.Write(JsonSerializer.Serialize(new { format = Format, version = FormatVersion, appVersion, createdUtc = DateTime.UtcNow, notes, profiles, settings, automation },
                    new JsonSerializerOptions { WriteIndented = true }));
            }
            // A failed export must never discard a previous, usable backup.
            if (overwrite) Validate(temporary);
            File.Move(temporary, zipPath, overwrite);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return new Summary(appVersion, DateTime.UtcNow, notes, profiles, settings, automation);
    }

    /// <summary>Checks an archive without changing anything. Throws <see cref="InvalidDataException"/> with a readable reason.</summary>
    public static Summary Validate(string zipPath) => ReadArchive(zipPath, null);

    private static Summary ReadArchive(string zipPath, string? staging)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            if (zip.Entries.Count > MaximumEntries) throw new InvalidDataException("The archive has too many files.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0; int notes = 0, profiles = 0; bool settings = false, automation = false, manifestFound = false;
            string appVersion = "unknown"; DateTime created = default;
            foreach (var entry in zip.Entries)
            {
                if (entry.Length > MaximumTotalBytes - total) throw new InvalidDataException("The archive is larger than DesktopTools data can be.");
                total += entry.Length;
                string name = entry.FullName;
                if (name.EndsWith('/')) continue;
                if (!IsAllowedName(name) || !names.Add(name)) throw new InvalidDataException("The archive contains a file DesktopTools does not use: " + Shorten(name));
                using var stream = entry.Open();
                using var document = JsonDocument.Parse(stream);
                var root = document.RootElement;
                if (name == "manifest.json")
                {
                    if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format) ||
                        format.ValueKind != JsonValueKind.String || format.GetString() != Format ||
                        !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
                        !version.TryGetInt32(out int number) || number < 1)
                        throw new InvalidDataException("This is not a DesktopTools data archive.");
                    if (number > FormatVersion) throw new InvalidDataException("This archive was made by a newer DesktopTools. Update the app and try again.");
                    manifestFound = true;
                    if (root.TryGetProperty("appVersion", out var app))
                        appVersion = app.ValueKind == JsonValueKind.String ? app.GetString()! : throw new JsonException();
                    if (root.TryGetProperty("createdUtc", out var date))
                        created = date.ValueKind == JsonValueKind.String && date.TryGetDateTime(out var parsed) ? parsed.ToUniversalTime() : throw new JsonException();
                    continue;
                }
                if (name == "settings.json")
                {
                    _ = SettingsStore.ReadDocument(root);
                    settings = true;
                }
                else if (name == "automation.json") automation = true;
                else if (name.StartsWith("notes/", StringComparison.Ordinal))
                {
                    if (name.Equals("notes/notes.json", StringComparison.OrdinalIgnoreCase))
                    {
                        if (entry.Length > Extras.NotesStore.MaximumFileBytes) throw new JsonException();
                        _ = Extras.NotesStore.ReadDocument(root);
                    }
                    notes++;
                }
                else profiles++;

                if (staging != null)
                {
                    // Extract from the very same open ZIP we validated, before touching live files.
                    string target = Path.GetFullPath(Path.Combine(staging, name));
                    if (!target.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Unsafe path in archive.");
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, false);
                }
            }
            if (!manifestFound) throw new InvalidDataException("This is not a DesktopTools data archive.");
            if (!settings && !automation && notes == 0 && profiles == 0) throw new InvalidDataException("The archive contains no DesktopTools data.");
            return new Summary(appVersion, created, notes, profiles, settings, automation);
        }
        catch (JsonException) { throw new InvalidDataException("A file in the archive is damaged."); }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new InvalidDataException("The archive could not be read: " + ex.Message); }
    }

    /// <summary>Replaces the data in <paramref name="dataRoot"/>. Run while the app is not using the files. Returns the backup archive path.</summary>
    public static string Import(string zipPath, string dataRoot)
    {
        dataRoot = Path.GetFullPath(dataRoot);
        string transaction = Path.Combine(dataRoot, $"import-staging-{Guid.NewGuid():N}");
        string staging = Path.Combine(transaction, "incoming");
        string previous = Path.Combine(transaction, "previous");
        bool keepRecovery = false;
        try
        {
            ReadArchive(zipPath, staging);
            string backups = Directory.CreateDirectory(Path.Combine(dataRoot, "backups")).FullName;
            if ((File.GetAttributes(backups) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(L.T("DesktopTools cannot use a linked folder for this operation. Choose a local folder."));
            string backup = Path.Combine(backups, $"before-import-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");
            Export(dataRoot, backup, "backup");

            var moves = new Stack<(string Source, string Target)>();
            void Move(string source, string target)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(source, target);
                moves.Push((source, target));
            }
            try
            {
                // Move originals aside on the same volume. Leave unrelated files and recovery copies alone.
                foreach (string name in Files)
                {
                    string current = Path.Combine(dataRoot, name);
                    if (File.Exists(Path.Combine(staging, name)) && File.Exists(current))
                        Move(current, Path.Combine(previous, name));
                }
                foreach (string folder in Folders)
                {
                    string current = Path.Combine(dataRoot, folder);
                    if (!Directory.Exists(Path.Combine(staging, folder)) || !Directory.Exists(current)) continue;
                    foreach (string file in ManagedFiles(current).ToArray())
                        Move(file, Path.Combine(previous, folder, Path.GetFileName(file)));
                }
                foreach (string file in Directory.GetFiles(staging, "*", SearchOption.AllDirectories))
                    Move(file, Path.Combine(dataRoot, Path.GetRelativePath(staging, file)));
            }
            catch (Exception failure)
            {
                while (moves.TryPop(out var move))
                {
                    try { File.Move(move.Target, move.Source); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { keepRecovery = true; }
                }
                if (keepRecovery) throw new IOException(L.F($"Some files could not be restored. Recovery files are in {transaction}. The backup is at {backup}."), failure);
                throw;
            }
            PruneBackups(backups, Path.GetFullPath(zipPath), backup);
            return backup;
        }
        finally
        {
            if (!keepRecovery && Directory.Exists(transaction))
                try { Directory.Delete(transaction, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static IEnumerable<string> ManagedFiles(string directory)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException(L.T("DesktopTools cannot use a linked folder for this operation. Choose a local folder."));
        return Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
            .Where(file => !IsRecoveryFile(Path.GetFileName(file)) && (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0);
    }

    private static bool IsRecoveryFile(string name) => name.StartsWith("notes.damaged-", StringComparison.OrdinalIgnoreCase);

    private static void PruneBackups(string directory, string input, string backup)
    {
        try
        {
            var files = Directory.EnumerateFiles(directory, "before-import-*.zip")
                .Where(IsAutomaticBackup)
                .OrderByDescending(path => path.Equals(input, StringComparison.OrdinalIgnoreCase) || path.Equals(backup, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(File.GetLastWriteTimeUtc).Skip(3).ToArray();
            foreach (var path in files) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // Retention is best effort after commit.
    }

    private static bool IsAutomaticBackup(string path)
    {
        // The original names ended at the timestamp. New names include a unique suffix for rapid retries.
        string stem = Path.GetFileNameWithoutExtension(path);
        const string prefix = "before-import-";
        if (!stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var suffix = stem.AsSpan(prefix.Length);
        return (suffix.Length == 15 || (suffix.Length == 48 && suffix[15] == '-' && Guid.TryParseExact(suffix[16..], "N", out _))) &&
            DateTime.TryParseExact(suffix[..15], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    internal static bool IsAllowedName(string name)
    {
        if (name == "manifest.json" || Files.Contains(name)) return true;
        foreach (string folder in Folders)
        {
            if (!name.StartsWith(folder + "/", StringComparison.Ordinal)) continue;
            string leaf = name[(folder.Length + 1)..];
            return leaf.Length > 0 && leaf.Length <= 120 && leaf.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                leaf.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !leaf.Contains("..") && !IsRecoveryFile(leaf);
        }
        return false;
    }
    private static string Shorten(string name) => name.Length <= 60 ? name : name[..57] + "...";
}
