using System.Windows;
using System.Windows.Media;

namespace Frostsill.Windows.Toys;

public static partial class ToyRenderer
{
    // Snowball
    private static readonly RadialGradientBrush SnowballBrush = Freeze(new RadialGradientBrush(new GradientStopCollection
    {
        new(Color.FromRgb(255, 255, 255), 0), new(Color.FromRgb(246, 250, 254), 0.55), new(Color.FromRgb(196, 214, 236), 1)
    }) { GradientOrigin = new Point(0.36, 0.28), Center = new Point(0.46, 0.44), RadiusX = 0.6, RadiusY = 0.6 });
    private static readonly SolidColorBrush DimpleBrush = Solid(178, 200, 226, 120);
    private static readonly Pen SnowRimPen = FreezePen(Color.FromArgb(150, 122, 152, 188), 1.0);

    // Snowman
    private static readonly LinearGradientBrush FlowerpotBrush = Freeze(VerticalGradient(Color.FromRgb(222, 132, 92), Color.FromRgb(178, 88, 62)));
    private static readonly SolidColorBrush PlumBrush = Solid(134, 78, 148);
    private static readonly SolidColorBrush ConeBrush = Solid(150, 100, 66);
    private static readonly SolidColorBrush AcornBrush = Solid(142, 96, 60);
    private static readonly SolidColorBrush TinBrush = Solid(150, 170, 192);
    private static readonly SolidColorBrush MittenBrush = Solid(44, 150, 158);
    private static readonly Pen ConePen = FreezePen(Color.FromArgb(200, 92, 58, 38), 0.9);
    private static readonly Pen StemPen = FreezePen(Color.FromRgb(74, 142, 96), 1.8);
    private static readonly Pen SmilePen = FreezePen(Color.FromRgb(46, 58, 78), 1.5);
    private static readonly Geometry ManSmile = Shape("M -6,-48 C -4,-43.5 4,-43.5 6,-48");
    private static readonly Geometry ManMittenLeft = Shape("M -22,-31 C -31,-37 -38,-33 -35,-26 C -32,-19 -24,-21 -21,-25 Z");
    private static readonly Geometry ManMittenRight = Shape("M 22,-31 C 31,-37 38,-33 35,-26 C 32,-19 24,-21 21,-25 Z");
    private static readonly Geometry PotHat = Shape("M -10,-86 L 10,-86 L 13.5,-72 L -13.5,-72 Z");
    private static readonly Geometry PotLeaves = Shape("M 0,-86 C -8,-88 -10,-93 -8,-95 C -3,-94 0,-91 0,-86 Z M 0,-86 C 6,-87 9,-91 8,-94 C 3,-93 0,-90 0,-86 Z");
    private static readonly Geometry AcornHat = Shape("M -17,-64 C -18,-82 18,-82 17,-64 C 10,-68 -10,-68 -17,-64 Z");
    private static readonly Geometry AcornScales = Shape("M -12,-70 L -8,-66 L -4,-71 L 0,-67 L 4,-71 L 8,-66 L 12,-70 M -8,-75 L -4,-72 L 0,-76 L 4,-72 L 8,-75");
    private static readonly Geometry FunnelHat = Shape("M -14,-67 L -3,-80 L -3,-91 L 3,-91 L 3,-80 L 14,-67 C 6,-64 -6,-64 -14,-67 Z");
    private static readonly Geometry BlanketShawl = Shape("M -20,-42 C -10,-35 10,-35 20,-42 L 23,-31 C 10,-23 -10,-23 -23,-31 Z");
    private static readonly Geometry ManBow = Shape("M 0,-38 L -11,-44 L -11,-32 Z M 0,-38 L 11,-44 L 11,-32 Z");

    private static void DrawSnowball(DrawingContext dc, float roll)
    {
        dc.DrawEllipse(SnowballBrush, SnowRimPen, new Point(0, -17), 16.6, 16.6);
        // Finger marks turn with the ball so it can be seen to roll. The light stays where it is.
        dc.PushTransform(FreezeFrame(new MatrixTransform(RotateAndMove(roll, 0, -17))));
        dc.DrawEllipse(DimpleBrush, null, new Point(-6, 5), 3.6, 2.4);
        dc.DrawEllipse(DimpleBrush, null, new Point(7, 1.5), 2.6, 3.4);
        dc.DrawEllipse(DimpleBrush, null, new Point(0.5, -8), 3.0, 1.9);
        dc.DrawEllipse(DimpleBrush, null, new Point(3, 10), 2.0, 1.4);
        dc.Pop();
        dc.DrawEllipse(ShineBrush, null, new Point(-6, -24), 4.2, 2.8);
    }

    // Two snowballs high, with things found around a garden shed.
    private static void DrawSnowman(DrawingContext dc, int style, bool blinking)
    {
        dc.DrawGeometry(style == 2 ? CoralBrush : MittenBrush, SoftPen, ManMittenLeft);
        dc.DrawGeometry(style == 2 ? CoralBrush : MittenBrush, SoftPen, ManMittenRight);
        dc.DrawEllipse(SnowballBrush, SnowRimPen, new Point(0, -21), 26, 22);
        for (var i = 0; i < 2; i++)
        {
            dc.DrawEllipse(ConeBrush, ConePen, new Point(0, -21 + i * 9), 2.7, 2.7);
            dc.DrawEllipse(ShineBrush, null, new Point(-0.8, -21.9 + i * 9), 0.8, 0.8);
        }
        dc.DrawEllipse(SnowballBrush, SnowRimPen, new Point(0, -54), 18.5, 17.5);

        DrawManEye(dc, -7, blinking);
        DrawManEye(dc, 7, blinking);
        dc.DrawEllipse(BlushBrush, null, new Point(-11.5, -50), 3.2, 2);
        dc.DrawEllipse(BlushBrush, null, new Point(11.5, -50), 3.2, 2);
        dc.DrawGeometry(null, SmilePen, ManSmile);
        // A little fir cone for a nose.
        dc.DrawEllipse(ConeBrush, ConePen, new Point(0, -52.5), 3.0, 4.0);
        dc.DrawLine(ConePen, new Point(-2.4, -53.8), new Point(2.4, -53.8));
        dc.DrawLine(ConePen, new Point(-2.6, -51.4), new Point(2.6, -51.4));

        switch (style)
        {
            case 1:
                dc.DrawGeometry(MustardBrush, SoftPen, ManBow);
                dc.DrawEllipse(MustardBrush, SoftPen, new Point(0, -38), 2.8, 2.8);
                dc.DrawGeometry(AcornBrush, OutlinePen, AcornHat);
                dc.DrawGeometry(null, ConePen, AcornScales);
                dc.DrawLine(HandleStem, new Point(0, -77.5), new Point(2, -84));
                break;
            case 2:
                dc.DrawGeometry(CreamBrush, SoftPen, BlanketShawl);
                for (var i = -1; i <= 1; i++)
                    dc.DrawEllipse(CoralBrush, null, new Point(i * 11, -31 + (i == 0 ? 0.8 : -1)), 2.2, 2.2);
                dc.DrawGeometry(TinBrush, OutlinePen, FunnelHat);
                dc.DrawLine(CreamPen, new Point(-7, -70), new Point(-1.5, -78));
                break;
            case 3:
                // Fern fronds tucked behind a woven band.
                dc.DrawRoundedRectangle(PlumBrush, SoftPen, new Rect(-18, -69, 36, 6), 3, 3);
                for (var i = -2; i <= 2; i++)
                    dc.DrawLine(StemPen, new Point(i * 5, -69), new Point(i * 8, -80 - (2 - Math.Abs(i)) * 5));
                dc.DrawEllipse(CoralBrush, null, new Point(-9, -66), 2.4, 2.4);
                dc.DrawEllipse(MustardBrush, null, new Point(9, -66), 2.4, 2.4);
                break;
            default:
                dc.DrawGeometry(PlumBrush, SoftPen, BlanketShawl);
                dc.DrawLine(CreamPen, new Point(-12, -37), new Point(-14, -29));
                dc.DrawLine(CreamPen, new Point(0, -36), new Point(0, -26.5));
                dc.DrawLine(CreamPen, new Point(12, -37), new Point(14, -29));
                dc.DrawGeometry(LeafBrush, SoftPen, PotLeaves);
                dc.DrawGeometry(FlowerpotBrush, OutlinePen, PotHat);
                dc.DrawRoundedRectangle(FlowerpotBrush, OutlinePen, new Rect(-16.5, -73.5, 33, 6), 1.5, 1.5);
                break;
        }
    }

    private static readonly Pen HandleStem = FreezePen(Color.FromRgb(104, 70, 46), 2.4);

    private static void DrawManEye(DrawingContext dc, double x, bool closed)
    {
        if (closed) dc.DrawLine(SmilePen, new Point(x - 2.6, -57), new Point(x + 2.6, -57));
        else DrawEye(dc, x, -57, 2.5);
    }
}
