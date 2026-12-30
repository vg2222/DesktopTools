using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using DesktopTools.Native;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopTools;
using DesktopTools.UI;

internal static class ScreenshotSaveChecks
{
    internal static async Task RunAsync()
    {
        using var controller = new AppController(true);
        controller.UpdateSettings(s => s.Animations = false);
        var capture = typeof(AppController).GetProperty("LastCapture")!;
        var image = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { 0, 0, 255, 255, 0, 255, 0, 255 }, 8);
        image.Freeze(); capture.SetValue(controller, image);
        var directory = Path.GetFullPath("save-notification-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string previous = Path.Combine(directory, "previous.png");
        File.WriteAllText(previous, "previous content");
        var host = new Window { ShowInTaskbar = false };
        try
        {
            bool? Replace(Microsoft.Win32.SaveFileDialog dialog, Window _) { dialog.FileName = previous; return true; }
            if (controller.TrySaveImage(new BitmapImage(), host, Replace) || File.ReadAllText(previous) != "previous content")
                throw new Exception("A failed PNG encode destroyed the previous file");
            if (!controller.TrySaveImage(image, host, Replace) || File.ReadAllBytes(previous)[0] != 0x89 ||
                Directory.GetFiles(directory).Length != 1)
                throw new Exception("PNG replacement failed or left a temporary file");
        }
        finally { host.Close(); }
        foreach (bool save in new[] { false, true })
        {
            var notice = new NotificationWindow("Screenshot ready", NotificationKind.Info);
            notice.Show();
            bool survived = false, stableOwner = false;
            string output = Path.Combine(directory, save ? "saved.png" : "cancelled.png");
            controller.SaveLast((dialog, owner) =>
            {
                stableOwner = owner is MainWindow && !owner.IsVisible && new WindowInteropHelper(owner).Handle != 0;
                dialog.FileName = output;
                var modal = new Window { Owner = owner, Width = 200, Height = 100, ShowInTaskbar = false };
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                int ticks = 0;
                timer.Tick += (_, _) =>
                {
                    if (++ticks == 1) { notice.Close(); return; }
                    survived = modal.IsVisible && !notice.IsVisible;
                    // Nested message loops must not change which screenshot gets saved.
                    capture.SetValue(controller, null);
                    timer.Stop(); modal.DialogResult = save;
                };
                timer.Start();
                try { return modal.ShowDialog(); }
                finally { timer.Stop(); modal.Close(); }
            });
            notice.Close();
            if (!stableOwner || !survived || controller.IsBusy)
                throw new Exception("Save dialog lost its stable hidden owner, closed with the notification, or left capture busy: " + controller.Status);
            if (File.Exists(output) != save) throw new Exception("Save/cancel produced the wrong file result");
            if (save)
            {
                using var stream = File.OpenRead(output);
                var decoded = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                if (decoded.PixelWidth != 2 || decoded.PixelHeight != 1) throw new Exception("Wrong screenshot saved");
            }
            capture.SetValue(controller, image);
        }
        await AutoSaveAsync(controller, image, Path.Combine(directory, "auto"));
    }

    /// <summary>"Clipboard and folder" writes the PNG without a dialog, copies once, and never replaces an earlier file.</summary>
    private static async Task AutoSaveAsync(AppController controller, BitmapSource image, string folder)
    {
        controller.UpdateSettings(s => { s.SaveDirectory = folder; s.CaptureOutput = DesktopTools.Core.CaptureAutoSave.Mode; });
        int copies = 0;
        Task<DesktopTools.Native.ClipboardResult> Copy(BitmapSource _) { copies++; return Task.FromResult(new DesktopTools.Native.ClipboardResult(true)); }
        string? first = await controller.CopyAndSaveAsync(image, Copy), second = await controller.CopyAndSaveAsync(image, Copy);
        if (first == null || second == null || first == second || !File.Exists(first) || !File.Exists(second))
            throw new Exception("Auto-save did not write two separate files: " + controller.Status);
        if (Path.GetDirectoryName(first) != folder || copies != 2) throw new Exception("Auto-save used the wrong folder or skipped the clipboard");
        if (AppController.ExistingCapturePath(first) != first || AppController.ExistingCapturePath(first + ".missing") != null ||
            AppController.ExistingCapturePath("relative.png") != null) throw new Exception("Capture menu offered an invalid path");
        var files = CaptureShareMenu.FilePayload(first).GetFileDropList();
        if (files.Count != 1 || files[0] != first) throw new Exception("Share menu lost the original file");
        var popupNotice = (NotificationWindow)typeof(AppController).GetField("captureNotice", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(controller)!;
        popupNotice.UpdateLayout();
        var grid = (Grid)((Border)popupNotice.Content).Child;
        var actions = grid.Children.OfType<WrapPanel>().Single();
        var more = actions.Children.OfType<Button>().Single(b => b.Name == "CaptureMore");
        if (actions.Children.OfType<Button>().Any(b => b.TranslatePoint(new Point(), actions).Y != more.TranslatePoint(new Point(), actions).Y))
            throw new Exception("Capture actions wrapped");
        Motion.AppEnabled = true;
        more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var menu = more.ContextMenu;
        var arrow = (RotateTransform)((FrameworkElement)more.Content).RenderTransform;
        var frames = new System.Collections.Generic.HashSet<int>();
        bool menuAnimated = false;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < 300)
        {
            if (arrow.Angle is > 90 and < 270) frames.Add((int)arrow.Angle);
            if (menu.Template?.FindName("MenuSurface", menu) is FrameworkElement card && card.Opacity is > 0 and < 1)
                menuAnimated = true;
            await Task.Delay(8);
        }
        Console.WriteLine($"Capture menu: {frames.Count} intermediate arrow angles, surface animated={menuAnimated}, enabled={Motion.Enabled}");
        if (Motion.Enabled && (!menuAnimated || frames.Count < 2)) throw new Exception("Capture menu skipped its opening animation");
        if (!menu.IsOpen || menu.Items.Count < 3 || more.Content is not FrameworkElement { RenderTransform: RotateTransform { Angle: 270 } })
            throw new Exception("Capture menu did not expand");
        static void Render(FrameworkElement element, string file)
        {
            element.UpdateLayout();
            var frame = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth), (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            frame.Render(element);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(frame));
            using var output = File.Create(file); encoder.Save(output);
        }
        Render((FrameworkElement)popupNotice.Content, "capture-actions-expanded.png");
        Render(menu, "capture-actions-menu.png");
        var share = menu.Items.OfType<MenuItem>().Single(i => i.HasItems);
        share.IsSubmenuOpen = true;
        await Task.Delay(240);
        if (!share.IsSubmenuOpen || share.Items.Count != 4) throw new Exception("Share actions are missing");
        Render((FrameworkElement)share.Template.FindName("SubmenuSurface", share), "capture-actions-share.png");
        share.IsSubmenuOpen = false;
        menu.IsOpen = false;
        timer.Restart();
        while (arrow.Angle != 90 && timer.ElapsedMilliseconds < 750) await Task.Delay(10);
        Console.WriteLine($"Chevron returned to {arrow.Angle} degrees in {timer.ElapsedMilliseconds} ms");
        if (arrow.Angle != 90 || menu.IsOpen) throw new Exception("Chevron did not reset");
        Render((FrameworkElement)popupNotice.Content, "capture-actions-closed.png");
        using (var stream = File.OpenRead(first))
        {
            var decoded = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            if (decoded.PixelWidth != 2 || decoded.PixelHeight != 1) throw new Exception("Auto-save wrote the wrong picture");
        }
        // A busy clipboard still keeps the file; an unwritable folder still copies and reports instead of throwing.
        string? busy = await controller.CopyAndSaveAsync(image, _ => Task.FromResult(new DesktopTools.Native.ClipboardResult(false, "busy")));
        if (busy == null || !File.Exists(busy)) throw new Exception("A busy clipboard lost the saved file");
        string blocked = Path.Combine(folder, "blocked"); File.WriteAllText(blocked, "a file where the folder should be");
        controller.UpdateSettings(s => s.SaveDirectory = blocked);
        if (await controller.CopyAndSaveAsync(image, Copy) != null || copies != 3) throw new Exception("An unusable folder must report, not save or skip the copy");
        foreach (var notice in Application.Current.Windows.OfType<NotificationWindow>().ToArray()) notice.Close();
        await SmartNamesAsync(controller, image, Path.Combine(Path.GetDirectoryName(folder)!, "smart"), Copy);
    }

    /// <summary>File names: the date-and-time default is unchanged; Smart uses the window under the capture and never a flagged title.</summary>
    private static async Task SmartNamesAsync(AppController controller, BitmapSource image, string folder,
        Func<BitmapSource, Task<DesktopTools.Native.ClipboardResult>> copy)
    {
        controller.UpdateSettings(s => { s.SaveDirectory = folder; s.CaptureOutput = DesktopTools.Core.CaptureAutoSave.Mode; s.CaptureFileNames = "Date and time"; });
        var target = new Window { Title = "Name target", Width = 360, Height = 220, Topmost = true, ShowActivated = false, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual };
        var screen = DesktopTools.Native.MonitorService.GetAll().OrderByDescending(m => m.Bounds.Left != 0 || m.Bounds.Top != 0).First();
        target.Left = screen.Bounds.Left / screen.ScaleX + 240; target.Top = screen.Bounds.Top / screen.ScaleY + 240;
        try
        {
            target.Show();
            await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); await Task.Delay(150);
            var hwnd = new WindowInteropHelper(target).Handle;
            GetWindowRect(hwnd, out var r);
            // The real capture excludes DesktopTools' own process; this harness is that process, so it looks itself up explicitly.
            var window = DesktopTools.Native.NativeWindowService.DescribeTopWindowAt((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2, 0)
                ?? throw new Exception("The name target window was not found under its own centre");
            // Never use another application's title for the file-name fixture.
            if (window.Title != target.Title && (screen.Bounds.Left != 0 || screen.Bounds.Top != 0))
            {
                target.Left = 240; target.Top = 240;
                await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(150);
                GetWindowRect(hwnd, out r);
                window = DesktopTools.Native.NativeWindowService.DescribeTopWindowAt((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2, 0)
                    ?? throw new Exception("The name target window was not found on the primary display");
            }
            if (window.Title != target.Title) throw new Exception("The name target is obscured");
            string? dated = await controller.CopyAndSaveAsync(image, copy, window);
            if (dated == null || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(dated), @"^DesktopTools-\d{8}-\d{6}\.png$"))
                throw new Exception("Date-and-time names changed: " + dated);

            controller.UpdateSettings(s => s.CaptureFileNames = "Smart");
            string? first = await controller.CopyAndSaveAsync(image, copy, window), second = await controller.CopyAndSaveAsync(image, copy, window);
            string firstName = Path.GetFileName(first ?? "");
            if (first == null || second == null || first == second || !File.Exists(first) || !File.Exists(second))
                throw new Exception("Two smart captures did not produce two files: " + controller.Status);
            if (!firstName.StartsWith(window.App, StringComparison.Ordinal) || !firstName.Contains("Name target", StringComparison.Ordinal))
                throw new Exception($"Smart name does not start with the app \"{window.App}\" and contain the title: {firstName}");

            target.Title = "Message for anna@example.com"; await Task.Delay(100);
            var flagged = DesktopTools.Native.NativeWindowService.DescribeTopWindowAt((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2, 0);
            if (flagged?.Title != target.Title) throw new Exception("The renamed target was not described: " + flagged);
            string? safe = await controller.CopyAndSaveAsync(image, copy, flagged);
            if (safe == null || Path.GetFileName(safe).Contains('@') || Path.GetFileName(safe).Contains("anna", StringComparison.OrdinalIgnoreCase))
                throw new Exception("A flagged window title reached the file name: " + safe);
            if (controller.SuggestedSaveName(image, flagged, DateTime.Now).Contains('@')) throw new Exception("A flagged title reached the Save dialog name");
            if (!controller.SuggestedSaveName(image, window, DateTime.Now).Contains("Name target")) throw new Exception("The Save dialog does not suggest the smart name");
            // Review Focus 2 against the real sensitive-data check: none of these may reach a name.
            foreach (var (title, secret) in new[]
            {
                ("Call +1 415 555 0132 – Contacts", "555"),
                ("Vault – API key sk_" + "live_4f9a8b7c6d5e4f3a2b1c0d9e", "sk_live"),
                ("Transfer to DE89 3704 0044 0532 0130 00 – Bank", "3704"),
                ("Card 4111 1111 1111 1111 – Checkout", "4111"),
            })
            {
                string stem = controller.CaptureFileStem(new DesktopTools.Native.WindowDescription("Mail", title), DateTime.Now, null);
                if (stem.Contains(secret, StringComparison.OrdinalIgnoreCase)) throw new Exception($"A flagged title reached the name: \"{title}\" -> \"{stem}\"");
            }
            string harmless = controller.CaptureFileStem(new DesktopTools.Native.WindowDescription("Notepad", "Quarterly plan notes"), DateTime.Now, null);
            if (!harmless.Contains("Quarterly plan notes")) throw new Exception("A harmless title was dropped: " + harmless);
        }
        finally
        {
            target.Close();
            controller.UpdateSettings(s => s.CaptureFileNames = "Date and time");
            foreach (var notice in Application.Current.Windows.OfType<NotificationWindow>().ToArray()) notice.Close();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
}
