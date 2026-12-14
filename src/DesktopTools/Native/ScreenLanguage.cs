using System.Runtime.InteropServices;

namespace DesktopTools.Native;

internal static class ScreenLanguage
{
    internal static string? Detect(string text)
    {
        if (text.Count(char.IsLetter) < 15 || text.Contains('\0')) return null;
        // ELS can rank a dominant language even when the selection contains two scripts.
        if (text.Any(char.IsAsciiLetter) && text.Any(c => c is >= '\u0400' and <= '\u052f')) return null;
        var id = GCHandle.Alloc(new Guid("CF7E00B1-909B-4D95-A8F4-611F7C377702"), GCHandleType.Pinned);
        try
        {
            const uint offlineServices = 2; // ElsCore.h: OFFLINE_SERVICES
            var options = new EnumOptions { Size = (nuint)Marshal.SizeOf<EnumOptions>(), Guid = id.AddrOfPinnedObject(), Flags = offlineServices };
            if (MappingGetServices(ref options, out var services, out var count) != 0 || services == 0) return null;
            try
            {
                if (count != 1) return null;
                var language = Recognize(services, text.Normalize());
                if (language == null) return null;
                // Look for disagreement across substantial OCR lines, including same-script languages.
                foreach (var line in text.Split('\n').Where(l => l.Count(char.IsLetter) >= 20).Take(8))
                    if (line != text && Recognize(services, line.Normalize()) != language) return null;
                return language;
            }
            finally { MappingFreeServices(services); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ArgumentException)
        {
            return null;
        }
        finally { id.Free(); }
    }

    private static string? Recognize(nint service, string text)
    {
        // ELS retains the UTF-16 input until MappingFreePropertyBag returns.
        var input = GCHandle.Alloc(text, GCHandleType.Pinned);
        try
        {
            var bag = new PropertyBag { Size = (nuint)Marshal.SizeOf<PropertyBag>() };
            int hr = MappingRecognizeText(service, input.AddrOfPinnedObject(), (uint)text.Length, 0, 0, ref bag);
            try
            {
                if (hr != 0 || bag.Count != 1 || bag.Ranges == 0) return null;
                var range = Marshal.PtrToStructure<DataRange>(bag.Ranges);
                if (range.Data == 0 || range.Bytes is < 4 or > 65536 || range.Bytes % 2 != 0) return null;
                // REG_MULTI_SZ in relevance order. Never substitute a lower-ranked supported language.
                var tags = Marshal.PtrToStringUni(range.Data, (int)range.Bytes / 2);
                return tags.Split('\0', '-')[0].ToLowerInvariant();
            }
            finally { MappingFreePropertyBag(ref bag); }
        }
        finally { input.Free(); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EnumOptions
    {
        public nuint Size;
        public nint Category, InputLanguage, OutputLanguage, InputScript, OutputScript, InputType, OutputType, Guid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyBag
    {
        public nuint Size;
        public nint Ranges;
        public uint Count;
        public nint ServiceData;
        public uint ServiceBytes;
        public nint CallerData;
        public uint CallerBytes;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataRange
    {
        public uint Start, End;
        public nint Description;
        public uint DescriptionLength;
        public nint Data;
        public uint Bytes;
        public nint ContentType, ActionIds;
        public uint ActionsCount;
        public nint ActionDisplayNames;
    }

    [DllImport("elscore.dll")] private static extern int MappingGetServices(ref EnumOptions options, out nint services, out uint count);
    [DllImport("elscore.dll")] private static extern int MappingFreeServices(nint services);
    [DllImport("elscore.dll")] private static extern int MappingRecognizeText(nint service, nint text, uint length, uint index, nint options, ref PropertyBag bag);
    [DllImport("elscore.dll")] private static extern int MappingFreePropertyBag(ref PropertyBag bag);
}
