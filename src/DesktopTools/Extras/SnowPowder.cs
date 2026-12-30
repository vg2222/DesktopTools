using System.Windows;
using System.Windows.Media;
using DesktopTools.Presentation;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;

namespace DesktopTools.Extras;

// Loose snow shares the click-through flake surface on the desktop. The
// retained drawing remains available when the native layer isn't supported.
internal sealed class SnowPowder : FrameworkElement
{
    internal const int Limit = 224;
    private readonly DrawingVisual surface = new();
    internal SnowCloud Cloud { get; } = new();
    internal int Count => Cloud.Count;
    internal bool Native { get; set; }

    internal SnowPowder()
    {
        IsHitTestVisible = false;
        AddVisualChild(surface);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? surface : throw new ArgumentOutOfRangeException(nameof(index));

    internal void Emit(nint source, Point origin, double speed, double strength)
        => Cloud.Emit(source, origin, speed, strength);

    internal void Clear()
    {
        Cloud.Clear();
        if (!Native) { using var dc = surface.RenderOpen(); }
    }

    internal bool Advance(double dt, List<Edge> edges, Dictionary<nint, SnowBank> banks)
    {
        Span<Snowfall.Particle> frame = stackalloc Snowfall.Particle[Limit];
        int count = Cloud.Advance(dt, edges, ActualWidth, ActualHeight, frame);
        bool deposited = ApplyLandings(banks);
        if (Native) return deposited;
        using var dc = surface.RenderOpen();
        for (int i = 0; i < count; i++)
        {
            ref readonly var p = ref frame[i];
            dc.DrawEllipse(i % 3 == 0 ? Brushes.LightSteelBlue : Brushes.AliceBlue, null, new Point(p.X, p.Y), p.RadiusX, p.RadiusY);
        }
        return deposited;
    }

    internal bool ApplyLandings(Dictionary<nint, SnowBank> banks)
    {
        if (!Cloud.HasLandings) return false;
        Span<SnowCloud.Landing> hits = stackalloc SnowCloud.Landing[Limit];
        int count = Cloud.Drain(hits);
        bool deposited = false;
        foreach (ref readonly var hit in hits[..count])
            if (banks.TryGetValue(hit.Handle, out var bank))
                deposited |= bank.Deposit(hit.X, hit.Amount, hit.Left, hit.Right) > 0;
        return deposited;
    }

    internal void WriteParticles(Span<Snowfall.Particle> output) => Cloud.WriteParticles(output);
}

// Only numeric state crosses threads. The native renderer never reads a
// FrameworkElement, drawing or mutable bank. The lock excludes Win32 uploads.
internal sealed class SnowCloud
{
    private const double Lifetime = 3.4;
    private struct Piece
    {
        internal nint Source;
        internal Point Position;
        internal Vector Velocity;
        internal double Radius, Age;
    }

    internal readonly record struct Landing(nint Handle, double X, double Amount, double Left, double Right);
    private readonly object gate = new();
    private readonly Piece[] pieces = new Piece[SnowPowder.Limit];
    private readonly Landing[] landings = new Landing[SnowPowder.Limit];
    private int count, landed;
    internal int Count => Volatile.Read(ref count);
    internal bool HasLandings => Volatile.Read(ref landed) != 0;

    internal void Emit(nint source, Point origin, double speed, double strength)
    {
        var random = Random.Shared;
        var piece = new Piece
        {
            Source = source,
            Position = origin + new Vector(random.NextDouble() * 8 - 4, -random.NextDouble() * 4),
            Velocity = new Vector(speed + (random.NextDouble() - .5) * (65 + 90 * strength),
                -random.NextDouble() * (34 + 70 * strength)),
            Radius = .85 + random.NextDouble() * (1.3 + strength * 2.2)
        };
        lock (gate)
        {
            if (count < pieces.Length) pieces[count++] = piece;
        }
    }

    internal void Clear()
    {
        lock (gate) count = landed = 0;
    }

    internal int Drain(Span<Landing> target)
    {
        lock (gate)
        {
            int n = landed;
            landings.AsSpan(0, n).CopyTo(target);
            landed = 0;
            return n;
        }
    }

    internal int Advance(double dt, List<Edge> edges, double width, double height, Span<Snowfall.Particle> output)
    {
        lock (gate)
        {
            if (dt > 0 && count != 0) Integrate(dt, edges, width, height);
            Write(output);
            return count;
        }
    }

    private void Integrate(double dt, List<Edge> edges, double width, double height)
    {
        double drag = Math.Exp(-dt * 1.65);
        // Integrate air resistance exactly. A long fall should approach a
        // terminal speed, regardless of how the dispatcher divides the time.
        const double resistance = 1.05;
        double verticalDrag = Math.Exp(-dt * resistance);
        for (int i = count - 1; i >= 0; i--)
        {
            ref Piece p = ref pieces[i];
            p.Age += dt;
            double prior = p.Position.Y;
            double terminal = (670 + p.Radius * 68) / resistance;
            p.Position.X += p.Velocity.X * (1 - drag) / 1.65;
            p.Position.Y += terminal * dt + (p.Velocity.Y - terminal) * (1 - verticalDrag) / resistance;
            p.Velocity.X *= drag;
            p.Velocity.Y = terminal + (p.Velocity.Y - terminal) * verticalDrag;
            Edge? hit = null;
            if (p.Velocity.Y > 0)
                foreach (var edge in edges)
                {
                    if (edge.Handle == p.Source || p.Position.X < edge.Left || p.Position.X > edge.Right ||
                        edge.Top < prior || edge.Top > p.Position.Y || edge.Top >= hit?.Top) continue;
                    hit = edge;
                }
            if (hit is { } ledge && landed < landings.Length)
            {
                // Preserve local coordinates if this window moves before WPF applies the deposit.
                double x = ledge.Window.Bounds.Left;
                landings[landed++] = new(ledge.Handle, p.Position.X - x, p.Radius * .78, ledge.Left - x, ledge.Right - x);
            }
            if (hit != null || p.Age >= Lifetime || p.Position.Y > height + 8 || p.Position.X < -12 || p.Position.X > width + 12)
                pieces[i] = pieces[--count];
        }
    }

    internal void WriteParticles(Span<Snowfall.Particle> output)
    {
        lock (gate) Write(output);
    }

    private void Write(Span<Snowfall.Particle> output)
    {
        for (int i = 0; i < count; i++)
        {
            ref readonly Piece p = ref pieces[i];
            double r = p.Radius * Math.Min(1, (Lifetime - p.Age) * 2.5);
            output[i] = new Snowfall.Particle(p.Position.X, p.Position.Y, r, r * .87, 4);
        }
    }
}
