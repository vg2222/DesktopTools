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
    private sealed class Restore(nint handle)
    {
        internal readonly nint Handle = handle;
        internal double Elapsed;
    }
    private readonly List<Restore> restores = [];
    private List<Edge> edges = [];
    private IReadOnlyList<Frame> windows = [];
    private long revision;
    private double growthTime;
    private bool playing, cleared, disturbed;
    private SnowBank? floor, separate;
    internal SnowPowder Powder { get; } = new();
    internal double BottomInset { get; private set; } = 52;
    internal bool InMotion => restores.Count != 0 || toys.InMotion || (!Powder.Native && Powder.Count > 0);
    internal event Action? MotionStarted;
    internal void Wake() => MotionStarted?.Invoke();
    private double[]? landingHeights;
    private bool heightsDirty;
    // Hundreds of location notifications can precede one distant-flake
    // frame. Build its collision map only when that frame consumes it.
    internal double[]? LandingHeights
    {
        get
        {
            if (heightsDirty) MapHeights();
            return landingHeights;
        }
    }
    internal int BankCount => banks.Count;
    internal double DepthAt(nint handle, double localX) => banks[handle].DepthAt(localX);
    internal SnowBank? VisibleBank(nint handle) => banks.TryGetValue(handle, out var bank) && bank.Visible ? bank : null;

    internal bool IsFrontBank(nint handle, SnowBank bank)
    {
        foreach (var frame in windows)
        {
            if (frame.Handle == handle) break;
            if (frame.Bounds.Right <= bank.Origin.X || frame.Bounds.Left >= bank.Origin.X + bank.Width) continue;
            if (Math.Abs(frame.Bounds.Top - bank.Origin.Y) < 32 && VisibleBank(frame.Handle) is { Painted: true })
                return false;
        }
        return true;
    }

    internal void PresentSeparately(SnowBank bank, bool separate)
    {
        this.separate = separate ? bank : null;
        if (separate) surface.Drawings.Remove(bank.Visual);
        else OrderBanks();
    }

    // EnumWindows reports the foreground first. WPF paints the last child
    // on top. Only touch the visual tree when that order actually changes.
    private void OrderBanks()
    {
        var drawings = surface.Drawings;
        int index = floor == null ? 0 : 1;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            if (!banks.TryGetValue(windows[i].Handle, out var bank) || !bank.Visible || bank == separate) continue;
            if (index >= drawings.Count || drawings[index] != bank.Visual)
            {
                if (VisualTreeHelper.GetParent(bank.Visual) != null) drawings.Remove(bank.Visual);
                drawings.Insert(index, bank.Visual);
            }
            index++;
        }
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
        surface.Drawings.Insert(0, floor.Visual);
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
        FinishRestores();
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
        var oldStack = windows;
        if (stackChanged)
        {
            windows = stack ?? next.Select(e => e.Window).DistinctBy(f => f.Handle).ToArray();
            if (floor != null && SnowOcclusion.Changed(oldStack, windows, 0,
                new Rect(0, toys.Floor - 24, ActualWidth, 24))) ClipFloor();
        }
        if (changed || stackChanged) PlaceBanks(next, moved, motionStep ?? elapsed, oldStack);
        edges = next;
        if (independentMotion) disturbed |= Powder.ApplyLandings(banks);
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
        if (!changed && !stackChanged && !grow && !sweep && !disturbed) return;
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
        int start = 0;
        foreach (var frame in windows)
        {
            if (!banks.TryGetValue(frame.Handle, out var bank) || !bank.Visible) continue;
            int end = start;
            while (end < edges.Count && edges[end].Handle == frame.Handle) end++;
            bank.MatchEdges(edges, start, end, banks);
            changed |= bank.Paint();
            start = end;
        }
        if (changed) heightsDirty = true;
    }

    internal void AdvanceMotion(double elapsed)
    {
        for (int i = restores.Count - 1; i >= 0; i--)
        {
            var reveal = restores[i];
            reveal.Elapsed += elapsed;
            ApplyRestore(reveal);
            if (reveal.Elapsed >= RestoreDuration) restores.RemoveAt(i);
        }
        if (toys.Count > 0) toys.Advance(elapsed);
        if (!Powder.Native) AdvancePowder(elapsed);
    }

    private const double RestoreDuration = .11;

    internal void SetRestoring(nint handle, bool animate)
    {
        for (int i = restores.Count - 1; i >= 0; i--)
        {
            if (restores[i].Handle != handle) continue;
            if (animate) return;
            restores[i].Elapsed = RestoreDuration;
            ApplyRestore(restores[i]);
            restores.RemoveAt(i);
        }
        if (!animate) return;
        var reveal = new Restore(handle);
        restores.Add(reveal);
        ApplyRestore(reveal);
        Wake();
    }

    internal void FinishRestores()
    {
        foreach (var reveal in restores)
        {
            reveal.Elapsed = RestoreDuration;
            ApplyRestore(reveal);
        }
        restores.Clear();
    }

    // The compositor owns the window's travel. A second vertical slide
    // separates the snow from its support and shifts the occlusion mask.
    private void ApplyRestore(Restore reveal)
    {
        double t = Math.Min(1, reveal.Elapsed / RestoreDuration);
        double opacity = 1 - .90 * (1 - t) * (1 - t);
        if (banks.TryGetValue(reveal.Handle, out var bank)) bank.Visual.Opacity = opacity;
        toys.SetRestore(reveal.Handle, opacity);
    }

    internal void AdvancePowder(double elapsed)
    {
        if (Powder.Count == 0) return;
        disturbed |= Powder.Advance(elapsed, edges, banks);
    }

    private void PlaceBanks(List<Edge> next, nint moved, double elapsed, IReadOnlyList<Frame> oldStack)
    {
        revision++;
        // A window can cover the entire support line without covering the
        // snow above it. Use the complete stack for painting, and only the
        // exposed intervals for collisions, growth and shedding.
        int start = 0;
        foreach (var frame in windows)
        {
            int end = start;
            while (end < next.Count && next[end].Handle == frame.Handle) end++;
            // A fractional last pixel may belong to the physical monitor
            // even if WPF rounded its arranged width down to a whole DIP.
            if (end == start && !Native.SnowWindowSurvey.SupportsBank(frame, ActualWidth, ActualHeight)) continue;
            if (!banks.TryGetValue(frame.Handle, out var bank))
            {
                bank = new SnowBank(frame.Handle, frame.Bounds.Width, frame.Corner, cleared ? 0 : 1.8);
                banks.Add(frame.Handle, bank);
            }
            bool stayedVisible = bank.Visible;
            Point before = bank.Origin;
            bank.Visible = true;
            bank.LastSeen = revision;
            bank.Place(frame, windows, stayedVisible ? oldStack : null);
            if (!stayedVisible)
                foreach (var reveal in restores)
                    if (reveal.Handle == frame.Handle) ApplyRestore(reveal);
            if (stayedVisible && moved == frame.Handle)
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
        OrderBanks();
    }

    private void MapHeights()
    {
        heightsDirty = false;
        int columns = (int)Math.Ceiling(ActualWidth / 4);
        if (landingHeights?.Length != columns) landingHeights = new double[columns];
        var map = landingHeights;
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
