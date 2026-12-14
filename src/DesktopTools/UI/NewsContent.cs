using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using DesktopTools.Extras;
using DesktopTools.Updates;

namespace DesktopTools.UI;

/// <summary>Render the same limited, local Markdown on every announcement surface.</summary>
internal static class NewsContent
{
    internal static void Format(TextBlock text, Action<Uri> open)
    {
        string source = text.Text;
        Hyperlink? MakeLink(string caption, string target)
        {
            if (AnnouncementFeed.RepositoryLink(target) is not { } link) return null;
            var anchor = new Hyperlink(new Run(caption)) { ToolTip = link.AbsoluteUri };
            anchor.SetResourceReference(TextElement.ForegroundProperty, "AccentOnSurface");
            anchor.Click += (_, e) => { e.Handled = true; open(link); };
            return anchor;
        }

        text.Inlines.Clear();
        int budget = 256;
        bool first = true;
        foreach (string line in source.Split('\n'))
        {
            if (!first) text.Inlines.Add(new LineBreak());
            first = false;
            string content = line;
            int hashes = line.TakeWhile(c => c == '#').Count();
            bool heading = hashes is >= 1 and <= 6 && line.Length > hashes && line[hashes] == ' ';
            var span = new Span();
            if (heading)
            {
                content = line[(hashes + 1)..];
                span.FontWeight = FontWeights.Bold;
                span.SetResourceReference(TextElement.ForegroundProperty, "Text");
            }
            else if (line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("+ ")) content = "•  " + line[2..];
            else if (line.StartsWith("> ")) { content = "│  " + line[2..]; span.FontStyle = FontStyles.Italic; }
            if (!MarkdownSurface.AddRuns(span.Inlines, content, text.FontSize, ref budget, MakeLink))
            {
                text.Text = source;
                return;
            }
            text.Inlines.Add(span);
        }
    }

    internal static void AddButtons(Panel panel, Announcement item, Action<Uri> open, bool compact = false)
    {
        int insertAt = panel.Children.Count;
        if (insertAt > 0 && panel.Children[insertAt - 1] is Button { Name: "NotificationDismiss" }) insertAt--;
        foreach (var action in item.Buttons)
        {
            var button = Ui.Button(action.LocalLabel, () => open(action.Url));
            Ui.SetGlyph(button, null);
            button.Tag = "news-link";
            button.MaxWidth = compact ? 270 : 300;
            button.Content = new TextBlock { Text = action.LocalLabel, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            Ui.Tip(button, action.Url.AbsoluteUri);
            panel.Children.Insert(insertAt++, button);
        }

        // Use trailing space so every wrapped line starts at the text edge.
        // Keep the gap above the group independent of the gap between rows.
        panel.Margin = new Thickness(0, compact ? 2 : 6, 0, 0);
        foreach (Button button in panel.Children)
        {
            button.FontSize = compact ? 12 : 13;
            button.MinHeight = compact ? 30 : 34;
            button.Padding = new Thickness(compact ? 12 : 14, 5, compact ? 12 : 14, 5);
            button.Margin = new Thickness(0, 8, 8, 0);
            DesignTokens.SetButtonRadius(button, new CornerRadius(compact ? 15 : 17));
        }
    }

    internal static Action<TextBlock?, TextBlock, Panel> Presenter(Announcement item, Action<Uri> open) =>
        (title, message, actions) =>
        {
            if (title != null) Format(title, open);
            Format(message, open);
            AddButtons(actions, item, open);
        };
}
