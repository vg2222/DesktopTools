using System.Windows;
using System.Windows.Media;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;

namespace DesktopTools.Extras;

// Samples are local to the complete window, never to its visible fragments.
// Moving the frame can reuse the same drawing and simply translate it.
internal sealed class SnowBank
{
    private const int MaxSamples = 2049;
    private static readonly Brush ice = FrozenIce();
    private readonly double seed;
    private readonly bool isFloor;
    private double[] depth = [], capacity = [];
    private double width, corner, step, loose, unpaintedLoss;
    private bool dirty = true, painted;
    internal readonly DrawingVisual Visual = new();
    internal Point Origin { get; private set; }
    internal event Action? PositionChanged;
    internal int DrawingVersion { get; private set; }
    internal bool Painted => painted;
    internal double Width => width;
    internal long LastSeen { get; set; }
    internal bool Visible { get; set; }

    internal SnowBank(nint handle, double width, double corner, double initial = 1.8)
    {
        seed = handle.ToInt64() % 101;
        isFloor = handle == 0;
        Fit(width, corner, initial);
    }

    private void Fit(double span, double radius, double initial)
    {
        if (width == span && corner == radius) return;
        width = span;
        corner = radius;
        int count = (int)Math.Clamp(Math.Ceiling(width / 6) + 1, 2, MaxSamples);
        step = width / (count - 1);
        int old = depth.Length;
        Array.Resize(ref depth, count);
        Array.Resize(ref capacity, count);
        for (int i = 0; i < count; i++)
        {
            double x = i * step;
            double drift = .84 + .12 * Math.Sin(x / 32 + seed) + .075 * Math.Sin(x / 13 + seed * .3)
                + .045 * Math.Sin(x / 4.5 + seed);
            capacity[i] = (radius == 0 ? 18 : 13) * drift;
            if (i >= old) depth[i] = initial * drift;
        }
        dirty = true;
    }

    internal void Place(List<Edge> edges, int start, int end)
    {
        var frame = edges[start].Window;
        var box = frame.Bounds;
        Fit(box.Width, frame.Corner, 1.8);
        if (Origin != box.TopLeft)
        {
            Origin = box.TopLeft;
            if (painted) Visual.Offset = (Vector)Origin;
            PositionChanged?.Invoke();
        }
        if (end == start + 1 && edges[start].Left == box.Left && edges[start].Right == box.Right)
        {
            if (Visual.Clip != null) Visual.Clip = null;
        }
        else
        {
            if (Visual.Clip is GeometryGroup current && current.Children.Count == end - start)
            {
                int i = start;
                while (i < end && current.Children[i - start] is RectangleGeometry part &&
                    part.Rect.X == edges[i].Left - box.Left && part.Rect.Width == edges[i].Right - edges[i].Left) i++;
                if (i == end) return;
            }
            var visible = new GeometryGroup();
            for (int i = start; i < end; i++)
                visible.Children.Add(new RectangleGeometry(new Rect(edges[i].Left - box.Left, -32,
                    edges[i].Right - edges[i].Left, 80)));
            visible.Freeze();
            Visual.Clip = visible;
        }
    }

    internal double DepthAt(double x) => depth[Math.Clamp((int)Math.Round(x / step), 0, depth.Length - 1)];

    internal void Grow(double left, double right, double amount)
    {
        int first = Math.Max(0, (int)Math.Ceiling(left / step));
        int last = Math.Min(depth.Length - 1, (int)Math.Floor(right / step));
        for (int i = first; i <= last; i++)
        {
            double old = depth[i];
            if (old == capacity[i]) continue;
            // A mound pushed up by the pointer slowly settles back down.
            depth[i] = old < capacity[i] ? Math.Min(capacity[i], old + amount * capacity[i] / 12)
                : Math.Max(capacity[i], old - amount * .45);
            dirty |= Math.Abs(old - depth[i]) > .0001;
        }
    }

    internal void Shed(Edge exposed, Vector displacement, double dt, SnowPowder powder)
    {
        double travel = displacement.Length;
        if (travel < .01 || dt <= 0) return;
        double speed = travel / dt;
        double shake = Math.Clamp((speed - 180) / 760, 0, 1);
        double loss = 1 - Math.Exp(-travel * (.00062 + .015 * shake * shake));
        int first = Math.Max(0, (int)Math.Ceiling((exposed.Left - Origin.X) / step));
        int last = Math.Min(depth.Length - 1, (int)Math.Floor((exposed.Right - Origin.X) / step));
        int count = last - first + 1;
        if (count <= 0) return;
        double removed = 0;
        for (int i = first; i <= last; i++)
        {
            double spill = depth[i] * loss * (.86 + .14 * Math.Sin(i * .49 + seed));
            depth[i] -= spill;
            removed += spill;
        }
        // A slow move usually only translates the retained visual. Coalesce
        // subpixel changes until the lost depth would be visible.
        unpaintedLoss += removed / count;
        dirty |= unpaintedLoss >= .08;
        loose += removed;
        int pieces = Math.Min(64, (int)(loose / 2.4));
        if (pieces == 0) return;
        loose %= 2.4;
        for (int i = 0; i < pieces; i++)
        {
            double x = exposed.Left + (exposed.Right - exposed.Left) * (i + Random.Shared.NextDouble()) / pieces;
            var at = new Point(x, Origin.Y - DepthAt(x - Origin.X) * .6) - displacement * Random.Shared.NextDouble();
            powder.Emit(exposed.Handle, at, Math.Clamp(displacement.X / dt * .12, -155, 155), shake);
        }
    }

    // Sweep the entire segment between pointer samples. A quick flick must not
    // skip a thin ridge just because neither endpoint lies inside it.
    internal void Sweep(Edge edge, Point from, Point to, SnowPowder powder)
    {
        Vector drag = to - from;
        double distance = drag.Length;
        if (distance < .5 || distance > 320 || Math.Min(from.Y, to.Y) > edge.Top + 6 ||
            Math.Max(from.Y, to.Y) < edge.Top - 25) return;
        const double radius = 13;
        double left = Math.Max(edge.Left, Math.Min(from.X, to.X) - radius) - Origin.X;
        double right = Math.Min(edge.Right, Math.Max(from.X, to.X) + radius) - Origin.X;
        double removed = 0, center = 0;
        for (int i = Math.Max(0, (int)Math.Ceiling(left / step)); i < depth.Length && i * step <= right; i++)
        {
            double x = i * step;
            var point = new Point(Origin.X + x, Origin.Y - depth[i] * .5);
            double t = Math.Clamp(Vector.Multiply(point - from, drag) / drag.LengthSquared, 0, 1);
            Vector gap = point - (from + drag * t);
            double weight = 1 - gap.X * gap.X / (radius * radius) - Math.Pow(gap.Y / (depth[i] * .5 + 4), 2);
            if (weight <= 0) continue;
            double take = depth[i] * Math.Min(.85, distance * .075) * weight;
            depth[i] -= take;
            removed += take;
            center += take * x;
        }
        if (removed < .001) return;
        dirty = true;
        center /= removed;
        int direction = Math.Sign(drag.X);
        if (Math.Abs(drag.X) > Math.Abs(drag.Y) * .4)
        {
            double push = Math.Clamp(to.X - Origin.X, center - 16, center + 16) + direction * radius;
            removed -= Deposit(push, removed * .8, edge.Left - Origin.X, edge.Right - Origin.X);
        }
        int pieces = Math.Min(16, (int)Math.Ceiling(removed / 2));
        for (int i = 0; i < pieces; i++)
            powder.Emit(edge.Handle, new Point(center + Origin.X, edge.Top - 3), Math.Clamp(drag.X * 8, -200, 200), .45);
    }

    internal double Deposit(double x, double amount, double left, double right)
    {
        int index = (int)Math.Round(x / step);
        double accepted = 0;
        for (int i = Math.Max(0, index - 2); i <= Math.Min(depth.Length - 1, index + 2); i++)
        {
            if (i * step < left || i * step > right) continue;
            double add = Math.Min(19 - depth[i], amount * (3 - Math.Abs(i - index)) / 9);
            depth[i] += add;
            accepted += add;
        }
        dirty |= accepted > 0;
        return accepted;
    }

    // Amount is a cross-sectional area in square DIPs. Integrate the swept
    // interval, so rapid mouse moves cannot jump over untouched snow.
    internal double Collect(double from, double to, double radius, double left, double right)
    {
        double lo = Math.Min(from, to), hi = Math.Max(from, to);
        int first = Math.Max(0, (int)Math.Ceiling(Math.Max(lo - radius, left) / step));
        int last = Math.Min(depth.Length - 1, (int)Math.Floor(Math.Min(hi + radius, right) / step));
        double area = 0;
        for (int i = first; i <= last; i++)
        {
            double x = i * step;
            if (isFloor && Visual.Clip is { } visible && !visible.FillContains(new Point(x, -depth[i] * .5))) continue;
            double d = (x - Math.Clamp(x, lo, hi)) / radius;
            double amount = Math.Max(0, depth[i] - .35) * .86 * (1 - d * d);
            depth[i] -= amount;
            area += amount * step;
        }
        dirty |= area > 0;
        return area;
    }

    private static Brush FrozenIce()
    {
        var fill = new LinearGradientBrush { StartPoint = new Point(0, -11), EndPoint = new Point(0, 6),
            MappingMode = BrushMappingMode.Absolute };
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(252, 254, 255), 0));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(222, 239, 251), .54));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(162, 199, 226), .9));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(134, 174, 207), 1));
        fill.Freeze();
        return fill;
    }

    internal bool Paint()
    {
        if (!dirty) return false;
        dirty = false;
        unpaintedLoss = 0;
        bool hasSnow = depth.Max() >= .05;
        if (!hasSnow && !painted) return false;
        DrawingVersion++;
        using var dc = Visual.RenderOpen();
        if (!hasSnow) { painted = false; return true; }
        if (!painted && !isFloor) Visual.Offset = (Vector)Origin;
        painted = true;
        var shape = new StreamGeometry();
        using (var ctx = shape.Open())
        {
            // Round the lip over the actual corner and return along the frame's
            // inside curve. Occluded sections are clipped after this path is built.
            double r = Math.Min(corner, width * .25);
            double a = DepthAt(r), b = DepthAt(width - r);
            const double arc = .55228475; // Quarter-circle cubic control distance.
            double inset = r * (1 - arc);
            // Let the outer lip bulge slightly beyond the circular underside,
            // including the last antialiased pixel on either side.
            double lip = inset * .64;
            ctx.BeginFigure(new Point(0, r), true, true);
            ctx.BezierTo(new Point(0, lip - arc * a), new Point(lip, -a), new Point(r, -a), true, true);
            var prior = new Point(r, -a);
            for (int i = 1; i < depth.Length - 1; i++)
            {
                double x = i * step;
                if (x <= r || x >= width - r) continue;
                var point = new Point(x, -depth[i]);
                ctx.QuadraticBezierTo(prior, prior + (point - prior) * .5, true, true);
                prior = point;
            }
            ctx.QuadraticBezierTo(prior, new Point(width - r, -b), true, true);
            ctx.BezierTo(new Point(width - lip, -b), new Point(width, lip - arc * b), new Point(width, r), true, true);
            // A soft overhang covers the few transparent pixels some window
            // frames leave above the painted title bar. It recedes when scooped.
            double lipRight = Overhang(b), lipLeft = Overhang(a);
            ctx.BezierTo(new Point(width - .8, inset + lipRight * .55),
                new Point(width - inset, lipRight), new Point(width - r, lipRight), true, true);
            prior = new Point(width - r, lipRight);
            for (int i = depth.Length - 2; i > 0; i -= 2)
            {
                double x = i * step;
                if (x >= width - r || x <= r) continue;
                var point = new Point(x, Overhang(depth[i]));
                ctx.QuadraticBezierTo(prior, prior + (point - prior) * .5, true, true);
                prior = point;
            }
            ctx.QuadraticBezierTo(prior, new Point(r, lipLeft), true, true);
            ctx.BezierTo(new Point(inset, lipLeft), new Point(.8, inset + lipLeft * .55), new Point(0, r), true, true);
        }
        shape.Freeze();
        dc.DrawGeometry(ice, null, shape);
        return true;

        double Overhang(double amount) => corner == 0 ? 0 : Math.Min(5.5, Math.Min(amount * 3, 4.1 + amount * .13));
    }
}
