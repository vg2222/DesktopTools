using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DesktopTools.UI;

internal enum ScanTask { Read, Privacy, Cutout, Translate }

/// <summary>Analysis progress confined to the image perimeter; the pixels stay unobscured.</summary>
public sealed class ScanOverlay : Grid
{
    private readonly MatrixTransform lead = new(), echo = new();
    private static readonly Brush Track = GlassSuccessEffect.Freeze(new SolidColorBrush(Color.FromArgb(108, 192, 198, 208)));
    // The white glint and the darker shoulder stay visible over both paper and photos.
    private static readonly GradientStopCollection Silver = GlassSuccessEffect.Freeze(new GradientStopCollection
    {
        new(Colors.White, 0), new(Color.FromRgb(249, 253, 255), .095),
        new(Color.FromArgb(245, 215, 226, 238), .22), new(Color.FromArgb(210, 115, 129, 149), .42),
        new(Color.FromArgb(125, 68, 79, 96), .59), new(Color.FromArgb(40, 100, 114, 132), .78),
        new(Color.FromArgb(0, 140, 153, 170), 1)
    });
    internal static readonly TimeSpan SweepDuration = TimeSpan.FromMilliseconds(3600);
    private double corner, stroke, phase;
    private long started;
    private Grid? resultHost;
    private int revision;
    private bool scanning;

    public ScanOverlay()
    {
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
        Opacity = 0;
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && !scanning && Visibility == Visibility.Visible)
            {
                // Reset removes the result visual from our parent. WPF is still
                // walking that parent's children while it propagates visibility.
                int current = revision;
                Dispatcher.InvokeAsync(() => { if (current == revision && !IsVisible) Reset(); });
            }
            else UpdateLight();
        };
        Unloaded += (_, _) => Reset();
    }

    internal void UpdateLight()
    {
        if (!Motion.Enabled)
        {
            StopResult();
            if (scanning)
            {
                BeginAnimation(OpacityProperty, null);
                Opacity = 1;
            }
            else if (IsVisible) HideRim();
        }
        if (!IsVisible || !Motion.Enabled)
        {
            lead.BeginAnimation(MatrixTransform.MatrixProperty, null);
            echo.BeginAnimation(MatrixTransform.MatrixProperty, null);
            if (IsVisible) InvalidateVisual();
        }
        else if (scanning && !lead.HasAnimatedProperties) InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var bounds = new Rect(RenderSize);
        double shorter = Math.Min(bounds.Width, bounds.Height);
        if (shorter <= stroke || stroke <= 0) return;
        double radius = Math.Min(corner, shorter / 2);
        var rim = bounds;
        rim.Inflate(-stroke / 2, -stroke / 2);
        double r = Math.Max(0, radius - stroke / 2);
        dc.DrawRoundedRectangle(null, new Pen(SystemParameters.HighContrast ? SystemColors.HighlightBrush : Track, stroke), rim, r, r);
        if (!Motion.Enabled || !IsVisible || (!scanning && !lead.HasAnimatedProperties)) return;

        // A path clock follows real arc length, including the corners. The drawing
        // and pens stay put. Only the two shared brush transforms travel each frame.
        var path = PathGeometry.CreateFromGeometry(new RectangleGeometry(rim, r, r));
        path.Freeze();
        var elapsed = Stopwatch.GetElapsedTime(started);
        double reach = Math.Min(shorter * .86, (bounds.Width + bounds.Height) * .265);
        Highlight(lead, phase, reach, 1);
        Highlight(echo, phase + .465, reach * .74, .82);

        void Highlight(MatrixTransform light, double offset, double length, double strength)
        {
            var clock = new MatrixAnimationUsingPath
            {
                PathGeometry = path, Duration = SweepDuration,
                RepeatBehavior = RepeatBehavior.Forever
            }.CreateClock();
            light.ApplyAnimationClock(MatrixTransform.MatrixProperty, clock);
            // Preserve the phase when WPF rebuilds the drawing on resize.
            clock.Controller!.SeekAlignedToLastTick(elapsed + SweepDuration * offset, TimeSeekOrigin.BeginTime);
            void Stroke(double width, double opacity)
            {
                if (width >= shorter / 2) return;
                var brush = new RadialGradientBrush(Silver)
                {
                    MappingMode = BrushMappingMode.Absolute, Center = new Point(), GradientOrigin = new Point(),
                    RadiusX = length, RadiusY = length, Transform = light, Opacity = opacity * strength
                };
                var frame = bounds;
                frame.Inflate(-width / 2, -width / 2);
                double curve = Math.Max(0, radius - width / 2);
                dc.DrawRoundedRectangle(null, new Pen(brush, width), frame, curve, curve);
            }
            // Overlapping translucent strokes approximate the inward light falloff
            // without a blur shader, a full-image opacity mask or a bitmap copy.
            Stroke(stroke * 8, .016);
            Stroke(stroke * 5.7, .027);
            Stroke(stroke * 4, .041);
            Stroke(stroke * 2.8, .066);
            Stroke(stroke * 1.95, .105);
            Stroke(stroke * 1.42, .17);
            Stroke(stroke, 1);
        }
    }

    public void Start(double width, double height, double cornerRadius) =>
        Start(width, height, cornerRadius, ScanTask.Read);

    internal void Start(double width, double height, double cornerRadius, ScanTask task)
    {
        double thickness = Math.Clamp(Math.Min(width, height) * .003, 2, 5);
        StartRim(cornerRadius, thickness, task);
        Clip = new RectangleGeometry(new Rect(0, 0, width, height), cornerRadius, cornerRadius);
    }

    // Stretch to the workspace's actual result slot, including on resize or DPI changes.
    internal void StartRim(double cornerRadius = 9, double thickness = 1.5, ScanTask task = ScanTask.Read)
    {
        revision++;
        StopResult();
        Clip = null;
        corner = cornerRadius;
        stroke = thickness;
        if (!lead.HasAnimatedProperties)
        {
            started = Stopwatch.GetTimestamp();
            phase = task is ScanTask.Translate or ScanTask.Cutout ? .225 : .04;
        }
        scanning = true;
        Visibility = Visibility.Visible;
        InvalidateVisual();
        FadeTo(1, Motion.HoverDuration, Motion.Out);
    }

    internal void Complete(Grid host, FrameworkElement result)
    {
        if (!scanning) return;
        if (!Motion.Enabled || !IsVisible || !result.IsVisible) { Reset(); return; }
        resultHost = host;
        _ = GlassSuccessEffect.PlayOcrAsync(host, result, corner);
        Fade(Motion.PaletteDuration, Motion.InOut);
    }

    public void Stop() => Fade(Motion.HoverDuration, Motion.Out);

    private void Fade(TimeSpan duration, IEasingFunction curve)
    {
        if (!scanning) return;
        scanning = false;
        revision++;
        FadeTo(0, duration, curve);
    }

    private void FadeTo(double value, TimeSpan duration, IEasingFunction curve)
    {
        double from = Opacity;
        BeginAnimation(OpacityProperty, null);
        Opacity = value;
        if (!Motion.Enabled || !IsVisible || Math.Abs(from - value) < .001)
        {
            if (value == 0) HideRim();
            return;
        }
        int current = revision;
        var fade = Motion.Tween(from, value, duration, curve);
        if (value == 0) fade.Completed += (_, _) => { if (revision == current) HideRim(); };
        Motion.StartAtCurrentFrame(this, OpacityProperty, fade);
    }

    internal void Reset()
    {
        StopResult();
        HideRim();
    }

    private void StopResult()
    {
        if (resultHost != null) GlassSuccessEffect.Stop(resultHost);
        resultHost = null;
    }

    private void HideRim()
    {
        scanning = false;
        revision++;
        BeginAnimation(OpacityProperty, null);
        Opacity = 0;
        Visibility = Visibility.Collapsed;
        UpdateLight();
    }
}
