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
        internal string[] ExcludedApps = [];
        internal readonly SnowAppFilter AppFilter = new();
        internal string? CountdownMonitor;
        public int Density = 100;
        public bool Active => Snow || Countdown;
        public void Stop() { Snow = Play = Countdown = false; CountdownMonitor = null; }
    }

    private readonly MonitorInfo monitor;
    private readonly Options options;
    private readonly Action? changed, clearAll;
    internal MonitorInfo Display => monitor;
    internal delegate nint ActiveWindowSource(out bool dragging);
    internal ActiveWindowSource ReadActiveWindow { get; set; } = SnowWindowSurvey.MovingOrForeground;
    private bool ShowCountdown => options.Countdown && (options.CountdownMonitor == null || options.CountdownMonitor == monitor.Id);
    private readonly Grid scene = new() { IsHitTestVisible = false, ClipToBounds = true };
    private readonly Snowfall snow = new();
    private SnowFramePump? layer;
    private readonly Snowfall.FrameClock motionClock;
    private readonly int interval;
    internal event Action? SnowPresented;
    // Test probes run on the presenting thread and must not access WPF visuals.
    internal event Action<DesktopSnowLayer, Snowfall.Particle>? PowderPresented;
    internal nint FallingLayer => layer?.Handle ?? 0;
    private readonly SnowPlayfield field = new();
    private readonly SnowWindowSurvey survey;
    private readonly SnowDragStrip dragStrip;
    internal SnowDragStrip MovingLayer => dragStrip;
    private DispatcherOperation? pendingMove;
    private bool following;
    private nint dragWindow, dragCandidate;
    private bool inferredDrag;
    private double dragCheck, candidateTime;
    private double nextLayout;
    private bool deferredLayout;
    private double lastAmbient = -1;
    private double lastMotion = -1;
    private readonly WinterCountdown caption;
    private Border? widget;
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastUpdate = -1;
    private double lastPhysics, nextWorkArea;
    internal bool PhysicsRunning => motionClock.IsEnabled || layer?.Animating == true;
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
        interval = SnowMotionTimer.Interval(monitor);
        motionClock = new Snowfall.FrameClock(Dispatcher, interval, DispatcherPriority.Input,
            tick => SnowMotionTimer.Start(interval, tick));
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
            SnowWindowFollower.VisibilityChanged += WindowVisibilityChanged;
        }
        else
        {
            EndDragTracking();
            SnowWindowFollower.DragChanged -= DragChanged;
            SnowWindowFollower.MinimizeChanged -= MinimizeChanged;
            SnowWindowFollower.VisibilityChanged -= WindowVisibilityChanged;
            SnowWindowFollower.Moved -= WindowMoved;
            pendingMove?.Abort();
            pendingMove = null;
        }
    }

    private void WindowVisibilityChanged(nint hwnd, bool shown)
    {
        if (!following || closing || hwnd == handle || hwnd == playHandle) return;
        if (!shown && (hwnd == dragWindow || hwnd == dragCandidate)) EndDragTracking();
        if (!survey.MarkVisibility(hwnd, shown)) return;
        ScheduleMove(DispatcherPriority.Render);
    }

    private void MinimizeChanged(nint hwnd, bool minimizing)
    {
        if (!following || closing || hwnd == handle || hwnd == playHandle) return;
        if (minimizing)
        {
            if (dragWindow == hwnd || dragCandidate == hwnd) EndDragTracking();
            field.SetRestoring(hwnd, false);
        }
        else if (hwnd == dragWindow) return;
        if (!survey.MinimizeChanged(hwnd, minimizing)) return;
        ScheduleMove(DispatcherPriority.DataBind);
    }

    internal void DragChanged(nint hwnd, bool started)
    {
        if (!following || closing || hwnd == handle || hwnd == playHandle) return;
        if (started && !suspended && Motion.Enabled)
        {
            StartDragTracking(hwnd);
        }
        else if (hwnd == dragWindow)
        {
            // Sample while the drag insets are still valid. Reattaching the
            // drawing first would show its previous position for one frame.
            if (survey.MarkMoved(hwnd)) UpdateScene(false, notifiedOnly: true);
            EndDragTracking();
            return;
        }
        survey.MarkMoved(hwnd);
        ScheduleMove(DispatcherPriority.Render);
    }

    private void StartDragTracking(nint hwnd, bool inferred = false)
    {
        if (dragWindow != hwnd) dragStrip.Dispose();
        dragCandidate = 0;
        inferredDrag = inferred;
        field.SetRestoring(hwnd, false);
        survey.BeginDrag(hwnd);
        dragWindow = hwnd;
        dragStrip.Sync(hwnd, playHandle != 0 ? playHandle : handle);
        dragStrip.Follow();
        dragCheck = clock.Elapsed.TotalSeconds + (inferred ? .11 : .25);
    }

    private void EndDragTracking()
    {
        dragCandidate = 0;
        inferredDrag = false;
        if (dragWindow == 0) return;
        dragStrip.Dispose();
        survey.EndDrag();
        dragWindow = 0;
        nextLayout = 0;
    }

    private void WindowMoved(nint hwnd)
    {
        if (closing || !following || !survey.MarkMoved(hwnd)) return;
        // A single display interval can contain many location events.
        // Reconcile geometry once per layout tick while it is running.
        if (hwnd == dragWindow && motionClock.IsEnabled)
        {
            deferredLayout = true;
            return;
        }
        if (hwnd == dragWindow) dragStrip.Follow();
        if (clock.Elapsed.TotalSeconds >= nextLayout)
            ScheduleMove(DispatcherPriority.Background);
        else if (hwnd == dragWindow && !deferredLayout)
        {
            // A reversal just after a survey may be the last event. Consume
            // it on the next physics tick, including when a clipped strip
            // cannot be translated until its mask has been recomputed.
            deferredLayout = true;
            StartPhysics();
        }
    }

    private void ScheduleMove(DispatcherPriority priority)
    {
        pendingMove ??= Dispatcher.InvokeAsync(FlushMoves, priority);
        if (pendingMove.Priority < priority) pendingMove.Priority = priority;
    }

    private void FlushMoves()
    {
        pendingMove = null;
        if (!following || closing) return;
        UpdateScene(false, notifiedOnly: true);
    }

    // The WPF timer is only needed for retained visuals, window geometry
    // and the software fallback. Loose particles have their own deadline.
    private void StartPhysics()
    {
        if (closing || suspended || !options.Snow || !Motion.Enabled) return;
        if (field.Powder.Count > 0) layer?.Wake();
        if (motionClock.IsEnabled || (!deferredLayout && !field.InMotion)) return;
        lastPhysics = clock.Elapsed.TotalSeconds;
        motionClock.Start();
    }

    private void StopPhysics()
    {
        deferredLayout = false;
        motionClock.Stop();
    }

    private void PhysicsFrame()
    {
        if (closing || suspended || !IsVisible || !options.Snow || !Motion.Enabled) { StopPhysics(); return; }
        double now = clock.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - lastPhysics, 0, .08);
        lastPhysics = now;
        if (field.InMotion) field.AdvanceMotion(dt);
        if (deferredLayout)
        {
            if (now >= nextLayout) UpdateScene(false, notifiedOnly: true);
            else if (dragWindow != 0) dragStrip.Follow();
        }
        if (!deferredLayout && !field.InMotion) StopPhysics();
    }

    private void ReleaseLayer()
    {
        motionClock.Stop();
        snow.Present = null;
        field.Powder.Native = false;
        if (layer != null && !closing) SetSparseRendering(handle, false);
        layer?.Dispose();
        layer = null;
    }

    // The few changing ledges on a full-screen layered HWND are cheaper
    // to paint directly than to read a monitor-sized GPU texture back
    // synchronously. Keep this local to the snow targets. Normal windows
    // and the WPF fallback for animated flakes retain their default mode.
    private static void SetSparseRendering(nint hwnd, bool enabled)
    {
        if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
            target.RenderMode = enabled ? RenderMode.SoftwareOnly : RenderMode.Default;
    }

    private bool PresentSnow(ReadOnlySpan<Snowfall.Particle> frame)
    {
        if (layer == null) return false;
        // A monitor-sized upload competes with the shell's moving window.
        // Reuse the distant flakes between uploads, while the much smaller
        // powder region and title-bar strip can still move on every tick.
        double now = clock.Elapsed.TotalSeconds;
        if ((dragWindow != 0 || now - lastMotion < .10) && now - lastAmbient < .052) return true;
        lastAmbient = now;
        return layer.Submit(frame);
    }

    private void UseNativeLayer(SnowFramePump native)
    {
        layer = native;
        native.Presented += () => SnowPresented?.Invoke();
        native.PowderPresented += (surface, p) => PowderPresented?.Invoke(surface, p);
        native.Failed += () =>
        {
            if (closing || layer != native) return;
            ReleaseLayer();
            StartPhysics();
        };
        SetSparseRendering(handle, true);
        field.Powder.Native = true;
        snow.Present = PresentSnow;
    }

    private void UpdateScene(bool force, bool notifiedOnly = false)
    {
        if (closing) return;
        deferredLayout = false;
        double now = clock.Elapsed.TotalSeconds;
        double elapsed = now - lastUpdate;
        var oldStack = survey.Windows;
        bool dragging = notifiedOnly && dragWindow != 0 && !inferredDrag;
        nint active = dragging ? dragWindow : options.Snow ? ReadActiveWindow(out dragging) : 0;
        // MOVE/SIZE and the shell's foreground query can disagree briefly.
        // Flipping between their HWNDs would repeatedly rebuild the survey
        // and lose the displacement that should shake the snow loose.
        if (!dragging && dragWindow != 0 && !inferredDrag && now < dragCheck)
        {
            active = dragWindow;
            dragging = true;
        }
        nint moved = options.Snow ? survey.Update(now, active, handle, playHandle, force, notifiedOnly) : 0;
        if (dragWindow != 0)
        {
            if (dragging && active == dragWindow) inferredDrag = false;
            if (moved == dragWindow) dragCheck = now + (inferredDrag ? .11 : .25);
            else if (!notifiedOnly && now >= dragCheck && (!dragging || active != dragWindow)) EndDragTracking();
        }
        if (notifiedOnly && ReferenceEquals(oldStack, survey.Windows)) return;
        if (moved != 0) nextLayout = now + 1d / 75;
        lastUpdate = now;
        bool pause = options.Snow && ((!options.InFullscreen && survey.Fullscreen) ||
            options.AppFilter.Pauses(active, handle, options.ExcludedApps));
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
        else if (dragging && active != dragWindow) StartDragTracking(active);
        FollowWindows(showSnow);
        if (moving != animate || density != options.Density)
        {
            if (!animate) { StopPhysics(); ReleaseLayer(); }
            else if (moving != true && SnowFramePump.TryCreate(monitor, handle, field.Powder.Cloud, interval) is { } native)
                UseNativeLayer(native);
            if (!animate) { field.FinishRestores(); field.Powder.Clear(); }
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
            if (survey.Restored.Count > 0 && animate && SystemParameters.MinimizeAnimation)
            {
                foreach (var hwnd in survey.Restored)
                    if (hwnd != dragWindow && field.VisibleBank(hwnd) == null && survey.Edges.Exists(e => e.Handle == hwnd))
                        field.SetRestoring(hwnd, true);
            }
            layer?.UpdateEdges(survey.Edges);
            field.Update(survey.Edges, Math.Min(elapsed, .2), options.Density,
                continuous && animate ? moved : 0, continuous && !dragging && now - lastMotion > .1 ? cursor : null, next,
                survey.Windows, independentMotion: animate, motionStep: motionStep);
            if (animate && (field.InMotion || field.Powder.Count > 0)) StartPhysics();
            cursor = next;
            if (!notifiedOnly) snow.LandingHeights = field.LandingHeights;
            if (dragWindow != 0) dragStrip.Sync(dragWindow, playHandle != 0 ? playHandle : handle, refreshPixels: !notifiedOnly);
            else if (animate && moved != 0 && field.VisibleBank(moved) is { Painted: true } bank &&
                bank.Visual.Opacity == 1 && bank.Visual.Clip != Geometry.Empty)
            {
                // Custom title bars may never enter the OS move/size loop.
                // Require two real translations, not duplicate notifications,
                // a resize or the first appearance of a restored window.
                if (dragCandidate == moved && now - candidateTime <= .10)
                    StartDragTracking(moved, inferred: true);
                else
                {
                    dragCandidate = moved;
                    candidateTime = now;
                }
            }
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
        StopPhysics();
        field.ClearSnow();
        layer?.ClearPowder();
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
        window.SourceInitialized += (_, _) =>
        {
            playHandle = new WindowInteropHelper(window).Handle;
            SetSparseRendering(playHandle, true);
        };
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
