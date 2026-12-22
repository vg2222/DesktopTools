using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools;
using DesktopTools.Core;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.UI;

internal static class MarkdownShellChecks
{
    private static void Check(bool ok, string error) { if (!ok) throw new Exception(error); }
    private static void CheckRichPreview()
    {
        const string rich = "snake_case_name **bold** :rocket: 👩🏽‍💻 `:fire:`\n> [!TIP]\n> Try it\n~~~cs\nvar answer = 42;\n~~~\n<details>\n<summary>More</summary>\nHidden\n</details>";
        var doc = MarkdownSurface.Render(rich)!;
        var first = (Paragraph)doc.Blocks.FirstBlock;
        var runs = first.Inlines.OfType<Run>().ToArray();
        Check(runs.Any(r => r.Text.Contains("snake_case_name")) && runs.Any(r => r.Text == "bold" && r.FontWeight == FontWeights.Bold)
            && runs.Any(r => r.Text.Contains(":fire:")), "Inline parsing changed identifiers or literal code");
        Check(doc.Blocks.OfType<Section>().Any() && doc.Blocks.OfType<BlockUIContainer>().Any()
            && doc.Blocks.OfType<Paragraph>().Last().Inlines.OfType<Run>().Any(r => r.Text == "42" && r.ReadLocalValue(TextElement.ForegroundProperty) != DependencyProperty.UnsetValue),
            "Alert, details or highlighted code missing");
        var images = first.Inlines.OfType<InlineUIContainer>().Select(i => i.Child).OfType<Image>().ToArray();
        Check(images.Length == 2, "Emoji sequences must each render as one image");
        var bitmap = (BitmapSource)images[0].Source;
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        Check(bitmap.IsFrozen && Enumerable.Range(0, pixels.Length / 4).Any(i => pixels[i*4+3] > 128 &&
            Math.Abs(pixels[i*4] - pixels[i*4+2]) > 50), "Emoji bitmap lacks color");
        var input = new TextBox { Text = "- [ ] first\r\n> - [ ] quoted" };
        var surface = new MarkdownSurface(input, input);
        surface.ShowPreview(true);
        var quoted = Find<FlowDocumentScrollViewer>(surface, _ => true)!.Document.Blocks.OfType<Section>().Single()
            .Blocks.OfType<Paragraph>().Single().Inlines.OfType<InlineUIContainer>().Single().Child;
        Check(surface.TogglePreviewTask((MarkdownSurface.TaskMark)quoted) && surface.IsPreview &&
            input.Text == "- [ ] first\r\n> - [x] quoted", "Quoted task toggled the wrong line or left preview");
        Check(MarkdownSurface.Render(new string('>', 500) + " deep") == null, "Quote nesting limit missing");
    }

    internal static async Task RunAsync()
    {
        var root = Environment.CurrentDirectory;
        var id = Guid.NewGuid().ToString("N");
        Environment.CurrentDirectory = Directory.CreateDirectory(Path.Combine(root, "editor-" + id)).FullName;
        try
        {
            CheckRichPreview();
            var path = Path.GetFullPath("Project notes Пример.MD");
            Check(DocumentActivation.Parse([path]) == path && DocumentActivation.Parse([path, "--setup"]) == null
                && DocumentActivation.Parse([@"\\host\folder\file.md"]) == null && DocumentActivation.Parse([path + ":other.md"]) == null, "Shell parsing");
            using var timeout = new CancellationTokenSource(6000);
            string? received = null;
            var listener = DocumentActivation.ListenAsync(p => received = p, timeout.Token, id);
            await DocumentActivation.SendAsync(path, timeout.Token, id);
            timeout.Cancel();
            await listener;
            Check(received == path, "Running instance lost the document path");
            using (var old = new AppController(true))
                Check(old.UpdateSettings(s => { s.SetupExperienceVersion = 3; s.Setup.Status = SetupStatus.Completed;
                    s.Setup.Step = 3; s.Animations = false; s.SharingWelcomeSeen = true; s.Theme = "Dark"; s.SidebarPages = ["Files"]; }), "Fixture");
            using var controller = new AppController(true);
            Check(controller.TryOpenFirstRunSetup(false) && controller.Settings.UpgradeSetupRequired &&
                controller.Settings.Setup.Step == 0 && controller.Settings.SidebarPages.SequenceEqual(new[]{"Files"}), "Upgrade reset preferences or bypassed setup");
            var setup = Application.Current.Windows.OfType<SetupWindow>().Single();
            setup.UpdateLayout();
            Check(Find<Button>(setup, b => Equals(b.Tag, "setup-skip")) is not { IsVisible: true }, "Upgrade can be skipped");
            var next = (Button)typeof(SetupWindow).GetField("next", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(setup)!;
            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            setup.Close();
            await Task.Delay(60);
            Check(controller.TryOpenFirstRunSetup(false) && controller.Settings.Setup.Step == 1 &&
                controller.Settings.UpgradeSetupRequired, "Interrupted upgrade did not resume");
            setup = Application.Current.Windows.OfType<SetupWindow>().Single();
            setup.UpdateLayout();
            next = Find<Button>(setup, b => Equals(b.Tag, "setup-next"))!;
            for (int i = 0; i < 4; i++) next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(350);
            Check(!controller.Settings.UpgradeSetupRequired && controller.Settings.Setup.Status == SetupStatus.Completed &&
                !controller.TryOpenFirstRunSetup(false), "Setup repeated");
            const string sample = "# Project notes 🚀 🎉\nA **Markdown** document with a short introduction and inline ⟨code⟩.\n## Release checklist\n- [x] Review the editor\n- [ ] Check the preview\n## Keyboard shortcuts\n| Shortcut | Action |\n| --- | --- |\n| Ctrl+O | Open a document |\n| Ctrl+S | Save changes |";
            File.WriteAllText(path, sample);
            void Answer(bool accept) => Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<ConfirmationDialog>().Single();
                var button = Find<Button>(dialog, b => b.Name == (accept ? "AcceptConfirmation" : "CancelConfirmation"));
                button!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Check(!LocalTextFile.NeedsSourceWarning(path), "Local document incorrectly flagged");
            File.WriteAllText(path + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3");
            Answer(false);
            controller.OpenDocument(path);
            Check(!Application.Current.Windows.OfType<TextDocumentWindow>().Any(), "Cancelled shell open left a blank document");
            Answer(true);
            controller.OpenDocument(path);
            await Task.Delay(250);
            var editor = Application.Current.Windows.OfType<TextDocumentWindow>().Single();
            Check(editor.Width <= 900 && editor.Height <= 680, "Editor opened above its compact default size");
            AutomationUiChecks.Save(editor, "editor-default.png");
            Check(editor.Title.StartsWith(Path.GetFileName(path)) && editor.WindowStyle == WindowStyle.None &&
                Find<DockPanel>(editor, p => p.Name == "DocumentCaption")?.ActualHeight == 52, "Wrong filename or native title bar");
            var viewer = Find<FlowDocumentScrollViewer>(editor, v => v.IsVisible);
            Check(viewer?.Document.Blocks.OfType<Table>().Single().RowGroups[0].Rows.Count == 3, "Markdown preview/table missing");
            var marks = viewer!.Document.Blocks.OfType<Paragraph>().SelectMany(p => p.Inlines.OfType<InlineUIContainer>())
                .Select(i => i.Child).OfType<MarkdownSurface.TaskMark>().ToArray();
            Check(marks.Length == 2 && marks[0].Done && !marks[1].Done && marks.All(m => m.ActualWidth == 16 && m.ActualHeight == 16),
                "Task marks must have equal bounds and distinct states");
            foreach (var (width, theme) in new[]{(1120, "Dark"), (680, "Dark"), (420, "Dark"), (680, "Light")})
            {
                controller.UpdateSettings(s => s.Theme = theme);
                editor.Width = width; editor.Height = 720;
                await Task.Delay(120);
                var view = (FrameworkElement)editor.Content;
                view.UpdateLayout();
                var image = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                image.Render(view);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
                var suffix = theme == "Light" ? "-light" : "";
                using var output = File.Create(Path.Combine(root, $"editor-{width}{suffix}.png")); encoder.Save(output);
            }
            var toggle = Find<Button>(editor, b => b.Content as string == "Edit")!;
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            editor.UpdateLayout();
            Check(Find<TextBox>(editor, box => box.AcceptsReturn && box.IsVisible)?.Text == sample.Replace("\n","\r\n"), "Edit mode changed document text");
            var box = Find<TextBox>(editor, candidate => candidate.AcceptsReturn && candidate.IsVisible)!;
            Check(viewer.FocusVisualStyle == null && box.FocusVisualStyle == null &&
                Find<ScrollViewer>(box, host => host.FocusVisualStyle != null) == null, "Dotted editor focus cue returned");
            var before = box.Text;
            box.Select(0, 0);
            box.SelectedText = "Example";
            editor.ApplyHistory(false);
            Check(box.Text == before, "Undo failed");
            editor.ApplyHistory(true);
            Check(box.Text == "Example" + before, "Redo failed");
            editor.ApplyHistory(false);
            Check(Find<Button>(editor, b => b.Name == "MarkdownDefault")!.IsVisible != MarkdownAssociation.IsDefault(),
                "The Markdown association command must follow the effective default");
            void ClickDocument(string key) => Find<Button>(editor, b => b.Name == key)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            box.Select(0, 0);
            ClickDocument("DocumentFind");
            var query = Find<TextBox>(editor, b => b.Name == "DocumentQuery")!;
            query.Text = "ctrl+";
            await Task.Delay(180);
            Check(box.SelectedText == "Ctrl+" && Find<TextBlock>(editor, b => b.Name == "DocumentResult")!.Text == "1 / 2",
                "Live search lost the first result or match count");
            ClickDocument("PreviousMatch");
            Check(box.SelectionStart == before.LastIndexOf("Ctrl+", StringComparison.Ordinal), "Backward search did not wrap");
            ClickDocument("NextMatch");
            Check(box.SelectionStart == before.IndexOf("Ctrl+", StringComparison.Ordinal), "Forward search did not wrap");
            ClickDocument("MatchCase");
            Check(!Find<Button>(editor, b => b.Name == "NextMatch")!.IsEnabled, "Case-sensitive search ignored case");
            ClickDocument("MatchCase");
            ClickDocument("ShowReplace");
            Find<TextBox>(editor, b => b.Name == "DocumentReplacement")!.Text = "Alt+";
            ClickDocument("ReplaceMatches");
            Check(box.Text == before.Replace("Ctrl+", "Alt+"), "Replace all changed unrelated content");
            editor.ApplyHistory(false);
            Check(box.Text == before && !editor.Title.StartsWith("*"), "Replace all did not undo as one edit");
            ClickDocument("DocumentWrap");
            Check(box.TextWrapping == TextWrapping.NoWrap && box.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto,
                "Turning off word wrap did not enable horizontal scrolling");
            box.AppendText("\r\n" + new string('W', 350));
            editor.UpdateLayout();
            var horizontal = Find<System.Windows.Controls.Primitives.ScrollBar>(box, b => b.IsVisible && b.Orientation == Orientation.Horizontal);
            Check(horizontal != null && horizontal.ActualWidth > box.ActualWidth * .8 && horizontal.Track is { IsDirectionReversed: false },
                "Horizontal scrollbar is clipped or reversed");
            editor.ApplyHistory(false);
            ClickDocument("DocumentWrap");
            ClickDocument("DocumentMode");
            ClickDocument("DocumentMode");
            box.Select(0, 0);
            box.ScrollToHome();
            controller.UpdateSettings(s => s.Theme = "Dark");
            editor.Width = 1120;
            await Task.Delay(150);
            editor.UpdateLayout();
            var content = (FrameworkElement)editor.Content;
            var source = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            source.Render(editor);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(source));
            using (var output = File.Create(Path.Combine(root, "editor-source.png"))) png.Save(output);
            if (!SystemParameters.HighContrast)
            {
                var cell = box.GetRectFromCharacterIndex(box.Text.IndexOf("🚀", StringComparison.Ordinal));
                var origin = box.TranslatePoint(cell.TopLeft, editor);
                var pixels = new byte[24 * 24 * 4];
                source.CopyPixels(new Int32Rect((int)origin.X, (int)origin.Y, 24, 24), pixels, 96, 0);
                Check(Enumerable.Range(0, pixels.Length / 4).Any(i => Math.Abs(pixels[i*4] - pixels[i*4+2]) > 50),
                    $"Editable emoji lacks color at {origin}");
            }
            ClickDocument("DocumentSplit");
            await Task.Delay(150);
            Check(box.IsVisible && viewer.IsVisible, "Split view did not show both panes");
            box.AppendText("\r\n## Live change");
            await Task.Delay(240);
            Check(new TextRange(viewer.Document.ContentStart, viewer.Document.ContentEnd).Text.Contains("Live change"), "Split preview did not refresh");
            editor.ApplyHistory(false);
            ClickDocument("DocumentSplit");
            Check(!viewer.IsVisible && box.Text == before, "Split view changed the original text or undo history");
            editor.Close();
            Check(File.ReadAllText(path) == sample, "Preview modified the source");
            controller.OpenDocument(path);
            var reopened = Application.Current.Windows.OfType<TextDocumentWindow>().Single(w => w.IsVisible);
            reopened.Close();
            var longPath = Path.GetFullPath("long.md");
            File.WriteAllText(longPath, string.Join("\n", Enumerable.Repeat("Long document", 150)));
            controller.UpdateSettings(s => s.Animations = true);
            controller.OpenDocument(longPath);
            var longEditor = Application.Current.Windows.OfType<TextDocumentWindow>().Single(w => w.IsVisible);
            foreach (bool reading in new[] { true, false })
            {
                if (!reading) Find<Button>(longEditor, b => b.Content as string == "Edit")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(180);
                longEditor.UpdateLayout();
                var scroll = Find<ScrollViewer>(longEditor, s => s.IsVisible && s.ScrollableHeight > 0)!;
                void Wheel(int delta)
                {
                    var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, delta)
                        { RoutedEvent = UIElement.PreviewMouseWheelEvent };
                    scroll.RaiseEvent(wheel);
                    Check(wheel.Handled, "Document wheel ignored");
                }
                var offsets = new System.Collections.Generic.List<double>();
                scroll.ScrollChanged += (_, _) => offsets.Add(scroll.VerticalOffset);
                Wheel(-120);
                await Task.Delay(350);
                if (SystemParameters.WheelScrollLines == 0) { Check(scroll.VerticalOffset == 0, "Disabled wheel moved"); continue; }
                double step = scroll.VerticalOffset;
                Console.WriteLine($"{(reading ? "preview" : "source")} step={step}, samples={offsets.Distinct().Count()}");
                if (Motion.Enabled) Check(offsets.Distinct().Count() >= 3, "Document jumped in one frame");
                Check(step > 0 && (SystemParameters.WheelScrollLines != 3 || step >= 190), "Document scrolling too slow");
                Wheel(-60); Wheel(-60); Wheel(-120);
                await Task.Delay(350);
                Check(Math.Abs(scroll.VerticalOffset - Math.Min(3 * step, scroll.ScrollableHeight)) < 3, "Lost wheel packets");
                double beforeReverse = scroll.VerticalOffset;
                Wheel(-120); Wheel(120);
                await Task.Delay(350);
                Check(scroll.VerticalOffset < beforeReverse, "Document continued in the old direction");
            }
            controller.UpdateSettings(s => s.Animations = false);
            longEditor.Close();
            var plainPath = Path.GetFullPath("long.txt");
            File.Copy(longPath, plainPath);
            controller.OpenDocument(plainPath);
            var plain = Application.Current.Windows.OfType<TextDocumentWindow>().Single(w => w.IsVisible);
            await Task.Delay(150);
            var text = Find<TextBox>(plain, b => b.Name == "DocumentText")!;
            var direct = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120)
                { RoutedEvent = UIElement.PreviewMouseWheelEvent };
            text.RaiseEvent(direct);
            plain.UpdateLayout();
            Check(direct.Handled && (SystemParameters.WheelScrollLines == 0 || text.VerticalOffset > 0),
                "Plain text wheel did not respond immediately with motion disabled");
            plain.Close();
            File.AppendAllText(path, " changed");
            Answer(false);
            controller.OpenDocument(path);
            Check(!Application.Current.Windows.OfType<TextDocumentWindow>().Any(w => w.IsVisible), "Changed download reused consent");
        }
        finally { Environment.CurrentDirectory = root; }
    }

    private static T? Find<T>(DependencyObject root, Func<T,bool> match) where T : class
    {
        if (root is T item && match(item)) return item;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), match) is { } child) return child;
        return null;
    }
}
