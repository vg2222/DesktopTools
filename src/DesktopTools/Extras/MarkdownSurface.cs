using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.UI;

namespace DesktopTools.Extras;

/// <summary>Optional presentation only: the existing TextBox remains the sole source and undo history.</summary>
internal sealed class MarkdownSurface : DockPanel
{
    private readonly TextBox editor;
    private readonly FrameworkElement source;
    private readonly Grid body = new();
    private readonly Border splitDivider = new() { Width = 1, Visibility = Visibility.Collapsed };
    private readonly WrapPanel bar = new() { Margin = new Thickness(0, 2, 0, 6) };
    private readonly FlowDocumentScrollViewer preview = new()
    {
        Visibility = Visibility.Collapsed, IsToolBarVisible = false, MaxWidth = 830,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        BorderThickness = new Thickness(0), Background = Brushes.Transparent,
        FocusVisualStyle = null
    };
    private readonly Button toggle;
    private readonly Button? splitToggle;
    private readonly DispatcherTimer liveRefresh = new() { Interval = TimeSpan.FromMilliseconds(95) };
    private bool splitMode, updatingTask;

    private readonly bool separateToggle;
    internal MarkdownSurface(TextBox editor, FrameworkElement source, Panel? commands = null)
    {
        this.editor = editor;
        this.source = source;
        this.editor.FocusVisualStyle = null;
        SetDock(bar, Dock.Top);
        Children.Add(bar);
        toggle = Ui.Button(L.T("Markdown preview"), TogglePreview);
        Compact(toggle);
        separateToggle = commands != null;
        if (separateToggle)
        {
            splitToggle = Ui.Button(L.T("Split view"), ToggleSplit, ButtonKind.Ghost);
            Compact(splitToggle);
            splitToggle.MinHeight = 32;
            splitToggle.Padding = new Thickness(10, 4, 10, 4);
            splitToggle.Margin = new Thickness(0, 0, 6, 0);
            splitToggle.Name = "DocumentSplit";
            DesignTokens.SetButtonRadius(splitToggle, new CornerRadius(10));
            Ui.Tip(splitToggle, L.T("Split view") + " (Ctrl+Shift+E)");
            AutomationProperties.SetName(splitToggle, L.T("Split view"));
            commands!.Children.Add(splitToggle);
        }
        (commands ?? bar).Children.Add(toggle);
        if (separateToggle)
        {
            toggle.MinHeight = 32;
            toggle.Padding = new Thickness(12, 4, 12, 4);
            toggle.FontWeight = FontWeights.SemiBold;
            DesignTokens.SetButtonRadius(toggle, new CornerRadius(10));
            toggle.Name = "DocumentMode";
            toggle.SetResourceReference(Control.BackgroundProperty, "Accent");
            toggle.SetResourceReference(Control.ForegroundProperty, "AccentText");
            bar.Margin = new Thickness(13, 6, 13, 5);
            SizeChanged += (_, _) => UpdateToggle();
            UpdateToggle();
        }
        Format("B", "**", "**", "Ctrl+B");
        Format("I", "*", "*", "Ctrl+I");
        Format("S", "~~", "~~", "Ctrl+Shift+X");
        Format("‹›", "`", "`");
        Format("H₁", "# ", "");
        Format("H₂", "## ", "");
        Format("H₃", "### ", "");
        Format("•", "- ", "");
        Format("1.", "1. ", "");
        Format("[ ]", "- [ ] ", "");
        Format("❝", "> ", "");
        Format("!", "> [!NOTE]\r\n> ", "");
        Format("[]", "[", "]()", "Ctrl+K");
        Format("⊞", $"| {L.T("Column")} 1 | {L.T("Column")} 2 |\r\n| --- | --- |\r\n| ", $" | {L.T("Value")} |");
        Format("—", "\r\n---\r\n", "");
        Format("</>", "```\r\n", "\r\n```");
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        splitDivider.SetResourceReference(Border.BackgroundProperty, "Divider");
        splitDivider.Margin = new Thickness(6, 4, 6, 4);
        Grid.SetColumn(source, 0);
        Grid.SetColumn(splitDivider, 1);
        Grid.SetColumn(preview, 0);
        body.Children.Add(source);
        body.Children.Add(splitDivider);
        body.Children.Add(preview);
        Children.Add(body);
        DocumentScroll.Attach(body, editor, preview);
        preview.PreviewMouseLeftButtonUp += OnPreviewClick;
        editor.PreviewKeyDown += OnEditorSmartKeyDown;
        liveRefresh.Tick += (_, _) =>
        {
            liveRefresh.Stop();
            if (splitMode && Enabled && !RefreshPreviewDocument()) ShowPreview(false);
        };
        Unloaded += (_, _) => liveRefresh.Stop();
        editor.TextChanged += (_, _) =>
        {
            if (updatingTask) return;
            if (splitMode)
            {
                liveRefresh.Stop();
                liveRefresh.Start();
            }
            else if (preview.Visibility == Visibility.Visible)
            {
                ShowPreview(false);
            }
        };
    }

    private void OnPreviewClick(object sender, MouseButtonEventArgs e)
    {
        if (!Enabled || editor.IsReadOnly || preview.Document == null || liveRefresh.IsEnabled) return;
        var hitPoint = e.GetPosition(preview);
        foreach (var mark in FindVisualChildren<TaskMark>(preview))
        {
            if (mark.SourceLine < 0 || !mark.IsVisible) continue;
            var origin = mark.TranslatePoint(new Point(0, 0), preview);
            var rect = new Rect(origin.X - 4, origin.Y - 4, mark.ActualWidth + 8, mark.ActualHeight + 8);
            if (!rect.Contains(hitPoint)) continue;
            e.Handled = TogglePreviewTask(mark);
            return;
        }
    }

    internal bool TogglePreviewTask(TaskMark mark)
    {
        if (editor.IsReadOnly || preview.Document == null || liveRefresh.IsEnabled) return false;
        updatingTask = true;
        try
        {
            if (!ToggleTaskLine(mark.SourceLine)) return false;
            if (!RefreshPreviewDocument()) ShowPreview(false);
            return true;
        }
        finally { updatingTask = false; }
    }

    private bool ToggleTaskLine(int targetLine)
    {
        string text = editor.Text;
        int lineIndex = 0;
        int start = 0;
        while (start <= text.Length)
        {
            int end = text.IndexOf('\n', start);
            int lineLen = (end < 0 ? text.Length : end) - start;
            if (lineLen > 0 && text[start + lineLen - 1] == '\r') lineLen--;
            if (lineIndex == targetLine)
            {
                string line = text.Substring(start, lineLen);
                int prefix = 0;
                while (prefix < line.Length && line[prefix] is ' ' or '>') prefix++;
                var match = Marker.Match(line[prefix..]);
                if (!match.Success) return false;
                int boxOffset = prefix + match.Length;
                if (boxOffset + 4 > line.Length) return false;
                string token = line.Substring(boxOffset, 4);
                string? replacement = token switch
                {
                    "[ ] " => "[x] ",
                    "[x] " or "[X] " => "[ ] ",
                    _ => null
                };
                if (replacement == null) return false;
                int caret = editor.SelectionStart;
                using (editor.DeclareChangeBlock())
                {
                    editor.Select(start + boxOffset, 4);
                    editor.SelectedText = replacement;
                }
                editor.Select(Math.Min(caret, editor.Text.Length), 0);
                return true;
            }
            if (end < 0) break;
            start = end + 1;
            lineIndex++;
        }
        return false;
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in FindVisualChildren<T>(child)) yield return nested;
        }
    }

    private void OnEditorSmartKeyDown(object sender, KeyEventArgs e)
    {
        if (!Enabled || editor.IsReadOnly || e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || editor.SelectionLength != 0) return;
        int caret = editor.SelectionStart;
        string text = editor.Text;
        int lineStart = caret > 0 ? text.LastIndexOf('\n', caret - 1) + 1 : 0;
        string beforeCaret = text[lineStart..caret];
        string nl = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

        // Blockquote continuation
        var quoteMatch = Regex.Match(beforeCaret, @"^(?<indent> *)(?<prefix>(?:> ?)+)");
        if (quoteMatch.Success)
        {
            string rest = beforeCaret[quoteMatch.Length..];
            if (string.IsNullOrWhiteSpace(rest))
            {
                // Empty quote line ends the blockquote cleanly.
                using (editor.DeclareChangeBlock())
                {
                    editor.Select(lineStart, caret - lineStart);
                    editor.SelectedText = "";
                }
                e.Handled = true;
                return;
            }
            string nextQuote = nl + quoteMatch.Value.TrimEnd() + " ";
            using (editor.DeclareChangeBlock()) editor.SelectedText = nextQuote;
            editor.Select(caret + nextQuote.Length, 0);
            e.Handled = true;
            return;
        }

        // List / task continuation
        var listMatch = Marker.Match(beforeCaret);
        if (!listMatch.Success) return;
        string indent = listMatch.Groups["indent"].Value;
        string bullet = listMatch.Groups["bullet"].Value;
        string afterMarker = beforeCaret[listMatch.Length..];
        bool isTask = afterMarker.StartsWith("[ ] ", StringComparison.Ordinal) ||
                      afterMarker.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase);
        string contentAfter = isTask ? afterMarker[4..] : afterMarker;
        if (string.IsNullOrWhiteSpace(contentAfter))
        {
            using (editor.DeclareChangeBlock())
            {
                editor.Select(lineStart, caret - lineStart);
                editor.SelectedText = "";
            }
            e.Handled = true;
            return;
        }
        string nextMarker;
        if (isTask) nextMarker = $"{indent}{bullet} [ ] ";
        else if (bullet.Length > 1 && int.TryParse(bullet[..^1], out int number))
            nextMarker = $"{indent}{number + 1}{bullet[^1]} ";
        else nextMarker = $"{indent}{bullet} ";
        string insertion = nl + nextMarker;
        using (editor.DeclareChangeBlock()) editor.SelectedText = insertion;
        editor.Select(caret + insertion.Length, 0);
        e.Handled = true;
    }

    internal bool Enabled
    {
        get => toggle.Visibility == Visibility.Visible;
        set
        {
            toggle.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            if (splitToggle != null) splitToggle.Visibility = toggle.Visibility;
            splitMode = false;
            ShowPreview(false);
            bar.Visibility = toggle.Visibility;
        }
    }

    private static void Compact(Button button)
    {
        button.Padding = new Thickness(6, 2, 6, 2);
        button.Margin = new Thickness(0, 0, 2, 0);
        button.MinWidth = button.MinHeight = 28;
        button.FontSize = 13;
    }

    internal bool IsPreview => preview.Visibility == Visibility.Visible && !splitMode;
    internal bool IsSplit => splitMode;
    internal void SetZoom(int percent) => preview.Zoom = percent;

    internal void TogglePreview()
    {
        if (!Enabled) return;
        ShowPreview(!IsPreview);
        if (!separateToggle) return;
        if (IsPreview) preview.Focus();
        else editor.Focus();
    }

    internal void ToggleSplit()
    {
        if (!Enabled || !separateToggle) return;
        splitMode = !splitMode;
        if (splitMode)
        {
            if (!RefreshPreviewDocument()) { splitMode = false; return; }
            body.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            body.ColumnDefinitions[2].Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(source, 0);
            Grid.SetColumn(preview, 2);
            preview.MaxWidth = double.PositiveInfinity;
            splitDivider.Visibility = Visibility.Visible;
            source.Visibility = Visibility.Visible;
            preview.Visibility = Visibility.Visible;
            bar.Visibility = toggle.Visibility;
            foreach (Button button in bar.Children) if (button != toggle) button.Visibility = Visibility.Visible;
            UpdateToggle();
            if (IsLoaded) Motion.Transition(preview);
            editor.Focus();
        }
        else
        {
            liveRefresh.Stop();
            ShowPreview(false);
            editor.Focus();
        }
    }

    private bool RefreshPreviewDocument()
    {
        if (Render(editor.Text) is not { } document)
        {
            MessageBox.Show(Window.GetWindow(this), L.T("Too large for preview."), "DesktopTools");
            return false;
        }
        var viewer = FindVisualChildren<ScrollViewer>(preview).FirstOrDefault();
        double offset = preview.Document == null ? 0 : viewer?.VerticalOffset ?? 0;
        preview.Document = document;
        if (offset > 0) viewer?.ScrollToVerticalOffset(offset);
        return true;
    }

    private void UpdateToggle()
    {
        string action = IsPreview ? L.T("Edit") : L.T("Markdown preview");
        toggle.Content = separateToggle && !IsPreview && ActualWidth < 590 ? "MD" : action;
        Ui.SetGlyph(toggle, IsPreview ? ToolIcons.GeometryFor("Pen") : separateToggle ? ToolIcons.GeometryFor("Notes") : null);
        AutomationProperties.SetName(toggle, action);
        if (separateToggle) Ui.Tip(toggle, action + " (Ctrl+E)");
        if (splitToggle != null)
        {
            splitToggle.Content = ActualWidth < 700 ? "◫" : L.T("Split view");
            splitToggle.SetResourceReference(Control.BackgroundProperty, splitMode ? "Selected" : "Surface");
            if (!splitMode) splitToggle.Background = Brushes.Transparent;
            AutomationProperties.SetItemStatus(splitToggle, splitMode ? L.T("Selected") : "");
        }
    }

    internal void InsertMarkup(string prefix, string suffix)
    {
        if (!Enabled || editor.IsReadOnly || IsPreview) return;
        int start = editor.SelectionStart;
        string selection = editor.SelectedText;
        if (editor.MaxLength > 0 && editor.Text.Length + prefix.Length + suffix.Length > editor.MaxLength) return;
        using (editor.DeclareChangeBlock())
            editor.SelectedText = prefix + selection + suffix;
        editor.Select(start + prefix.Length, selection.Length);
        editor.Focus();
    }

    private void Format(string label, string prefix, string suffix, string? shortcut = null)
    {
        var button = Ui.Button(label, () => InsertMarkup(prefix, suffix));
        Compact(button);
        if (separateToggle)
        {
            if (label is "H₁" or "•" or "❝" or "[]") button.Margin = new Thickness(8, 0, 2, 0);
            DesignTokens.SetButtonRadius(button, DesignTokens.CompactRadius);
        }
        if (prefix == "- [ ] ") button.Content = new TaskMark(true);
        button.Background = Brushes.Transparent;
        button.SetResourceReference(Control.ForegroundProperty, "Muted");
        if (label == "B") button.FontWeight = FontWeights.Bold;
        if (label == "I") button.FontStyle = FontStyles.Italic;
        if (label == "S")
        {
            button.Content = new TextBlock { Text = "S", TextDecorations = TextDecorations.Strikethrough, VerticalAlignment = VerticalAlignment.Center };
        }
        button.ToolTip = prefix + L.T("Text") + suffix + (separateToggle && shortcut != null ? " (" + shortcut + ")" : "");
        AutomationProperties.SetName(button, (string)button.ToolTip);
        bar.Children.Add(button);
    }

    internal void ShowPreview(bool show)
    {
        if (show && !RefreshPreviewDocument()) return;
        liveRefresh.Stop();
        splitMode = false;
        body.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        body.ColumnDefinitions[2].Width = new GridLength(0);
        Grid.SetColumn(source, 0);
        Grid.SetColumn(preview, 0);
        preview.MaxWidth = 830;
        splitDivider.Visibility = Visibility.Collapsed;
        if (!show) preview.Document = null;
        bool changed = show != (preview.Visibility == Visibility.Visible);
        preview.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        source.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        UpdateToggle();
        foreach (Button button in bar.Children) if (button != toggle) button.Visibility = source.Visibility;
        if (separateToggle) bar.Visibility = show ? Visibility.Collapsed : toggle.Visibility;
        if (changed && IsLoaded) Motion.Transition(show ? preview : source);
    }

    // Both states share a fixed box; font fallback otherwise mixes emoji and text glyphs.
    internal sealed class TaskMark : Control
    {
        internal bool Done { get; }
        internal int SourceLine { get; }
        internal TaskMark(bool done, int sourceLine = -1)
        {
            Done = done;
            SourceLine = sourceLine;
            Width = Height = 16;
            IsHitTestVisible = Focusable = false;
            SetResourceReference(ForegroundProperty, done ? "Text" : "Muted");
            SetResourceReference(BackgroundProperty, "Surface");
            AutomationProperties.SetName(this, done ? "[x]" : "[ ]");
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(Done ? Foreground : null, new Pen(Foreground, 1.5),
                new Rect(.75, .75, 14.5, 14.5), 3.5, 3.5);
            if (!Done) return;
            var pen = new Pen(Background, 1.85) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(pen, new Point(3.9, 8.1), new Point(6.7, 10.8));
            dc.DrawLine(pen, new Point(6.7, 10.8), new Point(12.1, 5.2));
        }
    }

    // Only inert text, tables, GitHub styling and our own fixed vector/emoji visuals. Never load remote images or URIs.
    private static readonly Regex Inline = new(
        @"(?<escape>\\[\\`*_{}\[\]()#+\-.!~|])" +
        @"|(?<imglink>!\[(?<imgalt>[^\]\n]*)\]\((?<imgtarget>[^)\n]*)\))" +
        @"|\[(?<label>[^\]\n]+)\]\((?<target>[^)\n]*)\)" +
        @"|\[\^(?<fnref>[A-Za-z0-9_-]{1,24})\]" +
        @"|``(?<code2>[^`\n]+(?:`[^`\n]+)*)``" +
        @"|`(?<code>[^`\n]+)`" +
        @"|\*\*\*(?<bolditalic>[^*\n]+)\*\*\*|___(?<bolditalic2>[^_\n]+)___" +
        @"|\*\*(?<bold>[^*\n]+)\*\*|__(?<bold2>[^_\n]+)__" +
        @"|~~(?<strike>[^~\n]+)~~" +
        @"|==(?<mark>[^=\n]+)==" +
        @"|\*(?<italic>[^*\n]+)\*|_(?<italic2>[^_\n]+)_" +
        @"|<kbd>(?<kbd>[^<\n]+)</kbd>" +
        @"|<sub>(?<sub>[^<\n]+)</sub>" +
        @"|<sup>(?<sup>[^<\n]+)</sup>" +
        @"|<del>(?<del>[^<\n]+)</del>" +
        @"|<mark>(?<hmark>[^<\n]+)</mark>" +
        @"|(?<br><br\s*/?>)" +
        @"|(?<autolink>https?://[^\s<>()]+)",
        RegexOptions.NonBacktracking);
    private static readonly Regex Marker = new(@"^(?<indent> *)(?<bullet>[-*+]|\d{1,9}[.)]) +", RegexOptions.NonBacktracking);
    private static readonly Regex Divider = new(@"^:?-{3,}:?$", RegexOptions.NonBacktracking);
    private static readonly Regex HorizontalRule = new(@"^ {0,3}(?:(?:- *){3,}|(?:\* *){3,}|(?:_ *){3,})$", RegexOptions.NonBacktracking);
    private static readonly Regex AlertHeader = new(@"^>\s*\[!(?<kind>NOTE|TIP|IMPORTANT|WARNING|CAUTION)\]\s*$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    private static readonly Regex FootnoteDefinition = new(@"^\[\^(?<id>[A-Za-z0-9_-]{1,24})\]:\s*(?<text>.+)$", RegexOptions.NonBacktracking);
    private static readonly Regex SetextH1 = new(@"^={3,}\s*$", RegexOptions.NonBacktracking);
    private static readonly Regex SetextH2 = new(@"^-{3,}\s*$", RegexOptions.NonBacktracking);
    private static readonly FontFamily Mono = new("Consolas");
    private static readonly FontFamily EmojiFont = new("Segoe UI Emoji");

    private static string[] Cells(string line)
    {
        line = line.Trim();
        if (line.StartsWith('|')) line = line[1..];
        if (line.EndsWith('|')) line = line[..^1];
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] == '|')
            {
                current.Append('|');
                i++;
            }
            else if (line[i] == '|')
            {
                result.Add(current.ToString().Trim());
                current.Clear();
            }
            else current.Append(line[i]);
        }
        result.Add(current.ToString().Trim());
        return result.ToArray();
    }

    private static TextAlignment ColumnAlignment(string spec)
    {
        bool left = spec.StartsWith(':');
        bool right = spec.EndsWith(':');
        return left && right ? TextAlignment.Center : right ? TextAlignment.Right : TextAlignment.Left;
    }

    internal static FlowDocument? Render(string text)
    {
        if (text.Length > 160_000) return null;
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(22, 24, 22, 36), FontSize = 16, LineHeight = 24,
            TextAlignment = TextAlignment.Left, FocusVisualStyle = null
        };
        doc.SetResourceReference(FlowDocument.ForegroundProperty, "Text");
        doc.SetResourceReference(FlowDocument.FontFamilyProperty, "BodyFont");
        using var reader = new StringReader(text);
        var lines = new List<string>();
        while (reader.ReadLine() is { } input)
        {
            if (lines.Count >= 3000 || input.Length > 16000) return null;
            lines.Add(input);
        }
        // Each emoji creates an embedded visual. Count these before creating
        // any native bitmaps, including shortcodes and multi-codepoint clusters.
        int budget = 4000;
        foreach (var segment in MarkdownEmoji.SplitSegments(MarkdownEmoji.ExpandShortcodes(text)))
            if (segment.IsEmoji && --budget < 0) return null;
        var footnotes = new List<(string Id, string Text)>();
        if (!RenderBlocks(doc.Blocks, lines, 0, lines.Count, ref budget, footnotes)) return null;

        if (footnotes.Count > 0)
        {
            doc.Blocks.Add(CreateHorizontalRule());
            foreach (var (id, bodyText) in footnotes)
            {
                if (--budget < 0) return null;
                var fnPara = new Paragraph { FontSize = 13.5, LineHeight = 20, Margin = new Thickness(0, 0, 0, 5) };
                fnPara.SetResourceReference(TextElement.ForegroundProperty, "Muted");
                fnPara.Inlines.Add(new Run($"[{id}] ") { FontWeight = FontWeights.SemiBold });
                if (!AddRuns(fnPara, bodyText, 13.5, ref budget)) return null;
                doc.Blocks.Add(fnPara);
            }
        }
        return doc;
    }

    private static Block CreateHorizontalRule()
    {
        var rule = new Border { Height = 2, Margin = new Thickness(0, 10, 0, 14), CornerRadius = new CornerRadius(1) };
        rule.SetResourceReference(Border.BackgroundProperty, "Divider");
        return new BlockUIContainer(rule) { Margin = new Thickness(0) };
    }

    private static bool RenderBlocks(BlockCollection blocks, List<string> lines, int start, int end, ref int budget, List<(string Id, string Text)> footnotes, int depth = 0, int lineOffset = 0)
    {
        if (depth > 24) return false;
        for (int i = start; i < end; i++)
        {
            string line = lines[i];
            if (--budget < 0) return false;
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Fenced code blocks (``` or ~~~)
            string trimmedStart = line.TrimStart();
            if (trimmedStart.StartsWith("```", StringComparison.Ordinal) || trimmedStart.StartsWith("~~~", StringComparison.Ordinal))
            {
                char fenceChar = trimmedStart[0];
                int fenceLen = trimmedStart.TakeWhile(c => c == fenceChar).Count();
                string language = trimmedStart[fenceLen..].Trim();
                var codeLines = new List<string>();
                i++;
                while (i < end)
                {
                    string candidate = lines[i].TrimStart();
                    if (candidate.Length >= fenceLen && candidate.TakeWhile(c => c == fenceChar).Count() >= fenceLen &&
                        string.IsNullOrWhiteSpace(candidate.TrimStart(fenceChar)))
                        break;
                    codeLines.Add(lines[i]);
                    i++;
                }
                var codePara = new Paragraph
                {
                    Margin = new Thickness(0, 4, 0, 12),
                    Padding = new Thickness(14, 11, 14, 11),
                    BorderThickness = new Thickness(1),
                    FontFamily = Mono,
                    FontSize = 14,
                    LineHeight = 21
                };
                codePara.SetResourceReference(TextElement.BackgroundProperty, "Field");
                codePara.SetResourceReference(Block.BorderBrushProperty, "Stroke");
                if (codeLines.Count > 0) MarkdownSyntax.AppendCodeLines(codePara, codeLines, language, Mono, ref budget);
                else codePara.Inlines.Add(new Run(" ") { FontFamily = Mono });
                if (budget < 0) return false;
                blocks.Add(codePara);
                continue;
            }

            // Collapsible GitHub <details><summary>...</summary>...</details>
            if (trimmedStart.Equals("<details>", StringComparison.OrdinalIgnoreCase) ||
                trimmedStart.Equals("<details open>", StringComparison.OrdinalIgnoreCase))
            {
                bool isExpanded = trimmedStart.Contains("open", StringComparison.OrdinalIgnoreCase);
                int closeIdx = -1;
                for (int j = i + 1; j < end; j++)
                {
                    if (lines[j].Trim().Equals("</details>", StringComparison.OrdinalIgnoreCase)) { closeIdx = j; break; }
                }
                if (closeIdx > i)
                {
                    string summaryText = L.T("Details");
                    int bodyStart = i + 1;
                    for (int j = i + 1; j < closeIdx; j++)
                    {
                        string sLine = lines[j].Trim();
                        if (sLine.Length == 0) continue;
                        var sm = Regex.Match(sLine, @"^<summary>(?<title>.+?)</summary>$", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
                        if (sm.Success)
                        {
                            summaryText = sm.Groups["title"].Value.Trim();
                            bodyStart = j + 1;
                        }
                        break;
                    }
                    var innerDoc = new FlowDocument
                    {
                        PagePadding = new Thickness(8, 6, 8, 4), FontSize = 15, LineHeight = 22,
                        TextAlignment = TextAlignment.Left, FocusVisualStyle = null
                    };
                    innerDoc.SetResourceReference(FlowDocument.ForegroundProperty, "Text");
                    innerDoc.SetResourceReference(FlowDocument.FontFamilyProperty, "BodyFont");
                    if (!RenderBlocks(innerDoc.Blocks, lines, bodyStart, closeIdx, ref budget, footnotes, depth + 1, lineOffset)) return false;
                    var innerViewer = new FlowDocumentScrollViewer
                    {
                        Document = innerDoc, IsToolBarVisible = false,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        BorderThickness = new Thickness(0), Background = Brushes.Transparent, FocusVisualStyle = null
                    };
                    var headerText = Ui.Text("", 15, true);
                    AddTextWithEmojis(headerText.Inlines, summaryText, 15);
                    var expander = new Expander
                    {
                        Header = headerText, Content = innerViewer, IsExpanded = isExpanded,
                        Padding = new Thickness(10, 6, 10, 8), FocusVisualStyle = null
                    };
                    expander.SetResourceReference(Control.ForegroundProperty, "Text");
                    var box = new Border
                    {
                        Child = expander, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
                        Margin = new Thickness(0, 4, 0, 12)
                    };
                    box.SetResourceReference(Border.BorderBrushProperty, "Stroke");
                    box.SetResourceReference(Border.BackgroundProperty, "Field");
                    blocks.Add(new BlockUIContainer(box) { Margin = new Thickness(0) });
                    i = closeIdx;
                    continue;
                }
            }

            // Footnote definitions [^id]: text
            if (FootnoteDefinition.Match(line) is { Success: true } fn)
            {
                footnotes.Add((fn.Groups["id"].Value, fn.Groups["text"].Value));
                continue;
            }

            // Horizontal rule (---, ***, ___) — must not steal a Setext H2 underline
            if (HorizontalRule.IsMatch(line))
            {
                blocks.Add(CreateHorizontalRule());
                continue;
            }

            // GitHub Alerts / Admonitions (> [!NOTE], > [!TIP], > [!IMPORTANT], > [!WARNING], > [!CAUTION])
            if (AlertHeader.Match(line) is { Success: true } alertMatch)
            {
                string kind = alertMatch.Groups["kind"].Value.ToUpperInvariant();
                var alertLines = new List<string>();
                int j = i + 1;
                while (j < end && lines[j].TrimStart().StartsWith('>'))
                {
                    string stripped = lines[j].TrimStart()[1..];
                    if (stripped.StartsWith(' ')) stripped = stripped[1..];
                    alertLines.Add(stripped);
                    j++;
                }
                var (title, emoji, accentColor) = kind switch
                {
                    "TIP" => ("Tip", "💡", Color.FromRgb(63, 185, 80)),
                    "IMPORTANT" => ("Important", "✨", Color.FromRgb(163, 113, 247)),
                    "WARNING" => ("Warning", "⚠️", Color.FromRgb(210, 153, 34)),
                    "CAUTION" => ("Caution", "🛑", Color.FromRgb(248, 81, 73)),
                    _ => ("Note", "ℹ️", Color.FromRgb(88, 166, 255))
                };
                var accentBrush = new SolidColorBrush(accentColor); accentBrush.Freeze();
                var tintBrush = new SolidColorBrush(Color.FromArgb(24, accentColor.R, accentColor.G, accentColor.B)); tintBrush.Freeze();
                var section = new Section
                {
                    Margin = new Thickness(0, 6, 0, 12),
                    Padding = new Thickness(14, 10, 14, 8),
                    BorderThickness = new Thickness(4, 0, 0, 0),
                    BorderBrush = accentBrush,
                    Background = tintBrush
                };
                var header = new Paragraph { Margin = new Thickness(0, 0, 0, 6), FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = accentBrush };
                AddTextWithEmojis(header.Inlines, emoji + " " + L.T(title), 14.5, FontWeights.SemiBold, null, null, accentBrush, null, expandShortcodes: false);
                section.Blocks.Add(header);
                foreach (string alertLine in alertLines)
                {
                    if (string.IsNullOrWhiteSpace(alertLine)) continue;
                    var ap = new Paragraph { Margin = new Thickness(0, 0, 0, 4), FontSize = 15, LineHeight = 22 };
                    if (!AddRuns(ap, alertLine, 15, ref budget)) return false;
                    section.Blocks.Add(ap);
                }
                blocks.Add(section);
                i = j - 1;
                continue;
            }

            // Blockquotes (> ... and nested >> ...)
            if (trimmedStart.StartsWith('>'))
            {
                var quoteLines = new List<string>();
                int j = i;
                while (j < end && lines[j].TrimStart().StartsWith('>'))
                {
                    string stripped = lines[j].TrimStart()[1..];
                    if (stripped.StartsWith(' ')) stripped = stripped[1..];
                    quoteLines.Add(stripped);
                    j++;
                }
                var quoteSection = new Section
                {
                    Margin = new Thickness(0, 4, 0, 12),
                    Padding = new Thickness(14, 4, 8, 4),
                    BorderThickness = new Thickness(3.5, 0, 0, 0)
                };
                quoteSection.SetResourceReference(Block.BorderBrushProperty, "Stroke");
                quoteSection.SetResourceReference(TextElement.ForegroundProperty, "Muted");
                if (!RenderBlocks(quoteSection.Blocks, quoteLines, 0, quoteLines.Count, ref budget, footnotes, depth + 1, lineOffset + i)) return false;
                blocks.Add(quoteSection);
                i = j - 1;
                continue;
            }

            // GFM Pipe Tables with column alignment
            if (i + 1 < end && line.Contains('|') && lines[i + 1].Contains('|'))
            {
                var separator = Cells(lines[i + 1]);
                if (separator.Length is >= 2 and <= 16 && separator.All(s => Divider.IsMatch(s)) &&
                    Cells(line).Length == separator.Length)
                {
                    var alignments = separator.Select(ColumnAlignment).ToArray();
                    var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 6, 0, 14) };
                    var rows = new TableRowGroup();
                    table.RowGroups.Add(rows);
                    blocks.Add(table);
                    for (int column = 0; column < separator.Length; column++)
                        table.Columns.Add(new TableColumn { Width = new GridLength(separator.Length == 2 && column == 1 ? 2 : 1, GridUnitType.Star) });
                    int rowIndex = 0;
                    while (i < end && lines[i].Contains('|') && !lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal))
                    {
                        var values = Cells(lines[i]);
                        if (values.Length != separator.Length) break;
                        if ((budget -= values.Length) < 0) return false;
                        var row = new TableRow();
                        rows.Rows.Add(row);
                        if (rowIndex == 0)
                        {
                            row.FontWeight = FontWeights.SemiBold;
                            row.SetResourceReference(TextElement.BackgroundProperty, "Field");
                        }
                        else if (rowIndex % 2 == 0) row.SetResourceReference(TextElement.BackgroundProperty, "Hover");
                        for (int column = 0; column < values.Length; column++)
                        {
                            var content = new Paragraph { Margin = new Thickness(0), TextAlignment = alignments[column] };
                            if (!AddRuns(content, values[column], 15, ref budget)) return false;
                            var cell = new TableCell(content)
                            {
                                Padding = new Thickness(10, 6, 10, 6),
                                BorderThickness = new Thickness(column == 0 ? 1 : 0, rowIndex == 0 ? 1 : 0, 1, 1)
                            };
                            cell.SetResourceReference(TableCell.BorderBrushProperty, "Stroke");
                            row.Cells.Add(cell);
                        }
                        i += rowIndex++ == 0 ? 2 : 1;
                    }
                    i--;
                    continue;
                }
            }

            // Setext headings (Heading\n=== or Heading\n---)
            if (i + 1 < end && (SetextH1.IsMatch(lines[i + 1]) || SetextH2.IsMatch(lines[i + 1])) &&
                !Marker.IsMatch(line) && !trimmedStart.StartsWith('#'))
            {
                int setextLevel = SetextH1.IsMatch(lines[i + 1]) ? 1 : 2;
                var hp = CreateHeadingParagraph(blocks.FirstBlock == null, setextLevel);
                if (!AddRuns(hp, line.Trim(), hp.FontSize, ref budget)) return false;
                blocks.Add(hp);
                i++;
                continue;
            }

            // ATX headings (# .. ######)
            int level = line.Length - line.TrimStart('#').Length;
            if (level is >= 1 and <= 6 && line.Length > level && line[level] == ' ')
            {
                var hp = CreateHeadingParagraph(blocks.FirstBlock == null, level);
                string headingText = line[(level + 1)..].TrimEnd();
                // Strip optional closing ATX hashes preceded by whitespace.
                int hashTrim = headingText.TrimEnd('#').Length;
                if (hashTrim > 0 && hashTrim < headingText.Length && headingText[hashTrim - 1] == ' ')
                    headingText = headingText[..hashTrim].TrimEnd();
                if (!AddRuns(hp, headingText, hp.FontSize, ref budget)) return false;
                blocks.Add(hp);
                continue;
            }

            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 9) };
            blocks.Add(p);
            if (Marker.Match(line) is { Success: true } marker)
            {
                int indentDepth = Math.Min(8, marker.Groups["indent"].Length / 2);
                string bullet = marker.Groups["bullet"].Value;
                p.Margin = new Thickness(28 + indentDepth * 16, 0, 0, 4);
                p.TextIndent = -18;
                line = line[marker.Length..];
                bool done = line.StartsWith("[x] ", StringComparison.OrdinalIgnoreCase);
                if (done || line.StartsWith("[ ] ", StringComparison.Ordinal))
                {
                    p.Margin = new Thickness(p.Margin.Left + 8, 0, 0, 5);
                    p.TextIndent = -26;
                    var mark = new TaskMark(done, sourceLine: lineOffset + i) { Margin = new Thickness(0, 0, 10, 0) };
                    p.Inlines.Add(new InlineUIContainer(mark) { BaselineAlignment = BaselineAlignment.Center });
                    line = line[4..];
                }
                else
                {
                    string markerText = bullet.Length == 1
                        ? (indentDepth % 3) switch { 1 => "◦   ", 2 => "▪   ", _ => "•   " }
                        : bullet + " ";
                    p.Inlines.Add(new Run(markerText));
                }
            }
            if (!AddRuns(p, line, 16, ref budget)) return false;
        }
        return true;
    }

    private static Paragraph CreateHeadingParagraph(bool isFirst, int level)
    {
        double fontSize = level switch { 1 => 30, 2 => 23, 3 => 19.5, 4 => 17, 5 => 15.5, _ => 14.5 };
        var p = new Paragraph
        {
            FontSize = fontSize,
            LineHeight = fontSize * 1.3,
            Margin = new Thickness(0, isFirst ? 0 : 16, 0, 12),
            FontWeight = FontWeights.SemiBold
        };
        if (level <= 2)
        {
            p.Padding = new Thickness(0, 0, 0, 6);
            p.BorderThickness = new Thickness(0, 0, 0, 1);
            p.SetResourceReference(Block.BorderBrushProperty, "Stroke");
        }
        else if (level == 6)
        {
            p.SetResourceReference(TextElement.ForegroundProperty, "Muted");
        }
        return p;
    }

    private static Color ResolveTextColor() =>
        Application.Current?.TryFindResource("Text") is SolidColorBrush b ? b.Color : Colors.White;

    private static void AddTextWithEmojis(InlineCollection inlines, string text, double fontSize,
        FontWeight? weight = null, FontStyle? style = null, TextDecorationCollection? decorations = null,
        Brush? foreground = null, Brush? background = null, string? foregroundResource = null, bool expandShortcodes = true)
    {
        string expanded = expandShortcodes ? MarkdownEmoji.ExpandShortcodes(text) : text;
        Color fallback = foreground is SolidColorBrush sb ? sb.Color : ResolveTextColor();
        foreach (var (segment, isEmoji) in MarkdownEmoji.SplitSegments(expanded))
        {
            if (!isEmoji)
            {
                var run = new Run(segment);
                if (weight.HasValue) run.FontWeight = weight.Value;
                if (style.HasValue) run.FontStyle = style.Value;
                if (decorations != null) run.TextDecorations = decorations;
                if (foreground != null) run.Foreground = foreground;
                else if (foregroundResource != null) run.SetResourceReference(TextElement.ForegroundProperty, foregroundResource);
                if (background != null) run.Background = background;
                inlines.Add(run);
                continue;
            }
            var bitmap = ColorEmojiRenderer.Render(segment, fontSize, fallback);
            if (bitmap != null)
            {
                double emojiHeight = Math.Round(fontSize * 1.15);
                var image = new Image
                {
                    Source = bitmap,
                    Height = emojiHeight,
                    Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(.5, 0, .5, 0),
                    IsHitTestVisible = false,
                    Focusable = false
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                AutomationProperties.SetName(image, segment);
                inlines.Add(new InlineUIContainer(image) { BaselineAlignment = BaselineAlignment.Center });
            }
            else
            {
                inlines.Add(new Run(segment) { FontFamily = EmojiFont });
            }
        }
    }

    private static bool AddRuns(Paragraph p, string line, double fontSize, ref int budget) =>
        AddRuns(p.Inlines, line, fontSize, ref budget, null);

    // Documents stay inert. Only the announcement renderer supplies a link factory.
    internal static bool AddRuns(InlineCollection inlines, string line, double fontSize, ref int budget,
        Func<string, string, Hyperlink?>? makeLink)
    {
        int index = 0;
        foreach (Match match in Inline.Matches(line))
        {
            if (--budget < 0) return false;
            // Keep intraword underscores literal without lookarounds in the linear-time parser.
            int after = match.Index + match.Length;
            if (line[match.Index] == '_' &&
                ((match.Index > 0 && char.IsLetterOrDigit(line[match.Index - 1])) ||
                 (after < line.Length && char.IsLetterOrDigit(line[after])))) continue;
            if (match.Index > index)
                AddTextWithEmojis(inlines, line[index..match.Index], fontSize);

            if (match.Groups["escape"].Success)
            {
                inlines.Add(new Run(match.Value[1..]));
            }
            else if (match.Groups["imglink"].Success)
            {
                // Keep image references inert text (never fetch remote or local URIs automatically).
                var run = new Run(match.Groups["imgalt"].Value + " (" + match.Groups["imgtarget"].Value + ")");
                run.SetResourceReference(TextElement.ForegroundProperty, "Muted");
                inlines.Add(run);
            }
            else if (match.Groups["label"].Success)
            {
                string label = match.Groups["label"].Value, target = match.Groups["target"].Value;
                if (makeLink?.Invoke(label, target) is { } link) inlines.Add(link);
                else AddTextWithEmojis(inlines, label + " (" + target + ")", fontSize,
                    decorations: makeLink == null ? TextDecorations.Underline : null,
                    foregroundResource: makeLink == null ? "AccentOnSurface" : null);
            }
            else if (match.Groups["autolink"].Success)
            {
                string raw = match.Groups["autolink"].Value;
                string target = raw.TrimEnd('.', ',', ';', ':', '!', '?');
                if (makeLink?.Invoke(target, target) is { } link)
                {
                    inlines.Add(link);
                    if (raw.Length > target.Length) inlines.Add(new Run(raw[target.Length..]));
                }
                else
                {
                    var run = new Run(raw);
                    if (makeLink == null)
                    {
                        run.TextDecorations = TextDecorations.Underline;
                        run.SetResourceReference(TextElement.ForegroundProperty, "AccentOnSurface");
                    }
                    inlines.Add(run);
                }
            }
            else if (match.Groups["fnref"].Success)
            {
                var sup = new Run("[" + match.Groups["fnref"].Value + "]")
                {
                    FontSize = Math.Max(10, fontSize * .72),
                    BaselineAlignment = BaselineAlignment.Superscript,
                    FontWeight = FontWeights.SemiBold
                };
                sup.SetResourceReference(TextElement.ForegroundProperty, "AccentOnSurface");
                inlines.Add(sup);
            }
            else if (match.Groups["code2"].Success || match.Groups["code"].Success)
            {
                string codeText = match.Groups["code2"].Success ? match.Groups["code2"].Value : match.Groups["code"].Value;
                var run = new Run(" " + codeText + " ") { FontFamily = Mono, FontSize = Math.Max(12, fontSize * .9) };
                run.SetResourceReference(TextElement.BackgroundProperty, "Hover");
                inlines.Add(run);
            }
            else if (match.Groups["bolditalic"].Success || match.Groups["bolditalic2"].Success)
            {
                string inner = match.Groups["bolditalic"].Success ? match.Groups["bolditalic"].Value : match.Groups["bolditalic2"].Value;
                AddTextWithEmojis(inlines, inner, fontSize, weight: FontWeights.Bold, style: FontStyles.Italic);
            }
            else if (match.Groups["bold"].Success || match.Groups["bold2"].Success)
            {
                string inner = match.Groups["bold"].Success ? match.Groups["bold"].Value : match.Groups["bold2"].Value;
                AddTextWithEmojis(inlines, inner, fontSize, weight: FontWeights.Bold);
            }
            else if (match.Groups["strike"].Success || match.Groups["del"].Success)
            {
                string inner = match.Groups["strike"].Success ? match.Groups["strike"].Value : match.Groups["del"].Value;
                AddTextWithEmojis(inlines, inner, fontSize, decorations: TextDecorations.Strikethrough, foregroundResource: "Muted");
            }
            else if (match.Groups["mark"].Success || match.Groups["hmark"].Success)
            {
                string inner = match.Groups["mark"].Success ? match.Groups["mark"].Value : match.Groups["hmark"].Value;
                var markBg = new SolidColorBrush(Color.FromArgb(72, 235, 195, 52)); markBg.Freeze();
                AddTextWithEmojis(inlines, inner, fontSize, background: markBg);
            }
            else if (match.Groups["italic"].Success || match.Groups["italic2"].Success)
            {
                string inner = match.Groups["italic"].Success ? match.Groups["italic"].Value : match.Groups["italic2"].Value;
                AddTextWithEmojis(inlines, inner, fontSize, style: FontStyles.Italic);
            }
            else if (match.Groups["kbd"].Success)
            {
                var keyText = Ui.Text(match.Groups["kbd"].Value.Trim(), Math.Max(11, fontSize * .78), true);
                keyText.FontFamily = Mono;
                var keycap = new Border
                {
                    Child = keyText,
                    Padding = new Thickness(6, 1, 6, 1),
                    Margin = new Thickness(1, 0, 1, 0),
                    CornerRadius = new CornerRadius(5),
                    BorderThickness = new Thickness(1, 1, 1, 2),
                    IsHitTestVisible = false,
                    Focusable = false
                };
                keycap.SetResourceReference(Border.BackgroundProperty, "Field");
                keycap.SetResourceReference(Border.BorderBrushProperty, "Stroke");
                inlines.Add(new InlineUIContainer(keycap) { BaselineAlignment = BaselineAlignment.Center });
            }
            else if (match.Groups["sub"].Success)
            {
                AddTextWithEmojis(inlines, match.Groups["sub"].Value, Math.Max(10, fontSize * .75));
                if (inlines.LastInline is Run subRun)
                {
                    subRun.FontSize = Math.Max(10, fontSize * .75);
                    subRun.BaselineAlignment = BaselineAlignment.Subscript;
                }
            }
            else if (match.Groups["sup"].Success)
            {
                AddTextWithEmojis(inlines, match.Groups["sup"].Value, Math.Max(10, fontSize * .75));
                if (inlines.LastInline is Run supRun)
                {
                    supRun.FontSize = Math.Max(10, fontSize * .75);
                    supRun.BaselineAlignment = BaselineAlignment.Superscript;
                }
            }
            else if (match.Groups["br"].Success)
            {
                inlines.Add(new LineBreak());
            }
            index = match.Index + match.Length;
        }
        if (index < line.Length)
            AddTextWithEmojis(inlines, line[index..], fontSize);
        return true;
    }
}
