using System.Windows;
using System.Windows.Media;
using Frostsill.Windows.Desktop;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Frostsill.Windows.Toys;

/// <summary>
/// Handcrafted procedural WPF vector renderer for all 12 interactive toys and their ambient companions.
/// Every Brush, Gradient, Pen, and Geometry is pre-created and frozen for zero per-frame resource churn.
/// </summary>
public static class ToyRenderer
{
    private static int _frozenCount;

    // Shared ambient glows, shadows, and particles.
    private static readonly RadialGradientBrush GroundShadowBrush = Freeze(new RadialGradientBrush(
        Color.FromArgb(88, 12, 24, 42),
        Color.FromArgb(0, 12, 24, 42)));

    private static readonly Brush[] WarmGlowTiers = CreateThreeStopRadialTiers(12,
        Color.FromArgb(132, 255, 192, 92),
        Color.FromArgb(52, 255, 152, 48),
        Color.FromArgb(0, 255, 130, 32));

    private static readonly Brush[] LanternGlowTiers = CreateThreeStopRadialTiers(12,
        Color.FromArgb(165, 255, 226, 146),
        Color.FromArgb(62, 255, 174, 62),
        Color.FromArgb(0, 255, 160, 48));

    private static readonly Brush[] StarGlowTiers = CreateRadialTiers(10,
        Color.FromArgb(160, 255, 236, 150),
        Color.FromArgb(0, 255, 224, 120));

    private static readonly Brush[] SmokePuffTiers = CreateRadialTiers(12,
        Color.FromArgb(146, 236, 242, 249),
        Color.FromArgb(0, 220, 230, 242));

    private static readonly Brush[] PawPrintTiers = CreateRadialTiers(10,
        Color.FromArgb(118, 92, 118, 150),
        Color.FromArgb(0, 112, 138, 168));

    private static readonly Brush[] SparkleTiers = CreateAlphaBrushTiers(10, 245, Color.FromRgb(255, 248, 212));
    private static readonly SolidColorBrush SnowCapBrush = Freeze(new SolidColorBrush(Color.FromRgb(242, 247, 253)));
    private static readonly SolidColorBrush SnowShadeBrush = Freeze(new SolidColorBrush(Color.FromRgb(199, 218, 238)));
    private static readonly SolidColorBrush HighlightWhiteBrush = Freeze(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)));

    private static readonly RadialGradientBrush SnowballBrush = Freeze(CreateSnowballRadial());

    private static readonly Pen OutlinePen = FreezePen(Color.FromArgb(160, 28, 42, 60), 1.15);
    private static readonly Pen SoftOutlinePen = FreezePen(Color.FromArgb(120, 34, 52, 74), 0.9);
    private static readonly Pen WarmOutlinePen = FreezePen(Color.FromArgb(160, 74, 45, 28), 1.0);
    private static readonly Pen IceHighlightPen = FreezePen(Color.FromArgb(185, 255, 255, 255), 1.25);
    private static readonly Pen WirePen = FreezePen(Color.FromArgb(190, 44, 62, 84), 1.8);
    private static readonly Pen WireHighlightPen = FreezePen(Color.FromArgb(95, 206, 226, 244), 0.75);
    private static readonly TranslateTransform WireHighlightOffset = Freeze(new TranslateTransform(0, -0.8));
    private static readonly Pen[] ZzzPens = CreateAlphaPenTiers(10, 220, Color.FromRgb(224, 240, 255), 1.65);
    private static readonly Pen ChirpPen = FreezePen(Color.FromArgb(225, 240, 108, 86), 1.2);
    private static readonly Pen[] SparklePens = CreateAlphaPenTiers(10, 235, Color.FromRgb(255, 244, 186), 1.3);
    private static readonly SolidColorBrush MusicNoteBrush = Freeze(new SolidColorBrush(Color.FromRgb(230, 96, 78)));

    // Tree palette & geometries
    private static readonly LinearGradientBrush PineDarkBrush = Freeze(VerticalGradient(Color.FromRgb(32, 92, 72), Color.FromRgb(20, 62, 50)));
    private static readonly LinearGradientBrush PineMidBrush = Freeze(VerticalGradient(Color.FromRgb(42, 114, 88), Color.FromRgb(26, 76, 60)));
    private static readonly LinearGradientBrush PineLightBrush = Freeze(VerticalGradient(Color.FromRgb(56, 134, 102), Color.FromRgb(34, 92, 72)));
    private static readonly SolidColorBrush TrunkBrush = Freeze(new SolidColorBrush(Color.FromRgb(106, 68, 44)));
    private static readonly SolidColorBrush StarBrush = Freeze(new SolidColorBrush(Color.FromRgb(252, 212, 96)));
    private static readonly Pen GarlandPen = FreezePen(Color.FromArgb(200, 246, 220, 148), 1.5);
    private static readonly SolidColorBrush[] BaubleBrushes =
    [
        Freeze(new SolidColorBrush(Color.FromRgb(218, 68, 72))),
        Freeze(new SolidColorBrush(Color.FromRgb(244, 194, 72))),
        Freeze(new SolidColorBrush(Color.FromRgb(94, 178, 228))),
        Freeze(new SolidColorBrush(Color.FromRgb(198, 96, 152)))
    ];
    private static readonly PathGeometry TreeTierBottomGeo = Freeze(BuildTreeTier(-46, -18, 0, -68, 46, -18));
    private static readonly PathGeometry TreeTierMidGeo = Freeze(BuildTreeTier(-38, -48, 0, -94, 38, -48));
    private static readonly PathGeometry TreeTierTopGeo = Freeze(BuildTreeTier(-28, -76, 0, -118, 28, -76));
    private static readonly PathGeometry TreeSnowBottomGeo = Freeze(BuildSnowTipBand(-34, -30, 0, -68, 34, -30));
    private static readonly PathGeometry TreeSnowMidGeo = Freeze(BuildSnowTipBand(-26, -60, 0, -94, 26, -60));
    private static readonly PathGeometry TreeSnowTopGeo = Freeze(BuildSnowTipBand(-18, -88, 0, -118, 18, -88));
    private static readonly PathGeometry StarGeo = Freeze(BuildStarGeometry(0, -120, 9.5, 4.2));

    // Cabin palette & geometries
    private static readonly LinearGradientBrush LogWallBrush = Freeze(VerticalGradient(Color.FromRgb(154, 98, 62), Color.FromRgb(118, 72, 44)));
    private static readonly Pen LogStripePen = FreezePen(Color.FromArgb(115, 76, 44, 26), 1.0);
    private static readonly SolidColorBrush StoneChimneyBrush = Freeze(new SolidColorBrush(Color.FromRgb(126, 134, 146)));
    private static readonly SolidColorBrush StoneDarkBrush = Freeze(new SolidColorBrush(Color.FromRgb(92, 100, 114)));
    private static readonly SolidColorBrush RoofTimberBrush = Freeze(new SolidColorBrush(Color.FromRgb(84, 54, 38)));
    private static readonly SolidColorBrush DoorBrush = Freeze(new SolidColorBrush(Color.FromRgb(126, 52, 44)));
    private static readonly SolidColorBrush BrassBrush = Freeze(new SolidColorBrush(Color.FromRgb(238, 198, 108)));
    private static readonly Pen WreathPen = FreezePen(Color.FromRgb(46, 114, 72), 2.6);
    private static readonly LinearGradientBrush FireWindowBrush = Freeze(VerticalGradient(Color.FromRgb(255, 232, 142), Color.FromRgb(248, 166, 62)));
    private static readonly SolidColorBrush UnlitWindowBrush = Freeze(new SolidColorBrush(Color.FromRgb(64, 84, 108)));
    private static readonly PathGeometry CabinRoofGeo = Freeze(BuildPolygon(new Point(-65, -48), new Point(0, -96), new Point(65, -48)));
    private static readonly PathGeometry CabinSnowRoofGeo = Freeze(BuildCabinSnowRoof());
    private static readonly PathGeometry CabinDoorGeo = Freeze(BuildRoundedArchDoor(-11, -34, 22, 34));

    // Lantern palette & geometries
    private static readonly SolidColorBrush IronBrush = Freeze(new SolidColorBrush(Color.FromRgb(56, 66, 82)));
    private static readonly Pen IronThinPen = FreezePen(Color.FromRgb(48, 56, 70), 1.6);
    private static readonly SolidColorBrush GlassOffBrush = Freeze(new SolidColorBrush(Color.FromArgb(170, 148, 172, 196)));
    private static readonly LinearGradientBrush GlassOnBrush = Freeze(VerticalGradient(Color.FromArgb(230, 255, 238, 168), Color.FromArgb(230, 255, 186, 86)));
    private static readonly Brush[] FlameOuterTiers = CreateAlphaBrushTiers(10, 255, Color.FromRgb(255, 162, 54));
    private static readonly Brush[] FlameInnerTiers = CreateAlphaBrushTiers(10, 255, Color.FromRgb(255, 246, 186));
    private static readonly PathGeometry LanternHoodGeo = Freeze(BuildPolygon(new Point(-16, -54), new Point(0, -68), new Point(16, -54)));
    private static readonly PathGeometry LanternGlassGeo = Freeze(BuildPolygon(new Point(-12, -54), new Point(12, -54), new Point(9, -18), new Point(-9, -18)));
    private static readonly PathGeometry LanternFlameGeo = Freeze(BuildFlameGeometry());

    // Feeder & Robin palette & geometries
    private static readonly SolidColorBrush CedarBrush = Freeze(new SolidColorBrush(Color.FromRgb(164, 114, 74)));
    private static readonly SolidColorBrush CedarDarkBrush = Freeze(new SolidColorBrush(Color.FromRgb(118, 78, 48)));
    private static readonly SolidColorBrush SeedBrush = Freeze(new SolidColorBrush(Color.FromRgb(218, 182, 108)));
    private static readonly SolidColorBrush RobinBackBrush = Freeze(new SolidColorBrush(Color.FromRgb(94, 84, 78)));
    private static readonly SolidColorBrush RobinWingBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 66, 62)));
    private static readonly SolidColorBrush RobinBreastBrush = Freeze(new SolidColorBrush(Color.FromRgb(224, 92, 56)));
    private static readonly SolidColorBrush RobinBeakBrush = Freeze(new SolidColorBrush(Color.FromRgb(242, 184, 76)));
    private static readonly SolidColorBrush DarkEyeBrush = Freeze(new SolidColorBrush(Color.FromRgb(24, 30, 40)));
    private static readonly Pen RobinLegPen = FreezePen(Color.FromRgb(64, 52, 46), 1.3);
    private static readonly PathGeometry FeederRoofGeo = Freeze(BuildPolygon(new Point(-30, -66), new Point(0, -88), new Point(30, -66)));
    private static readonly PathGeometry FeederSnowGeo = Freeze(BuildSnowTipBand(-26, -68, 0, -88, 26, -68));

    // Fox palette & geometries
    private static readonly LinearGradientBrush FoxFurBrush = Freeze(VerticalGradient(Color.FromRgb(226, 114, 54), Color.FromRgb(186, 78, 32)));
    private static readonly SolidColorBrush FoxDarkBrush = Freeze(new SolidColorBrush(Color.FromRgb(58, 42, 38)));
    private static readonly SolidColorBrush FoxCreamBrush = Freeze(new SolidColorBrush(Color.FromRgb(252, 240, 224)));
    private static readonly SolidColorBrush FoxEarInnerBrush = Freeze(new SolidColorBrush(Color.FromRgb(244, 184, 160)));
    private static readonly PathGeometry FoxTailGeo = Freeze(BuildFoxTail());
    private static readonly PathGeometry FoxBodyGeo = Freeze(BuildFoxBody());
    private static readonly PathGeometry FoxSitBodyGeo = Freeze(BuildFoxSitBody());
    private static readonly PathGeometry FoxEarLeftGeo = Freeze(BuildPolygon(new Point(-8, -8), new Point(-3, -24), new Point(3, -10)));
    private static readonly PathGeometry FoxEarRightGeo = Freeze(BuildPolygon(new Point(2, -10), new Point(9, -24), new Point(12, -7)));

    // Sled palette & geometries
    private static readonly SolidColorBrush SledWoodBrush = Freeze(new SolidColorBrush(Color.FromRgb(176, 120, 72)));
    private static readonly SolidColorBrush SledWoodDarkBrush = Freeze(new SolidColorBrush(Color.FromRgb(124, 78, 42)));
    private static readonly Pen SledRunnerPen = FreezePen(Color.FromRgb(76, 88, 106), 3.0);
    private static readonly Pen SledRunnerHighlightPen = FreezePen(Color.FromArgb(165, 220, 232, 244), 1.0);
    private static readonly SolidColorBrush BlanketCrimsonBrush = Freeze(new SolidColorBrush(Color.FromRgb(196, 62, 68)));
    private static readonly Pen BlanketStripePen = FreezePen(Color.FromRgb(248, 224, 198), 1.6);
    private static readonly Pen RopePen = FreezePen(Color.FromRgb(218, 192, 148), 1.5);
    private static readonly PathGeometry SledRunnerGeo = Freeze(BuildSledRunner());

    // SkyTram palette & geometries
    private static readonly LinearGradientBrush SkyTramCrimsonBrush = Freeze(VerticalGradient(Color.FromRgb(208, 66, 64), Color.FromRgb(158, 40, 44)));
    private static readonly SolidColorBrush SkyTramCreamBrush = Freeze(new SolidColorBrush(Color.FromRgb(248, 242, 232)));
    private static readonly LinearGradientBrush SkyTramWindowBrush = Freeze(VerticalGradient(Color.FromRgb(255, 232, 152), Color.FromRgb(248, 184, 92)));
    private static readonly Pen SkyTramMetalPen = FreezePen(Color.FromRgb(64, 76, 94), 2.4);
    private static readonly SolidColorBrush SkiBlueBrush = Freeze(new SolidColorBrush(Color.FromRgb(68, 142, 196)));
    private static readonly SolidColorBrush SkiGoldBrush = Freeze(new SolidColorBrush(Color.FromRgb(236, 184, 76)));

    // Snowman customization palette & geometries
    private static readonly SolidColorBrush CarrotBrush = Freeze(new SolidColorBrush(Color.FromRgb(240, 128, 44)));
    private static readonly SolidColorBrush CheekBrush = Freeze(new SolidColorBrush(Color.FromArgb(120, 240, 128, 134)));
    private static readonly Pen TwigPen = FreezePen(Color.FromRgb(96, 66, 44), 2.2);
    private static readonly SolidColorBrush TopHatBrush = Freeze(new SolidColorBrush(Color.FromRgb(42, 48, 58)));
    private static readonly SolidColorBrush HollyGreenBrush = Freeze(new SolidColorBrush(Color.FromRgb(46, 128, 76)));
    private static readonly SolidColorBrush MittenCrimsonBrush = Freeze(new SolidColorBrush(Color.FromRgb(206, 68, 72)));
    private static readonly SolidColorBrush[] ScarfBrushes =
    [
        Freeze(new SolidColorBrush(Color.FromRgb(204, 58, 66))),
        Freeze(new SolidColorBrush(Color.FromRgb(68, 150, 206))),
        Freeze(new SolidColorBrush(Color.FromRgb(48, 136, 96)))
    ];
    private static readonly SolidColorBrush BeanieBrush = Freeze(new SolidColorBrush(Color.FromRgb(66, 128, 186)));
    private static readonly SolidColorBrush BucketHatBrush = Freeze(new SolidColorBrush(Color.FromRgb(82, 122, 102)));
    private static readonly Pen ScarfStripePen = FreezePen(Color.FromArgb(170, 255, 250, 240), 1.6);
    private static readonly PathGeometry BucketHatGeo = Freeze(BuildPolygon(new Point(-16, -90), new Point(-11, -104), new Point(11, -104), new Point(16, -90)));
    private static readonly PathGeometry CarrotNoseGeo = Freeze(BuildPolygon(new Point(-1, -80.5), new Point(13, -78), new Point(-1, -75.5)));

    // FrostCat palette & geometries
    private static readonly LinearGradientBrush CatFurBrush = Freeze(VerticalGradient(Color.FromRgb(248, 251, 255), Color.FromRgb(218, 230, 244)));
    private static readonly SolidColorBrush CatEarInnerBrush = Freeze(new SolidColorBrush(Color.FromRgb(244, 188, 198)));
    private static readonly SolidColorBrush CatNoseBrush = Freeze(new SolidColorBrush(Color.FromRgb(228, 132, 146)));
    private static readonly Pen CatStripePen = FreezePen(Color.FromArgb(110, 142, 166, 196), 2.2);
    private static readonly Pen CatWhiskerPen = FreezePen(Color.FromArgb(150, 96, 114, 136), 0.9);
    private static readonly PathGeometry CatTailGeo = Freeze(BuildCatTail());
    private static readonly PathGeometry CatEarLeftGeo = Freeze(BuildPolygon(new Point(6, -42), new Point(11, -54), new Point(17, -42)));
    private static readonly PathGeometry CatEarRightGeo = Freeze(BuildPolygon(new Point(21, -42), new Point(29, -54), new Point(33, -40)));

    // Giant palette (White & Cocoa)
    private static readonly LinearGradientBrush GiantWhiteFur = Freeze(VerticalGradient(Color.FromRgb(250, 253, 255), Color.FromRgb(214, 228, 246)));
    private static readonly SolidColorBrush GiantWhiteBelly = Freeze(new SolidColorBrush(Color.FromRgb(232, 242, 252)));
    private static readonly SolidColorBrush GiantWhiteFace = Freeze(new SolidColorBrush(Color.FromRgb(186, 206, 230)));
    private static readonly Pen GiantWhitePen = FreezePen(Color.FromArgb(155, 96, 122, 156), 1.2);

    private static readonly LinearGradientBrush GiantCocoaFur = Freeze(VerticalGradient(Color.FromRgb(152, 108, 76), Color.FromRgb(114, 76, 52)));
    private static readonly SolidColorBrush GiantCocoaBelly = Freeze(new SolidColorBrush(Color.FromRgb(204, 168, 134)));
    private static readonly SolidColorBrush GiantCocoaFace = Freeze(new SolidColorBrush(Color.FromRgb(186, 146, 112)));
    private static readonly Pen GiantCocoaPen = FreezePen(Color.FromArgb(170, 74, 48, 32), 1.2);

    private static readonly SolidColorBrush GiantHornBrush = Freeze(new SolidColorBrush(Color.FromRgb(242, 230, 198)));
    private static readonly SolidColorBrush GiantMouthBrush = Freeze(new SolidColorBrush(Color.FromRgb(74, 52, 56)));
    private static readonly SolidColorBrush GiantPalScarfBrush = Freeze(new SolidColorBrush(Color.FromRgb(64, 164, 194)));
    private static readonly PathGeometry GiantHornLeftGeo = Freeze(BuildHorn(-1));
    private static readonly PathGeometry GiantHornRightGeo = Freeze(BuildHorn(1));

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

        // Pass 1: upper alpine cable wires behind sky trams, plus fox pawprints & cabin smoke.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;

            if (rt.Kind == ToyKind.SkyTram)
                DrawCableWire(dc, rt);
            else if (rt.Kind == ToyKind.Fox && rt.PawPrintCount > 0)
                DrawPawPrints(dc, rt);
            else if (rt.Kind == ToyKind.Cabin && rt.SmokeCount > 0)
                DrawSmokePuffs(dc, rt);
        }

        // Pass 2: grounding contact shadows & ambient warm glow pools.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;

            if (rt.Kind != ToyKind.SkyTram)
            {
                var shadowScale = Math.Clamp(1f + rt.HopOffset * 0.008f, 0.45f, 1f);
                var rx = rt.ScaledWidth * 0.44 * shadowScale;
                var ry = Math.Max(4.0, rt.ScaledWidth * 0.085 * shadowScale);
                dc.DrawEllipse(GroundShadowBrush, null, new Point(rt.X, rt.BaseY - 1.0), rx, ry);
            }

            if (rt.Kind == ToyKind.Cabin && rt.WarmGlow > 0.02f)
            {
                var tier = OpacityTier(rt.WarmGlow * (0.55 + 0.35 * rt.FireFlicker), WarmGlowTiers.Length);
                if (tier >= 0)
                    dc.DrawEllipse(WarmGlowTiers[tier], null, new Point(rt.X - rt.ScaledWidth * 0.2, rt.BaseY - rt.ScaledHeight * 0.35),
                        rt.ScaledWidth * 0.92, rt.ScaledHeight * 0.72);
            }
            else if (rt.Kind == ToyKind.Lantern && rt.WarmGlow > 0.02f)
            {
                var tier = OpacityTier(rt.WarmGlow * 0.9, LanternGlowTiers.Length);
                if (tier >= 0)
                    dc.DrawEllipse(LanternGlowTiers[tier], null, new Point(rt.X, rt.BaseY - rt.ScaledHeight * 0.48),
                        rt.ScaledWidth * 1.45, rt.ScaledHeight * 0.92);
            }
        }

        // Pass 3: toy bodies.
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;

            DrawToyBody(dc, rt);
        }

        // Pass 4: world-space companions & flying FX (Robin, Giant snowballs, Zzz, Sparkles).
        for (var i = 0; i < toys.Count; i++)
        {
            var rt = toys[i];
            if (!IsValidToyTransform(rt)) continue;

            if (rt.Kind == ToyKind.Feeder && rt.RobinState != RobinState.Hidden)
                DrawRobin(dc, rt);
            if ((rt.Kind == ToyKind.Giant || rt.Kind == ToyKind.GiantPal))
            {
                if (rt.ZzzCount > 0) DrawZzzBubbles(dc, rt);
                if (rt.HasActiveSnowball) DrawTossedSnowball(dc, rt.ActiveSnowball);
            }
            if (rt.SparkleCount > 0)
                DrawSparkles(dc, rt);
        }
    }

    internal static void DrawToyIcon(DrawingContext dc, ToyKind kind, Rect bounds, GiantFurStyle fur = GiantFurStyle.White)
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

        var matrix = new Matrix(scale, 0, 0, scale, originX, originY);
        var xf = new MatrixTransform(matrix);
        xf.Freeze();
        dc.PushTransform(xf);

        switch (kind)
        {
            case ToyKind.Tree:
                DrawTreeLocal(dc, 0f, 0f);
                break;
            case ToyKind.Cabin:
                DrawCabinLocal(dc, true, 0.88f);
                break;
            case ToyKind.Lantern:
                DrawLanternLocal(dc, true, 1f);
                break;
            case ToyKind.Feeder:
                DrawFeederLocal(dc);
                DrawRobinLocal(dc, 10, -46, 1, 0, 0, false, false);
                break;
            case ToyKind.Fox:
                DrawFoxLocal(dc, FoxState.Sit, 0f, 0f, false);
                break;
            case ToyKind.Sled:
                DrawSledLocal(dc);
                break;
            case ToyKind.SkyTram:
                DrawSkyTramLocal(dc);
                break;
            case ToyKind.Snowball:
                DrawSnowballLocal(dc, 0.4f);
                break;
            case ToyKind.Snowman:
                DrawSnowmanLocal(dc, 0, 0, 0, 0f);
                break;
            case ToyKind.FrostCat:
                DrawFrostCatLocal(dc, 0f, false, 0.4f);
                break;
            case ToyKind.Giant:
                DrawGiantLocal(dc, false, fur, GiantState.Wave, 0.8f, false);
                break;
            case ToyKind.GiantPal:
                DrawGiantLocal(dc, true, fur, GiantState.Wave, 1.2f, false);
                break;
        }

        dc.Pop();
    }

    private static void DrawToyBody(DrawingContext dc, RuntimeToy rt)
    {
        var sx = (double)rt.Scale * rt.SquashX;
        var sy = (double)rt.Scale * rt.SquashY;
        var facingSign = (rt.Kind is ToyKind.Fox or ToyKind.Sled) && rt.Facing < 0f ? -1.0 : 1.0;

        Matrix matrix;
        if (rt.Kind == ToyKind.SkyTram)
        {
            // Rotate pendulum around top pulley pin at (rt.X, rt.BaseY - rt.ScaledHeight).
            var pinY = rt.BaseY - rt.ScaledHeight;
            matrix = Matrix.Identity;
            matrix.Scale(sx, sy);
            matrix.Translate(0, rt.Height * sy);
            matrix.Rotate(rt.CableSway * (180.0 / Math.PI));
            matrix.Translate(rt.X, pinY);
        }
        else
        {
            matrix = Matrix.Identity;
            matrix.Scale(sx * facingSign, sy);
            if (MathF.Abs(rt.TiltAngle) > 0.002f)
                matrix.Rotate(rt.TiltAngle * (180.0 / Math.PI));
            matrix.Translate(rt.X, rt.Y);
        }

        var xf = new MatrixTransform(matrix);
        xf.Freeze();
        dc.PushTransform(xf);

        switch (rt.Kind)
        {
            case ToyKind.Tree:
                DrawTreeLocal(dc, rt.BaubleSwing, rt.AnimPhase);
                break;
            case ToyKind.Cabin:
                DrawCabinLocal(dc, rt.IsLit, rt.FireFlicker);
                break;
            case ToyKind.Lantern:
                DrawLanternLocal(dc, rt.IsLit, rt.WarmGlow);
                break;
            case ToyKind.Feeder:
                DrawFeederLocal(dc);
                break;
            case ToyKind.Fox:
                DrawFoxLocal(dc, rt.FoxState, rt.AnimPhase, rt.EarPerk, rt.HopOffset < -2f);
                break;
            case ToyKind.Sled:
                DrawSledLocal(dc);
                break;
            case ToyKind.SkyTram:
                DrawSkyTramLocal(dc);
                break;
            case ToyKind.Snowball:
                DrawSnowballLocal(dc, rt.AnimPhase);
                break;
            case ToyKind.Snowman:
                DrawSnowmanLocal(dc, rt.HatStyle, rt.ScarfStyle, rt.FaceStyle, rt.AnimPhase);
                break;
            case ToyKind.FrostCat:
                DrawFrostCatLocal(dc, rt.AnimPhase, rt.IsBlinking, rt.EarPerk);
                break;
            case ToyKind.Giant:
                DrawGiantLocal(dc, false, rt.GiantFur, rt.GiantState, rt.WavePhase, rt.IsBlinking);
                break;
            case ToyKind.GiantPal:
                DrawGiantLocal(dc, true, rt.GiantFur, rt.GiantState, rt.WavePhase, rt.IsBlinking);
                break;
        }

        dc.Pop();
    }

    private static void DrawTreeLocal(DrawingContext dc, float baubleSwing, float phase)
    {
        // Sturdy timber trunk
        dc.DrawRoundedRectangle(TrunkBrush, WarmOutlinePen, new Rect(-8, -22, 16, 22), 2, 2);

        // Layered spruce boughs + snow cushions
        dc.DrawGeometry(PineDarkBrush, SoftOutlinePen, TreeTierBottomGeo);
        dc.DrawGeometry(SnowCapBrush, null, TreeSnowBottomGeo);
        dc.DrawGeometry(PineMidBrush, SoftOutlinePen, TreeTierMidGeo);
        dc.DrawGeometry(SnowCapBrush, null, TreeSnowMidGeo);
        dc.DrawGeometry(PineLightBrush, SoftOutlinePen, TreeTierTopGeo);
        dc.DrawGeometry(SnowCapBrush, null, TreeSnowTopGeo);

        // Warm golden garland swags
        dc.DrawLine(GarlandPen, new Point(-24, -40), new Point(22, -34));
        dc.DrawLine(GarlandPen, new Point(-18, -68), new Point(16, -62));
        dc.DrawLine(GarlandPen, new Point(-10, -94), new Point(10, -88));

        // Swinging glossy baubles
        var swingOffset = baubleSwing * 9.0;
        DrawBauble(dc, -26 + swingOffset * 0.7, -28, 4.6, 0);
        DrawBauble(dc, -2 + swingOffset * 0.6, -34, 4.8, 1);
        DrawBauble(dc, 24 + swingOffset * 0.8, -26, 4.5, 2);
        DrawBauble(dc, -18 + swingOffset * 0.9, -58, 4.2, 3);
        DrawBauble(dc, 12 + swingOffset, -54, 4.4, 0);
        DrawBauble(dc, -8 + swingOffset * 1.1, -84, 3.8, 1);
        DrawBauble(dc, 9 + swingOffset * 1.1, -80, 3.6, 2);

        // Star topper glow
        var pulse = 0.72 + 0.18 * Math.Sin(phase * 2.4);
        var starTier = OpacityTier(pulse, StarGlowTiers.Length);
        if (starTier >= 0)
            dc.DrawEllipse(StarGlowTiers[starTier], null, new Point(0, -120), 17, 17);
        dc.DrawGeometry(StarBrush, WarmOutlinePen, StarGeo);
    }

    private static void DrawBauble(DrawingContext dc, double x, double y, double r, int colorIndex)
    {
        dc.DrawLine(SoftOutlinePen, new Point(x, y - r - 2), new Point(x, y - r));
        dc.DrawEllipse(BaubleBrushes[colorIndex % BaubleBrushes.Length], SoftOutlinePen, new Point(x, y), r, r);
        dc.DrawEllipse(HighlightWhiteBrush, null, new Point(x - r * 0.32, y - r * 0.32), r * 0.3, r * 0.28);
    }

    private static void DrawCabinLocal(DrawingContext dc, bool isLit, float flicker)
    {
        // Stone chimney behind roof peak
        dc.DrawRoundedRectangle(StoneChimneyBrush, OutlinePen, new Rect(28, -94, 18, 42), 2, 2);
        dc.DrawRoundedRectangle(StoneDarkBrush, null, new Rect(26, -98, 22, 6), 2, 2);
        dc.DrawRoundedRectangle(SnowCapBrush, null, new Rect(25, -100, 12, 4), 2, 2);

        // Timber log wall
        dc.DrawRoundedRectangle(LogWallBrush, WarmOutlinePen, new Rect(-54, -50, 108, 50), 3, 3);
        for (var y = -42; y <= -8; y += 8)
            dc.DrawLine(LogStripePen, new Point(-53, y), new Point(53, y));

        // Corner log ends
        for (var y = -46; y <= -6; y += 10)
        {
            dc.DrawEllipse(RoofTimberBrush, WarmOutlinePen, new Point(-54, y), 3.6, 3.2);
            dc.DrawEllipse(RoofTimberBrush, WarmOutlinePen, new Point(54, y), 3.6, 3.2);
        }

        // Door & festive wreath
        dc.DrawGeometry(DoorBrush, WarmOutlinePen, CabinDoorGeo);
        dc.DrawEllipse(BrassBrush, null, new Point(6, -15), 2.1, 2.1);
        dc.DrawEllipse(null, WreathPen, new Point(0, -23), 4.6, 4.6);
        dc.DrawEllipse(MittenCrimsonBrush, null, new Point(0, -18), 1.6, 1.6);

        // Paned windows
        var winBrush = isLit ? (Brush)FireWindowBrush : UnlitWindowBrush;
        DrawCabinWindow(dc, -41, -34, 21, 18, winBrush, isLit, flicker);
        DrawCabinWindow(dc, 20, -34, 21, 18, winBrush, isLit, flicker);

        // Steep gable roof + thick snow blanket
        dc.DrawGeometry(RoofTimberBrush, WarmOutlinePen, CabinRoofGeo);
        dc.DrawGeometry(SnowCapBrush, SoftOutlinePen, CabinSnowRoofGeo);

        // Attic round window
        dc.DrawEllipse(winBrush, WarmOutlinePen, new Point(0, -64), 7.5, 7.5);
        dc.DrawLine(WarmOutlinePen, new Point(-7, -64), new Point(7, -64));
        dc.DrawLine(WarmOutlinePen, new Point(0, -71), new Point(0, -57));

        // Delicate icicles along roof eaves
        DrawIcicle(dc, -50, -48, 8);
        DrawIcicle(dc, -36, -48, 6);
        DrawIcicle(dc, 34, -48, 7);
        DrawIcicle(dc, 48, -48, 9);

        // Front snowbank step
        dc.DrawEllipse(SnowCapBrush, null, new Point(-42, -1), 16, 4.5);
        dc.DrawEllipse(SnowCapBrush, null, new Point(44, -1), 14, 4);
    }

    private static void DrawCabinWindow(DrawingContext dc, double x, double y, double w, double h, Brush fill, bool isLit, float flicker)
    {
        dc.DrawRoundedRectangle(fill, WarmOutlinePen, new Rect(x, y, w, h), 2, 2);
        if (isLit)
        {
            var glowTier = OpacityTier(0.45 + 0.35 * flicker, WarmGlowTiers.Length);
            if (glowTier >= 0)
                dc.DrawEllipse(WarmGlowTiers[glowTier], null, new Point(x + w * 0.5, y + h * 0.5), w * 1.1, h * 1.1);
        }
        dc.DrawLine(WarmOutlinePen, new Point(x + w * 0.5, y), new Point(x + w * 0.5, y + h));
        dc.DrawLine(WarmOutlinePen, new Point(x, y + h * 0.5), new Point(x + w, y + h * 0.5));
        dc.DrawRoundedRectangle(SnowCapBrush, null, new Rect(x - 1.5, y + h - 1, w + 3, 3.5), 1.5, 1.5);
    }

    private static void DrawIcicle(DrawingContext dc, double x, double y, double length)
    {
        dc.DrawLine(IceHighlightPen, new Point(x, y), new Point(x, y + length));
    }

    private static void DrawLanternLocal(DrawingContext dc, bool isLit, float warmGlow)
    {
        // Foot base & pedestal
        dc.DrawRoundedRectangle(IronBrush, OutlinePen, new Rect(-14, -7, 28, 7), 2.5, 2.5);
        dc.DrawRoundedRectangle(IronBrush, OutlinePen, new Rect(-11, -18, 22, 11), 2, 2);

        // Glass housing
        dc.DrawGeometry(isLit ? (Brush)GlassOnBrush : GlassOffBrush, IronThinPen, LanternGlassGeo);

        // Candle & flame when lit
        dc.DrawRoundedRectangle(SnowCapBrush, null, new Rect(-3.2, -30, 6.4, 12), 1, 1);
        if (isLit && warmGlow > 0.05f)
        {
            var glowTier = OpacityTier(warmGlow, LanternGlowTiers.Length);
            if (glowTier >= 0)
            {
                dc.DrawEllipse(LanternGlowTiers[glowTier], null, new Point(0, -37), 20, 20);
                dc.DrawGeometry(FlameOuterTiers[OpacityTier(warmGlow, FlameOuterTiers.Length)], null, LanternFlameGeo);
                dc.DrawEllipse(FlameInnerTiers[OpacityTier(warmGlow, FlameInnerTiers.Length)], null, new Point(0, -36), 2.3, 4.2);
            }
        }

        // Cage ribs
        dc.DrawLine(IronThinPen, new Point(-11, -54), new Point(-8.5, -18));
        dc.DrawLine(IronThinPen, new Point(11, -54), new Point(8.5, -18));
        dc.DrawLine(IronThinPen, new Point(0, -54), new Point(0, -18));

        // Hood & snow cap + bail ring
        dc.DrawGeometry(IronBrush, OutlinePen, LanternHoodGeo);
        dc.DrawEllipse(SnowCapBrush, null, new Point(-4, -61), 9.5, 3.2);
        dc.DrawEllipse(null, IronThinPen, new Point(0, -72), 4.5, 4.5);
    }

    private static void DrawFeederLocal(DrawingContext dc)
    {
        // Timber post + footing snow
        dc.DrawRoundedRectangle(CedarDarkBrush, WarmOutlinePen, new Rect(-5, -46, 10, 46), 2, 2);
        dc.DrawEllipse(SnowCapBrush, null, new Point(0, -2), 16, 4.5);

        // Seed tray (top perch sits right at y = -46!)
        dc.DrawRoundedRectangle(CedarBrush, WarmOutlinePen, new Rect(-26, -46, 52, 8), 2, 2);
        dc.DrawEllipse(SeedBrush, null, new Point(0, -45), 18, 3.4);

        // Side posts supporting roof
        dc.DrawRoundedRectangle(CedarDarkBrush, null, new Rect(-19, -68, 4, 22), 1, 1);
        dc.DrawRoundedRectangle(CedarDarkBrush, null, new Rect(15, -68, 4, 22), 1, 1);

        // Gable roof + snow cap
        dc.DrawGeometry(CedarBrush, WarmOutlinePen, FeederRoofGeo);
        dc.DrawGeometry(SnowCapBrush, null, FeederSnowGeo);
    }

    private static void DrawRobin(DrawingContext dc, RuntimeToy rt)
    {
        var isFlying = rt.RobinState is RobinState.FlyIn or RobinState.FlyOut;
        var isPecking = rt.RobinState == RobinState.Peck;
        var isChirping = rt.RobinState == RobinState.Chirp || rt.RobinChirpTimer > 0.1f;

        var matrix = new Matrix(rt.Scale, 0, 0, rt.Scale, rt.RobinX, rt.RobinY);
        var xf = new MatrixTransform(matrix);
        xf.Freeze();
        dc.PushTransform(xf);
        DrawRobinLocal(dc, 0, 0, rt.RobinFacing, rt.RobinWingPhase, rt.RobinPeckPhase, isFlying, isPecking, isChirping);
        dc.Pop();
    }

    private static void DrawRobinLocal(
        DrawingContext dc,
        double ox,
        double oy,
        float facing,
        float wingPhase,
        float peckPhase,
        bool isFlying,
        bool isPecking,
        bool isChirping = false)
    {
        var dir = facing >= 0f ? 1.0 : -1.0;
        var peckTilt = isPecking ? Math.Max(0, Math.Sin(peckPhase)) * 28.0 : 0.0;
        var matrix = Matrix.Identity;
        matrix.Scale(dir, 1.0);
        if (peckTilt > 0.1) matrix.Rotate(peckTilt);
        matrix.Translate(ox, oy);

        var xf = new MatrixTransform(matrix);
        xf.Freeze();
        dc.PushTransform(xf);

        // Legs when perched
        if (!isFlying)
        {
            dc.DrawLine(RobinLegPen, new Point(-2, -6), new Point(-3, 0));
            dc.DrawLine(RobinLegPen, new Point(2, -6), new Point(3, 0));
        }

        // Tail
        dc.DrawLine(RobinLegPen, new Point(-7, -11), new Point(-16, -15));
        dc.DrawLine(RobinLegPen, new Point(-7, -9), new Point(-15, -11));

        // Plump body + bright orange breast
        dc.DrawEllipse(RobinBackBrush, SoftOutlinePen, new Point(0, -12), 9.5, 7.6);
        dc.DrawEllipse(RobinBreastBrush, null, new Point(3.8, -11.2), 6.2, 5.8);

        // Wing (flaps when flying!)
        var flapY = isFlying ? Math.Sin(wingPhase) * 9.0 : 0.0;
        dc.DrawEllipse(RobinWingBrush, SoftOutlinePen, new Point(-2, -13 - flapY), 7.2, isFlying ? 3.5 : 4.2);

        // Head + beak + bright dark eye
        dc.DrawEllipse(RobinBackBrush, SoftOutlinePen, new Point(6.5, -19), 5.6, 5.2);
        dc.DrawLine(ChirpPen, new Point(11.5, -19.2), new Point(16.2, isChirping ? -21.0 : -18.5));
        dc.DrawEllipse(RobinBeakBrush, null, new Point(12.2, -19.0), 2.8, 1.4);
        dc.DrawEllipse(DarkEyeBrush, null, new Point(8.4, -20.0), 1.3, 1.3);
        dc.DrawEllipse(HighlightWhiteBrush, null, new Point(8.9, -20.4), 0.45, 0.45);

        // Tiny musical chirp note
        if (isChirping)
        {
            dc.DrawEllipse(MusicNoteBrush, null, new Point(19, -28), 2.1, 1.6);
            dc.DrawLine(ChirpPen, new Point(21, -28), new Point(21, -35));
            dc.DrawLine(ChirpPen, new Point(21, -35), new Point(24, -33.5));
        }

        dc.Pop();
    }

    private static void DrawFoxLocal(DrawingContext dc, FoxState state, float phase, float earPerk, bool airborne)
    {
        var isSitting = state == FoxState.Sit;
        var isSniffing = state == FoxState.Sniff;
        var isWalking = state is FoxState.Walk or FoxState.Enter or FoxState.Startled;
        var stride = isWalking ? Math.Sin(phase * (state == FoxState.Startled ? 18.0 : 9.0)) : 0.0;

        // Fluffy white-tipped tail (flares upward when startled!)
        var tailAngle = state == FoxState.Startled
            ? 24.0
            : Math.Sin(phase * 2.8) * 6.0;
        var tailXf = new MatrixTransform(CreateRotateAt(tailAngle, -14, isSitting ? -16 : -22));
        tailXf.Freeze();
        dc.PushTransform(tailXf);
        dc.DrawGeometry(FoxFurBrush, WarmOutlinePen, FoxTailGeo);
        dc.DrawEllipse(FoxCreamBrush, null, new Point(-35, -31), 5.6, 4.2);
        dc.Pop();

        // Legs
        if (!isSitting)
        {
            DrawFoxLeg(dc, -12 + stride * 4, airborne ? -10 : 0);
            DrawFoxLeg(dc, 10 - stride * 4, airborne ? -10 : 0);
            DrawFoxLeg(dc, -6 - stride * 4, airborne ? -8 : 0);
            DrawFoxLeg(dc, 15 + stride * 4, airborne ? -8 : 0);
        }
        else
        {
            DrawFoxLeg(dc, 8, 0);
            DrawFoxLeg(dc, 14, 0);
        }

        // Body & cream chest ruff
        var bodyY = isSitting ? -18.0 : -22.0;
        dc.DrawGeometry(FoxFurBrush, WarmOutlinePen, isSitting ? FoxSitBodyGeo : FoxBodyGeo);
        dc.DrawEllipse(FoxCreamBrush, null, new Point(isSitting ? 10 : 14, bodyY + 1), isSitting ? 8.5 : 9, isSitting ? 9.5 : 8);

        // Head (bows down when sniffing!)
        var headX = isSniffing ? 26.0 : (isSitting ? 14.0 : 21.0);
        var headY = isSniffing ? -22.0 : (isSitting ? -37.0 : -33.0);
        var headMat = Matrix.Identity;
        headMat.Rotate(isSniffing ? 22.0 : -earPerk * 6.0);
        headMat.Translate(headX, headY);
        var headXf = new MatrixTransform(headMat);
        headXf.Freeze();
        dc.PushTransform(headXf);
        dc.DrawGeometry(FoxFurBrush, WarmOutlinePen, FoxEarLeftGeo);
        dc.DrawEllipse(FoxEarInnerBrush, null, new Point(-2.7, -14.5), 1.9, 3.6);
        dc.DrawGeometry(FoxFurBrush, WarmOutlinePen, FoxEarRightGeo);
        dc.DrawEllipse(FoxEarInnerBrush, null, new Point(7.8, -14.2), 1.9, 3.6);
        dc.DrawEllipse(FoxFurBrush, WarmOutlinePen, new Point(0, 0), 12.5, 9.6);
        dc.DrawEllipse(FoxCreamBrush, null, new Point(5.5, 3.0), 8.2, 5.2);
        // Snout & nose
        dc.DrawEllipse(FoxCreamBrush, null, new Point(12.5, 1.5), 5.5, 3.4);
        dc.DrawEllipse(FoxDarkBrush, null, new Point(16.8, 0.5), 2.2, 1.8);
        // Eyes
        dc.DrawEllipse(DarkEyeBrush, null, new Point(6.5, -2.5), 1.6, 1.6);
        dc.DrawEllipse(HighlightWhiteBrush, null, new Point(7.0, -3.0), 0.5, 0.5);
        dc.Pop();
    }

    private static void DrawFoxLeg(DrawingContext dc, double x, double footY)
    {
        dc.DrawRoundedRectangle(FoxFurBrush, null, new Rect(x - 2.6, footY - 17, 5.2, 13), 2, 2);
        dc.DrawRoundedRectangle(FoxDarkBrush, null, new Rect(x - 2.8, footY - 5.5, 5.6, 5.5), 2, 2);
    }

    private static void DrawPawPrints(DrawingContext dc, RuntimeToy rt)
    {
        for (var i = 0; i < rt.PawPrintCount; i++)
        {
            var p = rt.PawPrints[i];
            var alpha = Math.Clamp(1.0 - p.Age / p.Lifetime, 0.0, 1.0) * 0.72;
            var tier = OpacityTier(alpha, PawPrintTiers.Length);
            if (tier < 0) continue;
            var brush = PawPrintTiers[tier];
            dc.DrawEllipse(brush, null, new Point(p.X, p.Y), 4.6, 2.3);
            dc.DrawEllipse(brush, null, new Point(p.X + (p.FlipX ? -4 : 4), p.Y - 1.5), 1.7, 1.2);
            dc.DrawEllipse(brush, null, new Point(p.X + (p.FlipX ? -2 : 2), p.Y + 1.5), 1.5, 1.1);
        }
    }

    private static void DrawSmokePuffs(DrawingContext dc, RuntimeToy rt)
    {
        for (var i = 0; i < rt.SmokeCount; i++)
        {
            var p = rt.SmokePuffs[i];
            var t = Math.Clamp(p.Age / p.Lifetime, 0.0, 1.0);
            var alpha = Math.Sin(t * Math.PI) * 0.65;
            if (alpha <= 0.01) continue;
            var tier = OpacityTier(alpha, SmokePuffTiers.Length);
            if (tier < 0) continue;
            dc.DrawEllipse(SmokePuffTiers[tier], null, new Point(p.X, p.Y), p.Radius, p.Radius * 0.85);
        }
    }

    private static void DrawSledLocal(DrawingContext dc)
    {
        // Curved steel runner + highlight
        dc.DrawGeometry(null, SledRunnerPen, SledRunnerGeo);
        dc.DrawGeometry(null, SledRunnerHighlightPen, SledRunnerGeo);

        // Wooden risers
        dc.DrawRoundedRectangle(SledWoodDarkBrush, WarmOutlinePen, new Rect(-26, -21, 5, 15), 1.5, 1.5);
        dc.DrawRoundedRectangle(SledWoodDarkBrush, WarmOutlinePen, new Rect(14, -21, 5, 15), 1.5, 1.5);

        // Slatted deck
        dc.DrawRoundedRectangle(SledWoodBrush, WarmOutlinePen, new Rect(-38, -24, 72, 7), 2.5, 2.5);
        dc.DrawLine(WarmOutlinePen, new Point(-18, -24), new Point(-18, -17));
        dc.DrawLine(WarmOutlinePen, new Point(2, -24), new Point(2, -17));

        // Cozy crimson wool blanket cushion
        dc.DrawRoundedRectangle(BlanketCrimsonBrush, WarmOutlinePen, new Rect(-30, -33, 38, 10), 4, 4);
        dc.DrawLine(BlanketStripePen, new Point(-22, -32.5), new Point(-22, -23.5));
        dc.DrawLine(BlanketStripePen, new Point(-14, -32.5), new Point(-14, -23.5));

        // Front pull rope & handle
        dc.DrawLine(RopePen, new Point(36, -15), new Point(44, -24));
        dc.DrawEllipse(SledWoodDarkBrush, null, new Point(44, -24), 2.8, 2.8);

        // Light snow dusting on front curl
        dc.DrawEllipse(SnowCapBrush, null, new Point(34, -25), 5.5, 2.2);
    }

    private static void DrawCableWire(DrawingContext dc, RuntimeToy rt)
    {
        const int segments = 24;
        var span = rt.WireEndX - rt.WireStartX;
        if (span < 10f) return;

        var wireGeo = new StreamGeometry();
        using (var wireCtx = wireGeo.Open())
        {
            var y0 = rt.WireY + ToyEngine.ComputeWireSagAt(rt.WireStartX, rt.WireEndX, rt.WireStartX);
            wireCtx.BeginFigure(new Point(rt.WireStartX, y0), false, false);
            for (var i = 1; i <= segments; i++)
            {
                var x = rt.WireStartX + span * (i / (float)segments);
                var y = rt.WireY + ToyEngine.ComputeWireSagAt(rt.WireStartX, rt.WireEndX, x);
                wireCtx.LineTo(new Point(x, y), true, false);
            }
        }
        wireGeo.Freeze();
        dc.DrawGeometry(null, WirePen, wireGeo);
        dc.PushTransform(WireHighlightOffset);
        dc.DrawGeometry(null, WireHighlightPen, wireGeo);
        dc.Pop();

        // Compact end pulley mounts
        dc.DrawEllipse(IronBrush, OutlinePen, new Point(rt.WireStartX, rt.WireY), 5.5, 5.5);
        dc.DrawEllipse(IronBrush, OutlinePen, new Point(rt.WireEndX, rt.WireY), 5.5, 5.5);
    }

    private static void DrawSkyTramLocal(DrawingContext dc)
    {
        // Grooved trolley wheel right at pin (0, -64)
        dc.DrawEllipse(IronBrush, OutlinePen, new Point(-7, -64), 3.6, 3.6);
        dc.DrawEllipse(IronBrush, OutlinePen, new Point(7, -64), 3.6, 3.6);
        dc.DrawLine(SkyTramMetalPen, new Point(-9, -64), new Point(9, -64));

        // Suspension arm down to cabin roof
        dc.DrawLine(SkyTramMetalPen, new Point(0, -64), new Point(0, -48));
        dc.DrawLine(SkyTramMetalPen, new Point(-10, -48), new Point(10, -48));

        // Roof skis luggage rack
        dc.DrawRoundedRectangle(SkiBlueBrush, SoftOutlinePen, new Rect(-26, -51, 52, 3.2), 1.5, 1.5);
        dc.DrawRoundedRectangle(SkiGoldBrush, SoftOutlinePen, new Rect(-20, -54, 40, 2.8), 1.4, 1.4);

        // Vintage crimson-and-cream sky tram cabin
        dc.DrawRoundedRectangle(SkyTramCrimsonBrush, OutlinePen, new Rect(-34, -46, 68, 42), 9, 9);
        dc.DrawRoundedRectangle(SkyTramCreamBrush, null, new Rect(-32, -43, 64, 19), 6, 6);

        // Warm panoramic windows
        dc.DrawRoundedRectangle(SkyTramWindowBrush, SoftOutlinePen, new Rect(-27, -40, 16, 14), 3, 3);
        dc.DrawRoundedRectangle(SkyTramWindowBrush, SoftOutlinePen, new Rect(-8, -40, 16, 14), 3, 3);
        dc.DrawRoundedRectangle(SkyTramWindowBrush, SoftOutlinePen, new Rect(11, -40, 16, 14), 3, 3);

        // Specular window glint & snow rim
        dc.DrawLine(IceHighlightPen, new Point(-24, -37), new Point(-20, -32));
        dc.DrawLine(IceHighlightPen, new Point(-5, -37), new Point(-1, -32));
        dc.DrawEllipse(SnowCapBrush, null, new Point(-14, -46.5), 14, 2.4);
    }

    private static void DrawSnowballLocal(DrawingContext dc, float rollPhase)
    {
        dc.DrawEllipse(SnowballBrush, SoftOutlinePen, new Point(0, -21), 20, 20);
        // Subtle rolling dimple specks rotating with AnimPhase
        for (var i = 0; i < 3; i++)
        {
            var angle = rollPhase + i * 2.1f;
            var px = Math.Cos(angle) * 9.5;
            var py = -21 + Math.Sin(angle) * 9.5;
            dc.DrawEllipse(SnowShadeBrush, null, new Point(px, py), 2.4, 1.8);
        }
        dc.DrawEllipse(HighlightWhiteBrush, null, new Point(-6.5, -28.5), 5.2, 3.6);
    }

    private static void DrawSnowmanLocal(DrawingContext dc, int hatStyle, int scarfStyle, int faceStyle, float phase)
    {
        // Twig arms + mittens
        dc.DrawLine(TwigPen, new Point(-16, -54), new Point(-32, -62));
        dc.DrawLine(TwigPen, new Point(16, -54), new Point(32, -62));
        dc.DrawEllipse(MittenCrimsonBrush, SoftOutlinePen, new Point(-33, -62), 4.2, 3.6);
        dc.DrawEllipse(MittenCrimsonBrush, SoftOutlinePen, new Point(33, -62), 4.2, 3.6);

        // 3 stacked plump snow spheres
        dc.DrawEllipse(SnowballBrush, SoftOutlinePen, new Point(0, -22), 23, 22);
        dc.DrawEllipse(SnowballBrush, SoftOutlinePen, new Point(0, -53), 17, 16);
        dc.DrawEllipse(SnowballBrush, SoftOutlinePen, new Point(0, -80), 13.5, 13);

        // Coal buttons
        dc.DrawEllipse(DarkEyeBrush, null, new Point(0, -56), 2.1, 2.1);
        dc.DrawEllipse(DarkEyeBrush, null, new Point(0, -47), 2.2, 2.2);
        dc.DrawEllipse(DarkEyeBrush, null, new Point(0, -26), 2.4, 2.4);

        // Scarf (3 colorways) with gentle flutter
        var scarf = ScarfBrushes[Math.Abs(scarfStyle % ScarfBrushes.Length)];
        var sway = Math.Sin(phase * 2.6) * 2.4;
        dc.DrawRoundedRectangle(scarf, SoftOutlinePen, new Rect(-13.5, -70, 27, 7), 3.5, 3.5);
        dc.DrawRoundedRectangle(scarf, SoftOutlinePen, new Rect(5 + sway * 0.4, -66, 7.5, 21), 3, 3);
        dc.DrawLine(ScarfStripePen, new Point(-10, -66.5), new Point(10, -66.5));
        dc.DrawLine(ScarfStripePen, new Point(6 + sway * 0.4, -52), new Point(12 + sway * 0.4, -52));

        // Rosy cheeks & carrot nose
        dc.DrawEllipse(CheekBrush, null, new Point(-7.5, -77), 3.0, 2.0);
        dc.DrawEllipse(CheekBrush, null, new Point(7.5, -77), 3.0, 2.0);
        dc.DrawGeometry(CarrotBrush, SoftOutlinePen, CarrotNoseGeo);

        // Customizable cheerful face (0: coal smile, 1: whistle 'o', 2: winking grin)
        dc.DrawEllipse(DarkEyeBrush, null, new Point(-4.5, -83.5), 1.9, 1.9);
        if (faceStyle == 2)
            dc.DrawLine(OutlinePen, new Point(2.2, -83.2), new Point(6.6, -83.2));
        else
            dc.DrawEllipse(DarkEyeBrush, null, new Point(4.5, -83.5), 1.9, 1.9);

        if (faceStyle == 1)
        {
            dc.DrawEllipse(DarkEyeBrush, null, new Point(0, -73.5), 2.3, 2.6);
        }
        else
        {
            dc.DrawEllipse(DarkEyeBrush, null, new Point(-4.5, -74.5), 1.2, 1.2);
            dc.DrawEllipse(DarkEyeBrush, null, new Point(-1.6, -73.2), 1.2, 1.2);
            dc.DrawEllipse(DarkEyeBrush, null, new Point(1.6, -73.2), 1.2, 1.2);
            dc.DrawEllipse(DarkEyeBrush, null, new Point(4.5, -74.5), 1.2, 1.2);
        }

        // Customizable hat (0: top hat, 1: knit beanie, 2: bucket hat)
        if (hatStyle == 0)
        {
            dc.DrawRoundedRectangle(TopHatBrush, OutlinePen, new Rect(-18, -93, 36, 4.5), 2, 2);
            dc.DrawRoundedRectangle(TopHatBrush, OutlinePen, new Rect(-11.5, -108, 23, 17), 2, 2);
            dc.DrawRectangle(MittenCrimsonBrush, null, new Rect(-11, -96.5, 22, 3.8));
            dc.DrawEllipse(HollyGreenBrush, null, new Point(7, -94.5), 2.6, 1.6);
        }
        else if (hatStyle == 1)
        {
            dc.DrawEllipse(BeanieBrush, SoftOutlinePen, new Point(0, -93), 13.5, 11.5);
            dc.DrawRoundedRectangle(SnowCapBrush, SoftOutlinePen, new Rect(-14.5, -94, 29, 6), 3, 3);
            dc.DrawEllipse(SnowCapBrush, SoftOutlinePen, new Point(0, -106), 4.6, 4.6);
        }
        else
        {
            dc.DrawGeometry(BucketHatBrush, OutlinePen, BucketHatGeo);
            dc.DrawRoundedRectangle(BucketHatBrush, OutlinePen, new Rect(-19, -92.5, 38, 4.5), 2.2, 2.2);
            dc.DrawEllipse(SnowCapBrush, null, new Point(-5, -103), 6, 2.2);
        }
    }

    private static void DrawFrostCatLocal(DrawingContext dc, float phase, bool isBlinking, float earPerk)
    {
        var breathe = Math.Sin(phase * 1.9) * 1.8;

        // Curled fluffy tail
        dc.DrawGeometry(CatFurBrush, SoftOutlinePen, CatTailGeo);

        // Plump cozy body
        dc.DrawEllipse(CatFurBrush, SoftOutlinePen, new Point(-4, -18 - breathe * 0.4), 27 + breathe * 0.5, 18 + breathe * 0.7);
        dc.DrawLine(CatStripePen, new Point(-18, -26), new Point(-12, -20));
        dc.DrawLine(CatStripePen, new Point(-10, -29), new Point(-4, -22));

        // Tucked front paws
        dc.DrawEllipse(CatFurBrush, SoftOutlinePen, new Point(8, -5), 7.5, 4.8);
        dc.DrawEllipse(CatFurBrush, SoftOutlinePen, new Point(20, -5), 7.2, 4.6);

        // Head + perking ears (frozen geometries with tiny lift transform!)
        var earLift = earPerk * 3.5;
        if (earLift > 0.05)
        {
            var earXf = new MatrixTransform(new Matrix(1, 0, 0, 1, 0, -earLift));
            earXf.Freeze();
            dc.PushTransform(earXf);
        }
        dc.DrawGeometry(CatFurBrush, SoftOutlinePen, CatEarLeftGeo);
        dc.DrawEllipse(CatEarInnerBrush, null, new Point(11.3, -44.5), 2.6, 3.4);
        dc.DrawGeometry(CatFurBrush, SoftOutlinePen, CatEarRightGeo);
        dc.DrawEllipse(CatEarInnerBrush, null, new Point(27.7, -43.8), 2.6, 3.4);
        if (earLift > 0.05) dc.Pop();

        dc.DrawEllipse(CatFurBrush, SoftOutlinePen, new Point(19, -31), 15.5, 13.5);
        // Eyes
        if (isBlinking)
        {
            dc.DrawLine(OutlinePen, new Point(11.5, -32), new Point(16.5, -32));
            dc.DrawLine(OutlinePen, new Point(21.5, -32), new Point(26.5, -32));
        }
        else
        {
            var eyeR = 2.2 + earPerk * 0.5;
            dc.DrawEllipse(DarkEyeBrush, null, new Point(14, -32.5), eyeR, eyeR);
            dc.DrawEllipse(DarkEyeBrush, null, new Point(24, -32.5), eyeR, eyeR);
            dc.DrawEllipse(HighlightWhiteBrush, null, new Point(14.8, -33.3), 0.7, 0.7);
            dc.DrawEllipse(HighlightWhiteBrush, null, new Point(24.8, -33.3), 0.7, 0.7);
        }

        // Tiny pink nose & whiskers
        dc.DrawEllipse(CatNoseBrush, null, new Point(19, -27.5), 2.3, 1.6);
        dc.DrawLine(CatWhiskerPen, new Point(9, -27), new Point(-2, -28.5));
        dc.DrawLine(CatWhiskerPen, new Point(9, -25.5), new Point(-1, -24.5));
        dc.DrawLine(CatWhiskerPen, new Point(29, -27), new Point(40, -28.5));
        dc.DrawLine(CatWhiskerPen, new Point(29, -25.5), new Point(39, -24.5));
    }

    private static void DrawGiantLocal(
        DrawingContext dc,
        bool isFriend,
        GiantFurStyle fur,
        GiantState state,
        float wavePhase,
        bool isBlinking)
    {
        var scale = isFriend ? 0.80 : 1.0;
        var furBrush = fur == GiantFurStyle.Cocoa ? GiantCocoaFur : GiantWhiteFur;
        var bellyBrush = fur == GiantFurStyle.Cocoa ? GiantCocoaBelly : GiantWhiteBelly;
        var faceBrush = fur == GiantFurStyle.Cocoa ? GiantCocoaFace : GiantWhiteFace;
        var pen = fur == GiantFurStyle.Cocoa ? GiantCocoaPen : GiantWhitePen;

        if (isFriend)
        {
            var xf = new MatrixTransform(new Matrix(scale, 0, 0, scale, 0, 0));
            xf.Freeze();
            dc.PushTransform(xf);
        }

        // Gentle feet
        dc.DrawEllipse(furBrush, pen, new Point(-18, -9), 13, 9);
        dc.DrawEllipse(furBrush, pen, new Point(18, -9), 13, 9);

        // Arms (wave raises right arm!)
        var waveAngle = state == GiantState.Wave ? -135.0 + Math.Sin(wavePhase) * 18.0 : (state == GiantState.Toss ? -65.0 : 10.0);
        dc.DrawEllipse(furBrush, pen, new Point(-35, -52), 11, 20);
        var armXf = new MatrixTransform(CreateRotateAt(waveAngle, 34, -64));
        armXf.Freeze();
        dc.PushTransform(armXf);
        dc.DrawEllipse(furBrush, pen, new Point(35, -48), 11, 20);
        dc.Pop();

        // Fluffy body + belly patch
        dc.DrawEllipse(furBrush, pen, new Point(0, -56), 37, 44);
        dc.DrawEllipse(bellyBrush, null, new Point(0, -44), 22, 24);

        // Friend scarf so the pair reads distinctly at a glance!
        if (isFriend)
        {
            dc.DrawRoundedRectangle(GiantPalScarfBrush, pen, new Rect(-26, -78, 52, 9), 4, 4);
            dc.DrawRoundedRectangle(GiantPalScarfBrush, pen, new Rect(10, -72, 10, 22), 4, 4);
        }

        // Curved ivory horns
        dc.DrawGeometry(GiantHornBrush, WarmOutlinePen, GiantHornLeftGeo);
        dc.DrawGeometry(GiantHornBrush, WarmOutlinePen, GiantHornRightGeo);

        // Face oval + rosy cheeks
        dc.DrawEllipse(faceBrush, pen, new Point(0, -79), 21, 16);
        dc.DrawEllipse(CheekBrush, null, new Point(-13, -76), 4.2, 2.8);
        dc.DrawEllipse(CheekBrush, null, new Point(13, -76), 4.2, 2.8);

        // Eyes
        if (isBlinking || state == GiantState.Nap)
        {
            dc.DrawLine(OutlinePen, new Point(-11, -81), new Point(-4, -81));
            dc.DrawLine(OutlinePen, new Point(4, -81), new Point(11, -81));
        }
        else
        {
            dc.DrawEllipse(DarkEyeBrush, null, new Point(-8, -82), 2.8, 3.0);
            dc.DrawEllipse(DarkEyeBrush, null, new Point(8, -82), 2.8, 3.0);
            dc.DrawEllipse(HighlightWhiteBrush, null, new Point(-7.2, -83.1), 0.9, 0.9);
            dc.DrawEllipse(HighlightWhiteBrush, null, new Point(8.8, -83.1), 0.9, 0.9);
        }

        // Friendly toothy grin
        dc.DrawRoundedRectangle(GiantMouthBrush, null, new Rect(-9, -74, 18, 6.2), 3, 3);
        dc.DrawRectangle(HighlightWhiteBrush, null, new Rect(-5, -74, 3.2, 2.8));
        dc.DrawRectangle(HighlightWhiteBrush, null, new Rect(2, -74, 3.2, 2.8));

        if (isFriend) dc.Pop();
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

    private static void DrawTossedSnowball(DrawingContext dc, TossedSnowball sb)
    {
        var t = Math.Clamp(sb.Progress, 0f, 1f);
        var x = sb.StartX + (sb.EndX - sb.StartX) * t;
        var y = sb.StartY + (sb.EndY - sb.StartY) * t - Math.Sin(t * Math.PI) * sb.ArcHeight;
        dc.DrawEllipse(SnowballBrush, SoftOutlinePen, new Point(x, y), sb.Radius, sb.Radius);
        dc.DrawEllipse(HighlightWhiteBrush, null, new Point(x - sb.Radius * 0.3, y - sb.Radius * 0.3), sb.Radius * 0.28, sb.Radius * 0.24);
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

    private static Matrix CreateRotateAt(double angleDeg, double cx, double cy)
    {
        var m = Matrix.Identity;
        m.RotateAt(angleDeg, cx, cy);
        return m;
    }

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

    private static RadialGradientBrush CreateSnowballRadial() =>
        new(new GradientStopCollection
        {
            new GradientStop(Color.FromRgb(255, 255, 255), 0.0),
            new GradientStop(Color.FromRgb(234, 244, 253), 0.65),
            new GradientStop(Color.FromRgb(194, 214, 236), 1.0)
        })
        {
            GradientOrigin = new Point(0.35, 0.30),
            Center = new Point(0.45, 0.42),
            RadiusX = 0.68,
            RadiusY = 0.68
        };

    private static PathGeometry BuildPolygon(params Point[] pts)
    {
        var fig = new PathFigure { StartPoint = pts[0], IsClosed = true, IsFilled = true };
        for (var i = 1; i < pts.Length; i++)
            fig.Segments.Add(new LineSegment(pts[i], true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildTreeTier(double lx, double ly, double tx, double ty, double rx, double ry)
    {
        var fig = new PathFigure { StartPoint = new Point(lx, ly), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new Point(tx, ty), true));
        fig.Segments.Add(new LineSegment(new Point(rx, ry), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(0, ry + 10), new Point(lx, ly), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildSnowTipBand(double lx, double ly, double tx, double ty, double rx, double ry)
    {
        var fig = new PathFigure { StartPoint = new Point(lx, ly), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new Point(tx, ty), true));
        fig.Segments.Add(new LineSegment(new Point(rx, ry), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(rx * 0.45, ry + 7), new Point(0, ry + 2), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(lx * 0.45, ly + 7), new Point(lx, ly), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildStarGeometry(double cx, double cy, double outerR, double innerR)
    {
        var fig = new PathFigure { IsClosed = true, IsFilled = true };
        for (var i = 0; i < 10; i++)
        {
            var r = (i & 1) == 0 ? outerR : innerR;
            var angle = -Math.PI * 0.5 + i * (Math.PI / 5.0);
            var pt = new Point(cx + Math.Cos(angle) * r, cy + Math.Sin(angle) * r);
            if (i == 0) fig.StartPoint = pt;
            else fig.Segments.Add(new LineSegment(pt, true));
        }
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildCabinSnowRoof()
    {
        var fig = new PathFigure { StartPoint = new Point(-68, -46), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new Point(0, -100), true));
        fig.Segments.Add(new LineSegment(new Point(68, -46), true));
        fig.Segments.Add(new LineSegment(new Point(60, -43), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(32, -62), new Point(0, -86), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(-32, -62), new Point(-60, -43), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildRoundedArchDoor(double x, double y, double w, double h)
    {
        var r = w * 0.5;
        var fig = new PathFigure { StartPoint = new Point(x, y + h), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new LineSegment(new Point(x, y + r), true));
        fig.Segments.Add(new ArcSegment(new Point(x + w, y + r), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
        fig.Segments.Add(new LineSegment(new Point(x + w, y + h), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildFlameGeometry()
    {
        var fig = new PathFigure { StartPoint = new Point(0, -30), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new QuadraticBezierSegment(new Point(7, -34), new Point(0, -47), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(-7, -34), new Point(0, -30), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildFoxTail()
    {
        var fig = new PathFigure { StartPoint = new Point(-12, -20), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new BezierSegment(new Point(-28, -14), new Point(-42, -22), new Point(-38, -32), true));
        fig.Segments.Add(new BezierSegment(new Point(-32, -38), new Point(-19, -32), new Point(-10, -24), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildFoxBody()
    {
        var fig = new PathFigure { StartPoint = new Point(-16, -24), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new BezierSegment(new Point(-8, -34), new Point(12, -34), new Point(19, -24), true));
        fig.Segments.Add(new BezierSegment(new Point(22, -16), new Point(12, -12), new Point(0, -14), true));
        fig.Segments.Add(new BezierSegment(new Point(-12, -14), new Point(-19, -18), new Point(-16, -24), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildFoxSitBody()
    {
        var fig = new PathFigure { StartPoint = new Point(-14, -4), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new BezierSegment(new Point(-16, -24), new Point(4, -36), new Point(15, -24), true));
        fig.Segments.Add(new BezierSegment(new Point(19, -14), new Point(14, -3), new Point(2, -2), true));
        fig.Segments.Add(new BezierSegment(new Point(-8, -2), new Point(-12, -2), new Point(-14, -4), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildSledRunner()
    {
        var fig = new PathFigure { StartPoint = new Point(-38, -6), IsClosed = false, IsFilled = false };
        fig.Segments.Add(new LineSegment(new Point(26, -6), true));
        fig.Segments.Add(new BezierSegment(new Point(40, -6), new Point(44, -18), new Point(34, -24), true));
        return new PathGeometry([fig]);
    }

    private static PathGeometry BuildCatTail()
    {
        var closed = new PathFigure { StartPoint = new Point(-24, -10), IsClosed = true, IsFilled = true };
        closed.Segments.Add(new BezierSegment(new Point(-42, -12), new Point(-44, -36), new Point(-30, -34), true));
        closed.Segments.Add(new BezierSegment(new Point(-34, -28), new Point(-34, -18), new Point(-22, -17), true));
        return new PathGeometry([closed]);
    }

    private static PathGeometry BuildHorn(int side)
    {
        var fig = new PathFigure { StartPoint = new Point(side * 16, -90), IsClosed = true, IsFilled = true };
        fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 27, -96), new Point(side * 24, -106), true));
        fig.Segments.Add(new QuadraticBezierSegment(new Point(side * 18, -98), new Point(side * 11, -93), true));
        return new PathGeometry([fig]);
    }
}
