using DesktopTools.Core;
using DesktopTools.Localization;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace DesktopTools.Extras;

internal static class ImageOutput
{
    internal static void Copy(BitmapSource image, Action<string> report)
    {
        try
        {
            var copied = DesktopTools.Native.ClipboardService.SetImage(image);
            if (copied.Success) report(L.T("Image copied to the clipboard."));
            else report(L.T("Could not copy the image. Try again: ") + copied.Error);
        }
        catch (Exception ex) { report(L.T("Could not copy the image. Try again: ") + ex.Message); }
    }

    internal static bool Save(Window owner, BitmapSource image, Action<string> report)
    {
        try
        {
            var dialog = new SaveFileDialog { Filter = L.T("PNG image (*.png)|*.png"), DefaultExt = ".png", AddExtension = true, FileName = $"DesktopTools-{DateTime.Now:yyyyMMdd-HHmmss}.png" };
            if (dialog.ShowDialog(owner) != true) return false;
            WritePng(dialog.FileName, image, overwrite: true);
            report(L.T("PNG saved.")); return true;
        }
        catch (Exception ex) { report(L.T("Could not save the image: ") + ex.Message); return false; }
    }

    internal static void WritePng(string path, BitmapSource image, bool overwrite)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        FileExport.Write(path, encoder.Save, overwrite);
    }
}
