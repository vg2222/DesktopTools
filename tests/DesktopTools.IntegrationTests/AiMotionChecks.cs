using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.UI;

internal static class AiMotionChecks
{
    internal static async Task RunAsync()
    {
        var old = Motion.AppEnabled;
        Motion.AppEnabled = true;
        var stage = new Grid { Width = 520, Height = 248, ClipToBounds = true };
        var window = new Window { Content = stage, WindowStyle = WindowStyle.None, ShowInTaskbar = false,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        try
        {
            window.Show();
            await Task.Delay(150);
            foreach (bool dark in new[] { true, false })
            {
                var name = dark ? "dark" : "light";
                stage.Children.Clear();
                var ink = dark ? Brushes.WhiteSmoke : Brushes.Black;
                var copy = new StackPanel { Margin = new Thickness(30, 25, 30, 25) };
                void Line(string text, int size, double opacity = 1) => copy.Children.Add(new TextBlock
                {
                    Text = text, FontSize = size, Foreground = ink, Opacity = opacity,
                    FontWeight = size > 18 ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(0, 0, 0, 12)
                });
                Line("PROJECT NOTES     /     12 DEC", 12, .65);
                Line("Design review", 26);
                Line("Review the launch checklist and keyboard shortcuts.", 16);
                Line("Проверить распознавание текста на снимке.", 16);
                Line("09:30    ·    Studio 4", 14, .7);
                var card = new Border { Background = new SolidColorBrush(dark ? Color.FromRgb(28, 29, 31) : Color.FromRgb(249, 249, 250)),
                    CornerRadius = new CornerRadius(14), Child = copy };
                stage.Children.Add(card);
                var scan = new ScanOverlay();
                stage.Children.Add(scan);
                await Task.Delay(100);
                var frames = new List<(string Name, BitmapSource Image)>();
                void Shot(string label)
                {
                    var image = new RenderTargetBitmap(520, 248, 96, 96, PixelFormats.Pbgra32);
                    image.Render(stage);
                    image.Freeze();
                    frames.Add((label, image));
                }
                Shot("idle");
                scan.StartRim(14, 2, dark ? ScanTask.Read : ScanTask.Translate);
                if (Motion.Enabled && scan.Opacity > .01) throw new Exception("Scan flashed before its first tick");
                var clock = Stopwatch.StartNew();
                foreach (int ms in new[] { 95, 360, 790, 1310, 1840 })
                {
                    await Task.Delay(Math.Max(1, ms - (int)clock.ElapsedMilliseconds));
                    Shot("scan-" + ms);
                }
                scan.Complete(stage, card);
                if (Motion.Enabled && scan.Opacity < .99) throw new Exception("Completion interrupted the rim before its first tick");
                clock.Restart();
                foreach (int ms in new[] { 65, 155, 265, 390, 540, 920 })
                {
                    await Task.Delay(Math.Max(1, ms - (int)clock.ElapsedMilliseconds));
                    Shot("finish-" + ms);
                }
                var sheet = new DrawingVisual();
                using (var dc = sheet.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.DimGray, null, new Rect(0, 0, 1064, 1544));
                    for (int i = 0; i < frames.Count; i++)
                        dc.DrawImage(frames[i].Image, new Rect(8 + i % 2 * 528, 8 + i / 2 * 256, 520, 248));
                }
                var result = new RenderTargetBitmap(1064, 1544, 96, 96, PixelFormats.Pbgra32);
                result.Render(sheet);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(result));
                using (var file = File.Create($"ai-review-{name}.png")) encoder.Save(file);
                var pixels = frames.Select(f => { var bytes = new byte[520 * 248 * 4]; f.Image.CopyPixels(bytes, 520 * 4, 0); return bytes; }).ToArray();
                var changes = pixels.Select(frame => frame.Where((b, i) => i % 4 == 0 && Math.Abs(b - pixels[0][i]) > 6).Count()).ToArray();
                for (int frame = 1; frame <= 5; frame++)
                    for (int row = 18; row < 248 - 18; row++)
                    {
                        int offset = (row * 520 + 18) * 4;
                        if (!pixels[frame].AsSpan(offset, (520 - 36) * 4).SequenceEqual(pixels[0].AsSpan(offset, (520 - 36) * 4)))
                            throw new Exception("Scan obscured the interior of the document");
                    }
                Console.WriteLine($"{name}: " + string.Join(", ", frames.Select((f, i) => $"{f.Name}={changes[i]}")));
                if (Motion.Enabled && (changes[2] == 0 || !changes.Skip(6).Take(4).Any(n => n > 0) || pixels[2].SequenceEqual(pixels[3])))
                    throw new Exception("Processing or completion did not visibly animate on " + name);
                if (!pixels[0].SequenceEqual(pixels[^1]) || scan.IsVisible || stage.Children.OfType<GlassSuccessEffect>().Any())
                    throw new Exception("AI effect did not restore the original surface");
                scan.StartRim(task: ScanTask.Cutout);
                await Task.Delay(180);
                scan.Complete(stage, card);
                await Task.Delay(110);
                scan.StartRim(task: ScanTask.Privacy);
                await Task.Delay(100);
                if (!scan.IsVisible || stage.Children.OfType<GlassSuccessEffect>().Any())
                    throw new Exception("A new scan retained the previous result effect");
                var ticks = new List<double>();
                clock.Restart();
                void Tick(object? sender, EventArgs args) => ticks.Add(clock.Elapsed.TotalMilliseconds);
                CompositionTarget.Rendering += Tick;
                try { await Task.Delay(1200); }
                finally { CompositionTarget.Rendering -= Tick; }
                var intervals = ticks.Zip(ticks.Skip(1), (a, b) => b - a).Where(t => t > 1).Order().ToArray();
                if (intervals.Length >= 2)
                    Console.WriteLine($"{name} render interval: median {intervals[intervals.Length / 2]:F1}ms, p95 {intervals[(int)(intervals.Length * .95)]:F1}ms");
                scan.Reset();
                if (Environment.GetEnvironmentVariable("DESKTOPTOOLS_AI_PREVIEW") == "1")
                {
                    // Capture just the test visual, never the user's desktop. Encode outside the timing measurement.
                    using var output = File.Create($"ai-review-{name}.bgra");
                    byte[] buffer = new byte[520 * 248 * 4];
                    clock.Restart();
                    for (int frame = 0; frame < 180; frame++)
                    {
                        await Task.Delay(Math.Max(1, frame * 1000 / 60 - (int)clock.ElapsedMilliseconds));
                        if (frame == 6) scan.StartRim(14, 2, dark ? ScanTask.Read : ScanTask.Translate);
                        if (frame == 126) scan.Complete(stage, card);
                        var capture = new RenderTargetBitmap(520, 248, 96, 96, PixelFormats.Pbgra32);
                        capture.Render(stage);
                        capture.CopyPixels(buffer, 520 * 4, 0);
                        output.Write(buffer);
                    }
                }
            }
        }
        finally { window.Close(); Motion.AppEnabled = old; }
    }
}
