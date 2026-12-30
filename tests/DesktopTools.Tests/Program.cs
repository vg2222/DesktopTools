using DesktopTools.Core;
using System.IO;
using System.Windows;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var failures = 0;
        var total = 0;
        void Test(string name, Action test) { total++; try { test(); Console.WriteLine($"PASS {name}"); } catch (Exception e) { failures++; Console.WriteLine($"FAIL {name}: {e.Message}"); } }
        void Check(bool value, string message = "Assertion failed") { if (!value) throw new Exception(message); }
        void InStore(Action<SettingsStore, string> action) { var path = Path.Combine(Path.GetTempPath(), "DesktopTools-tests-" + Guid.NewGuid()); Directory.CreateDirectory(path); try { action(new SettingsStore(path), path); } finally { Directory.Delete(path, true); } }

        Test("New Year follows local midnight and ends after January 14", () =>
        {
            var midnight = new DateTime(2027, 1, 1);
            Check(!NewYear.InSeason(new DateTime(2026, 11, 30)));
            Check(NewYear.InSeason(new DateTime(2026, 12, 1)));
            Check(NewYear.Remaining(midnight.AddSeconds(-1)) == TimeSpan.FromSeconds(1));
            Check(NewYear.Caption(midnight.AddSeconds(-1)).Contains("00:00:01"));
            Check(NewYear.Caption(midnight.AddSeconds(-1)) == "2027   ·   0 days  00:00:01");
            Check(NewYear.Remaining(midnight) == TimeSpan.Zero);
            Check(NewYear.InSeason(midnight.AddDays(14).AddTicks(-1)));
            Check(!NewYear.InSeason(midnight.AddDays(14)));
            Check(NewYear.Year(midnight.AddDays(14)) == 2028);
        });
        Test("Holiday upgrade respects theme choice, clean installs and season boundaries", () => InStore((store, path) =>
        {
            var file = Path.Combine(path, "settings.json");
            File.WriteAllText(file, """{"Language":"ru"}""");
            Check(store.Load().NewYearTheme && store.Load().WinterOfferPending == 0);
            File.WriteAllText(file, """{"SetupExperienceVersion":1,"Theme":"Light"}""");
            var s = store.Load();
            Check(!s.NewYearTheme && s.Theme == "Light");
            var day = new DateTime(2026, 12, 21);
            NewYear.QueueOffer(s, day);
            store.Save(s);
            s = store.Load();
            Check(NewYear.OfferDue(s, day) && NewYear.OfferDue(s, new DateTime(2027, 1, 14)));
            Check(!NewYear.OfferDue(s, new DateTime(2027, 1, 15)));
            NewYear.FinishOffer(s, 2027, false);
            NewYear.QueueOffer(s, day);
            Check(!NewYear.OfferDue(s, day) && !s.NewYearTheme && s.Theme == "Light");
            NewYear.QueueOffer(s, day.AddYears(1));
            Check(NewYear.OfferDue(s, day.AddYears(1)));
            NewYear.FinishOffer(s, 2028, true);
            store.Save(s);
            Check(store.Load().NewYearTheme && store.Load().Theme == "Light" && store.Load().WinterOfferSeen == 2028);
        }));
        Test("Desktop effects survive restart and normalize invalid combinations", () => InStore((store, path) =>
        {
            var settings = new AppSettings { DesktopSnow = true, DesktopSnowPlay = true,
                DesktopSnowDensity = 150, DesktopWinterCountdown = true, WinterCountdownMonitor = "display2",
                WinterEffectsIntroduced = true, SnowInFullscreen = true };
            store.Save(settings);
            var reloaded = new SettingsStore(path).Load();
            Check(reloaded.DesktopSnow && reloaded.DesktopSnowPlay && reloaded.DesktopSnowDensity == 150 &&
                reloaded.DesktopWinterCountdown && reloaded.WinterCountdownMonitor == "display2" &&
                reloaded.WinterEffectsIntroduced && reloaded.SnowInFullscreen);
            reloaded.DesktopSnow = reloaded.DesktopWinterCountdown = false;
            reloaded.DesktopSnowDensity = 10000;
            reloaded.WinterEffectsPending = true;
            store.Save(reloaded);
            var stopped = new SettingsStore(path).Load();
            Check(!stopped.DesktopSnowPlay && stopped.WinterCountdownMonitor == null &&
                stopped.DesktopSnowDensity == 200 && !stopped.WinterEffectsPending);
        }));
        Test("Snow exceptions persist as unique executable names, even when snow is off", () => InStore((store, root) =>
        {
            var file = Path.Combine(root, "settings.json");
            File.WriteAllText(file, """{"SnowExcludedApps":["  Game.EXE ","GAME.exe","C:\\Apps\\app.beta.exe","Пример.exe",null,"*.exe","","bad?.exe","file.txt",".exe"]}""");
            store.Save(store.Load());
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            Check(json.RootElement.TryGetProperty("SnowExcludedApps", out var names), "Exceptions lost on save");
            Check(names.EnumerateArray().Select(e => e.GetString()).SequenceEqual(["Game.exe", "app.beta.exe", "Пример.exe"]));
            File.WriteAllText(file, """{"SnowExcludedApps":null}""");
            store.Save(store.Load());
            using var empty = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
            Check(empty.RootElement.GetProperty("SnowExcludedApps").GetArrayLength() == 0);
        }));
        Test("Fullscreen snow is opt-in and saved independently of the theme", () => InStore((store, _) =>
        {
            var s = new AppSettings { NewYearTheme = false };
            Check(!s.SnowInFullscreen);
            s.SnowInFullscreen = true;
            store.Save(s);
            s = store.Load();
            Check(!s.NewYearTheme && s.SnowInFullscreen);
            s.SnowInFullscreen = false;
            store.Save(s);
            Check(!store.Load().SnowInFullscreen);
        }));
        Test("Local text files preserve encoding, BOM and line endings after an edit", () => InStore((_, root) =>
        {
            foreach (var encoding in new System.Text.Encoding[] { new System.Text.UTF8Encoding(false), new System.Text.UTF8Encoding(true),
                new System.Text.UnicodeEncoding(false, true), new System.Text.UnicodeEncoding(true, true) })
            foreach (string separator in new[] { "\r", "\n", "\r\n" })
            {
                var path = Path.Combine(root, "документ.md");
                File.WriteAllText(path, "Привет" + separator + "世界", encoding);
                var file = LocalTextFile.Read(path);
                file.Save(path, file.Text + "\r\nещё");
                Check(File.ReadAllBytes(path).SequenceEqual(encoding.GetPreamble().Concat(
                    encoding.GetBytes("Привет" + separator + "世界" + separator + "ещё"))));
            }
        }));
        Test("Reject malformed, oversized and unsupported documents without rewriting them", () => InStore((_, root) =>
        {
            var path = Path.Combine(root, "данные.log");
            foreach (byte[] bytes in new byte[][] { [0xff], [0, 1], "a\r\nb\nc"u8.ToArray(), new byte[LocalTextFile.MaxBytes + 1] })
            {
                File.WriteAllBytes(path, bytes);
                try { LocalTextFile.Read(path); throw new Exception("Invalid document opened"); }
                catch (InvalidDataException) { }
                Check(File.ReadAllBytes(path).SequenceEqual(bytes));
            }
            Check(!LocalTextFile.IsSupported(Path.Combine(root, "file.docx")));
            Check(!LocalTextFile.IsSupported(Directory.CreateDirectory(Path.Combine(root, "folder.md")).FullName));
            Check(!LocalTextFile.IsSupported(@"\\server\share\file.txt"));
            Check(!LocalTextFile.IsSupported(path + ":hidden.txt"));
        }));

        Test("Initial setup resumes only unfinished work and persists progress", () =>
        {
            foreach (var status in Enum.GetValues<SetupStatus>())
            {
                var progress = new OnboardingProgress { Status = status, Step = 2 };
                Check(progress.ShouldResume == (status is SetupStatus.NotStarted or SetupStatus.InProgress));
            }
            InStore((store, path) =>
            {
                var settings = new AppSettings { Setup = new() { Status = SetupStatus.InProgress, Step = 2 }, StartAtLogin = false, CaptureEnabled = false };
                store.Save(settings); var loaded = store.Load();
                Check(loaded.Setup.ShouldResume && loaded.Setup.Step == 2 && !loaded.StartAtLogin && !loaded.CaptureEnabled);
                loaded.Setup.Status = SetupStatus.Skipped; store.Save(loaded); Check(!store.Load().Setup.ShouldResume);
                loaded.Setup.Status = (SetupStatus)999; loaded.Setup.Step = 90; SettingsStore.Validate(loaded);
                Check(loaded.Setup.Status == SetupStatus.NotStarted && loaded.Setup.Step == 4);
            });
        });
        Test("Feature availability preserves independent settings and dependencies", () =>
        {
            var settings = new AppSettings();
            FeatureAvailability.All.Single(f => f.Id == "draw").Write(settings, false);
            Check(!settings.DrawingEnabled && settings.FreezeEnabled && !FeatureAvailability.IsAvailable(settings, "freeze"));
            Check(!FeatureAvailability.IsWheelAvailable(settings, "Draw") && !FeatureAvailability.IsWheelAvailable(settings, "Freeze"));
            settings.CaptureEnabled = false;
            Check(!FeatureAvailability.IsAvailable(settings, "pin") && settings.ScreenTextEnabled);
            settings.TranslationEnabled = false;
            Check(!FeatureAvailability.IsAvailable(settings, "translate") && FeatureAvailability.IsWheelAvailable(settings, "Text tools"));
            foreach (var feature in FeatureAvailability.All)
            {
                feature.Write(settings, false);
                var saved = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
                Check(!feature.Read(saved) && !FeatureAvailability.IsAvailable(saved, feature.Id), "Disabled feature escaped JSON roundtrip: " + feature.Id);
            }
            Check(!FeatureAvailability.IsWheelAvailable(settings, "Text tools") && !FeatureAvailability.IsAvailable(settings, "unknown"));
        });
        Test("Stored disabled tools remain disabled without changing shortcuts", () => InStore((store, path) =>
        {
            File.WriteAllText(Path.Combine(path, "settings.json"), "{\"Version\":1,\"ScreenRecorderEnabled\":false,\"DrawingEnabled\":false,\"ImageToolsEnabled\":false}");
            var restored = new SettingsStore(path).Load();
            Check(!restored.ScreenRecorderEnabled && !restored.DrawingEnabled && !restored.ImageToolsEnabled);
            Check(!FeatureShortcutCatalog.IsEnabled(restored, FeatureShortcutCatalog.All.Single(entry => entry.Action == "Recorder")));
        }));
        Test("Notice placement uses physical origins at mixed DPI", () =>
        {
            var work = new Rect(-2560, -240, 2560, 1400);
            var bounds = NoticePlacement.Calculate(work, new Size(460, 120), 1.5, 1.5);
            Check(bounds == new Rect(-1625, -204, 690, 180), bounds.ToString());
            var anchored = NoticePlacement.Calculate(work, new Size(460, 120), 1.5, 1.5, new Point(-10, 1140));
            Check(anchored.Right == work.Right && anchored.Bottom == work.Bottom);
            var oversized = NoticePlacement.Calculate(new Rect(0, 0, 400, 200), new Size(460, 300), 2, 2);
            Check(oversized == new Rect(0, 0, 400, 200));
        });
        Test("Corner style defaults to Windows and persists independently of navigation", () => InStore((store, path) =>
        {
            var settings = store.Load();
            Check(settings.CornerStyle == "Windows");
            File.WriteAllText(Path.Combine(path, "settings.json"), """{"NavigationLayout":"Top bar"}""");
            var legacy = new SettingsStore(path).Load();
            Check(legacy.CornerStyle == "Windows" && legacy.NavigationLayout == "Top bar");
            foreach (var style in AppSettings.CornerStyles)
            {
                settings.CornerStyle = style;
                settings.NavigationLayout = "Top bar";
                store.Save(settings);
                var restored = new SettingsStore(path).Load();
                Check(restored.CornerStyle == style && restored.NavigationLayout == "Top bar");
            }
            settings.CornerStyle = "unknown";
            SettingsStore.Validate(settings);
            Check(settings.CornerStyle == "Windows");
        }));
        Test("Animation styles persist independently of reduced motion", () => InStore((store, path) =>
        {
            var settings = store.Load();
            Check(settings.AnimationStyle == "Smooth");
            foreach (var style in AppSettings.AnimationStyles)
            {
                settings.AnimationStyle = style;
                settings.Animations = false;
                store.Save(settings);
                var restored = new SettingsStore(path).Load();
                Check(restored.AnimationStyle == style && !restored.Animations);
            }
            settings.AnimationStyle = "unknown";
            SettingsStore.Validate(settings);
            Check(settings.AnimationStyle == "Smooth");
        }));
        Test("Notification styles default, persist and recover", () => InStore((store, path) =>
        {
            var durationSettings = new AppSettings { NotificationSeconds = 12 };
            store.Save(durationSettings); Check(store.Load().NotificationSeconds == 12);
            durationSettings.NotificationSeconds = double.NaN; SettingsStore.Validate(durationSettings);
            Check(durationSettings.NotificationSeconds == 6);
            durationSettings.NotificationSeconds = 1000; SettingsStore.Validate(durationSettings);
            Check(durationSettings.NotificationSeconds == 30);
            var settings = store.Load(); Check(settings.ScreenshotNotificationStyle == "Preview" && settings.MessageNotificationStyle == "Capsule");
            settings.ScreenshotNotificationStyle = "Capsule"; settings.MessageNotificationStyle = "Card"; store.Save(settings);
            var restored = new SettingsStore(path).Load(); Check(restored.ScreenshotNotificationStyle == "Capsule" && restored.MessageNotificationStyle == "Card");
            restored.ScreenshotNotificationStyle = "invalid"; restored.MessageNotificationStyle = "Preview"; SettingsStore.Validate(restored); Check(restored.ScreenshotNotificationStyle == "Preview" && restored.MessageNotificationStyle == "Capsule");
        }));
        Test("Capture privacy migrates and persists independent choices", () => InStore((store, path) =>
        {
            File.WriteAllText(Path.Combine(path, "settings.json"), "{\"HideControlsFromCapture\":false}");
            var settings = store.Load(); Check(settings.HideMainWindowFromCapture == false);
            settings.HideMainWindowFromCapture = true; settings.VisibleCaptureFeatures = ["Floating notes", "Notifications"]; store.Save(settings);
            var restored = new SettingsStore(path).Load(); Check(restored.HideMainWindowFromCapture == true && !restored.HideControlsFromCapture && restored.VisibleCaptureFeatures.SequenceEqual(settings.VisibleCaptureFeatures));
        }));
        Test("Smart region capture defaults on and preserves opt-out", () => InStore((store, path) =>
        {
            File.WriteAllText(Path.Combine(path, "settings.json"), "{\"Version\":1}");
            var preference = typeof(AppSettings).GetProperty("SmartRegionCaptureEnabled");
            Check(preference != null, "Smart region capture setting is missing");
            var settings = store.Load();
            Check((bool)preference!.GetValue(settings)!, "Existing settings should enable smart region capture by default");
            preference.SetValue(settings, false); store.Save(settings);
            Check(!(bool)preference.GetValue(new SettingsStore(path).Load())!, "Smart region capture opt-out was not persisted");
        }));
        Test("Dashboard favorites persist, deduplicate and recover null", () => InStore((store, path) =>
        {
            var settings = store.Load(); settings.HomeFavorites = ["notes", "record", "notes", "", "images"]; SettingsStore.Validate(settings); store.Save(settings);
            Check(new SettingsStore(path).Load().HomeFavorites.SequenceEqual(new[] { "notes", "record", "images" }));
            settings.HomeFavorites = null!; SettingsStore.Validate(settings); Check(settings.HomeFavorites.Length == 4);
            settings.SidebarPages = ["Shortcuts", "Home", "Files", "", "Shortcuts"];
            SettingsStore.Validate(settings); store.Save(settings);
            Check(new SettingsStore(path).Load().SidebarPages.SequenceEqual(new[] { "Shortcuts", "Files" }));
            settings.SidebarPages = []; SettingsStore.Validate(settings); Check(settings.SidebarPages.Length == 0);
            settings.SidebarPages = null!; SettingsStore.Validate(settings);
            Check(settings.SidebarPages.SequenceEqual(new AppSettings().SidebarPages));
        }));
        Test("Retired sidebar pages are removed without moving other items", () => InStore((store, path) =>
        {
            File.WriteAllText(Path.Combine(path, "settings.json"), """
                {
                  "SidebarPages": ["Help", "Record", "Profiles", "Files", "Unknown route"],
                  "SidebarDividers": [1, 3, 5],
                  "FeatureSetup": { "record": { "Status": 1 } },
                  "FeatureTours": { "record": { "Step": 1 } },
                  "BackgroundModel": "Quality"
                }
                """);
            var restored = store.Load();
            Check(store.RecoveryMessage == null && restored.BackgroundModel == "Quality");
            store.Save(restored);
            restored = new SettingsStore(path).Load();
            Check(restored.SidebarPages.SequenceEqual(new[] { "Record", "Files", "Unknown route" }));
            Check(restored.SidebarDividers.SequenceEqual(new[] { 0, 1, 3 }));
        }));
        Test("Sidebar dividers round-trip independently of routes", () => InStore((store, path) =>
        {
            var settings = store.Load();
            Check(settings.SidebarDividers.SequenceEqual(new[] { 0, 2 }));
            settings.SidebarPages = ["Files", "Unknown route", "Record"];
            settings.SidebarDividers = [3, -1, 1, 20, 1];
            SettingsStore.Validate(settings);
            Check(settings.SidebarDividers.SequenceEqual(new[] { 1, 1, 3 }));
            var rows = SidebarLayout.Rows(settings);
            Check(rows.Count == 6 && rows.Distinct().Count() == 6 && rows[3] == "Unknown route");
            rows.Insert(0, rows[^1]);
            rows.RemoveAt(rows.Count - 1);
            SidebarLayout.Store(settings, rows);
            store.Save(settings);
            var restored = new SettingsStore(path).Load();
            Check(restored.SidebarPages.SequenceEqual(settings.SidebarPages));
            Check(restored.SidebarDividers.SequenceEqual(new[] { 0, 1, 1 }));
            SidebarLayout.Store(settings, settings.SidebarPages);
            store.Save(settings);
            Check(new SettingsStore(path).Load().SidebarDividers.Length == 0);
        }));
        Test("Video edit ranges, cuts, crop bounds and rotation dimensions", VideoEditTests.Run);
        Test("Translation and screen OCR preferences persist independently", () => InStore((store, path) =>
        {
            var settings = store.Load(); settings.TranslationDirection = "ru-en"; settings.ScreenTextLanguage = "ru-RU";
            settings.TranslationEnabled = false; settings.ScreenTextEnabled = true; settings.CaptureEnabled = false; store.Save(settings);
            var restored = new SettingsStore(path).Load();
            Check(!restored.TranslationEnabled && restored.ScreenTextEnabled && !restored.CaptureEnabled && restored.TranslationDirection == "ru-en" && restored.ScreenTextLanguage == "ru-RU");
            restored.TranslationDirection = "de-fr"; store.Save(restored);
            Check(store.Load().TranslationDirection == "de-fr", "Offline language pair did not persist");
            restored.TranslationDirection = "de-de"; SettingsStore.Validate(restored);
            Check(restored.TranslationDirection == "en-ru", "Identical translation languages accepted");
            restored.TranslationDirection = "invalid"; restored.TranslationShortcut = ""; restored.ScreenTextShortcut = ""; SettingsStore.Validate(restored);
            Check(restored.TranslationDirection == "en-ru" && restored.TranslationShortcut == "Ctrl+Alt+R" && restored.ScreenTextShortcut == "Ctrl+Alt+E");
        }));
        Test("AI device prefers graphics, preserves processor and recovers unknown values", () => InStore((store, path) =>
        {
            var settings = store.Load(); Check(settings.AiDevice == "GraphicsCard", "Default AI device");
            settings.AiDevice = "Processor";
            store.Save(settings); Check(new SettingsStore(path).Load().AiDevice == "Processor", "AI device did not persist");
            settings.AiDevice = "GPU 0"; SettingsStore.Validate(settings); Check(settings.AiDevice == "Processor", "Unsupported device kept");
            settings.AiDevice = null!; SettingsStore.Validate(settings); Check(settings.AiDevice == "Processor", "Null device kept");
            settings.AiDevice = "GraphicsCard"; SettingsStore.Validate(settings); Check(settings.AiDevice == "GraphicsCard", "Graphics card choice lost");
        }));
        Test("Sharing blackout is opt-in and persists", () => InStore((store, path) =>
        {
            var settings = store.Load(); Check(!settings.BlackoutSharingOnly);
            settings.BlackoutSharingOnly = true; store.Save(settings);
            Check(new SettingsStore(path).Load().BlackoutSharingOnly);
        }));
        Test("Translation catalogs, format placeholders and stable settings", LocalizationTests.Run);
        Test("Language preference persists independently of current session", () => InStore((store, path) =>
        {
            var settings = store.Load(); settings.Language = "ru"; store.Save(settings);
            Check(new SettingsStore(path).Load().Language == "ru");
            Check(DesktopTools.Localization.L.Language == "en");
        }));
        Test("Wheel sectors and settings recovery", () =>
        {
            Check(QuickWheelActions.Sector(0,0)==-1 && QuickWheelActions.Sector(300,0)==-1);
            Check(QuickWheelActions.Sector(0,-140)==0 && QuickWheelActions.Sector(140,0)==2 && QuickWheelActions.Sector(0,140)==4 && QuickWheelActions.Sector(-140,0)==6);
            var settings=new AppSettings { QuickWheelItems=["invalid"] }; SettingsStore.Validate(settings); Check(settings.QuickWheelItems.SequenceEqual(QuickWheelActions.Defaults));
        });
        Test("Teleprompter settings persist and validate", () => InStore((store, path) =>
        {
            var settings = store.Load(); settings.TeleprompterText = "Привет\nSecond line"; settings.TeleprompterSpeed = double.NaN; settings.TeleprompterFontSize = 999;
            SettingsStore.Validate(settings); Check(settings.TeleprompterSpeed == 40 && settings.TeleprompterFontSize == 64); store.Save(settings);
            Check(new SettingsStore(path).Load().TeleprompterText == "Привет\nSecond line");
        }));
        Test("Recording quality and FPS persist and validate", () => InStore((store, path) =>
        {
            var settings = store.Load(); settings.RecordingQuality = "High"; settings.RecordingFramesPerSecond = 144; store.Save(settings);
            var loaded = new SettingsStore(path).Load(); Check(loaded.RecordingQuality == "High" && loaded.RecordingFramesPerSecond == 144);
            loaded.RecordingQuality = "unknown"; loaded.RecordingFramesPerSecond = 500; SettingsStore.Validate(loaded);
            Check(loaded.RecordingQuality == "Balanced" && loaded.RecordingFramesPerSecond == 30);
        }));
        Test("Notes persistence, recovery and bounds", NotesStoreTests.Run);
        Test("Diagnostic report hides personal details", DiagnosticReportTests.Run);
        Test("Portable data export, validation and import", PortableDataTests.Run);
        DataSafetyTests.Run(Test);
        Test("Screenshot beautifier adds background, corners and shadow", BeautifierTests.Run);
        Test("Capture auto-save chooses a folder, never reuses a name and persists", CaptureAutoSaveTests.Run);
        Test("Animated GIF encoder writes valid, compact animations", GifEncoderTests.Run);
        Test("Animated WebP container wraps lossy frames", AnimatedWebpTests.Run);
        Test("History restores erased objects and undoable clear", () =>
        {
            var doc = new AnnotationDocument(); var a = new Annotation(); var b = new Annotation { Kind = AnnotationKind.Text, Text = "hello" };
            doc.Add(a); doc.Add(b); doc.Remove(a.Id); Check(doc.Items.Count == 1); doc.Undo(); Check(doc.Items[0].Id == a.Id && doc.Items[1].Id == b.Id);
            doc.Clear(); Check(doc.Items.Count == 0); doc.Undo(); Check(doc.Items.Count == 2); doc.Redo(); Check(doc.Items.Count == 0);
        });
        Test("New action discards redo and reset drops session", () => { var d = new AnnotationDocument(); d.Add(new()); d.Undo(); d.Add(new()); Check(!d.CanRedo); d.Reset(); Check(!d.CanUndo && !d.CanRedo && d.Items.Count == 0); });
        Test("History retains at most 200 operations", () => { var d = new AnnotationDocument(); for (var i = 0; i < 205; i++) d.Add(new()); for (var i = 0; i < 205; i++) d.Undo(); Check(d.Items.Count == 5 && !d.CanUndo); });
        Test("History freezes caller point lists and suppresses no-op events", () => { var d = new AnnotationDocument(); var points = new List<Point> { new(1, 2) }; var events = 0; d.Changed += () => events++; d.Add(new() { Points = points }); points.Clear(); Check(d.Items[0].Points.Count == 1); d.Remove(Guid.NewGuid()); Check(events == 1); });
        Test("Draw toggles without losing previous capture state", () => { var s = new OverlayStateMachine(); Check(s.State == OverlayState.Hidden); s.ToggleDraw(); Check(s.State == OverlayState.Draw); s.ToggleDraw(); Check(s.State == OverlayState.Interact); s.BeginCapture(); s.BeginCapture(); s.ToggleDraw(); Check(s.State == OverlayState.Capture); s.EndCapture(); Check(s.State == OverlayState.Interact); s.ToggleDraw(); s.Hide(); Check(s.State == OverlayState.Hidden); });
        Test("Disable during capture cannot resurrect overlay", () => { var s = new OverlayStateMachine(); s.ToggleDraw(); s.BeginCapture(); s.Disable(); s.EndCapture(); Check(s.State == OverlayState.Hidden); });
        Test("Settings round trip and replacement preserve latest preference", () => InStore((s, p) => { var a = s.Load(); a.Thickness = 7; a.PaletteX = -100; s.Save(a); a.Thickness = 12; s.Save(a); var b = new SettingsStore(p).Load(); Check(b.Thickness == 12 && b.PaletteX == -100); Check(Directory.GetFiles(p, "*.tmp").Length == 0); }));
        Test("Malformed settings are preserved and defaults recovered", () => InStore((s, p) => { File.WriteAllText(Path.Combine(p, "settings.json"), "{broken"); var a = s.Load(); Check(a.DrawingEnabled && s.RecoveryMessage != null); Check(Directory.GetFiles(p).Any(f => File.ReadAllText(f) == "{broken")); s.Save(a); Check(new SettingsStore(p).Load().DrawingEnabled); }));
        Test("Future settings schema is never overwritten", () => InStore((s, p) => { var file = Path.Combine(p, "settings.json"); File.WriteAllText(file, "{\"Version\":999,\"Future\":true}"); s.Load(); var rejected = false; try { s.Save(new()); } catch (InvalidOperationException) { rejected = true; } Check(rejected && File.ReadAllText(file).Contains("Future")); }));
        Test("Future schema with changed field shapes remains untouched", () => InStore((s, p) => { var file = Path.Combine(p, "settings.json"); var json = "{\"Version\":999,\"Thickness\":{\"value\":10}}"; File.WriteAllText(file, json); s.Load(); Check(File.Exists(file) && File.ReadAllText(file) == json); }));
        Test("Save without load protects a future file", () => InStore((s, p) => { var file = Path.Combine(p, "settings.json"); File.WriteAllText(file, "{\"version\":999}"); var rejected = false; try { s.Save(new()); } catch (InvalidOperationException) { rejected = true; } Check(rejected && File.ReadAllText(file).Contains("999")); }));
        Test("Invalid finite ranges and enums recover safely", () => { var s = new AppSettings { Thickness = double.NaN, Opacity = 8, FontSize = -5, Theme = "bad", DefaultTool = "bad", Color = "nonsense", PaletteX = double.PositiveInfinity, SpotlightDim = double.NaN }; SettingsStore.Validate(s); Check(s.Thickness == 3 && s.Opacity == 1 && s.FontSize > 0 && s.Theme == "System" && s.DefaultTool == "Pen" && s.Color == "#FF2870FF" && s.PaletteX == null && double.IsFinite(s.SpotlightDim)); });
        Test("Changing the palette recovers from a short lock and preserves preferences on a persistent lock", () => InStore((store, path) =>
        {
            var file = Path.Combine(path, "settings.json");
            var preferences = new AppSettings { CaptureDeskPalette = "Forest" };
            store.Save(preferences);
            preferences.CaptureDeskPalette = "Ocean";
            using (var reader = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                var release = new Thread(() => { Thread.Sleep(20); reader.Dispose(); });
                release.Start();
                try { store.Save(preferences); }
                finally { release.Join(); }
            }
            Check(store.Load().CaptureDeskPalette == "Ocean");
            preferences.CaptureDeskPalette = "Violet";
            using (var reader = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                bool refused = false;
                try { store.Save(preferences); }
                catch (IOException) { refused = true; }
                Check(refused);
            }
            Check(store.Load().CaptureDeskPalette == "Ocean" && !Directory.EnumerateFiles(path, "*.tmp").Any());
        }));
        Test("Locked damaged settings recover without crashing or replacing original", () => InStore((store, path) =>
        {
            var file = Path.Combine(path, "settings.json");
            File.WriteAllText(file, "{broken");
            using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var recovered = store.Load();
                Check(recovered.DrawingEnabled && store.RecoveryMessage != null);
                Check(File.ReadAllText(file) == "{broken");
            }
            var refused = false;
            try { store.Save(new()); } catch (InvalidOperationException) { refused = true; }
            Check(refused && File.ReadAllText(file) == "{broken", "Unpreserved damaged settings must not be overwritten");
            store.Load(); store.Save(new());
            Check(new SettingsStore(path).Load().DrawingEnabled);
        }));
        AutoRedactTests.Run(Test, Check);
        PerformanceRegressionTests.Run(Test, Check);
        TextSelectionTests.Run(Test, Check);
        AutomationTests.Run(Test, Check);
        DrawingEditTests.Run(Test, Check);
        DrawingBindingTests.Run(Test, Check);
        RenderingTests.Run(Test, Check);
        Test("Smart region chooses useful regions under the pointer", SmartRegionDetectorTests.Run);
        Test("Model catalog parses and rejects unsafe entries", ModelCatalogTests.Run);
        Test("Model consent records persist, expire on change and recover", ModelConsentTests.Run);
        Test("Smart file names stay valid, drop sensitive parts and never overwrite", SmartFileNamesTests.Run);
        Test("OCR pack pipeline, catalog entries and engine settings", OcrPackPipelineTests.Run);
        Test("Caption files format, parse and follow trims and cuts", CaptionFilesTests.Run);
        Test("Whisper decoding rules, features, segments and vocabulary", WhisperDecodingTests.Run);
        Test("Speech packs list exactly the reviewed Whisper files", SpeechPackCatalogTests.Run);
        Test("Transcript settings fall back to known values", SpeechPackCatalogTests.Settings);
        Test("ONNX model keeps only the named graph outputs", OnnxModelEditTests.Run);
        Test("Translation beam search finds better whole sequences and matches argmax with one beam", TranslationBeamSearchTests.Run);
        Test("Background quality pack lists exactly the reviewed BiRefNet-lite file", BackgroundQualityTests.Catalog);
        Test("Background model setting falls back to the bundled model", BackgroundQualityTests.Settings);
        Test("Background mask upsamples the model mask like ApplyMask", BackgroundMaskTests.FromModel);
        Test("Background touch-up brush paints a soft round stroke and clips", BackgroundMaskTests.Paint);
        Test("Background mask composes source colour with the painted alpha", BackgroundMaskTests.Compose);
        Test("Background mask clone is independent", BackgroundMaskTests.Clone);
        Test("YuNet outputs decode to face boxes with threshold and bad-value handling", YuNetDecoderTests.Decode);
        Test("YuNet non-maximum suppression keeps the best of overlapping faces", YuNetDecoderTests.Nms);
        Console.WriteLine($"{total - failures}/{total} tests passed");
        return failures == 0 ? 0 : 1;

    }
}
