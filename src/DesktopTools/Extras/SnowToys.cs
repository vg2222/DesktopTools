using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DesktopTools.UI;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;
using Frame = DesktopTools.Native.SnowWindowSurvey.Frame;

namespace DesktopTools.Extras;

// Only a scoop from a visible snow bank can create a ball. A stack is made
// by combining the volume of two or three of those balls.
internal sealed class SnowToys : FrameworkElement
{
    internal const int Limit = 32;
    private sealed class Ball
    {
        internal Point Center;
        internal Vector Velocity;
        internal double Radius, Rotation, LocalX;
        internal nint Support;
        internal int Layers = 1, Scarf;
        internal bool Sleeping, Missing;
        internal readonly DrawingVisual Visual = new();
        internal readonly RotateTransform Spin = new();
        internal double Height => Radius * (Layers == 3 ? 4.2 : Layers == 2 ? 3.2 : 2);

        internal void Draw()
        {
            using var dc = Visual.RenderOpen();
            SnowSculpture.Draw(dc, Radius, Layers, Scarf, Spin);
        }

        internal void Position()
        {
            Visual.Offset = (Vector)Center;
            if (Layers == 1) Spin.Angle = Rotation * 180 / Math.PI;
        }
    }

    private readonly SnowPlayfield field;
    private readonly List<Ball> balls = [];
    private readonly VisualCollection drawings;
    private IReadOnlyList<Frame> windows = [];
    private readonly Stopwatch timer = Stopwatch.StartNew();
    private IReadOnlyList<Edge> edges = [];
    private Ball? held;
    private Vector offset;
    private Point lastPointer;
    private double lastMove;
    private double supportCheck;
    internal bool Interactive { get; set; }
    internal int Count => balls.Count;
    internal bool InMotion
    {
        get
        {
            foreach (var b in balls)
                if (b != held && !b.Sleeping) return true;
            return false;
        }
    }
    protected override int VisualChildrenCount => drawings.Count;
    protected override Visual GetVisualChild(int index) => drawings[index];
    internal double Floor => Math.Max(1, ActualHeight - this.field.BottomInset);
    private double MaxRadius => Math.Max(1, Math.Min(168, Math.Min(ActualWidth * .25, Floor / 4.25)));
    internal (Point Center, double Radius, int Layers) Item(int index)
    {
        var b = balls[index];
        return (b.Center, b.Radius, b.Layers);
    }

    internal SnowToys(SnowPlayfield field)
    {
        this.field = field;
        drawings = new VisualCollection(this);
        Focusable = true;
        FocusVisualStyle = null;
        LostMouseCapture += (_, _) => Release();
        Unloaded += (_, _) => Release();
    }

    internal void Clear()
    {
        held = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        balls.Clear();
        drawings.Clear();
    }

    internal void SetEdges(IReadOnlyList<Edge> next, IReadOnlyList<Frame> stack, nint moved, double elapsed)
    {
        edges = next;
        var oldStack = windows;
        windows = stack;
        foreach (var b in balls)
        {
            if (!b.Sleeping) continue;
            if (b.Support == 0) { UpdateClip(b, oldStack); continue; }
            Frame? source = null;
            for (int i = 0; i < stack.Count; i++)
                if (stack[i].Handle == b.Support) { source = stack[i]; break; }
            bool wasMissing = b.Missing;
            b.Missing = source == null;
            if (source is not { Bounds: var bounds })
            {
                b.Visual.Clip = Geometry.Empty;
                continue;
            }
            // A resized frame can remove the shelf under the figure. This is
            // different from a temporary occlusion by another window.
            if (b.LocalX > bounds.Width)
            {
                LoseSupport(b);
                continue;
            }
            var target = new Point(bounds.Left + b.LocalX, bounds.Top - b.Radius);
            if (target == b.Center && !wasMissing)
            {
                UpdateClip(b, oldStack);
                continue;
            }
            Vector shift = target - b.Center;
            if (Motion.Enabled && b.Support == moved && elapsed > 0 && shift.Length / elapsed > 650)
            {
                LoseSupport(b);
                b.Velocity = new Vector(Math.Clamp(shift.X / elapsed * .18, -260, 260), -48);
            }
            else
            {
                // The frame can straddle monitors or reach the top of the
                // screen. Clip its passenger instead of sliding it along the edge.
                b.Center = target;
                b.Position();
                UpdateClip(b);
            }
        }
    }

    internal void UpdateFloor()
    {
        foreach (var b in balls)
            if (b.Sleeping && b.Support == 0) Rest(b, Floor, 0);
    }

    internal void SetRestore(nint handle, double opacity)
    {
        foreach (var b in balls)
        {
            if (!b.Sleeping || b.Support != handle) continue;
            b.Visual.Opacity = opacity;
        }
    }

    private void UpdateClip(Ball b, IReadOnlyList<Frame>? previous = null)
    {
        double half = b.Radius * (b.Layers == 3 ? 1.65 : 1) + 1;
        var local = new Rect(-half, b.Radius - b.Height - 1, half * 2, b.Height + 2);
        if (previous != null && !SnowOcclusion.Changed(previous, windows, b.Support,
            Rect.Offset(local, (Vector)b.Center))) return;
        b.Visual.Clip = SnowOcclusion.Clip(windows, b.Support, b.Center, local);
    }

    private static bool Supports(Edge edge, double x) => x >= edge.Left && x <= edge.Right;

    internal bool PickUp(Point p)
    {
        if (!Interactive || held != null || balls.Count >= Limit) return false;
        double area = field.Collect(p, p, 0, out double support);
        if (area < 5) return false;
        double r = Math.Min(MaxRadius, Math.Max(6, Math.Sqrt(area * .62)));
        var ball = new Ball { Center = new Point(p.X, support - r), Radius = r, Scarf = balls.Count % 4 };
        balls.Add(ball);
        ball.Draw();
        Grab(ball, p);
        return true;
    }

    private Ball? At(Point p)
    {
        var hit = VisualTreeHelper.HitTest(this, p)?.VisualHit;
        foreach (var b in balls)
            if (b.Visual == hit) return b;
        return null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!Interactive) return;
        var p = e.GetPosition(this);
        if (At(p) is not { } b) return;
        if (e.ClickCount == 2 && b.Layers == 3)
        {
            b.Scarf = (b.Scarf + 1) % 4;
            b.Draw();
        }
        else if (CaptureMouse()) Grab(b, p);
        e.Handled = true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (!Interactive || At(e.GetPosition(this)) is not { } b) return;
        if (b == held)
        {
            held = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
        }
        field.Scatter(b.Center, b.Radius);
        balls.Remove(b);
        drawings.Remove(b.Visual);
        e.Handled = true;
    }

    private void Grab(Ball b, Point p)
    {
        held = b;
        if (IsMouseCaptured) Focus();
        offset = b.Center - p;
        lastPointer = p;
        b.Velocity = default;
        b.Sleeping = false;
        b.Support = 0;
        b.Visual.Opacity = 1;
        lastMove = timer.Elapsed.TotalSeconds;
        b.Visual.Clip = null;
        if (drawings.Contains(b.Visual)) drawings.Remove(b.Visual);
        drawings.Add(b.Visual);
        b.Position();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (held == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { Release(); return; }
        MoveHeld(e.GetPosition(this));
    }

    internal void MoveHeld(Point p)
    {
        if (held is not { } b) return;
        double now = timer.Elapsed.TotalSeconds;
        var target = p + offset;
        Vector delta = p - lastPointer;
        var velocity = delta / Math.Max(.008, now - lastMove);
        if (velocity.Length > 1600) velocity *= 1600 / velocity.Length;
        b.Velocity = b.Velocity * .48 + velocity * .52;
        lastMove = now;
        if (b.Layers == 1 && Math.Abs(delta.X) > .1 && Math.Abs(delta.Y) <= Math.Abs(delta.X) + 2)
        {
            double area = field.Collect(b.Center, target, b.Radius, out double support);
            if (double.IsFinite(support) && support >= b.Height)
            {
                b.Rotation += delta.X / b.Radius;
                double oldRadius = b.Radius;
                b.Radius = Math.Min(Math.Min(MaxRadius, support * .5), Math.Sqrt(b.Radius * b.Radius + area * 1.24));
                if (oldRadius != b.Radius) b.Draw();
                target.Y = support - b.Radius;
                // Keep the grab point against the rolling surface as it grows.
                // Lifting the ball must not make it jump back to its initial size's offset.
                offset.Y = target.Y - p.Y;
            }
        }
        lastPointer = p;
        b.Center = target;
        KeepInside(b);
        b.Position();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (held == null) return;
        Release();
        e.Handled = true;
    }

    internal void Release()
    {
        if (held is not { } b) return;
        held = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (timer.Elapsed.TotalSeconds - lastMove > .09 || !Motion.Enabled) b.Velocity = default;
        if (!Stack(b))
        {
            double floor = Below(b, b.Center.Y - 5, out var support);
            double distance = floor - b.Center.Y - b.Radius;
            if (!Motion.Enabled || Math.Abs(distance) < 8 && b.Velocity.Y > -90 && Math.Abs(b.Velocity.X) < 300)
                Rest(b, floor, support);
            else if (Math.Abs(distance) < 8 && b.Velocity.Y >= 0) b.Velocity.X *= .45;
        }
        if (InMotion) field.Wake();
    }

    private bool Stack(Ball b)
    {
        if (b.Layers != 1) return false;
        for (int i = balls.Count - 1; i >= 0; i--)
        {
            var lower = balls[i];
            if (lower == b || lower.Missing || lower.Layers == 3 || !lower.Sleeping || lower.Visual.Clip == Geometry.Empty) continue;
            double feet = lower.Center.Y + lower.Radius;
            double top = feet - lower.Height;
            if (Math.Abs(lower.Center.X - b.Center.X) > Math.Max(b.Radius, lower.Radius) * .92 + 6 ||
                b.Center.Y + b.Radius < top - 12 || b.Center.Y > feet - lower.Height * .58) continue;
            // Keep the packed volume when shaping the torso and head.
            double mass = Math.Pow(lower.Radius, 3) * (lower.Layers == 1 ? 1 : 1 + .78 * .78 * .78) + Math.Pow(b.Radius, 3);
            double r = Math.Cbrt(mass / (1 + .78 * .78 * .78 + (lower.Layers == 2 ? .61 * .61 * .61 : 0)));
            if (r * (lower.Layers == 1 ? 3.2 : 4.2) > feet) continue;
            lower.Radius = r;
            lower.Layers++;
            lower.Rotation = 0;
            lower.Center.Y = feet - r;
            KeepInside(lower);
            lower.Draw();
            lower.Position();
            UpdateClip(lower);
            balls.Remove(b);
            drawings.Remove(b.Visual);
            return true;
        }
        return false;
    }

    private double Below(Ball b, double before, out nint support)
    {
        double floor = Floor;
        support = 0;
        for (int i = 0; i < edges.Count; i++)
        {
            var edge = edges[i];
            if (edge.Top < before - .1 || edge.Top < b.Height || edge.Top >= floor || !Supports(edge, b.Center.X)) continue;
            floor = edge.Top;
            support = edge.Handle;
        }
        return floor;
    }

    private void Rest(Ball b, double floor, nint support)
    {
        b.Center.Y = floor - b.Radius;
        b.Velocity = default;
        b.Sleeping = true;
        b.Support = support;
        if (field.VisibleBank(support) is { } bank) b.LocalX = b.Center.X - bank.Origin.X;
        b.Position();
        UpdateClip(b);
    }

    private void LoseSupport(Ball b)
    {
        b.Missing = b.Sleeping = false;
        b.Visual.Clip = null;
        b.Visual.Opacity = 1;
        b.Support = 0;
        if (!Motion.Enabled) Rest(b, Below(b, b.Center.Y + b.Radius, out var support), support);
    }

    private void KeepInside(Ball b)
    {
        double x = Math.Clamp(b.Center.X, b.Radius, Math.Max(b.Radius, ActualWidth - b.Radius));
        if (x != b.Center.X) b.Velocity.X *= -.52;
        b.Center.X = x;
        if (b.Center.Y < b.Height - b.Radius && b.Velocity.Y < 0) b.Velocity.Y *= -.35;
        b.Center.Y = Math.Clamp(b.Center.Y, b.Height - b.Radius, Math.Max(b.Height - b.Radius, Floor - b.Radius));
    }

    internal void CheckSupports(double elapsed)
    {
        supportCheck += elapsed;
        if (supportCheck < 1) return;
        supportCheck = 0;
        foreach (var b in balls)
            if (b.Missing && !Native.NativeMethods.IsWindow(b.Support)) LoseSupport(b);
    }

    internal void Advance(double elapsed)
    {
        foreach (var b in balls)
        {
            if (b == held || b.Sleeping) continue;
            for (double remaining = Math.Min(elapsed, .08); remaining > 0 && !b.Sleeping; remaining -= .012)
            {
                double dt = Math.Min(remaining, .012);
                double before = b.Center.Y + b.Radius;
                b.Center.Y += 540 * dt * dt;
                b.Center += b.Velocity * dt;
                b.Velocity.Y += 1080 * dt;
                b.Rotation += b.Velocity.X * dt / b.Radius;
                KeepInside(b);
                double floor = Below(b, before, out var support);
                if (b.Center.Y + b.Radius < floor - .01 || b.Velocity.Y < 0) continue;
                b.Center.Y = floor - b.Radius;
                if (b.Velocity.Y > 330) field.Scatter(new Point(b.Center.X, floor), Math.Min(42, b.Radius));
                if (b.Layers == 1 && b.Velocity.Y > 115)
                    b.Velocity = new Vector(b.Velocity.X * .68, -b.Velocity.Y * Math.Clamp(.34 - b.Radius * .0014, .11, .32));
                else if (b.Layers == 1 && Math.Abs(b.Velocity.X) > 30)
                    b.Velocity = new Vector(b.Velocity.X * Math.Exp(-dt * 5), 0);
                else Rest(b, floor, support);
            }
            if (!b.Sleeping) b.Position();
        }
    }
}
