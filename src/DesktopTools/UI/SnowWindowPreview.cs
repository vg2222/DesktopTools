using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DesktopTools.Native;

namespace DesktopTools.UI;

// The compositor draws the live window directly into the picker. No window
// contents are read back, cached or written to the user's settings.
internal sealed class SnowWindowPreview : Border, IDisposable
{
    private readonly WindowThumbnail thumbnail = new();
    private readonly SnowApp app;
    private readonly Grid target = new() { Margin = new Thickness(3) };
    private readonly FrameworkElement fallback;
    internal bool Live { get; private set; }

    internal SnowWindowPreview(SnowApp app, ImageSource? icon)
    {
        this.app = app;
        Width = 82;
        Height = 46;
        Margin = new Thickness(0, 0, 12, 0);
        CornerRadius = DesignTokens.CompactRadius;
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(BackgroundProperty, "Field");
        fallback = icon != null ? new Image { Source = icon, Width = 28, Height = 28 }
            : Ui.Text(System.Globalization.StringInfo.GetNextTextElement(app.Name).ToUpperInvariant(), 17, true, true);
        fallback.HorizontalAlignment = HorizontalAlignment.Center;
        fallback.VerticalAlignment = VerticalAlignment.Center;
        target.Children.Add(fallback);
        Child = target;
        Unloaded += (_, _) => Dispose();
    }

    internal void Sync(Window host, ScrollViewer viewport)
    {
        if (!IsVisible || !IsLoaded || !IsDescendantOf(viewport) || host.WindowState == WindowState.Minimized ||
            app.Handle == 0 || app.Handle == new WindowInteropHelper(host).Handle)
        {
            Dispose();
            return;
        }
        // DWM thumbnails ignore WPF scroll clipping. Never let a partially
        // scrolled preview cover the search bar or escape the dialog.
        var top = target.TranslatePoint(default, viewport).Y;
        if (top < 0 || top + target.ActualHeight > viewport.ActualHeight ||
            !RecordingWindows.Available(new RecordingWindowInfo(app.Handle, app.ProcessId, "")))
        {
            Dispose();
            return;
        }
        bool shown = Live ? thumbnail.Update(host, target) : thumbnail.Show(host, target, app.Handle);
        if (!shown) { Dispose(); return; }
        Live = true;
        fallback.Visibility = Visibility.Hidden;
    }

    public void Dispose()
    {
        thumbnail.Dispose();
        Live = false;
        fallback.Visibility = Visibility.Visible;
    }
}
