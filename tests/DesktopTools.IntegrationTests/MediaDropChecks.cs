using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DesktopTools.Extras;
using DesktopTools.UI;

internal static class MediaDropChecks
{
    internal static Task RunAsync()
    {
        string directory = Path.Combine(Environment.CurrentDirectory, "media-drop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string imagePath = Path.Combine(directory, "capture.PNG");
            string videoPath = Path.Combine(directory, "capture.mp4");
            var source = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 10, 20, 200, 255, 40, 50, 60, 128 }, 8);
            byte[] png = ImageTransforms.Encode(source, "PNG");
            File.WriteAllBytes(imagePath, png);
            File.WriteAllBytes(videoPath, [1]);
            var files = new DataObject(DataFormats.FileDrop, new[] { imagePath, videoPath, imagePath });
            Check(MediaDrop.Read(files, MediaDropKind.Images) == null, "Image editor accepted multiple files");
            Check(MediaDrop.Read(files, MediaDropKind.Images, 20)?.Paths.SequenceEqual(new[] { imagePath }) == true,
                "Guide did not keep the supported, distinct images");
            var video = new DataObject(DataFormats.FileDrop, new[] { videoPath });
            Check(MediaDrop.Read(video, MediaDropKind.Images) == null, "Image editor accepted an MP4");
            Check(MediaDrop.Read(video, MediaDropKind.Videos)?.Paths.Single() == videoPath, "Video editor rejected an MP4");
            var text = new DataObject(DataFormats.UnicodeText, imagePath);
            Check(!MediaDrop.CanRead(text, MediaDropKind.Images), "Text standing in for a file path was accepted");

            var bitmapData = new DataObject(DataFormats.Bitmap, source);
            Check(MediaDrop.Read(bitmapData, MediaDropKind.Images)?.Image is { PixelWidth: 2, IsFrozen: true },
                "Bitmap drop did not produce bounded, independently usable pixels");
            Check(MediaDrop.Read(bitmapData, MediaDropKind.Videos) == null, "Video editor accepted bitmap pixels");
            using var pngStream = new MemoryStream(png);
            pngStream.Position = pngStream.Length;
            var pngData = new DataObject("PNG", pngStream);
            var decoded = MediaDrop.Read(pngData, MediaDropKind.Images)?.Image;
            Check(decoded is { PixelWidth: 2, IsFrozen: true } && pngStream.Position == pngStream.Length,
                "PNG stream was not decoded independently or the provider's stream position changed");
            using var bmp = new MemoryStream();
            var encoder = new BmpBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(source));
            encoder.Save(bmp);
            var dibData = new DataObject(DataFormats.Dib, bmp.ToArray()[14..]);
            Check(MediaDrop.Read(dibData, MediaDropKind.Images)?.Image is { PixelWidth: 2, IsFrozen: true },
                "Device independent bitmap payload did not decode");
            var malformed = new DataObject("PNG", new MemoryStream([0, 1, 2]));
            Check(MediaDrop.Read(malformed, MediaDropKind.Images) == null, "Malformed bitmap input was accepted");
            Check(File.ReadAllBytes(imagePath).SequenceEqual(png), "Reading a drop changed the original file");
            string copyPath = Path.Combine(directory, "edited.png");
            ImageTransforms.Export(decoded!, copyPath, "");
            Check(ImageTransforms.Load(copyPath).PixelWidth == 2, "A bitmap without a filesystem source could not be exported");
        }
        finally { Directory.Delete(directory, recursive: true); }
        return Task.CompletedTask;
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
