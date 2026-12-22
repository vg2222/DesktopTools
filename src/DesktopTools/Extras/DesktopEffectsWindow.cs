using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopTools.Core;
using DesktopTools.Localization;
using DesktopTools.Native;
using DesktopTools.Presentation;
using DesktopTools.UI;

namespace DesktopTools.Extras;

internal sealed class DesktopEffectsWindow : Window
{
    internal sealed class Options
    {
        public bool Snow, Play, Countdown, InFullscreen;
        internal string? CountdownMonitor;
        public int Density = 100;
        public bool Active => Snow || Countdown;
        public void Stop() { Snow = Play = Countdown = false; CountdownMonitor = null; }
    }

    private readonly MonitorInfo monitor;
    private readonly Options options;
    private readonly Action? changed, clearAll;
    internal MonitorInfo Display => monitor;
    private bool ShowCountdown => options.Countdown && (options.CountdownMonitor == null || options.CountdownMonitor == monitor.Id);
    private readonly Grid scene = new() { IsHitTestVisible = false, ClipToBounds = true };
    private readonly Snowfall snow = new();
    private DesktopSnowLayer? layer;
    private DispatcherOperation? pendingSnow;
    private readonly Snowfall.FrameClock motionClock;
    private Snowfall.Particle[] flakes = [];
    private int flakeCount;
    internal event Action? SnowPresented;
    internal nint FallingLayer => layer?.Handle ?? 0;
    private readonly SnowPlayfield field = new();
    private readonly SnowWindowSurvey survey;
    private readonly SnowDragStrip dragStrip;
    internal SnowDragStrip MovingLayer => dragStrip;
    private DispatcherOperation? pendingMove;
    private bool following;
    private nint dragWindow;
    private double dragCheck;
    private TimeSpan dragFrame = TimeSpan.MinValue;
    private double lastMotion = -1;
    private readonly WinterCountdown caption;
    private Border? widget;
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastUpdate = -1;
    private double lastPhysics, nextWorkArea;
    internal bool PhysicsRunning => motionClock.IsEnabled;
    private Point? cursor;
    private long lastSecond;
    private nint handle, playHandle;
    private Window? playWindow;
    private bool suspended, closing;
    private bool? moving;
    private int density;
    private (bool Snow, bool Play, bool Countdown, bool Fullscreen)? lastState;

    internal DesktopEffectsWindow(MonitorInfo monitor, Options options, Action? changed = null, Action? clearAll = null)
    {
        this.monitor = monitor;
        survey = new SnowWindowSurvey(monitor);
        dragStrip = new SnowDragStrip(monitor, field, survey);
        this.options = options;
        this.changed = changed;
        this.clearAll = clearAll;
        snow.TimeOffset = Math.Abs(monitor.Bounds.Left * .013 + monitor.Bounds.Top * .017);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = ShowInTaskbar = Focusable = false;
        Topmost = true;
        Width = monitor.Bounds.Width / monitor.ScaleX;
        Height = monitor.Bounds.Height / monitor.ScaleY;
        scene.Children.Add(snow);
        scene.Children.Add(field.Powder);
        field.SetBottomInset(Math.Max(0, (monitor.Bounds.Bottom - monitor.WorkingArea.Bottom) / monitor.ScaleY));
        field.MotionStarted += StartPhysics;
        motionClock = new Snowfall.FrameClock(Dispatcher, 16, DispatcherPriority.Loaded);
        motionClock.Tick += PhysicsFrame;
        field.SetPlaying(false);
        scene.Children.Add(field);
        caption = new WinterCountdown(compact: true);
        Content = scene;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            NativeWindowService.ConfigureOverlay(this, true);
        };
        snow.Advanced += Advance;
        timer.Tick += (_, _) => { if (!snow.Running) UpdateScene(false); };
        Closing += (_, _) =>
        {
            closing = true;
            timer.Stop();
            field.MotionStarted -= StartPhysics;
            StopPhysics();
            motionClock.Tick -= PhysicsFrame;
            snow.Advanced -= Advance;
            ReleaseLayer();
            FollowWindows(false);
            EndPlay();
            field.ClearSnow();
            snow.Configure(false, true);
        };
    }

    internal void Start()
    {
        Show();
        MonitorService.PlaceWindow(this, monitor);
        Refresh();
    }

    internal void Refresh()
    {
        if (closing) return;
        if (!options.Active) { Close(); return; }
        // A density drag should never enumerate desktop windows on every mouse move.
        var state = (options.Snow, options.Play, ShowCountdown, options.InFullscreen);
        if (options.Snow && lastState == state && density != options.Density)
        {
            density = options.Density;
            snow.Configure(!suspended && Motion.Enabled, true, density);
            return;
        }
        lastState = state;
        if (!options.Snow) { options.Play = false; EndPlay(); field.ClearSnow(); }
        if (ShowCountdown && widget == null)
        {
            widget = caption.BuildWidget();
            scene.Children.Add(widget);
        }
        if (widget != null) widget.Visibility = ShowCountdown ? Visibility.Visible : Visibility.Collapsed;
        lastSecond = -1;
        timer.Interval = TimeSpan.FromMilliseconds(options.Snow ? 180 : 1000);
        UpdateScene(true);
        timer.Start();
    }

    private void Advance() => UpdateScene(false);

    private void FollowWindows(bool enabled)
    {
        if (following == enabled) return;
        following = enabled;
        if (enabled)
        {
            SnowWindowFollower.Moved += WindowMoved;
            SnowWindowFollower.DragChanged += DragChanged;
            SnowWindowFollower.MinimizeChanged += MinimizeChanged;
        }
        else
        {
            EndDragTracking();
            SnowWindowFollower.DragChanged -= DragChanged;
            SnowWindowFollower.MinimizeChanged -= MinimizeChanged;
            SnowWindowFollower.Moved -= WindowMoved;
            pendingMove?.Abort();
            pendingMove = null;
        }
    }

    private void MinimizeChanged(nint hwnd, bool minimizing)
    {
        if (!following || closing || hwnd == handle || hwnd == playHandle) return;
        if (dragWindow == hwnd) EndDragTracking();
        survey.MinimizeChanged(hwnd, minimizing, clock.Elapsed.TotalSeconds,
            Motion.Enabled && SystemParameters.MinimizeAnimation);
        pendingMove ??= Dispatcher.InvokeAsync(FlushMoves, DispatcherPriority.Render);
    }

    internal void DragChanged(nint hwnd, bool started)
    {
        if (!following || closing || hwnd == handle || hwnd == playHandle) return;
        if (started && !suspended && Motion.Enabled)
        {
            StartDragTracking(hwnd);
        }
        else if (hwnd == dragWindow) EndDragTracking();
        // Include the exact final position even if Windows omits the last
        // location event or the drag ended between two compositor frames.
        survey.MarkMoved(hwnd);
        pendingMove ??= Dispatcher.InvokeAsync(FlushMoves, DispatcherPriority.Render);
    }

    private void StartDragTracking(nint hwnd)
    {
        if (dragWindow != hwnd) dragStrip.Dispose();
        survey.BeginDrag(hwnd);
        if (dragWindow == 0) CompositionTarget.Rendering += FollowDrag;
        dragWindow = hwnd;
        dragStrip.Sync(hwnd, handle);
        dragStrip.Follow(hwnd);
        dragCheck = clock.Elapsed.TotalSeconds + .25;
    }

    private void EndDragTracking()
    {
        if (dragWindow == 0) return;
        CompositionTarget.Rendering -= FollowDrag;
        dragStrip.Dispose();
        survey.EndDrag();
        dragWindow = 0;
        dragFrame = TimeSpan.MinValue;
    }

    private void FollowDrag(object? sender, EventArgs e)
    {
        if (closing || !following || suspended || !Motion.Enabled || dragWindow == 0)
        {
            EndDragTracking();
            return;
        }
        var stamp = ((RenderingEventArgs)e).RenderingTime;
        if (stamp == dragFrame) return;
        dragFrame = stamp;
        double now = clock.Elapsed.TotalSeconds;
        if (now >= dragCheck)
        {
            dragCheck = now + .25;
            // Handle a cancelled move loop or a window destroyed mid-drag.
            if (SnowWindowSurvey.MovingOrForeground(out bool dragging) != dragWindow || !dragging)
            {
                DragChanged(dragWindow, false);
                return;
            }
        }
        // Sample the newest Win32 rectangle just before WPF commits this
        // frame. Do not replay a backlog of intermediate mouse positions.
        if (survey.MarkMoved(dragWindow)) UpdateScene(false, notifiedOnly: true);
    }

    private void WindowMoved(nint hwnd)
    {
        // The native callback can be reentrant. Only mark an existing frame
        // here. One dispatcher operation handles a burst of movements.
        if (closing || !following || !survey.MarkMoved(hwnd)) return;
        bool live = hwnd == dragWindow;
        if (live) dragStrip.Follow(hwnd);
        // Keep only one operation in flight, but never drop a trailing
        // reversal just because it arrived close to the previous sample.
        var priority = live ? DispatcherPriority.DataBind : DispatcherPriority.Render;
        if (pendingMove == null) pendingMove = Dispatcher.InvokeAsync(FlushMoves, priority);
        else if (live && pendingMove.Priority < priority) pendingMove.Priority = priority;
    }

    private void FlushMoves()
    {
        pendingMove = null;
        if (!following || closing) return;
        UpdateScene(false, notifiedOnly: true);
    }

    // WPF can skip Rendering events when the transparent play window is
    // occluded. Advance both kinds of falling snow on one monotonic clock.
    // A ball alone needs no additional full-monitor native layer uploads.
    private void StartPhysics()
    {
        if (closing || suspended || !options.Snow || !Motion.Enabled) return;
        if (field.Powder.Native && field.Powder.Count > 0)
        {
            pendingSnow?.Abort();
            pendingSnow = null;
        }
        if (motionClock.IsEnabled || (!field.InMotion && field.Powder.Count == 0)) return;
        lastPhysics = clock.Elapsed.TotalSeconds;
        motionClock.Start();
    }

    private void StopPhysics() => motionClock.Stop();

    private void PhysicsFrame()
    {
        if (closing || suspended || !IsVisible || !options.Snow || !Motion.Enabled) { StopPhysics(); return; }
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - lastPhysics, 0, .08);
        lastPhysics = now;
        bool loose = field.Powder.Native && field.Powder.Count > 0;
        if (loose) field.AdvancePowder(dt);
        if (field.InMotion) field.AdvanceMotion(dt);
        // Include the last empty frame to erase the final footprints.
        if (loose) FlushSnow();
        if (!field.InMotion && field.Powder.Count == 0) StopPhysics();
    }

    private void ReleaseLayer()
    {
        motionClock.Stop();
        pendingSnow?.Abort();
        pendingSnow = null;
        snow.Present = null;
        field.Powder.Native = false;
        layer?.Dispose();
        layer = null;
        flakeCount = 0;
    }

    private bool PresentSnow(ReadOnlySpan<Snowfall.Particle> frame)
    {
        if (layer == null) return false;
        // A layered-window upload can block the dispatcher for several ms.
        // Yield to geometry updates, but don't leave the second monitor
        // behind a continuous stream of background work or pointer input.
        if (flakes.Length < frame.Length) Array.Resize(ref flakes, Math.Max(frame.Length, flakes.Length * 2));
        frame.CopyTo(flakes);
        flakeCount = frame.Length;
        if (motionClock.IsEnabled && field.Powder.Count > 0) return true;
        pendingSnow ??= Dispatcher.InvokeAsync(FlushSnow, DispatcherPriority.Loaded);
        return true;
    }

    private void FlushSnow()
    {
        pendingSnow = null;
        if (closing || layer == null) return;
        Span<Snowfall.Particle> loose = stackalloc Snowfall.Particle[field.Powder.Count];
        field.Powder.WriteParticles(loose);
        if (layer.Present(flakes.AsSpan(0, flakeCount), loose)) SnowPresented?.Invoke();
        else
        {
            ReleaseLayer();
            StartPhysics();
        }
    }

    private void UpdateScene(bool force, bool notifiedOnly = false)
    {
        if (closing) return;
        double now = clock.Elapsed.TotalSeconds;
        double elapsed = now - lastUpdate;
        var oldStack = survey.Windows;
        bool dragging = notifiedOnly && dragWindow != 0;
        nint active = dragging ? dragWindow : options.Snow ? SnowWindowSurvey.MovingOrForeground(out dragging) : 0;
        nint moved = options.Snow ? survey.Update(now, active, handle, playHandle, force, notifiedOnly) : 0;
        if (notifiedOnly && ReferenceEquals(oldStack, survey.Windows)) return;
        lastUpdate = now;
        bool pause = options.Snow && !options.InFullscreen && survey.Fullscreen;
        bool showSnow = options.Snow && !pause;
        bool continuous = elapsed < .15 && !suspended && !force;
        if (pause != suspended)
        {
            suspended = pause;
            if (pause) { field.SetPlaying(false); playWindow?.Hide(); }
            else if (options.Play && playWindow != null)
            {
                field.SetPlaying(true);
                playWindow.Show();
                MonitorService.PlaceWindow(playWindow, monitor);
            }
        }
        bool animate = showSnow && Motion.Enabled;
        if (!animate) EndDragTracking();
        else if (dragging && dragWindow == 0) StartDragTracking(active);
        FollowWindows(showSnow);
        if (moving != animate || density != options.Density)
        {
            if (!animate) { StopPhysics(); ReleaseLayer(); }
            else if (moving != true && DesktopSnowLayer.TryCreate(monitor, handle) is { } native)
            {
                layer = native;
                field.Powder.Native = true;
                snow.Present = PresentSnow;
            }
            if (!animate) field.Powder.Clear();
            moving = animate;
            density = options.Density;
            snow.Configure(animate, true, density);
        }
        var visibility = showSnow ? Visibility.Visible : Visibility.Collapsed;
        if (field.Visibility != visibility) field.Visibility = field.Powder.Visibility = visibility;
        if (!options.Play) EndPlay();
        else if (showSnow && playWindow == null) BeginPlay();
        if (showSnow)
        {
            if (force || now >= nextWorkArea)
            {
                nextWorkArea = now + 1;
                if (survey.TryBottomInset(handle, out double inset)) field.SetBottomInset(inset);
            }
            Point? next = animate && NativeMethods.GetCursorPos(out var p)
                ? MonitorService.PhysicalToLocal(new Point(p.X, p.Y), monitor) : null;
            double motionStep = Math.Clamp(now - lastMotion, 1d / 240, .05);
            if (moved != 0 || notifiedOnly) lastMotion = now;
            field.Update(survey.Edges, Math.Min(elapsed, .2), options.Density,
                continuous && animate ? moved : 0, continuous && !dragging && now - lastMotion > .1 ? cursor : null, next,
                survey.Windows, independentMotion: animate, motionStep: motionStep);
            if (animate && (field.InMotion || field.Powder.Count > 0)) StartPhysics();
            cursor = next;
            snow.LandingHeights = field.LandingHeights;
            if (dragWindow != 0) dragStrip.Sync(dragWindow, handle);
        }
        else
        {
            cursor = null;
        }
        if (ShowCountdown)
        {
            var date = DateTime.Now;
            long second = date.Ticks / TimeSpan.TicksPerSecond;
            if (second != lastSecond) { caption.Update(date); lastSecond = second; }
        }
    }

    internal void ClearSnow()
    {
        dragStrip.Dispose();
        bool erase = field.Powder.Native && field.Powder.Count > 0;
        StopPhysics();
        field.ClearSnow();
        if (erase) FlushSnow();
    }

    private void BeginPlay()
    {
        // Only the snow itself receives input. Empty pixels pass through.
        var root = new Grid();
        var window = new Window
        {
            Title = L.T("Play in the snow"), WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true, Background = null, ShowActivated = false, ShowInTaskbar = false,
            Topmost = true, Width = Width, Height = Height, Content = root, Tag = "snow-playfield"
        };
        window.SourceInitialized += (_, _) => playHandle = new WindowInteropHelper(window).Handle;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; FinishPlay(); }
            else if (e.Key == Key.Delete && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                if (clearAll != null) clearAll();
                else ClearSnow();
            }
        };
        window.Closed += (_, _) =>
        {
            if (window != playWindow) return;
            playWindow = null;
            playHandle = 0;
            RestoreField(root);
            options.Play = false;
            if (!closing) changed?.Invoke();
        };
        playWindow = window;
        scene.Children.Remove(field);
        root.Children.Add(field);
        field.SetPlaying(true);
        try
        {
            window.Show();
            MonitorService.PlaceWindow(window, monitor);
        }
        catch
        {
            EndPlay();
            throw;
        }
    }

    private void RestoreField(Grid root)
    {
        field.SetPlaying(false);
        root.Children.Remove(field);
        if (!closing) scene.Children.Insert(2, field);
    }

    private void FinishPlay()
    {
        options.Play = false;
        EndPlay();
        changed?.Invoke();
    }

    private void EndPlay()
    {
        if (playWindow is not { } window) return;
        playWindow = null;
        playHandle = 0;
        RestoreField((Grid)window.Content);
        window.Close();
    }
}
