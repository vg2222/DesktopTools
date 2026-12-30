using System.Windows;
using System.Windows.Media;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;
using Frame = DesktopTools.Native.SnowWindowSurvey.Frame;

namespace DesktopTools.Extras;

// Samples are local to the complete window, never to its visible fragments.
// Moving the frame can reuse the same drawing and simply translate it.
internal sealed class SnowBank
{
    private const int MaxSamples = 2049;
    private static readonly Brush ice = FrozenIce(0);
    private readonly double seed;
    private readonly bool isFloor;
    private double[] depth = [], capacity = [], shedding = [];
    private double width, corner, step, loose, unpaintedLoss;
    private bool dirty = true, painted;
    private bool joinedLeft, joinedRight;
    private readonly record struct Join(double X, double Top, double Lip, double Shift);
    private readonly List<Join> joins = [];
    internal readonly DrawingVisual Visual = new();
    internal Point Origin { get; private set; }
    internal event Action? PositionChanged;
    internal int DrawingVersion { get; private set; }
    internal bool Painted => painted;
    internal double Width => width;
    internal double Bottom => Math.Max(6, Math.Min(corner, width * .25));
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
        Array.Resize(ref shedding, count);
        for (int i = 0; i < count; i++)
        {
            double x = i * step;
            double drift = .84 + .12 * Math.Sin(x / 32 + seed) + .075 * Math.Sin(x / 13 + seed * .3)
                + .045 * Math.Sin(x / 4.5 + seed);
            capacity[i] = (radius == 0 ? 18 : 13) * drift;
            shedding[i] = .86 + .14 * Math.Sin(i * .49 + seed);
            if (i >= old) depth[i] = initial * drift;
        }
        dirty = true;
    }

    internal void Place(Frame frame, IReadOnlyList<Frame> windows, IReadOnlyList<Frame>? previous)
    {
        var box = frame.Bounds;
        bool moved = Origin != box.TopLeft || width != box.Width || corner != frame.Corner;
        Fit(box.Width, frame.Corner, 1.8);
        if (Origin != box.TopLeft)
        {
            Origin = box.TopLeft;
            if (painted) Visual.Offset = (Vector)Origin;
            PositionChanged?.Invoke();
        }
        var local = new Rect(0, -24, width, 24 + Bottom);
        if (!moved && previous != null && !SnowOcclusion.Changed(previous, windows, frame.Handle,
            Rect.Offset(local, (Vector)Origin))) return;
        var clip = SnowOcclusion.Clip(windows, frame.Handle, Origin, local);
        if (Visual.Clip != clip) Visual.Clip = clip;
    }

    internal double DepthAt(double x) => depth[Math.Clamp((int)Math.Round(x / step), 0, depth.Length - 1)];

    // Both sides use the same world-space crest, underside and light at the
    // meeting point. Never transfer mass between independently movable windows.
    internal void MatchEdges(List<Edge> edges, int start, int end, Dictionary<nint, SnowBank> banks)
    {
        int count = 0;
        bool left = false, right = false;
        for (int i = start; i < end; i++)
        {
            var edge = edges[i];
            foreach (var other in edges)
            {
                if (other.Handle == edge.Handle || Math.Abs(other.Top - edge.Top) > 3) continue;
                // Only join actual neighbours. The endpoints of a clipped
                // fragment are not new corners of the underlying window.
                var aBox = edge.Window.Bounds;
                var bBox = other.Window.Bounds;
                if (Math.Min(aBox.Right, bBox.Right) - Math.Max(aBox.Left, bBox.Left) > 1) continue;
                bool atLeft = Math.Abs(other.Right - edge.Left) <= 1;
                if (!atLeft && Math.Abs(other.Left - edge.Right) > 1) continue;
                var neighbour = banks[other.Handle];
                double x = (atLeft ? edge.Left : edge.Right) - Origin.X;
                double a = DepthAt(x), b = neighbour.DepthAt((atLeft ? other.Right : other.Left) - neighbour.Origin.X);
                if (Math.Min(a, b) < .25) continue;
                double shift = (other.Top - edge.Top) * .5;
                var join = new Join(x, shift - (a + b) * .5, shift + (Overhang(a) + neighbour.Overhang(b)) * .5, shift);
                left |= atLeft && x <= corner;
                right |= !atLeft && width - x <= corner;
                if (count == joins.Count) { joins.Add(join); dirty = true; }
                else if (joins[count] != join) { joins[count] = join; dirty = true; }
                count++;
            }
        }
        if (count < joins.Count) { joins.RemoveRange(count, joins.Count - count); dirty = true; }
        dirty |= joinedLeft != left || joinedRight != right;
        joinedLeft = left;
        joinedRight = right;
    }

    private double Contour(double x, double y, bool upper)
    {
        if (joins.Count == 0) return y;
        double closest = 24, target = y;
        foreach (var join in joins)
        {
            double distance = Math.Abs(x - join.X);
            if (distance >= closest) continue;
            closest = distance;
            target = upper ? join.Top : join.Lip;
        }
        double t = Math.Clamp((24 - closest) / 18, 0, 1);
        return y + (target - y) * t * t * (3 - 2 * t);
    }

    private double Overhang(double amount) => corner == 0 ? 0 : Math.Min(5.5, Math.Min(amount * 3, 4.1 + amount * .13));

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
            // A thin packed base adheres to the frame. Only loose snow
            // shakes off, without filling holes made by scooping or clearing.
            double packed = Math.Min(1.25, capacity[i] * .10);
            double spill = Math.Max(0, depth[i] - packed) * loss * shedding[i];
            depth[i] -= spill;
            removed += spill;
        }
        // A slow move usually only translates the retained visual. Coalesce
        // subpixel changes until the lost depth would be visible.
        unpaintedLoss += removed / count;
        dirty |= unpaintedLoss >= .08;
        loose += removed;
        if (loose < 2.4) return;
        int pieces = Math.Min(SnowPowder.Limit - powder.Count, Math.Min(64, (int)(loose / 2.4)));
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
            if (Visual.Clip is { } clip && !clip.FillContains(from + drag * t - (Vector)Origin)) continue;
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
            if (Visual.Clip is { } visible && !visible.FillContains(new Point(x, -depth[i] * .5))) continue;
            double d = (x - Math.Clamp(x, lo, hi)) / radius;
            double amount = Math.Max(0, depth[i] - .35) * .86 * (1 - d * d);
            depth[i] -= amount;
            area += amount * step;
        }
        dirty |= area > 0;
        return area;
    }

    private static Brush FrozenIce(double shift, double slope = 0)
    {
        var fill = new LinearGradientBrush { StartPoint = new Point(0, -11 + shift), EndPoint = new Point(0, 6 + shift),
            MappingMode = BrushMappingMode.Absolute };
        if (slope != 0) fill.Transform = new MatrixTransform(1, slope, 0, 1, 0, 0);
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
            double start = joinedLeft ? -1 : r, end = joinedRight ? width + 1 : width - r;
            double a = DepthAt(start), b = DepthAt(end);
            const double arc = .55228475; // Quarter-circle cubic control distance.
            double inset = r * (1 - arc);
            // Let the outer lip bulge slightly beyond the circular underside,
            // including the last antialiased pixel on either side.
            double lip = inset * .64;
            var prior = new Point(start, Contour(start, -a, true));
            ctx.BeginFigure(joinedLeft ? prior : new Point(0, r), true, true);
            if (!joinedLeft) ctx.BezierTo(new Point(0, lip - arc * a), new Point(lip, -a), prior, true, true);
            for (int i = 1; i < depth.Length - 1; i++)
            {
                double x = i * step;
                if (x <= start || x >= end) continue;
                var point = new Point(x, Contour(x, -depth[i], true));
                ctx.QuadraticBezierTo(prior, prior + (point - prior) * .5, true, true);
                prior = point;
            }
            ctx.QuadraticBezierTo(prior, new Point(end, Contour(end, -b, true)), true, true);
            // A soft overhang covers the few transparent pixels some window
            // frames leave above the painted title bar. It recedes when scooped.
            double lipRight = Contour(end, Overhang(b), false), lipLeft = Contour(start, Overhang(a), false);
            prior = new Point(end, lipRight);
            if (joinedRight) ctx.LineTo(prior, true, true);
            else
            {
                ctx.BezierTo(new Point(width - lip, -b), new Point(width, lip - arc * b), new Point(width, r), true, true);
                ctx.BezierTo(new Point(width - .8, inset + lipRight * .55), new Point(width - inset, lipRight), prior, true, true);
            }
            for (int i = depth.Length - 2; i > 0; i -= joins.Count == 0 ? 2 : 1)
            {
                double x = i * step;
                if (x >= end || x <= start) continue;
                var point = new Point(x, Contour(x, Overhang(depth[i]), false));
                ctx.QuadraticBezierTo(prior, prior + (point - prior) * .5, true, true);
                prior = point;
            }
            ctx.QuadraticBezierTo(prior, new Point(start, lipLeft), true, true);
            if (!joinedLeft) ctx.BezierTo(new Point(inset, lipLeft), new Point(.8, inset + lipLeft * .55), new Point(0, r), true, true);
        }
        shape.Freeze();
        if (!joins.Exists(j => j.Shift != 0)) dc.DrawGeometry(ice, null, shape);
        else
        {
            // Bend the light only near the contact. A long bank can meet
            // different heights at each end without the middle flashing.
            dc.PushClip(shape);
            dc.DrawRectangle(ice, null, new Rect(-1, -24, width + 2, Bottom + 24));
            foreach (var join in joins)
            {
                if (join.Shift == 0) continue;
                dc.PushTransform(new TranslateTransform(join.X, 0));
                double slope = join.Shift / 18;
                dc.DrawRectangle(FrozenIce(24 * slope, slope), null, new Rect(-24, -24, 19, Bottom + 24));
                dc.DrawRectangle(FrozenIce(24 * slope, -slope), null, new Rect(5, -24, 19, Bottom + 24));
                dc.DrawRectangle(FrozenIce(join.Shift), null, new Rect(-6, -24, 12, Bottom + 24));
                dc.Pop();
            }
            dc.Pop();
        }
        return true;
    }
}
