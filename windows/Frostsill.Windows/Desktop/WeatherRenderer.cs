using System.Numerics;
using System.Windows;
using System.Windows.Media;
using Frostsill.Core;

namespace Frostsill.Windows.Desktop;

/// <summary>
/// Zero-churn WPF vector renderer for all 10 weather effects, lightning bolts,
/// the miniature snow plough, rolling snowballs, and snow-drift mottling/glitter glints.
/// All brushes, gradients, pens, and base geometries are pre-created and frozen statically.
/// </summary>
internal static class WeatherRenderer
{
    private static readonly Brush[] FlashBrushes = CreateAlphaTiers(12, 0.34, Color.FromRgb(220, 232, 255));
    private static readonly Brush[] MistBrushes = CreateRadialTiers(6, 0.16, Color.FromRgb(210, 226, 244), Color.FromRgb(176, 198, 224));
    private static readonly Brush[] SmokeBrushes = CreateRadialTiers(8, 0.42, Color.FromRgb(210, 218, 228), Color.FromRgb(150, 162, 178));
    private static readonly Brush[] PowderBrushes = CreateRadialTiers(8, 0.72, Color.FromRgb(252, 254, 255), Color.FromRgb(214, 230, 248));
    private static readonly Brush[] MoteBrushes = CreateRadialTiers(6, 0.45, Color.FromRgb(245, 250, 255), Color.FromRgb(200, 224, 248));
    private static readonly Brush[] FireflyHaloBrushes = CreateRadialTiers(8, 0.46, Color.FromRgb(255, 230, 128), Color.FromRgb(255, 176, 56));
    private static readonly Brush[] FireflyCoreBrushes = CreateAlphaTiers(8, 0.98, Color.FromRgb(255, 250, 206));
    private static readonly Brush[] GlitterBrushes = CreateRadialTiers(6, 0.92, Color.FromRgb(255, 255, 255), Color.FromRgb(200, 232, 255));
    private static readonly Brush[] GlitterTintBrushes = CreateRadialTiers(6, 0.85, Color.FromRgb(255, 252, 255), Color.FromRgb(235, 205, 255));

    private static readonly Brush CloudBrush = Freeze(CreateRadial(Color.FromArgb(46, 180, 198, 226), Color.FromArgb(0, 150, 172, 204)));
    private static readonly Brush ClumpBrush = Freeze(CreateRadial(Color.FromArgb(228, 252, 254, 255), Color.FromArgb(0, 210, 228, 248)));
    private static readonly Brush[] GlobeCoreBrushes = CreateRadialTiers(8, 245.0 / 255.0, Color.FromRgb(255, 255, 255), Color.FromRgb(214, 236, 255));
    private static readonly Brush[] GlobeHaloBrushes = CreateRadialTiers(8, 62.0 / 255.0, Color.FromRgb(190, 226, 255), Color.FromRgb(170, 210, 255));
    private static readonly Brush SplashBrush = Freeze(new SolidColorBrush(Color.FromArgb(165, 206, 230, 252)));
    private static readonly Brush CrumbBrush = Freeze(new SolidColorBrush(Color.FromArgb(230, 224, 237, 250)));
    private static readonly Brush MottleBrush = Freeze(new SolidColorBrush(Color.FromArgb(26, 150, 182, 216)));
    private static readonly Brush MeteorHeadBrush = Freeze(CreateRadial(Color.FromArgb(255, 255, 255, 255), Color.FromArgb(0, 180, 220, 255)));
    private static readonly Pen MeteorTrailOuterPen = FreezePen(Color.FromArgb(95, 168, 214, 255), 3.6);
    private static readonly Pen MeteorTrailCorePen = FreezePen(Color.FromArgb(215, 246, 252, 255), 1.4);

    private static readonly Pen[] DropPens = CreateDropPens(8);
    private static readonly Pen[] BoltOuterPens = CreateAlphaPens(8, 88, Color.FromRgb(150, 208, 255), 10.0);
    private static readonly Pen[] BoltMidPens = CreateAlphaPens(8, 180, Color.FromRgb(212, 236, 255), 3.8);
    private static readonly Pen[] BoltCorePens = CreateAlphaPens(8, 250, Color.FromRgb(255, 255, 255), 1.45);
    private static readonly Pen GlitterSparkPen = FreezePen(Color.FromArgb(215, 255, 255, 255), 0.7);
    private static readonly double[] PloughWheelXs = [-16.0, 6.0];

    private static readonly Brush[] LeafBrushes =
    [
        Freeze(new SolidColorBrush(Color.FromArgb(230, 218, 106, 48))),
        Freeze(new SolidColorBrush(Color.FromArgb(230, 198, 62, 54))),
        Freeze(new SolidColorBrush(Color.FromArgb(230, 228, 164, 52)))
    ];
    private static readonly Pen LeafVeinPen = FreezePen(Color.FromArgb(120, 96, 42, 18), 0.7);
    private static readonly Brush[] PetalBrushes =
    [
        Freeze(new SolidColorBrush(Color.FromArgb(215, 255, 208, 220))),
        Freeze(new SolidColorBrush(Color.FromArgb(215, 255, 184, 204))),
        Freeze(new SolidColorBrush(Color.FromArgb(215, 255, 228, 236)))
    ];

    private static readonly Geometry LeafOvalGeo = CreateOvalLeaf();
    private static readonly Geometry LeafMapleGeo = CreateMapleLeaf();
    private static readonly Geometry LeafRoundGeo = CreateRoundLeaf();
    private static readonly Geometry PetalGeo = CreatePetal();

    // Snow plough brushes & pens.
    private static readonly Brush PloughShadowBrush = Freeze(CreateRadial(Color.FromArgb(95, 8, 16, 30), Color.FromArgb(0, 8, 16, 30)));
    private static readonly Brush PloughHeadlightBrush = Freeze(new LinearGradientBrush(
        Color.FromArgb(110, 255, 240, 180), Color.FromArgb(0, 255, 230, 140), new Point(0, 0.5), new Point(1, 0.5)));
    private static readonly Brush PloughCabBrush = Freeze(new LinearGradientBrush(
        Color.FromRgb(218, 74, 58), Color.FromRgb(166, 40, 32), new Point(0, 0), new Point(0, 1)));
    private static readonly Brush PloughWindowBrush = Freeze(new LinearGradientBrush(
        Color.FromRgb(186, 222, 246), Color.FromRgb(86, 128, 168), new Point(0, 0), new Point(1, 1)));
    private static readonly Brush PloughBladeBrush = Freeze(new LinearGradientBrush(
        Color.FromRgb(218, 228, 238), Color.FromRgb(136, 152, 170), new Point(0, 0), new Point(1, 1)));
    private static readonly Brush PloughBumperBrush = Freeze(new SolidColorBrush(Color.FromRgb(242, 174, 48)));
    private static readonly Brush PloughWheelBrush = Freeze(new SolidColorBrush(Color.FromRgb(36, 42, 50)));
    private static readonly Brush PloughHubBrush = Freeze(new SolidColorBrush(Color.FromRgb(178, 192, 206)));
    private static readonly Brush PloughBeaconBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 198, 52)));
    private static readonly Brush PloughBeaconGlowBrush = Freeze(CreateRadial(Color.FromArgb(150, 255, 196, 62), Color.FromArgb(0, 255, 168, 24)));
    private static readonly Brush PloughPipeBrush = Freeze(new SolidColorBrush(Color.FromRgb(70, 78, 88)));
    private static readonly Pen PloughOutlinePen = FreezePen(Color.FromArgb(180, 24, 34, 48), 1.1);
    private static readonly Geometry PloughBladeGeo = CreatePloughBlade();
    private static readonly Geometry PloughBeamGeo = CreatePloughBeam();

    // Rolling snowball brushes.
    private static readonly Brush SnowballShadowBrush = Freeze(CreateRadial(Color.FromArgb(90, 10, 20, 36), Color.FromArgb(0, 10, 20, 36)));
    private static readonly Brush SnowballBodyBrush = Freeze(CreateOffsetRadial(
        new Point(0.36, 0.32), new Point(0.45, 0.45), 0.56,
        Color.FromRgb(255, 255, 255), Color.FromRgb(226, 238, 250), Color.FromRgb(166, 192, 218)));
    private static readonly Pen SnowballRimPen = FreezePen(Color.FromArgb(110, 148, 176, 206), 0.9);
    private static readonly Brush StackPipBrush = Freeze(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)));

    public static void RenderWeather(DrawingContext dc, WeatherEngine weather, double width, double height,
        double elapsedSeconds, bool reducedMotion, bool solids = true)
    {
        if (weather.FlashIntensity > 0.02f)
        {
            var tier = Math.Clamp((int)Math.Round(weather.FlashIntensity * (FlashBrushes.Length - 1)), 0, FlashBrushes.Length - 1);
            dc.DrawRectangle(FlashBrushes[tier], null, new Rect(0, 0, width, height));
        }

        var bolts = weather.LightningBolts;
        for (var i = 0; i < bolts.Count; i++)
            DrawLightningBolt(dc, bolts[i]);

        var particles = weather.Particles;
        for (var i = 0; i < particles.Count; i++)
            DrawParticle(dc, particles[i]);

        if (solids) RenderSolids(dc, weather, elapsedSeconds, reducedMotion);
    }

    /// <summary>The snow machine and snowball stay solid when the weather is see-through.</summary>
    public static void RenderSolids(DrawingContext dc, WeatherEngine weather, double elapsedSeconds, bool reducedMotion)
    {
        if (weather.Plough.Active)
            DrawPlough(dc, weather.Plough, elapsedSeconds, reducedMotion);

        if (weather.Snowball.Active)
            DrawSnowball(dc, weather.Snowball);
    }

    public static void DrawDriftGlitter(DrawingContext dc, SnowProfile profile, Body? support,
        double elapsedSeconds, bool reducedMotion)
    {
        var heights = profile.Heights;
        if (heights.Length < 4 || profile.Spacing <= 0) return;

        var idMix = unchecked((uint)(profile.Id ^ (profile.Id >> 32)));
        for (var i = 1; i < heights.Length - 1; i++)
        {
            var h = heights[i];
            if (!float.IsFinite(h) || h < 4.0f) continue;

            var hash = Hash(idMix, (uint)i);
            var x = profile.X + i * profile.Spacing;
            var baseY = support is { } body ? body.SurfaceY(x) : profile.Y;

            // Subtle packed-snow mottling grain inside deeper drifts.
            if ((hash & 3) == 0 && h >= 5.5f)
            {
                var depthFrac = 0.25 + ((hash >> 8) & 0xFF) / 255.0 * 0.5;
                var rx = 1.6 + ((hash >> 16) & 0x7) * 0.35;
                var ry = Math.Min(h * 0.22, 1.8);
                dc.DrawEllipse(MottleBrush, null, new Point(x, baseY - h * depthFrac), rx, ry);
            }

            // Deterministic crystalline glitter glints twinkling softly across the drift.
            if ((hash % 9) != 0) continue;
            var phase = ((hash >> 12) & 0xFFF) / 4096.0 * Math.PI * 2.0;
            var pulse = reducedMotion
                ? 0.42
                : Math.Max(0.0, Math.Sin(elapsedSeconds * (2.2 + (hash & 7) * 0.28) + phase));
            pulse *= pulse;
            if (pulse <= 0.14) continue;

            var glintY = baseY - h * (0.28 + ((hash >> 20) & 0x3F) / 63.0 * 0.58);
            var center = new Point(x, glintY);
            var tier = Math.Clamp((int)Math.Round(pulse * (GlitterBrushes.Length - 1)), 0, GlitterBrushes.Length - 1);
            var brush = (hash & 0x10) == 0 ? GlitterBrushes[tier] : GlitterTintBrushes[tier];
            var r = 1.6 + pulse * 1.9;
            dc.DrawEllipse(brush, null, center, r, r);
            if (pulse > 0.68)
            {
                var arm = 1.4 + pulse * 1.6;
                dc.DrawLine(GlitterSparkPen, new Point(x - arm, glintY), new Point(x + arm, glintY));
                dc.DrawLine(GlitterSparkPen, new Point(x, glintY - arm), new Point(x, glintY + arm));
            }
        }
    }

    private static void DrawLightningBolt(DrawingContext dc, LightningBolt bolt)
    {
        if (bolt.Points.Count < 2 || bolt.Intensity <= 0.02f) return;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(bolt.Points[0].X, bolt.Points[0].Y), false, false);
            for (var i = 1; i < bolt.Points.Count; i++)
                ctx.LineTo(new Point(bolt.Points[i].X, bolt.Points[i].Y), true, false);
            if (bolt.Points.Count >= 5)
            {
                var branchOrigin = bolt.Points[2];
                ctx.BeginFigure(new Point(branchOrigin.X, branchOrigin.Y), false, false);
                ctx.LineTo(new Point(branchOrigin.X + 26, branchOrigin.Y + 42), true, false);
                ctx.LineTo(new Point(branchOrigin.X + 18, branchOrigin.Y + 76), true, false);
            }
        }
        geo.Freeze();
        var tier = Math.Clamp((int)Math.Round(Math.Clamp(bolt.Intensity, 0f, 1f) * (BoltCorePens.Length - 1)), 0, BoltCorePens.Length - 1);
        dc.DrawGeometry(null, BoltOuterPens[tier], geo);
        dc.DrawGeometry(null, BoltMidPens[tier], geo);
        dc.DrawGeometry(null, BoltCorePens[tier], geo);
    }

    private static void DrawParticle(DrawingContext dc, AmbientParticle p)
    {
        if (!float.IsFinite(p.Position.X) || !float.IsFinite(p.Position.Y) || p.Size <= 0f) return;
        var lifeRatio = p.Lifetime > 0.001f ? Math.Clamp(1f - p.Age / p.Lifetime, 0f, 1f) : 1f;
        var center = new Point(p.Position.X, p.Position.Y);

        switch (p.Kind)
        {
            case AmbientParticleKind.Drop:
            {
                var vel = p.Velocity;
                var len = vel.Length();
                var dir = len > 0.1f ? vel / len : Vector2.UnitY;
                var end = p.Position - dir * p.Size;
                var tier = Math.Clamp((int)Math.Round(p.Alpha * (DropPens.Length - 1)), 0, DropPens.Length - 1);
                dc.DrawLine(DropPens[tier], new Point(end.X, end.Y), center);
                break;
            }
            case AmbientParticleKind.Splash:
                dc.DrawEllipse(SplashBrush, null, center, p.Size, p.Size * 0.8);
                break;
            case AmbientParticleKind.Clump:
                dc.DrawEllipse(ClumpBrush, null, center, p.Size, p.Size * 0.9);
                break;
            case AmbientParticleKind.Globe:
            {
                var fade = Math.Min(1f, lifeRatio * 2.2f);
                if (fade <= 0.02f) break;
                var tier = Math.Clamp((int)Math.Round(fade * (GlobeCoreBrushes.Length - 1)), 0, GlobeCoreBrushes.Length - 1);
                var haloR = p.Size * 2.0 + 1.0;
                dc.DrawEllipse(GlobeHaloBrushes[tier], null, center, haloR, haloR);
                dc.DrawEllipse(GlobeCoreBrushes[tier], null, center, p.Size + 0.6, p.Size + 0.6);
                break;
            }
            case AmbientParticleKind.Mote:
            {
                var tier = Math.Clamp((int)Math.Round(p.Alpha * (MoteBrushes.Length - 1)), 0, MoteBrushes.Length - 1);
                dc.DrawEllipse(MoteBrushes[tier], null, center, p.Size + 0.7, p.Size + 0.7);
                break;
            }
            case AmbientParticleKind.Mist:
            {
                var fade = Math.Sin(Math.Clamp(p.Age / Math.Max(0.01f, p.Lifetime), 0f, 1f) * Math.PI);
                var tier = Math.Clamp((int)Math.Round(fade * (MistBrushes.Length - 1)), 0, MistBrushes.Length - 1);
                dc.DrawEllipse(MistBrushes[tier], null, center, p.Size, p.Size * 0.34);
                break;
            }
            case AmbientParticleKind.Cloud:
                dc.DrawEllipse(CloudBrush, null, center, p.Size, p.Size * 0.32);
                dc.DrawEllipse(CloudBrush, null, new Point(center.X - p.Size * 0.36, center.Y + p.Size * 0.07), p.Size * 0.62, p.Size * 0.26);
                dc.DrawEllipse(CloudBrush, null, new Point(center.X + p.Size * 0.38, center.Y + p.Size * 0.08), p.Size * 0.56, p.Size * 0.24);
                break;
            case AmbientParticleKind.Firefly:
            {
                var tier = Math.Clamp((int)Math.Round(p.Alpha * (FireflyHaloBrushes.Length - 1)), 0, FireflyHaloBrushes.Length - 1);
                dc.DrawEllipse(FireflyHaloBrushes[tier], null, center, p.Size * 3.8, p.Size * 3.8);
                dc.DrawEllipse(FireflyCoreBrushes[tier], null, center, p.Size * 0.65, p.Size * 0.65);
                break;
            }
            case AmbientParticleKind.Meteor:
            {
                var vel = p.Velocity;
                var len = vel.Length();
                var dir = len > 0.1f ? vel / len : new Vector2(0.9f, 0.4f);
                var tailLen = p.Size * Math.Clamp(lifeRatio * 1.4f, 0.2f, 1f);
                var tail = new Point(center.X - dir.X * tailLen, center.Y - dir.Y * tailLen);
                dc.DrawLine(MeteorTrailOuterPen, tail, center);
                dc.DrawLine(MeteorTrailCorePen, tail, center);
                dc.DrawEllipse(MeteorHeadBrush, null, center, 4.2, 4.2);
                break;
            }
            case AmbientParticleKind.Leaf:
            {
                var variant = Math.Abs(p.Variant % 3);
                var geo = variant switch { 1 => LeafMapleGeo, 2 => LeafRoundGeo, _ => LeafOvalGeo };
                var brush = LeafBrushes[variant];
                var scale = p.Size / 7.0;
                var cos = Math.Cos(p.Rotation) * scale;
                var sin = Math.Sin(p.Rotation) * scale;
                var transform = new MatrixTransform(cos, sin, -sin, cos, center.X, center.Y);
                transform.Freeze();
                dc.PushTransform(transform);
                dc.DrawGeometry(brush, LeafVeinPen, geo);
                dc.Pop();
                break;
            }
            case AmbientParticleKind.Petal:
            {
                var brush = PetalBrushes[Math.Abs(p.Variant % PetalBrushes.Length)];
                var scale = p.Size / 6.0;
                var cos = Math.Cos(p.Rotation) * scale;
                var sin = Math.Sin(p.Rotation) * scale;
                var transform = new MatrixTransform(cos, sin, -sin, cos, center.X, center.Y);
                transform.Freeze();
                dc.PushTransform(transform);
                dc.DrawGeometry(brush, null, PetalGeo);
                dc.Pop();
                break;
            }
            case AmbientParticleKind.Smoke:
            {
                var tier = Math.Clamp((int)Math.Round(lifeRatio * (SmokeBrushes.Length - 1)), 0, SmokeBrushes.Length - 1);
                dc.DrawEllipse(SmokeBrushes[tier], null, center, p.Size, p.Size * 0.85);
                break;
            }
            case AmbientParticleKind.Powder:
            case AmbientParticleKind.Spray:
            {
                var tier = Math.Clamp((int)Math.Round(lifeRatio * (PowderBrushes.Length - 1)), 0, PowderBrushes.Length - 1);
                dc.DrawEllipse(PowderBrushes[tier], null, center, p.Size + 0.8, p.Size + 0.8);
                break;
            }
            case AmbientParticleKind.Crumb:
                dc.DrawEllipse(CrumbBrush, null, center, p.Size * 0.6, p.Size * 0.55);
                break;
            default:
                dc.DrawEllipse(ClumpBrush, null, center, p.Size, p.Size);
                break;
        }
    }

    private static void DrawPlough(DrawingContext dc, PloughState plough, double elapsedSeconds, bool reducedMotion)
    {
        var matrix = new Matrix();
        var size = Math.Max(0.5, plough.Height / 34.0);
        matrix.Scale(plough.Direction < 0f ? -size : size, size);
        matrix.Translate(plough.X, plough.Y);
        var transform = new MatrixTransform(matrix);
        transform.Freeze();

        dc.PushTransform(transform);
        // Warm headlight beam ahead of the cab.
        dc.DrawGeometry(PloughHeadlightBrush, null, PloughBeamGeo);
        // Ground contact shadow.
        dc.DrawEllipse(PloughShadowBrush, null, new Point(0, 1), 36, 5.5);
        // Exhaust stack behind cab.
        dc.DrawRoundedRectangle(PloughPipeBrush, null, new Rect(-26, -34, 5, 16), 1.5, 1.5);
        // Cab body & lower chassis.
        dc.DrawRoundedRectangle(PloughCabBrush, PloughOutlinePen, new Rect(-24, -30, 32, 22), 4, 4);
        dc.DrawRoundedRectangle(PloughBumperBrush, PloughOutlinePen, new Rect(-28, -11, 44, 5), 2, 2);
        // Cab window.
        dc.DrawRoundedRectangle(PloughWindowBrush, PloughOutlinePen, new Rect(-8, -26, 13, 10), 2, 2);
        // Rotating amber beacon on roof.
        var beaconGlow = reducedMotion ? 1.0 : 0.7 + 0.3 * Math.Sin(elapsedSeconds * 11.0);
        dc.DrawEllipse(PloughBeaconGlowBrush, null, new Point(-9, -34), 10 * beaconGlow, 10 * beaconGlow);
        dc.DrawRoundedRectangle(PloughBeaconBrush, PloughOutlinePen, new Rect(-12, -35, 6, 5), 2, 2);
        // Curved angled steel blade on front.
        dc.DrawGeometry(PloughBladeBrush, PloughOutlinePen, PloughBladeGeo);
        // Rubber wheels with snow-rimmed hubs.
        for (var i = 0; i < PloughWheelXs.Length; i++)
        {
            var wheelX = PloughWheelXs[i];
            dc.DrawEllipse(PloughWheelBrush, PloughOutlinePen, new Point(wheelX, -6), 6.5, 6.5);
            dc.DrawEllipse(PloughHubBrush, null, new Point(wheelX, -6), 2.8, 2.8);
        }
        dc.Pop();
    }

    private static void DrawSnowball(DrawingContext dc, RollingSnowball ball)
    {
        var r = Math.Clamp(ball.Radius, 4f, 26f);
        var center = new Point(ball.Position.X, ball.Position.Y);
        dc.DrawEllipse(SnowballShadowBrush, null, new Point(center.X, center.Y + r * 0.9), r * 1.05, r * 0.3);
        dc.DrawEllipse(SnowballBodyBrush, SnowballRimPen, center, r, r);
        for (var i = 0; i < Math.Min(3, ball.StackedCount); i++)
            dc.DrawEllipse(StackPipBrush, SnowballRimPen, new Point(center.X - 6 + i * 6, center.Y - r - 7), 2.6, 2.6);
    }

    private static uint Hash(uint a, uint b)
    {
        var x = a ^ (b * 0x9E3779B9u);
        x ^= x >> 16;
        x *= 0x7FEB352Du;
        x ^= x >> 15;
        x *= 0x846CA68Bu;
        x ^= x >> 16;
        return x;
    }

    private static Brush[] CreateAlphaTiers(int count, double maxAlpha, Color color)
    {
        var result = new Brush[count];
        for (var i = 0; i < count; i++)
        {
            var alpha = (byte)Math.Clamp(Math.Round((i + 1) / (double)count * maxAlpha * 255), 0, 255);
            result[i] = Freeze(new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B)));
        }
        return result;
    }

    private static Brush[] CreateRadialTiers(int count, double maxAlpha, Color inner, Color outer)
    {
        var result = new Brush[count];
        for (var i = 0; i < count; i++)
        {
            var alpha = (i + 1) / (double)count * maxAlpha;
            var a0 = (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255);
            var a1 = (byte)Math.Clamp(Math.Round(alpha * 110), 0, 255);
            result[i] = Freeze(new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(a0, inner.R, inner.G, inner.B), 0.0),
                    new GradientStop(Color.FromArgb(a1, outer.R, outer.G, outer.B), 0.55),
                    new GradientStop(Color.FromArgb(0, outer.R, outer.G, outer.B), 1.0)
                ]
            });
        }
        return result;
    }

    private static Pen[] CreateDropPens(int count)
    {
        var result = new Pen[count];
        for (var i = 0; i < count; i++)
        {
            var alpha = (byte)Math.Clamp(Math.Round((i + 1) / (double)count * 195), 0, 255);
            var brush = Freeze(new SolidColorBrush(Color.FromArgb(alpha, 198, 224, 248)));
            var pen = new Pen(brush, 0.9 + i * 0.12)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            result[i] = pen;
        }
        return result;
    }

    private static Pen[] CreateAlphaPens(int count, byte maxAlpha, Color color, double thickness)
    {
        var result = new Pen[count];
        for (var i = 0; i < count; i++)
        {
            var alpha = (byte)Math.Clamp(Math.Round((i + 1) / (double)count * maxAlpha), 0, 255);
            result[i] = FreezePen(Color.FromArgb(alpha, color.R, color.G, color.B), thickness);
        }
        return result;
    }

    private static RadialGradientBrush CreateRadial(Color inner, Color outer) => new()
    {
        GradientOrigin = new Point(0.5, 0.5),
        Center = new Point(0.5, 0.5),
        RadiusX = 0.5,
        RadiusY = 0.5,
        GradientStops = [new GradientStop(inner, 0.0), new GradientStop(outer, 1.0)]
    };

    private static RadialGradientBrush CreateOffsetRadial(Point origin, Point center, double radius,
        Color c0, Color c1, Color c2) => new()
    {
        GradientOrigin = origin,
        Center = center,
        RadiusX = radius,
        RadiusY = radius,
        GradientStops = [new GradientStop(c0, 0.0), new GradientStop(c1, 0.58), new GradientStop(c2, 1.0)]
    };

    private static Geometry CreateOvalLeaf()
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, -7), true, true);
            ctx.QuadraticBezierTo(new Point(6, -1), new Point(0, 7), true, true);
            ctx.QuadraticBezierTo(new Point(-6, -1), new Point(0, -7), true, true);
        }
        geo.Freeze();
        return geo;
    }

    private static Geometry CreateMapleLeaf()
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, -7), true, true);
            ctx.LineTo(new Point(2.5, -2.5), true, false);
            ctx.LineTo(new Point(7, -3), true, false);
            ctx.LineTo(new Point(3.8, 1), true, false);
            ctx.LineTo(new Point(5.5, 5), true, false);
            ctx.LineTo(new Point(1, 3.5), true, false);
            ctx.LineTo(new Point(0, 7), true, false);
            ctx.LineTo(new Point(-1, 3.5), true, false);
            ctx.LineTo(new Point(-5.5, 5), true, false);
            ctx.LineTo(new Point(-3.8, 1), true, false);
            ctx.LineTo(new Point(-7, -3), true, false);
            ctx.LineTo(new Point(-2.5, -2.5), true, false);
        }
        geo.Freeze();
        return geo;
    }

    private static Geometry CreateRoundLeaf()
    {
        var geo = new EllipseGeometry(default, 5.2, 5.6);
        geo.Freeze();
        return geo;
    }

    private static Geometry CreatePetal()
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, -5), true, true);
            ctx.BezierTo(new Point(5, -3.5), new Point(4.2, 3), new Point(0, 5.5), true, true);
            ctx.BezierTo(new Point(-4.2, 3), new Point(-5, -3.5), new Point(0, -5), true, true);
        }
        geo.Freeze();
        return geo;
    }

    private static Geometry CreatePloughBlade()
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(17, -22), true, true);
            ctx.QuadraticBezierTo(new Point(33, -12), new Point(28, 0), true, true);
            ctx.LineTo(new Point(16, 0), true, false);
            ctx.QuadraticBezierTo(new Point(22, -10), new Point(14, -20), true, true);
        }
        geo.Freeze();
        return geo;
    }

    private static Geometry CreatePloughBeam()
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(10, -21), true, true);
            ctx.LineTo(new Point(68, -36), true, false);
            ctx.LineTo(new Point(68, 2), true, false);
            ctx.LineTo(new Point(10, -14), true, false);
        }
        geo.Freeze();
        return geo;
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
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
        pen.Freeze();
        return pen;
    }
}
