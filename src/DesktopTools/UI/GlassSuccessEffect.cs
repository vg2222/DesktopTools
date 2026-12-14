using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace DesktopTools.UI;

/// <summary>Renders a noninteractive success wave over a setup or OCR surface.</summary>
internal sealed class GlassSuccessEffect : FrameworkElement
{
    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(GlassSuccessEffect),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    internal const double SetupDuration = 2840;
    internal const double Impact = 1675; // 1500 ms gather, then 700 × (1 − 1.35/1.8) ms strike.
    private static readonly KeySpline Travel = Freeze(new KeySpline(.22, 1, .36, 1));
    private static readonly Brush BlueDust = Freeze(new SolidColorBrush(Color.FromRgb(200, 237, 255)));
    private static readonly Particle[] Particles = MakeParticles();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Grid host;
    private readonly Point? origin;
    private readonly SetupFinishVisual? finishVisual;
    private readonly SetupRefraction? lens;
    private readonly double previousOpacity;

    private GlassSuccessEffect(Grid host, Point? origin, SetupFinishVisual? finishVisual = null, FrameworkElement? page = null)
    {
        this.host = host;
        this.origin = origin;
        this.finishVisual = finishVisual;
        if (finishVisual != null && page != null)
        {
            previousOpacity = finishVisual.Opacity;
            finishVisual.Opacity = 0;
            lens = new SetupRefraction(page, host.TranslatePoint(origin!.Value, page));
        }
        IsHitTestVisible = false;
        Focusable = false;
        ClipToBounds = true;
        Panel.SetZIndex(this, int.MaxValue);
        Grid.SetRowSpan(this, Math.Max(1, host.RowDefinitions.Count));
        Grid.SetColumnSpan(this, Math.Max(1, host.ColumnDefinitions.Count));
        Unloaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(Complete));
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && !completion.Task.IsCompleted)
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(Complete));
        };
    }

    internal static Task PlaySetupAsync(Grid host, FrameworkElement page, SetupFinishVisual button)
    {
        if (!CanPlay(host) || button.ActualWidth <= 0 || PresentationSource.FromVisual(button) == null)
            return Task.CompletedTask;
        Stop(host);
        var pivot = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), host);
        return new GlassSuccessEffect(host, pivot, button, page).Play(TimeSpan.FromMilliseconds(SetupDuration - 600));
    }

    private Rect resultBounds;
    private FrameworkElement? resultTarget;
    private double resultRadius;
    private TranslateTransform? resultLight;

    internal static Task PlayOcrAsync(Grid host, FrameworkElement from, double cornerRadius = 9)
    {
        if (!CanPlay(host) || !from.IsVisible) return Task.CompletedTask;
        Stop(host);
        var effect = new GlassSuccessEffect(host, null)
        {
            resultTarget = from, resultRadius = cornerRadius
        };
        return effect.PlayResult();
    }

    private static bool CanPlay(Grid host) => Motion.Enabled && host.IsLoaded && host.IsVisible;

    internal static void Stop(Grid host) => host.Children.OfType<GlassSuccessEffect>().LastOrDefault()?.Complete();

    private Task PlayResult()
    {
        // The glint sweeps once across the result, entering and leaving entirely
        // outside its bounds. No transforms or opacity changes on the text itself.
        var duration = TimeSpan.FromMilliseconds(640);
        resultLight = new TranslateTransform(-.27, 0);
        var sweep = new DoubleAnimationUsingKeyFrames { Duration = duration };
        sweep.KeyFrames.Add(new LinearDoubleKeyFrame(-.27, TimeSpan.Zero));
        sweep.KeyFrames.Add(new SplineDoubleKeyFrame(1.72, duration, new KeySpline(.20, .21, .62, .71)));
        sweep.Completed += (_, _) => Complete();
        resultLight.BeginAnimation(TranslateTransform.XProperty, sweep);
        host.Children.Add(this);
        host.SizeChanged += HostResized;
        return completion.Task;
    }

    private Task Play(TimeSpan duration)
    {
        host.Children.Add(this);
        host.SizeChanged += HostResized;
        DoubleAnimationBase animation = new DoubleAnimation(0, 1, duration);
        if (finishVisual != null)
        {
            // Compress only the opening hold. The impact, lens and rebound retain their original timing.
            var timeline = new DoubleAnimationUsingKeyFrames { Duration = duration };
            timeline.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            timeline.KeyFrames.Add(new LinearDoubleKeyFrame(1500 / SetupDuration, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900))));
            timeline.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(duration)));
            animation = timeline;
        }
        animation.Completed += (_, _) => Complete();
        BeginAnimation(ProgressProperty, animation);
        return completion.Task;
    }

    private void HostResized(object sender, SizeChangedEventArgs e) => Complete();

    private void Complete()
    {
        if (!completion.TrySetResult()) return;
        resultLight?.BeginAnimation(TranslateTransform.XProperty, null);
        resultTarget = null;
        BeginAnimation(ProgressProperty, null);
        host.SizeChanged -= HostResized;
        if (finishVisual != null) finishVisual.Opacity = previousOpacity;
        host.Children.Remove(this);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var view = new Rect(RenderSize);
        if (view.Width < 2 || view.Height < 2) return;
        if (finishVisual == null)
        {
            DrawResult(dc);
            return;
        }
        if (origin is not { } pivot) return;
        double progress = (double)GetValue(ProgressProperty);
        double time = progress * SetupDuration;
        double after = time - Impact;
        double pull = Math.Clamp(time / 1500, 0, 1);
        double gather = 1.35 * pull * (1 - Math.Pow(1 - pull, 3)) + .45 * Ramp(1500, Impact, time);
        gather *= Math.Pow(Math.Clamp(1 - after / 240, 0, 1), 2);
        double x = Math.Max(pivot.X, view.Right - pivot.X), y = Math.Max(pivot.Y, view.Bottom - pivot.Y);
        double range = Math.Sqrt(x * x + y * y);
        double unit = Math.Clamp(Math.Min(view.Width, view.Height) / 660, .68, 1.65);
        double front = (range + 210 * unit) * Travel.GetSplineProgress(Math.Clamp(after / 2900, 0, 1));
        if (gather > 0 || (front > 0 && front < range + 175 * unit)) lens?.Draw(dc, view, gather, front);
        if (after > 0) DrawSetupWave(dc, view, pivot, front, unit, after);
        finishVisual.Draw(dc, pivot, progress);
    }

    private static void DrawSetupWave(DrawingContext dc, Rect view, Point pivot, double front, double unit, double after)
    {
        double radius = front + 78 * unit;
        var color = new RadialGradientBrush();
        void At(double offset, byte alpha, byte r, byte g, byte b)
        {
            double stop = (front + offset * unit) / radius;
            if (stop >= 0) color.GradientStops.Add(new GradientStop(Color.FromArgb(alpha, r, g, b), stop));
        }
        At(-235, 0, 9, 68, 237);
        At(-196, 8, 8, 70, 235);
        At(-144, 40, 10, 93, 248);
        At(-98, 86, 13, 121, 255);
        At(-57, 134, 27, 159, 255);
        At(-27, 163, 83, 201, 255);
        At(-6, 177, 174, 231, 255);
        At(6, 165, 223, 246, 255);
        At(18, 110, 178, 221, 255);
        At(34, 50, 95, 163, 246);
        At(53, 14, 53, 104, 210);
        At(78, 0, 20, 72, 179);
        dc.PushOpacity(Ramp(0, 72, after) * (1 - Ramp(665, 1160, after)));
        dc.DrawEllipse(color, null, pivot, radius, radius);
        foreach (var sparkle in Particles)
        {
            double distance = front - unit * (9 + 156 * sparkle.Trail);
            if (distance <= 12) continue;
            double angle = sparkle.Angle;
            var point = pivot + new Vector(Math.Cos(angle) * distance, Math.Sin(angle) * distance);
            if (!view.Contains(point)) continue;
            double flicker = .66 + .33 * Math.Sin(angle * 19 + after * .014);
            double size = (.3 + sparkle.Size * .6) * unit;
            dc.PushOpacity(flicker);
            dc.DrawEllipse(BlueDust, null, point, size, size);
            dc.Pop();
        }
        dc.Pop();
    }

    // Only the leading arc of this large, off-centre reflection crosses the panel.
    // Its graphite shoulder carries the motion on white paper, its crest on dark.
    private static readonly GradientStopCollection ResultSilver = Freeze(new GradientStopCollection
    {
        new(Color.FromArgb(0, 65, 77, 95), .57), new(Color.FromArgb(38, 65, 77, 95), .65),
        new(Color.FromArgb(139, 57, 69, 85), .721), new(Color.FromArgb(176, 108, 121, 142), .76),
        new(Color.FromArgb(218, 210, 221, 235), .802), new(Colors.White, .825),
        new(Color.FromArgb(171, 236, 243, 251), .86), new(Color.FromArgb(50, 201, 212, 225), .918),
        new(Color.FromArgb(0, 178, 191, 208), 1)
    });

    private void DrawResult(DrawingContext dc)
    {
        // A newly revealed translation may only be measured on this first render.
        // Keep the full fitted bounds even if part of the picture is panned offscreen.
        if (resultTarget is { IsVisible: true } target && (target == host || host.IsAncestorOf(target)))
        {
            resultBounds = target.TransformToVisual(this).TransformBounds(new Rect(target.RenderSize));
            if (target.ActualWidth > 0) resultRadius *= resultBounds.Width / target.ActualWidth;
            resultTarget = null;
        }
        if (resultBounds.Width < 24 || resultBounds.Height < 24 || resultLight == null) return;

        RadialGradientBrush Reflection(double opacity) => new(ResultSilver)
        {
            Center = new Point(-1.22, .025), GradientOrigin = new Point(-1.22, .025),
            RadiusX = 1.48, RadiusY = 2.2, RelativeTransform = resultLight, Opacity = opacity
        };
        dc.DrawRoundedRectangle(Reflection(.125), null, resultBounds, resultRadius, resultRadius);
        var edge = resultBounds;
        edge.Inflate(-1, -1);
        double radius = Math.Max(0, resultRadius - 1);
        dc.DrawRoundedRectangle(null, new Pen(Reflection(.9), 2), edge, radius, radius);
    }

    private static Particle[] MakeParticles()
    {
        var random = new Random(87);
        return Enumerable.Range(0, 100).Select(_ => new Particle(random.NextDouble() * 2 * Math.PI,
            .04 + random.NextDouble() * .96, .4 + random.NextDouble() * 1.15)).ToArray();
    }

    private readonly record struct Particle(double Angle, double Trail, double Size);

    internal static double Ramp(double start, double end, double value)
    {
        double t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static T Freeze<T>(T resource) where T : Freezable
    {
        resource.Freeze();
        return resource;
    }
}
