using DesktopTools.Localization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DesktopTools.Extras;

public sealed class FloatingNote : System.ComponentModel.INotifyPropertyChanged
{
    public Guid Id { get; set; } = Guid.NewGuid();
    private string title = "";
    private string body = "";
    private string? attachedProcess;
    private string? attachedWindow;
    public string Title { get => title; set { if (title == value) return; title = value; PropertyChanged?.Invoke(this, new(nameof(Title))); } }
    public string Body { get => body; set { if (body == value) return; body = value; PropertyChanged?.Invoke(this, new(nameof(Body))); } }
    public string? AttachedProcess { get => attachedProcess; set { if (attachedProcess == value) return; attachedProcess = value; PropertyChanged?.Invoke(this, new(nameof(AttachedProcess))); } }
    public string? AttachedWindow { get => attachedWindow; set { if (attachedWindow == value) return; attachedWindow = value; PropertyChanged?.Invoke(this, new(nameof(AttachedWindow))); } }
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Bounded local notes storage. A failed read never permits overwriting unread data.</summary>
public sealed class NotesStore
{
    public const int MaximumNotes = 100;
    public const int MaximumTitleLength = 120;
    public const int MaximumBodyLength = 50000;
    internal const int MaximumFileBytes = 32 * 1024 * 1024;
    private readonly string directory;
    private readonly string path;
    private bool writable;
    public string? RecoveryMessage { get; private set; }
    private sealed class Document
    {
        public int Version { get; set; } = 1;
        public List<FloatingNote> Notes { get; set; } = new();
    }
    public NotesStore(string directory)
    {
        this.directory = directory;
        path = Path.Combine(directory, "notes.json");
    }
    public List<FloatingNote> Load()
    {
        writable = false;
        RecoveryMessage = null;
        try
        {
            if (new FileInfo(path).Length > MaximumFileBytes) throw new JsonException(L.T("Notes file exceeds the supported size."));
            var json = File.ReadAllText(path);
            using var parsed = JsonDocument.Parse(json);
            var notes = ReadDocument(parsed.RootElement);
            if (notes == null)
            { RecoveryMessage = L.T("Notes were saved by a newer version. The original file is unchanged; saving is disabled."); return new(); }
            writable = true;
            return notes;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        { writable = true; return new(); }
        catch (JsonException)
        {
            string backup = Path.Combine(directory, $"notes.damaged-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            try { File.Move(path, backup); writable = true; RecoveryMessage = L.F($"Unreadable notes were preserved at {backup}"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { RecoveryMessage = L.F($"Notes could not be backed up; saving is disabled. {ex.Message}"); }
            return new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { RecoveryMessage = L.F($"Notes could not be read; saving is disabled. {ex.Message}"); return new(); }
    }

    // The archive reader can check a collection without opening, moving or repairing any local files.
    internal static List<FloatingNote>? ReadDocument(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var version))
            throw new JsonException(L.T("Missing notes document fields."));
        if (version.ValueKind == JsonValueKind.Number && version.TryGetInt64(out var number) && number > 1) return null;
        if (!root.TryGetProperty("Notes", out var entries) || entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() > MaximumNotes)
            throw new JsonException(L.T("Invalid notes document."));
        var document = root.Deserialize<Document>() ?? throw new JsonException(L.T("Empty notes document."));
        if (document.Version != 1 || document.Notes == null) throw new JsonException(L.T("Invalid notes document."));
        try { Validate(document.Notes); }
        catch (ArgumentException ex) { throw new JsonException(ex.Message, ex); }
        return document.Notes;
    }
    public void Save(IReadOnlyCollection<FloatingNote> notes)
    {
        if (!writable) throw new InvalidOperationException(L.T("Notes saving is unavailable until the existing file can be loaded safely."));
        Validate(notes);
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $"notes-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(stream, new Document { Notes = notes.ToList() }); stream.Flush(true); }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
    private static void Validate(IReadOnlyCollection<FloatingNote> notes)
    {
        if (notes.Count > MaximumNotes) throw new ArgumentException(L.T("At most 100 notes can be saved."));
        var ids = new HashSet<Guid>();
        foreach (var note in notes)
            if (note == null || note.Id == Guid.Empty || !ids.Add(note.Id) || note.Title == null || note.Body == null || note.Title.Length > MaximumTitleLength || note.Body.Length > MaximumBodyLength || note.AttachedProcess?.Length > 260 || note.AttachedWindow?.Length > 1024 || (note.AttachedProcess == null) != (note.AttachedWindow == null))
                throw new ArgumentException(L.T("Notes contain invalid, duplicate, or oversized entries."));
    }
}
