using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Extras;
using DesktopTools.Native;
using DesktopTools.Presentation;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;
using Frame = DesktopTools.Native.SnowWindowSurvey.Frame;

internal static class SnowMotionChecks
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static List<Edge> Ledges(double x, double y = 90, nint handle = 7) =>
        SnowWindowSurvey.VisibleEdges([new Frame(handle, new Rect(x, y, 360, 165))], 800, 440);

    internal static void Run()
    {
        Check(SnowWindowSurvey.SkipMask("SysShadow", false, false) &&
              SnowWindowSurvey.SkipMask("Xaml_WindowedPopupClass", false, true) &&
              SnowWindowSurvey.SkipMask("#32768", false, true) &&
              SnowWindowSurvey.SkipMask("Popup", false, true) &&
              !SnowWindowSurvey.SkipMask("Popup", false, false) &&
              !SnowWindowSurvey.SkipMask("Chrome_WidgetWin_1", true, true),
            "A compositor shadow cut through the snow or a real window lost its ledge");
        var flake = new Snowfall.Landing();
        Check(!flake.Reached(80, double.PositiveInfinity) && !flake.Reached(81, 50) &&
              flake.Reached(83, 82) && flake.Reached(90, double.PositiveInfinity) && !flake.Reached(-10, 82),
              "Changing windows hid a whole column or revived a flake that had already landed");
        Check(!SnowWindowSurvey.CollectsSnow(0x96000000, 0x100, true, "Chrome_WidgetWin_1") &&
              !SnowWindowSurvey.CollectsSnow(0x96040000, 0x100, true, "Chrome_WidgetWin_1") &&
              !SnowWindowSurvey.CollectsSnow(0x96040000, 0, false, "Chrome_WidgetWin_1") &&
              !SnowWindowSurvey.CollectsSnow(0x96000000, 0, false, "Chrome_WidgetWin_1") &&
              !SnowWindowSurvey.CollectsSnow(0x16cf0000, 0x80, false, "Palette") &&
              !SnowWindowSurvey.CollectsSnow(0x16cf0000, 0x08000000, false, "Tooltip") &&
              !SnowWindowSurvey.CollectsSnow(0x16cf0000, 0, false, "#32768") &&
              SnowWindowSurvey.CollectsSnow(0x16cf0000, 0x100, false, "Chrome_WidgetWin_1"),
              "A popup gathered snow or a real Chrome frame lost its bank");
        var split = SnowWindowSurvey.VisibleEdges([
            new(11, new Rect(160, 70, 85, 100), false),
            new(7, new Rect(40, 90, 360, 165))], 800, 440);
        Check(split.Count == 2 && split[0].Left == 40 && split[0].Right == 160 &&
              split[1].Left == 245 && split[1].Right == 400 && split.All(x => x.Handle == 7),
              "A floating menu should clip the window behind it without collecting snow");

        var field = new SnowPlayfield();
        field.SetPlaying(false);
        var fixture = new Grid { Background = Brushes.MidnightBlue };
        fixture.Children.Add(new Border { Width = 360, Height = 165, CornerRadius = new CornerRadius(8),
            Background = Brushes.DarkSlateGray, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(40, 90, 0, 0) });
        fixture.Children.Add(field.Powder);
        fixture.Children.Add(field);
        fixture.Measure(new Size(800, 440));
        fixture.Arrange(new Rect(0, 0, 800, 440));
        fixture.UpdateLayout();
        var original = Ledges(40);
        field.Update(original, 25, 100);
        Check(!field.IsHitTestVisible && !field.Powder.IsHitTestVisible &&
              field.LandingHeights![10] < 90 && field.LandingHeights[99] < 90 &&
              double.IsPositiveInfinity(field.LandingHeights[100]), "Snow stopped short of a frame edge or blocked input");

        var bitmap = new RenderTargetBitmap(800, 440, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(fixture);
        var pixels = new byte[800 * 440 * 4];
        bitmap.CopyPixels(pixels, 800 * 4, 0);
        bool SnowAt(int x, int y) => pixels[(y * 800 + x) * 4 + 2] > 115;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create("snow-ledge.png")) encoder.Save(output);
        Check(SnowAt(41, 89) && SnowAt(398, 89) && SnowAt(399, 92) && SnowAt(40, 92) && SnowAt(190, 93) &&
              !SnowAt(39, 89) && !SnowAt(400, 89), "The rounded snow lip left a bare corner or overhung the window");

        double originalDepth = field.DepthAt(7, 150), untouched = field.DepthAt(7, 310);
        field.Update(original, .016, 0, from: new Point(175, 85), to: new Point(205, 85));
        double brushed = field.DepthAt(7, 150);
        Check(brushed < originalDepth * .55 && field.DepthAt(7, 310) == untouched && field.Powder.Count > 0,
            "Sweeping must carve a local trail and scatter snow");
        field.Update(split, .016, 0);
        Check(double.IsPositiveInfinity(field.LandingHeights![47]), "The covered gap still catches flakes");
        field.Update([], .016, 0);
        field.Update(Ledges(200), .016, 0);
        Check(field.DepthAt(7, 150) == brushed && field.DepthAt(7, 310) == untouched,
            "Alt+Tab or a hidden frame change reset the local snow profile");
        field.Update(Ledges(200), .016, 0, from: new Point(510, 54), to: new Point(510, 123));
        Check(field.DepthAt(7, 310) < untouched * .5, "A vertical flick skipped the ledge");

        double before = field.DepthAt(7, 80);
        field.Powder.Clear();
        for (int i = 1; i <= 30; i++) field.Update(Ledges(200 + i * 2), 1d / 60, 0, 7);
        double slow = field.DepthAt(7, 80);
        Check(slow > before * .9 && slow < before && field.Powder.Count > 0, "Slow drag did not shed just a dusting");
        field.Update(Ledges(340, 140), .03, 0, 7);
        Check(field.DepthAt(7, 80) < slow * .5 && field.Powder.Count > 12, "A fast drag did not release a cascade");
        field.Update(Ledges(340, 140), .1, 0);
        Check(field.LandingHeights![85] < 140 && double.IsPositiveInfinity(field.LandingHeights[84]),
            "Landing map lagged behind the frame");
        field.ClearSnow();
        Check(field.BankCount == 0 && field.Powder.Count == 0 && field.LandingHeights.All(double.IsPositiveInfinity),
            "Clearing snow left simulated particles or ledges behind");
        field.Update(original, .016, 0);
        Check(field.DepthAt(7, 160) == 0, "Cleared banks immediately reappeared");
        field.Powder.Native = true;
        field.Powder.Emit(7, new Point(190, 35), 0, 0);
        var sample = new Snowfall.Particle[1];
        field.Powder.WriteParticles(sample);
        var first = sample[0];
        for (int i = 0; i < 80; i++)
            field.Update(original, .01, 0, independentMotion: true);
        field.Powder.WriteParticles(sample);
        Check(sample[0] == first, "Window notifications double-stepped loose snow");
        field.AdvancePowder(.016);
        field.Powder.WriteParticles(sample);
        Check(sample[0] != first, "Loose snow waited for an ambient frame");
        for (int i = 0; i < 220; i++) field.AdvancePowder(.016);
        Check(field.Powder.Count == 0, "A native cascade never settled");
        // Simulate the worker detecting a hit while WPF is stalled. The
        // target then moves before its bank is allowed to collect the snow.
        field.Powder.Emit(99, new Point(190, 35), 0, 0);
        for (int i = 0; i < 50; i++) field.Powder.Cloud.Advance(.016, original, 800, 440, sample);
        Check(field.Powder.Cloud.HasLandings && field.Powder.Count == 0 && field.DepthAt(7, 150) == 0,
            "Worker missed a collision or touched the WPF bank");
        field.Update(Ledges(240), .01, 0, independentMotion: true);
        Check(!field.Powder.Cloud.HasLandings && Enumerable.Range(125, 50).Any(x => field.DepthAt(7, x) > 0),
            "The pending deposit did not travel with its window");
        field.ClearSnow();
        field.Update(original, .016, 0);
        field.Powder.Native = false;
        field.Powder.Emit(99, new Point(190, 35), 0, 0);
        for (int i = 0; i < 50; i++) field.Update(original, .016, 0);
        Check(field.Powder.Count == 0 && Enumerable.Range(80, 140).Any(x => field.DepthAt(7, x) > 0),
            "Falling powder did not settle on a lower window");
        for (int i = 0; i < 600; i++) field.Powder.Emit(7, new Point(20, 45), 0, 1);
        Check(field.Powder.Count == SnowPowder.Limit, "Loose snow exceeded the particle budget");
        for (int i = 0; i < 150; i++) field.Update(Ledges(40, handle: 100 + i), .016, 0);
        Check(field.BankCount <= SnowPlayfield.CacheLimit && field.Powder.Count == 0, "Unbounded hidden snow or particle lifetime");
        field.ClearSnow();
        field.Update(original, 25, 100);
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < 600; i++) field.Update(Ledges(180 + 100 * Math.Sin(i * .05)), 1d / 60, 100, 7);
        Console.WriteLine($"600 simulated moving-window updates (without compositor): {watch.Elapsed.TotalMilliseconds:F1} ms");
        field.ClearSnow();
        CheckSculpting(field, fixture, original);
        CheckOverlap(field, fixture);
        CheckMovingMasks();
        if (DesktopTools.UI.Motion.Enabled) CheckGravity(field);
        CheckIndependentBanks();
        CheckBankSeams();
        CheckUnevenBanks();
        CheckRestoredProfile();
    }

    private static void CheckIndependentBanks()
    {
        var field = new SnowPlayfield();
        field.Measure(new Size(800, 440));
        field.Arrange(new Rect(0, 0, 800, 440));
        field.UpdateLayout();
        Frame back = new(7, new Rect(160, 90, 300, 180));
        Frame front = new(8, new Rect(100, 89, 440, 180));
        void Stack(double dt, params Frame[] windows) =>
            field.Update(SnowWindowSurvey.VisibleEdges(windows, 800, 440), dt, 100, stack: windows);
        Stack(35, back);
        var old = field.VisibleBank(7)!;
        var depth = old.DepthAt(150);
        Stack(0, front, back);
        var moving = field.VisibleBank(8)!;
        Check(field.VisibleBank(7) == old && old.Visual.Clip?.FillContains(new Point(150, -7)) != false,
            "Covering the contact line removed the visible crest of the rear bank");
        var bitmap = new RenderTargetBitmap(800, 120, 96, 96, PixelFormats.Pbgra32);
        var pixels = new byte[800 * 120 * 4];
        int Pixel(int x, int y, int channel = 3) => pixels[(y * 800 + x) * 4 + channel];
        void Render()
        {
            bitmap.Clear();
            bitmap.Render(field);
            bitmap.CopyPixels(pixels, 800 * 4, 0);
        }
        Render();
        Check(Pixel(310, 83) > 230 && Pixel(310, 90) > 230 && Pixel(310, 97) == 0,
            "The two banks did not overlap above the foreground window");
        var image = new PngBitmapEncoder();
        image.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, new Int32Rect(80, 60, 480, 50))));
        using (var output = File.Create("snow-layers.png")) image.Save(output);
        var frontColor = Pixel(310, 88, 2);
        field.PresentSeparately(moving, true);
        field.PresentSeparately(moving, false);
        Render();
        Check(Pixel(310, 88, 2) == frontColor, "Releasing the window swapped the two snow layers");
        Stack(0, back, front);
        Render();
        Check(Pixel(310, 88, 2) != frontColor, "Changing Z order did not change which bank was on top");
        for (int i = 0; i < 80; i++)
        {
            int x = 70 + (i % 40) * 11;
            Stack(0, front with { Bounds = new Rect(x, 87 + i % 7, 440, 180) }, back);
            Check(field.VisibleBank(8) == moving && field.VisibleBank(7) == old &&
                old.DepthAt(150) == depth, "An overlap replaced or altered a resting bank");
            Render();
            Check(Pixel(310, 83) > 230, "Overlapping and separating windows caused a blank frame");
        }
        Stack(0, front with { Bounds = new Rect(100, 30, 440, 180) }, back);
        Render();
        Check(Pixel(310, 83) == 0, "Rear snow bled through an opaque window");
        Stack(0, back);
        Render();
        Check(Pixel(310, 83) > 230 && field.VisibleBank(7) == old, "Uncovering a crest required a growth tick");
        for (int i = 0; i < 12; i++)
            field.Update(Ledges(i % 2 == 0 ? 410 : 40), .016, 0, 7, independentMotion: true);
        Check(old.Painted && old.DepthAt(150) > .4 && field.Powder.Count > 0,
            "A fast drag shed the entire bank and left a blank title bar");
    }

    private static void CheckUnevenBanks()
    {
        var field = new SnowPlayfield();
        field.Measure(new Size(800, 440));
        field.Arrange(new Rect(0, 0, 800, 440));
        field.UpdateLayout();
        Frame left = new(7, new Rect(40, 90, 360, 165));
        Frame right = new(12, new Rect(400, 93, 300, 180));
        void Stack(double elapsed, params Frame[] windows) =>
            field.Update(SnowWindowSurvey.VisibleEdges(windows, 800, 440), elapsed, 100, stack: windows);
        Stack(28, left);
        Stack(5, right, left);
        double depth = field.DepthAt(7, 360);
        var failures = new List<string>();
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        {
            int width = (int)(800 * scale);
            var bitmap = new RenderTargetBitmap(width, (int)(120 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var pixels = new byte[width * bitmap.PixelHeight * 4];
            foreach (int overlap in new[] { 0, 5, 40 })
            foreach (int delta in new[] { 3, 0, -3 })
            {
                int x = 400 - overlap;
                var shifted = right with { Bounds = new Rect(x, 90 + delta, 300, 180) };
                void Render(params Frame[] stack)
                {
                    Stack(0, stack);
                    bitmap.Clear();
                    bitmap.Render(field);
                    bitmap.CopyPixels(pixels, width * 4, 0);
                }
                int seam = (int)Math.Round(x * scale);
                var samples = Enumerable.Range(seam - 4, 8).ToArray();
                if (overlap > 0)
                {
                    // The silhouette must be the union of the two original
                    // crests. Their undersides can now cross at different heights.
                    Render(left);
                    var tops = samples.Select(px => Column(px).Top).ToArray();
                    Render(shifted);
                    for (int i = 0; i < samples.Length; i++)
                        tops[i] = Math.Min(tops[i], Column(samples[i]).Top);
                    Render(shifted, left);
                    for (int i = 0; i < samples.Length; i++)
                    {
                        var actual = Column(samples[i]);
                        if (Math.Abs(actual.Top - tops[i]) > 1 || actual.Bottom <= actual.Top)
                            failures.Add($"Missing independent crest at {scale}x, overlap {overlap}, offset {delta}");
                    }
                    continue;
                }
                Render(shifted, left);
                if (scale == 1 && delta == 3 && overlap == 0)
                {
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, new Int32Rect(300, 65, 200, 46))));
                    using var output = File.Create("snow-uneven.png");
                    png.Save(output);
                }
                (int Top, int Bottom, int Shade) Column(int px)
                {
                    int top = bitmap.PixelHeight, bottom = 0;
                    for (int y = 0; y < bitmap.PixelHeight; y++)
                        if (pixels[(y * width + px) * 4 + 3] >= 128)
                        {
                            top = Math.Min(top, y);
                            bottom = y;
                        }
                    return (top, bottom, pixels[((int)(90 * scale) * width + px) * 4 + 2]);
                }
                for (int px = seam - 3; px <= seam + 3; px++)
                {
                    var a = Column(px - 1);
                    var b = Column(px);
                    if (Math.Abs(a.Top - b.Top) > 1 || Math.Abs(a.Bottom - b.Bottom) > 1 ||
                        Math.Abs(a.Shade - b.Shade) > 6 || a.Bottom <= a.Top)
                    {
                        failures.Add($"scale {scale}, overlap {overlap}, offset {delta}: {a} to {b}");
                        break;
                    }
                }
            }
            // A central window can join at two different levels. Neither
            // neighbour should tint the whole window when it moves by 3 DIPs.
            byte Shade(int x) => pixels[((int)(90 * scale) * width + (int)(x * scale)) * 4 + 2];
            Frame middle = new(21, new Rect(300, 90, 200, 145));
            Stack(15, middle);
            bitmap.Clear();
            bitmap.Render(field);
            bitmap.CopyPixels(pixels, width * 4, 0);
            byte original = Shade(400);
            Stack(0, new Frame(20, new Rect(40, 87, 260, 165)), middle,
                new Frame(22, new Rect(500, 93, 220, 180)));
            bitmap.Clear();
            bitmap.Render(field);
            bitmap.CopyPixels(pixels, width * 4, 0);
            if (Math.Abs(Shade(299) - Shade(301)) > 6 || Math.Abs(Shade(499) - Shade(501)) > 6 ||
                Shade(400) != original)
                failures.Add($"Three-window gradient mismatch at scale {scale}");
        }
        Stack(0, left);
        Check(field.DepthAt(7, 360) == depth, "Joining changed the original snow profile");
        Check(failures.Count == 0, "Hard step at a bank join: " + string.Join("; ", failures.Take(4)));
    }

    private static void CheckRestoredProfile()
    {
        var field = new SnowPlayfield();
        field.Measure(new Size(800, 440));
        field.Arrange(new Rect(0, 0, 800, 440));
        field.SetPlaying(true);
        field.UpdateLayout();
        field.Update(Ledges(40), 30, 100);
        var toys = field.Children.OfType<SnowToys>().Single();
        Check(toys.PickUp(new Point(130, 85)), "Cannot create a passenger on the restored bank");
        toys.Release();
        var ball = (DrawingVisual)VisualTreeHelper.GetChild(toys, 0);
        var bank = field.VisibleBank(7)!;
        var before = toys.Item(0);
        double depth = field.DepthAt(7, 90);
        field.Update([], 0, 0);
        field.SetRestoring(7, true);
        field.Update(Ledges(40), 0, 0);
        field.AdvanceMotion(.07);
        Check(bank.Visual.Opacity is > 0 and < 1 && ball.Opacity == bank.Visual.Opacity &&
            ball.Transform == null && bank.Visual.Transform == null && toys.Item(0) == before,
            "The figure jumped ahead of its restoring support");
        field.SetRestoring(7, false);
        Check(!field.InMotion && bank.Visual.Opacity == 1 && ball.Opacity == 1 &&
            bank.Visual.Transform == null && ball.Transform == null && field.DepthAt(7, 90) == depth,
            "An immediate drag retained the restore animation or changed the bank");
        field.SetRestoring(7, true);
        field.ClearSnow();
        Check(!field.InMotion && field.BankCount == 0, "Clearing snow retained a pending restore");
    }

    private static void CheckBankSeams()
    {
        var field = new SnowPlayfield();
        field.Measure(new Size(800, 440));
        field.Arrange(new Rect(0, 0, 800, 440));
        field.UpdateLayout();
        Frame left = new(7, new Rect(40, 90, 360, 165));
        Frame right = new(12, new Rect(400, 90, 300, 180));
        void Stack(params Frame[] stack) => field.Update(SnowWindowSurvey.VisibleEdges(stack, 800, 440),
            0, 0, stack: stack, independentMotion: true);
        Stack(left, right);
        field.Update(SnowWindowSurvey.VisibleEdges([left, right], 800, 440), 30, 100, stack: [left, right]);
        var issues = new List<string>();
        void Expect(bool ok, string error) { if (!ok) issues.Add(error); }
        foreach (double scale in new[] { 1, 1.25, 1.5, 2 })
        {
            int width = (int)(800 * scale);
            var bitmap = new RenderTargetBitmap(width, (int)(120 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            var pixels = new byte[width * bitmap.PixelHeight * 4];
            void Render(string? name = null)
            {
                bitmap.Clear();
                bitmap.Render(field);
                bitmap.CopyPixels(pixels, width * 4, 0);
                if (scale != 1 || name == null) return;
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, new Int32Rect(300, 62, 200, 46))));
                using var output = File.Create($"snow-{name}.png");
                encoder.Save(output);
            }
            int Alpha(double x, double y) => pixels[((int)(y * scale) * width + (int)(x * scale)) * 4 + 3];
            foreach (int overlap in new[] { 0, 1, 6, 40 })
            {
                int seam = 400 - overlap;
                Stack(right with { Bounds = new Rect(seam, 90, 300, 180) }, left);
                Render(overlap == 0 ? "abutting" : overlap == 40 ? "overlap" : null);
                for (int x = (int)(seam * scale) - 3; x <= (int)(seam * scale) + 3; x++)
                    Expect(Alpha((x + .5) / scale, 87) >= 230, $"gap at {x}px, overlap {overlap}, scale {scale}");
            }
            Stack(left, right with { Bounds = new Rect(410, 90, 300, 180) });
            Render();
            Expect(Alpha(404, 89) == 0 && Alpha(399.5, 84) < 70, "Separated windows lost their free corners");
            Frame popup = new(18, new Rect(350, 20, 90, 66), false, 0);
            Stack(popup, left);
            Render("popup");
            Expect(Alpha(360, 84) == 0 && Alpha(360, 88) >= 230 && field.LandingHeights![90] < 90,
                "A menu above the frame punched a full-height hole in the bank");
            Stack(popup with { Bounds = new Rect(350, 92, 90, 120) }, left);
            Render();
            Expect(Alpha(360, 88) >= 230 && Alpha(360, 93) == 0, "Snow overhang leaked onto a foreground window");
            Stack(left, popup);
            Render();
            Expect(Alpha(360, 84) >= 230 && Alpha(360, 93) >= 230, "Reordering windows left a stale cutout");
        }
        // A pointer passing over an opaque menu must not brush the bank
        // behind it, even when the bottom two DIPs remain visible.
        Frame[] covered = [new(18, new Rect(160, 10, 100, 79), false, 0), left];
        Stack(covered);
        double before = field.DepthAt(7, 160);
        field.Update(SnowWindowSurvey.VisibleEdges(covered, 800, 440), .016, 0,
            from: new Point(180, 85), to: new Point(220, 85), stack: covered);
        Expect(field.DepthAt(7, 160) == before, "A pointer over a floating menu carved snow behind it");
        Check(issues.Count == 0, string.Join("; ", issues.Distinct()));
    }

    private static void CheckMovingMasks()
    {
        var area = new Rect(300, 240, 200, 200);
        var anchor = new Point(400, 340);
        var local = new Rect(-100, -100, 200, 200);
        Frame support = new(7, new Rect(250, 440, 350, 130));
        var curved = new Frame(1, new Rect(400, 340, 160, 150), Corner: 17);
        var mask = SnowOcclusion.Clip([curved, support], 7, anchor, local);
        Check(mask != null && mask.FillContains(new Point(2, 2)) && !mask.FillContains(new Point(12, 12)),
            "The top-left window corner cut a square notch in the ball");
        var square = curved with { Corner = 0 };
        Check(SnowOcclusion.Changed([curved], [square], 7, area) &&
            SnowOcclusion.Clip([square], 7, anchor, local)?.FillContains(new Point(2, 2)) == false,
            "A squared window retained the rounded mask");
        var bottom = curved with { Bounds = new Rect(400, 190, 160, 150) };
        Check(SnowOcclusion.Clip([bottom], 7, anchor, local)?.FillContains(new Point(2, -2)) == true,
            "The bottom-left window corner cut into a ball");
        Frame[] previous = [support];
        Geometry? clip = null;
        // Move two overlapping app edges past a stationary ball. The third
        // window is behind the support and must never affect its silhouette.
        for (int i = 0; i <= 80; i++)
        {
            Frame[] stack = [new(1, new Rect(210, i * 5, 420, 120), false),
                new(2, new Rect(480 - i * 4, 225, 160, 260)), support, new(3, area)];
            if (SnowOcclusion.Changed(previous, stack, 7, area))
                clip = SnowOcclusion.Clip(stack, 7, anchor, local);
            for (double y = 245.5; y < area.Bottom; y += 14)
                for (double x = 304.5; x < area.Right; x += 17)
                {
                    var point = new Point(x, y);
                    bool visible = !stack[0].Bounds.Contains(point) && !stack[1].Bounds.Contains(point);
                    Check((clip?.FillContains(point - (Vector)anchor) ?? true) == visible,
                        "A moving edge left a stale mask or clipped the wrong side of a snowball");
                }
            previous = stack;
        }
        Check(!SnowOcclusion.Changed([new(1, new Rect(10, 50, 60, 120)), support],
            [new(1, new Rect(30, 65, 60, 120)), support], 7, area),
            "An unrelated window movement invalidated a stationary ball");
    }

    private static void CheckGravity(SnowPlayfield field)
    {
        var toys = field.Children.OfType<SnowToys>().Single();
        field.SetPlaying(true);
        foreach (int hz in new[] { 30, 60, 100, 120, 144 })
        {
            field.ClearSnow();
            field.Update([], 0, 0, stack: [], independentMotion: true);
            Check(toys.PickUp(new Point(120, toys.Floor - 5)), "No snow for gravity test");
            for (int i = 0; i < 22; i++) toys.MoveHeld(new Point(120, 75));
            double y = toys.Item(0).Center.Y;
            toys.Release();
            for (int frame = 1; frame <= hz / 2; frame++)
            {
                if (frame % 3 == 0) field.Update([], .033, 0, independentMotion: true);
                field.AdvanceMotion(1d / hz);
                double t = (double)frame / hz;
                Check(Math.Abs(toys.Item(0).Center.Y - y - 540 * t * t) < .01,
                    $"A {hz} Hz fall skipped a frame or advanced twice");
            }
            for (int frame = 0; frame < hz * 4; frame++) field.AdvanceMotion(1d / hz);
            Check(!field.InMotion && Math.Abs(toys.Item(0).Center.Y + toys.Item(0).Radius - toys.Floor) < .01,
                $"The {hz} Hz simulation did not go idle on landing");
        }
        field.ClearSnow();
        field.SetPlaying(false);
    }

    private static void CheckOverlap(SnowPlayfield field, Grid fixture)
    {
        var toys = field.Children.OfType<SnowToys>().Single();
        field.SetPlaying(true);
        Frame support = new(7, new Rect(40, 90, 360, 165));
        void Stack(params Frame[] stack)
        {
            field.Update(SnowWindowSurvey.VisibleEdges(stack, 800, 440), .016, 0, stack: stack);
            fixture.UpdateLayout();
        }
        bool Hit(Visual root, double x, double y) => VisualTreeHelper.HitTest(root, new Point(x, y)) != null;
        Stack(support);
        field.Update(Ledges(40), 30, 100);
        Check(toys.PickUp(new Point(130, 85)), "Missing snow on test window");
        toys.Release();
        var ball = toys.Item(0);
        double x = ball.Center.X, y = ball.Center.Y;
        double side = ball.Radius * .65;
        Check(Hit(toys, x, y), "Resting figure is not reachable");
        Stack(new Frame(19, new Rect(x - 1, 25, 160, 170)), support);
        Check(Hit(toys, x - side, y) && !Hit(toys, x + side, y),
            "Covering the contact point hid the whole snowball or leaked hit targets");
        Stack(new Frame(19, new Rect(21, y + 1, 410, 110)), support);
        Check(Hit(toys, x, y - side) && !Hit(toys, x, y + side),
            "The figure above a completely hidden ledge should still be visible");
        Stack(new Frame(19, new Rect(21, 20, 410, 200)), support);
        Check(!Hit(toys, x, y), "A hidden figure intercepted clicks through a foreground window");
        Stack(support, new Frame(19, new Rect(21, 20, 410, 200)));
        Check(Hit(toys, x, y) && toys.Item(0) == ball, "Changing z-order lost the original snowball");
        Stack(support with { Bounds = new Rect(40, ball.Radius, 360, 165) });
        Check(Math.Abs(toys.Item(0).Center.Y) < .01 && Hit(field, x, side), "Top-edge clipping displaced a ball");
        Stack(support);
        Check(toys.Item(0) == ball, "A partly offscreen figure lost its window anchor");
        // A foreground app can cover a section of the taskbar without supplying a ledge.
        var app = new Frame(20, new Rect(300, 0, 340, 420), false);
        var menu = new Frame(21, new Rect(500, 300, 200, 125), false);
        Stack(app, menu, support);
        double bottom = toys.Floor - 5;
        Check(Hit(field, 200, bottom) && !Hit(field, 340, bottom) && !Hit(field, 530, bottom) &&
              !Hit(field, 675, bottom) && Hit(field, 725, bottom) && !toys.PickUp(new Point(340, bottom)),
              "The taskbar snow covered an app or accepted a scoop under an overlapping menu");
        Stack(new Frame(19, new Rect(x - 1, 25, 160, 170)), app, menu, support);
        var bitmap = new RenderTargetBitmap(800, 440, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(field);
        var pixels = new byte[800 * 440 * 4];
        bitmap.CopyPixels(pixels, 800 * 4, 0);
        bool Painted(double px, double py) => pixels[((int)py * 800 + (int)px) * 4 + 3] != 0;
        Check(Painted(x - side, y) && !Painted(x + side, y) && Painted(200, bottom) &&
            !Painted(340, bottom) && !Painted(530, bottom) && Painted(725, bottom),
            "The rendered snow did not match the exposed parts of the ball and taskbar");
        Stack(new Frame(20, new Rect(0, 0, 800, 440), false), support);
        Check(!Hit(field, 200, bottom), "A maximized app retained a foreground strip of desktop snow");
        Stack(support);
        Check(Hit(field, 340, bottom), "Moving the app away did not reveal the original snow");
        field.SetBottomInset(0);
        fixture.UpdateLayout();
        Check(Hit(field, 200, 435) && !Hit(field, 200, bottom), "Changing the taskbar left a floating ridge");
        field.SetBottomInset(52);
        fixture.UpdateLayout();
        Check(Hit(field, 200, bottom) && !Hit(field, 200, 435), "Restoring the taskbar left snow over it");
        field.ClearSnow();
        field.SetPlaying(false);
    }

    private static void CheckSculpting(SnowPlayfield field, Grid fixture, List<Edge> edges)
    {
        var toys = field.Children.OfType<SnowToys>().Single();
        double y = toys.Floor - 5;
        Check(!toys.PickUp(new Point(120, y)), "Passive snow intercepted a scoop");
        field.SetPlaying(true);
        field.Update(edges, 25, 100);
        fixture.UpdateLayout();
        Check(VisualTreeHelper.HitTest(field, new Point(120, y)) != null &&
              VisualTreeHelper.HitTest(field, new Point(125, 86)) != null &&
              VisualTreeHelper.HitTest(field, new Point(580, 180)) == null, "Playable snow and transparent hit regions disagree");
        Check(!toys.PickUp(new Point(580, 180)), "A snowball appeared from empty air");
        double depth = field.DepthAt(7, 85);
        Check(toys.PickUp(new Point(125, 86)) && field.DepthAt(7, 85) < depth, "Scooping did not consume window snow");
        toys.MoveHeld(new Point(550, 170));
        toys.Release();
        for (int i = 0; i < 180; i++) field.Update(edges, 1d / 60, 0);
        Check(Math.Abs(toys.Item(0).Center.Y + toys.Item(0).Radius - toys.Floor) < .1, "Thrown snow never settled");
        field.ClearSnow();
        field.Update(edges, 25, 100);
        Check(toys.PickUp(new Point(135, 87)), "Could not gather a supported ball");
        toys.Release();
        field.Update(Ledges(41), .032, 0, 7);
        Check(Math.Abs(toys.Item(0).Center.X - 136) < .1, "A resting ball did not follow its window");
        field.Update([], .032, 0);
        for (int i = 0; i < 180; i++) field.Update([], 1d / 60, 0);
        Check(Math.Abs(toys.Item(0).Center.Y + toys.Item(0).Radius - toys.Floor) < .1, "A closed window stranded a hidden ball");
        field.ClearSnow();
        field.Update(edges, 25, 100);
        Check(toys.PickUp(new Point(310, 87)), "Could not gather a ball at the far end of a window");
        toys.Release();
        var narrowed = SnowWindowSurvey.VisibleEdges([new Frame(7, new Rect(40, 90, 160, 165))], 800, 440);
        for (int i = 0; i < 120; i++) field.Update(narrowed, 1d / 60, 0);
        Check(Math.Abs(toys.Item(0).Center.Y + toys.Item(0).Radius - toys.Floor) < .1,
            "Narrowing a window left an invisible ball attached to its missing edge");
        field.ClearSnow();
        field.Update(edges, 25, 100);
        Check(toys.PickUp(new Point(60, y)), "Could not gather bottom snow");
        for (int x = 70; x <= 340; x += 10) toys.MoveHeld(new Point(x, y));
        Check(toys.Item(0).Radius > 60 && toys.Item(0).Radius <= toys.Floor / 4.2,
            "Rolling through fresh snow did not grow a large, screen-safe snowball");
        for (int i = 0; i < 8; i++) toys.MoveHeld(new Point(340, y));
        toys.Release();
        for (int stage = 1; stage <= 2; stage++)
        {
            var lower = toys.Item(0);
            Check(toys.PickUp(new Point(730, y)), "Missing fresh snow for another layer");
            for (int x = 720; x >= 620; x -= 10) toys.MoveHeld(new Point(x, y));
            double top = toys.Floor - lower.Radius * (stage == 1 ? 2 : 3.2);
            toys.MoveHeld(new Point(lower.Center.X, top));
            toys.Release();
            Check(toys.Count == 1 && toys.Item(0).Layers == stage + 1, "Could not hand-stack a snowman");
        }
        Check(toys.PickUp(new Point(425, y)), "Missing snow for the second snowball");
        toys.MoveHeld(new Point(620, y));
        field.Update(edges, .016, 0);
        fixture.UpdateLayout();
        var bitmap = new RenderTargetBitmap(800, 440, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(fixture);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = File.Create("snow-figures.png")) encoder.Save(output);
        field.ClearSnow();
        for (int i = 0; i < SnowToys.Limit; i++)
        {
            field.Update(edges, 20, 100);
            Check(toys.PickUp(new Point(12 + i * 24, y)), "Stopped accepting fresh snow too soon");
            toys.Release();
        }
        Check(!toys.PickUp(new Point(780, y)) && toys.Count == SnowToys.Limit, "Snowball budget exceeded");
        field.ClearSnow();
        field.SetPlaying(false);
        Check(toys.Count == 0 && !field.IsHitTestVisible, "Left playable figures after clearing snow");
    }

    internal static async Task CheckNativeFrame(Window host)
    {
        bool wasTopmost = host.Topmost;
        try
        {
            host.Topmost = true;
            VerifyFlakeSurface(host);
            await VerifyMovementAndPopup(host);
        }
        finally { host.Topmost = wasTopmost; }
    }

    internal static async Task MeasureDesktopAsync()
    {
        var options = new DesktopEffectsWindow.Options { Snow = true, InFullscreen = true };
        var overlays = MonitorService.GetAll().Select(m => new DesktopEffectsWindow(m, options)).ToArray();
        using var process = Process.GetCurrentProcess();
        Console.WriteLine($"Snow load PID {process.Id}, {Environment.ProcessorCount} logical processors, {overlays.Length} displays");
        try
        {
            foreach (var overlay in overlays) overlay.Start();
            await Task.Delay(1500);
            foreach (int density in new[] { 100, 200 })
            {
                options.Density = density;
                var counts = new int[overlays.Length];
                var samples = overlays.Select((_, i) => (Action)(() => System.Threading.Interlocked.Increment(ref counts[i]))).ToArray();
                for (int i = 0; i < overlays.Length; i++)
                {
                    overlays[i].Refresh();
                    overlays[i].SnowPresented += samples[i];
                }
                var start = process.TotalProcessorTime;
                long allocated = GC.GetTotalAllocatedBytes();
                var watch = Stopwatch.StartNew();
                await Task.Delay(4500);
                double elapsed = watch.Elapsed.TotalSeconds;
                double cpu = (process.TotalProcessorTime - start).TotalSeconds / elapsed / Environment.ProcessorCount;
                Console.WriteLine($"Density {density}%: {cpu:P2} CPU, {(GC.GetTotalAllocatedBytes() - allocated) / elapsed / 1024:F0} KiB/s allocated, " +
                    $"frames/s per display: {string.Join(", ", counts.Select(n => (n / elapsed).ToString("F1")))}");
                for (int i = 0; i < overlays.Length; i++) overlays[i].SnowPresented -= samples[i];
                if (DesktopTools.UI.Motion.Enabled) Check(counts.All(n => n > 45), "An overlay stopped presenting");
            }
        }
        finally { foreach (var overlay in overlays) overlay.Close(); }
        Check(overlays.All(w => w.FallingLayer == 0 && !w.PhysicsRunning), "Standalone snow retained resources");
    }

    internal static async Task VerifyRestoreAsync(SnowPlayfield field, DesktopEffectsWindow overlay,
        IReadOnlyDictionary<MonitorInfo, SnowPlayfield> displays)
    {
        var display = overlay.Display;
        var fixture = new Window
        {
            Title = "Snow restore fixture", Width = 370, Height = 190, Topmost = true,
            Background = Brushes.DarkSlateGray, WindowStartupLocation = WindowStartupLocation.Manual
        };
        var states = new List<bool>();
        var hwnd = new WindowInteropHelper(fixture).EnsureHandle();
        void Changed(nint window, bool minimized)
        {
            if (window == hwnd) states.Add(minimized);
        }
        SnowWindowFollower.MinimizeChanged += Changed;
        try
        {
            fixture.Show();
            int x = (int)display.WorkingArea.Left + 180, y = (int)display.WorkingArea.Top + 230;
            const int flags = 0x01 | 0x04 | 0x10;
            Check(NativeMethods.SetWindowPos(hwnd, 0, x, y, 0, 0, flags), "Cannot place restore fixture");
            await Task.Delay(600);
            var bank = field.VisibleBank(hwnd) ?? throw new Exception("Test window did not collect snow");
            fixture.WindowState = WindowState.Minimized;
            await Task.Delay(400);
            Check(field.VisibleBank(hwnd) == null, "A floating bank remained after minimizing");
            fixture.WindowState = WindowState.Normal;
            var reveal = Stopwatch.StartNew();
            var levels = new List<double>();
            double firstVisible = -1;
            while (reveal.ElapsedMilliseconds < 550)
            {
                if (field.VisibleBank(hwnd) is { } visible)
                {
                    if (visible.Visual.Opacity > 0 && firstVisible < 0) firstVisible = reveal.Elapsed.TotalMilliseconds;
                    if (levels.Count == 0 || levels[^1] != visible.Visual.Opacity) levels.Add(visible.Visual.Opacity);
                }
                await Task.Delay(5);
            }
            Check(ReferenceEquals(field.VisibleBank(hwnd), bank), "Restoring reset the window's snow profile");
            Check(states.Contains(true) && states.LastOrDefault() == false, "Missing minimize or restore event");
            if (SystemParameters.MinimizeAnimation)
            {
                Console.WriteLine($"Restore: first visible snow {firstVisible:F1} ms, {levels.Count} opacity levels");
                Check(levels.Count(x => x > 0 && x < 1) >= 3 && levels.SequenceEqual(levels.Order()) &&
                    bank.Visual.Opacity == 1 && bank.Visual.Transform == null,
                    "The restored ridge popped into view or retained a transition transform");
            }
            var before = bank.Origin;
            for (int i = 1; i <= 16; i++)
            {
                Check(NativeMethods.SetWindowPos(hwnd, 0, x + 5*i, y + 2*i, 0, 0, flags), "Cannot move restore fixture");
                await Task.Delay(16);
            }
            await Task.Delay(80);
            Check(Math.Abs(bank.Origin.X - before.X - 80/display.ScaleX) < 1 &&
                  Math.Abs(bank.Origin.Y - before.Y - 32/display.ScaleY) < 1, "Bank missed final position after restore");
            overlay.DragChanged(hwnd, true);
            try
            {
                var strip = overlay.MovingLayer.Handle;
                Check(strip != 0 && NativeMethods.IsWindowVisible(strip), "No native drag strip");
                Check(overlay.MovingLayer.HasCoverage, "Drag strip has no visible snow pixels");
                Check(NativeMethods.GetWindowRect(strip, out var first), "Cannot query native drag strip");
                Check(first.Bottom - first.Top <= 42 * display.ScaleY, "Drag allocated a full-screen layer");
                for (int i = 1; i <= 10; i++)
                {
                    int dx = i == 9 ? 76 : i * 2, dy = i % 2 == 0 ? 2 : -2;
                    Check(NativeMethods.SetWindowPos(hwnd, 0, x + 80 + dx, y + 32 + dy, 0, 0, flags),
                        "Could not move native strip fixture");
                    var start = Stopwatch.GetTimestamp();
                    bool InPosition() => NativeMethods.GetWindowRect(strip, out var rect) &&
                        rect.Left == first.Left + dx && rect.Top == first.Top + dy;
                    while (!InPosition() && Stopwatch.GetElapsedTime(start).TotalMilliseconds < 100) await Task.Delay(1);
                    Check(InPosition(), "Native strip lagged behind its window");
                }
            }
            finally { overlay.DragChanged(hwnd, false); }
            Check(overlay.MovingLayer.Handle == 0 && VisualTreeHelper.GetParent(bank.Visual) != null, "Drag left a ghost or lost the original drawing");
            Console.WriteLine("PASS native snow strip movement, reversals and handoff");
            // Drive the real HWND and location hooks without moving the user's
            // cursor. Each burst changes direction before the dispatcher runs.
            var latencies = new List<double>();
            var afterMove = new List<double>();
            for (int burst = 0; burst < 6; burst++)
            {
                overlay.DragChanged(hwnd, true);
                try
                {
                    for (int step = 0; step < 6; step++)
                    {
                        int dx = (burst % 2 == 0 ? step : 5 - step) * 55;
                        int dy = (step % 2 == 0 ? 1 : -1) * 68;
                        bool Aligned() => Math.Abs(bank.Origin.X - before.X - dx / display.ScaleX) < 1 &&
                            Math.Abs(bank.Origin.Y - before.Y - dy / display.ScaleY) < 1;
                        var applied = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
                        void Observe()
                        {
                            if (Aligned()) applied.TrySetResult(Stopwatch.GetTimestamp());
                        }
                        bank.PositionChanged += Observe;
                        try
                        {
                            var started = Stopwatch.GetTimestamp();
                            foreach (int offset in new[] { -30, 35, 0 })
                                Check(NativeMethods.SetWindowPos(hwnd, 0, x + dx + offset, y + dy, 0, 0, flags),
                                    "Could not move fast drag fixture");
                            var lastMove = Stopwatch.GetTimestamp();
                            var finished = await applied.Task.WaitAsync(TimeSpan.FromMilliseconds(250));
                            latencies.Add(Stopwatch.GetElapsedTime(started, finished).TotalMilliseconds);
                            afterMove.Add(Math.Max(0, Stopwatch.GetElapsedTime(lastMove, finished).TotalMilliseconds));
                        }
                        finally { bank.PositionChanged -= Observe; }
                        Check(Aligned() && ReferenceEquals(field.VisibleBank(hwnd), bank), "Fast reversal lost the bank");
                    }
                }
                finally { overlay.DragChanged(hwnd, false); }
                await Task.Delay(25);
            }
            latencies.Sort();
            afterMove.Sort();
            Console.WriteLine($"Fast drag: 108 moves, 36 latest positions, median {latencies[18]:F1} ms, p95 {latencies[34]:F1} ms, max {latencies[^1]:F1} ms (model, not compositor)");
            Console.WriteLine($"After final SetWindowPos: median {afterMove[18]:F2} ms, p95 {afterMove[34]:F2} ms, max {afterMove[^1]:F2} ms");
            var survey = new SnowWindowSurvey(display);
            survey.MinimizeChanged(hwnd, false);
            survey.Update(1.001, hwnd, 0, 0);
            Check(survey.Edges.Any(e => e.Handle == hwnd), "A live frame waited for a restore timer");
            survey.BeginDrag(hwnd);
            survey.Update(1.06, hwnd, 0, 0);
            Check(survey.Edges.Any(e => e.Handle == hwnd), "Immediate drag did not reclaim the restoring frame");
            survey.MinimizeChanged(hwnd, false);
            survey.Update(2.01, hwnd, 0, 0);
            survey.Update(2.10, hwnd, 0, 0);
            Check(survey.Edges.Any(e => e.Handle == hwnd), "A restored window waited for the entire shell animation");
            survey.Update(2.25, hwnd, 0, 0);
            Check(survey.Edges.Any(e => e.Handle == hwnd), "Delayed bank did not reappear");
            Console.WriteLine("PASS native minimize, restore, immediate drag and 16 window moves");
            // A non-activating always-on-top palette can appear and disappear
            // between surveys without a foreground or position change.
            var popup = new Window
            {
                Width = 165, Height = 110, Topmost = true, ShowActivated = false,
                WindowStyle = WindowStyle.SingleBorderWindow, ShowInTaskbar = false, Background = Brushes.SlateGray,
                WindowStartupLocation = WindowStartupLocation.Manual
            };
            try
            {
                var menu = new WindowInteropHelper(popup).EnsureHandle();
                var point = bank.Origin;
                int px = (int)Math.Round(display.Bounds.Left + (point.X + 80) * display.ScaleX);
                int py = (int)Math.Round(display.Bounds.Top + (point.Y - 48) * display.ScaleY);
                Check(NativeMethods.SetWindowPos(menu, 0, px, py, 0, 0, flags), "Cannot place palette");
                var sample = new Point(120, -1);
                bool Covered() => bank.Visual.Clip?.FillContains(sample) == false;
                Check(!Covered(), "Palette fixture started behind another window");
                popup.Show();
                var watch = Stopwatch.StartNew();
                while (!Covered() && watch.ElapsedMilliseconds < 180) await Task.Delay(5);
                Check(Covered(), "New floating window failed to mask the bank promptly");
                popup.Hide();
                watch.Restart();
                while (Covered() && watch.ElapsedMilliseconds < 180) await Task.Delay(5);
                Check(!Covered(), "Closing a palette left a stale hole in the bank");
            }
            finally { popup.Close(); }
            fixture.WindowState = WindowState.Minimized;
            await Task.Delay(350);
            fixture.WindowState = WindowState.Normal;
            await Task.Delay(130);
            fixture.WindowState = WindowState.Minimized;
            await Task.Delay(350);
            Check(field.VisibleBank(hwnd) == null, "A cancelled restore left floating snow");
            fixture.WindowState = WindowState.Normal;
            await Task.Delay(450);
            Check(ReferenceEquals(field.VisibleBank(hwnd), bank) && bank.Visual.Opacity == 1 &&
                bank.Visual.Transform == null, "A second restore retained the interrupted transition");
            foreach (var (other, target) in displays)
            {
                if (other.Id == display.Id) continue;
                async Task MoveTo(int left, int top, bool here, bool there)
                {
                    Check(NativeMethods.SetWindowPos(hwnd, 0, left, top, 0, 0, flags), "Cannot move between monitors");
                    bool Ready() => (field.VisibleBank(hwnd) != null) == here && (target.VisibleBank(hwnd) != null) == there;
                    var watch = Stopwatch.StartNew();
                    while (!Ready() && watch.ElapsedMilliseconds < 250) await Task.Delay(4);
                    Check(Ready(), $"Stale snow at display boundary ({left}, {top}): " +
                        $"here {field.VisibleBank(hwnd)?.Origin} (expected {here}), " +
                        $"there {target.VisibleBank(hwnd)?.Origin} (expected {there})");
                }
                double top = Math.Max(display.WorkingArea.Top, other.WorkingArea.Top) + 115;
                double seam = Math.Max(display.Bounds.Left, other.Bounds.Left);
                if (Math.Min(display.Bounds.Right, other.Bounds.Right) == seam &&
                    top + 50 < Math.Min(display.WorkingArea.Bottom, other.WorkingArea.Bottom))
                    await MoveTo((int)seam - 130, (int)top, true, true);
                await MoveTo((int)other.WorkingArea.Left + 120, (int)other.WorkingArea.Top + 160, false, true);
                await MoveTo(x, y, true, false);
                Check(ReferenceEquals(field.VisibleBank(hwnd), bank), "A display round trip reset the bank");
                Console.WriteLine($"PASS physical monitor round trip {display.Bounds.Size} to {other.Bounds.Size}");
            }
        }
        finally
        {
            SnowWindowFollower.MinimizeChanged -= Changed;
            fixture.Close();
        }
    }

    private static void VerifyFlakeSurface(Window host)
    {
        var monitor = MonitorService.GetForWindow(host);
        var bounds = new Rect(monitor.Bounds.Left, monitor.Bounds.Top, 96, 80);
        using var surface = DesktopSnowLayer.TryCreate(new MonitorInfo("fixture", bounds, bounds, 2, 2),
            new WindowInteropHelper(host).Handle) ?? throw new Exception("Missing snow surface");
        Check(surface.Present([new(5.25, 7.25, 2, 2, 2), new(48, 40, 2, 2, 1)]) &&
              surface.AlphaAt(10, 14) == 215 && surface.AlphaAt(95, 79) > 0 && surface.AlphaAt(8, 24) == 0,
              "Incorrect native flake position, alpha or high-DPI clipping");
        Check(surface.Present([new(-1, -1, 3, 3, 3)]) && surface.AlphaAt(0, 0) > 0 &&
              surface.AlphaAt(10, 14) == 0 && surface.AlphaAt(95, 79) == 0,
              "A clipped or moving flake left a trail");
        Check(surface.Present([new(1.25, 1.25, 1, 1, 2)], [new(18.25, 20.25, 2, 2, 4)]) &&
              surface.AlphaAt(2, 2) == 215 && surface.AlphaAt(36, 40) == 235 &&
              surface.Present([]) && surface.AlphaAt(2, 2) == 0 && surface.AlphaAt(36, 40) == 0,
              "Ambient and loose snow did not share a clean native frame");
        Snowfall.Particle[] ambient = [new(5.25, 7.25, 2, 2, 2), new(46, 37, 2, 2, 1)];
        Check(surface.Present(ambient), "Cannot seed a static flake frame");
        long start = surface.UploadedPixels;
        for (int i = 0; i < 32; i++)
        {
            Check(surface.Present(ambient, [new(5.25 + i, 7.25, 2, 2, 4)]) &&
                surface.AlphaAt(10 + i * 2, 14) >= 235 && surface.AlphaAt(92, 74) > 0,
                "A moving particle damaged a stationary flake");
        }
        Check(surface.Present(ambient) && surface.AlphaAt(10, 14) == 215 && surface.AlphaAt(72, 14) == 0,
            "The last powder frame did not restore the snow beneath it");
        long pixels = surface.UploadedPixels - start;
        Console.WriteLine($"Moving powder over unchanged snow: {pixels} pixels uploaded over 33 frames");
        Check(pixels < 96 * 80 * 3, "Local powder motion uploaded the entire monitor repeatedly");
        Snowfall.Particle flake = new(5.25, 7.25, 2, 2, 4);
        Check(surface.Present(ambient, [flake, flake, flake]) && surface.AlphaAt(10, 14) > 235 &&
            surface.Present(ambient) && surface.AlphaAt(10, 14) == 215,
            "Overlapping powder left an extra layer over the static flakes");
        Check(surface.Present(ambient, [flake, flake]) && surface.Present([]) &&
            surface.AlphaAt(10, 14) == 0 && surface.AlphaAt(92, 74) == 0,
            "Changing the background replayed stale powder pixels");
        var handle = surface.Handle;
        surface.Dispose();
        Check(!NativeMethods.IsWindow(handle) && !surface.Present([]), "A released snow surface still accepts frames");
    }

    private static async Task VerifyMovementAndPopup(Window host)
    {
        var handle = new WindowInteropHelper(host).Handle;
        var monitor = MonitorService.GetForWindow(host);
        var survey = new SnowWindowSurvey(monitor);
        survey.Update(0, handle, 0, 0, true);
        Check(NativeMethods.GetWindowRect(handle, out var rect), "Could not read the native test frame");
        var ledge = survey.Edges.FirstOrDefault(e => e.Handle == handle);
        Check(ledge.Handle == handle, "The DTools main window cannot collect snow");
        VerifyClippedDrag(monitor, survey, handle);
        var adjacentBounds = new Rect(rect.Right + 15, rect.Top - 100, 440, 500);
        var adjacent = new SnowWindowSurvey(new MonitorInfo("adjacent", adjacentBounds, adjacentBounds, 1.5, 1.5));
        adjacent.Update(0, handle, 0, 0, true);
        Check(!adjacent.Windows.Any(w => w.Handle == handle), "Fixture started on both sides of the test seam");
        const int flags = 0x01 | 0x04 | 0x10;
        try
        {
            Check(NativeMethods.SetWindowPos(handle, 0, rect.Left + 26, rect.Top + 18, 0, 0, flags), "Could not move test frame");
            Check(survey.Update(.016, handle, 0, 0) == handle, "The moving foreground window waited for a full survey");
            var moved = survey.Edges.First(e => e.Handle == handle);
            Check(Math.Abs(moved.Top - ledge.Top - 18 / monitor.ScaleY) < .1 &&
                  Math.Abs(moved.Window.Bounds.Left - ledge.Window.Bounds.Left - 26 / monitor.ScaleX) < .1,
                "Foreground movement lost the DWM inset or monitor scale");
            var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Moved(nint hwnd)
            {
                if (hwnd == handle && survey.MarkMoved(hwnd)) arrived.TrySetResult();
            }
            SnowWindowFollower.Moved += Moved;
            try
            {
                Check(NativeMethods.SetWindowPos(handle, 0, rect.Left + 41, rect.Top + 48, 0, 0, flags), "Could not move fixture");
                await arrived.Task.WaitAsync(TimeSpan.FromSeconds(1));
                Check(NativeMethods.SetWindowPos(handle, 0, rect.Left + 54, rect.Top + 50, 0, 0, flags), "Could not move fixture again");
                Check(survey.Update(.025, handle, 0, 0, notifiedOnly: true) == handle, "Native notification did not move the ridge");
                var latest = survey.Edges.First(e => e.Handle == handle);
                Check(Math.Abs(latest.Top - ledge.Top - 50 / monitor.ScaleY) < .1 &&
                    Math.Abs(latest.Window.Bounds.Left - ledge.Window.Bounds.Left - 54 / monitor.ScaleX) < .1,
                    "A burst of notifications replayed an obsolete window position");
                var snapshot = survey.Windows;
                survey.Update(.03, handle, 0, 0, notifiedOnly: true);
                Check(ReferenceEquals(snapshot, survey.Windows), "An unchanged frame rebuilt the scene");
                await Task.Delay(60);
                Check(adjacent.MarkMoved(handle), "A window crossing onto another display waited for a rescan");
                adjacent.Update(.075, handle, 0, 0, notifiedOnly: true);
                Check(adjacent.Edges.Any(e => e.Handle == handle && e.Left == 0 && e.Right > 0),
                    "A window did not appear at the scaled display seam");
            }
            finally { SnowWindowFollower.Moved -= Moved; }
        }
        finally { NativeMethods.SetWindowPos(handle, 0, rect.Left, rect.Top, 0, 0, flags); }
        var content = new Border { Width = 260, Height = 190, Background = Brushes.DarkSlateBlue };
        var popup = new Popup { PlacementTarget = host, Placement = PlacementMode.Center, Child = content };
        try
        {
            popup.IsOpen = true;
            content.UpdateLayout();
            nint menu = ((HwndSource)PresentationSource.FromVisual(content)).Handle;
            Check(menu != 0 && NativeMethods.IsWindowVisible(menu), "Native popup fixture was not visible");
            var belowPopup = new SnowWindowSurvey(monitor);
            belowPopup.Update(.04, menu, handle, 0, true);
            Check(belowPopup.Windows.All(w => w.Handle != menu),
                "A menu above the snow cut a second rectangular hole through the figure");
            survey.Update(.05, menu, 0, 0, true);
            Check(!survey.Edges.Any(e => e.Handle == menu) && survey.Edges.Any(e => e.Handle == handle),
                "The popup cast a stray bank over the controls or suppressed its owner");
            Check(NativeMethods.SetWindowPos(menu, 0, (int)monitor.WorkingArea.Left + 120,
                (int)monitor.WorkingArea.Bottom - 125, 0, 0, flags), "Could not move popup to taskbar");
            await Task.Delay(80);
            survey.Update(.2, handle, 0, 0, true);
            Check(survey.TryBottomInset(handle, out double inset), "Missing taskbar bounds");
            double floor = monitor.Bounds.Height / monitor.ScaleY - inset;
            var popupFrame = survey.Windows.Single(w => w.Handle == menu);
            var mask = SnowOcclusion.Clip([popupFrame], 0, new Point(0, floor),
                new Rect(0, -24, monitor.Bounds.Width / monitor.ScaleX, 24));
            Check(mask != null && !mask.FillContains(new Point(popupFrame.Bounds.Left + 25, -5)) &&
                mask.FillContains(new Point(popupFrame.Bounds.Right + 25, -5)),
                "A native popup crossing the taskbar was missing from the snow mask");
            // A non-activating popup can move while the same window retains
            // focus. Its lower edge must not wait for the background survey.
            int priorBottom = (int)Math.Round(popupFrame.Bounds.Bottom * monitor.ScaleY + monitor.Bounds.Top);
            Check(NativeMethods.GetWindowRect(menu, out var beforeMove) &&
                NativeMethods.SetWindowPos(menu, 0, beforeMove.Left, beforeMove.Top - 48, 0, 0, flags),
                "Could not move the non-activating popup");
            survey.Update(.216, handle, 0, 0);
            var actualBottom = survey.Windows.Single(w => w.Handle == menu).Bounds.Bottom;
            Check(Math.Abs(actualBottom * monitor.ScaleY + monitor.Bounds.Top - (priorBottom - 48)) < 1,
                "Background-window clipping waited for the periodic survey");
        }
        finally { popup.IsOpen = false; }
        Console.WriteLine("Native frame movement and popup passed on " + monitor.Bounds.Size + " scale " + monitor.ScaleX);
    }

    private static void VerifyClippedDrag(MonitorInfo monitor, SnowWindowSurvey survey, nint handle)
    {
        var field = new SnowPlayfield();
        field.Measure(new Size(800, 440));
        field.Arrange(new Rect(0, 0, 800, 440));
        field.UpdateLayout();
        using var strip = new SnowDragStrip(monitor, field, survey);
        Frame support = new(handle, new Rect(50, 90, 360, 165));
        void Sync(params Frame[] stack)
        {
            field.Update(SnowWindowSurvey.VisibleEdges(stack, 800, 440), 30, 100, stack: stack);
            strip.Sync(handle, handle);
        }
        Sync(support);
        nint original = strip.Handle;
        Check(original != 0 && strip.HasCoverage, "No drag surface before occlusion");
        var mask = new Frame(-1, new Rect(235, 30, 250, 150), false, 0);
        for (int i = 0; i < 12; i++)
        {
            int x = 50 + i * 6;
            Sync(mask, support with { Bounds = new Rect(x, 90, 360, 165) });
            Check(strip.Handle == original && strip.HasCoverage && NativeMethods.GetWindowRect(original, out var r) &&
                r.Left == (int)Math.Round(monitor.Bounds.Left + x * monitor.ScaleX),
                "A partial overlap dropped or recreated the moving strip");
            int boundary = (int)Math.Round((235 - x) * monitor.ScaleX);
            Check(strip.AlphaAt(boundary - 2) > 0 && strip.AlphaAt(boundary + 2) == 0,
                "The moving strip retained an obsolete overlap mask");
        }
        Sync(support);
        Check(strip.Handle == original && strip.HasCoverage, "Uncovering a window lost its moving strip");
        bool AboveHost()
        {
            nint first = 0;
            NativeMethods.EnumWindows((window, _) =>
            {
                if (window != original && window != handle) return true;
                first = window;
                return false;
            }, 0);
            return first == original;
        }
        Frame crossing = new(-2, new Rect(160, 89, 400, 180));
        Sync(support, crossing);
        Check(strip.Handle == original && AboveHost(), "Foreground drag appeared under the rear bank");
        Sync(crossing, support);
        Check(strip.Handle == original && !AboveHost() && strip.HasCoverage, "Rear strip lost its position in the stack");
        Sync(support, crossing);
        Check(strip.Handle == original && AboveHost(), "Restacking did not put the moving bank back on top");
        Sync(mask with { Bounds = new Rect(0, 0, 600, 220) }, support);
        Check(strip.Handle == 0 && !NativeMethods.IsWindow(original), "A hidden bank left its drag strip on screen");
    }
}
