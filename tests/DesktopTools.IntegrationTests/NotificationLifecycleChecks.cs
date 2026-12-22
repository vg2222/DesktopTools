using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Imaging;
using System.IO;
using DesktopTools;
using DesktopTools.UI;
using DesktopTools.Localization;

internal static class NotificationLifecycleChecks
{
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static void CheckAlignment(Border surface, bool inApp = false)
    {
        var row = (Grid)surface.Child;
        var icon = row.Children.OfType<FrameworkElement>().Single(e => e.Name == (inApp ? "NotificationLogo" : "NotificationIcon"));
        var label = row.Children.OfType<FrameworkElement>().Single(e => Grid.GetRow(e) == 0 && Grid.GetColumn(e) == 1);
        double Center(FrameworkElement element) => element.TranslatePoint(new Point(0, element.ActualHeight / 2), surface).Y;
        if (Math.Abs(Center(icon) - Center(label)) > 1 || icon.ActualHeight <= 0 ||
            (inApp && (icon is not Viewbox ||
                Descendants(row).OfType<System.Windows.Shapes.Ellipse>().Any())))
            throw new Exception($"Notification icon and text misaligned: {Center(icon)} vs {Center(label)}");
    }

    private static async Task CheckOpeningFrames(AppController controller)
    {
        foreach (var (theme, style) in new[] { ("Light", "Smooth"), ("Dark", "Spring"), ("Light", "Minimal") })
        {
            controller.UpdateSettings(s => { s.Theme = theme; s.AnimationStyle = style; s.Animations = true; });
            var dialog = new ConfirmationDialog("Notification preview", "Checking the rounded edges.", "Done");
            try
            {
                dialog.Show();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
                var frame = (DialogPresentation.FocusFrame)dialog.Content;
                var card = frame.Card;
                void Inspect()
                {
                    var bitmap = new RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(dialog);
                    var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                    bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                    // The shadow must never be more opaque than the moving card, even on the first frame.
                    double limit = 255 * frame.Opacity * card.Opacity + 5;
                    for (int i = 3; i < pixels.Length; i += 4)
                        if (pixels[i] > limit)
                            throw new Exception($"{style} modal exposed its backing at alpha {pixels[i]} (limit {limit:F1})");
                    if (!card.RenderTransform.Value.IsIdentity || card.Opacity != 1)
                        throw new Exception("Card moved or faded independently of its shadow");
                }
                Inspect();
                await Task.Delay(45);
                Inspect();
                AutomationUiChecks.Save(dialog, $"modal-opening-{style}.png");
                await Task.Delay(380);
                if (!frame.RenderTransform.Value.IsIdentity || frame.Opacity != 1)
                    throw new Exception("Modal entrance did not settle");
            }
            finally { using (DesktopTools.Presentation.WindowDismissal.Suppress()) dialog.Close(); }
        }
    }

    internal static async Task ReviewAsync()
    {
        using var controller = new AppController(true);
        await CheckOpeningFrames(controller);
        L.Use("en");
        foreach (var (kind, message, lines) in new[]
        {
            (NotificationKind.Warning, "A shortcut is unavailable. Open Shortcuts to choose another binding.", 2),
            (NotificationKind.Error, "Recording could not be saved", 1),
            (NotificationKind.Security, "Security update available · 2.0.2", 1)
        })
        {
            var sample = new NotificationWindow(message, kind, updateVersion: kind == NotificationKind.Security ? "2.0.2" : null,
                actions: kind == NotificationKind.Security ? [("Update", () => { }), ("View details", () => { }), ("Remind me later", () => { })] : null);
            try
            {
                sample.Show(); sample.UpdateLayout();
                var text = Descendants(sample).OfType<TextBlock>().Single(t => t.Name == "NotificationMessage");
                if (text.ActualHeight > lines * 21 || sample.Width < 440) throw new Exception($"Unexpected {kind} wrapping");
                if (kind == NotificationKind.Security)
                {
                    var actions = Descendants(sample).OfType<WrapPanel>().Single(p => p.Name == "NotificationActions");
                    if (actions.Children.Cast<Button>().Select(b => b.TranslatePoint(new Point(), actions).Y).Distinct().Count() != 1)
                        throw new Exception("Security actions wrapped onto a second row");
                }
            }
            finally { sample.Close(); }
        }
        if (!AppController.IsWorkspaceFeedback("Image copied to the clipboard.") ||
            AppController.IsWorkspaceFeedback(@"Saved to C:\private.txt")) throw new Exception("Incorrect workspace feedback routing");
        controller.UpdateSettings(s => { s.Theme = "Dark"; s.AnimationStyle = "Smooth"; s.Animations = false; });
        L.Use("en");
        var host = new MainWindow(controller);
        try
        {
            host.Show();
            host.ShowFeedback("Copied to clipboard", 5);
            host.UpdateLayout();
            var feedback = Descendants(host).OfType<Border>().Single(b => b.Name == "WorkspaceFeedback");
            CheckAlignment(feedback, inApp: true);
            var center = feedback.TranslatePoint(new Point(feedback.ActualWidth / 2, feedback.ActualHeight / 2), host);
            if (Math.Abs(center.X - host.ActualWidth / 2) > 2)
                throw new Exception($"In-app feedback is not horizontally centered: x={center.X:F1}, mid={host.ActualWidth / 2:F1}");
            if (center.Y >= host.ActualHeight * .3)
                throw new Exception($"In-app feedback is not near the top of the app window: y={center.Y:F1}, h={host.ActualHeight:F1}");
            if (Descendants(feedback).OfType<Button>().Any())
                throw new Exception("In-app feedback should not contain a close button or extra action chrome");
            host.ShowFeedback("Copied to clipboard", 5);
            host.UpdateLayout();
            if (!ReferenceEquals(feedback, Descendants(host).OfType<Border>().Single(b => b.Name == "WorkspaceFeedback")) ||
                !Descendants(feedback).OfType<TextBlock>().Any(t => t.Text.EndsWith("×2")))
                throw new Exception("Repeated in-app feedback did not update in place");
            for (int repeat = 1; repeat <= 12; repeat++)
            {
                host.ShowFeedback("Text copied.", 5);
                host.UpdateLayout();
                var repeated = Descendants(host).OfType<Border>().Single(b => b.Name == "WorkspaceFeedback");
                var expected = repeat == 1 ? "Text copied." : $"Text copied.  ×{repeat}";
                if (!Descendants(repeated).OfType<TextBlock>().Any(t => t.Text == expected))
                    throw new Exception($"Incorrect repeat label at {repeat}");
                if (repeat is 2 or 12) AutomationUiChecks.Save(host, $"copy-{repeat}.png");
            }
            host.DismissFeedback();
            if (feedback.Parent != null) throw new Exception("Feedback remained after dismissal");
            host.ShowFeedback("The report has been copied. Your user name, computer name and personal paths have been removed.", 5);
            host.UpdateLayout();
            CheckAlignment(Descendants(host).OfType<Border>().Single(b => b.Name == "WorkspaceFeedback"), inApp: true);
            host.DismissFeedback();
            host.Navigate("Settings");
            host.UpdateLayout();
            var choice = Descendants(host).OfType<ComboBox>().Single(c => Equals(c.Tag, "animation-style"));
            void Preview(string id) => Descendants(host).OfType<Button>().Single(b => Equals(b.Tag, "test-anim-" + id))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach (string style in DesktopTools.Core.AppSettings.AnimationStyles)
            {
                choice.SelectedItem = style;
                if (controller.Settings.AnimationStyle != style || Motion.Style != style || Motion.Enabled)
                    throw new Exception("Animation style did not apply independently of reduced motion");
            }
            controller.UpdateSettings(s => { s.Animations = true; s.NavigationLayout = "Top bar"; });
            Preview("controls");
            Preview("page");
            Preview("inapp");
            host.UpdateLayout();
            var pill = Descendants(host).OfType<Border>().Single(b => b.Name == "WorkspaceFeedback");
            if (!pill.RenderTransform.Value.IsIdentity) throw new Exception("Minimal style moved the toast");
            await Task.Delay(350);
            var point = pill.TranslatePoint(new Point(pill.ActualWidth / 2, 0), host);
            if (Math.Abs(point.X - host.ActualWidth / 2) > 2 || point.Y > host.ActualHeight * .3)
                throw new Exception("Top bar moved the toast away from the top center");
            Preview("notice");
            await Task.Delay(250);
            Application.Current.Windows.OfType<NotificationWindow>().Single(w => w.IsVisible).Close();
            Preview("modal");
            await Task.Delay(300);
            if (!host.HasModal || pill.Parent != null) throw new Exception("Modal preview did not replace feedback");
            Descendants(host).OfType<Button>().Single(b => b.Name == "AcceptConfirmation").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(350);
            if (host.HasModal) throw new Exception("Modal preview did not close");
            controller.UpdateSettings(s => { s.AnimationStyle = "Smooth"; s.Animations = false; });
            // Check translated top navigation at minimum width without inheriting a
            // previous harness run's sidebar preference.
            L.Use("ru");
            try
            {
                host.Width = host.MinWidth;
                host.Height = 640;
                host.Navigate("Home");
                host.UpdateLayout();
                var rail = Descendants(host).OfType<Border>().Single(b => Equals(b.Tag, "desk-navigation"));
                var strip = Descendants(rail).OfType<ScrollViewer>().First();
                if (DockPanel.GetDock(rail) != Dock.Top || strip.ScrollableWidth > 1)
                    throw new Exception($"Translated top bar overflowed by {strip.ScrollableWidth} DIPs");
                host.ShowFeedback(L.T("In-app notification preview"), 4);
                host.UpdateLayout();
                AutomationUiChecks.Save(host, "feedback-topbar-ru.png");
                host.DismissFeedback();
            }
            finally { L.Use("en"); }
        }
        finally { host.Close(); }
        foreach (var dialog in new Window[] {
            new ConfirmationDialog(L.T("Open .md files in DesktopTools?"),
                L.T("Set DesktopTools as your default Markdown app in Windows Settings."), L.T("Open Settings"), "File"),
            new DesktopTools.Extras.AutomationSaveChangesWindow(() => null, "Notes.md") })
        {
            try
            {
                dialog.Show();
                await Task.Delay(100);
                dialog.UpdateLayout();
                if (!SystemParameters.HighContrast)
                {
                    var glow = Descendants(dialog).OfType<Border>().Single(b => b.Name == "PrimaryActionGlow");
                    if (glow.Background == null || glow.IsHitTestVisible || glow.ActualWidth < 50 || glow.Effect == null)
                        throw new Exception("Primary action glow is missing or intercepts clicks");
                }
                AutomationUiChecks.Save(dialog, $"focus-{dialog.GetType().Name}.png");
            }
            finally { dialog.Close(); }
        }
        var news = new NotificationWindow("If DesktopTools helps your work, consider starring the project on GitHub. It helps others discover it. Thank you for using the app!",
            NotificationKind.Info, newsTitle: "Enjoying DesktopTools?",
            actions: [("Open notifications", () => { }), ("Dismiss", () => { })]);
        try
        {
            news.Show(); await Task.Delay(150); news.UpdateLayout();
            CheckAlignment((Border)news.Content);
            AutomationUiChecks.Save(news, "news-notification-wide.png");
            if (news.Width != NotificationSurface.NewsWidth || Descendants(news).OfType<TextBlock>().Single(t => t.Name == "NotificationMessage").ActualHeight > 81)
                throw new Exception("News message wrapped too narrowly");
            news.UpdateMessage("A second announcement", newsTitle: "Latest news");
            news.MaxWidth = 320; news.UpdateLayout();
            if (Descendants(news).OfType<TextBlock>().Single(t => t.Name == "NewsHeadline").Text != "Latest news" ||
                Descendants(news).OfType<Button>().Any(b => b.TranslatePoint(new Point(b.ActualWidth, 0), news).X > news.ActualWidth + 1))
                throw new Exception("News replacement lost its headline or clipped a narrow action");
        }
        finally { news.Close(); }
        foreach (var theme in new[] { "Dark", "Light" })
        {
            controller.UpdateSettings(s => { s.Theme = theme; s.Animations = false; });
            foreach (var language in L.Languages)
            {
                L.Use(language);
                var sample = new DrawingVisual();
                using (var dc = sample.RenderOpen())
                {
                    dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, 144, 92));
                    dc.DrawRectangle(Brushes.LightGray, null, new Rect(0, 0, 32, 92));
                    for (int i = 0; i < 4; i++)
                        dc.DrawRoundedRectangle(i == 0 ? Brushes.Black : Brushes.Gray, null, new Rect(44, 16 + 14 * i, 80 - i * 9, 6), 3, 3);
                }
                var image = new RenderTargetBitmap(144, 92, 96, 96, PixelFormats.Pbgra32);
                image.Render(sample);
                const int width = (int)NotificationSurface.ActionWidth + 32;
                var list = new StackPanel { Width = width };
                list.SetResourceReference(Panel.BackgroundProperty, "Field");
                void Add(Border card)
                {
                    card.Margin = new Thickness(16, 8, 16, 8);
                    list.Children.Add(card);
                }
                Add(NotificationSurface.Create(L.T("Text copied."), NotificationKind.Info, "Capsule", () => { }));
                Add(NotificationSurface.Create(L.T("Screenshot copied and saved"), NotificationKind.Info, "Preview", () => { }, image,
                    NotificationSurface.ScreenshotActions(() => { }, () => { }, () => { }, true), overflow: new ContextMenu()));
                Add(NotificationSurface.Create(L.T("Update available"), NotificationKind.Info, "Card", () => { },
                    actions: [("Update", () => { }), ("Release notes", () => { })], updateVersion: "2.1.0"));
                Add(NotificationSurface.Create(L.T("Downloading update…") + " 55%", NotificationKind.Info, "Card", () => { }, progress: .55));
                Add(NotificationSurface.Create(L.T("Could not save your changes"), NotificationKind.Warning, "Capsule", () => { }));
                list.Measure(new Size(width, double.PositiveInfinity)); list.Arrange(new Rect(list.DesiredSize)); list.UpdateLayout();
                await Task.Yield();
                list.Measure(new Size(width, double.PositiveInfinity)); list.Arrange(new Rect(list.DesiredSize)); list.UpdateLayout();
                foreach (var card in list.Children.OfType<Border>())
                {
                    CheckAlignment(card);
                    foreach (var button in Descendants(card).OfType<Button>())
                    {
                        var bounds = button.TransformToAncestor(card).TransformBounds(new Rect(button.RenderSize));
                        if (bounds.Right > card.ActualWidth + 1 || bounds.Bottom > card.ActualHeight + 1 || button.ActualHeight < 28)
                            throw new Exception($"Clipped action: {language} {theme} {bounds}");
                    }
                    var message = Descendants(card).OfType<TextBlock>().Single(t => t.Name == "NotificationMessage");
                    if (!message.FontFamily.Source.Contains("#Inter") || message.FontSize < 15 ||
                        TextOptions.GetTextRenderingMode(message) != TextRenderingMode.Grayscale) throw new Exception("Wrong notification typography");
                    if (Descendants(card).OfType<WrapPanel>().SingleOrDefault(p => p.Name == "NotificationActions") is { } row)
                    {
                        var controls = row.Children.OfType<Button>().ToArray();
                        if (controls.Any(b => b.Name == "CaptureMore") &&
                            System.Windows.Automation.AutomationProperties.GetName(controls.First()) != L.T("Edit"))
                            throw new Exception($"Edit should be first in {language}");
                        var start = controls.First().TranslatePoint(new Point(), card);
                        if (Math.Abs(start.X - (card.Padding.Left + card.BorderThickness.Left)) > 1)
                            throw new Exception($"Notification actions do not align with the left edge in {language}");
                        if (controls.Any(b => b.Name == "CaptureMore") &&
                            controls.Select(b => b.TranslatePoint(new Point(), card).Y).Distinct().Count() != 1)
                            throw new Exception($"Capture actions wrapped in {language}");
                    }
                }
                if (language is not ("en" or "ru" or "de")) continue;
                var frame = new RenderTargetBitmap(width, (int)Math.Ceiling(list.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                frame.Render(list);
                var shortToast = NotificationSurface.CreateInAppToast(L.T("Text copied."));
                var sampleHost = new Grid { Width = width, Height = 80 };
                sampleHost.SetResourceReference(Panel.BackgroundProperty, "Field");
                shortToast.HorizontalAlignment = HorizontalAlignment.Center;
                shortToast.VerticalAlignment = VerticalAlignment.Center;
                sampleHost.Children.Add(shortToast);
                sampleHost.Measure(new Size(width, 80));
                sampleHost.Arrange(new Rect(0, 0, width, 80));
                sampleHost.UpdateLayout();
                CheckAlignment(shortToast, inApp: true);
                var toastFrame = new RenderTargetBitmap(width, 80, 96, 96, PixelFormats.Pbgra32);
                toastFrame.Render(sampleHost);
                var toastPng = new PngBitmapEncoder();
                toastPng.Frames.Add(BitmapFrame.Create(toastFrame));
                using (var file = File.Create($"toast-{language}-{theme}.png")) toastPng.Save(file);
                if (language is "en" or "ru" or "de")
                {
                    static GlyphTypeface? TypefaceOf(Drawing? drawing) => drawing switch
                    {
                        GlyphRunDrawing glyph => glyph.GlyphRun.GlyphTypeface,
                        DrawingGroup group => group.Children.Select(TypefaceOf).FirstOrDefault(f => f != null),
                        _ => null
                    };
                    foreach (var block in Descendants(list).OfType<TextBlock>().Where(b => b.ActualWidth > 0 && b.Text.Length > 0))
                    {
                        var font = TypefaceOf(VisualTreeHelper.GetDrawing(block));
                        if (font == null || !font.FontUri.ToString().Contains("Inter-", StringComparison.OrdinalIgnoreCase) && !font.FontUri.ToString().EndsWith("/segoeui.ttf", StringComparison.OrdinalIgnoreCase) &&
                            !font.FontUri.ToString().EndsWith("/seguivar.ttf", StringComparison.OrdinalIgnoreCase))
                            throw new Exception($"Notification font fallback on '{block.Text}': {font?.FontUri}");
                    }
                }
                var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(frame));
                using var output = File.Create($"notification-review-{language}-{theme}.png"); png.Save(output);
            }
        }
    }

    internal static async Task RunAsync()
    {
        if (SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast)
        {
            Motion.AppEnabled = true;
            var entrance = new NotificationWindow("Entrance animation", NotificationKind.Info, seconds: 30);
            try
            {
                if (((FrameworkElement)entrance.Content).Opacity != 0)
                    throw new Exception("Notification was not prepared for a visible entrance before Show");
                entrance.UpdateMessage("Updated before first render");
                if (((FrameworkElement)entrance.Content).Opacity != 0)
                    throw new Exception("Replacing an unrendered notification lost its entrance state");
                var firstFrame = new TaskCompletionSource<double>();
                entrance.ContentRendered += (_, _) =>
                {
                    if (firstFrame.Task.IsCompleted) return;
                    double before = ((FrameworkElement)entrance.Content).Opacity;
                    entrance.UpdateMessage("Preparing download", progress: .05, seconds: 30);
                    firstFrame.SetResult(Math.Abs(((FrameworkElement)entrance.Content).Opacity - before));
                };
                entrance.Show();
                if (await firstFrame.Task.WaitAsync(TimeSpan.FromSeconds(5)) > .01)
                    throw new Exception("Progress update interrupted the notification entrance");
                await Task.Delay(350);
                if (Math.Abs(((FrameworkElement)entrance.Content).Opacity - 1) > .01)
                    throw new Exception("Notification entrance did not finish fully visible");
                double compactHeight = entrance.ActualHeight;
                string downloadDetails = string.Join(" ", Enumerable.Repeat("Downloading and verifying the new DesktopTools version.", 10));
                entrance.UpdateMessage(downloadDetails,
                    progress: .45, seconds: 30, actions: [("Cancel", () => { }), ("Show details", () => { })]);
                entrance.UpdateLayout();
                var actions = Descendants(entrance).OfType<Button>().Where(b => b.Name != "NotificationClose").ToArray();
                if (actions.Length < 2 || actions.Any(button =>
                    button.TranslatePoint(new Point(0, button.ActualHeight), entrance).Y > entrance.ActualHeight + 1))
                    throw new Exception("Notification actions were clipped on the first expanded frame");
                entrance.UpdateMessage(downloadDetails, progress: .55, actions: [("Cancel", () => { }), ("Show details", () => { })]);
                await Task.Delay(350);
                double expandedHeight = entrance.ActualHeight;
                if (expandedHeight <= compactHeight + 30)
                    throw new Exception("Notification did not grow for update details");
                var progressBar = Descendants((DependencyObject)entrance.Content).OfType<ProgressBar>().Single();
                progressBar.ApplyTemplate();
                var indicator = progressBar.Template.FindName("PART_Indicator", progressBar) as Border;
                if (indicator is null || Math.Abs(progressBar.Value - .55) > .001 || indicator.CornerRadius.TopLeft < 3 ||
                    !Equals(progressBar.Foreground, Application.Current.Resources["AccentOnSurface"]) ||
                    indicator.ActualWidth < 8 || indicator.ActualWidth >= progressBar.ActualWidth)
                    throw new Exception("Update progress lacks a rounded indicator in the app accent color");
                entrance.UpdateMessage("Update ready", actions: []);
                entrance.UpdateLayout();
                if (entrance.ActualHeight >= expandedHeight - 30)
                    throw new Exception("Notification did not shrink after update details closed");
            }
            finally { entrance.Close(); }
        }
        uint activityTick = 100;
        bool hovering = true;
        var hoverNotice = new Window { Content = new TextBlock { Text = "Hover pause" }, Width = 180, Height = 80, ShowActivated = false, IsHitTestVisible = false, Left = -10000, Top = -10000 };
        bool hoverRendered = false;
        hoverNotice.ContentRendered += (_, _) => hoverRendered = true;
        Motion.AutoDismiss(hoverNotice, TimeSpan.FromMilliseconds(400), activitySource: () => activityTick, hoverSource: () => hovering);
        try
        {
            hoverNotice.Show(); await Task.Delay(80); activityTick++;
            await Task.Delay(750);
            if (!hoverNotice.IsVisible) throw new Exception("Notification expired while the cursor was over its window");
            hovering = false; await Task.Delay(1250);
            if (hoverNotice.IsVisible) throw new Exception($"Notification failed to resume its timer after hover ended; content rendered={hoverRendered}, mouse over={hoverNotice.IsMouseOver}, focus={hoverNotice.IsKeyboardFocusWithin}");
        }
        finally { hoverNotice.Close(); }
        using var controller = new AppController(true);
        controller.UpdateSettings(s => s.Animations = false);
        controller.OpenMain();
        var main = (MainWindow)typeof(AppController).GetField("main", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        foreach (string theme in new[] { "Light", "Dark" })
        {
            controller.UpdateSettings(s => s.Theme = theme);
            typeof(MainWindow).GetField("settingsTab", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(main, "Notifications");
            main.Navigate("Settings"); main.UpdateLayout();
            var duration = Descendants(main).OfType<Slider>().Single();
            duration.Value = 12;
            if (controller.Settings.NotificationSeconds != 12) throw new Exception("Duration UI did not update settings");
            var image = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            image.Render(main);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image));
            using var file = File.Create("notification-settings-" + theme + ".png"); png.Save(file);
        }
        main.Hide();
        var anchor = new Window { Width = 600, Height = 400, Left = 100, Top = 100, ShowActivated = false };
        NotificationWindow? notice = null;
        try
        {
            anchor.Show(); anchor.UpdateLayout();
            foreach (bool accept in new[] { false, true })
            {
                var dialog = new ConfirmationDialog("Reset preferences", "Your drawing will be cleared.", "Reset") { Owner = anchor };
                try
                {
                    dialog.Show(); dialog.UpdateLayout();
                    if (dialog.WindowStyle != WindowStyle.None || dialog.Background == null)
                        throw new Exception("Confirmation kept native frame or lost its background");
                    var buttons = Descendants(dialog).OfType<Button>().ToArray();
                    var cancel = buttons.Single(b => b.Name == "CancelConfirmation");
                    if (!cancel.IsDefault || !cancel.IsCancel || dialog.Accepted) throw new Exception("Confirmation has unsafe default");
                    buttons.Single(b => b.Name == (accept ? "AcceptConfirmation" : "CancelConfirmation"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (dialog.Accepted != accept) throw new Exception("Confirmation result disagrees with selected action");
                }
                finally { dialog.Close(); }
            }
            notice = new NotificationWindow("A notification with actions", NotificationKind.Info, anchor,
                "Preview", null, [("Save PNG", () => { })]);
            notice.Show(); notice.UpdateLayout(); await Task.Delay(80);
            if (notice.Owner != null) throw new Exception("Notice retained native ownership of anchor");
            if (notice.Background != Brushes.Transparent || notice.WindowStyle != WindowStyle.None)
                throw new Exception("Notice has a second window background");
            anchor.Hide(); await Task.Delay(80);
            if (!notice.IsVisible) throw new Exception("Hiding anchor also hid notice");
            notice.Close(); notice = new NotificationWindow("Replacement", NotificationKind.Warning);
            notice.Show(); await Task.Delay(250);
            if (!notice.IsVisible) throw new Exception("Old dismissal closed a replacement");
            var source = HwndSource.FromHwnd(new WindowInteropHelper(notice).Handle);
            if (source == null || source.IsDisposed) throw new Exception("Replacement lost its surface");
        }
        finally { notice?.Close(); anchor.Close(); }
    }
}
