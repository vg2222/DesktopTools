using System.Windows;
using System.Windows.Media;

namespace DesktopTools.Extras;

// Unit drawings are shared by every size of snowball. Only the flecks turn
// with the rolling surface. The light stays at the upper left.
internal static class SnowSculpture
{
    private static readonly Brush snow = Snow();
    private static readonly Brush coal = Solid(43, 61, 80);
    private static readonly Brush carrot = Solid(252, 144, 58);
    private static readonly Brush shade = Solid(49, 88, 123, 80);
    private static readonly Brush light = Solid(255, 255, 255, 175);
    private static readonly Drawing grains = Grains();
    private static readonly Drawing pair = Build(2, Brushes.Transparent);
    private static readonly Drawing[] figures =
    [
        Build(3, Solid(195, 59, 67)), Build(3, Solid(30, 138, 139)),
        Build(3, Solid(104, 87, 181)), Build(3, Solid(217, 122, 39))
    ];

    internal static void Draw(DrawingContext dc, double radius, int layers, int scarf, RotateTransform rotation)
    {
        dc.PushTransform(new ScaleTransform(radius, radius));
        if (layers == 1)
        {
            dc.DrawEllipse(snow, null, default, 1, 1);
            dc.PushTransform(rotation);
            dc.DrawDrawing(grains);
            dc.Pop();
        }
        else dc.DrawDrawing(layers == 2 ? pair : figures[scarf]);
        dc.Pop();
    }

    private static Brush Solid(byte r, byte g, byte b, byte a = 255)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Brush Snow()
    {
        var fill = new RadialGradientBrush { GradientOrigin = new Point(.28, .22), Center = new Point(.46, .41),
            RadiusX = .61, RadiusY = .61 };
        fill.GradientStops.Add(new GradientStop(Colors.White, .05));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(230, 244, 252), .55));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(171, 206, 232), .83));
        fill.GradientStops.Add(new GradientStop(Color.FromRgb(117, 163, 201), 1));
        fill.Freeze();
        return fill;
    }

    private static Drawing Grains()
    {
        var layer = new DrawingGroup();
        using (var dc = layer.Open())
        {
            var random = new Random(17);
            for (int i = 0; i < 62; i++)
            {
                double a = random.NextDouble() * Math.Tau, d = Math.Sqrt(random.NextDouble()) * .93;
                double r = .006 + random.NextDouble() * .014;
                dc.DrawEllipse(i % 3 == 0 ? shade : light, null, new Point(Math.Cos(a) * d, Math.Sin(a) * d), r, r * .8);
            }
        }
        layer.Freeze();
        return layer;
    }

    private static Drawing Build(int layers, Brush scarf)
    {
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            if (layers == 3)
            {
                var branch = new Pen(Solid(103, 73, 62), .078) { StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(null, branch, Geometry.Parse(
                    "M-.58,-1.34 L-1.11,-1.55 -1.49,-1.99 M-1.26,-1.72 L-1.56,-1.74 M-1.36,-1.84 L-1.31,-2.14 " +
                    "M.57,-1.38 L1.13,-1.65 1.39,-2.22 M1.24,-1.89 L1.58,-2.02 M1.32,-2.04 L1.23,-2.3"));
            }
            dc.DrawEllipse(snow, null, default, 1, 1);
            dc.DrawDrawing(grains);
            dc.DrawEllipse(shade, null, new Point(.03, -.69), .57, .19);
            dc.DrawEllipse(snow, null, new Point(0, -1.42), .78, .78);
            if (layers == 3)
            {
                dc.DrawEllipse(snow, null, new Point(0, -2.59), .61, .61);
                dc.DrawGeometry(scarf, null, Geometry.Parse(
                    "M-.39,-2.14 Q-.58,-1.76 -.73,-1.34 L-.46,-1.24 Q-.36,-1.64 -.14,-2.04 Z"));
                dc.DrawGeometry(shade, null, Geometry.Parse("M-.43,-2.12 L-.52,-1.81 -.27,-1.74 -.12,-2.04 Z"));
                dc.DrawGeometry(scarf, null, Geometry.Parse(
                    "M-.58,-2.22 Q0,-2.02 .55,-2.23 Q.71,-2.1 .59,-1.98 Q-.04,-1.74 -.59,-1.98 Q-.7,-2.08 -.58,-2.22 Z"));
                for (int i = 0; i < 3; i++)
                    dc.DrawEllipse(coal, null, new Point(.09, -1.64 + i * .33), .07, .07);
                for (int i = -1; i <= 1; i += 2)
                {
                    var eye = new Point(.055 + i * .223, -2.735);
                    dc.DrawEllipse(coal, null, eye, .067, .077);
                    dc.DrawEllipse(light, null, eye + new Vector(-.017, -.026), .018, .018);
                }
                for (int i = -2; i <= 2; i++)
                    dc.DrawEllipse(coal, null, new Point(.05 + i * .104, -2.31 - i * i * .024), .03, .03);
                dc.DrawGeometry(carrot, null, Geometry.Parse("M.04,-2.61 L.56,-2.53 .05,-2.44 Q-.09,-2.53 .04,-2.61 Z"));
            }
        }
        drawing.Freeze();
        return drawing;
    }
}
