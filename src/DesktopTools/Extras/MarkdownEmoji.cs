using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DesktopTools.Extras;

/// <summary>GitHub emoji shortcode expansion and Unicode emoji grapheme detection for Markdown rendering.</summary>
internal static class MarkdownEmoji
{
    private static readonly Regex ShortcodePattern = new(@":([a-z0-9_+-]{1,32}):", RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Dictionary<string, string> Shortcodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["rocket"] = "🚀", ["fire"] = "🔥", ["sparkles"] = "✨", ["tada"] = "🎉", ["party_popper"] = "🎉",
        ["confetti_ball"] = "🎊", ["white_check_mark"] = "✅", ["check"] = "✅", ["heavy_check_mark"] = "✔️",
        ["x"] = "❌", ["cross_mark"] = "❌", ["warning"] = "⚠️", ["bulb"] = "💡", ["tip"] = "💡",
        ["memo"] = "📝", ["note"] = "📝", ["bug"] = "🐛", ["heart"] = "❤️", ["red_heart"] = "❤️",
        ["blue_heart"] = "💙", ["green_heart"] = "💚", ["yellow_heart"] = "💛", ["purple_heart"] = "💜",
        ["thumbsup"] = "👍", ["+1"] = "👍", ["thumbsdown"] = "👎", ["-1"] = "👎", ["100"] = "💯",
        ["star"] = "⭐", ["star2"] = "🌟", ["zap"] = "⚡", ["wrench"] = "🔧", ["hammer"] = "🔨",
        ["hammer_and_wrench"] = "🛠️", ["gear"] = "⚙️", ["lock"] = "🔒", ["unlock"] = "🔓", ["key"] = "🔑",
        ["shield"] = "🛡️", ["eyes"] = "👀", ["wave"] = "👋", ["clap"] = "👏", ["raised_hands"] = "🙌",
        ["pray"] = "🙏", ["muscle"] = "💪", ["ok_hand"] = "👌", ["v"] = "✌️", ["handshake"] = "🤝",
        ["point_right"] = "👉", ["point_left"] = "👈", ["point_up"] = "☝️", ["point_down"] = "👇",
        ["thinking"] = "🤔", ["smile"] = "😄", ["grinning"] = "😀", ["joy"] = "😂", ["sunglasses"] = "😎",
        ["heart_eyes"] = "😍", ["wink"] = "😉", ["sob"] = "😭", ["scream"] = "😱", ["sweat_smile"] = "😅",
        ["partying_face"] = "🥳", ["exploding_head"] = "🤯", ["nerd_face"] = "🤓", ["saluting_face"] = "🫡",
        ["info"] = "ℹ️", ["information_source"] = "ℹ️", ["exclamation"] = "❗", ["question"] = "❓",
        ["no_entry"] = "⛔", ["no_entry_sign"] = "🚫", ["stop_sign"] = "🛑", ["caution"] = "⚠️",
        ["book"] = "📖", ["books"] = "📚", ["bookmark"] = "🔖", ["link"] = "🔗", ["pushpin"] = "📌",
        ["pin"] = "📌", ["paperclip"] = "📎", ["scissors"] = "✂️", ["pencil2"] = "✏️", ["pencil"] = "📝",
        ["package"] = "📦", ["gift"] = "🎁", ["bell"] = "🔔", ["art"] = "🎨", ["mag"] = "🔍",
        ["mag_right"] = "🔎", ["clock1"] = "🕐", ["stopwatch"] = "⏱️", ["hourglass"] = "⏳",
        ["alarm_clock"] = "⏰", ["calendar"] = "📅", ["checkered_flag"] = "🏁", ["construction"] = "🚧",
        ["boom"] = "💥", ["collision"] = "💥", ["trophy"] = "🏆", ["medal"] = "🏅", ["1st_place_medal"] = "🥇",
        ["2nd_place_medal"] = "🥈", ["3rd_place_medal"] = "🥉", ["crown"] = "👑", ["gem"] = "💎",
        ["coffee"] = "☕", ["computer"] = "💻", ["desktop_computer"] = "🖥️", ["keyboard"] = "⌨️",
        ["camera"] = "📷", ["video_camera"] = "📹", ["movie_camera"] = "🎥", ["headphones"] = "🎧",
        ["speaker"] = "🔊", ["mute"] = "🔇", ["microphone"] = "🎙️", ["musical_note"] = "🎵",
        ["folder"] = "📁", ["file_folder"] = "📁", ["open_file_folder"] = "📂", ["page_facing_up"] = "📄",
        ["clipboard"] = "📋", ["chart_with_upwards_trend"] = "📈", ["bar_chart"] = "📊",
        ["speech_balloon"] = "💬", ["thought_balloon"] = "💭", ["email"] = "📧", ["inbox_tray"] = "📥",
        ["outbox_tray"] = "📤", ["label"] = "🏷️", ["recycle"] = "♻️", ["wastebasket"] = "🗑️",
        ["globe_with_meridians"] = "🌐", ["earth_americas"] = "🌎", ["house"] = "🏠", ["airplane"] = "✈️",
        ["rainbow"] = "🌈", ["sunny"] = "☀️", ["cloud"] = "☁️", ["umbrella"] = "☔", ["snowflake"] = "❄️",
        ["moon"] = "🌙", ["brain"] = "🧠", ["robot"] = "🤖", ["ghost"] = "👻", ["alien"] = "👽",
        ["unicorn"] = "🦄", ["cat"] = "🐱", ["dog"] = "🐶", ["penguin"] = "🐧", ["seedling"] = "🌱",
        ["herb"] = "🌿", ["evergreen_tree"] = "🌲", ["cherry_blossom"] = "🌸", ["pizza"] = "🍕",
        ["cake"] = "🎂", ["dart"] = "🎯", ["gamepad"] = "🎮", ["battery"] = "🔋", ["electric_plug"] = "🔌",
        ["toolbox"] = "🧰", ["test_tube"] = "🧪", ["microscope"] = "🔬", ["telescope"] = "🔭",
        ["green_circle"] = "🟢", ["yellow_circle"] = "🟡", ["red_circle"] = "🔴", ["blue_circle"] = "🔵",
        ["purple_circle"] = "🟣", ["white_circle"] = "⚪", ["black_circle"] = "⚫",
        ["arrow_right"] = "➡️", ["arrow_left"] = "⬅️", ["arrow_up"] = "⬆️", ["arrow_down"] = "⬇️",
        ["new"] = "🆕", ["up"] = "🆙", ["cool"] = "🆒", ["free"] = "🆓", ["ok"] = "🆗", ["sos"] = "🆘"
    };

    internal static string ExpandShortcodes(string text)
    {
        if (!text.Contains(':')) return text;
        return ShortcodePattern.Replace(text, match =>
            Shortcodes.TryGetValue(match.Groups[1].Value, out string? emoji) ? emoji : match.Value);
    }

    /// <summary>Splits text into alternating plain-text and emoji grapheme segments.</summary>
    internal static IEnumerable<(string Text, bool IsEmoji)> SplitSegments(string text)
    {
        if (string.IsNullOrEmpty(text)) yield break;
        // Fast path: pure ASCII with no keycap combining marks cannot contain emojis.
        bool mayHaveEmoji = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] >= 0x2000 || char.IsSurrogate(text[i])) { mayHaveEmoji = true; break; }
        }
        if (!mayHaveEmoji)
        {
            yield return (text, false);
            yield break;
        }

        var buffer = new StringBuilder();
        var enumerator = StringInfo.GetTextElementEnumerator(text);
        while (enumerator.MoveNext())
        {
            string grapheme = enumerator.GetTextElement();
            if (IsEmojiGrapheme(grapheme))
            {
                if (buffer.Length > 0)
                {
                    yield return (buffer.ToString(), false);
                    buffer.Clear();
                }
                yield return (grapheme, true);
            }
            else
            {
                buffer.Append(grapheme);
            }
        }
        if (buffer.Length > 0) yield return (buffer.ToString(), false);
    }

    internal static bool IsEmojiGrapheme(string grapheme)
    {
        if (string.IsNullOrEmpty(grapheme)) return false;
        // Text presentation selector U+FE0E explicitly requests plain monochrome text.
        if (grapheme.Contains('\uFE0E')) return false;
        // Keycap sequences (e.g. 1️⃣, #️⃣, *️⃣) or explicit emoji presentation selector U+FE0F.
        if (grapheme.Contains('\u20E3')) return true;
        bool hasEmojiSelector = grapheme.Contains('\uFE0F');
        if (!Rune.TryGetRuneAt(grapheme, 0, out var rune)) return false;
        int cp = rune.Value;
        if (IsDefaultEmojiCodePoint(cp)) return true;
        if (hasEmojiSelector && IsEmojiCapableCodePoint(cp)) return true;
        return false;
    }

    private static bool IsDefaultEmojiCodePoint(int cp) =>
        (cp >= 0x1F000 && cp <= 0x1FAFF) || // Mahjong, Playing Cards, Enclosed Ideographic, Misc Symbols & Pictographs, Emoticons, Transport, Supplemental, Extended-A
        (cp >= 0x2600 && cp <= 0x26FF && IsDefaultBmpEmoji(cp)) ||
        (cp >= 0x2700 && cp <= 0x27BF && IsDefaultDingbatEmoji(cp)) ||
        cp is 0x231A or 0x231B or 0x23E9 or 0x23EA or 0x23EB or 0x23EC or 0x23F0 or 0x23F3
            or 0x25FD or 0x25FE or 0x2B1B or 0x2B1C or 0x2B50 or 0x2B55;

    private static bool IsDefaultBmpEmoji(int cp) =>
        cp is 0x2614 or 0x2615 or (>= 0x2648 and <= 0x2653) or 0x267F or 0x2693 or 0x26A1
            or 0x26AA or 0x26AB or 0x26BD or 0x26BE or 0x26C4 or 0x26C5 or 0x26CE or 0x26D4
            or 0x26EA or 0x26F2 or 0x26F3 or 0x26F5 or 0x26FA or 0x26FD;

    private static bool IsDefaultDingbatEmoji(int cp) =>
        cp is 0x2705 or 0x270A or 0x270B or 0x2728 or 0x274C or 0x274E
            or (>= 0x2753 and <= 0x2755) or 0x2757 or (>= 0x2795 and <= 0x2797) or 0x27B0 or 0x27BF;

    private static bool IsEmojiCapableCodePoint(int cp) =>
        (cp >= 0x2600 && cp <= 0x27BF) ||
        (cp >= 0x2300 && cp <= 0x23FF) ||
        (cp >= 0x2194 && cp <= 0x21AA) ||
        (cp >= 0x25AA && cp <= 0x25FE) ||
        (cp >= 0x2934 && cp <= 0x2B55) ||
        cp is 0x00A9 or 0x00AE or 0x203C or 0x2049 or 0x2122 or 0x2139 or 0x3030 or 0x303D or 0x3297 or 0x3299;
}
