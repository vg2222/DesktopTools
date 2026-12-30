using System.IO;
using System.IO.Compression;
using DesktopTools.Core;

internal static class DataSafetyTests
{
    private const string Manifest = """{"format":"desktoptools-portable-data","version":1}""";
    private const string Original = """{"Language":"de"}""";
    private const string Incoming = """{"Language":"en"}""";

    internal static void Run(Action<string, Action> test)
    {
        void Fixture(string name, Action<string> body) => test(name, () =>
        {
            string root = Directory.CreateTempSubdirectory("DesktopTools-data-").FullName;
            try { body(root); }
            finally { Directory.Delete(root, true); }
        });

        Fixture("Unreadable settings stay protected after the lock is released", root =>
        {
            string path = Path.Combine(root, "settings.json");
            File.WriteAllText(path, Original);
            var store = new SettingsStore(root);
            AppSettings fallback;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                fallback = store.Load();
            Check(!store.IsNew && store.RecoveryMessage != null, "Unreadable settings treated as new");
            Expect<InvalidOperationException>(() => store.Save(fallback));
            Check(File.ReadAllText(path) == Original, "Defaults replaced real settings");
            var loaded = store.Load();
            Check(loaded.Language == "de" && store.RecoveryMessage == null, "Could not reload");
            loaded.Language = "fr";
            store.Save(loaded);
            Check(store.Load().Language == "fr", "Saving stayed disabled after successful load");
        });

        Fixture("Opening settings retries a brief sharing conflict", root =>
        {
            string path = Path.Combine(root, "settings.json");
            File.WriteAllText(path, Original);
            using var reader = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            var release = new Thread(() => { Thread.Sleep(20); reader.Dispose(); });
            release.Start();
            try { Check(new SettingsStore(root).Load().Language == "de", "Temporary lock discarded preferences"); }
            finally { release.Join(); }
        });

        foreach (bool existing in new[] { true, false })
            Fixture($"Import rolls back earlier changes on a locked file (existing={existing})", root =>
            {
                string path = Path.Combine(root, "settings.json"), legacy = Path.Combine(root, "automation.json");
                if (existing) File.WriteAllText(path, Original);
                File.WriteAllText(legacy, "{}");
                string archive = CreateArchive(root, Manifest, ("settings.json", Incoming), ("automation.json", """{"Version":2}"""));
                using (File.Open(legacy, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    try { PortableData.Import(archive, root); throw new Exception("Locked file was replaced"); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                }
                Check(existing ? File.ReadAllText(path) == Original : !File.Exists(path), "Partial settings import");
                Check(File.ReadAllText(legacy) == "{}", "Second file changed");
                Check(!Directory.EnumerateDirectories(root, "import-staging-*").Any(), "Staging left behind");
                PortableData.Import(archive, root);
                Check(File.ReadAllText(path) == Incoming, "Retry failed");
            });

        Fixture("Restoring the oldest backup preserves the selected archive", root =>
        {
            string backups = Directory.CreateDirectory(Path.Combine(root, "backups")).FullName;
            string unrelated = Path.Combine(backups, "before-import-personal.zip");
            File.WriteAllText(unrelated, "keep");
            File.SetLastWriteTimeUtc(unrelated, DateTime.UtcNow.AddYears(-1));
            string path = Path.Combine(root, "settings.json");
            string first = Path.Combine(backups, "before-import-20260101-000000.zip");
            for (int i = 0; i < 3; i++)
            {
                File.WriteAllText(path, i == 0 ? Original : Incoming);
                string file = Path.Combine(backups, $"before-import-2026010{i+1}-000000.zip");
                PortableData.Export(root, file, "backup");
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(i - 5));
            }
            string previous = PortableData.Import(first, root);
            Check(File.ReadAllText(path) == Original && File.Exists(first) && File.Exists(previous), "Selected or recovery archive lost");
            Check(File.ReadAllText(unrelated) == "keep", "Retention deleted a non-managed file");
            Check(Directory.GetFiles(backups).Length == 4, "Retention limit ignored");
        });

        Fixture("Late import failure restores all files and removes new ones", root =>
        {
            string path = Path.Combine(root, "settings.json"), legacy = Path.Combine(root, "automation.json");
            string notes = Directory.CreateDirectory(Path.Combine(root, "notes")).FullName;
            Directory.CreateDirectory(Path.Combine(notes, "collision.json"));
            string keep = Path.Combine(notes, "keep.json");
            File.WriteAllText(path, Original);
            File.WriteAllText(keep, "{}");
            string archive = CreateArchive(root, Manifest, ("settings.json", Incoming), ("automation.json", "{}"), ("notes/collision.json", "{}"));
            try { PortableData.Import(archive, root); throw new Exception("Overwrote a directory"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            Check(File.ReadAllText(path) == Original && !File.Exists(legacy) && File.ReadAllText(keep) == "{}", "Rollback failed");
            Check(!Directory.EnumerateDirectories(root, "import-staging-*").Any(), "Staging left behind");
        });

        Fixture("Invalid settings cannot replace live data or a working export", root =>
        {
            string path = Path.Combine(root, "settings.json");
            string saved = Path.Combine(root, "saved.zip");
            File.WriteAllText(path, Original);
            PortableData.Export(root, saved, "v1");
            byte[] original = File.ReadAllBytes(saved);
            const string damaged = """{"Language":[]}""";
            string incoming = CreateArchive(root, Manifest, ("settings.json", damaged));
            Expect<InvalidDataException>(() => PortableData.Import(incoming, root));
            Check(File.ReadAllText(path) == Original, "Bad settings replaced good ones");
            File.WriteAllText(path, damaged);
            Expect<InvalidDataException>(() => PortableData.Export(root, saved, "v2", overwrite: true));
            Check(File.ReadAllBytes(saved).SequenceEqual(original), "Damaged export replaced an archive");
            File.WriteAllText(path, Incoming);
            PortableData.Export(root, saved, "v3", overwrite: true);
            Check(PortableData.Validate(saved).AppVersion == "v3", "Could not replace after retry");
        });

        Fixture("Malformed note collections cannot replace the local notebook", root =>
        {
            string notes = Directory.CreateDirectory(Path.Combine(root, "notes")).FullName;
            string path = Path.Combine(notes, "notes.json");
            const string original = """{"Version":1,"Notes":[{"Body":"Preserve this"}]}""";
            File.WriteAllText(path, original);
            foreach (string damaged in new[] { "{}", """{"Version":1,"Notes":null}""", """{"Version":1,"Notes":[null]}""",
                """{"Version":1,"Notes":[{"Body":6}]}""" })
            {
                string zip = CreateArchive(root, Manifest, ("notes/Notes.json", damaged));
                Expect<InvalidDataException>(() => PortableData.Import(zip, root));
                Check(File.ReadAllText(path) == original, "Malformed notebook replaced the original");
            }
        });

        Fixture("Failed or competing exports leave complete files only", root =>
        {
            string path = Path.Combine(root, "image.png");
            void Fail(Stream stream) { stream.WriteByte(42); throw new IOException("Simulated write failure"); }
            Expect<IOException>(() => FileExport.Write(path, Fail, overwrite: false));
            Check(!Directory.EnumerateFiles(root).Any(), "Partial new file left behind");
            File.WriteAllText(path, "old");
            Expect<IOException>(() => FileExport.Write(path, Fail, overwrite: true));
            Expect<IOException>(() => FileExport.Write(path, stream => stream.WriteByte(1), overwrite: false));
            Check(File.ReadAllText(path) == "old" && Directory.GetFiles(root).Length == 1, "Previous file lost or staging leaked");
            FileExport.Write(path, stream => stream.WriteByte(7), overwrite: true);
            Check(File.ReadAllBytes(path).SequenceEqual(new byte[] { 7 }), "New file not committed");
        });

        Fixture("Invalid manifest data and case-colliding ZIP entries fail validation", root =>
        {
            foreach (string manifest in new[] { "[]", Manifest.Replace(":1", ":0"), Manifest.Replace(":1", ":1.5"),
                         Manifest.Replace(":1", ":null"), Manifest.Replace("}", ",\"appVersion\":1}"), Manifest.Replace("}", ",\"createdUtc\":true}") })
                Expect<InvalidDataException>(() => PortableData.Validate(CreateArchive(root, manifest, ("settings.json", Original))));
            Expect<InvalidDataException>(() => PortableData.Validate(CreateArchive(root, Manifest, ("notes/a.json", "{}"), ("notes/A.json", "{}"))));
            Expect<InvalidDataException>(() => PortableData.Validate(CreateArchive(root, Manifest, ("settings.json", "[]"))));
        });

        Fixture("Restoring notes preserves local recovery files and unrelated content", root =>
        {
            string notes = Directory.CreateDirectory(Path.Combine(root, "notes")).FullName;
            string recovery = Path.Combine(notes, "notes.damaged-20261230-100000-abc.json");
            File.WriteAllText(recovery, "{broken");
            File.WriteAllText(Path.Combine(notes, "local.txt"), "keep");
            File.WriteAllText(Path.Combine(notes, "old.json"), "{}");
            string backup = PortableData.Import(CreateArchive(root, Manifest, ("notes/new.json", "{}")), root);
            Check(File.ReadAllText(recovery) == "{broken" && File.ReadAllText(Path.Combine(notes, "local.txt")) == "keep", "Local data lost");
            Check(PortableData.Validate(backup).Notes == 1, "Recovery file made the backup unreadable");
            Check(File.Exists(Path.Combine(notes, "new.json")) && !File.Exists(Path.Combine(notes, "old.json")), "Notes not replaced");
        });

        Fixture("Text editor detects external changes through equivalent paths", root =>
        {
            string path = Path.Combine(root, "draft.md");
            File.WriteAllText(path, "first");
            var doc = LocalTextFile.Read(path);
            File.WriteAllText(path, "elsewhere");
            Expect<IOException>(() => doc.Save(Path.Combine(root, ".", "draft.md"), "edited"));
            Check(File.ReadAllText(path) == "elsewhere", "External edit lost");
        });
    }

    private static string CreateArchive(string root, string manifest, params (string Name, string Value)[] files)
    {
        string path = Path.Combine(root, Guid.NewGuid() + ".zip");
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, value) in files.Prepend(("manifest.json", manifest)))
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(value);
        }
        return path;
    }

    private static void Expect<T>(Action body) where T : Exception
    {
        try { body(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new Exception(reason);
    }
}
