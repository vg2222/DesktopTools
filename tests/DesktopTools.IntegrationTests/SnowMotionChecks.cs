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

    internal static async Task VerifyRestoreAsync(SnowPlayfield field, DesktopEffectsWindow overlay)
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
            await Task.Delay(550);
            Check(ReferenceEquals(field.VisibleBank(hwnd), bank), "Restoring reset the window's snow profile");
            Check(states.Contains(true) && states.LastOrDefault() == false, "Missing minimize or restore event");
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
                            var finished = await applied.Task.WaitAsync(TimeSpan.FromMilliseconds(250));
                            latencies.Add(Stopwatch.GetElapsedTime(started, finished).TotalMilliseconds);
                        }
                        finally { bank.PositionChanged -= Observe; }
                        Check(Aligned() && ReferenceEquals(field.VisibleBank(hwnd), bank), "Fast reversal lost the bank");
                    }
                }
                finally { overlay.DragChanged(hwnd, false); }
                await Task.Delay(25);
            }
            latencies.Sort();
            Console.WriteLine($"Fast drag: 108 moves, 36 latest positions, median {latencies[18]:F1} ms, p95 {latencies[34]:F1} ms, max {latencies[^1]:F1} ms (model, not compositor)");
            var survey = new SnowWindowSurvey(display);
            survey.MinimizeChanged(hwnd, false, 1, true);
            survey.Update(1.05, hwnd, 0, 0);
            Check(survey.Edges.All(e => e.Handle != hwnd), "A bank appeared during shell animation");
            survey.BeginDrag(hwnd);
            survey.Update(1.06, hwnd, 0, 0);
            Check(survey.Edges.Any(e => e.Handle == hwnd), "Immediate drag did not reclaim the restoring frame");
            survey.MinimizeChanged(hwnd, false, 2, true);
            survey.Update(2.01, hwnd, 0, 0);
            survey.Update(2.25, hwnd, 0, 0);
            Check(survey.Edges.Any(e => e.Handle == hwnd), "Delayed bank did not reappear");
            Console.WriteLine("PASS native minimize, restore, immediate drag and 16 window moves");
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
}
