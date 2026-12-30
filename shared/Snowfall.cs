using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopTools.Presentation;

// A single drawing surface per scene. Sizes and velocities are in DIPs, independent
// of the refresh rate, monitor scale and number of flakes.
internal sealed class Snowfall : FrameworkElement
{
    private readonly record struct Flake(double X, double Y, double Depth, double Phase, double Rate, double Speed, int Paint);
    private static readonly Flake[] flakes = MakeFlakes();
    [ThreadStatic] private static FrameClock? cadence;

    // A dispatcher timer restarts after every handler, adding the survey and
    // Windows timer rounding to every interval. Keep a periodic deadline and
    // coalesce missed ticks instead of replaying them after a busy frame.
    internal sealed class FrameClock(Dispatcher dispatcher, int intervalMs = 30,
        DispatcherPriority priority = DispatcherPriority.Render, Func<Action, IDisposable?>? schedule = null)
    {
        private int pending;
        internal event Action? Tick;
        internal bool IsEnabled => periodic != null;
        internal bool HasSubscribers => Tick != null;

        private IDisposable? periodic;
        internal void Start()
        {
            if (IsEnabled || dispatcher.HasShutdownStarted) return;
            dispatcher.ShutdownStarted += Shutdown;
            periodic = schedule?.Invoke(() => Queue(null)) ??
                new System.Threading.Timer(Queue, null, intervalMs, intervalMs);
        }

        private void Shutdown(object? sender, EventArgs e) => Stop();
        internal void Stop()
        {
            dispatcher.ShutdownStarted -= Shutdown;
            periodic?.Dispose();
            periodic = null;
        }

        private void Queue(object? state)
        {
            var current = System.Threading.Volatile.Read(ref periodic);
            if (current == null || dispatcher.HasShutdownStarted ||
                System.Threading.Interlocked.Exchange(ref pending, 1) != 0) return;
            dispatcher.InvokeAsync(() =>
            {
                try { if (current == periodic) Tick?.Invoke(); }
                finally { System.Threading.Volatile.Write(ref pending, 0); }
            }, priority);
        }
    }
    private static readonly Lazy<BitmapSource[]> nightPaint = new(() => Paints(Colors.AliceBlue, 1));
    private static readonly Lazy<BitmapSource[]> dayPaint = new(() => Paints(Color.FromRgb(67, 110, 155), .62));
    private readonly DrawingVisual surface = new();
    private readonly Stopwatch time = new();
    private Landing[]? landings;
    private Window? host;
    private bool running, enabled, dark;
    private int density;
    internal bool PauseWhenInactive { get; init; }
    // Desynchronize the otherwise identical patterns on adjacent displays.
    internal double TimeOffset { get; set; }
    internal event Action? Advanced;
    internal readonly record struct Particle(double X, double Y, double RadiusX, double RadiusY, int Paint);
    internal Func<ReadOnlySpan<Particle>, bool>? Present { get; set; }

    internal Snowfall()
    {
        AddVisualChild(surface);
        IsHitTestVisible = false;
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
        Loaded += (_, _) =>
        {
            host = Window.GetWindow(this);
            if (host != null)
            {
                host.StateChanged += OnStateChanged;
                host.Activated += OnStateChanged;
                host.Deactivated += OnStateChanged;
            }
            UpdateClock();
        };
        Unloaded += (_, _) =>
        {
            if (host != null)
            {
                host.StateChanged -= OnStateChanged;
                host.Activated -= OnStateChanged;
                host.Deactivated -= OnStateChanged;
            }
            host = null;
            UpdateClock();
        };
        IsVisibleChanged += (_, _) => UpdateClock();
        IsEnabledChanged += (_, _) => UpdateClock();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => index == 0 ? surface : throw new ArgumentOutOfRangeException(nameof(index));

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        PaintSurface();
    }

    internal void Configure(bool active, bool night, int amount = 100)
    {
        enabled = active;
        dark = night;
        density = Math.Clamp(amount, 0, 200);
        UpdateClock();
        PaintSurface();
    }

    internal bool Running => running;
    // The desktop supplies a coarse height map in monitor-local DIPs. Flakes
    // behind windows land on the first ledge. Nearer flakes pass in front.
    internal double[]? LandingHeights { get; set; }

    // Hide a distant flake for the rest of its fall only when it actually
    // crosses a ledge. Switching windows must not mask/unmask entire columns.
    internal struct Landing
    {
        private double previous;
        private bool sampled, landed;

        internal bool Reached(double y, double surface)
        {
            if (y < previous) landed = false; // Wrapped back to the top.
            else if (sampled && previous < surface && y >= surface) landed = true;
            previous = y;
            sampled = true;
            return landed;
        }
    }

    private void OnStateChanged(object? sender, EventArgs e) => UpdateClock();
    private void UpdateClock()
    {
        bool play = enabled && density > 0 && IsVisible && IsEnabled && host is { WindowState: not WindowState.Minimized } &&
            (!PauseWhenInactive || host.IsActive);
        if (play == running) return;
        running = play;
        if (play)
        {
            time.Start();
            // A Rendering subscription keeps the compositor running at monitor
            // refresh even when we skip frames. Batch all scenes in one UI tick.
            cadence ??= new FrameClock(Dispatcher);
            cadence.Tick += Frame;
            cadence.Start();
        }
        else
        {
            cadence!.Tick -= Frame;
            if (!cadence.HasSubscribers) { cadence.Stop(); cadence = null; }
            time.Stop();
        }
    }

    private void Frame()
    {
        if (!running) return;
        Advanced?.Invoke();
        if (!running) return;
        if (Present is { } present)
        {
            Span<Particle> frame = stackalloc Particle[flakes.Length];
            if (present(frame[..Simulate(frame)])) return;
            Present = null;
        }
        PaintSurface();
    }

    private static Flake[] MakeFlakes()
    {
        var result = new Flake[420];
        var random = new Random(2031);
        double Sample() => random.NextDouble();
        for (int i = 0; i < result.Length; i++)
        {
            double z = Math.Pow(Sample(), 1.6);
            result[i] = new(Sample(), Sample(), z, Sample() * Math.Tau, .48 + Sample() * .75,
                (19 + z * 68) * (.8 + Sample() * .4), (int)(z * 4));
        }
        return result;
    }

    private static BitmapSource[] Paints(Color tint, double strength)
    {
        var brushes = new BitmapSource[4];
        for (int i = 0; i < brushes.Length; i++)
        {
            Color Ink(double opacity) => Color.FromArgb((byte)(255 * opacity * strength), tint.R, tint.G, tint.B);
            double opacity = i switch { 0 => .48, 1 => .68, 2 => .84, _ => .56 };
            var brush = new RadialGradientBrush();
            brush.GradientStops.Add(new GradientStop(Ink(opacity), 0));
            brush.GradientStops.Add(new GradientStop(Ink(opacity * .77), i == 3 ? .24 : .54));
            brush.GradientStops.Add(new GradientStop(Ink(0), 1));
            brush.Freeze();
            // Cache the four soft edges once, rather than evaluating hundreds
            // of independent radial gradients on every desktop frame.
            var sample = new DrawingVisual();
            using (var dc = sample.RenderOpen()) dc.DrawEllipse(brush, null, new Point(8, 8), 8, 8);
            var stamp = new RenderTargetBitmap(16, 16, 96, 96, PixelFormats.Pbgra32);
            stamp.Render(sample);
            stamp.Freeze();
            brushes[i] = stamp;
        }
        return brushes;
    }

    // InvalidateVisual on a FrameworkElement also invalidates arrange. Keep
    // the animated pixels separate from layout, including in the home banner.
    private void PaintSurface()
    {
        using var dc = surface.RenderOpen();
        if (Present != null || !enabled || density == 0) return;
        Span<Particle> frame = stackalloc Particle[flakes.Length];
        int count = Simulate(frame);
        var brushes = (dark ? nightPaint : dayPaint).Value;
        foreach (ref readonly var p in frame[..count])
            dc.DrawImage(brushes[p.Paint], new Rect(p.X - p.RadiusX, p.Y - p.RadiusY, 2 * p.RadiusX, 2 * p.RadiusY));
    }

    private int Simulate(Span<Particle> frame)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1 || h < 1) return 0;
        int visible = 0;
        double t = time.Elapsed.TotalSeconds + TimeOffset;
        double wind = 24 * Math.Sin(.29 * t) + 10 * Math.Sin(.64 * t);
        int count = Math.Min(flakes.Length, (int)(Math.Clamp(w * h / 9900, 15, 265) * density / 100));
        for (int i = 0; i < count; i++)
        {
            ref readonly var f = ref flakes[i];
            double phase = t * f.Rate + f.Phase;
            double z = f.Depth;
            double distance = f.Y * (h + 22) + t * f.Speed + 2.4 * Math.Sin(phase * 1.6);
            double y = distance % (h + 22) - 11;
            double drift = wind * (.28 + z) + (6 + z * 15) * Math.Sin(phase) + 4 * Math.Sin(phase * 2.3);
            double x = (f.X * (w + 22) + drift + t * (3 + 9 * z) + w + 110) % (w + 22) - 11;
            if (z < .5 && LandingHeights is { Length: > 0 } map)
            {
                landings ??= new Landing[flakes.Length];
                if (landings[i].Reached(y, map[Math.Clamp((int)(x / 4), 0, map.Length - 1)])) continue;
            }
            double r = 1.12 + 2.4 * z + (f.Paint == 3 ? 1.4 : 0);
            double rx = r * (.91 + .12 * Math.Sin(phase * 2));
            frame[visible++] = new Particle(x, y, rx, r, f.Paint);
        }
        return visible;
    }
}
