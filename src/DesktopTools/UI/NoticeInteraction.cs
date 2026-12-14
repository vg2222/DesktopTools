using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DesktopTools.UI;

internal static class NoticeInteraction
{
    internal static void Attach(Border card, Action dismiss, Action click)
    {
        Point? start = null;
        bool dragged = false;
        void Reset()
        {
            start = null;
            if (card.Child is UIElement body && dragged)
            {
                body.RenderTransform = Transform.Identity;
                body.Opacity = 1;
            }
        }
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            for (var item = e.OriginalSource as DependencyObject; item != null && item != card;
                item = item is Visual ? VisualTreeHelper.GetParent(item) : LogicalTreeHelper.GetParent(item))
                if (item is ButtonBase or ScrollBar or Thumb or System.Windows.Documents.Hyperlink) return;
            dragged = false;
            if (card.CaptureMouse()) start = e.GetPosition(card);
        };
        card.LostMouseCapture += (_, _) => Reset();
        card.PreviewMouseMove += (_, e) =>
        {
            if (start is not Point origin || card.Child is not UIElement body) return;
            double dx = e.GetPosition(card).X - origin.X;
            if (Math.Abs(dx) < 6 && !dragged) return;
            dragged = true;
            if (Motion.Enabled && Motion.AllowTransform) body.RenderTransform = new TranslateTransform(dx * .35, 0);
            body.Opacity = Math.Max(.28, 1 - Math.Abs(dx) / Math.Max(1, card.ActualWidth));
        };
        card.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (start is not Point origin) return;
            var delta = e.GetPosition(card) - origin;
            card.ReleaseMouseCapture();
            e.Handled = true;
            if (Math.Abs(delta.X) >= Math.Min(72, card.ActualWidth * .28) && Math.Abs(delta.X) > Math.Abs(delta.Y)) dismiss();
            else if (!dragged && delta.Length < 6) click();
        };
    }
}
