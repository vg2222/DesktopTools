using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Edge = DesktopTools.Native.SnowWindowSurvey.Edge;
using Frame = DesktopTools.Native.SnowWindowSurvey.Frame;

namespace DesktopTools.Extras;

internal sealed class SnowPlayfield : Grid
{
    internal const int CacheLimit = 96;
    private readonly DrawingVisualHost surface = new();
    private readonly SnowToys toys;
    private readonly Dictionary<nint, SnowBank> banks = [];
    private List<Edge> edges = [];
    private IReadOnlyList<Frame> windows = [];
    private long revision;
    private double growthTime;
    private bool playing, cleared, disturbed;
    private SnowBank? floor;
    internal SnowPowder Powder { get; } = new();
    internal double BottomInset { get; private set; } = 52;
    internal bool InMotion => toys.InMotion || (!Powder.Native && Powder.Count > 0);
    internal event Action? MotionStarted;
    internal void Wake() => MotionStarted?.Invoke();
    internal double[]? LandingHeights { get; private set; }
    internal int BankCount => banks.Count;
    internal double DepthAt(nint handle, double localX) => banks[handle].DepthAt(localX);
    internal SnowBank? VisibleBank(nint handle) => banks.TryGetValue(handle, out var bank) && bank.Visible ? bank : null;

    internal void PresentSeparately(SnowBank bank, bool separate)
    {
        if (separate) surface.Drawings.Remove(bank.Visual);
        else if (bank.Visible && !surface.Drawings.Contains(bank.Visual)) surface.Drawings.Add(bank.Visual);
    }

    internal SnowPlayfield()
    {
        ClipToBounds = true;
        toys = new SnowToys(this);
        Children.Add(surface);
        Children.Add(toys);
        SizeChanged += (_, _) => { ClipWorkArea(); UpdateFloor(); toys.UpdateFloor(); MapHeights(); };
        surface.MouseLeftButtonDown += (_, e) =>
        {
            if (!playing || toys.Count >= SnowToys.Limit || !toys.CaptureMouse()) return;
            var point = e.GetPosition(this);
            if (!toys.PickUp(point)) toys.ReleaseMouseCapture();
            e.Handled = true;
        };
    }

    private void UpdateFloor()
    {
        if (floor != null) surface.Drawings.Remove(floor.Visual);
        floor = null;
        if (!playing || ActualWidth < 1) return;
        floor = new SnowBank(0, ActualWidth, 0, 18);
        floor.Visual.Offset = new Vector(0, toys.Floor);
        ClipFloor();
        floor.Paint();
        surface.Drawings.Add(floor.Visual);
    }

    internal void SetBottomInset(double inset)
    {
        if (Math.Abs(BottomInset - inset) < .01) return;
        BottomInset = inset;
        ClipWorkArea();
        if (floor != null)
        {
            floor.Visual.Offset = new Vector(0, toys.Floor);
            ClipFloor();
        }
        toys.UpdateFloor();
    }

    private void ClipWorkArea()
    {
        Clip = BottomInset > 0 ? new RectangleGeometry(new Rect(0, 0, ActualWidth, Math.Max(0, ActualHeight - BottomInset))) : null;
    }

    private void ClipFloor()
    {
        if (floor == null) return;
        floor.Visual.Clip = SnowOcclusion.Clip(windows, 0, new Point(0, toys.Floor), new Rect(0, -24, ActualWidth, 24));
    }

    internal void SetPlaying(bool active)
    {
        playing = active;
        IsHitTestVisible = active;
        toys.Interactive = active;
        if (!active) toys.Release();
        UpdateFloor();
    }

    internal double Collect(Point from, Point to, double radius, out double support)
    {
        support = double.PositiveInfinity;
        if (!playing) return 0;
        SnowBank? source = null;
        double origin = 0, left = 0, right = ActualWidth;
        double contact = to.Y + radius;
        double reach = radius > 0 ? 9 : 23;
        if (floor != null && contact >= toys.Floor - reach && contact <= toys.Floor + 8)
        {
            support = toys.Floor;
            source = floor;
        }
        foreach (var edge in edges)
        {
            if (to.X < edge.Left || to.X > edge.Right || contact < edge.Top - reach || contact > edge.Top + 6 ||
                edge.Top < radius * 2 || Math.Abs(contact - edge.Top) >= Math.Abs(contact - support)) continue;
            support = edge.Top;
            source = banks[edge.Handle];
            origin = source.Origin.X;
            left = edge.Left - origin;
            right = edge.Right - origin;
        }
        if (source == null) return 0;
        if (source == floor && floor.Visual.Clip is { } clip &&
            !clip.FillContains(new Point(to.X, Math.Min(-.1, contact - support)))) return 0;
        if (Math.Abs(from.Y + radius - support) > reach) from = to;
        double area = source.Collect(from.X - origin, to.X - origin, radius > 0 ? 9 : 20, left, right);
        disturbed |= area > 0;
        return area;
    }

    internal void Scatter(Point at, double radius)
    {
        if (!DesktopTools.UI.Motion.Enabled) return;
        int count = Math.Clamp((int)(radius * .65), 6, 48);
        for (int i = 0; i < count; i++)
        {
            double side = Random.Shared.NextDouble() * 2 - 1;
            Powder.Emit(0, at + new Vector(side * radius, -Random.Shared.NextDouble() * radius),
                side * 185, .9);
        }
        Wake();
    }

    internal void ClearSnow()
    {
        foreach (var bank in banks.Values)
            if (bank.Visible) surface.Drawings.Remove(bank.Visual);
        banks.Clear();
        edges = [];
        cleared = true;
        growthTime = 0;
        toys.Clear();
        toys.SetEdges(edges, windows, 0, 0);
        Powder.Clear();
        UpdateFloor();
        MapHeights();
    }

    internal void Update(List<Edge> next, double elapsed, int density, nint moved = 0, Point? from = null, Point? to = null,
        IReadOnlyList<Frame>? stack = null, bool independentMotion = false, double? motionStep = null)
    {
        if (ActualWidth < 1 || ActualHeight < 1) return;
        bool changed = !ReferenceEquals(edges, next) && !edges.SequenceEqual(next);
        bool stackChanged = stack != null ? !ReferenceEquals(windows, stack) : changed;
        if (stackChanged)
        {
            var oldStack = windows;
            windows = stack ?? next.Select(e => e.Window).DistinctBy(f => f.Handle).ToArray();
            if (floor != null && SnowOcclusion.Changed(oldStack, windows, 0,
                new Rect(0, toys.Floor - 24, ActualWidth, 24))) ClipFloor();
        }
        if (changed) PlaceBanks(next, moved, motionStep ?? elapsed);
        edges = next;
        if (changed || stackChanged) toys.SetEdges(edges, windows, moved, motionStep ?? elapsed);
        if (toys.Count > 0) toys.CheckSupports(elapsed);
        if (!independentMotion)
        {
            AdvanceMotion(elapsed);
            if (Powder.Native) AdvancePowder(elapsed);
        }
        growthTime += elapsed;
        bool grow = growthTime >= .2;
        // In play mode leave enough snow under the pointer to pick it up.
        bool sweep = !playing && from.HasValue && to.HasValue && from != to;
        if (!changed && !grow && !sweep && !disturbed) return;
        disturbed = false;
        foreach (var edge in edges)
        {
            var bank = banks[edge.Handle];
            if (grow && edge.Handle != moved) bank.Grow(edge.Left - bank.Origin.X, edge.Right - bank.Origin.X, growthTime * density / 170);
            if (sweep) bank.Sweep(edge, from!.Value, to!.Value, Powder);
        }
        if (grow)
        {
            floor?.Grow(0, ActualWidth, growthTime * density / 42);
            growthTime = 0;
        }
        floor?.Paint();
        foreach (var edge in edges) changed |= banks[edge.Handle].Paint();
        if (changed) MapHeights();
    }

    internal void AdvanceMotion(double elapsed)
    {
        if (toys.Count > 0) toys.Advance(elapsed);
        if (!Powder.Native) AdvancePowder(elapsed);
    }

    internal void AdvancePowder(double elapsed)
    {
        if (Powder.Count == 0) return;
        disturbed |= Powder.Advance(elapsed, edges, banks);
    }

    private void PlaceBanks(List<Edge> next, nint moved, double elapsed)
    {
        revision++;
        for (int start = 0; start < next.Count;)
        {
            var edge = next[start];
            int end = start + 1;
            while (end < next.Count && next[end].Handle == edge.Handle) end++;
            if (!banks.TryGetValue(edge.Handle, out var bank))
            {
                bank = new SnowBank(edge.Handle, edge.Window.Bounds.Width, edge.Window.Corner, cleared ? 0 : 1.8);
                banks.Add(edge.Handle, bank);
            }
            bool stayedVisible = bank.Visible;
            Point before = bank.Origin;
            if (!stayedVisible) surface.Drawings.Add(bank.Visual);
            bank.Visible = true;
            bank.LastSeen = revision;
            bank.Place(next, start, end);
            if (stayedVisible && moved == edge.Handle)
                for (int i = start; i < end; i++) bank.Shed(next[i], bank.Origin - before, elapsed, Powder);
            start = end;
        }
        cleared = false;
        // Switching or minimizing only detaches a visual. Re-exposing a covered
        // frame restores its exact profile, including holes made by the pointer.
        foreach (var bank in banks.Values)
        {
            if (!bank.Visible || bank.LastSeen == revision) continue;
            surface.Drawings.Remove(bank.Visual);
            bank.Visible = false;
        }
        while (banks.Count > CacheLimit)
            banks.Remove(banks.MinBy(pair => pair.Value.LastSeen).Key);
    }

    private void MapHeights()
    {
        int columns = (int)Math.Ceiling(ActualWidth / 4);
        if (LandingHeights?.Length != columns) LandingHeights = new double[columns];
        var map = LandingHeights;
        Array.Fill(map, double.PositiveInfinity);
        foreach (var edge in edges)
        {
            var bank = banks[edge.Handle];
            int start = Math.Max(0, (int)Math.Floor(edge.Left / 4));
            int end = Math.Min(map.Length, (int)Math.Ceiling(edge.Right / 4));
            for (int i = start; i < end; i++)
                map[i] = Math.Min(map[i], edge.Top - bank.DepthAt(i * 4 + 2 - bank.Origin.X));
        }
    }

    private sealed class DrawingVisualHost : FrameworkElement
    {
        internal readonly VisualCollection Drawings;
        internal DrawingVisualHost() => Drawings = new VisualCollection(this);
        protected override int VisualChildrenCount => Drawings.Count;
        protected override Visual GetVisualChild(int index) => Drawings[index];
    }
}
