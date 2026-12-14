using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DesktopTools.Localization;
using static DesktopTools.UI.GlassSuccessEffect;

namespace DesktopTools.UI;

/// <summary>One keyboard-accessible action, painted separately from the page that bends beneath it.</summary>
internal sealed class SetupFinishVisual : FrameworkElement
{
    internal const double DropletSize = 48;
    private const double R = DropletSize / 2;
    private static readonly Brush Porcelain = Freeze(new LinearGradientBrush(Color.FromRgb(255, 255, 255), Color.FromRgb(216, 225, 238), 90));
    private static readonly Brush Graphite = Freeze(new SolidColorBrush(Color.FromRgb(24, 35, 54)));
    private static readonly Pen Silhouette = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(95, 116, 144, 182)), 1));
    private static readonly Brush Glass = Freeze(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromRgb(62, 163, 255), 0), new(Color.FromRgb(20, 121, 251), .19),
        new(Color.FromRgb(0, 98, 239), .67), new(Color.FromRgb(25, 136, 255), 1)
    }, 90));
    private static readonly Pen Edge = Freeze(new Pen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(245, 204, 244, 255), 0), new(Color.FromArgb(90, 97, 191, 255), .32),
        new(Color.FromArgb(48, 47, 134, 255), .61), new(Color.FromArgb(202, 143, 225, 255), 1)
    }, 90), 1.15));
    private static readonly Brush Bloom = Freeze(new RadialGradientBrush(
        Color.FromArgb(135, 0, 128, 255), Color.FromArgb(0, 0, 99, 255)));
    private static readonly Brush Flare = Freeze(new RadialGradientBrush(
        Color.FromArgb(225, 142, 255, 255), Color.FromArgb(0, 0, 176, 255))
    {
        Center = new Point(.72, 1.1), GradientOrigin = new Point(.72, 1.1), RadiusX = .72, RadiusY = 1.35
    });
    private static readonly Pen Ink = Freeze(new Pen(Brushes.White, 2.15)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
    });
    private static readonly KeySpline MergeCurve = Freeze(new KeySpline(.2, .8, .2, 1));
    private static readonly Geometry Mark = Freeze(Geometry.Parse("M0,0 H12 V3.5 H3.5 V12 H0 Z M16,16 H4 V12.5 H12.5 V4 H16 Z M6.25,6.25 H9.75 V9.75 H6.25 Z"));
    private FormattedText? idle;
    private FormattedText pending = null!, success = null!;
    private bool focused;
    internal SetupFinishVisual() => IsHitTestVisible = false;
    internal void SetKeyboardFocus(bool value) { focused = value; InvalidateVisual(); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var face = new Typeface(TryFindResource("BodyFont") as FontFamily ?? new FontFamily("Segoe UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        Brush ink = SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : Brushes.White;
        FormattedText Text(string text) => new(text, L.Culture, FlowDirection.LeftToRight, face, 15, ink, dpi);
        idle = new FormattedText(L.T("Open DesktopTools"), L.Culture, FlowDirection.LeftToRight, face, 15,
            SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : Graphite, dpi);
        pending = Text(L.T("Opening…"));
        success = Text(L.T("Done"));
        return new Size(Math.Ceiling(idle.Width) + 108, DropletSize);
    }

    protected override void OnRender(DrawingContext dc) => Draw(dc, new Point(ActualWidth / 2, ActualHeight / 2), 0);

    internal void Draw(DrawingContext dc, Point center, double progress)
    {
        if (idle == null) return;
        double t = progress * SetupDuration;
        double after = t - Impact;
        // Let the idle label leave before either edge crosses its glyphs.
        double merge = Ramp(45, 390, t);
        double done = Ramp(40, 350, after);
        double width = ActualWidth + (pending.Width + 74 - ActualWidth) * merge
            + (Math.Max(64, success.Width) - pending.Width) * done;
        double pulse = after <= 0 ? 0 : Ramp(0, 155, after) * (1 - Ramp(650, 1140, after));
        double squeeze = (.145 * Ramp(100, 1500, t) + .035 * Ramp(1500, Impact, t)) * (1 - Ramp(0, 215, after));
        // The lens end moves first. A delayed, softer return travels back from the
        // opposite end. Keep the ripple on the silhouette, not on the lettering.
        double right = Bounce(t - 45, 205) + Bounce(after, 235);
        double left = Bounce(t - 140, 225) + Bounce(after - 75, 265);
        double flex = (left + right) * .5;
        double sx = 1 - squeeze + .052 * pulse - .039 * flex;
        double sy = 1 - .82 * squeeze + .032 * pulse + .035 * flex;
        dc.PushTransform(new ScaleTransform(sx, sy, center.X, center.Y));
        dc.PushTransform(new TranslateTransform(center.X - width / 2, center.Y));
        var icon = new Point(width - R - merge * 3 - 1.4 * right, .75 * right);
        bool contrast = SystemParameters.HighContrast;
        var geometry = Skin(0, width, R, 15 + merge * 9, left, right);
        if (!contrast)
        {
            dc.PushOpacity(.10 + .32 * merge + .55 * pulse);
            dc.DrawEllipse(Bloom, null, new Point(width / 2, 7), width * .73, 42 + pulse * 17);
            dc.Pop();
        }
        if (merge < 1 || contrast)
        {
            dc.PushOpacity(contrast ? 1 : 1 - Ramp(245, 330, t));
            dc.DrawGeometry(contrast ? SystemColors.HighlightBrush : Porcelain, contrast ? null : Silhouette, geometry);
            dc.Pop();
            if (focused && t == 0)
                dc.DrawRoundedRectangle(null, new Pen(contrast ? SystemColors.HighlightTextBrush : Silhouette.Brush, 1.5),
                    new Rect(-3, -27, width + 6, 54), 18, 18);
        }
        if (!contrast)
        {
            // Blue glass flows from the inset lens, stretching to meet the left
            // edge while the white housing contracts around the new label.
            double fill = Ramp(80, 330, t);
            double radius = 17 + 7 * fill;
            var liquid = fill == 1 && merge == 1 ? geometry :
                Skin((width - 41) * (1 - fill), width - 7 * (1 - fill), radius, radius, left * fill, right);
            dc.DrawGeometry(Glass, Edge, liquid);
            if (merge > 0)
            {
                dc.PushOpacity(.25 * merge + .7 * pulse);
                dc.DrawGeometry(Flare, null, liquid);
                dc.Pop();
            }
        }
        if (merge < 1)
        {
            dc.PushClip(geometry);
            dc.PushOpacity(1 - Ramp(0, 115, t));
            dc.PushTransform(new TranslateTransform(17, -8));
            dc.DrawGeometry(contrast ? SystemColors.HighlightTextBrush : Graphite, null, Mark);
            dc.Pop();
            dc.DrawText(idle, new Point(43, -idle.Height / 2));
            dc.Pop();
            dc.Pop();
            dc.PushOpacity(1 - Ramp(80, 190, t));
            var pen = contrast ? new Pen(SystemColors.HighlightTextBrush, 2) : Ink;
            dc.DrawLine(pen, icon + new Vector(-8, 0), icon + new Vector(6, 0));
            dc.DrawLine(pen, icon + new Vector(0, -6), icon + new Vector(6, 0));
            dc.DrawLine(pen, icon + new Vector(0, 6), icon + new Vector(6, 0));
            dc.Pop();
        }
        if (t > 0 && after < 120)
        {
            dc.PushOpacity(1 - Ramp(0, 120, after));
            if (t > 210) DrawLabel(dc, pending, t - 210, width);
            dc.PushOpacity(Ramp(105, 235, t));
            double angle = t * Math.PI / 425;
            Point At(double a) => icon + new Vector(Math.Cos(a) * 7.7, Math.Sin(a) * 7.7);
            var arc = new StreamGeometry();
            using (var ctx = arc.Open())
            {
                ctx.BeginFigure(At(angle), false, false);
                ctx.ArcTo(At(angle + Math.PI * 1.56), new Size(7.7, 7.7), 0, true, SweepDirection.Clockwise, true, true);
            }
            dc.DrawGeometry(null, Ink, arc);
            dc.Pop();
            dc.Pop();
        }
        if (after > 0)
        {
            DrawLabel(dc, success, after - 52, width);
            double k = Ramp(45, 540, after);
            var start = icon + new Vector(-7, .5);
            var knee = icon + new Vector(-1.8, 5.5);
            var end = icon + new Vector(7, -6);
            if (k > 0) dc.DrawLine(Ink, start, start + (knee - start) * Math.Min(1, k * 3));
            if (k > 1d / 3) dc.DrawLine(Ink, knee, knee + (end - knee) * ((k * 3 - 1) / 2));
        }
        dc.Pop();
        dc.Pop();
    }

    // One yielding lobe and one much smaller rebound. Both start and end at
    // rest, so a dropped frame cannot leave an oscillator or timer running.
    private static double Bounce(double time, double duration)
    {
        double k = time / duration;
        if (k <= 0 || k >= 2.2) return 0;
        return Ramp(0, .56, k) - 1.32 * Ramp(.56, 1.36, k) + .32 * Ramp(1.36, 2.2, k);
    }

    private static Geometry Skin(double x0, double x1, double half, double radius, double left, double right)
    {
        if (left == 0 && right == 0)
            return new RectangleGeometry(new Rect(x0, -half, x1 - x0, 2 * half), radius, radius);
        // Four independent shoulders with shared tangents. The leading corner
        // swells as the opposite side gives way; the long edges bow between them.
        const double arc = .55228475;
        double l = x0 - 1.65 * left, r = x1 + 1.65 * right;
        double cap = Math.Min(radius, (r - l) / 2);
        double tl = -half - 2.65 * left + .65 * right, bl = half + 1.85 * left - .45 * right;
        double tr = -half - 1.85 * right + .45 * left, br = half + 2.65 * right - .65 * left;
        double a = Math.Min(cap + 1.2 * left, (bl - tl) / 2);
        double b = Math.Min(cap + 1.2 * right, (br - tr) / 2);
        double span = (r - l - 2 * cap) * .4;
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(new Point(l + cap, tl), true, true);
            c.BezierTo(new(l + cap + span, tl), new(r - cap - span, tr), new(r - cap, tr), true, true);
            c.BezierTo(new(r - cap * (1 - arc), tr), new(r, tr + b * (1 - arc)), new(r, tr + b), true, true);
            c.LineTo(new(r, br - b), true, true);
            c.BezierTo(new(r, br - b * (1 - arc)), new(r - cap * (1 - arc), br), new(r - cap, br), true, true);
            c.BezierTo(new(r - cap - span, br), new(l + cap + span, bl), new(l + cap, bl), true, true);
            c.BezierTo(new(l + cap * (1 - arc), bl), new(l, bl - a * (1 - arc)), new(l, bl - a), true, true);
            c.LineTo(new(l, tl + a), true, true);
            c.BezierTo(new(l, tl + a * (1 - arc)), new(l + cap * (1 - arc), tl), new(l + cap, tl), true, true);
        }
        return path;
    }

    private static void DrawLabel(DrawingContext dc, FormattedText label, double elapsed, double width)
    {
        if (elapsed <= 0) return;
        double k = MergeCurve.GetSplineProgress(Math.Min(1, elapsed / 215));
        dc.PushOpacity(k);
        dc.DrawText(label, new Point((width - 24 - label.Width) / 2, -label.Height / 2 + 4 * (1 - k)));
        dc.Pop();
    }
}
