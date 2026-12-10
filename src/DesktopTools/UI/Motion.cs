using System.Windows;
using System.Windows.Controls;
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
    private static readonly DependencyProperty EntranceAttachedProperty = DependencyProperty.RegisterAttached(
        "EntranceAttached", typeof(bool), typeof(Motion), new PropertyMetadata(false));
    public static bool GetFeedback(DependencyObject target) => (bool)target.GetValue(FeedbackProperty);
    public static void SetFeedback(DependencyObject target, bool value) => target.SetValue(FeedbackProperty, value);
    private static void OnFeedbackChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true) return;
        if (target is Button button) ButtonFeedback(button);
        else if (target is CheckBox toggle) ToggleFeedback(toggle);
    }
    public static bool AppEnabled { get; set; } = true;
    public static bool Enabled => AppEnabled && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
    internal static readonly TimeSpan PressDuration = TimeSpan.FromMilliseconds(95);
    internal static readonly TimeSpan HoverDuration = TimeSpan.FromMilliseconds(145);
    internal static readonly TimeSpan ContentDuration = TimeSpan.FromMilliseconds(195);
    internal static readonly TimeSpan IndicatorDuration = TimeSpan.FromMilliseconds(215);
    internal static readonly TimeSpan PaletteDuration = TimeSpan.FromMilliseconds(240);
    internal static readonly IEasingFunction Out = Frozen(new PowerEase { Power = 3, EasingMode = EasingMode.EaseOut });
    internal static readonly IEasingFunction InOut = Frozen(new SineEase { EasingMode = EasingMode.EaseInOut });
    private static T Frozen<T>(T easing) where T : Freezable { easing.Freeze(); return easing; }

    internal static DoubleAnimation Tween(double from, double to, TimeSpan duration, IEasingFunction? curve = null) =>
        new(from, to, duration) { EasingFunction = curve ?? Out, FillBehavior = FillBehavior.Stop };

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
            target.BeginAnimation(property, Tween(previous, value, duration, curve));
    }

    public static void ModalEntrance(FrameworkElement element)
    {
        if (!Enabled) return;
        element.RenderTransformOrigin = new Point(.5, .5);
        var scale = new ScaleTransform(1, 1);
        element.RenderTransform = scale;
        element.BeginAnimation(UIElement.OpacityProperty, Tween(.88, 1, ContentDuration));
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(.985, 1, ContentDuration));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(.985, 1, ContentDuration));
    }
    public static void Reveal(FrameworkElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        if (!Enabled || !element.IsLoaded) return;
        element.BeginAnimation(UIElement.OpacityProperty, Tween(.87, 1, ContentDuration));
        if (element.RenderTransform is null or MatrixTransform { Matrix.IsIdentity: true } or TranslateTransform)
        {
            var rise = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
            element.RenderTransform = rise;
            rise.Y = 0;
            rise.BeginAnimation(TranslateTransform.YProperty, Tween(5, 0, ContentDuration));
        }
    }

    public static void PopupEntrance(FrameworkElement? surface)
    {
        if (surface == null || !Enabled) return;
        var slide = new TranslateTransform();
        surface.RenderTransform = slide;
        surface.BeginAnimation(UIElement.OpacityProperty, Tween(.84, 1, ContentDuration));
        slide.BeginAnimation(TranslateTransform.YProperty, Tween(-4, 0, ContentDuration));
    }
    public static void Transition(FrameworkElement element)
    {
        double displayedY = (element.RenderTransform as TranslateTransform)?.Y ?? 0;
        // A stopped WPF clock may still be attached. Only unfinished visual motion is retargeted.
        bool interrupted = element.Opacity < .999 || displayedY > .001;
        double opacity = interrupted ? element.Opacity : .85;
        double startY = interrupted ? displayedY : 4;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = 1;
        var translation = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = translation; translation.BeginAnimation(TranslateTransform.YProperty, null);
        translation.Y = 0;
        if (!Enabled) return;
        element.BeginAnimation(UIElement.OpacityProperty, Tween(opacity, 1, ContentDuration));
        translation.BeginAnimation(TranslateTransform.YProperty, Tween(startY, 0, ContentDuration));
    }
    internal static void PrepareNoticeEntrance(FrameworkElement element)
    {
        element.BeginAnimation(UIElement.OpacityProperty, null);
        element.Opacity = Enabled ? 0 : 1;
        element.RenderTransform = new TranslateTransform(0, Enabled ? 8 : 0);
    }

    private static void CompleteNoticeEntrance(FrameworkElement element)
    {
        var translation = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        element.RenderTransform = translation;
        element.Opacity = 1;
        translation.Y = 0;
        if (!Enabled) return;
        var duration = TimeSpan.FromMilliseconds(300);
        var ease = Out;
        element.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0, 1, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        translation.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(8, 0, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
    }
    public static void PageTransition(FrameworkElement element) => PageTransition(element, Enabled && element.IsLoaded);

    internal static void PageTransition(FrameworkElement element, bool animate)
    {
        var translation = element.RenderTransform as TranslateTransform ?? new TranslateTransform();
        // Completed WPF clocks can still report animated properties. Every new page
        // must start from a fresh entrance, including after the first transition.
        const double startOpacity = .82;
        const double startX = 7;
        element.BeginAnimation(UIElement.OpacityProperty, null);
        translation.BeginAnimation(TranslateTransform.XProperty, null);
        translation.BeginAnimation(TranslateTransform.YProperty, null);
        element.RenderTransform = translation;
        element.Opacity = 1;
        translation.X = 0;
        translation.Y = 0;
        if (!animate) return;

        element.BeginAnimation(UIElement.OpacityProperty, Tween(startOpacity, 1, ContentDuration));
        translation.BeginAnimation(TranslateTransform.XProperty, Tween(startX, 0, ContentDuration));
    }
    public static void WindowEntrance(Window window, bool animateClose = true)
    {
        if ((bool)window.GetValue(EntranceAttachedProperty)) return;
        window.SetValue(EntranceAttachedProperty, true);
        window.Loaded += (_, _) =>
        {
            // Attach after constructor closing guards (saving, recording, etc.).
            if (animateClose) DesktopTools.Presentation.WindowDismissal.Attach(window, () => Enabled);
            if (window.Content is FrameworkElement content) Reveal(content);
        };
    }
    private static TranslateTransform Offset(FrameworkElement element)
    {
        if (element.RenderTransform is not TranslateTransform offset) element.RenderTransform = offset = new TranslateTransform();
        return offset;
    }
    /// <summary>Raises tiles a couple of pixels under the pointer. Not for ink or capture surfaces.</summary>
    public static void HoverLift(FrameworkElement element, double lift = 2)
    {
        var offset = Offset(element);
        void MoveTo(double y) => Retarget(offset, TranslateTransform.YProperty, Enabled ? y : 0, HoverDuration, Enabled);
        element.MouseEnter += (_, _) => { if (element.IsEnabled) MoveTo(-lift); };
        element.MouseLeave += (_, _) => MoveTo(0);
    }
    /// <summary>Fades and slides a set of elements in one after another; does nothing when motion is off.</summary>
    public static void Stagger(IEnumerable<FrameworkElement> items, int stepMilliseconds = 12, double distance = 3)
    {
        if (!Enabled) return;
        int index = 0;
        foreach (var item in items)
        {
            var offset = Offset(item);
            var delay = TimeSpan.FromMilliseconds(Math.Min(index++, 5) * stepMilliseconds);
            item.Opacity = .78; offset.Y = distance;
            var fade = new DoubleAnimation(.78, 1, ContentDuration) { BeginTime = delay, EasingFunction = Out, FillBehavior = FillBehavior.HoldEnd };
            fade.Completed += (_, _) => { item.BeginAnimation(UIElement.OpacityProperty, null); item.Opacity = 1; };
            var slide = new DoubleAnimation(distance, 0, ContentDuration) { BeginTime = delay, EasingFunction = Out, FillBehavior = FillBehavior.HoldEnd };
            slide.Completed += (_, _) => { offset.BeginAnimation(TranslateTransform.YProperty, null); offset.Y = 0; };
            item.BeginAnimation(UIElement.OpacityProperty, fade); offset.BeginAnimation(TranslateTransform.YProperty, slide);
        }
    }
    public static void ButtonFeedback(Button button)
    {
        if ((bool)button.GetValue(FeedbackAttachedProperty)) return;
        button.SetValue(FeedbackAttachedProperty, true);
        bool pending = false;
        void Respond()
        {
            if (button.Template?.FindName("Feedback", button) is not Border feedback) return;
            bool pressed = button.IsEnabled && button.IsPressed;
            bool animate = Enabled && button.IsVisible;
            var duration = pressed ? PressDuration : HoverDuration;
            double target = !button.IsEnabled ? 0 : pressed ? .10 : button.IsMouseOver ? .06 : 0;
            Retarget(feedback, UIElement.OpacityProperty, target, duration, animate);
            if (button.Template.FindName("FocusCue", button) is Border focus)
                Retarget(focus, UIElement.OpacityProperty, button.IsEnabled && button.IsKeyboardFocused ? 1 : 0, HoverDuration, animate);
            if (button.Template.FindName("PressScale", button) is ScaleTransform press)
            {
                double scale = animate && pressed && button.ActualWidth <= 420 && button.ActualHeight <= 120 ? .987 : 1;
                Retarget(press, ScaleTransform.ScaleXProperty, scale, duration, animate);
                Retarget(press, ScaleTransform.ScaleYProperty, scale, duration, animate);
            }
        }
        void AfterInput()
        {
            if (pending) return;
            pending = true;
            button.Dispatcher.BeginInvoke(() => { pending = false; Respond(); }, DispatcherPriority.Input);
        }
        button.Loaded += (_, _) => Respond();
        button.MouseEnter += (_, _) => Respond(); button.MouseLeave += (_, _) => Respond();
        button.IsEnabledChanged += (_, _) => Respond();
        button.IsKeyboardFocusedChanged += (_, _) => Respond();
        button.PreviewMouseLeftButtonDown += (_, _) => AfterInput();
        button.PreviewMouseLeftButtonUp += (_, _) => AfterInput();
        button.KeyDown += (_, _) => AfterInput();
        button.KeyUp += (_, _) => AfterInput();
        button.LostMouseCapture += (_, _) => AfterInput();
    }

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
            Retarget(ring, UIElement.OpacityProperty, active ? 1 : 0, HoverDuration, animate);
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
        window.Loaded += (_, _) => DesktopTools.Presentation.WindowDismissal.Attach(window, () => Enabled);
        var lifetime = new DesktopTools.Core.NotificationLifetime(dismissDuration, activitySource());
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var lastTick = clock.Elapsed;
        bool appeared = false;
        bool closed = false;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var now = clock.Elapsed; var elapsed = now - lastTick; lastTick = now;
            if (!lifetime.Advance(elapsed, activitySource(),
                !window.IsVisible || window.IsMouseOver || window.IsKeyboardFocusWithin || hoverSource?.Invoke() == true || held?.Invoke() == true)) return;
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
            if (appeared && window.Content is FrameworkElement content) { content.BeginAnimation(UIElement.OpacityProperty, null); content.Opacity = 1; }
            lifetime.Reset(extended, activitySource()); lastTick = clock.Elapsed; timer.Start();
        };
    }
    public static readonly DependencyProperty TogglePositionProperty = DependencyProperty.RegisterAttached(
        "TogglePosition", typeof(double), typeof(Motion), new PropertyMetadata(0d));
    public static double GetTogglePosition(DependencyObject element) => (double)element.GetValue(TogglePositionProperty);
    public static void SetTogglePosition(DependencyObject element, double value) => element.SetValue(TogglePositionProperty, value);
    public static void ToggleFeedback(CheckBox toggle)
    {
        if ((bool)toggle.GetValue(FeedbackAttachedProperty)) return;
        toggle.SetValue(FeedbackAttachedProperty, true);
        void Move(bool animate)
        {
            double destination = toggle.IsChecked == true ? 20 : 0;
            Retarget(toggle, TogglePositionProperty, destination, ContentDuration, animate && Enabled, InOut);
        }
        Move(false);
        toggle.Loaded += (_, _) => Move(false);
        toggle.Checked += (_, _) => Move(true); toggle.Unchecked += (_, _) => Move(true);
    }
}
