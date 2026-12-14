using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopTools.UI;

/// <summary>Paint a shape inside the existing layout slot, keeping hit targets and measurements stable.</summary>
public sealed class ContourBorder : Border
{
    public static readonly DependencyProperty ProfileProperty = DependencyProperty.RegisterAttached(
        "Profile", typeof(string), typeof(ContourBorder), new FrameworkPropertyMetadata("",
            FrameworkPropertyMetadataOptions.Inherits, (d, _) =>
            {
                if (d is ContourBorder border)
                {
                    border.InvalidateVisual();
                    if (border.Crop) border.UpdateClip();
                }
            }));
    public static void SetProfile(DependencyObject target, string value) => target.SetValue(ProfileProperty, value);
    public static string GetProfile(DependencyObject target) => (string)target.GetValue(ProfileProperty);
    public bool PanelShape { get; set; }
    public bool Crop { get; set; }
    public double Inset { get; set; }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (Crop) UpdateClip();
    }

    private void UpdateClip()
    {
        if (RenderSize.Width > 0 && RenderSize.Height > 0) Clip = Outline(new Rect(RenderSize), 0);
    }

    private Geometry Outline(Rect box, double stroke)
    {
        string profile = GetProfile(this);
        bool panel = PanelShape || TemplatedParent is Button { Tag: "desk-thumbnail" or "capture-tile" };
        double radius = profile switch
        {
            "Squircle" => panel ? 34 : 21,
            "Pill" => panel ? 29 : 999,
            "Soft round" => panel ? 17 : 13,
            _ => CornerRadius.TopLeft
        };
        double r = Math.Clamp(radius - stroke - Inset, 0, Math.Min(box.Width, box.Height) / 2);
        if (profile != "Squircle") return new RectangleGeometry(box, r, r);
        // A longer tangent than a circular quarter arc eases the bend into each straight edge.
        double k = r * .78, l = box.Left, t = box.Top, b = box.Bottom, h = box.Right;
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(new Point(l + r, t), true, true);
            c.LineTo(new Point(h - r, t), true, false);
            c.BezierTo(new Point(h - r + k, t), new Point(h, t + r - k), new Point(h, t + r), true, true);
            c.LineTo(new Point(h, b - r), true, false);
            c.BezierTo(new Point(h, b - r + k), new Point(h - r + k, b), new Point(h - r, b), true, true);
            c.LineTo(new Point(l + r, b), true, false);
            c.BezierTo(new Point(l + r - k, b), new Point(l, b - r + k), new Point(l, b - r), true, true);
            c.LineTo(new Point(l, t + r), true, false);
            c.BezierTo(new Point(l, t + r - k), new Point(l + r - k, t), new Point(l + r, t), true, true);
        }
        path.Freeze();
        return path;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Windows keeps each control's own radius and WPF's normal border rendering.
        if (GetProfile(this) is "" or "Windows" || CornerRadius.TopLeft == 0 || !CornerRadius.Equals(new CornerRadius(CornerRadius.TopLeft)) ||
            BorderThickness != new Thickness(BorderThickness.Left))
        {
            base.OnRender(dc);
            return;
        }
        if (Background == null && BorderBrush == null) return;
        double thickness = BorderBrush == null ? 0 : BorderThickness.Left;
        if (ActualWidth <= thickness || ActualHeight <= thickness) return;
        var bounds = new Rect(RenderSize);
        bounds.Inflate(-thickness / 2, -thickness / 2);
        dc.DrawGeometry(Background, thickness > 0 ? new Pen(BorderBrush, thickness) : null, Outline(bounds, thickness / 2));
    }
}
