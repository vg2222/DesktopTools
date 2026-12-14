using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesktopTools.Localization;

namespace DesktopTools.Extras;

/// <summary>Logical line positions stay independent of the wrapping chosen by the WPF text view.</summary>
internal sealed class DocumentLineNumbers : Control
{
    private readonly TextBox editor;
    private readonly List<int> starts = [0];
    private int current;
    // Keep only nearby labels. Scrolling moves the same lines through many frames.
    private readonly Dictionary<int, FormattedText> labels = new();
    private (FontFamily Font, double Size, double Dpi, Brush Ink, Brush Active, string Culture) labelStyle;

    internal DocumentLineNumbers(TextBox editor)
    {
        this.editor = editor;
        IsHitTestVisible = Focusable = false;
        ClipToBounds = true;
        SetResourceReference(FontFamilyProperty, "MonoFont");
        SetResourceReference(ForegroundProperty, "Muted");
        SetResourceReference(BorderBrushProperty, "Divider");
        editor.TextChanged += (_, _) =>
        {
            starts.Clear();
            starts.Add(0);
            var text = editor.Text.AsSpan();
            int start = 0;
            while (start < text.Length)
            {
                int distance = text[start..].IndexOf('\n');
                if (distance < 0) break;
                start += distance + 1;
                starts.Add(start);
            }
            Refresh();
        };
        editor.SelectionChanged += (_, _) =>
        {
            int line = IndexAt(editor.CaretIndex);
            if (current == line) return;
            labels.Remove(current);
            current = line;
            labels.Remove(current);
            InvalidateVisual();
        };
        editor.SizeChanged += (_, _) => InvalidateVisual();
        editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => InvalidateVisual()));
    }

    private int IndexAt(int offset)
    {
        int result = starts.BinarySearch(offset);
        return result >= 0 ? result : ~result - 1;
    }

    internal (int Line, int Column) Position(int offset)
    {
        int line = IndexAt(offset);
        return (line + 1, offset - starts[line] + 1);
    }

    internal void Refresh()
    {
        labels.Remove(current);
        current = IndexAt(editor.CaretIndex);
        labels.Remove(current);
        FontSize = Math.Max(10, editor.FontSize * .8);
        Width = 24 + Math.Max(2, starts.Count.ToString(L.Culture).Length) * FontSize * .64;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!editor.IsVisible || !editor.IsArrangeValid || ActualHeight <= 0) return;
        // The viewport can include blank rows below the final line, especially after a resize.
        // Hit-test its corners directly so a stale visual line index never reaches the text view.
        int from = editor.GetCharacterIndexFromPoint(new Point(0, 0), true);
        int to = editor.GetCharacterIndexFromPoint(new Point(editor.ActualWidth, editor.ActualHeight), true);
        if (from < 0 || to < from) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var style = (FontFamily, FontSize, dpi, Foreground, editor.Foreground, L.Culture.Name);
        if (style != labelStyle || labels.Count > 256)
        {
            labelStyle = style;
            labels.Clear();
        }
        Typeface? face = null;
        dc.DrawRectangle(BorderBrush, null, new Rect(ActualWidth - 1, 0, 1, ActualHeight));
        for (int line = IndexAt(from); line < starts.Count && starts[line] <= to; line++)
        {
            var bounds = editor.GetRectFromCharacterIndex(starts[line]);
            if (bounds.IsEmpty) continue;
            if (!labels.TryGetValue(line, out var number))
            {
                face ??= new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                labels[line] = number = new FormattedText((line + 1).ToString(L.Culture), L.Culture,
                    FlowDirection.LeftToRight, face, FontSize, current == line ? editor.Foreground : Foreground, dpi);
            }
            dc.DrawText(number, new Point(ActualWidth - number.Width - 10, bounds.Top + (bounds.Height - number.Height) / 2));
        }
    }
}
