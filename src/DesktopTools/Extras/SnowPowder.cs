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
    private const double Lifetime = 3.4;
    private struct Piece
    {
        internal nint Source;
        internal Point Position;
        internal Vector Velocity;
        internal double Radius, Age;
    }

    private readonly Piece[] pieces = new Piece[Limit];
    private readonly DrawingVisual surface = new();
    internal int Count { get; private set; }
    internal bool Native { get; set; }

    internal SnowPowder()
    {
        IsHitTestVisible = false;
        AddVisualChild(surface);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? surface : throw new ArgumentOutOfRangeException(nameof(index));

    internal void Emit(nint source, Point origin, double speed, double strength)
    {
        if (Count >= Limit) return;
        var random = Random.Shared;
        pieces[Count++] = new Piece
        {
            Source = source,
            Position = origin + new Vector(random.NextDouble() * 8 - 4, -random.NextDouble() * 4),
            Velocity = new Vector(speed + (random.NextDouble() - .5) * (65 + 90 * strength),
                -random.NextDouble() * (34 + 70 * strength)),
            Radius = .85 + random.NextDouble() * (1.3 + strength * 2.2)
        };
    }

    internal void Clear()
    {
        Count = 0;
        if (!Native) { using var dc = surface.RenderOpen(); }
    }

    internal bool Advance(double dt, List<Edge> edges, Dictionary<nint, SnowBank> banks)
    {
        if (Count == 0) return false;
        bool deposited = false;
        double drag = Math.Exp(-dt * 1.65);
        // Integrate air resistance exactly. A long fall should approach a
        // terminal speed, regardless of how the dispatcher divides the time.
        const double resistance = 1.05;
        double verticalDrag = Math.Exp(-dt * resistance);
        for (int i = Count - 1; i >= 0; i--)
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
            if (hit is { } ledge)
            {
                var bank = banks[ledge.Handle];
                double x = bank.Origin.X;
                deposited |= bank.Deposit(p.Position.X - x, p.Radius * .78, ledge.Left - x, ledge.Right - x) > 0;
            }
            if (hit != null || p.Age >= Lifetime || p.Position.Y > ActualHeight + 8 || p.Position.X < -12 || p.Position.X > ActualWidth + 12)
                pieces[i] = pieces[--Count];
        }
        if (Native) return deposited;
        using var dc = surface.RenderOpen();
        for (int i = 0; i < Count; i++)
        {
            ref readonly Piece p = ref pieces[i];
            double r = p.Radius * Math.Min(1, (Lifetime - p.Age) * 2.5);
            dc.DrawEllipse(i % 3 == 0 ? Brushes.LightSteelBlue : Brushes.AliceBlue, null, p.Position, r, r * .87);
        }
        return deposited;
    }

    internal void WriteParticles(Span<Snowfall.Particle> output)
    {
        for (int i = 0; i < Count; i++)
        {
            ref readonly Piece p = ref pieces[i];
            double r = p.Radius * Math.Min(1, (Lifetime - p.Age) * 2.5);
            output[i] = new Snowfall.Particle(p.Position.X, p.Position.Y, r, r * .87, 4);
        }
    }
}
