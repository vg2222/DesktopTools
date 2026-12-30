using System.Windows;
using System.Windows.Media;
using Frame = DesktopTools.Native.SnowWindowSurvey.Frame;

namespace DesktopTools.Extras;

// Frame order is front to back. Use a union of occluders so overlapping
// windows cannot accidentally punch a visible hole through one another.
internal static class SnowOcclusion
{
    // Only the four corner squares differ from a rectangular occluder.
    private static double Corner(Frame frame, Rect area)
    {
        var b = frame.Bounds;
        double r = Math.Min(frame.Corner, Math.Min(b.Width, b.Height) * .5);
        return r > 0 && (area.Left < b.Left + r || area.Right > b.Right - r) &&
            (area.Top < b.Top + r || area.Bottom > b.Bottom - r) ? r : 0;
    }

    // A window moving above the taskbar or beside a resting figure must not
    // invalidate that visual on a full-screen layered window.
    internal static bool Changed(IReadOnlyList<Frame> before, IReadOnlyList<Frame> after, nint support, Rect area)
    {
        if (ReferenceEquals(before, after)) return false;
        int a = 0, b = 0;
        while (true)
        {
            var first = Next(before, ref a);
            var second = Next(after, ref b);
            if (first != second) return true;
            if (first.Bounds.IsEmpty) return false;
        }

        (Rect Bounds, double Radius) Next(IReadOnlyList<Frame> stack, ref int index)
        {
            while (index < stack.Count)
            {
                var frame = stack[index++];
                if (frame.Handle == support) break;
                var intersection = Rect.Intersect(frame.Bounds, area);
                if (!intersection.IsEmpty && intersection.Width > 0 && intersection.Height > 0)
                {
                    double radius = Corner(frame, area);
                    return (radius > 0 ? frame.Bounds : intersection, radius);
                }
            }
            return (Rect.Empty, 0);
        }
    }

    internal static Geometry? Clip(IReadOnlyList<Frame> windows, nint support, Point origin, Rect local)
    {
        Rect exposed = local;
        GeometryGroup? blocked = null;
        for (int i = 0; i < windows.Count; i++)
        {
            var frame = windows[i];
            if (frame.Handle == support) break;
            Rect box = frame.Bounds;
            box.Offset(-origin.X, -origin.Y);
            if (box.Left >= exposed.Right || box.Right <= exposed.Left || box.Bottom <= exposed.Top || box.Top >= exposed.Bottom) continue;
            double radius = Corner(frame, Rect.Offset(exposed, (Vector)origin));
            if (radius > 0)
            {
                // Rounding the intersection creates false corners on the ball.
                // Subtract the actual window silhouette in local coordinates.
                blocked ??= new GeometryGroup { FillRule = FillRule.Nonzero };
                blocked.Children.Add(new RectangleGeometry(box, radius, radius));
                continue;
            }
            if (box.Contains(exposed)) return Geometry.Empty;
            box.Intersect(exposed);
            if (box.Width <= 0 || box.Height <= 0) continue;
            // Dragging a single edge past a ball is a rectangle trim. Avoid a
            // path boolean operation on every frame of this common case.
            if (box.Left <= exposed.Left && box.Right >= exposed.Right)
            {
                if (box.Top <= exposed.Top) { exposed = new Rect(box.BottomLeft, exposed.BottomRight); continue; }
                if (box.Bottom >= exposed.Bottom) { exposed = new Rect(exposed.TopLeft, box.TopRight); continue; }
            }
            if (box.Top <= exposed.Top && box.Bottom >= exposed.Bottom)
            {
                if (box.Left <= exposed.Left) { exposed = new Rect(box.TopRight, exposed.BottomRight); continue; }
                if (box.Right >= exposed.Right) { exposed = new Rect(exposed.TopLeft, box.BottomLeft); continue; }
            }
            blocked ??= new GeometryGroup { FillRule = FillRule.Nonzero };
            blocked.Children.Add(new RectangleGeometry(box));
        }
        if (blocked == null && exposed == local) return null;
        Geometry visible = new RectangleGeometry(exposed);
        if (blocked != null) visible = new CombinedGeometry(GeometryCombineMode.Exclude, visible, blocked);
        visible.Freeze();
        return visible;
    }
}
