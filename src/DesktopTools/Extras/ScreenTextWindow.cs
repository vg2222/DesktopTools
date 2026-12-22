using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopTools.Extras;

/// <summary>The unaltered captured area with selectable text.</summary>
internal sealed class ScreenTextWindow : ToolWorkspaceWindow
{
    private readonly TextSelectionView view;

    public ScreenTextWindow(BitmapSource image, Action<string> report, Action<string>? translate, Action<BitmapSource, OcrLayout>? translateLayout = null)
    {
        Title = L.T("Extract text") + " · DesktopTools"; Width = 1100; Height = 720; MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None; UtilityWindowChrome.EnableBackdrop(this); Background = Brushes.Transparent; ResizeMode = ResizeMode.CanResize;
        SetResourceReference(ForegroundProperty, "Text");
        view = new TextSelectionView(image, report, translate, languageTag: LocalOcr.DefaultTag(), translateLayout: translateLayout);
        var grid = new System.Windows.Controls.Grid();
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition());
        var header = UtilityWindowChrome.Header(this, L.T("Extract text"), Close, L.T("Close"), 20, allowMinimize: true, allowMaximize: true, icon: "ScanText");
        header.Margin = new Thickness(0, 0, 0, 12);
        view.Reading.FocusChanged += expanded =>
        {
            if (!IsHosted) header.Visibility = expanded ? Visibility.Collapsed : Visibility.Visible;
        };
        grid.Children.Add(header); System.Windows.Controls.Grid.SetRow(view, 1); grid.Children.Add(view);
        var card = Ui.Card(grid, 18); card.Margin = new Thickness(0); card.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "GlassSurface"); card.SetResourceReference(System.Windows.Controls.Border.BorderBrushProperty, "GlassRim");
        Content = card;
        Loaded += InitializeSize;
        view.Loaded += StartReading;
        PreviewKeyDown += (_, e) => OnWorkspaceKeyDown(e);
        Closed += (_, _) => view.Cancel();
        Motion.WindowEntrance(this);
    }

    private async void StartReading(object sender, RoutedEventArgs args)
    {
        // Hosting or a template replacement can unload the view during its
        // first scan. Unloaded cancels it, so resume only an unfinished read.
        if (view.Model != null || view.IsReading) return;
        if (view.Layout == null && view.IsVisible && !view.Reading.Expanded && view.ActualHeight is > 0 and < 410)
            view.Reading.Toggle();
        await view.RecognizeAsync();
    }

    protected override void OnWorkspaceKeyDown(KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is System.Windows.Controls.TextBox) return;
        if (view.Reading.Handle(e)) return;
        if (e.Key == Key.Escape && view.Model?.HasSelection != true)
        {
            Close(); e.Handled = true;
        }
    }

    private void InitializeSize(object sender, RoutedEventArgs args)
    {
        Loaded -= InitializeSize;
        var monitor = MonitorService.GetForWindow(this); var area = monitor.WorkingArea;
        int width = Math.Max(1, (int)Math.Round(area.Width * .8)), height = Math.Max(1, (int)Math.Round(area.Height * .8));
        MinWidth = Math.Min(720, width / monitor.ScaleX); MinHeight = Math.Min(480, height / monitor.ScaleY);
        Width = width / monitor.ScaleX; Height = height / monitor.ScaleY;
        NativeMethods.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, IntPtr.Zero,
            (int)Math.Round(area.Left + (area.Width - width) / 2), (int)Math.Round(area.Top + (area.Height - height) / 2), width, height, 0x0004 | 0x0010);
    }
}
