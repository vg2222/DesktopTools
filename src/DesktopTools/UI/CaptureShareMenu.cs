using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Localization;

namespace DesktopTools.UI;

/// <summary>Local sharing only. A drag destination or clipboard action is always explicit.</summary>
internal static class CaptureShareMenu
{
    internal static DataObject FilePayload(string path)
    {
        var files = new System.Collections.Specialized.StringCollection { path };
        var data = new DataObject();
        data.SetFileDropList(files);
        return data;
    }

    internal static MenuItem Create(BitmapSource image, Func<string?> save, Func<Task> copy, Action<string> report)
    {
        var share = new MenuItem { Header = L.T("Share"), Icon = Ui.Icon("Share", 15) };
        var preview = new Image { Source = image, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
        var frame = new Border
        {
            Child = preview, Width = 204, Height = 90, Margin = new Thickness(0, 0, 0, 9),
            CornerRadius = new CornerRadius(8), Clip = new RectangleGeometry(new Rect(0, 0, 204, 90), 8, 8)
        };
        frame.SetResourceReference(Border.BackgroundProperty, "Field");
        var header = new StackPanel { Width = frame.Width, Cursor = Cursors.Hand, Background = Brushes.Transparent };
        header.Children.Add(frame);
        var original = Ui.Text(L.T("Original image"), 14, true);
        original.Margin = new Thickness(0, 0, 0, 3);
        header.Children.Add(original);
        const string format = "PNG";
        string instruction = L.F($"{format} file · drag to copy");
        var hint = Ui.Text(instruction, 13, muted: true);
        hint.LineHeight = 18;
        header.Children.Add(hint);
        var tile = new MenuItem { Header = header, StaysOpenOnClick = true, Focusable = false, IsTabStop = false };
        AutomationProperties.SetName(tile, original.Text);
        AutomationProperties.SetHelpText(tile, instruction);
        share.Items.Add(tile);
        share.Items.Add(new Separator());
        var pixels = new MenuItem { Header = L.T("Copy image"), Icon = Ui.Icon("Image", 15) };
        pixels.Click += async (_, _) => await copy();
        share.Items.Add(pixels);
        var file = new MenuItem { Header = L.T("Copy file"), Icon = Ui.Icon("File", 15) };
        file.Click += (_, _) =>
        {
            try { if (save() is { } path) Clipboard.SetDataObject(FilePayload(path), true); }
            catch (Exception ex) { report(L.F($"Could not copy files: {ex.Message}")); }
        };
        share.Items.Add(file);
        Point? start = null;
        header.PreviewMouseLeftButtonDown += (_, e) => { start = e.GetPosition(header); e.Handled = true; };
        header.PreviewMouseLeftButtonUp += (_, _) => start = null;
        header.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) { start = null; return; }
            if (start is not { } origin) return;
            Vector delta = e.GetPosition(header) - origin;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            try
            {
                if (save() is { } path) DragDrop.DoDragDrop(header, FilePayload(path), DragDropEffects.Copy);
            }
            catch (Exception ex) { report(L.F($"Could not drag file: {ex.Message}")); }
        };
        share.SubmenuClosed += (_, _) => start = null;
        share.SubmenuOpened += (_, _) => Motion.SubmenuEntrance(share.Template?.FindName("SubmenuSurface", share) as FrameworkElement);
        return share;
    }
}
