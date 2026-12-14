using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Threading;
using DesktopTools.UI;
using DesktopTools.Localization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Extras;

internal static class StepGuideChecks
{
    private static System.Collections.Generic.IEnumerable<T> Visuals<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Visuals<T>(child)) yield return nested;
        }
    }

    internal static async System.Threading.Tasks.Task RunAsync()
    {
        var source = new WriteableBitmap(160, 90, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[160 * 90 * 4];
        for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 25; pixels[i + 1] = 85; pixels[i + 2] = 190; pixels[i + 3] = 255; }
        source.WritePixels(new System.Windows.Int32Rect(0, 0, 160, 90), pixels, 160 * 4, 0);
        var steps = new[] { new GuideStep(source, "Open the app"), new GuideStep(source, "Choose a tool"),
            new GuideStep(source, "Capture the screen"), new GuideStep(source, "Save the guide") };
        string output = Path.Combine(Environment.CurrentDirectory, "step-guide-check.png");
        StepGuideComposer.Save(steps, "Example guide", output);
        var saved = new BitmapImage(new Uri(output));
        if (saved.PixelWidth != 2000 || saved.PixelHeight < 600) throw new InvalidOperationException("Guide export did not include two rows of steps");
        string singleOutput = Path.Combine(Environment.CurrentDirectory, "step-guide-single-column.png");
        StepGuideComposer.Save(steps, "Example guide", singleOutput, new GuideLayoutOptions(1, Color.FromRgb(6, 6, 6)));
        var singleColumn = new BitmapImage(new Uri(singleOutput));
        if (singleColumn.PixelHeight <= saved.PixelHeight) throw new InvalidOperationException("Three-column guide did not reduce export height");
        string wideOutput = Path.Combine(Environment.CurrentDirectory, "step-guide-six-columns.png");
        var customBackground = Color.FromRgb(44, 56, 78);
        StepGuideComposer.Save(steps, "Example guide", wideOutput, new GuideLayoutOptions(6, customBackground));
        var wide = new BitmapImage(new Uri(wideOutput));
        var corner = ScreenshotPixel.Read(wide, 0, 0);
        if (wide.PixelWidth <= saved.PixelWidth ||
            corner.R != customBackground.R || corner.G != customBackground.G || corner.B != customBackground.B)
            throw new InvalidOperationException("Six-column export or custom background is incorrect");
        string longOutput = Path.Combine(Environment.CurrentDirectory, "step-guide-long-title.png");
        StepGuideComposer.Save(steps, new string('W', 120), longOutput);
        var longTitle = new BitmapImage(new Uri(longOutput));
        if (longTitle.PixelHeight <= saved.PixelHeight + 40) throw new InvalidOperationException("Long guide title did not make room before step 1");
        var after = new byte[pixels.Length]; source.CopyPixels(after, 160 * 4, 0);
        if (!after.AsSpan().SequenceEqual(pixels)) throw new InvalidOperationException("Guide export modified the source screenshot");
        var history = new CaptureHistory(); history.Add(source);
        string folder = Path.Combine(Environment.CurrentDirectory, "guide-folder-fixture"); Directory.CreateDirectory(folder);
        for (int i = 0; i < 4; i++) File.Copy(output, Path.Combine(folder, $"capture-{i}.png"), overwrite: true);
        if (StepGuideWindow.ResolveGuideFolder("", () => folder) != folder ||
            StepGuideWindow.ResolveGuideFolder(Path.Combine(folder, "missing"), () => folder) != folder ||
            StepGuideWindow.ResolveGuideFolder(folder, () => throw new Exception("Ignored configured folder")) != folder)
            throw new InvalidOperationException("Guide folder fallback is incorrect");
        var window = new StepGuideWindow(() => source, () => history.Entries, folder, _ => { });
        try
        {
            window.Show();
            await window.FolderReady;
            window.UpdateLayout();
            if (window.Content is not System.Windows.Controls.Border shell ||
                shell.Background is not SolidColorBrush normalSurface ||
                Application.Current.Resources["Surface"] is not SolidColorBrush appSurface || normalSurface.Color != appSurface.Color)
                throw new InvalidOperationException("Feature window ignored the app background");
            var originalSurface = Application.Current.Resources["Surface"];
            try
            {
                Application.Current.Resources["Surface"] = new SolidColorBrush(Color.FromRgb(31, 43, 67));
                if (shell.Background is not SolidColorBrush customSurface || customSurface.Color != Color.FromRgb(31, 43, 67))
                    throw new InvalidOperationException("Feature window did not follow the custom background");
            }
            finally { Application.Current.Resources["Surface"] = originalSurface; }
            var folderTiles = (System.Windows.Controls.Primitives.UniformGrid)typeof(StepGuideWindow)
                .GetField("folderTiles", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            if (folderTiles.Columns != 2 || folderTiles.Children.Count != 4)
                throw new InvalidOperationException("Folder screenshots are not shown in two columns");
            var prepareFile = typeof(StepGuideWindow).GetMethod("PrepareFile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var guideSteps = (System.Collections.IList)typeof(StepGuideWindow)
                .GetField("steps", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(window)!;
            Exception? editorError = null;
            _ = window.Dispatcher.BeginInvoke(new Action(() =>
            {
                var editor = Application.Current.Windows.Cast<Window>().OfType<ScreenshotEditorWindow>().Last();
                try
                {
                    editor.UpdateLayout();
                    var editorPreview = new RenderTargetBitmap((int)editor.ActualWidth, (int)editor.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    editorPreview.Render(editor);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(editorPreview));
                    using (var stream = File.Create(Path.Combine(Environment.CurrentDirectory, "step-guide-preadd-editor.png"))) encoder.Save(stream);
                    var document = (ScreenshotEditDocument)typeof(ScreenshotEditorView)
                        .GetField("_document", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(editor.View)!;
                    document.SetCrop(new Int32Rect(0, 0, 80, 90));
                    typeof(ScreenshotEditorView).GetMethod("Export", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                        .Invoke(editor.View, new object[] { "Apply" });
                }
                catch (Exception ex) { editorError = ex; editor.Close(); }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
            prepareFile.Invoke(window, new object[] { Path.Combine(folder, "capture-0.png") });
            if (editorError != null) throw new InvalidOperationException("Guide image editor failed", editorError);
            if (guideSteps.Count != 1) throw new InvalidOperationException("Edited image was not added to the guide");
            var prepared = (BitmapSource)guideSteps[0]!.GetType()
                .GetProperty("Image", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(guideSteps[0])!;
            if (prepared.PixelWidth != 80 || prepared.PixelHeight != 90 || source.PixelWidth != 160)
                throw new InvalidOperationException("Guide editing did not preserve the original image");
            _ = window.Dispatcher.BeginInvoke(new Action(() => Application.Current.Windows.Cast<Window>()
                .OfType<ScreenshotEditorWindow>().Last().Close()), System.Windows.Threading.DispatcherPriority.Loaded);
            prepareFile.Invoke(window, new object[] { Path.Combine(folder, "capture-1.png") });
            if (guideSteps.Count != 1) throw new InvalidOperationException("Canceling guide image edit added a step");
            for (int i = 0; i < 4; i++)
                typeof(StepGuideWindow).GetMethod("AddFile", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(window, new object[] { Path.Combine(folder, $"capture-{i}.png"), true });
            window.UpdateLayout();
            if (!System.Windows.Media.VisualTreeHelper.GetChildrenCount(window).Equals(1)) throw new InvalidOperationException("Guide builder did not render");
            var preview = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            preview.Render(window);
            var previewEncoder = new PngBitmapEncoder(); previewEncoder.Frames.Add(BitmapFrame.Create(preview));
            using var previewOutput = File.Create(Path.Combine(Environment.CurrentDirectory, "step-guide-builder.png")); previewEncoder.Save(previewOutput);
            ScrollViewer Pane(string name) => Visuals<ScrollViewer>(window).Single(v => AutomationProperties.GetName(v) == L.T(name));
            void Click(string name) => Visuals<Button>(window).First(b => AutomationProperties.GetName(b) == L.T(name))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var gallery = Pane("Screenshots");
            var list = Pane("Guide steps");
            var rows = (UniformGrid)list.Content;
            if (rows.Columns != 3 || list.ScrollableWidth > 0) throw new InvalidOperationException("Default layout clips a step");
            void SwitchTab(string name)
            {
                Visuals<RadioButton>(window).Single(tab => Equals(tab.Content, L.T(name))).IsChecked = true;
                window.UpdateLayout();
            }
            void Pick(string filename) => Click("Select screenshot" + " · " + filename);
            Pick("capture-2.png");
            Pick("capture-1.png");
            Pick("capture-2.png");
            SwitchTab("Recent");
            Visuals<Button>(gallery).Single(button => button.IsVisible &&
                AutomationProperties.GetName(button).StartsWith(L.T("Select screenshot") + " · ", StringComparison.Ordinal))
                .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            SwitchTab("Folder");
            Pick("capture-3.png");
            Click("Refresh");
            await window.FolderReady;
            window.UpdateLayout();
            SwitchTab("Recent");
            SwitchTab("Folder");
            Click("Add selected");
            string? SourceAt(int index) => (string?)guideSteps[index]!.GetType()
                .GetProperty("SourcePath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(guideSteps[index]);
            if (guideSteps.Count != 8 || SourceAt(5) != Path.Combine(folder, "capture-1.png") || SourceAt(6) != null ||
                SourceAt(7) != Path.Combine(folder, "capture-3.png"))
                throw new InvalidOperationException("Mixed folder and recent selections lost their order");
            Pick("capture-0.png");
            using (File.Open(Path.Combine(folder, "capture-0.png"), FileMode.Open, FileAccess.Read, FileShare.None))
                Click("Add selected");
            if (guideSteps.Count != 8) throw new InvalidOperationException("Unavailable file added stale pixels");
            Click("Add selected");
            if (guideSteps.Count != 9) throw new InvalidOperationException("Could not retry unavailable file");
            window.Width = window.MinWidth; window.Height = window.MinHeight;
            while (guideSteps.Count < 20)
                if (!window.ImportDrop(new MediaDropItems([], source))) throw new InvalidOperationException("Could not fill the guide");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            foreach (var pane in new[] { gallery, list })
            {
                var bar = (ScrollBar)pane.Template.FindName("PART_VerticalScrollBar", pane);
                if (!bar.IsVisible || bar.ActualWidth < 12 || pane.ViewportHeight < 60 || pane.ScrollableHeight <= 0 || pane.ScrollableWidth > 0)
                    throw new InvalidOperationException($"Guide pane cannot scroll: {AutomationProperties.GetName(pane)} {bar.ActualWidth} x {pane.ViewportHeight}");
            }
            if (list.VerticalOffset <= 0 || rows.Columns >= 3) throw new InvalidOperationException("New step not revealed or cards failed to reflow");
            Click("First step"); window.UpdateLayout();
            if (list.VerticalOffset != 0) throw new InvalidOperationException("First step is unreachable");
            var caption = Visuals<TextBox>(rows.Children[0]).Single();
            caption.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120)
                { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent });
            await System.Threading.Tasks.Task.Delay(400);
            window.UpdateLayout();
            if (SystemParameters.WheelScrollLines != 0 && list.VerticalOffset <= 0)
                throw new InvalidOperationException("Empty caption swallowed the guide wheel input");
            Click("First step"); window.UpdateLayout();
            caption.Text = new string('W', 490);
            window.UpdateLayout();
            if (caption.ExtentHeight <= caption.ViewportHeight) throw new InvalidOperationException("Long captions cannot scroll");
            Click("Remove step"); window.UpdateLayout();
            if (rows.Children.Count != 19) throw new InvalidOperationException("Step removal failed");
            Click("Restore removed step"); window.UpdateLayout();
            if (rows.Children.Count != 20 || Visuals<TextBox>(rows.Children[0]).Single().Text != caption.Text)
                throw new InvalidOperationException("Restore lost the step or its caption");
            Click("Last step"); window.UpdateLayout();
            if (list.VerticalOffset != list.ScrollableHeight) throw new InvalidOperationException("Last step is unreachable");
        }
        finally { window.Close(); }
    }
}
