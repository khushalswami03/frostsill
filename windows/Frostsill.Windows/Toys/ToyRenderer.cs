using System.Windows;
using System.Windows.Media;
using Frostsill.Windows.Desktop;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Frostsill.Windows.Toys;

/// <summary>
/// Draws the windowsill toys and animals with WPF vectors.
/// Brushes, pens and shapes are created once and frozen, so drawing a frame creates only small transforms.
/// Local coordinates put the bottom center of each toy at (0, 0), with negative Y going up.
/// </summary>
public static partial class ToyRenderer
{
    private static int _frozenCount;

    // Shared shadows, glows and particles
    private static readonly RadialGradientBrush GroundShadowBrush = Freeze(new RadialGradientBrush(
        Color.FromArgb(88, 12, 24, 42), Color.FromArgb(0, 12, 24, 42)));
    private static readonly Brush[] WarmGlowTiers = CreateThreeStopRadialTiers(12,
        Color.FromArgb(132, 255, 176, 92), Color.FromArgb(48, 255, 132, 58), Color.FromArgb(0, 255, 120, 40));
    private static readonly Brush[] AuroraGlowTiers = CreateThreeStopRadialTiers(12,
        Color.FromArgb(140, 128, 255, 206), Color.FromArgb(56, 120, 160, 255), Color.FromArgb(0, 120, 120, 255));
    private static readonly Brush[] SteamTiers = CreateRadialTiers(12,
        Color.FromArgb(150, 240, 246, 252), Color.FromArgb(0, 226, 236, 248));
    private static readonly Brush[] TinyPrintTiers = CreateRadialTiers(10,
        Color.FromArgb(118, 92, 118, 150), Color.FromArgb(0, 112, 138, 168));
    private static readonly Brush[] SparkleTiers = CreateAlphaBrushTiers(10, 245, Color.FromRgb(236, 252, 255));
    private static readonly Pen[] SparklePens = CreateAlphaPenTiers(10, 235, Color.FromRgb(196, 240, 250), 1.3);
    private static readonly Pen[] ZzzPens = CreateAlphaPenTiers(10, 220, Color.FromRgb(224, 240, 255), 1.65);

    // Shared palette
    private static readonly SolidColorBrush SnowBrush = Solid(243, 248, 253);
    private static readonly SolidColorBrush SnowShadeBrush = Solid(202, 219, 238);
    private static readonly SolidColorBrush ShineBrush = Solid(255, 255, 255, 200);
    private static readonly SolidColorBrush InkBrush = Solid(26, 34, 48);
    private static readonly SolidColorBrush CoralBrush = Solid(238, 112, 96);
    private static readonly SolidColorBrush TealBrush = Solid(44, 150, 158);
    private static readonly SolidColorBrush MustardBrush = Solid(240, 184, 74);
    private static readonly SolidColorBrush CreamBrush = Solid(252, 242, 224);
    private static readonly SolidColorBrush BlushBrush = Solid(240, 128, 134, 110);
    private static readonly Pen OutlinePen = FreezePen(Color.FromArgb(150, 28, 42, 62), 1.15);
    private static readonly Pen SoftPen = FreezePen(Color.FromArgb(105, 34, 52, 78), 0.9);
    private static readonly Pen InkPen = FreezePen(Color.FromRgb(26, 34, 48), 1.6);
    private static readonly Pen WhiskerPen = FreezePen(Color.FromArgb(150, 70, 84, 104), 0.9);
    private static readonly Pen CreamPen = FreezePen(Color.FromRgb(252, 242, 224), 1.8);

    // Icicle Chimes
    private static readonly Pen BirchPen = FreezePen(Color.FromRgb(226, 220, 210), 6.5);
    private static readonly Pen BirchEdgePen = FreezePen(Color.FromRgb(120, 112, 108), 8.2);
    private static readonly Pen BirchMarkPen = FreezePen(Color.FromRgb(84, 78, 78), 1.4);
    private static readonly Pen ThreadPen = FreezePen(Color.FromArgb(200, 232, 238, 246), 1.0);
    private static readonly LinearGradientBrush IcicleBrush = Freeze(VerticalGradient(Color.FromArgb(240, 236, 250, 255), Color.FromArgb(225, 112, 190, 226)));
    private static readonly LinearGradientBrush IcicleMintBrush = Freeze(VerticalGradient(Color.FromArgb(240, 236, 255, 248), Color.FromArgb(225, 104, 206, 190)));
    private static readonly Pen IcicleEdgePen = FreezePen(Color.FromArgb(150, 62, 118, 156), 0.9);
    private static readonly double[] IcicleX = [-24, -12, 0, 12, 24];
    private static readonly double[] IcicleLength = [38, 52, 62, 48, 34];
    private static readonly Geometry[] IcicleShapes = BuildIcicles();
    private static readonly Geometry ChimeSnowCap = Shape("M -42,-101 C -40,-111 -24,-108 -14,-110 C -2,-114 12,-108 22,-110 C 34,-111 42,-107 42,-101 C 32,-98 26,-103 16,-100 C 4,-97 -6,-102 -18,-99 C -28,-97 -36,-99 -42,-101 Z");
    private static readonly Geometry ChimeSnowLeft = Shape("M -44,0 C -42,-9 -28,-10 -22,0 Z");
    private static readonly Geometry ChimeSnowRight = Shape("M 22,0 C 27,-11 41,-9 44,0 Z");

    // Kettle Stove
    private static readonly LinearGradientBrush StoveBrush = Freeze(VerticalGradient(Color.FromRgb(92, 86, 124), Color.FromRgb(54, 50, 82)));
    private static readonly SolidColorBrush StoveTrimBrush = Solid(40, 38, 62);
    private static readonly LinearGradientBrush EmberBrush = Freeze(VerticalGradient(Color.FromRgb(255, 214, 118), Color.FromRgb(244, 104, 62)));
    private static readonly SolidColorBrush ColdGrateBrush = Solid(34, 34, 52);
    private static readonly Pen GratePen = FreezePen(Color.FromRgb(40, 38, 62), 2.4);
    private static readonly LinearGradientBrush KettleBrush = Freeze(VerticalGradient(Color.FromRgb(92, 206, 198), Color.FromRgb(30, 134, 146)));
    private static readonly Pen KettleHandlePen = FreezePen(Color.FromRgb(58, 60, 84), 3.2);
    private static readonly Geometry StoveBody = Shape("M -27,-56 L 27,-56 C 38,-44 38,-20 27,-9 L -27,-9 C -38,-20 -38,-44 -27,-56 Z");
    private static readonly Geometry StoveWindow = Shape("M -16,-20 L -16,-34 C -16,-46 16,-46 16,-34 L 16,-20 Z");
    private static readonly Geometry KettleSpout = Shape("M 14,-72 C 24,-72 24,-84 34,-87 L 37,-82 C 30,-78 30,-64 16,-64 Z");
    private static readonly Geometry KettleBody = Shape("M -20,-62 C -26,-86 20,-90 20,-62 Z");
    private static readonly Geometry KettleHandle = Shape("M -15,-78 C -16,-104 16,-104 15,-78");

    // Aurora Jar
    private static readonly LinearGradientBrush NightGlassBrush = Freeze(VerticalGradient(Color.FromArgb(235, 22, 32, 74), Color.FromArgb(235, 38, 66, 112)));
    private static readonly Pen GlassPen = FreezePen(Color.FromArgb(210, 206, 230, 246), 2.0);
    private static readonly LinearGradientBrush CorkBrush = Freeze(VerticalGradient(Color.FromRgb(214, 170, 120), Color.FromRgb(168, 120, 78)));
    private static readonly Pen[] AuroraMintPens = CreateAlphaPenTiers(10, 210, Color.FromRgb(120, 250, 200), 3.6);
    private static readonly Pen[] AuroraVioletPens = CreateAlphaPenTiers(10, 190, Color.FromRgb(180, 140, 255), 3.6);
    private static readonly Geometry JarGlass = Shape("M -13,-61 L 13,-61 C 13,-56 23,-55 23,-46 L 23,-9 C 23,-2 19,0 13,0 L -13,0 C -19,0 -23,-2 -23,-9 L -23,-46 C -23,-55 -13,-56 -13,-61 Z");
    private static readonly Geometry JarSnow = Shape("M -21,-9 C -12,-17 -4,-10 4,-14 C 12,-18 18,-12 21,-10 C 21,-4 18,-2 13,-2 L -13,-2 C -18,-2 -21,-4 -21,-9 Z");

    // Peekaboo Seal
    private static readonly LinearGradientBrush IceSlabBrush = Freeze(VerticalGradient(Color.FromRgb(240, 250, 255), Color.FromRgb(172, 210, 234)));
    private static readonly LinearGradientBrush SeaBrush = Freeze(VerticalGradient(Color.FromRgb(18, 56, 92), Color.FromRgb(38, 104, 140)));
    private static readonly LinearGradientBrush SealBrush = Freeze(VerticalGradient(Color.FromRgb(158, 172, 192), Color.FromRgb(98, 112, 136)));
    private static readonly SolidColorBrush SealSpotBrush = Solid(84, 96, 120, 130);
    private static readonly SolidColorBrush MuzzleBrush = Solid(226, 232, 240);
    private static readonly Pen RipplePen = FreezePen(Color.FromArgb(150, 176, 222, 242), 1.2);
    private static readonly Geometry IceSlab = Shape("M -54,-10 C -50,-22 -26,-24 0,-24 C 28,-24 52,-21 54,-10 C 54,-3 40,0 0,0 C -40,0 -54,-3 -54,-10 Z");
    private static readonly Geometry SealClip = Shape("M -60,-140 L 60,-140 L 60,-13 L 32,-13 C 28,-6 -28,-6 -32,-13 L -60,-13 Z");
    private static readonly Geometry SealBody = Shape("M -27,4 C -28,-22 -22,-28 -21,-42 C -20,-66 20,-66 21,-42 C 22,-28 28,-22 27,4 Z");

    // Bobble Hedgehog
    private static readonly LinearGradientBrush SpineBrush = Freeze(VerticalGradient(Color.FromRgb(128, 98, 84), Color.FromRgb(82, 60, 56)));
    private static readonly SolidColorBrush HedgehogFaceBrush = Solid(240, 212, 180);
    private static readonly Pen SpinePen = FreezePen(Color.FromArgb(190, 206, 176, 146), 1.5);
    private static readonly Geometry HedgehogBack = BuildSpikyDome();
    private static readonly Geometry HedgehogBall = BuildSpikyBall();
    private static readonly Geometry HedgehogFace = Shape("M 6,-5 C 4,-26 16,-32 24,-24 C 28,-20 33,-16 37,-13 C 38,-9 34,-6 28,-5 Z");
    private static readonly Geometry HedgehogHat = Shape("M 3,-29 C 4,-46 22,-46 26,-27 Z");

    // Curling Stone
    private static readonly LinearGradientBrush GraniteBrush = Freeze(VerticalGradient(Color.FromRgb(150, 162, 180), Color.FromRgb(88, 98, 120)));
    private static readonly SolidColorBrush GraniteBandBrush = Solid(196, 206, 220);
    private static readonly SolidColorBrush GraniteFleckBrush = Solid(236, 242, 250, 150);
    private static readonly Pen HandlePen = FreezePen(Color.FromRgb(238, 112, 96), 6.0);
    private static readonly Pen HandleEdgePen = FreezePen(Color.FromRgb(150, 56, 54), 7.8);

    // Drift Balloon
    private static readonly SolidColorBrush WickerBrush = Solid(190, 138, 86);
    private static readonly Pen WickerPen = FreezePen(Color.FromArgb(170, 116, 76, 46), 1.0);
    private static readonly Pen RopePen = FreezePen(Color.FromArgb(220, 92, 80, 84), 1.0);
    private static readonly Brush[] FlameTiers = CreateAlphaBrushTiers(10, 245, Color.FromRgb(255, 190, 84));
    private static readonly Geometry Envelope = Shape("M 0,-107 C 24,-107 37,-90 37,-72 C 37,-54 20,-44 10,-32 L -10,-32 C -20,-44 -37,-54 -37,-72 C -37,-90 -24,-107 0,-107 Z");
    private static readonly Geometry EnvelopeMid = Shape("M 0,-107 C 14,-104 22,-88 22,-72 C 22,-56 12,-44 6,-32 L -6,-32 C -12,-44 -22,-56 -22,-72 C -22,-88 -14,-104 0,-107 Z");
    private static readonly Geometry EnvelopeCenter = Shape("M 0,-107 C 5,-102 8,-88 8,-72 C 8,-56 4,-44 2,-32 L -2,-32 C -4,-44 -8,-56 -8,-72 C -8,-88 -5,-102 0,-107 Z");
    private static readonly Geometry BalloonFlame = Shape("M 0,-34 C 6,-28 5,-23 0,-21 C -5,-23 -6,-28 0,-34 Z");

    // Yarn Ball
    private static readonly RadialGradientBrush YarnBrush = Freeze(new RadialGradientBrush(Color.FromRgb(184, 132, 226), Color.FromRgb(112, 66, 168)) { GradientOrigin = new Point(0.35, 0.3) });
    private static readonly Pen YarnPen = FreezePen(Color.FromArgb(215, 216, 178, 246), 1.7);
    private static readonly Pen YarnTailPen = FreezePen(Color.FromRgb(158, 108, 208), 2.2);
    private static readonly Geometry YarnStrands = Shape("M -17,-8 C -8,-18 8,-18 17,-8 M -20,1 C -9,-10 9,-10 20,1 M -18,9 C -8,-1 8,-1 18,9 M -6,19 C -14,8 -14,-6 -8,-18 M 2,20 C -6,8 -6,-6 0,-20");

    // Snow Owl
    private static readonly LinearGradientBrush OwlBrush = Freeze(VerticalGradient(Color.FromRgb(252, 254, 255), Color.FromRgb(206, 222, 242)));
    private static readonly SolidColorBrush OwlDiscBrush = Solid(228, 238, 250);
    private static readonly SolidColorBrush OwlEyeBrush = Solid(248, 190, 62);
    private static readonly Pen FeatherPen = FreezePen(Color.FromArgb(150, 132, 158, 192), 1.6);
    private static readonly SolidColorBrush LeafBrush = Solid(74, 142, 96);
    private static readonly Geometry OwlBody = Shape("M 0,-80 C 22,-82 32,-62 32,-36 C 32,-10 20,-2 0,-2 C -20,-2 -32,-10 -32,-36 C -32,-62 -22,-82 0,-80 Z");
    private static readonly Geometry OwlTufts = Shape("M -26,-62 L -24,-85 L -8,-76 L 8,-76 L 24,-85 L 26,-62 Z");
    private static readonly Geometry OwlWingLeft = Shape("M -30,-46 C -40,-28 -36,-10 -24,-6 C -22,-20 -24,-34 -30,-46 Z");
    private static readonly Geometry OwlWingRight = Shape("M 30,-46 C 40,-28 36,-10 24,-6 C 22,-20 24,-34 30,-46 Z");
    private static readonly Geometry OwlBeak = Shape("M -4,-57 L 4,-57 L 0,-49 Z");
    private static readonly Geometry OwlFeathers = Shape("M -12,-32 L -9,-28 L -6,-32 M 6,-32 L 9,-28 L 12,-32 M -3,-24 L 0,-20 L 3,-24 M -15,-20 L -12,-16 L -9,-20 M 9,-20 L 12,-16 L 15,-20");
    private static readonly Geometry OwlHat = Shape("M -21,-73 C -18,-93 18,-93 21,-73 Z");
    private static readonly Geometry OwlBow = Shape("M 0,-41 L -14,-48 L -14,-34 Z M 0,-41 L 14,-48 L 14,-34 Z");

    // Paper Crane
    private static readonly SolidColorBrush PaperLightBrush = Solid(255, 214, 206);
    private static readonly SolidColorBrush PaperMidBrush = Solid(248, 168, 160);
    private static readonly SolidColorBrush PaperDarkBrush = Solid(222, 122, 126);
    private static readonly Pen PaperPen = FreezePen(Color.FromArgb(150, 134, 58, 74), 0.9);
    private static readonly Geometry CraneTail = Shape("M -8,-10 L -44,-40 L -16,-20 Z");
    private static readonly Geometry CraneBody = Shape("M -18,-20 L 0,-4 L 18,-20 L 0,-27 Z");
    private static readonly Geometry CraneBelly = Shape("M -18,-20 L 0,-4 L 0,-22 Z");
    private static readonly Geometry CraneNeck = Shape("M 2,-9 L 40,-48 L 19,-19 Z");
    private static readonly Geometry CraneHead = Shape("M 40,-48 L 47,-37 L 33,-41 Z");
    private static readonly Geometry CraneNearWing = Shape("M -12,-20 L 12,-20 L -10,-62 Z");
    private static readonly Geometry CraneNearFold = Shape("M 0,-20 L 12,-20 L -10,-62 Z");
    private static readonly Geometry CraneFarWing = Shape("M -8,-21 L 14,-21 L 16,-58 Z");

    // Walrus & Puffin
    private static readonly LinearGradientBrush WalrusSlateBrush = Freeze(VerticalGradient(Color.FromRgb(136, 150, 176), Color.FromRgb(88, 100, 128)));
    private static readonly LinearGradientBrush WalrusCinnamonBrush = Freeze(VerticalGradient(Color.FromRgb(196, 132, 100), Color.FromRgb(144, 86, 64)));
    private static readonly SolidColorBrush WalrusSlateFin = Solid(80, 92, 120);
    private static readonly SolidColorBrush WalrusCinnamonFin = Solid(132, 78, 58);
    private static readonly SolidColorBrush WalrusMuzzleBrush = Solid(238, 224, 212);
    private static readonly SolidColorBrush TuskBrush = Solid(255, 250, 236);
    private static readonly Geometry WalrusBody = Shape("M -58,-4 C -60,-16 -46,-20 -34,-30 C -22,-42 -6,-50 6,-62 C 12,-78 50,-80 53,-54 C 54,-34 50,-14 44,-2 L -30,-1 C -44,0 -56,2 -58,-4 Z");
    private static readonly Geometry WalrusTail = Shape("M -50,-6 C -60,-18 -64,-14 -61,-6 C -66,-2 -60,1 -50,-1 Z");
    private static readonly Geometry WalrusFin = Shape("M -6,-3 C 2,4 6,18 0,27 C -8,30 -15,22 -14,12 C -14,4 -12,-2 -6,-3 Z");
    private static readonly Geometry TuskLeft = Shape("M 26,-42 L 33,-42 L 30,-22 Z");
    private static readonly Geometry TuskRight = Shape("M 40,-42 L 47,-42 L 43,-22 Z");
    private static readonly Geometry RainHat = Shape("M 12,-67 C 14,-88 50,-88 51,-66 C 58,-65 58,-60 52,-61 L 10,-63 C 2,-61 4,-67 12,-67 Z");
    private static readonly SolidColorBrush PuffinBlackBrush = Solid(38, 44, 60);
    private static readonly SolidColorBrush PuffinFootBrush = Solid(240, 128, 58);
    private static readonly Geometry PuffinBody = Shape("M -2,-72 C 16,-73 20,-56 19,-44 C 24,-26 18,-6 2,-5 C -16,-4 -24,-16 -23,-32 C -22,-44 -18,-50 -18,-56 C -18,-66 -12,-72 -2,-72 Z");
    private static readonly Geometry PuffinBelly = Shape("M 6,-46 C 18,-42 20,-10 3,-7 C -10,-8 -10,-38 6,-46 Z");
    private static readonly Geometry PuffinWing = Shape("M -4,0 C 6,6 6,22 -2,30 C -12,26 -14,8 -4,0 Z");
    private static readonly Geometry PuffinBeak = Shape("M 14,-65 C 24,-66 31,-58 30,-52 C 24,-52 18,-52 14,-53 Z");
    private static readonly Geometry PuffinBeakBand = Shape("M 14,-65 L 19,-64 L 19,-53 L 14,-53 Z");
    private static readonly SolidColorBrush FishBrush = Solid(112, 196, 224);
    private static readonly SolidColorBrush FishBellyBrush = Solid(222, 242, 250);
    private static readonly Geometry FishBody = Shape("M 13,0 C 6,-9 -6,-7 -9,-1 L -17,-7 L -15,0 L -17,7 L -9,1 C -6,7 6,9 13,0 Z");

    internal static int FrozenResourceCount => _frozenCount;

    public static void Render(DrawingContext dc, DesktopScreen screen, ToyEngine engine, List<RuntimeToy> scratchBuffer)
    {
        ArgumentNullException.ThrowIfNull(dc);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(scratchBuffer);
        engine.SnapshotScreen(screen, scratchBuffer);
        Render(dc, scratchBuffer);
    }

    public static void Render(DrawingContext dc, IReadOnlyList<RuntimeToy> toys)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (toys is null || toys.Count == 0) return;

        // Pass 1: things that lie on the ground or drift behind every toy.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;
            if (rt.TinyPrintCount > 0) DrawTinyPrints(dc, rt);
            else if (rt.Kind == ToyKind.Stove && rt.SteamCount > 0) DrawSteam(dc, rt);
        }

        // Pass 2: contact shadows and soft light.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;

            if (rt.Kind != ToyKind.Balloon)
            {
                var shadowScale = Math.Clamp(1f + rt.HopOffset * 0.008f, 0.45f, 1f);
                var rx = rt.ScaledWidth * 0.44 * shadowScale;
                var ry = Math.Max(4.0, rt.ScaledWidth * 0.085 * shadowScale);
                dc.DrawEllipse(GroundShadowBrush, null, new Point(rt.X, rt.BaseY - 1.0), rx, ry);
            }

            if (rt.Kind == ToyKind.Stove && rt.WarmGlow > 0.02f)
            {
                var tier = OpacityTier(rt.WarmGlow * (0.55 + 0.35 * rt.FireFlicker), WarmGlowTiers.Length);
                if (tier >= 0)
                    dc.DrawEllipse(WarmGlowTiers[tier], null, new Point(rt.X, rt.BaseY - rt.ScaledHeight * 0.28),
                        rt.ScaledWidth * 1.05, rt.ScaledHeight * 0.62);
            }
            else if (rt.Kind == ToyKind.AuroraJar && rt.WarmGlow > 0.02f)
            {
                var tier = OpacityTier(rt.WarmGlow * (0.78 + 0.14 * Math.Sin(rt.AnimPhase * 0.9)), AuroraGlowTiers.Length);
                if (tier >= 0)
                    dc.DrawEllipse(AuroraGlowTiers[tier], null, new Point(rt.X, rt.BaseY - rt.ScaledHeight * 0.45),
                        rt.ScaledWidth * 1.3, rt.ScaledHeight * 0.95);
            }
        }

        // Pass 3: the toys themselves.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;
            if (rt.Kind == ToyKind.YarnBall) DrawYarnTail(dc, rt);
            DrawToyBody(dc, rt);
        }

        // Pass 4: fish in the air, sleepy letters and sparkles.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;
            if (rt.ZzzCount > 0) DrawZzzBubbles(dc, rt);
            if (rt.HasActiveFish) DrawTossedFish(dc, rt.ActiveFish);
            if (rt.SparkleCount > 0) DrawSparkles(dc, rt);
        }
    }

    internal static void DrawToyIcon(DrawingContext dc, ToyKind kind, Rect bounds, WalrusCoatStyle coat = WalrusCoatStyle.Slate)
    {
        ArgumentNullException.ThrowIfNull(dc);
        if (bounds.IsEmpty || bounds.Width <= 4 || bounds.Height <= 4) return;
        if (!double.IsFinite(bounds.X) || !double.IsFinite(bounds.Y) ||
            !double.IsFinite(bounds.Width) || !double.IsFinite(bounds.Height))
            return;

        var entry = ToyCatalog.Get(kind);
        var pad = Math.Min(bounds.Width, bounds.Height) * 0.1;
        var availW = Math.Max(4.0, bounds.Width - pad * 2.0);
        var availH = Math.Max(4.0, bounds.Height - pad * 2.0);
        var scale = Math.Min(availW / entry.Width, availH / entry.Height);
        var originX = bounds.X + bounds.Width * 0.5;
        var originY = bounds.Y + bounds.Height - pad - (availH - entry.Height * scale) * 0.5;

        dc.PushTransform(FreezeFrame(new MatrixTransform(scale, 0, 0, scale, originX, originY)));
        switch (kind)
        {
            case ToyKind.Chimes: DrawChimes(dc, 0f); break;
            case ToyKind.Stove: DrawStove(dc, true, 0.88f); break;
            case ToyKind.AuroraJar: DrawAuroraJar(dc, 1f, 0.6f); break;
            case ToyKind.Seal: DrawSeal(dc, 1f, SealState.Peek, 0f, false); break;
            case ToyKind.Hedgehog: DrawHedgehog(dc, HedgehogState.Idle, 0f, 0f); break;
            case ToyKind.CurlingStone: DrawCurlingStone(dc, 0f); break;
            case ToyKind.Balloon: DrawBalloon(dc, 0.8f); break;
            case ToyKind.YarnBall: DrawYarnBall(dc, 0.4f); break;
            case ToyKind.SnowOwl: DrawSnowOwl(dc, 0, 0, 0, 0f); break;
            case ToyKind.Snowman: DrawSnowman(dc, 0, false); break;
            case ToyKind.Snowball: DrawSnowball(dc, 0f); break;
            case ToyKind.PaperCrane: DrawPaperCrane(dc, 0f, 0f, 1f); break;
            case ToyKind.Walrus: DrawWalrus(dc, coat, PairState.Wave, 0.8f, false); break;
            case ToyKind.Puffin: DrawPuffin(dc, PairState.Wave, 0.8f, false); break;
            default: DrawAnimal(dc, kind, 0, AnimalState.Stand, 0f, 0f, false, false); break;
        }
        dc.Pop();
    }

    private static void DrawToyBody(DrawingContext dc, RuntimeToy rt)
    {
        var sx = (double)rt.Scale * rt.SquashX;
        var sy = (double)rt.Scale * rt.SquashY;
        var mirrored = rt.Facing < 0f && (rt.Kind is ToyKind.Hedgehog or ToyKind.PaperCrane or ToyKind.Walrus or ToyKind.Puffin || AnimalTraits.IsAnimal(rt.Kind));

        var matrix = Matrix.Identity;
        matrix.Scale(mirrored ? -sx : sx, sy);
        if (rt.Kind == ToyKind.Balloon)
        {
            // Swing around the middle of the envelope so the basket trails.
            var pivot = -rt.Height * 0.66 * sy;
            matrix.RotateAt(rt.Sway * (180.0 / Math.PI), 0, pivot);
        }
        else if (MathF.Abs(rt.TiltAngle) > 0.002f)
        {
            matrix.Rotate(rt.TiltAngle * (180.0 / Math.PI));
        }
        matrix.Translate(rt.X, rt.Y);

        dc.PushTransform(FreezeFrame(new MatrixTransform(matrix)));
        switch (rt.Kind)
        {
            case ToyKind.Chimes: DrawChimes(dc, rt.ChimeSwing); break;
            case ToyKind.Stove: DrawStove(dc, rt.IsLit, rt.FireFlicker); break;
            case ToyKind.AuroraJar: DrawAuroraJar(dc, rt.WarmGlow, rt.AnimPhase); break;
            case ToyKind.Seal: DrawSeal(dc, rt.SealRise, rt.SealState, rt.AnimPhase, rt.IsBlinking); break;
            case ToyKind.Hedgehog: DrawHedgehog(dc, rt.HedgehogState, rt.AnimPhase, mirrored ? -rt.RollAngle : rt.RollAngle); break;
            case ToyKind.CurlingStone: DrawCurlingStone(dc, rt.RollAngle); break;
            case ToyKind.Balloon: DrawBalloon(dc, rt.Burner); break;
            case ToyKind.YarnBall: DrawYarnBall(dc, rt.AnimPhase); break;
            case ToyKind.SnowOwl: DrawSnowOwl(dc, rt.HatStyle, rt.ScarfStyle, rt.FaceStyle, rt.AnimPhase); break;
            case ToyKind.Snowman: DrawSnowman(dc, rt.StyleVariant, rt.AnimPhase % 4.6f < 0.13f); break;
            case ToyKind.Snowball: DrawSnowball(dc, rt.RollAngle); break;
            case ToyKind.PaperCrane: DrawPaperCrane(dc, rt.FlapStrength, rt.FlapPhase, rt.Alertness); break;
            case ToyKind.Walrus: DrawWalrus(dc, rt.WalrusCoat, rt.PairState, rt.WavePhase, rt.IsBlinking); break;
            case ToyKind.Puffin: DrawPuffin(dc, rt.PairState, rt.WavePhase, rt.IsBlinking); break;
            default: DrawAnimal(dc, rt.Kind, rt.StyleVariant, rt.AnimalState, rt.Stride, rt.AnimPhase, rt.IsBlinking, rt.IsCalling); break;
        }
        dc.Pop();
    }

    private static void DrawChimes(DrawingContext dc, float swing)
    {
        // Two leaning birch poles and a snowy crossbar.
        dc.DrawLine(BirchEdgePen, new Point(-36, -4), new Point(-31, -98));
        dc.DrawLine(BirchEdgePen, new Point(36, -4), new Point(31, -98));
        dc.DrawLine(BirchEdgePen, new Point(-37, -98), new Point(37, -98));
        dc.DrawLine(BirchPen, new Point(-36, -4), new Point(-31, -98));
        dc.DrawLine(BirchPen, new Point(36, -4), new Point(31, -98));
        dc.DrawLine(BirchPen, new Point(-37, -98), new Point(37, -98));
        for (var i = 0; i < 4; i++)
        {
            var y = -22 - i * 19;
            var lean = (-4 - y) * 5.0 / 94.0;
            dc.DrawLine(BirchMarkPen, new Point(-38.4 + lean, y), new Point(-35.6 + lean, y));
            dc.DrawLine(BirchMarkPen, new Point(35.2 - lean, y - 8), new Point(38.0 - lean, y - 8));
        }

        for (var i = 0; i < IcicleShapes.Length; i++)
        {
            // Shorter icicles swing a little wider than the long ones.
            var angle = swing * (17.0 - IcicleLength[i] * 0.13) * (i % 2 == 0 ? 1.0 : 0.82);
            dc.PushTransform(FreezeFrame(new RotateTransform(angle, IcicleX[i], -95)));
            dc.DrawLine(ThreadPen, new Point(IcicleX[i], -95), new Point(IcicleX[i], -85));
            dc.DrawGeometry(i % 2 == 0 ? IcicleBrush : IcicleMintBrush, IcicleEdgePen, IcicleShapes[i]);
            dc.DrawLine(ThreadPen, new Point(IcicleX[i] - 1.4, -80), new Point(IcicleX[i] - 0.8, -84 + IcicleLength[i] * 0.55));
            dc.Pop();
        }

        dc.DrawGeometry(SnowBrush, SoftPen, ChimeSnowCap);
        dc.DrawGeometry(SnowBrush, null, ChimeSnowLeft);
        dc.DrawGeometry(SnowBrush, null, ChimeSnowRight);
    }

    private static void DrawStove(DrawingContext dc, bool isLit, float flicker)
    {
        dc.DrawLine(KettleHandlePen, new Point(-22, -9), new Point(-27, -1.6));
        dc.DrawLine(KettleHandlePen, new Point(22, -9), new Point(27, -1.6));
        dc.DrawGeometry(StoveBrush, OutlinePen, StoveBody);
        dc.DrawRoundedRectangle(StoveTrimBrush, null, new Rect(-33, -61, 66, 7), 3, 3);
        dc.DrawRoundedRectangle(StoveTrimBrush, null, new Rect(-29, -12, 58, 5), 2, 2);

        dc.DrawGeometry(ColdGrateBrush, null, StoveWindow);
        if (isLit)
        {
            dc.PushOpacity(Math.Clamp(0.62 + 0.38 * flicker, 0.0, 1.0));
            dc.DrawGeometry(EmberBrush, null, StoveWindow);
            dc.Pop();
        }
        for (var x = -9; x <= 9; x += 9)
            dc.DrawLine(GratePen, new Point(x, -21), new Point(x, -41));
        dc.DrawGeometry(null, GratePen, StoveWindow);
        dc.DrawEllipse(MustardBrush, SoftPen, new Point(24, -31), 2.6, 2.6);

        // The kettle rattles very slightly while it boils.
        dc.DrawGeometry(null, KettleHandlePen, KettleHandle);
        dc.DrawGeometry(KettleBrush, OutlinePen, KettleSpout);
        dc.DrawGeometry(KettleBrush, OutlinePen, KettleBody);
        dc.DrawEllipse(ShineBrush, null, new Point(-9, -73), 3.2, 4.6);
        dc.DrawEllipse(MustardBrush, SoftPen, new Point(0, -83.5 - (isLit ? flicker * 0.9 : 0)), 3.4, 2.8);
    }

    private static void DrawAuroraJar(DrawingContext dc, float glow, float phase)
    {
        dc.DrawGeometry(NightGlassBrush, null, JarGlass);
        for (var i = 0; i < 5; i++)
            dc.DrawEllipse(ShineBrush, null, new Point(-15 + i * 7.6, -48 + (i * 13 % 17)), 0.8, 0.8);

        if (glow > 0.03f)
        {
            for (var i = 0; i < 10; i++)
            {
                var x = -16.0 + i * 3.55;
                var wave = Math.Sin(phase * 1.1 + i * 0.62);
                var drift = Math.Sin(phase * 0.7 + i * 0.45 + 1.8);
                var mint = OpacityTier(glow * (0.55 + 0.35 * wave), AuroraMintPens.Length);
                if (mint >= 0)
                    dc.DrawLine(AuroraMintPens[mint], new Point(x, -22 + wave * 3), new Point(x + 1.5, -37 + wave * 4));
                var violet = OpacityTier(glow * (0.42 + 0.34 * drift), AuroraVioletPens.Length);
                if (violet >= 0)
                    dc.DrawLine(AuroraVioletPens[violet], new Point(x + 1, -36 + drift * 3), new Point(x + 2, -46 + drift * 3));
            }
        }

        dc.DrawGeometry(SnowBrush, null, JarSnow);
        dc.DrawGeometry(null, GlassPen, JarGlass);
        dc.DrawLine(GlassPen, new Point(-17, -42), new Point(-17, -26));
        dc.DrawRoundedRectangle(CorkBrush, OutlinePen, new Rect(-12, -72, 24, 12), 3, 3);
        dc.DrawLine(CreamPen, new Point(-13.5, -58), new Point(13.5, -58));
    }

    private static void DrawSeal(DrawingContext dc, float rise, SealState state, float phase, bool blinking)
    {
        dc.DrawGeometry(IceSlabBrush, OutlinePen, IceSlab);
        dc.DrawEllipse(SeaBrush, SoftPen, new Point(0, -13), 33, 6.5);

        if (state is SealState.Bark or SealState.Rising or SealState.Sinking)
        {
            var spread = (phase * 1.4) % 1.0;
            dc.DrawEllipse(null, RipplePen, new Point(0, -12), 25 + spread * 6, 4.6 + spread * 1.4);
        }

        if (rise > 0.02f)
        {
            dc.PushClip(SealClip);
            var bob = state == SealState.Bark ? Math.Abs(Math.Sin(phase * 9)) * 3 : Math.Sin(phase * 1.6) * 1.2;
            dc.PushTransform(FreezeFrame(new TranslateTransform(0, (1.0 - rise) * 66 - bob)));
            dc.DrawGeometry(SealBrush, OutlinePen, SealBody);
            dc.DrawEllipse(SealSpotBrush, null, new Point(-15, -22), 3, 2.2);
            dc.DrawEllipse(SealSpotBrush, null, new Point(14, -26), 2.4, 1.8);
            dc.DrawEllipse(SealSpotBrush, null, new Point(-9, -55), 2.2, 1.6);

            if (blinking)
            {
                dc.DrawLine(InkPen, new Point(-12, -44), new Point(-6, -44));
                dc.DrawLine(InkPen, new Point(6, -44), new Point(12, -44));
            }
            else
            {
                DrawEye(dc, -9, -44, 4.1);
                DrawEye(dc, 9, -44, 4.1);
            }
            if (state == SealState.Bark) dc.DrawEllipse(InkBrush, null, new Point(0, -28), 4.4, 4.2);
            dc.DrawEllipse(MuzzleBrush, null, new Point(-4.6, -34), 6, 4.8);
            dc.DrawEllipse(MuzzleBrush, null, new Point(4.6, -34), 6, 4.8);
            dc.DrawEllipse(InkBrush, null, new Point(0, -37.6), 3.1, 2.2);
            for (var side = -1; side <= 1; side += 2)
            {
                dc.DrawLine(WhiskerPen, new Point(side * 8, -34), new Point(side * 20, -36));
                dc.DrawLine(WhiskerPen, new Point(side * 8, -32), new Point(side * 19, -30));
            }
            dc.Pop();
            dc.Pop();
        }
        else
        {
            // A couple of bubbles hint that somebody is down there.
            var pulse = 0.5 + 0.5 * Math.Sin(phase * 2.2);
            dc.DrawEllipse(null, RipplePen, new Point(-5, -13), 2 + pulse * 1.6, 1.2 + pulse);
            dc.DrawEllipse(null, RipplePen, new Point(6, -14), 3.2 - pulse * 1.6, 1.8 - pulse * 0.7);
        }
    }

    private static void DrawHedgehog(DrawingContext dc, HedgehogState state, float phase, float roll)
    {
        if (state is HedgehogState.Roll or HedgehogState.Curl)
        {
            dc.PushTransform(FreezeFrame(new MatrixTransform(RotateAndMove(roll, 0, -23))));
            dc.DrawGeometry(SpineBrush, OutlinePen, HedgehogBall);
            dc.DrawEllipse(CoralBrush, SoftPen, new Point(10, -11), 7.5, 6);
            dc.DrawEllipse(CreamBrush, SoftPen, new Point(15, -16), 4.2, 4.2);
            dc.DrawEllipse(HedgehogFaceBrush, null, new Point(9, 4), 6.5, 5.2);
            dc.DrawEllipse(InkBrush, null, new Point(14, 3), 2, 2);
            dc.Pop();
            return;
        }

        var step = state is HedgehogState.Walk or HedgehogState.Enter ? Math.Sin(phase * 13) * 3 : 0;
        dc.DrawEllipse(HedgehogFaceBrush, SoftPen, new Point(-14 + step, -3), 5, 3);
        dc.DrawEllipse(HedgehogFaceBrush, SoftPen, new Point(13 - step, -3), 5, 3);
        var breath = state == HedgehogState.Snooze ? Math.Sin(phase * 2) * 0.8 : 0;
        dc.PushTransform(FreezeFrame(new TranslateTransform(0, -breath)));
        dc.DrawGeometry(SpineBrush, OutlinePen, HedgehogBack);
        for (var i = 0; i < 6; i++)
            dc.DrawLine(SpinePen, new Point(-24 + i * 6.5, -13 - (i % 3) * 7), new Point(-28 + i * 6.5, -18 - (i % 3) * 7));

        var dip = state == HedgehogState.Sniff ? 1.5 + Math.Sin(phase * 9) * 1.1 : 0;
        dc.PushTransform(FreezeFrame(new TranslateTransform(0, dip)));
        dc.DrawGeometry(HedgehogFaceBrush, OutlinePen, HedgehogFace);
        dc.DrawEllipse(InkBrush, null, new Point(37, -13), 2.6, 2.4);
        if (state == HedgehogState.Snooze) dc.DrawLine(InkPen, new Point(20, -17), new Point(25, -16.5));
        else DrawEye(dc, 23, -17.5, 2.5);
        dc.DrawEllipse(BlushBrush, null, new Point(22, -11), 3.6, 2.2);
        dc.DrawGeometry(CoralBrush, OutlinePen, HedgehogHat);
        dc.DrawRoundedRectangle(CreamBrush, SoftPen, new Rect(1, -31, 27, 6), 3, 3);
        dc.DrawEllipse(CreamBrush, SoftPen, new Point(13, -45.5), 5.2, 5.2);
        dc.Pop();
        dc.Pop();
    }

    private static void DrawCurlingStone(DrawingContext dc, float spin)
    {
        dc.DrawRoundedRectangle(GraniteBrush, OutlinePen, new Rect(-31, -27, 62, 27), 13, 13);
        dc.DrawRectangle(GraniteBandBrush, null, new Rect(-30.6, -16.5, 61.2, 5.5));
        // Flecks slide around the stone as it turns.
        for (var i = 0; i < 6; i++)
        {
            var a = spin + i * Math.PI / 3.0;
            if (Math.Cos(a) <= 0.05) continue;
            dc.DrawEllipse(GraniteFleckBrush, null, new Point(Math.Sin(a) * 27, i % 2 == 0 ? -21.5 : -6), 1.8 * Math.Cos(a) + 0.4, 1.4);
        }
        dc.DrawEllipse(CoralBrush, OutlinePen, new Point(0, -28), 9, 3);
        var reach = Math.Cos(spin) * 19;
        dc.DrawLine(HandleEdgePen, new Point(0, -29), new Point(0, -39));
        dc.DrawLine(HandleEdgePen, new Point(0, -39), new Point(reach, -40));
        dc.DrawLine(HandlePen, new Point(0, -29), new Point(0, -39));
        dc.DrawLine(HandlePen, new Point(0, -39), new Point(reach, -40));
        dc.DrawEllipse(ShineBrush, null, new Point(-18, -22.5), 5, 1.6);
    }

    private static void DrawBalloon(DrawingContext dc, float burner)
    {
        dc.DrawLine(RopePen, new Point(-9, -33), new Point(-9, -15));
        dc.DrawLine(RopePen, new Point(9, -33), new Point(9, -15));
        var tier = OpacityTier(burner, FlameTiers.Length);
        if (tier >= 0) dc.DrawGeometry(FlameTiers[tier], null, BalloonFlame);
        dc.DrawGeometry(TealBrush, OutlinePen, Envelope);
        dc.DrawGeometry(CreamBrush, null, EnvelopeMid);
        dc.DrawGeometry(CoralBrush, null, EnvelopeCenter);
        dc.DrawEllipse(ShineBrush, null, new Point(-25, -84), 3, 8);
        dc.DrawEllipse(SnowBrush, null, new Point(0, -105.5), 13, 3);
        dc.DrawRoundedRectangle(MustardBrush, SoftPen, new Rect(-11, -35, 22, 4.5), 2, 2);
        dc.DrawRoundedRectangle(WickerBrush, OutlinePen, new Rect(-12, -16, 24, 15), 3, 3);
        dc.DrawLine(WickerPen, new Point(-11, -10), new Point(11, -10));
        dc.DrawLine(WickerPen, new Point(-11, -6), new Point(11, -6));
        dc.DrawRoundedRectangle(SnowBrush, SoftPen, new Rect(-13.5, -18.5, 27, 4.5), 2, 2);
    }

    private static void DrawYarnBall(DrawingContext dc, float roll)
    {
        dc.PushTransform(FreezeFrame(new MatrixTransform(RotateAndMove(roll, 0, -21))));
        dc.DrawEllipse(YarnBrush, OutlinePen, new Point(0, 0), 20.5, 20.5);
        dc.DrawGeometry(null, YarnPen, YarnStrands);
        dc.Pop();
        dc.DrawEllipse(ShineBrush, null, new Point(-7, -30), 3.6, 2.4);
    }

    private static void DrawYarnTail(DrawingContext dc, RuntimeToy rt)
    {
        // The loose end trails behind the ball, and stretches as it speeds up.
        var s = (double)rt.Scale;
        var back = rt.Facing < 0f ? 1.0 : -1.0;
        var length = (24 + Math.Min(60, Math.Abs(rt.VelocityX) * 0.11)) * s;
        var rise = rt.InFlight ? Math.Clamp(-rt.VelocityY * 0.05, -26, 26) * s : 0;
        var previous = new Point(rt.X + back * 12 * s, rt.Y - 3 * s);
        for (var i = 1; i <= 8; i++)
        {
            var t = i / 8.0;
            var next = new Point(rt.X + back * (12 * s + length * t),
                rt.Y - (2.5 + Math.Sin(t * 9.0) * 2.0) * s + rise * t);
            dc.DrawLine(YarnTailPen, previous, next);
            previous = next;
        }
    }

    private static void DrawSnowOwl(DrawingContext dc, int hatStyle, int neckStyle, int faceStyle, float phase)
    {
        dc.DrawEllipse(MustardBrush, SoftPen, new Point(-10, -2.5), 7, 2.8);
        dc.DrawEllipse(MustardBrush, SoftPen, new Point(10, -2.5), 7, 2.8);
        dc.DrawGeometry(OwlBrush, SoftPen, OwlWingLeft);
        dc.DrawGeometry(OwlBrush, SoftPen, OwlWingRight);
        if (hatStyle != 0) dc.DrawGeometry(OwlBrush, SoftPen, OwlTufts);
        dc.DrawGeometry(OwlBrush, OutlinePen, OwlBody);
        dc.DrawGeometry(null, FeatherPen, OwlFeathers);

        switch (neckStyle)
        {
            case 1:
                dc.DrawGeometry(CoralBrush, SoftPen, OwlBow);
                dc.DrawEllipse(CoralBrush, SoftPen, new Point(0, -41), 3.4, 3.4);
                break;
            case 2:
                dc.DrawRoundedRectangle(PuffinBlackBrush, null, new Rect(-24, -45, 48, 4.5), 2, 2);
                dc.DrawEllipse(MustardBrush, OutlinePen, new Point(0, -38.5), 5, 5);
                dc.DrawLine(InkPen, new Point(0, -38), new Point(0, -35.5));
                break;
            default:
                dc.DrawRoundedRectangle(TealBrush, SoftPen, new Rect(-27, -47, 54, 8), 4, 4);
                dc.DrawRoundedRectangle(TealBrush, SoftPen, new Rect(9, -43, 9, 20), 3, 3);
                dc.DrawLine(CreamPen, new Point(10.5, -28), new Point(16.5, -28));
                break;
        }

        // The head turns slowly from side to side, as owls do.
        dc.PushTransform(FreezeFrame(new TranslateTransform(Math.Sin(phase * 0.55) * 2.4, 0)));
        dc.DrawEllipse(OwlDiscBrush, FeatherPen, new Point(-10, -60), 11.5, 11);
        dc.DrawEllipse(OwlDiscBrush, FeatherPen, new Point(10, -60), 11.5, 11);
        DrawOwlEye(dc, -10, faceStyle == 1);
        DrawOwlEye(dc, 10, faceStyle != 0);
        dc.DrawGeometry(MustardBrush, SoftPen, OwlBeak);
        dc.Pop();

        switch (hatStyle)
        {
            case 1:
                for (var i = 0; i < 7; i++)
                {
                    var x = -21 + i * 7;
                    dc.DrawEllipse(LeafBrush, SoftPen, new Point(x, -76 - Math.Cos(x / 15.0) * 4), 5.2, 3.2);
                }
                dc.DrawEllipse(CoralBrush, null, new Point(-7, -80), 2.3, 2.3);
                dc.DrawEllipse(CoralBrush, null, new Point(9, -79), 2.3, 2.3);
                break;
            case 2:
                dc.DrawEllipse(CoralBrush, OutlinePen, new Point(-28, -61), 6, 8);
                dc.DrawEllipse(CoralBrush, OutlinePen, new Point(28, -61), 6, 8);
                break;
            default:
                dc.DrawGeometry(CoralBrush, OutlinePen, OwlHat);
                dc.DrawRoundedRectangle(CreamBrush, SoftPen, new Rect(-23, -77, 46, 6.5), 3, 3);
                dc.DrawEllipse(CreamBrush, SoftPen, new Point(0, -89), 5, 4.2);
                break;
        }
    }

    private static void DrawOwlEye(DrawingContext dc, double x, bool closed)
    {
        if (closed)
        {
            dc.DrawLine(InkPen, new Point(x - 5, -60), new Point(x, -58));
            dc.DrawLine(InkPen, new Point(x, -58), new Point(x + 5, -60));
            return;
        }
        dc.DrawEllipse(OwlEyeBrush, SoftPen, new Point(x, -60), 6.4, 6.4);
        DrawEye(dc, x, -60, 3.7);
    }

    private static void DrawPaperCrane(DrawingContext dc, float strength, float phase, float alertness)
    {
        // 1 holds the wings up; lower values fold them down through the body line.
        var rest = 0.62 + 0.38 * Math.Clamp(alertness, 0f, 1f);
        var flap = Math.Clamp(rest + (Math.Cos(phase) * 0.85 - rest * 0.4) * Math.Clamp(strength, 0f, 1f), -0.6, 1.05);
        if (Math.Abs(flap) < 0.04) flap = 0.04;
        dc.PushTransform(FreezeFrame(new ScaleTransform(1, flap, 0, -21)));
        dc.DrawGeometry(PaperDarkBrush, PaperPen, CraneFarWing);
        dc.Pop();
        dc.DrawGeometry(PaperMidBrush, PaperPen, CraneTail);
        dc.DrawGeometry(PaperMidBrush, PaperPen, CraneNeck);
        dc.DrawGeometry(PaperDarkBrush, PaperPen, CraneHead);
        dc.DrawGeometry(PaperMidBrush, PaperPen, CraneBody);
        dc.DrawGeometry(PaperDarkBrush, PaperPen, CraneBelly);
        dc.PushTransform(FreezeFrame(new ScaleTransform(1, flap, 0, -20)));
        dc.DrawGeometry(PaperLightBrush, PaperPen, CraneNearWing);
        dc.DrawGeometry(PaperMidBrush, PaperPen, CraneNearFold);
        dc.Pop();
    }

    private static void DrawWalrus(DrawingContext dc, WalrusCoatStyle coat, PairState state, float wave, bool blinking)
    {
        var cinnamon = coat == WalrusCoatStyle.Cinnamon;
        var skin = cinnamon ? WalrusCinnamonBrush : WalrusSlateBrush;
        var fin = cinnamon ? WalrusCinnamonFin : WalrusSlateFin;
        dc.DrawGeometry(fin, OutlinePen, WalrusTail);
        dc.DrawGeometry(skin, OutlinePen, WalrusBody);
        dc.DrawEllipse(ShineBrush, null, new Point(-14, -37), 7, 1.6);

        dc.DrawGeometry(TuskBrush, SoftPen, TuskLeft);
        dc.DrawGeometry(TuskBrush, SoftPen, TuskRight);
        if (blinking || state == PairState.Nap)
        {
            dc.DrawLine(InkPen, new Point(22, -55), new Point(28, -55));
            dc.DrawLine(InkPen, new Point(43, -55), new Point(48, -55));
        }
        else
        {
            DrawEye(dc, 25, -55.5, 2.8);
            DrawEye(dc, 45, -55.5, 2.8);
        }
        dc.DrawEllipse(WalrusMuzzleBrush, SoftPen, new Point(30, -45), 8.6, 7);
        dc.DrawEllipse(WalrusMuzzleBrush, SoftPen, new Point(43, -45), 8.6, 7);
        dc.DrawEllipse(InkBrush, null, new Point(36.5, -50.5), 3.6, 2.4);
        for (var i = 0; i < 3; i++)
        {
            dc.DrawEllipse(InkBrush, null, new Point(26 + i * 3.4, -45 + i % 2 * 2.6), 0.7, 0.7);
            dc.DrawEllipse(InkBrush, null, new Point(41 + i * 3.4, -45 + i % 2 * 2.6), 0.7, 0.7);
        }
        dc.DrawGeometry(MustardBrush, OutlinePen, RainHat);
        dc.DrawLine(CreamPen, new Point(15, -69), new Point(49, -69));

        var lift = state switch
        {
            PairState.Wave => 128 + Math.Sin(wave) * 20,
            PairState.Toss => 150,
            _ => 8
        };
        dc.PushTransform(FreezeFrame(new MatrixTransform(RotateAndMove(lift * Math.PI / 180.0, 6, -29))));
        dc.DrawGeometry(fin, OutlinePen, WalrusFin);
        dc.Pop();
    }

    private static void DrawPuffin(DrawingContext dc, PairState state, float wave, bool blinking)
    {
        dc.DrawEllipse(PuffinFootBrush, SoftPen, new Point(-7, -2.6), 7, 2.7);
        dc.DrawEllipse(PuffinFootBrush, SoftPen, new Point(9, -2.6), 7, 2.7);
        dc.DrawGeometry(PuffinBlackBrush, OutlinePen, PuffinBody);
        dc.DrawGeometry(SnowBrush, null, PuffinBelly);
        dc.DrawEllipse(SnowBrush, null, new Point(5, -59), 9.6, 9);
        dc.DrawGeometry(CoralBrush, OutlinePen, PuffinBeak);
        dc.DrawGeometry(MustardBrush, null, PuffinBeakBand);
        if (blinking || state == PairState.Nap) dc.DrawLine(InkPen, new Point(4, -61), new Point(10, -61));
        else DrawEye(dc, 7, -61, 2.8);
        dc.DrawRoundedRectangle(TealBrush, SoftPen, new Rect(-20, -50, 39, 7), 3.5, 3.5);
        dc.DrawRoundedRectangle(TealBrush, SoftPen, new Rect(-17, -46, 8, 17), 3, 3);

        var lift = state switch
        {
            PairState.Wave => 100 + Math.Sin(wave) * 28,
            PairState.Toss => 135,
            _ => 6
        };
        dc.PushTransform(FreezeFrame(new MatrixTransform(RotateAndMove(lift * Math.PI / 180.0, -12, -38))));
        dc.DrawGeometry(PuffinBlackBrush, SoftPen, PuffinWing);
        dc.Pop();
    }

    private static void DrawEye(DrawingContext dc, double x, double y, double r)
    {
        dc.DrawEllipse(InkBrush, null, new Point(x, y), r, r);
        dc.DrawEllipse(ShineBrush, null, new Point(x + r * 0.32, y - r * 0.36), r * 0.34, r * 0.34);
    }

    private static void DrawTinyPrints(DrawingContext dc, RuntimeToy rt)
    {
        for (var i = 0; i < rt.TinyPrintCount; i++)
        {
            var p = rt.TinyPrints[i];
            var tier = OpacityTier(1.0 - p.Age / p.Lifetime, TinyPrintTiers.Length);
            if (tier < 0) continue;
            var side = i % 2 == 0 ? -1.6 : 1.6;
            dc.DrawEllipse(TinyPrintTiers[tier], null, new Point(p.X, p.Y + side), 3.2 * rt.Scale, 1.8 * rt.Scale);
        }
    }

    private static void DrawSteam(DrawingContext dc, RuntimeToy rt)
    {
        for (var i = 0; i < rt.SteamCount; i++)
        {
            var p = rt.SteamPuffs[i];
            var t = Math.Clamp(p.Age / p.Lifetime, 0.0, 1.0);
            var tier = OpacityTier(Math.Sin(t * Math.PI) * 0.85, SteamTiers.Length);
            if (tier >= 0) dc.DrawEllipse(SteamTiers[tier], null, new Point(p.X, p.Y), p.Radius, p.Radius);
        }
    }

    private static void DrawZzzBubbles(DrawingContext dc, RuntimeToy rt)
    {
        for (var i = 0; i < rt.ZzzCount; i++)
        {
            var z = rt.ZzzBubbles[i];
            var t = Math.Clamp(z.Age / z.Lifetime, 0.0, 1.0);
            var alpha = Math.Sin(t * Math.PI) * 0.85;
            if (alpha <= 0.02) continue;
            var tier = OpacityTier(alpha, ZzzPens.Length);
            if (tier < 0) continue;
            var pen = ZzzPens[tier];
            var s = z.Size * 0.5;
            dc.DrawLine(pen, new Point(z.X - s, z.Y - s), new Point(z.X + s, z.Y - s));
            dc.DrawLine(pen, new Point(z.X + s, z.Y - s), new Point(z.X - s, z.Y + s));
            dc.DrawLine(pen, new Point(z.X - s, z.Y + s), new Point(z.X + s, z.Y + s));
        }
    }

    private static void DrawTossedFish(DrawingContext dc, TossedFish fish)
    {
        var t = Math.Clamp(fish.Progress, 0f, 1f);
        var dx = (double)(fish.EndX - fish.StartX);
        var x = fish.StartX + dx * t;
        var y = fish.StartY + (fish.EndY - fish.StartY) * t - Math.Sin(t * Math.PI) * fish.ArcHeight;
        // Nose follows the arc, with a wriggle on top.
        var slope = (fish.EndY - fish.StartY) - Math.Cos(t * Math.PI) * Math.PI * fish.ArcHeight;
        var angle = Math.Atan2(slope, dx) + Math.Sin(t * 26) * 0.16;
        var matrix = Matrix.Identity;
        if (dx < 0) matrix.Scale(1, -1);
        matrix.Rotate(angle * (180.0 / Math.PI));
        matrix.Translate(x, y);
        dc.PushTransform(FreezeFrame(new MatrixTransform(matrix)));
        dc.DrawGeometry(FishBrush, OutlinePen, FishBody);
        dc.DrawEllipse(FishBellyBrush, null, new Point(1, 2.6), 6.5, 2);
        dc.DrawEllipse(InkBrush, null, new Point(7, -1.6), 1.3, 1.3);
        dc.Pop();
    }

    private static void DrawSparkles(DrawingContext dc, RuntimeToy rt)
    {
        for (var i = 0; i < rt.SparkleCount; i++)
        {
            var s = rt.Sparkles[i];
            var t = Math.Clamp(s.Age / s.Lifetime, 0.0, 1.0);
            var alpha = Math.Sin(t * Math.PI);
            if (alpha <= 0.02) continue;
            var tier = OpacityTier(alpha, SparklePens.Length);
            if (tier < 0) continue;
            var pen = SparklePens[tier];
            var r = (4.5 + 3.5 * alpha);
            dc.DrawLine(pen, new Point(s.X - r, s.Y), new Point(s.X + r, s.Y));
            dc.DrawLine(pen, new Point(s.X, s.Y - r), new Point(s.X, s.Y + r));
            dc.DrawEllipse(SparkleTiers[tier], null, new Point(s.X, s.Y), 1.8, 1.8);
        }
    }

    private static bool IsValidToyTransform(RuntimeToy rt) =>
        float.IsFinite(rt.X) && float.IsFinite(rt.Y) && float.IsFinite(rt.BaseY) &&
        float.IsFinite(rt.Scale) && rt.Scale > 0.05f &&
        float.IsFinite(rt.SquashX) && float.IsFinite(rt.SquashY);

    private static T Freeze<T>(T value) where T : Freezable
    {
        if (value.CanFreeze && !value.IsFrozen) value.Freeze();
        _frozenCount++;
        return value;
    }

    private static Pen FreezePen(Color color, double thickness)
    {
        var brush = Freeze(new SolidColorBrush(color));
        var pen = new Pen(brush, thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        return Freeze(pen);
    }

    private static LinearGradientBrush VerticalGradient(Color top, Color bottom) =>
        new(top, bottom, new Point(0, 0), new Point(0, 1));

    private static int OpacityTier(double opacity, int tiers)
    {
        if (!double.IsFinite(opacity) || opacity <= 0.01) return -1;
        return Math.Clamp((int)Math.Round(Math.Clamp(opacity, 0.0, 1.0) * (tiers - 1)), 0, tiers - 1);
    }

    private static Color ScaleAlpha(Color color, double scale) =>
        Color.FromArgb((byte)Math.Clamp(Math.Round(color.A * scale), 0, 255), color.R, color.G, color.B);

    private static Brush[] CreateRadialTiers(int count, Color inner, Color outer)
    {
        var result = new Brush[count];
        for (var i = 0; i < count; i++)
        {
            var factor = (i + 1) / (double)count;
            result[i] = Freeze(new RadialGradientBrush(ScaleAlpha(inner, factor), ScaleAlpha(outer, factor)));
        }
        return result;
    }

    private static Brush[] CreateThreeStopRadialTiers(int count, Color inner, Color mid, Color outer)
    {
        var result = new Brush[count];
        for (var i = 0; i < count; i++)
        {
            var factor = (i + 1) / (double)count;
            result[i] = Freeze(new RadialGradientBrush(new GradientStopCollection
            {
                new GradientStop(ScaleAlpha(inner, factor), 0.0),
                new GradientStop(ScaleAlpha(mid, factor), 0.45),
                new GradientStop(ScaleAlpha(outer, factor), 1.0)
            }));
        }
        return result;
    }

    private static Brush[] CreateAlphaBrushTiers(int count, byte maxAlpha, Color color)
    {
        var result = new Brush[count];
        for (var i = 0; i < count; i++)
        {
            var alpha = (byte)Math.Clamp(Math.Round((i + 1) / (double)count * maxAlpha), 0, 255);
            result[i] = Freeze(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)));
        }
        return result;
    }

    private static Pen[] CreateAlphaPenTiers(int count, byte maxAlpha, Color color, double thickness)
    {
        var result = new Pen[count];
        for (var i = 0; i < count; i++)
        {
            var alpha = (byte)Math.Clamp(Math.Round((i + 1) / (double)count * maxAlpha), 0, 255);
            result[i] = FreezePen(Color.FromArgb(alpha, color.R, color.G, color.B), thickness);
        }
        return result;
    }

    private static PathGeometry BuildPolygon(params Point[] pts)
    {
        var fig = new PathFigure { StartPoint = pts[0], IsClosed = true, IsFilled = true };
        for (var i = 1; i < pts.Length; i++)
            fig.Segments.Add(new LineSegment(pts[i], true));
        return new PathGeometry([fig]);
    }

    private static SolidColorBrush Solid(byte r, byte g, byte b, byte a = 255) =>
        Freeze(new SolidColorBrush(Color.FromArgb(a, r, g, b)));

    private static Geometry Shape(string data) => Freeze(Geometry.Parse(data));

    // Per-frame transforms are frozen too, but kept out of the static resource count.
    private static T FreezeFrame<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }

    private static Matrix RotateAndMove(double radians, double x, double y)
    {
        var m = Matrix.Identity;
        m.Rotate(radians * (180.0 / Math.PI));
        m.Translate(x, y);
        return m;
    }

    private static Geometry[] BuildIcicles()
    {
        var result = new Geometry[IcicleX.Length];
        for (var i = 0; i < result.Length; i++)
        {
            var x = IcicleX[i];
            result[i] = Freeze(BuildPolygon(
                new Point(x - 4.6, -85), new Point(x + 4.6, -85), new Point(x + 3.4, -85 + IcicleLength[i] * 0.45),
                new Point(x, -85 + IcicleLength[i]), new Point(x - 3.4, -85 + IcicleLength[i] * 0.5)));
        }
        return result;
    }

    private static PathGeometry BuildSpikyDome()
    {
        // Spines run from the tail over the back to just behind the face.
        var points = new List<Point> { new(18, -4) };
        const int spikes = 11;
        for (var i = 0; i <= spikes * 2; i++)
        {
            var a = Math.PI * (0.22 + 0.80 * i / (spikes * 2.0));
            var r = i % 2 == 0 ? 1.0 : 1.17;
            points.Add(new Point(-3 + Math.Cos(a) * 28 * r, -6 - Math.Sin(a) * 29 * r));
        }
        points.Add(new Point(-24, -3));
        return Freeze(BuildPolygon(points.ToArray()));
    }

    private static PathGeometry BuildSpikyBall()
    {
        const int spikes = 18;
        var points = new Point[spikes * 2];
        for (var i = 0; i < points.Length; i++)
        {
            var a = Math.PI * i / spikes;
            var r = i % 2 == 0 ? 20.0 : 24.0;
            points[i] = new Point(Math.Cos(a) * r, Math.Sin(a) * r);
        }
        return Freeze(BuildPolygon(points));
    }
}
