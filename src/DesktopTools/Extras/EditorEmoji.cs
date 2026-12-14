using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DesktopTools.Native;

namespace DesktopTools.Extras;

// Keep WPF in charge of selection, caret positions, IME and undo. Paint only the
// visible, unselected emoji cells, using the text view's own character bounds.
internal sealed class EditorEmoji : Adorner
{
    private readonly TextBox editor;

    private EditorEmoji(TextBox editor) : base(editor)
    {
        this.editor = editor;
        IsHitTestVisible = Focusable = false;
    }

    internal static void Attach(TextBox editor)
    {
        var overlay = new EditorEmoji(editor);
        AdornerLayer? layer = null;
        editor.Loaded += (_, _) =>
        {
            layer = AdornerLayer.GetAdornerLayer(editor);
            layer?.Add(overlay);
        };
        editor.Unloaded += (_, _) => { layer?.Remove(overlay); layer = null; };
        editor.TextChanged += (_, _) => overlay.InvalidateVisual();
        editor.SelectionChanged += (_, _) => overlay.InvalidateVisual();
        editor.IsVisibleChanged += (_, _) => overlay.InvalidateVisual();
        editor.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => overlay.InvalidateVisual()));
    }

    private Brush? Paper()
    {
        for (DependencyObject? node = editor; node != null; node = VisualTreeHelper.GetParent(node))
        {
            Brush? brush = node switch { Border b => b.Background, Panel p => p.Background, Control c => c.Background, _ => null };
            if (brush is SolidColorBrush { Color.A: 255, Opacity: 1 }) return brush;
        }
        return null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!editor.IsVisible || !editor.IsArrangeValid || editor.Text.Length == 0 || SystemParameters.HighContrast ||
            editor.Template.FindName("PART_ContentHost", editor) is not ScrollViewer scroll) return;
        var origin = scroll.TranslatePoint(new Point(), editor);
        var viewport = new Rect(origin, new Size(scroll.ViewportWidth, scroll.ViewportHeight));
        int from = editor.GetCharacterIndexFromPoint(viewport.TopLeft, true);
        int last = editor.GetCharacterIndexFromPoint(viewport.BottomRight, true);
        if (from < 0 || last < from || Paper() is not { } paper) return;
        string text = editor.Text;
        int end = Math.Min(text.Length, last + 1);
        dc.PushClip(new RectangleGeometry(viewport));
        for (int i = from; i < end;)
        {
            if (text[i] < 0x2000 && (i + 1 == text.Length || text[i + 1] is not ('\uFE0F' or '\u20E3'))) { i++; continue; }
            int start = i;
            i += StringInfo.GetNextTextElementLength(text.AsSpan(i));
            if (i - start > 64 || (editor.SelectionLength > 0 && start < editor.SelectionStart + editor.SelectionLength && i > editor.SelectionStart)) continue;
            string glyph = text[start..i];
            if (!MarkdownEmoji.IsEmojiGrapheme(glyph)) continue;
            var left = editor.GetRectFromCharacterIndex(start);
            var right = editor.GetRectFromCharacterIndex(i - 1, true);
            if (left.IsEmpty || right.IsEmpty || Math.Abs(left.Y - right.Y) > 1 || right.X <= left.X) continue;
            var cell = new Rect(left.X, left.Y, right.X - left.X, left.Height);
            if (!viewport.IntersectsWith(cell)) continue;
            var image = ColorEmojiRenderer.Render(glyph, editor.FontSize, (editor.Foreground as SolidColorBrush)?.Color ?? Colors.Black);
            if (image == null) continue;
            double scale = Math.Min(cell.Width / image.PixelWidth, cell.Height / image.PixelHeight);
            double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
            dc.DrawRectangle(paper, null, cell);
            dc.DrawImage(image, new Rect(cell.X + (cell.Width - w) / 2, cell.Y + (cell.Height - h) / 2, w, h));
        }
        dc.Pop();
    }
}
