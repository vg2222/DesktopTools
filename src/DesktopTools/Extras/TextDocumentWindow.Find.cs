using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal sealed partial class TextDocumentWindow
{
    private readonly StackPanel findBar = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(14, 0, 14, 9) };
    private readonly DockPanel replaceRow = new() { Margin = new Thickness(34, 5, 0, 0) };
    private readonly TextBox search = SearchField("DocumentQuery", L.T("Find text"));
    private readonly TextBox replacement = SearchField("DocumentReplacement", L.T("Replace"));
    private readonly TextBlock result = Ui.Text("", 12, muted: true);
    private readonly List<int> matches = [];
    private readonly DispatcherTimer searchDelay = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private Button previous = null!, next = null!, replace = null!, replaceAll = null!, expand = null!;
    private bool matchCase, focusMatch;

    private static TextBox SearchField(string name, string title)
    {
        var field = new TextBox { Name = name, MinHeight = 32, Padding = new Thickness(10, 4, 10, 4) };
        AutomationProperties.SetName(field, title);
        Ui.Tip(field, title);
        return field;
    }

    private static Grid WithHint(TextBox field, string hint)
    {
        var host = new Grid();
        host.Children.Add(field);
        var watermark = Ui.Text(hint, 13, muted: true);
        watermark.IsHitTestVisible = false;
        watermark.Margin = new Thickness(11, 0, 6, 0);
        watermark.TextTrimming = TextTrimming.CharacterEllipsis;
        watermark.TextWrapping = TextWrapping.NoWrap;
        field.TextChanged += (_, _) => watermark.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        host.Children.Add(watermark);
        return host;
    }

    private FrameworkElement BuildFindBar()
    {
        var row = new DockPanel();
        findBar.Children.Add(row);
        findBar.Children.Add(replaceRow);
        expand = Tool("Chevron", L.T("Replace") + " (Ctrl+H)", () => SetReplace(!replaceRow.IsVisible));
        expand.Name = "ShowReplace";
        row.Children.Add(expand);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(actions);
        row.Children.Add(WithHint(search, L.T("Find text")));
        result.Name = "DocumentResult";
        result.TextWrapping = TextWrapping.NoWrap;
        result.TextTrimming = TextTrimming.CharacterEllipsis;
        result.Margin = new Thickness(10, 0, 6, 0);
        AutomationProperties.SetLiveSetting(result, AutomationLiveSetting.Polite);
        actions.Children.Add(result);
        var exact = StatusButton("Aa", L.T("Match case"), () => { });
        exact.Name = "MatchCase";
        exact.Click += (_, _) =>
        {
            matchCase = !matchCase;
            if (matchCase) exact.SetResourceReference(Control.BackgroundProperty, "Selected");
            else exact.Background = Brushes.Transparent;
            RebuildMatches(true);
        };
        actions.Children.Add(exact);
        previous = Tool("Chevron", L.T("Previous match") + " (Shift+F3)", () => FindNext(true));
        next = Tool("Chevron", L.T("Next match") + " (F3)", () => FindNext(false));
        next.Name = "NextMatch";
        previous.Name = "PreviousMatch";
        ((FrameworkElement)previous.Content).LayoutTransform = new RotateTransform(-90);
        ((FrameworkElement)next.Content).LayoutTransform = new RotateTransform(90);
        actions.Children.Add(previous);
        actions.Children.Add(next);
        actions.Children.Add(Tool("Close", L.T("Close") + " (Esc)", HideFind));
        replace = StatusButton(L.T("Replace"), L.T("Replace") + " (Enter)", () => ReplaceMatches(false));
        replaceAll = StatusButton(L.T("Replace all"), L.T("Replace all"), () => ReplaceMatches(true));
        replace.Name = "ReplaceMatch";
        replaceAll.Name = "ReplaceMatches";
        foreach (var action in new[] { replaceAll, replace })
        {
            action.MinHeight = action.Height = 32;
            action.Margin = new Thickness(6, 0, 0, 0);
            action.Padding = new Thickness(10, 0, 10, 0);
            action.SetResourceReference(Control.BackgroundProperty, "Card");
            action.SetResourceReference(Control.ForegroundProperty, "Text");
            DockPanel.SetDock(action, Dock.Right);
            replaceRow.Children.Add(action);
        }
        replaceRow.Children.Add(WithHint(replacement, L.T("Replace")));
        findBar.SizeChanged += (_, _) => result.MaxWidth = Math.Clamp(findBar.ActualWidth - 350, 78, 260);
        search.TextChanged += (_, _) => QueueFind(true);
        editor.TextChanged += (_, _) => QueueFind(false);
        searchDelay.Tick += (_, _) => RebuildMatches(focusMatch);
        Closed += (_, _) => searchDelay.Stop();
        search.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            FindNext(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
        };
        replacement.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            ReplaceMatches(false);
        };
        SetReplace(false);
        return findBar;
    }

    private void SetReplace(bool show)
    {
        replaceRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        ((FrameworkElement)expand.Content).LayoutTransform = new RotateTransform(show ? 90 : 0);
    }

    private void ShowFind(bool withReplace)
    {
        bool opening = !findBar.IsVisible;
        findBar.Visibility = Visibility.Visible;
        if (opening) Motion.Transition(findBar);
        SetReplace(withReplace);
        if (!surface.IsPreview && editor.SelectionLength is > 0 and <= 4096 && !editor.SelectedText.AsSpan().ContainsAny('\r', '\n'))
            search.Text = editor.SelectedText;
        RebuildMatches(true);
        var input = withReplace && search.Text.Length != 0 ? replacement : search;
        input.Focus();
        input.SelectAll();
    }

    private void HideFind()
    {
        searchDelay.Stop();
        findBar.Visibility = Visibility.Collapsed;
        matches.Clear();
        if (editor.IsVisible) editor.Focus();
    }

    private void QueueFind(bool select)
    {
        if (!findBar.IsVisible) return;
        searchDelay.Stop();
        focusMatch = select;
        searchDelay.Start();
    }

    private StringComparison Comparison => matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private void RebuildMatches(bool select)
    {
        searchDelay.Stop();
        matches.Clear();
        string query = search.Text, source = editor.Text;
        if (query.Length > 0)
        {
            int offset = 0;
            while (offset <= source.Length - query.Length)
            {
                int found = source.IndexOf(query, offset, Comparison);
                if (found < 0) break;
                matches.Add(found);
                offset = found + query.Length;
            }
        }
        previous.IsEnabled = next.IsEnabled = replace.IsEnabled = replaceAll.IsEnabled = matches.Count != 0;
        if (matches.Count == 0)
        {
            result.ToolTip = result.Text = query.Length == 0 ? "" : L.T("Text not found.");
            return;
        }
        int current = matches.BinarySearch(editor.SelectionStart);
        if (select) SelectMatch(current < 0 ? ~current % matches.Count : current);
        else ShowCount(current >= 0 && editor.SelectionLength == query.Length ? current + 1 : 0);
    }

    private void ShowCount(int index)
    {
        result.ToolTip = result.Text = $"{index} / {matches.Count}";
    }

    private void SelectMatch(int index)
    {
        if (surface.IsPreview) surface.ShowPreview(false);
        int start = matches[index];
        editor.Select(start, search.Text.Length);
        // Keep keyboard focus in the query. Only move the viewport when the match is off screen.
        int line = editor.GetLineIndexFromCharacterIndex(start);
        if (line >= 0 && (line < editor.GetFirstVisibleLineIndex() || line > editor.GetLastVisibleLineIndex()))
            editor.ScrollToLine(Math.Max(0, line - 2));
        if (editor.TextWrapping == TextWrapping.NoWrap)
        {
            var rect = editor.GetRectFromCharacterIndex(start);
            if (!rect.IsEmpty && (rect.Left < 0 || rect.Right > editor.ViewportWidth))
                editor.ScrollToHorizontalOffset(Math.Max(0, editor.HorizontalOffset + rect.Left - 24));
        }
        ShowCount(index + 1);
    }

    private void FindNext(bool backwards)
    {
        if (!findBar.IsVisible || search.Text.Length == 0) { ShowFind(false); return; }
        if (searchDelay.IsEnabled) RebuildMatches(false);
        if (matches.Count == 0) return;
        int offset = editor.SelectionStart + (backwards ? 0 : editor.SelectionLength);
        int index = matches.BinarySearch(offset);
        if (index < 0) index = ~index;
        if (backwards) index--;
        SelectMatch((index + matches.Count) % matches.Count);
    }

    private void ReplaceMatches(bool all)
    {
        if (searchDelay.IsEnabled) RebuildMatches(false);
        if (matches.Count == 0) return;
        if (!all && (matches.BinarySearch(editor.SelectionStart) < 0 || editor.SelectionLength != search.Text.Length))
        {
            FindNext(false);
            return;
        }
        string insert = replacement.Text;
        // Bound expansion before allocating a potentially huge Replace All result.
        long size = editor.Text.Length + (long)(insert.Length - search.Text.Length) * (all ? matches.Count : 1);
        if (size > LocalTextFile.MaxBytes * 2)
        {
            result.ToolTip = result.Text = L.T("Replacement is too large.");
            return;
        }
        using (editor.DeclareChangeBlock())
        {
            if (all)
            {
                insert = editor.Text.Replace(search.Text, insert, Comparison);
                editor.SelectAll();
            }
            int start = editor.SelectionStart;
            editor.SelectedText = insert;
            editor.Select(all ? 0 : start + insert.Length, 0);
        }
        RebuildMatches(!all);
    }
}
