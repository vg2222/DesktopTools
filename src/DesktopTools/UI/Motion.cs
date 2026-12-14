using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DesktopTools.UI;

/// <summary>Short, input-independent transitions. Never used on ink or capture surfaces.</summary>
public static class Motion
{
    public static readonly DependencyProperty FeedbackProperty = DependencyProperty.RegisterAttached(
        "Feedback", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnFeedbackChanged));
    private static readonly DependencyProperty FeedbackAttachedProperty = DependencyProperty.RegisterAttached(
        "FeedbackAttached", typeof(bool), typeof(Motion), new PropertyMetadata(false));
    private enum Entrance { None, Window, Dialog }
    private static readonly DependencyProperty EntranceProperty = DependencyProperty.RegisterAttached(
        "Entrance", typeof(Entrance), typeof(Motion), new PropertyMetadata(Entrance.None));
    public static bool GetFeedback(DependencyObject target) => (bool)target.GetValue(FeedbackProperty);
    public static void SetFeedback(DependencyObject target, bool value) => target.SetValue(FeedbackProperty, value);
    private static void OnFeedbackChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        if (target is Button button) ButtonFeedback(button);
        else if (target is CheckBox toggle) ToggleFeedback(toggle);
        else if (target is RadioButton tab)
        {
            void Wash(double opacity)
            {
                if (tab.Template?.FindName("HoverWash", tab) is Border wash)
                    Retarget(wash, UIElement.OpacityProperty, opacity, HoverDuration, Enabled && tab.IsVisible);
            }
            tab.MouseEnter += (_, _) => Wash(.09);
            tab.MouseLeave += (_, _) => Wash(0);
            tab.PreviewMouseLeftButtonDown += (_, _) => Wash(.16);
            tab.LostMouseCapture += (_, _) => Wash(tab.IsMouseOver ? .09 : 0);
            tab.IsEnabledChanged += (_, _) => Wash(0);
        }
        else if (target is TextBox field)
        {
            void Update()
            {
                if (field.Template?.FindName("ActiveLine", field) is not Border line) return;
                bool animate = Enabled && field.IsVisible;
                Retarget(line, UIElement.OpacityProperty, field.IsKeyboardFocusWithin ? 1 : 0, HoverDuration, animate);
                if (line.RenderTransform is ScaleTransform stroke)
                {
                    if (stroke.IsFrozen) line.RenderTransform = stroke = stroke.Clone();
                    Retarget(stroke, ScaleTransform.ScaleXProperty, field.IsKeyboardFocusWithin ? 1 : .4, ScaleDuration(HoverDuration), animate && AllowTransform);
                }
            }
            field.IsKeyboardFocusWithinChanged += (_, _) => Update();
            field.Loaded += (_, _) => Update();
        }
        else if (target is Slider slider)
        {
            void Update()
            {
                if (slider.Template?.FindName("Handle", slider) is not System.Windows.Controls.Primitives.Thumb thumb ||
                    thumb.Template?.FindName("HandleDot", thumb) is not FrameworkElement handleDot ||
                    handleDot.RenderTransform is not ScaleTransform dot) return;
                if (dot.IsFrozen)
                {
                    dot = dot.Clone();
                    handleDot.RenderTransform = dot;
                }
                double size = Enabled && AllowTransform && (slider.IsMouseOver || slider.IsKeyboardFocusWithin) ? 1.08 : 1;
                Retarget(dot, ScaleTransform.ScaleXProperty, size, PressDuration, Enabled);
                Retarget(dot, ScaleTransform.ScaleYProperty, size, PressDuration, Enabled);
            }
            slider.MouseEnter += (_, _) => Update();
            slider.MouseLeave += (_, _) => Update();
            slider.IsKeyboardFocusWithinChanged += (_, _) => Update();
            slider.IsMouseCaptureWithinChanged += (_, _) => Update();
        }
    }
    public static bool AppEnabled { get; set; } = true;
    public static bool Enabled => AppEnabled && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    private static string style = "Smooth";
    public static string Style
    {
        get => style;
        set => style = value is "Crisp" or "Spring" or "Gentle" or "Minimal" ? value : "Smooth";
    }
    internal static double DurationScale => style switch
    {
        "Crisp" => .68,
        "Spring" => 1.12,
        "Gentle" => 1.38,
        "Minimal" => .78,
        _ => 1.0
    };
    internal static double TravelScale => style switch
    {
        "Crisp" => .65,
        "Spring" => 1.25,
        "Gentle" => 1.15,
        "Minimal" => 0,
        _ => 1.0
    };
    internal static bool AllowTransform => style != "Minimal";
    internal static TimeSpan ScaleDuration(TimeSpan duration) =>
        TimeSpan.FromMilliseconds(Math.Max(45, Math.Round(duration.TotalMilliseconds * DurationScale)));
    internal static readonly TimeSpan PressDuration = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ReleaseDuration = TimeSpan.FromMilliseconds(200);
    internal static readonly TimeSpan HoverDuration = TimeSpan.FromMilliseconds(160);
    internal static readonly TimeSpan ContentDuration = TimeSpan.FromMilliseconds(240);
    internal static readonly TimeSpan IndicatorDuration = TimeSpan.FromMilliseconds(200);
    internal static readonly TimeSpan PaletteDuration = TimeSpan.FromMilliseconds(260);
    internal static readonly IEasingFunction Out = new Curve(.23, 1, .32, 1);
    internal static readonly IEasingFunction InOut = new Curve(.4, 0, .2, 1);
    private static readonly IEasingFunction CrispOut = new Curve(.16, 1, .3, 1);
    private static readonly IEasingFunction GentleOut = new Curve(.25, .92, .32, 1);
    private static readonly IEasingFunction ExitEase = new Curve(.4, 0, 1, 1);
    private static readonly IEasingFunction SpringEase = Frozen(new BackEase { Amplitude = .26, EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction SoftSpringEase = Frozen(new BackEase { Amplitude = .16, EasingMode = EasingMode.EaseOut });
    internal static IEasingFunction ActiveOut => style switch
    {
        "Crisp" => CrispOut,
        "Gentle" => GentleOut,
        _ => Out
    };
    internal static IEasingFunction ActiveEnter => style == "Spring" ? SpringEase : ActiveOut;
    internal static IEasingFunction ActiveSpring => style == "Spring" ? SoftSpringEase : InOut;
    internal static IEasingFunction ActiveExit => ExitEase;
    private sealed class Curve(double x1, double y1, double x2, double y2) : IEasingFunction
    {
        private readonly KeySpline spline = Frozen(new KeySpline(x1, y1, x2, y2));
        public double Ease(double normalizedTime) => spline.GetSplineProgress(normalizedTime);
    }
    private static bool lastInputWasKeyboard;
    private static bool inputHooked;

    private static void EnsureInputHook()
    {
        if (inputHooked) return;
        inputHooked = true;
        System.Windows.Input.InputManager.Current.PreProcessInput += (_, e) =>
        {
            // KeyboardFocusChangedEventArgs also derives from KeyboardEventArgs:
            // programmatic startup focus and a mouse click must not count as a key.
            if (e.StagingItem.Input is System.Windows.Input.KeyEventArgs) lastInputWasKeyboard = true;
            else if (e.StagingItem.Input is System.Windows.Input.MouseButtonEventArgs) lastInputWasKeyboard = false;
        };
    }

    internal static bool ShowKeyboardFocus => lastInputWasKeyboard;
    private static T Frozen<T>(T easing) where T : Freezable { easing.Freeze(); return easing; }

    internal static DoubleAnimation Tween(double from, double to, TimeSpan duration, IEasingFunction? curve = null) =>
        new(from, to, duration) { EasingFunction = curve ?? ActiveOut, FillBehavior = FillBehavior.Stop };

    // Applying a WPF animation after setting its destination can expose that
    // destination for one frame. Prime the clock at the current rendering tick.
    internal static void StartAtCurrentFrame(IAnimatable target, DependencyProperty property, AnimationTimeline animation)
    {
        var clock = animation.CreateClock();
        target.ApplyAnimationClock(property, clock);
        clock.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
        // The last tick may predate an idle interval or a cold layout. Rebase
        // at the next tick as well so that interval never consumes the fade.
        clock.Controller.Seek(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
    }

    // Read the displayed value before replacing the clock so reversals start where the user sees them.
    internal static void Retarget(IAnimatable target, DependencyProperty property, double value,
        TimeSpan duration, bool animate, IEasingFunction? curve = null)
    {
        var element = (DependencyObject)target;
        if (animate && Equals(target.GetAnimationBaseValue(property), value)) return;
        double previous = (double)element.GetValue(property);
        target.BeginAnimation(property, null);
        element.SetValue(property, value);
        if (animate && Math.Abs(previous - value) > .001)
            StartAtCurrentFrame(target, property, Tween(previous, value, duration, curve));
    }

    // Animate only the composited layer. Never move a hit target, replace a caller's
    // transform, or dim a page again while its previous entrance is still resolving.
    private enum Edge { None, Left, Right, Top, Bottom }
    private static readonly DependencyProperty RevealMaskProperty = DependencyProperty.RegisterAttached(
        "RevealMask", typeof(Brush), typeof(Motion));

    private static void ClearReveal(FrameworkElement element)
    {
        if (element.GetValue(RevealMaskProperty) is not Brush mask) return;
        if (ReferenceEquals(element.OpacityMask, mask)) element.ClearValue(UIElement.OpacityMaskProperty);
        element.ClearValue(RevealMaskProperty);
    }

    private static void FadeIn(FrameworkElement? element, double start, TimeSpan duration, bool animate, Edge edge = Edge.None)
    {
        if (element == null) return;
        if (!animate)
        {
            ClearReveal(element);
            element.BeginAnimation(UIElement.OpacityProperty, null);
            return;
        }
        double target = (double)element.GetAnimationBaseValue(UIElement.OpacityProperty);
        if (element.Opacity < target || element.GetValue(RevealMaskProperty) != null) return;
        if (target <= 0) return;
        // Move the lighting gradient, never the controls. Relative coordinates also
        // work before measure and don't require a layout callback on every frame.
        TranslateTransform? travel = null;
        bool horizontal = edge is Edge.Left or Edge.Right;
        double sign = edge is Edge.Right or Edge.Bottom ? -1 : 1;
        if (edge != Edge.None && style != "Minimal" && element.OpacityMask == null &&
            DependencyPropertyHelper.GetValueSource(element, UIElement.OpacityMaskProperty).BaseValueSource == BaseValueSource.Default)
        {
            travel = new TranslateTransform();
            var mask = new LinearGradientBrush(Colors.White, Color.FromArgb(195, 255, 255, 255),
                new Point(horizontal && sign < 0 ? 1 : 0, !horizontal && sign < 0 ? 1 : 0),
                new Point(horizontal && sign > 0 ? 1 : 0, !horizontal && sign > 0 ? 1 : 0))
                { RelativeTransform = travel };
            element.SetValue(RevealMaskProperty, mask);
            element.OpacityMask = mask;
        }
        void Start()
        {
            var fade = Tween(start * target, target, duration);
            if (travel != null)
            {
                var axis = horizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty;
                var sweep = Tween(0, sign, duration, InOut);
                // A close can replace the opacity clock before the reveal completes.
                // Let the independent mask clock own cleanup in that case, too.
                void Release()
                {
                    if (element.GetValue(RevealMaskProperty) is Brush mask && ReferenceEquals(mask.RelativeTransform, travel))
                        ClearReveal(element);
                }
                sweep.Completed += (_, _) => Release();
                fade.Completed += (_, _) => Release();
                // A detached visual may stop receiving WPF clock ticks entirely.
                // Bound the lifetime of that mask even if the dismissal cancels rendering.
                if (!element.IsLoaded) _ = ReleaseDetachedAsync();
                async Task ReleaseDetachedAsync()
                {
                    await Task.Delay(duration + TimeSpan.FromMilliseconds(32));
                    if (!element.Dispatcher.HasShutdownStarted) Release();
                }
                travel.SetValue(axis, sign);
                StartAtCurrentFrame(travel, axis, sweep);
            }
            StartAtCurrentFrame(element, UIElement.OpacityProperty, fade);
        }
        Start();
    }

    private static readonly DependencyProperty MotionGenerationProperty = DependencyProperty.RegisterAttached(
        "MotionGeneration", typeof(int), typeof(Motion), new PropertyMetadata(0));
    private static readonly DependencyProperty OwnedTransformProperty = DependencyProperty.RegisterAttached(
        "OwnedTransform", typeof(Transform), typeof(Motion));

    private static int NextGeneration(DependencyObject target)
    {
        int next = (int)target.GetValue(MotionGenerationProperty) + 1;
        target.SetValue(MotionGenerationProperty, next);
        return next;
    }

    private static bool CanAttachOwnedTransform(FrameworkElement element) =>
        element.RenderTransform is null || element.RenderTransform == Transform.Identity ||
        ReferenceEquals(element.RenderTransform, element.GetValue(OwnedTransformProperty));

    private static (ScaleTransform Scale, TranslateTransform Translate)? AttachOwnedTransform(FrameworkElement element, Point origin, double startScale, double startY)
    {
        if (!CanAttachOwnedTransform(element)) return null;
        var scale = new ScaleTransform(startScale, startScale);
        var translate = new TranslateTransform(0, startY);
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(translate);
        element.RenderTransformOrigin = origin;
        element.SetValue(OwnedTransformProperty, group);
        element.RenderTransform = group;
        return (scale, translate);
    }

    private static void ClearOwnedTransform(FrameworkElement element)
    {
        if (element.GetValue(OwnedTransformProperty) is not Transform owned) return;
        if (ReferenceEquals(element.RenderTransform, owned)) element.ClearValue(UIElement.RenderTransformProperty);
        element.ClearValue(OwnedTransformProperty);
    }

    internal static void ModalBackdropEnter(SolidColorBrush shade)
    {
        if (!Enabled) return;
        shade.BeginAnimation(Brush.OpacityProperty, Tween(0, 1, ScaleDuration(TimeSpan.FromMilliseconds(210)), ActiveOut));
    }

    public static void ModalEntrance(FrameworkElement element) => SurfaceEntrance(element, false);
    internal static void SearchEntrance(FrameworkElement element) => SurfaceEntrance(element, true);

    internal static void ResetSearchEntrance(Border frame)
    {
        NextGeneration(frame);
        ClearOwnedTransform(frame);
        FadeIn(frame, 1, TimeSpan.Zero, false);
        if (frame.Child is FrameworkElement body) FadeIn(body, 1, TimeSpan.Zero, false);
    }

    private static void SurfaceEntrance(FrameworkElement element, bool search)
    {
        if (element == null) return;
        if (!Enabled)
        {
            ClearOwnedTransform(element);
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            return;
        }
        int gen = NextGeneration(element);
        var duration = ScaleDuration(search ? IndicatorDuration : ContentDuration);
        var origin = new Point(.5, search ? 0 : .5);
        if (!AllowTransform || AttachOwnedTransform(element, origin, search ? .985 : .95,
            (search ? -6 : 12) * TravelScale) is not var (scale, translate))
        {
            FadeIn(element is Border { Child: FrameworkElement body } ? body : element, .66, ScaleDuration(IndicatorDuration), Enabled, Edge.Top);
            return;
        }
        var ease = ActiveEnter;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 1;
        var fade = Tween(search ? .35 : .08, 1, ScaleDuration(TimeSpan.FromMilliseconds(search ? 135 : 190)), ActiveOut);
        var sx = Tween(scale.ScaleX, 1, duration, ease);
        var sy = Tween(scale.ScaleY, 1, duration, ease);
        var ty = Tween(translate.Y, 0, duration, ease);
        ty.Completed += (_, _) =>
        {
            if ((int)element.GetValue(MotionGenerationProperty) == gen) ClearOwnedTransform(element);
        };
        scale.ScaleX = 1;
        scale.ScaleY = 1;
        translate.Y = 0;
        StartAtCurrentFrame(element, UIElement.OpacityProperty, fade);
        StartAtCurrentFrame(scale, ScaleTransform.ScaleXProperty, sx);
        StartAtCurrentFrame(scale, ScaleTransform.ScaleYProperty, sy);
        StartAtCurrentFrame(translate, TranslateTransform.YProperty, ty);
    }

    internal static void SearchResultsChanged(FrameworkElement results, bool animate)
    {
        // Keep the text box and caret stationary. Rapid edits share one short
        // transition, so a burst of keystrokes never repeatedly dims the results.
        if (!animate || !Enabled)
        {
            results.BeginAnimation(UIElement.OpacityProperty, null);
            ClearOwnedTransform(results);
            return;
        }
        if (results.Opacity < .999 || results.GetValue(OwnedTransformProperty) != null) return;
        var duration = ScaleDuration(TimeSpan.FromMilliseconds(125));
        StartAtCurrentFrame(results, UIElement.OpacityProperty, Tween(.79, 1, duration));
        if (!AllowTransform || AttachOwnedTransform(results, new Point(), 1, 0) is not var (_, offset)) return;
        var slide = Tween(3 * TravelScale, 0, duration);
        slide.Completed += (_, _) =>
        {
            if (results.GetValue(OwnedTransformProperty) is TransformGroup group && group.Children.Contains(offset))
                ClearOwnedTransform(results);
        };
        StartAtCurrentFrame(offset, TranslateTransform.YProperty, slide);
    }

    public static void Reveal(FrameworkElement element) => FadeIn(element, .78, ScaleDuration(IndicatorDuration), Enabled, Edge.Top);
    public static void PopupEntrance(FrameworkElement? surface, bool above = false) =>
        FadeIn(surface, .82, ScaleDuration(HoverDuration), Enabled, above ? Edge.Bottom : Edge.Top);
    public static void SubmenuEntrance(FrameworkElement? surface) => FadeIn(surface, .8, ScaleDuration(HoverDuration), Enabled, Edge.Left);
    public static void Transition(FrameworkElement element) => FadeIn(element, .76, ScaleDuration(HoverDuration), Enabled);

    internal static void InAppToastEnter(FrameworkElement element)
    {
        if (element == null) return;
        int gen = NextGeneration(element);
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (!Enabled)
        {
            ClearOwnedTransform(element);
            element.Opacity = 1;
            return;
        }
        var duration = ScaleDuration(TimeSpan.FromMilliseconds(260));
        var fadeDuration = ScaleDuration(TimeSpan.FromMilliseconds(185));
        element.Opacity = 1;
        StartAtCurrentFrame(element, UIElement.OpacityProperty, Tween(0, 1, fadeDuration, ActiveOut));
        if (!AllowTransform) { ClearOwnedTransform(element); return; }
        if (AttachOwnedTransform(element, new Point(.5, 0), .935, -16 * TravelScale) is var (scale, translate))
        {
            var ease = ActiveEnter;
            var sx = Tween(scale.ScaleX, 1, duration, ease);
            var sy = Tween(scale.ScaleY, 1, duration, ease);
            var ty = Tween(translate.Y, 0, duration, ease);
            ty.Completed += (_, _) =>
            {
                if ((int)element.GetValue(MotionGenerationProperty) == gen) ClearOwnedTransform(element);
            };
            scale.ScaleX = 1;
            scale.ScaleY = 1;
            translate.Y = 0;
            StartAtCurrentFrame(scale, ScaleTransform.ScaleXProperty, sx);
            StartAtCurrentFrame(scale, ScaleTransform.ScaleYProperty, sy);
            StartAtCurrentFrame(translate, TranslateTransform.YProperty, ty);
        }
    }

    internal static void InAppToastExit(FrameworkElement element, Action onComplete)
    {
        if (element == null) { onComplete(); return; }
        int gen = NextGeneration(element);
        if (!Enabled || !element.IsVisible)
        {
            element.BeginAnimation(UIElement.OpacityProperty, null);
            ClearOwnedTransform(element);
            onComplete();
            return;
        }
        var duration = ScaleDuration(TimeSpan.FromMilliseconds(175));
        double startOpacity = element.Opacity;
        var fade = new DoubleAnimation(startOpacity, 0, duration) { EasingFunction = ActiveExit };
        fade.Completed += (_, _) =>
        {
            if ((int)element.GetValue(MotionGenerationProperty) != gen) return;
            ClearOwnedTransform(element);
            onComplete();
        };
        element.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
        // A click can interrupt the first frame of the entrance.
        var current = element.RenderTransform.Value;
        if (AllowTransform && AttachOwnedTransform(element, new Point(.5, 0), current.M11, current.OffsetY) is var (scale, translate))
        {
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(current.M11, .955, duration) { EasingFunction = ActiveExit });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(current.M11, .955, duration) { EasingFunction = ActiveExit });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(current.OffsetY, -11 * TravelScale, duration) { EasingFunction = ActiveExit });
        }
    }

    internal static void PrepareNoticeEntrance(FrameworkElement element)
    {
        NextGeneration(element);
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (!Enabled)
        {
            ClearOwnedTransform(element);
            element.Opacity = 1;
            return;
        }
        element.Opacity = 0;
        if (AllowTransform)
            AttachOwnedTransform(element, new Point(.5, 0), .945, -Math.Min(element.Margin.Top, 12 * TravelScale));
        else
            ClearOwnedTransform(element);
    }

    private static void CompleteNoticeEntrance(FrameworkElement element)
    {
        if (!Enabled)
        {
            ClearOwnedTransform(element);
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            return;
        }
        int gen = NextGeneration(element);
        var duration = ScaleDuration(TimeSpan.FromMilliseconds(250));
        var fadeDuration = ScaleDuration(TimeSpan.FromMilliseconds(190));
        Retarget(element, UIElement.OpacityProperty, 1, fadeDuration, true, ActiveOut);
        if (!AllowTransform) { ClearOwnedTransform(element); return; }
        if (element.GetValue(OwnedTransformProperty) is TransformGroup group &&
            group.Children.Count == 2 &&
            group.Children[0] is ScaleTransform scale &&
            group.Children[1] is TranslateTransform translate)
        {
            var ease = ActiveEnter;
            var sx = Tween(scale.ScaleX, 1, duration, ease);
            var sy = Tween(scale.ScaleY, 1, duration, ease);
            var ty = Tween(translate.Y, 0, duration, ease);
            ty.Completed += (_, _) =>
            {
                if ((int)element.GetValue(MotionGenerationProperty) == gen) ClearOwnedTransform(element);
            };
            scale.ScaleX = 1;
            scale.ScaleY = 1;
            translate.Y = 0;
            StartAtCurrentFrame(scale, ScaleTransform.ScaleXProperty, sx);
            StartAtCurrentFrame(scale, ScaleTransform.ScaleYProperty, sy);
            StartAtCurrentFrame(translate, TranslateTransform.YProperty, ty);
        }
    }
    public static void PageTransition(FrameworkElement element) => PageTransition(element, Enabled);

    internal static void PageTransition(FrameworkElement element, bool animate, bool backwards = false, bool rapid = false) =>
        FadeIn(element, rapid ? .88 : .7, ScaleDuration(rapid ? HoverDuration : ContentDuration), animate,
            rapid ? Edge.None : backwards ? Edge.Right : Edge.Left);

    internal static Action? PresentPage(FrameworkElement host, bool backwards, bool rapid)
    {
        PageTransition(host, false);
        if (!Enabled) return null;
        double target = (double)host.GetAnimationBaseValue(UIElement.OpacityProperty);
        double start = target * (rapid ? .88 : .7);
        // A constant clock holds the first frame without replacing a local value or binding.
        var hold = new DoubleAnimation(start, start, Duration.Forever).CreateClock();
        host.ApplyAnimationClock(UIElement.OpacityProperty, hold);
        hold.Controller!.SeekAlignedToLastTick(TimeSpan.Zero, TimeSeekOrigin.BeginTime);
        bool presented = false, started = false, detached = false;
        void Cancel()
        {
            if (detached) return;
            detached = true;
            CompositionTarget.Rendering -= Render;
            host.Unloaded -= Unload;
            host.IsVisibleChanged -= VisibilityChanged;
            PageTransition(host, false);
        }
        void Unload(object sender, RoutedEventArgs args) => Cancel();
        void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
        {
            if (!host.IsVisible) Cancel();
        }
        void Render(object? sender, EventArgs args)
        {
            if (detached) return;
            if (!Enabled || !host.IsVisible) { Cancel(); return; }
            // WPF ticks its timing manager *before* layout. The first Rendering still
            // carries that old timestamp; let it present the held frame and rebase.
            if (!presented) { presented = true; return; }
            if (!started)
            {
                started = true;
                host.BeginAnimation(UIElement.OpacityProperty, null);
                PageTransition(host, true, backwards, rapid);
            }
            else if (host.Opacity == (double)host.GetAnimationBaseValue(UIElement.OpacityProperty)
                && host.GetValue(RevealMaskProperty) == null) Cancel();
        }
        host.Unloaded += Unload;
        host.IsVisibleChanged += VisibilityChanged;
        CompositionTarget.Rendering += Render;
        return Cancel;
    }

    public static void WindowEntrance(Window window, bool animateClose = true, bool dialog = false)
    {
        // A dialog can be built after its window chrome already registered the load handler.
        var existing = (Entrance)window.GetValue(EntranceProperty);
        if (existing == Entrance.None || dialog)
            window.SetValue(EntranceProperty, dialog ? Entrance.Dialog : Entrance.Window);
        if (existing != Entrance.None) return;
        window.Loaded += (_, _) =>
        {
            // Attach after constructor closing guards (saving, recording, etc.).
            if (animateClose) DesktopTools.Presentation.WindowDismissal.Attach(window, () => Enabled,
                style: (Entrance)window.GetValue(EntranceProperty) == Entrance.Dialog
                    ? DesktopTools.Presentation.WindowDismissStyle.Modal : DesktopTools.Presentation.WindowDismissStyle.Fade,
                durationScale: () => DurationScale, allowTransform: () => AllowTransform);
            if (window.Content is not FrameworkElement content) return;
            if ((Entrance)window.GetValue(EntranceProperty) == Entrance.Dialog)
                // The card and its shadow are siblings. Moving only the card exposes
                // the opaque shadow silhouette behind it during the first frames.
                ModalEntrance(content);
            else Reveal(content is Border { Child: FrameworkElement body } ? body : content);
        };
    }
    private static readonly DependencyProperty PressedProperty = DependencyProperty.RegisterAttached(
        "Pressed", typeof(bool), typeof(Motion), new PropertyMetadata(false,
            (element, _) => RespondToButton((Button)element)));

    public static void ButtonFeedback(Button button)
    {
        if ((bool)button.GetValue(FeedbackAttachedProperty)) return;
        button.SetValue(FeedbackAttachedProperty, true);
        EnsureInputHook();
        // Observe WPF's actual mouse/keyboard press, even when both edges precede the next frame.
        button.SetBinding(PressedProperty, new Binding(nameof(Button.IsPressed)) { Source = button, Mode = BindingMode.OneWay });
        button.Loaded += (_, _) => RespondToButton(button);
        button.MouseEnter += (_, _) => RespondToButton(button, true);
        button.MouseLeave += (_, _) => RespondToButton(button, false);
        button.IsEnabledChanged += (_, _) => RespondToButton(button);
        button.IsKeyboardFocusedChanged += (_, _) => RespondToButton(button);
    }

    private static void RespondToButton(Button button, bool? pointerInside = null)
    {
        if (button.Template?.FindName("Feedback", button) is not Border feedback) return;
        bool pressed = button.IsEnabled && button.IsPressed;
        bool animate = Enabled && button.IsVisible;
        const double pressedOpacity = .19, pressedScale = .97;
        double target = !button.IsEnabled ? 0 : pressed ? pressedOpacity : (pointerInside ?? button.IsMouseOver) ? .105 : 0;
        ButtonTween(feedback, UIElement.OpacityProperty, target, pressedOpacity);
        if (button.Template.FindName("PressSurface", button) is FrameworkElement surface &&
            surface.RenderTransform is ScaleTransform scale)
        {
            if (scale.IsFrozen) surface.RenderTransform = scale = scale.Clone();
            double factor = pressed && animate && AllowTransform ? pressedScale : 1;
            ButtonTween(scale, ScaleTransform.ScaleXProperty, factor, pressedScale);
            ButtonTween(scale, ScaleTransform.ScaleYProperty, factor, pressedScale);
        }
        bool showFocus = button.IsEnabled && button.IsKeyboardFocused && ShowKeyboardFocus;
        if (button.Template.FindName("FocusCue", button) is Border focus)
            Retarget(focus, UIElement.OpacityProperty, showFocus ? .85 : 0, HoverDuration, animate);
        if (button.Template.FindName("FocusRing", button) is Border focusRing)
            Retarget(focusRing, UIElement.OpacityProperty, showFocus ? .85 : 0, HoverDuration, animate);

        void ButtonTween(IAnimatable layer, DependencyProperty property, double value, double peak)
        {
            bool releasing = !pressed && Equals(layer.GetAnimationBaseValue(property), peak);
            var pressDur = ScaleDuration(PressDuration);
            var releaseDur = ScaleDuration(ReleaseDuration);
            var hoverDur = ScaleDuration(HoverDuration);
            var releaseCurve = property == ScaleTransform.ScaleXProperty || property == ScaleTransform.ScaleYProperty
                ? ActiveEnter : ActiveOut;
            if (animate && button.IsEnabled && releasing)
            {
                // Finish any missing compression visually; never defer Click or capture.
                var element = (DependencyObject)layer;
                double current = (double)element.GetValue(property);
                double fraction = Math.Clamp(Math.Abs(current - peak) / Math.Abs(value - peak), 0, 1);
                if (fraction > .05)
                {
                    var remaining = pressDur * fraction;
                    var pulse = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
                    pulse.KeyFrames.Add(new DiscreteDoubleKeyFrame(current, TimeSpan.Zero));
                    pulse.KeyFrames.Add(new EasingDoubleKeyFrame(peak, remaining, ActiveOut));
                    pulse.KeyFrames.Add(new EasingDoubleKeyFrame(value, remaining + releaseDur, releaseCurve));
                    element.SetValue(property, value);
                    StartAtCurrentFrame(layer, property, pulse);
                    return;
                }
            }
            Retarget(layer, property, value, pressed ? pressDur : releasing ? releaseDur : hoverDur, animate, releasing ? releaseCurve : ActiveOut);
        }
    }

    public static readonly DependencyProperty NavigationFillProperty = DependencyProperty.RegisterAttached(
        "NavigationFill", typeof(double), typeof(Motion), new PropertyMetadata(0d));
    public static double GetNavigationFill(DependencyObject target) => (double)target.GetValue(NavigationFillProperty);
    public static void SetNavigationFill(DependencyObject target, double value) => target.SetValue(NavigationFillProperty, value);

    public static readonly DependencyProperty SelectionOpacityProperty = DependencyProperty.RegisterAttached(
        "SelectionOpacity", typeof(double), typeof(Motion), new PropertyMetadata(0d));
    public static double GetSelectionOpacity(DependencyObject target) => (double)target.GetValue(SelectionOpacityProperty);
    public static void SetSelectionOpacity(DependencyObject target, double value) => target.SetValue(SelectionOpacityProperty, value);

    internal static void FieldFeedback(TextBox field, TextBlock hint)
    {
        void Respond()
        {
            if (field.Template?.FindName("FieldWash", field) is not Border wash ||
                field.Template.FindName("FieldRing", field) is not Border ring) return;
            bool active = field.IsKeyboardFocusWithin;
            bool animate = Enabled && field.IsLoaded;
            Retarget(wash, UIElement.OpacityProperty, active ? 1 : field.IsMouseOver ? .53 : 0, HoverDuration, animate, InOut);
            Retarget(ring, UIElement.OpacityProperty, active ? .8 : 0, HoverDuration, animate);
            Retarget(hint, UIElement.OpacityProperty, active ? .76 : 1, HoverDuration, animate);
        }
        field.Loaded += (_, _) => Respond();
        field.MouseEnter += (_, _) => Respond();
        field.MouseLeave += (_, _) => Respond();
        field.IsKeyboardFocusWithinChanged += (_, _) => Respond();
    }
    public static Action<TimeSpan> AutoDismiss(Window window, TimeSpan duration, Func<bool>? held = null, Func<uint?>? activitySource = null, Func<bool>? hoverSource = null)
    {
        // Pause while hidden for capture or while the user is interacting with an action.
        var dismissDuration = duration;
        activitySource ??= DesktopTools.Native.UserActivity.LastInputTick;
        if (window.Content is FrameworkElement initialContent) PrepareNoticeEntrance(initialContent);
        bool isNotice = window is NotificationWindow;
        window.Loaded += (_, _) => DesktopTools.Presentation.WindowDismissal.Attach(window, () => Enabled,
            style: isNotice ? DesktopTools.Presentation.WindowDismissStyle.Notice : DesktopTools.Presentation.WindowDismissStyle.Fade,
            durationScale: () => DurationScale, allowTransform: () => AllowTransform);
        var lifetime = new DesktopTools.Core.NotificationLifetime(dismissDuration, activitySource());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lastTick = clock.Elapsed;
        bool appeared = false;
        bool closed = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var now = clock.Elapsed; var elapsed = now - lastTick; lastTick = now;
            bool expired = lifetime.Advance(elapsed, activitySource(),
                !window.IsVisible || window.IsMouseOver || (window.IsKeyboardFocusWithin && System.Windows.Input.Keyboard.FocusedElement != window) || hoverSource?.Invoke() == true || held?.Invoke() == true);
            if (!expired) return;
            timer.Stop();
            window.Close();
        };
        // WPF can raise ContentRendered after Closed for a window closed before its first frame; a timer
        // started then never stops and keeps the closed window and its screenshot alive.
        window.ContentRendered += (_, _) => { if (appeared || closed) return; appeared = true; if (window.Content is FrameworkElement content) CompleteNoticeEntrance(content); lastTick = clock.Elapsed; lifetime.Reset(dismissDuration, activitySource()); timer.Start(); };
        window.Closed += (_, _) => { closed = true; timer.Stop(); };
        return extended =>
        {
            if (closed) return;
            DesktopTools.Presentation.WindowDismissal.Cancel(window);
            dismissDuration = extended;
            lifetime.Reset(extended, activitySource()); lastTick = clock.Elapsed; timer.Start();
        };
    }
    public static readonly DependencyProperty TogglePositionProperty = DependencyProperty.RegisterAttached(
        "TogglePosition", typeof(double), typeof(Motion), new PropertyMetadata(0d));
    public static double GetTogglePosition(DependencyObject element) => (double)element.GetValue(TogglePositionProperty);
    public static void SetTogglePosition(DependencyObject element, double value) => element.SetValue(TogglePositionProperty, value);
    public static readonly DependencyProperty ToggleFillProperty = DependencyProperty.RegisterAttached(
        "ToggleFill", typeof(double), typeof(Motion), new PropertyMetadata(0d));
    public static double GetToggleFill(DependencyObject element) => (double)element.GetValue(ToggleFillProperty);
    public static void SetToggleFill(DependencyObject element, double value) => element.SetValue(ToggleFillProperty, value);
    public static void ToggleFeedback(CheckBox toggle)
    {
        if ((bool)toggle.GetValue(FeedbackAttachedProperty)) return;
        toggle.SetValue(FeedbackAttachedProperty, true);
        void Sync(bool animate)
        {
            bool isOn = toggle.IsChecked == true;
            bool shouldAnimate = animate && Enabled && toggle.IsVisible;
            Retarget(toggle, TogglePositionProperty, isOn ? 20 : 0, ScaleDuration(IndicatorDuration), shouldAnimate && AllowTransform, ActiveSpring);
            // The initial state can arrive before WPF creates the template children.
            Retarget(toggle, ToggleFillProperty, isOn ? 1 : 0, ScaleDuration(IndicatorDuration), shouldAnimate, InOut);
            if (toggle.Template?.FindName("HoverWash", toggle) is Border wash)
                Retarget(wash, UIElement.OpacityProperty, toggle.IsEnabled && toggle.IsMouseOver ? .08 : 0, ScaleDuration(HoverDuration), shouldAnimate);
        }
        Sync(false);
        toggle.Loaded += (_, _) => Sync(false);
        toggle.Checked += (_, _) => Sync(true);
        toggle.Unchecked += (_, _) => Sync(true);
        toggle.MouseEnter += (_, _) => Sync(true);
        toggle.MouseLeave += (_, _) => Sync(true);
        toggle.IsEnabledChanged += (_, _) => Sync(false);
    }
}
