using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.UI;

namespace DesktopTools.Extras;

// Take wheel input above the TextBox and FlowDocument templates. In particular,
// a wheel event over a Run or the line-number gutter need not start in a ScrollViewer.
internal sealed class DocumentScroll(TextBox editor, FlowDocumentScrollViewer preview)
{
    private ScrollViewer? active;
    private bool horizontal;
    private double position, destination, speed;
    private long lastFrame;

    internal static void Attach(Grid body, TextBox editor, FlowDocumentScrollViewer preview)
    {
        EditorEmoji.Attach(editor);
        preview.Loaded += (_, _) =>
        {
            if (Viewer(preview) is { } host) host.FocusVisualStyle = null;
        };
        var scroll = new DocumentScroll(editor, preview);
        body.Background = Brushes.Transparent;
        body.PreviewMouseWheel += scroll.Wheel;
        body.PreviewMouseDown += (_, _) => scroll.Stop();
        body.PreviewKeyDown += (_, _) => scroll.Stop();
        body.Unloaded += (_, _) => scroll.Stop();
        preview.IsVisibleChanged += (_, _) => scroll.Stop();
        editor.TextChanged += (_, _) => scroll.Stop();
        editor.SelectionChanged += (_, _) => scroll.Stop();
        body.SizeChanged += (_, _) => scroll.Stop();
    }

    private static ScrollViewer? Viewer(DependencyObject root)
    {
        if (root is ScrollViewer viewer) return viewer;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Viewer(VisualTreeHelper.GetChild(root, i)) is { } child) return child;
        return null;
    }

    private static bool IsDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        for (var current = node; current != null;
             current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
            if (ReferenceEquals(current, ancestor)) return true;
        return false;
    }

    private ScrollViewer? ResolveViewer(DependencyObject? source)
    {
        if (preview.IsVisible && editor.IsVisible)
        {
            if (IsDescendantOf(source, preview)) return Viewer(preview);
            if (IsDescendantOf(source, editor)) return Viewer(editor);
        }
        return Viewer(preview.IsVisible ? preview : editor);
    }

    private static double SpringRate => Motion.Style switch
    {
        "Crisp" => 32,
        "Spring" => 21,
        "Gentle" => 18,
        "Minimal" => 34,
        _ => 24
    };

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0 || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        bool horiz = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        var targetView = ResolveViewer(e.OriginalSource as DependencyObject);
        if (targetView == null) return;
        double maxScroll = horiz ? targetView.ScrollableWidth : targetView.ScrollableHeight;
        if (maxScroll <= 0) return;
        e.Handled = true;
        int lines = SystemParameters.WheelScrollLines;
        if (lines == 0) { Stop(); return; }
        if (!ReferenceEquals(active, targetView) || horizontal != horiz) Stop();
        double viewport = horiz ? targetView.ViewportWidth : targetView.ViewportHeight;
        double step = lines < 0 ? viewport : Math.Min(viewport * .85, 68d * lines);
        double currentOffset = horiz ? targetView.HorizontalOffset : targetView.VerticalOffset;
        // Carry momentum across packets, but discard all pending travel on reversal.
        if (active == null || (destination - position) * e.Delta > 0)
        {
            position = destination = currentOffset;
            speed = 0;
        }
        destination = Math.Clamp(destination - e.Delta / 120d * step, 0, maxScroll);
        if (!Motion.Enabled || Math.Abs(destination - position) < .25)
        {
            Stop();
            if (horiz) targetView.ScrollToHorizontalOffset(destination);
            else targetView.ScrollToVerticalOffset(destination);
            return;
        }
        if (active != null) return;
        active = targetView;
        horizontal = horiz;
        lastFrame = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += Render;
    }

    private void Render(object? sender, EventArgs e)
    {
        if (active is not { IsVisible: true } view) { Stop(); return; }
        long now = Stopwatch.GetTimestamp();
        // Clamp frame delta so a single GC or layout hitch never teleports the document.
        double dt = Math.Clamp(Stopwatch.GetElapsedTime(lastFrame, now).TotalSeconds, 1d / 240d, 1d / 24d);
        lastFrame = now;
        double limit = horizontal ? view.ScrollableWidth : view.ScrollableHeight;
        destination = Math.Clamp(destination, 0, limit);
        // Exact critically damped integration is independent of the display refresh
        // rate. No per-packet animation clocks or queues of intermediate offsets.
        double rate = SpringRate;
        double gap = position - destination;
        double decay = Math.Exp(-rate * dt);
        double drift = (speed + rate * gap) * dt;
        position = destination + (gap + drift) * decay;
        speed = (speed - rate * drift) * decay;
        if (!Motion.Enabled || Math.Abs(position - destination) < .35 || (position - destination) * gap <= 0)
        {
            position = destination;
            Stop();
        }
        if (horizontal) view.ScrollToHorizontalOffset(position);
        else view.ScrollToVerticalOffset(position);
    }

    private void Stop()
    {
        if (active == null) return;
        CompositionTarget.Rendering -= Render;
        active = null;
        speed = 0;
    }
}
