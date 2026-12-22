using System.Runtime.InteropServices;

namespace DesktopTools.Native;

internal static class ScreenLanguage
{
    internal static string? Detect(string text)
    {
        if (text.Contains('\0')) return null;
        // Drop common OCR noise only for ranking. Keep the original text
        // and its word coordinates intact for translation.
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(line =>
            string.Join(" ", line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.Contains('@') && !w.Contains("://") && !w.Contains('\\') &&
                    !w.StartsWith("www.", StringComparison.OrdinalIgnoreCase) && w.Any(char.IsLetter))))
            .Where(line => line.Length != 0).ToArray();
        text = string.Join("\n", lines);
        int letters = text.Count(char.IsLetter);
        if (letters < 2) return null;
        int latin = text.Count(char.IsAsciiLetter);
        int cyrillic = text.Count(c => c is >= '\u0400' and <= '\u052f' && char.IsLetter(c));
        if (latin > 0 && cyrillic > 0)
        {
            // A product name or shortcut inside a sentence is common. Keep
            // separate, meaningful bilingual lines for manual review.
            bool mostlyCyrillic = cyrillic > latin;
            bool Minority(char c) => mostlyCyrillic ? char.IsAsciiLetter(c) : c is >= '\u0400' and <= '\u052f';
            if (Math.Min(latin, cyrillic) * 4 > letters ||
                lines.Any(l => l.Count(Minority) >= 5 && l.Count(Minority) * 2 > l.Count(char.IsLetter))) return null;
            text = new string(text.Select(c => Minority(c) ? ' ' : c).ToArray());
            letters = text.Count(char.IsLetter);
        }
        // Short UI labels often lack spaces. Only use distinctive scripts
        // here, since Han characters alone are shared by several languages.
        if (text.Any(c => c is >= 'ぁ' and <= 'ヺ') &&
            text.Where(char.IsLetter).All(c => c is >= 'ぁ' and <= 'ヿ' or >= '一' and <= '鿿')) return "ja";
        if (text.Where(char.IsLetter).All(c => c is >= '가' and <= '힣')) return "ko";
        if (cyrillic == letters && text.IndexOfAny(['Ї', 'ї', 'Є', 'є', 'Ґ', 'ґ']) >= 0) return "uk";
        if (letters < 25)
        {
            var words = text.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(w => w.Trim('.', ',', '!', '?', ':', ';', '…', '(', ')')).ToArray();
            var hints = words.Select(LabelLanguage).OfType<string>().Distinct().ToArray();
            if (hints.Length > 1) return null;
            if (hints.Length == 1 && (words.Length == 1 || words.Count(w => LabelLanguage(w) != null) >= 2))
                return hints[0];
            if (letters < 9 || words.Length < 2 && !text.Any(c => c is >= '一' and <= '鿿')) return null;
        }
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

    // Distinctive labels frequently selected without sentence context.
    private static string? LabelLanguage(string word) => word switch
    {
        "settings" or "copy" or "copied" or "paste" or "open" or "save" or "cancel" or "close" or "download" or
        "file" or "window" or "the" or "hello" or "world" or "desktop" or "tools" or "thank" or "you" => "en",
        "привет" or "мир" or "спасибо" or "настройки" or "открыть" or "окно" or "сохранить" or "скачать" or
        "отмена" or "закрыть" or "вставить" or "копировать" or "файл" or "скопировано" => "ru",
        "bonjour" or "merci" or "enregistrer" or "paramètres" or "ouvrir" or "fermer" or "annuler" => "fr",
        "hallo" or "danke" or "speichern" or "einstellungen" or "öffnen" or "schließen" or "abbrechen" => "de",
        "hola" or "gracias" or "ajustes" or "cerrar" or "archivo" or "mundo" => "es",
        "привіт" or "дякую" or "налаштування" or "зберегти" or "відкрити" => "uk",
        "grazie" or "impostazioni" or "annulla" or "salva" => "it",
        "obrigado" or "obrigada" or "configurações" or "fechar" => "pt",
        "ustawienia" or "dziękuję" or "zapisz" or "otwórz" => "pl",
        "設定する" or "こんにちは" or "ありがとう" => "ja",
        "你好" or "谢谢" or "设置" or "保存文件" => "zh",
        "안녕하세요" or "설정" or "감사합니다" => "ko",
        _ => null
    };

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
