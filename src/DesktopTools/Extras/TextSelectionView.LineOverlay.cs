using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.UI;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopTools.Extras;

/// <summary>Copy targets in original image pixels, scaled as a unit with the picture by the host.</summary>
internal static class TextImageOverlay
{
    internal static Canvas Create(OcrLayout layout, string text, Action<string> copy)
    {
        var canvas = new Canvas { Width = layout.PixelWidth, Height = layout.PixelHeight, ClipToBounds = true };
        var frame = new Rect(0, 0, canvas.Width, canvas.Height);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var boxes = layout.Words.GroupBy(word => word.LineIndex).OrderBy(group => group.Key)
            .Select(group => Rect.Intersect(frame, group.Select(word => word.Bounds).Aggregate(Rect.Union))).ToArray();
        var occupied = new List<Rect>();
        for (int i = 0; i < Math.Min(boxes.Length, lines.Length); i++)
        {
            var box = boxes[i];
            var line = lines[i];
            if (box.Width <= 0 || box.Height <= 0 || string.IsNullOrWhiteSpace(line)) continue;
            var label = Ui.Text(line, Math.Clamp(box.Height * .8, 10, 70), true);
            label.TextWrapping = TextWrapping.NoWrap;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            // Keep the text anchored at the source. A long label at the right edge
            // can borrow clear space to its left, but never another column's text.
            double left = frame.Left, right = frame.Right;
            foreach (var other in boxes)
            {
                if (other.Top >= box.Bottom || other.Bottom <= box.Top) continue;
                if (other.Left >= box.Right) right = Math.Min(right, other.Left);
                if (other.Right <= box.Left) left = Math.Max(left, other.Right);
            }
            double width = Math.Min(right - left, Math.Max(box.Width, label.DesiredSize.Width + 6));
            var bounds = Fit(new Rect(Math.Min(box.Left, right - width), box.Top, width, box.Height), frame, occupied);
            if (bounds.IsEmpty) continue;
            occupied.Add(bounds);
            // Detectors can inset a box into the first or last glyph. Cover those
            // edges behind the copy target, without changing any source pixels.
            var cover = Rect.Union(box, bounds);
            cover.Inflate(Math.Clamp(box.Height * .32, 2, 14), Math.Clamp(box.Height * .14, 1, 6));
            cover.Intersect(new Rect(left, 0, right - left, frame.Height));
            var backing = new Border
            {
                Width = cover.Width, Height = cover.Height, IsHitTestVisible = false,
                CornerRadius = new CornerRadius(Math.Min(cover.Height * .12, 5))
            };
            backing.SetResourceReference(Border.BackgroundProperty, "Surface");
            Canvas.SetLeft(backing, cover.X);
            Canvas.SetTop(backing, cover.Y);
            Panel.SetZIndex(backing, -1);
            canvas.Children.Add(backing);
            var button = new Button
            {
                Content = new Viewbox { Child = label, Stretch = Stretch.Uniform },
                Width = bounds.Width, Height = bounds.Height, MinHeight = 0, MinWidth = 0,
                Padding = new Thickness(Math.Min(2, bounds.Width / 8), 0, Math.Min(2, bounds.Width / 8), 0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
                UseLayoutRounding = false, SnapsToDevicePixels = false,
                ToolTip = L.T("Copy text") + ": " + line
            };
            DesignTokens.SetButtonRadius(button, new CornerRadius(Math.Clamp(bounds.Height * .14, 1, 6)));
            button.SetResourceReference(Control.BackgroundProperty, "Surface");
            AutomationProperties.SetName(button, (string)button.ToolTip);
            button.Click += (_, _) => copy(line);
            Canvas.SetLeft(button, bounds.X); Canvas.SetTop(button, bounds.Y);
            canvas.Children.Add(button);
        }
        return canvas;
    }

    // OCR boxes can overlap by a few pixels. Try the nearest clear slot on either
    // side of that collision. A genuinely unusable box affects only its own line.
    private static Rect Fit(Rect box, Rect frame, List<Rect> occupied)
    {
        var below = box;
        var above = box;
        foreach (var other in occupied)
        {
            if (other.Right <= box.Left || other.Left >= box.Right) continue;
            if (other.Top < below.Bottom && other.Bottom > below.Top) below.Y = other.Bottom;
            if (other.Top < above.Bottom && other.Bottom > above.Top) above.Y = other.Top - box.Height;
        }
        bool Clear(Rect candidate) => frame.Contains(candidate) && !occupied.Any(other =>
            other.Left < candidate.Right && other.Right > candidate.Left && other.Top < candidate.Bottom && other.Bottom > candidate.Top);
        if (Clear(below) && (!Clear(above) || below.Top - box.Top <= box.Top - above.Top)) return below;
        return Clear(above) ? above : Rect.Empty;
    }
}
