using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Frostsill.Windows.Toys;

/// <summary>Draws the dog, cat, penguin, duck and sheep. They all face right.</summary>
public static partial class ToyRenderer
{
    private sealed record Coat(Brush Main, Brush Dark, Brush Light, Pen Leg, Pen Tail);

    private static Coat MakeCoat(Color main, Color dark, Color light) => new(
        Freeze(VerticalGradient(main, dark)), Freeze(new SolidColorBrush(dark)), Freeze(new SolidColorBrush(light)),
        FreezePen(main, 7.5), FreezePen(main, 6));

    private static readonly Coat[] DogCoats =
    [
        MakeCoat(Color.FromRgb(222, 164, 98), Color.FromRgb(176, 114, 60), Color.FromRgb(252, 236, 210)),
        MakeCoat(Color.FromRgb(108, 116, 136), Color.FromRgb(66, 72, 92), Color.FromRgb(240, 244, 250)),
        MakeCoat(Color.FromRgb(142, 92, 68), Color.FromRgb(98, 60, 46), Color.FromRgb(238, 212, 184))
    ];
    private static readonly Coat[] CatCoats =
    [
        MakeCoat(Color.FromRgb(240, 158, 84), Color.FromRgb(204, 112, 48), Color.FromRgb(255, 240, 218)),
        MakeCoat(Color.FromRgb(142, 152, 172), Color.FromRgb(98, 106, 130), Color.FromRgb(240, 244, 250)),
        MakeCoat(Color.FromRgb(74, 74, 96), Color.FromRgb(44, 44, 62), Color.FromRgb(246, 246, 250))
    ];
    private static readonly Pen AnimalLegEdge = FreezePen(Color.FromArgb(150, 28, 42, 62), 9.4);
    private static readonly Pen AnimalTailEdge = FreezePen(Color.FromArgb(150, 28, 42, 62), 7.8);
    private static readonly Pen SheepLegPen = FreezePen(Color.FromRgb(70, 66, 84), 6.5);
    private static readonly SolidColorBrush SheepFaceBrush = Solid(84, 78, 98);
    private static readonly LinearGradientBrush WoolBrush = Freeze(VerticalGradient(Color.FromRgb(255, 251, 242), Color.FromRgb(226, 218, 212)));
    private static readonly SolidColorBrush MouthBrush = Solid(134, 48, 62);
    private static readonly SolidColorBrush TongueBrush = Solid(246, 134, 144);
    private static readonly SolidColorBrush BillBrush = Solid(244, 156, 58);
    private static readonly Pen BillPen = FreezePen(Color.FromRgb(230, 138, 44), 4);
    private static readonly LinearGradientBrush PenguinBrush = Freeze(VerticalGradient(Color.FromRgb(72, 86, 128), Color.FromRgb(40, 48, 80)));
    private static readonly Brush[] DuckBrushes =
    [
        Freeze(VerticalGradient(Color.FromRgb(255, 226, 122), Color.FromRgb(242, 188, 70))),
        Freeze(VerticalGradient(Color.FromRgb(255, 255, 255), Color.FromRgb(222, 230, 240))),
        Freeze(VerticalGradient(Color.FromRgb(196, 160, 124), Color.FromRgb(148, 110, 80)))
    ];
    private static readonly Brush[] KnitBrushes = [CoralBrushFor(238, 112, 96), CoralBrushFor(44, 150, 158), CoralBrushFor(240, 184, 74)];
    private static Brush CoralBrushFor(byte r, byte g, byte b) => Solid(r, g, b);

    private static readonly Geometry HeartShape = Shape("M 0,4 C -9,-3 -6,-10 0,-5.5 C 6,-10 9,-3 0,4 Z");
    private static readonly Geometry DogEar = Shape("M -4,-12 C -15,-14 -20,-2 -15,8 C -11,12 -6,6 -4,-2 Z");
    private static readonly Geometry CatEarNear = Shape("M -12,-7 L -10,-23 L 1,-13 Z");
    private static readonly Geometry CatEarFar = Shape("M 2,-12 L 11,-22 L 12,-6 Z");
    private static readonly Geometry CatEarInner = Shape("M -9.5,-10 L -8.5,-18 L -3,-13 Z");
    private static readonly Geometry DogTail = Shape("M 0,0 C -10,-3 -15,-12 -13,-21");
    private static readonly Geometry CatTail = Shape("M 0,0 C -17,2 -20,-14 -13,-22 C -9,-27 -14,-34 -18,-31");
    private static readonly Geometry CurledTail = Shape("M -26,-8 C -30,2 -8,2 6,-3");
    private static readonly Geometry SittingBody = Shape("M -21,-1 C -28,-16 -14,-36 4,-42 C 16,-40 17,-22 14,-1 Z");
    private static readonly Geometry Fleece = Shape("M -30,-16 C -40,-20 -38,-34 -28,-35 C -28,-46 -14,-50 -8,-43 C -2,-52 13,-50 15,-42 C 26,-44 32,-32 25,-26 C 30,-17 20,-10 12,-13 C 6,-6 -6,-7 -9,-12 C -16,-6 -28,-8 -30,-16 Z");
    private static readonly Geometry FleeceTop = Shape("M -9,-3 C -14,-8 -7,-14 -2,-11 C 3,-15 12,-10 8,-4 C 4,-1 -4,0 -9,-3 Z");
    private static readonly Geometry PenguinBody = Shape("M 0,-68 C 17,-68 21,-52 22,-38 C 25,-14 19,-3 0,-3 C -19,-3 -25,-14 -22,-38 C -21,-52 -17,-68 0,-68 Z");
    private static readonly Geometry PenguinFront = Shape("M 6,-61 C 16,-61 17,-50 17,-38 C 20,-15 14,-6 3,-6 C -10,-6 -13,-20 -9,-36 C -7,-50 -4,-60 6,-61 Z");
    private static readonly Geometry Flipper = Shape("M 0,0 C -8,6 -10,20 -5,27 C 2,22 4,10 0,0 Z");
    private static readonly Geometry DuckBody = Shape("M -31,-26 C -24,-20 -18,-28 -4,-26 C 6,-25 10,-30 20,-24 C 27,-12 16,-4 0,-4 C -17,-4 -27,-12 -31,-26 Z");
    private static readonly Geometry DuckWing = Shape("M -16,-19 C -6,-25 8,-22 9,-15 C 4,-8 -10,-8 -20,-15 Z");
    private static readonly Geometry DuckHat = Shape("M -11,-7 C -10,-20 9,-20 10,-8 Z");

    private static void DrawAnimal(DrawingContext dc, ToyKind kind, int variant, AnimalState state, float stride,
        float phase, bool blinking, bool calling)
    {
        var coat = Math.Abs(variant) % 3;
        var asleep = state == AnimalState.Sleep;
        var closed = blinking || asleep;
        switch (kind)
        {
            case ToyKind.Penguin: DrawPenguin(dc, coat, state, stride, phase, closed, calling); break;
            case ToyKind.Duck: DrawDuck(dc, coat, state, stride, phase, closed, calling); break;
            case ToyKind.Sheep: DrawSheep(dc, coat, state, stride, phase, closed, calling); break;
            default: DrawPet(dc, kind == ToyKind.Cat, coat, state, stride, phase, closed, calling); break;
        }
        if (state != AnimalState.Happy) return;
        var top = kind switch { ToyKind.Penguin => -80, ToyKind.Duck => -64, ToyKind.Sheep => -74, _ => -78 };
        Place(dc, 24 + Math.Sin(phase * 4) * 3, top - Math.Abs(Math.Sin(phase * 2.4)) * 5, 0, () => dc.DrawGeometry(CoralBrush, SoftPen, HeartShape));
    }

    private static void Place(DrawingContext dc, double x, double y, double degrees, Action draw)
    {
        var matrix = Matrix.Identity;
        matrix.Rotate(degrees);
        matrix.Translate(x, y);
        dc.PushTransform(FreezeFrame(new MatrixTransform(matrix)));
        draw();
        dc.Pop();
    }

    private static bool IsMoving(AnimalState state) =>
        state is AnimalState.Walk or AnimalState.Follow or AnimalState.Play or AnimalState.Startled;

    private static void DrawLegs(DrawingContext dc, Pen pen, Brush paw, double hip, double[] xs, float stride, bool moving)
    {
        for (var i = 0; i < xs.Length; i++)
        {
            // Diagonal pairs of legs move together.
            var swing = moving ? stride + (i is 0 or 3 ? 0 : Math.PI) : 0;
            var foot = new Point(xs[i] + (moving ? Math.Sin(swing) * 6.5 : 0), -3.5 - (moving ? Math.Max(0, Math.Cos(swing)) * 4 : 0));
            var top = new Point(xs[i], hip);
            dc.DrawLine(AnimalLegEdge, top, foot);
            dc.DrawLine(pen, top, foot);
            dc.DrawEllipse(paw, null, new Point(foot.X + 1.2, foot.Y + 0.4), 4.6, 3.2);
        }
    }

    private static void DrawPet(DrawingContext dc, bool cat, int variant, AnimalState state, float stride, float phase,
        bool closed, bool calling)
    {
        var coat = (cat ? CatCoats : DogCoats)[variant];
        var moving = IsMoving(state);
        var wag = cat
            ? Math.Sin(phase * 1.8) * 9
            : Math.Sin(phase * (state is AnimalState.Happy or AnimalState.Follow or AnimalState.Play ? 17 : 5)) * (state == AnimalState.Stand ? 8 : 20);
        void Tail(double x, double y) => Place(dc, x, y, wag, () =>
        {
            var shape = cat ? CatTail : DogTail;
            dc.DrawGeometry(null, AnimalTailEdge, shape);
            dc.DrawGeometry(null, coat.Tail, shape);
        });

        if (state == AnimalState.Sleep)
        {
            var breath = Math.Sin(phase * 1.7) * 0.9;
            dc.DrawEllipse(coat.Main, OutlinePen, new Point(-4, -14 - breath * 0.5), 31, 14 + breath);
            if (cat) DrawStripes(dc, coat, -16, -25);
            DrawPetHead(dc, cat, coat, variant, 21, -15, 7, true, false);
            dc.DrawGeometry(null, AnimalTailEdge, CurledTail);
            dc.DrawGeometry(null, coat.Tail, CurledTail);
            return;
        }
        if (state == AnimalState.Sit)
        {
            Tail(-19, -7);
            dc.DrawGeometry(coat.Main, OutlinePen, SittingBody);
            dc.DrawEllipse(coat.Light, null, new Point(9, -24), 6, 11);
            dc.DrawEllipse(coat.Main, SoftPen, new Point(-9, -10), 12, 9);
            DrawLegs(dc, coat.Leg, coat.Light, -18, [6, 13], 0, false);
            dc.DrawEllipse(coat.Light, SoftPen, new Point(-2, -3.6), 7, 3.6);
            DrawPetHead(dc, cat, coat, variant, 11, -49 + Math.Sin(phase * 1.6) * 0.6, 0, closed, calling);
            return;
        }

        var bob = moving ? Math.Abs(Math.Sin(stride)) * 1.6 : Math.Sin(phase * 2) * 0.5;
        Tail(-25, -32 - bob);
        DrawLegs(dc, coat.Leg, coat.Light, -20, [-20, -12, 11, 19], stride, moving);
        dc.DrawRoundedRectangle(coat.Main, OutlinePen, new Rect(-28, -40 - bob, 54, cat ? 21 : 24), 12, 12);
        dc.DrawEllipse(coat.Light, null, new Point(0, -21 - bob), 17, 3.6);
        if (cat) DrawStripes(dc, coat, -14, -38 - bob);
        else if (variant == 1) dc.DrawEllipse(coat.Light, null, new Point(-8, -33 - bob), 8, 5);
        DrawPetHead(dc, cat, coat, variant, 27, -48 - bob, 0, closed, calling);
    }

    private static void DrawStripes(DrawingContext dc, Coat coat, double x, double y)
    {
        for (var i = 0; i < 3; i++)
            dc.DrawRoundedRectangle(coat.Dark, null, new Rect(x + i * 9, y, 3.6, 8.5 - i), 1.8, 1.8);
    }

    private static void DrawPetHead(DrawingContext dc, bool cat, Coat coat, int variant, double x, double y, double tilt,
        bool closed, bool calling)
    {
        // A knitted scarf for the dog, a collar with a bell for the cat.
        if (tilt == 0)
        {
            var knit = KnitBrushes[variant];
            dc.DrawRoundedRectangle(knit, SoftPen, new Rect(x - 13, y + 8, 21, cat ? 5 : 7.5), 3, 3);
            if (cat) dc.DrawEllipse(MustardBrush, SoftPen, new Point(x + 1, y + 14.5), 3.2, 3.2);
            else dc.DrawRoundedRectangle(knit, SoftPen, new Rect(x - 11, y + 12, 7, 15), 2.5, 2.5);
        }
        Place(dc, x, y, tilt, () =>
        {
            if (cat)
            {
                dc.DrawGeometry(coat.Main, OutlinePen, CatEarFar);
                dc.DrawGeometry(coat.Main, OutlinePen, CatEarNear);
                dc.DrawGeometry(BlushBrush, null, CatEarInner);
            }
            dc.DrawEllipse(coat.Main, OutlinePen, new Point(0, 0), 15.5, 13.5);
            if (cat)
            {
                dc.DrawRoundedRectangle(coat.Dark, null, new Rect(-3, -13, 2.6, 6), 1.3, 1.3);
                dc.DrawRoundedRectangle(coat.Dark, null, new Rect(1.6, -13, 2.6, 5), 1.3, 1.3);
            }
            if (calling)
            {
                dc.DrawEllipse(MouthBrush, SoftPen, new Point(cat ? 9 : 13, 9), cat ? 3.6 : 5, cat ? 4.4 : 5.2);
                dc.DrawEllipse(TongueBrush, null, new Point(cat ? 9 : 13, 11), 2.6, 2.2);
            }
            dc.DrawEllipse(coat.Light, SoftPen, new Point(cat ? 9 : 13, 4.4), cat ? 6.6 : 9.5, cat ? 4.6 : 6.2);
            dc.DrawEllipse(InkBrush, null, new Point(cat ? 12 : 20, cat ? 2 : 1.4), cat ? 1.9 : 3.2, cat ? 1.5 : 2.6);
            if (closed)
            {
                dc.DrawLine(InkPen, new Point(1.5, -2.4), new Point(6.5, -2));
                if (cat) dc.DrawLine(InkPen, new Point(11, -2.6), new Point(14, -2.8));
            }
            else
            {
                DrawEye(dc, 4, -3, 2.7);
                if (cat) DrawEye(dc, 12, -3.4, 2.3);
            }
            dc.DrawEllipse(BlushBrush, null, new Point(0, 4), 3.4, 2.1);
            if (cat)
            {
                dc.DrawLine(WhiskerPen, new Point(6, 4), new Point(-6, 2.6));
                dc.DrawLine(WhiskerPen, new Point(6, 6), new Point(-5, 8));
                dc.DrawLine(WhiskerPen, new Point(14, 4), new Point(22, 2.4));
                dc.DrawLine(WhiskerPen, new Point(14, 6), new Point(21, 7.6));
            }
            else dc.DrawGeometry(coat.Dark, OutlinePen, DogEar);
        });
    }

    private static void DrawSheep(DrawingContext dc, int variant, AnimalState state, float stride, float phase, bool closed, bool calling)
    {
        var moving = IsMoving(state);
        var resting = state is AnimalState.Sleep or AnimalState.Sit;
        var bob = moving ? Math.Abs(Math.Sin(stride)) * 1.6 : Math.Sin(phase * 1.7) * 0.5;
        var y = resting ? 9 + bob : -bob;
        if (!resting) DrawLegs(dc, SheepLegPen, InkBrush, -18, [-19, -11, 9, 16], stride, moving);
        Place(dc, -3, y, 0, () => dc.DrawGeometry(WoolBrush, OutlinePen, Fleece));

        // It grazes with its head down while it stands.
        var graze = state == AnimalState.Stand ? 11 + Math.Sin(phase * 6) * 1.4 : state == AnimalState.Sleep ? 12 : 0;
        Place(dc, 28, -39 + y + graze, graze > 0 ? 18 : 0, () =>
        {
            dc.DrawEllipse(SheepFaceBrush, OutlinePen, new Point(-9, 1), 6.5, 3.4);
            dc.DrawEllipse(SheepFaceBrush, OutlinePen, new Point(1, 2), 10.5, 11.5);
            if (calling) dc.DrawEllipse(TongueBrush, SoftPen, new Point(7, 10), 3.6, 3.6);
            dc.DrawEllipse(CreamBrush, null, new Point(5.5, 6.4), 5.2, 3.4);
            dc.DrawEllipse(InkBrush, null, new Point(8.4, 5.4), 1.4, 1.1);
            dc.DrawGeometry(WoolBrush, SoftPen, FleeceTop);
            if (closed) dc.DrawLine(CreamPen, new Point(1.5, -1), new Point(5.5, -0.6));
            else
            {
                dc.DrawEllipse(SnowBrush, null, new Point(4, -1), 3.4, 3.4);
                DrawEye(dc, 4.6, -1, 2.1);
            }
        });
        // A little knitted blanket.
        dc.DrawRoundedRectangle(KnitBrushes[variant], SoftPen, new Rect(-17, -47 + y, 20, 9), 4, 4);
        dc.DrawLine(CreamPen, new Point(-13, -42.5 + y), new Point(-1, -42.5 + y));
    }

    private static void DrawPenguin(DrawingContext dc, int variant, AnimalState state, float stride, float phase, bool closed, bool calling)
    {
        var moving = IsMoving(state);
        var waddle = moving ? Math.Sin(stride) * 7 : Math.Sin(phase * 1.6) * 0.8;
        var sink = state is AnimalState.Sit or AnimalState.Sleep ? 3 : 0;
        dc.DrawEllipse(BillBrush, SoftPen, new Point(-7 + (moving ? Math.Sin(stride) * 4 : 0), -3), 8, 3.4);
        dc.DrawEllipse(BillBrush, SoftPen, new Point(9 - (moving ? Math.Sin(stride) * 4 : 0), -3), 8, 3.4);
        Place(dc, 0, sink, waddle, () =>
        {
            dc.DrawGeometry(PenguinBrush, OutlinePen, PenguinBody);
            dc.DrawGeometry(SnowBrush, null, PenguinFront);
            if (closed) dc.DrawLine(InkPen, new Point(6, -51), new Point(11, -50.6));
            else DrawEye(dc, 8, -51, 2.8);
            dc.DrawEllipse(BlushBrush, null, new Point(5, -44), 3.6, 2.2);
            dc.DrawEllipse(BillBrush, SoftPen, new Point(18, -47.5), 7, 2.8);
            if (calling) dc.DrawEllipse(BillBrush, SoftPen, new Point(16.5, -42), 5.6, 2.3);
            // Earmuffs.
            dc.DrawArcBand(KnitBrushes[variant]);
            dc.DrawEllipse(KnitBrushes[variant], OutlinePen, new Point(-3, -53), 6.4, 7);
            dc.DrawEllipse(ShineBrush, null, new Point(-5, -56), 1.8, 1.8);
            var flap = state == AnimalState.Happy ? 34 + Math.Sin(phase * 20) * 26 : moving ? 16 : 4;
            Place(dc, -13, -38, flap, () => dc.DrawGeometry(PenguinBrush, OutlinePen, Flipper));
        });
    }

    private static readonly Pen[] EarmuffPens =
    [
        FreezePen(Color.FromRgb(238, 112, 96), 3), FreezePen(Color.FromRgb(44, 150, 158), 3), FreezePen(Color.FromRgb(240, 184, 74), 3)
    ];
    private static readonly Geometry EarmuffBand = Shape("M -3,-58 C -2,-73 12,-74 15,-60");

    private static void DrawArcBand(this DrawingContext dc, Brush knit) =>
        dc.DrawGeometry(null, EarmuffPens[Math.Max(0, Array.IndexOf(KnitBrushes, knit))], EarmuffBand);

    private static void DrawDuck(DrawingContext dc, int variant, AnimalState state, float stride, float phase, bool closed, bool calling)
    {
        var body = DuckBrushes[variant];
        var moving = IsMoving(state);
        var resting = state is AnimalState.Sleep or AnimalState.Sit;
        var waddle = moving ? Math.Sin(stride) * 5 : 0;
        if (!resting)
        {
            for (var i = 0; i < 2; i++)
            {
                var swing = moving ? Math.Sin(stride + i * Math.PI) * 5 : 0;
                var x = -4 + i * 9;
                dc.DrawLine(BillPen, new Point(x, -9), new Point(x + swing, -2.5));
                dc.DrawEllipse(BillBrush, SoftPen, new Point(x + swing + 3, -2.2), 5.4, 2.2);
            }
        }
        Place(dc, 0, resting ? 3 : -2, waddle, () =>
        {
            dc.DrawGeometry(body, OutlinePen, DuckBody);
            var flap = state == AnimalState.Happy ? -24 + Math.Sin(phase * 22) * 22 : 0;
            Place(dc, 0, 0, flap * 0.5, () => dc.DrawGeometry(body, SoftPen, DuckWing));
            var headY = state == AnimalState.Sleep ? -30 : -39 + Math.Sin(phase * 2) * 0.6;
            dc.DrawEllipse(body, null, new Point(16, headY + 13), 8, 9);
            dc.DrawEllipse(body, OutlinePen, new Point(17, headY), 11.5, 11);
            dc.DrawEllipse(BillBrush, SoftPen, new Point(30, headY + 2), 7, 2.8);
            if (calling) dc.DrawEllipse(BillBrush, SoftPen, new Point(28.5, headY + 7), 5.6, 2.2);
            if (closed) dc.DrawLine(InkPen, new Point(18, headY - 1.6), new Point(22.5, headY - 1.2));
            else DrawEye(dc, 20.5, headY - 2, 2.6);
            dc.DrawEllipse(BlushBrush, null, new Point(16.5, headY + 4), 3.2, 2);
            Place(dc, 15, headY - 2, -8, () =>
            {
                dc.DrawGeometry(KnitBrushes[variant], OutlinePen, DuckHat);
                dc.DrawRoundedRectangle(CreamBrush, SoftPen, new Rect(-12.5, -9.5, 24, 5), 2.5, 2.5);
                dc.DrawEllipse(CreamBrush, SoftPen, new Point(0, -19), 3.8, 3.8);
            });
        });
    }
}
