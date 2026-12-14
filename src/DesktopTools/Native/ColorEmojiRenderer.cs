using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesktopTools.Native;

/// <summary>
/// Renders Unicode emoji sequences (including ZWJ, skin tones, variation selectors and flags)
/// into full-color WPF bitmaps via Windows Direct2D + DirectWrite COLR/CPAL color font support.
/// </summary>
internal static class ColorEmojiRenderer
{
    private const int MaxCacheEntries = 256;
    private const uint D2D1FactoryTypeSingleThreaded = 0;
    private const uint DWriteFactoryTypeShared = 0;
    private const uint D2D1DrawTextOptionsEnableColorFont = 0x00000004;
    private const uint DWriteMeasuringModeNatural = 0;
    private const uint DWriteFontWeightNormal = 400;
    private const uint DWriteFontStyleNormal = 0;
    private const uint DWriteFontStretchNormal = 5;
    private const uint DWriteTextAlignmentCenter = 2;
    private const uint DWriteParagraphAlignmentCenter = 2;
    private const uint DWriteWordWrappingNoWrap = 1;
    private const uint WicBitmapCacheOnLoad = 2;
    private const uint ClsCtxInprocServer = 1;

    private static readonly Guid ClsidWicImagingFactory = new("CACAF262-9370-4615-A13B-9F5539DA4C0A");
    private static readonly Guid IidWicImagingFactory = new("EC5EC8A9-C395-4314-9C77-54D7A935FF70");
    private static readonly Guid PixelFormat32bppPbgra = new("6FDDC324-4E03-4BFE-B185-3D77768DC910");
    private static readonly Guid IidD2D1Factory = new("06152247-6F50-465A-9245-118BFD3B6007");
    private static readonly Guid IidDWriteFactory = new("B859EE5A-D838-4B5B-A2E8-1ADC7D93DB48");

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid rclsid, IntPtr outer, uint clsContext, ref Guid riid, out IntPtr instance);

    [DllImport("d2d1.dll")]
    private static extern int D2D1CreateFactory(uint factoryType, ref Guid riid, IntPtr factoryOptions, out IntPtr factory);

    [DllImport("dwrite.dll")]
    private static extern int DWriteCreateFactory(uint factoryType, ref Guid iid, out IntPtr factory);

    [StructLayout(LayoutKind.Sequential)]
    private struct D2D1PixelFormat
    {
        public uint Format;
        public uint AlphaMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D2D1RenderTargetProperties
    {
        public uint Type;
        public D2D1PixelFormat PixelFormat;
        public float DpiX;
        public float DpiY;
        public uint Usage;
        public uint MinLevel;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D2D1ColorF
    {
        public float R, G, B, A;
        public D2D1ColorF(float r, float g, float b, float a) { R = r; G = g; B = b; A = a; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct D2D1RectF
    {
        public float Left, Top, Right, Bottom;
        public D2D1RectF(float l, float t, float r, float b) { Left = l; Top = t; Right = r; Bottom = b; }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate uint ReleaseFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int WicCreateBitmapFn(IntPtr self, uint width, uint height, ref Guid pixelFormat, uint option, out IntPtr bitmap);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int WicCopyPixelsFn(IntPtr self, IntPtr rect, uint stride, uint bufferSize, [Out] byte[] buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateWicRenderTargetFn(IntPtr self, IntPtr wicBitmap, ref D2D1RenderTargetProperties props, out IntPtr renderTarget);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateSolidBrushFn(IntPtr self, ref D2D1ColorF color, IntPtr brushProperties, out IntPtr brush);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void DrawTextFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string text, uint length, IntPtr format, ref D2D1RectF layoutRect, IntPtr brush, uint options, uint measuringMode);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void ClearFn(IntPtr self, ref D2D1ColorF color);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate void BeginDrawFn(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int EndDrawFn(IntPtr self, out ulong tag1, out ulong tag2);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int CreateTextFormatFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string family, IntPtr collection, uint weight, uint style, uint stretch, float size, [MarshalAs(UnmanagedType.LPWStr)] string locale, out IntPtr format);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetAlignmentFn(IntPtr self, uint value);

    private static T Method<T>(IntPtr self, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size));

    private static void Release(ref IntPtr pointer)
    {
        if (pointer == IntPtr.Zero) return;
        Method<ReleaseFn>(pointer, 2)(pointer);
        pointer = IntPtr.Zero;
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<(string Emoji, int PixelSize, uint FallbackRgba), BitmapSource?> Cache = new();
    private static readonly LinkedList<(string Emoji, int PixelSize, uint FallbackRgba)> CacheOrder = new();

    internal static BitmapSource? Render(string emoji, double dipSize, Color fallbackColor)
    {
        if (string.IsNullOrEmpty(emoji) || emoji.Length > 64) return null;
        // Render at 2x oversampled pixels so inline emojis stay razor-sharp across 100%-200% DPI displays.
        int pixelSize = Math.Clamp((int)Math.Round(dipSize * 2.0), 20, 128);
        uint rgba = ((uint)fallbackColor.A << 24) | ((uint)fallbackColor.R << 16) | ((uint)fallbackColor.G << 8) | fallbackColor.B;
        var key = (emoji, pixelSize, rgba);
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var rendered = RenderUncached(emoji, pixelSize, fallbackColor);
            if (Cache.Count >= MaxCacheEntries && CacheOrder.First is { } oldest)
            {
                Cache.Remove(oldest.Value);
                CacheOrder.RemoveFirst();
            }
            Cache[key] = rendered;
            CacheOrder.AddLast(key);
            return rendered;
        }
    }

    private static BitmapSource? RenderUncached(string emoji, int pixelSize, Color fallbackColor)
    {
        // Cache frozen pixels only. COM objects stay on the creating apartment
        // and are released there, even when a factory or drawing operation fails.
        IntPtr wicFactory = IntPtr.Zero, d2dFactory = IntPtr.Zero, dwriteFactory = IntPtr.Zero;
        int canvas = Math.Max(pixelSize + 16, (int)Math.Ceiling(pixelSize * 1.55));
        IntPtr wicBitmap = IntPtr.Zero;
        IntPtr renderTarget = IntPtr.Zero;
        IntPtr brush = IntPtr.Zero;
        IntPtr textFormat = IntPtr.Zero;
        try
        {
            var clsid = ClsidWicImagingFactory;
            var iidWic = IidWicImagingFactory;
            var iidD2d = IidD2D1Factory;
            var iidDw = IidDWriteFactory;
            if (CoCreateInstance(ref clsid, IntPtr.Zero, ClsCtxInprocServer, ref iidWic, out wicFactory) < 0 ||
                D2D1CreateFactory(D2D1FactoryTypeSingleThreaded, ref iidD2d, IntPtr.Zero, out d2dFactory) < 0 ||
                DWriteCreateFactory(DWriteFactoryTypeShared, ref iidDw, out dwriteFactory) < 0)
                return null;
            var pixelFormat = PixelFormat32bppPbgra;
            if (Method<WicCreateBitmapFn>(wicFactory, 17)(wicFactory, (uint)canvas, (uint)canvas, ref pixelFormat, WicBitmapCacheOnLoad, out wicBitmap) < 0)
                return null;
            var props = new D2D1RenderTargetProperties
            {
                Type = 0, // D2D1_RENDER_TARGET_TYPE_DEFAULT
                PixelFormat = new D2D1PixelFormat { Format = 87 /* DXGI_FORMAT_B8G8R8A8_UNORM */, AlphaMode = 1 /* PREMULTIPLIED */ },
                DpiX = 96f,
                DpiY = 96f,
                Usage = 0,
                MinLevel = 0
            };
            if (Method<CreateWicRenderTargetFn>(d2dFactory, 13)(d2dFactory, wicBitmap, ref props, out renderTarget) < 0)
                return null;
            var color = new D2D1ColorF(fallbackColor.R / 255f, fallbackColor.G / 255f, fallbackColor.B / 255f, fallbackColor.A / 255f);
            if (Method<CreateSolidBrushFn>(renderTarget, 8)(renderTarget, ref color, IntPtr.Zero, out brush) < 0)
                return null;
            float fontSize = pixelSize * .88f;
            if (Method<CreateTextFormatFn>(dwriteFactory, 15)(dwriteFactory, "Segoe UI Emoji", IntPtr.Zero,
                DWriteFontWeightNormal, DWriteFontStyleNormal, DWriteFontStretchNormal, fontSize, "en-US", out textFormat) < 0)
                return null;
            _ = Method<SetAlignmentFn>(textFormat, 3)(textFormat, DWriteTextAlignmentCenter);
            _ = Method<SetAlignmentFn>(textFormat, 4)(textFormat, DWriteParagraphAlignmentCenter);
            _ = Method<SetAlignmentFn>(textFormat, 5)(textFormat, DWriteWordWrappingNoWrap);

            var clear = new D2D1ColorF(0, 0, 0, 0);
            var rect = new D2D1RectF(0, 0, canvas, canvas);
            Method<BeginDrawFn>(renderTarget, 48)(renderTarget);
            Method<ClearFn>(renderTarget, 47)(renderTarget, ref clear);
            Method<DrawTextFn>(renderTarget, 27)(renderTarget, emoji, (uint)emoji.Length, textFormat, ref rect, brush,
                D2D1DrawTextOptionsEnableColorFont, DWriteMeasuringModeNatural);
            if (Method<EndDrawFn>(renderTarget, 49)(renderTarget, out _, out _) < 0)
                return null;

            int stride = canvas * 4;
            var pixels = new byte[stride * canvas];
            if (Method<WicCopyPixelsFn>(wicBitmap, 7)(wicBitmap, IntPtr.Zero, (uint)stride, (uint)pixels.Length, pixels) < 0)
                return null;

            int minX = canvas, minY = canvas, maxX = -1, maxY = -1;
            for (int y = 0; y < canvas; y++)
            {
                int row = y * stride;
                for (int x = 0; x < canvas; x++)
                {
                    if (pixels[row + x * 4 + 3] <= 4) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxX < minX || maxY < minY) return null;

            int pad = 2;
            int cropX = Math.Max(0, minX - pad);
            int cropY = Math.Max(0, minY - pad);
            int cropRight = Math.Min(canvas - 1, maxX + pad);
            int cropBottom = Math.Min(canvas - 1, maxY + pad);
            int cropW = cropRight - cropX + 1;
            int cropH = cropBottom - cropY + 1;
            int cropStride = cropW * 4;
            var cropped = new byte[cropStride * cropH];
            for (int y = 0; y < cropH; y++)
                Buffer.BlockCopy(pixels, (cropY + y) * stride + cropX * 4, cropped, y * cropStride, cropStride);

            var bitmap = BitmapSource.Create(cropW, cropH, 192, 192, PixelFormats.Pbgra32, null, cropped, cropStride);
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
        finally
        {
            Release(ref textFormat);
            Release(ref brush);
            Release(ref renderTarget);
            Release(ref wicBitmap);
            Release(ref dwriteFactory);
            Release(ref d2dFactory);
            Release(ref wicFactory);
        }
    }
}
