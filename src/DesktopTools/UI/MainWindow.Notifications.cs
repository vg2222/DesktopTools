using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal sealed partial class MainWindow
{
    private void NotificationSettings()
    {
        var settings = controller.Settings;
        var previews = new UniformGrid { Columns = 2 };
        var screenshot = new ContentControl { Margin = new Thickness(4), VerticalContentAlignment = VerticalAlignment.Top };
        var message = new ContentControl { Margin = new Thickness(4), VerticalContentAlignment = VerticalAlignment.Top };
        previews.Children.Add(screenshot); previews.Children.Add(message);
        previews.SizeChanged += (_, e) =>
        {
            if (e.WidthChanged) previews.Columns = e.NewSize.Width < 564 ? 1 : 2;
        };
        var example = new DrawingVisual();
        using (var drawing = example.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(Color.FromRgb(199, 227, 239)), null, new Rect(0, 0, 160, 100));
            drawing.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 217, 136)), null, new Point(120, 24), 12, 12);
            drawing.DrawGeometry(new SolidColorBrush(Color.FromRgb(86, 155, 164)), null, Geometry.Parse("M0,100 L55,30 105,100 Z M55,100 L120,48 160,100 Z"));
        }
        var bitmap = new RenderTargetBitmap(160, 100, 96, 96, PixelFormats.Pbgra32); bitmap.Render(example); bitmap.Freeze();
        void RefreshPreviews()
        {
            screenshot.Content = NotificationSurface.Create(L.T("Screenshot ready"), NotificationKind.Info,
                controller.Settings.ScreenshotNotificationStyle, () => { }, bitmap,
                NotificationSurface.ScreenshotActions(() => { }, () => { }, () => { }));
            message.Content = NotificationSurface.Create(L.T("Notification preview"), NotificationKind.Info,
                controller.Settings.MessageNotificationStyle, () => { });
        }
        RefreshPreviews();
        var previewSurface = DialogPresentation.Panel(previews, new Thickness(8), "Field");
        previewSurface.Margin = new Thickness(0, 0, 0, 18);
        page.Children.Add(previewSurface);
        var duration = new Slider { Minimum = 3, Maximum = 30, TickFrequency = 1, IsSnapToTickEnabled = true, Value = settings.NotificationSeconds, Width = 150 };
        var value = Ui.Text(L.F($"{(int)settings.NotificationSeconds}s"), 13);
        System.Windows.Automation.AutomationProperties.SetName(duration, L.T("Display duration"));
        duration.ValueChanged += (_, _) => { value.Text = L.F($"{(int)duration.Value}s"); Motion.Transition(value); Change(s => s.NotificationSeconds = duration.Value); };
        var durationRow = new StackPanel { Orientation = Orientation.Horizontal };
        value.Margin = new Thickness(10, 0, 0, 0); durationRow.Children.Add(duration); durationRow.Children.Add(value);
        Group(L.T("Notifications"),
            Ui.Row(L.T("Screenshot notifications"), L.T("Preview shows the actual screenshot."), Ui.Choice(new[] { "Preview", "Card", "Capsule" }, settings.ScreenshotNotificationStyle,
                v => { Change(s => s.ScreenshotNotificationStyle = v); RefreshPreviews(); })),
            Ui.Row(L.T("Text notifications"), L.T("Style for messages without media."), Ui.Choice(new[] { "Capsule", "Card" }, settings.MessageNotificationStyle,
                v => { Change(s => s.MessageNotificationStyle = v); RefreshPreviews(); })),
            Ui.Row(L.T("Display duration"), L.T("Starts after mouse or keyboard activity. Pauses while you interact with a notification."), durationRow),
            Ui.Row(L.T("Animations"), L.T("Also respects the Windows animation preference."), Ui.Toggle(settings.Animations, v => Change(s => s.Animations = v))),
            Ui.Row(L.T("Show preview"), null, Ui.Button(L.T("Show preview"), () => controller.Report(L.T("Notification preview"), NotificationKind.Info))),
            Ui.Row(L.T("Restore defaults"), null, Ui.Button(L.T("Restore defaults"), () =>
            {
                Change(s => { s.ScreenshotNotificationStyle = "Preview"; s.MessageNotificationStyle = "Capsule"; s.NotificationSeconds = 6; });
                Navigate("Settings");
            })));
    }
}
