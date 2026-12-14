using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace DesktopTools.Extras;

/// <summary>Lightweight theme-aware syntax highlighting for fenced Markdown code blocks.</summary>
internal static class MarkdownSyntax
{
    private static readonly Regex TokenPattern = new(
        @"(?<comment>//[^\n]*|#[^\n]*|--[^\n]*|/\*[\s\S]*?\*/)" +
        @"|(?<string>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*')" +
        @"|(?<tag></?[A-Za-z][A-Za-z0-9:_-]*)" +
        @"|(?<number>\b0x[0-9a-fA-F]+\b|\b\d+(?:\.\d+)?\b)" +
        @"|(?<word>\b[A-Za-z_][A-Za-z0-9_]*\b)",
        RegexOptions.NonBacktracking);

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "async", "await", "bool", "break", "byte", "case", "catch", "char", "class", "const",
        "continue", "decimal", "def", "default", "delegate", "do", "double", "elif", "else", "enum", "event",
        "except", "export", "extends", "extern", "false", "finally", "float", "fn", "for", "foreach", "from",
        "function", "get", "global", "goto", "if", "implements", "import", "in", "init", "int", "interface",
        "internal", "is", "lambda", "let", "lock", "long", "match", "mut", "namespace", "new", "nil", "None",
        "null", "object", "operator", "out", "override", "package", "param", "params", "pass", "private",
        "protected", "pub", "public", "raise", "readonly", "record", "ref", "return", "sealed", "select", "self",
        "set", "short", "sizeof", "static", "string", "struct", "super", "switch", "this", "throw", "true",
        "True", "False", "try", "type", "typeof", "uint", "ulong", "unchecked", "unsafe", "using", "var",
        "virtual", "void", "volatile", "where", "while", "with", "yield", "SELECT", "FROM", "WHERE", "JOIN",
        "INSERT", "UPDATE", "DELETE", "CREATE", "TABLE", "ORDER", "GROUP", "BY", "VALUES", "AND", "OR", "NOT"
    };

    private static bool IsDarkTheme() =>
        Application.Current?.TryFindResource("Surface") is SolidColorBrush surface && surface.Color.R < 128;

    private static SolidColorBrush Frozen(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    internal static void AppendCodeLines(Paragraph paragraph, IReadOnlyList<string> lines, string language, FontFamily mono, ref int budget)
    {
        bool dark = IsDarkTheme();
        string lang = language.Trim().ToLowerInvariant();
        bool isDiff = lang is "diff" or "patch";
        bool highlight = !string.IsNullOrEmpty(lang) && lang is not ("text" or "txt" or "plain" or "plaintext");

        var keywordBrush = dark ? Frozen(125, 182, 255) : Frozen(0, 92, 197);
        var stringBrush = dark ? Frozen(165, 214, 167) : Frozen(17, 99, 41);
        var commentBrush = dark ? Frozen(139, 148, 158) : Frozen(106, 115, 125);
        var numberBrush = dark ? Frozen(242, 184, 114) : Frozen(176, 82, 0);
        var tagBrush = dark ? Frozen(126, 231, 135) : Frozen(17, 99, 41);
        var diffAddFg = dark ? Frozen(175, 245, 180) : Frozen(17, 99, 41);
        var diffAddBg = dark ? Frozen(46, 160, 67, 46) : Frozen(46, 160, 67, 36);
        var diffDelFg = dark ? Frozen(255, 184, 184) : Frozen(182, 35, 36);
        var diffDelBg = dark ? Frozen(248, 81, 73, 46) : Frozen(248, 81, 73, 34);

        for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
        {
            if (lineIndex > 0) paragraph.Inlines.Add(new LineBreak());
            string line = lines[lineIndex];
            if (--budget < 0) return;

            if (isDiff)
            {
                var run = new Run(line) { FontFamily = mono };
                if (line.StartsWith('+') && !line.StartsWith("+++", StringComparison.Ordinal))
                {
                    run.Foreground = diffAddFg;
                    run.Background = diffAddBg;
                }
                else if (line.StartsWith('-') && !line.StartsWith("---", StringComparison.Ordinal))
                {
                    run.Foreground = diffDelFg;
                    run.Background = diffDelBg;
                }
                else if (line.StartsWith("@@", StringComparison.Ordinal))
                {
                    run.Foreground = keywordBrush;
                }
                paragraph.Inlines.Add(run);
                continue;
            }

            if (!highlight || line.Length == 0 || line.Length > 2000)
            {
                paragraph.Inlines.Add(new Run(line) { FontFamily = mono });
                continue;
            }

            int pos = 0;
            foreach (Match m in TokenPattern.Matches(line))
            {
                if (--budget < 0)
                {
                    if (pos < line.Length) paragraph.Inlines.Add(new Run(line[pos..]) { FontFamily = mono });
                    return;
                }
                if (m.Index > pos)
                    paragraph.Inlines.Add(new Run(line[pos..m.Index]) { FontFamily = mono });

                var token = m.Value;
                Brush? fg = null;
                FontStyle fontStyle = FontStyles.Normal;
                if (m.Groups["comment"].Success)
                {
                    // Avoid treating CSS/HTML/PowerShell # only when appropriate; C-family uses // and /* */
                    bool hashLang = lang is "py" or "python" or "ps1" or "powershell" or "pwsh" or "sh" or "bash" or "zsh" or "yaml" or "yml" or "toml" or "rb" or "ruby";
                    bool dashSql = lang is "sql" or "lua" or "haskell";
                    if ((token.StartsWith('#') && !hashLang) || (token.StartsWith("--", StringComparison.Ordinal) && !dashSql))
                    {
                        paragraph.Inlines.Add(new Run(token) { FontFamily = mono });
                        pos = m.Index + m.Length;
                        continue;
                    }
                    fg = commentBrush;
                    fontStyle = FontStyles.Italic;
                }
                else if (m.Groups["string"].Success) fg = stringBrush;
                else if (m.Groups["tag"].Success) fg = tagBrush;
                else if (m.Groups["number"].Success) fg = numberBrush;
                else if (m.Groups["word"].Success && Keywords.Contains(token)) fg = keywordBrush;

                var run = new Run(token) { FontFamily = mono, FontStyle = fontStyle };
                if (fg != null) run.Foreground = fg;
                paragraph.Inlines.Add(run);
                pos = m.Index + m.Length;
            }
            if (pos < line.Length)
                paragraph.Inlines.Add(new Run(line[pos..]) { FontFamily = mono });
        }
    }
}
