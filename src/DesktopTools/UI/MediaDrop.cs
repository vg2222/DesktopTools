using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DesktopTools.Extras;
using DesktopTools.Localization;

namespace DesktopTools.UI;

internal enum MediaDropKind { Images, Videos }

internal sealed record MediaDropItems(IReadOnlyList<string> Paths, BitmapSource? Image = null);

internal static class MediaDrop
{
    private const string Png = "PNG";
    private static readonly string DibV5 = DataFormats.GetDataFormat(17).Name;
    private const string Screenshot = "DesktopTools.SessionScreenshot";
    private static readonly string[] BitmapFormats = [Png, DataFormats.Bitmap, DibV5, DataFormats.Dib];
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp" };
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".mov", ".m4v", ".avi", ".wmv", ".mkv" };
    [ThreadStatic] private static BitmapSource? draggedScreenshot;

    internal static bool ConfirmReplacement(Window owner) =>
        ConfirmationDialog.Ask(owner, L.T("Discard unsaved edits?"), L.T("Opening another file will discard your current edits."), L.T("Discard edits"));

    internal static void AttachCaptureSource(FrameworkElement element, CaptureHistoryEntry entry) =>
        AttachScreenshotSource(element, () => entry.Image);

    internal static void AttachScreenshotSource(FrameworkElement element, Func<BitmapSource?> image) =>
        AttachSource(element, () =>
        {
            if (image() is not { } bitmap) return;
            if (!bitmap.IsFrozen) bitmap = CopyBitmap(bitmap);
            var data = new DataObject();
            data.SetData(Screenshot, "screenshot", false);
            data.SetData(DataFormats.Bitmap, bitmap);
            draggedScreenshot = bitmap;
            try { DragDrop.DoDragDrop(element, data, DragDropEffects.Copy); }
            finally { draggedScreenshot = null; }
        });

    internal static void AttachFileSource(FrameworkElement element, string path) =>
        AttachSource(element, () =>
        {
            if (File.Exists(path))
                DragDrop.DoDragDrop(element, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy);
        });

    private static void AttachSource(FrameworkElement element, Action startDrag)
    {
        Point? start = null;
        element.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(element);
        element.PreviewMouseLeftButtonUp += (_, _) => start = null;
        element.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed) start = null;
            if (start is not { } origin) return;
            Point now = e.GetPosition(element);
            if (Math.Abs(now.X - origin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(now.Y - origin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            e.Handled = true;
            element.ReleaseMouseCapture();
            try { startDrag(); }
            catch (Exception ex) when (IsTransferFailure(ex)) { }
        };
    }

    internal static void AttachTarget(FrameworkElement element, MediaDropKind kind, Func<MediaDropItems, Task<bool>> import,
        Func<bool>? available = null, int maximumFiles = 1)
    {
        element.AllowDrop = true;
        DropOutline? outline = null;
        AdornerLayer? layer = null;
        bool pending = false;
        void SetOutline(bool visible)
        {
            if (visible && outline == null && AdornerLayer.GetAdornerLayer(element) is { } adornerLayer)
            {
                layer = adornerLayer;
                outline = new DropOutline(element);
                layer.Add(outline);
            }
            if (!visible && outline != null)
            {
                layer?.Remove(outline);
                outline = null;
                layer = null;
            }
        }

        bool CanAccept(DragEventArgs e) => !pending && (e.AllowedEffects & DragDropEffects.Copy) != 0 && available?.Invoke() != false;
        void Preview(object sender, DragEventArgs e)
        {
            bool accepts = CanAccept(e) && CanRead(e.Data, kind, maximumFiles);
            SetOutline(accepts);
            if (!accepts && ((e.AllowedEffects & DragDropEffects.Copy) == 0 || !OffersMedia(e.Data))) return;
            e.Effects = accepts ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }
        element.PreviewDragEnter += Preview;
        element.PreviewDragOver += Preview;
        element.PreviewDragLeave += (_, _) => SetOutline(false);
        element.Unloaded += (_, _) => SetOutline(false);
        element.PreviewDrop += (_, e) =>
        {
            SetOutline(false);
            if ((e.AllowedEffects & DragDropEffects.Copy) == 0 || !OffersMedia(e.Data)) return;
            e.Handled = true;
            e.Effects = DragDropEffects.None;
            if (!CanAccept(e) || Read(e.Data, kind, maximumFiles) is not { } items) return;
            e.Effects = DragDropEffects.Copy;
            pending = true;
            // Take ownership of the payload while OLE is active, then run dialogs and imports after it returns.
            _ = element.Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(async () =>
            {
                try
                {
                    if (element.IsLoaded && available?.Invoke() != false) await import(items);
                }
                finally { pending = false; }
            }));
        };
    }

    internal static bool CanRead(IDataObject data, MediaDropKind kind, int maximumFiles = 1)
    {
        try
        {
            if (data.GetDataPresent(DataFormats.FileDrop, false))
                return ReadPaths(data, kind, maximumFiles, checkExists: false).Length > 0;
            return kind == MediaDropKind.Images &&
                (IsScreenshot(data) || BitmapFormats.Any(format => data.GetDataPresent(format, false)));
        }
        catch (Exception ex) when (IsTransferFailure(ex)) { return false; }
    }

    private static bool OffersMedia(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(DataFormats.FileDrop, false) || IsScreenshot(data)
                || BitmapFormats.Any(format => data.GetDataPresent(format, false));
        }
        catch (Exception ex) when (IsTransferFailure(ex)) { return false; }
    }

    internal static MediaDropItems? Read(IDataObject data, MediaDropKind kind, int maximumFiles = 1)
    {
        try
        {
            if (data.GetDataPresent(DataFormats.FileDrop, false))
            {
                string[] paths = ReadPaths(data, kind, maximumFiles, checkExists: true);
                return paths.Length > 0 ? new MediaDropItems(paths) : null;
            }
            if (kind != MediaDropKind.Images) return null;
            if (IsScreenshot(data) && draggedScreenshot is { } screenshot)
            {
                ImageTransforms.ValidateSize(screenshot.PixelWidth, screenshot.PixelHeight);
                return new MediaDropItems([], screenshot);
            }
            foreach (string format in BitmapFormats)
            {
                try
                {
                    if (!data.GetDataPresent(format, false)) continue;
                    if (ReadImage(data.GetData(format, false), format) is { } bitmap)
                        return new MediaDropItems([], bitmap);
                }
                catch (Exception ex) when (IsTransferFailure(ex)) { }
            }
        }
        catch (Exception ex) when (IsTransferFailure(ex)) { }
        return null;
    }

    private static bool IsScreenshot(IDataObject data) =>
        draggedScreenshot != null && data.GetDataPresent(Screenshot, false);

    private static string[] ReadPaths(IDataObject data, MediaDropKind kind, int maximumFiles, bool checkExists)
    {
        if (data.GetData(DataFormats.FileDrop, false) is not string[] paths ||
            paths.Length == 0 || (maximumFiles == 1 && paths.Length != 1)) return [];
        var extensions = kind == MediaDropKind.Images ? ImageExtensions : VideoExtensions;
        return paths.Where(path => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path) && extensions.Contains(Path.GetExtension(path)))
            .Select(Path.GetFullPath)
            .Where(path => !checkExists || File.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(maximumFiles)
            .ToArray();
    }

    private static BitmapSource? ReadImage(object? value, string format)
    {
        if (value is BitmapSource bitmap) return CopyBitmap(bitmap);
        if (value is System.Drawing.Bitmap drawing)
        {
            ImageTransforms.ValidateSize(drawing.Width, drawing.Height);
            using var png = new MemoryStream();
            drawing.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            png.Position = 0;
            return ImageTransforms.Load(png);
        }
        if (value is byte[] bytes)
        {
            using var data = new MemoryStream(bytes, writable: false);
            return ReadImageStream(data, format);
        }
        return value is Stream stream ? ReadImageStream(stream, format) : null;
    }

    private static BitmapSource? ReadImageStream(Stream stream, string format)
    {
        if (!stream.CanSeek || stream.Length is < 1 or > ImageTransforms.MaxEncodedBytes) return null;
        long offset = stream.Position;
        try
        {
            stream.Position = 0;
            if (format == DataFormats.Dib || format == DibV5) return ReadDib(stream);
            return ImageTransforms.Load(stream);
        }
        finally { stream.Position = offset; }
    }

    private static BitmapSource? ReadDib(Stream stream)
    {
        // CF_DIB/CF_DIBV5 use a BMP layout without the 14-byte file header.
        Span<byte> header = stackalloc byte[40];
        stream.ReadExactly(header);
        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (headerSize is not (40 or 52 or 56 or 108 or 124) || headerSize > stream.Length) return null;
        int width = BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        int height = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        if (height == int.MinValue) return null;
        ImageTransforms.ValidateSize(width, Math.Abs(height));
        int planes = BinaryPrimitives.ReadUInt16LittleEndian(header[12..]);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(header[14..]);
        int compression = BinaryPrimitives.ReadInt32LittleEndian(header[16..]);
        int colors = BinaryPrimitives.ReadInt32LittleEndian(header[32..]);
        if (planes != 1 || bits is not (1 or 4 or 8 or 16 or 24 or 32) ||
            compression is not (0 or 3) || (compression == 3 && bits is not (16 or 32)) || colors is < 0 or > 256) return null;
        if (colors == 0 && bits <= 8) colors = 1 << bits;
        int pixelOffset = headerSize + (headerSize == 40 && compression == 3 ? 12 : 0) + colors * 4;
        long stride = ((long)width * bits + 31) / 32 * 4;
        if (pixelOffset + stride * Math.Abs(height) > stream.Length) return null;
        using var bmp = new MemoryStream((int)stream.Length + 14);
        using var writer = new BinaryWriter(bmp, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write((ushort)0x4D42); // BM
        writer.Write((int)stream.Length + 14);
        writer.Write(0);
        writer.Write(pixelOffset + 14);
        stream.Position = 0;
        stream.CopyTo(bmp);
        bmp.Position = 0;
        return ImageTransforms.Load(bmp);
    }

    private static BitmapSource CopyBitmap(BitmapSource bitmap)
    {
        ImageTransforms.ValidateSize(bitmap.PixelWidth, bitmap.PixelHeight);
        var copy = new WriteableBitmap(bitmap);
        copy.Freeze();
        return copy;
    }

    private static bool IsTransferFailure(Exception ex) =>
        ex is ExternalException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException
            or NotSupportedException or FormatException or System.Security.SecurityException;

    private sealed class DropOutline(FrameworkElement element) : Adorner(element)
    {
        protected override void OnRender(DrawingContext drawingContext)
        {
            var size = AdornedElement.RenderSize;
            if (size.Width < 4 || size.Height < 4) return;
            var brush = element.TryFindResource("Accent") as Brush ?? SystemColors.HighlightBrush;
            drawingContext.DrawRoundedRectangle(null, new Pen(brush, 2),
                new Rect(1, 1, size.Width - 2, size.Height - 2), 8, 8);
        }

        protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) => null;
    }
}
