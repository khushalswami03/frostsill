using System.Windows;
using System.Windows.Media;

namespace Frostsill.Windows.Wallpapers;

/// <summary>The ten drawn scenes. Each one takes any size, so it fits every display.</summary>
public static partial class ProceduralWallpapers
{
    // 1. Frozen Falls: a waterfall stopped mid-drop between two snowy cliffs.
    private static void DrawFrozenFalls(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h);
        var rng = new Random(2101);
        DrawSky(dc, w, h, (0.0, Rgb(16, 42, 70)), (0.22, Rgb(62, 118, 146)), (0.40, Rgb(170, 212, 220)), (1.0, Rgb(206, 230, 234)));
        DrawRidge(dc, w, h, 0.26, 0.12, 2102, 7, Rgb(96, 142, 164), Rgb(176, 208, 218));

        // Rock wall with the lip of the falls in the middle.
        var wall = CreatePoly((0, h * 0.10), (w * 0.10, h * 0.13), (w * 0.19, h * 0.11), (w * 0.27, h * 0.20), (w * 0.35, h * 0.235),
            (w * 0.43, h * 0.27), (w * 0.59, h * 0.27), (w * 0.67, h * 0.225), (w * 0.76, h * 0.19), (w * 0.85, h * 0.09),
            (w * 0.94, h * 0.07), (w, h * 0.04), (w, h), (0, h));
        dc.DrawGeometry(LinearBrush(0, h * 0.1, 0, h * 0.9, Rgb(52, 74, 98), Rgb(18, 34, 56)), null, wall);
        dc.PushClip(wall);
        for (int i = 0; i < 150; i++)
        {
            double x = rng.NextDouble() * w, y = h * (0.06 + rng.NextDouble() * 0.80);
            double fw = w * (0.012 + rng.NextDouble() * 0.040), fh = h * (0.05 + rng.NextDouble() * 0.15);
            var tone = rng.Next(3) == 0 ? Rgb(104, 136, 162, 70) : Rgb(8, 18, 36, 80);
            dc.DrawGeometry(FrozenBrush(tone), null, CreatePoly((x, y), (x + fw, y + fh * 0.16), (x + fw * 0.82, y + fh), (x - fw * 0.12, y + fh * 0.84)));
        }
        for (int i = 0; i < 60; i++)
        {
            double x = rng.NextDouble() * w, y = h * (0.16 + rng.NextDouble() * 0.62);
            if (x > w * 0.36 && x < w * 0.66) continue;
            double lw = w * (0.018 + rng.NextDouble() * 0.050);
            if (Math.Abs(x - w * 0.51) < w * 0.34)
                for (int k = rng.Next(3, 8); k > 0; k--)
                {
                    double ix = x + (rng.NextDouble() - 0.5) * lw * 0.8;
                    DrawIceColumn(dc, ix, y, ix, y + h * (0.018 + rng.NextDouble() * 0.070), w * (0.0014 + rng.NextDouble() * 0.0026), false, Rgb(186, 226, 238));
                }
            DrawSnowLedge(dc, x, y, lw, h * (0.006 + rng.NextDouble() * 0.011));
        }
        dc.Pop();
        dc.DrawGeometry(null, FrozenPen(Rgb(238, 247, 252), Math.Max(1.2, h * 0.012)), CreateWaveCurve(w, h,
            (0, 0.10), (0.10, 0.13), (0.19, 0.115), (0.27, 0.20), (0.35, 0.235), (0.43, 0.268)));
        dc.DrawGeometry(null, FrozenPen(Rgb(238, 247, 252), Math.Max(1.2, h * 0.012)), CreateWaveCurve(w, h,
            (0.59, 0.268), (0.67, 0.225), (0.76, 0.19), (0.85, 0.09), (0.94, 0.07), (1, 0.04)));

        // The ice: a deep blue sheet behind, then three layers of columns and icicles.
        dc.DrawGeometry(LinearBrush(0, h * 0.26, 0, h * 0.84, Rgb(150, 212, 228), Rgb(34, 98, 134)), null,
            CreatePoly((w * 0.415, h * 0.265), (w * 0.605, h * 0.265), (w * 0.655, h * 0.86), (w * 0.365, h * 0.86)));
        for (int layer = 0; layer < 3; layer++)
        {
            int count = 34 - layer * 4;
            for (int i = 0; i < count; i++)
            {
                double t = (i + rng.NextDouble()) / count;
                double topX = w * (0.408 + 0.204 * t), x = w * (0.375 + 0.270 * t);
                double half = w * (0.0045 + rng.NextDouble() * 0.0085);
                bool full = rng.NextDouble() < 0.45;
                double top = h * (0.262 + layer * 0.006 + rng.NextDouble() * 0.02);
                double end = full ? h * (0.83 + rng.NextDouble() * 0.03) : h * (0.42 + rng.NextDouble() * 0.36);
                x = topX + (x - topX) * ((end - top) / (h * 0.58));
                DrawIceColumn(dc, topX, top, x, end, half, full, Mix(Rgb(120, 190, 212), Rgb(240, 251, 255), 0.25 + layer * 0.30 + rng.NextDouble() * 0.12));
            }
        }
        dc.DrawRoundedRectangle(FrozenBrush(Rgb(242, 250, 254)), null, new Rect(w * 0.402, h * 0.254, w * 0.216, h * 0.022), h * 0.011, h * 0.011);

        // Frozen spray, pool and banks.
        dc.DrawEllipse(LinearBrush(0, h * 0.80, 0, h * 0.95, Rgb(168, 220, 232), Rgb(58, 122, 152)), null, new Point(w * 0.51, h * 0.90), w * 0.34, h * 0.075);
        for (int i = 0; i < 26; i++)
        {
            double x = w * (0.36 + rng.NextDouble() * 0.30), r = u * (0.014 + rng.NextDouble() * 0.034);
            dc.DrawEllipse(LinearBrush(0, h * 0.85 - r, 0, h * 0.85 + r, Rgb(246, 252, 255), Rgb(146, 202, 220)), null, new Point(x, h * (0.845 + rng.NextDouble() * 0.02)), r * 1.5, r);
        }
        DrawGlow(dc, w * 0.51, h * 0.80, u * 0.36, Rgb(232, 248, 255, 105));
        dc.DrawGeometry(LinearBrush(0, h * 0.82, 0, h, Rgb(238, 247, 252), Rgb(140, 178, 204)), null,
            CreateWaveHill(w, h, (0, 0.80), (0.16, 0.85), (0.34, 0.935), (0.52, 0.965), (0.70, 0.935), (0.86, 0.84), (1, 0.79)));
        DrawSnowDust(dc, w, h, 90, 2109, 150);
    }

    // 2. Glacier Hall: looking out of a faceted ice cave at morning light.
    private static void DrawGlacierHall(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), cx = w * 0.60, cy = h * 0.56;
        var rng = new Random(2201);
        DrawSky(dc, w, h, (0.0, Rgb(96, 158, 206)), (0.38, Rgb(214, 214, 214)), (0.58, Rgb(255, 214, 168)), (1.0, Rgb(255, 238, 214)));
        DrawGlow(dc, cx + w * 0.03, h * 0.58, u * 0.34, Rgb(255, 240, 204, 235));
        DrawRidge(dc, w, h, 0.60, 0.10, 2202, 11, Rgb(122, 150, 188), Rgb(236, 206, 196));
        dc.DrawGeometry(LinearBrush(0, h * 0.62, 0, h, Rgb(255, 240, 224), Rgb(156, 196, 224)), null,
            CreateWaveHill(w, h, (0, 0.67), (0.4, 0.655), (0.62, 0.675), (0.8, 0.65), (1, 0.67)));

        const int rings = 9, sides = 30;
        var pts = new Point[rings + 1, sides];
        for (int k = 0; k <= rings; k++)
        {
            double t = (double)k / rings, size = 0.25 + Math.Pow(t, 1.35) * 1.30;
            for (int i = 0; i < sides; i++)
            {
                double a = Math.Tau * (i + (k % 2) * 0.5) / sides;
                double wobble = 1 + 0.07 * Math.Sin(a * 3 + 0.8) + 0.05 * Math.Sin(a * 5 + k * 0.7) + (rng.NextDouble() - 0.5) * 0.13;
                double px = cx + Math.Cos(a) * w * 0.62 * size * wobble, py = cy + Math.Sin(a) * h * 0.80 * size * wobble;
                pts[k, i] = new Point(px, py);
            }
        }
        for (int k = 0; k < rings; k++)
        {
            double t = (double)k / (rings - 1);
            for (int i = 0; i < sides; i++)
            {
                int n = (i + 1) % sides;
                double a = Math.Tau * i / sides;
                double lightTop = 0.5 - 0.5 * Math.Sin(a);
                Point p0 = pts[k, i], p1 = pts[k, n], q0 = pts[k + 1, i], q1 = pts[k + 1, n];
                bool shifted = k % 2 == 1;
                FillFacet(dc, IceShade(t, lightTop, rng), p0, p1, shifted ? q1 : q0);
                FillFacet(dc, IceShade(t, lightTop, rng), shifted ? p0 : p1, q0, q1);
            }
        }
        // A band of thin highlights where the ice catches the light.
        for (int i = 0; i < sides; i++)
        {
            byte alpha = (byte)(110 + rng.Next(120));
            dc.DrawLine(FrozenPen(Rgb(236, 252, 255, alpha), Math.Max(0.8, u * 0.0028)), pts[0, i], pts[0, (i + 1) % sides]);
            if (rng.Next(2) == 0) dc.DrawLine(FrozenPen(Rgb(206, 242, 255, 60), Math.Max(0.6, u * 0.0016)), pts[2, i], pts[3, i]);
        }

        // Polished floor leading out.
        var floor = CreateWaveHill(w, h, (0, 0.96), (0.22, 0.90), (0.44, 0.775), (0.60, 0.745), (0.76, 0.785), (0.90, 0.88), (1, 0.93));
        dc.DrawGeometry(LinearBrush(0, h * 0.74, 0, h, Rgb(244, 238, 232), Rgb(38, 104, 156)), null, floor);
        dc.PushClip(floor);
        DrawGlow(dc, cx, h * 0.76, u * 0.34, Rgb(255, 236, 206, 190));
        for (int i = 0; i < 26; i++)
        {
            double y = h * (0.79 + Math.Pow(rng.NextDouble(), 1.3) * 0.21), x = w * (0.15 + rng.NextDouble() * 0.8), len = w * (0.02 + rng.NextDouble() * 0.09);
            dc.DrawLine(FrozenPen(Rgb(236, 250, 255, 70), Math.Max(0.6, u * 0.002)), new Point(x, y), new Point(x + len, y + h * 0.004));
        }
        dc.Pop();
        DrawGlow(dc, cx, cy, u * 0.60, Rgb(255, 238, 214, 60));
    }

    // 3. Winter Beacon: a lighthouse sweeping its beam over a cold sea.
    private static void DrawWinterBeacon(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), sea = h * 0.64;
        var rng = new Random(2301);
        DrawSky(dc, w, h, (0.0, Rgb(14, 24, 46)), (0.30, Rgb(36, 58, 88)), (0.52, Rgb(112, 112, 128)), (0.64, Rgb(238, 164, 112)), (1.0, Rgb(238, 164, 112)));
        DrawStars(dc, w, h * 0.34, 60, 2302);
        for (int i = 0; i < 9; i++)
        {
            double y = h * (0.36 + i * 0.027), x = w * rng.NextDouble();
            dc.DrawEllipse(RadialEllipse(x, y, w * 0.30, h * 0.016, Mix(Rgb(40, 56, 84), Rgb(196, 128, 106), i / 8.0), 150), null, new Point(x, y), w * 0.30, h * 0.016);
        }
        DrawGlow(dc, w * 0.26, sea, u * 0.42, Rgb(255, 196, 128, 170));
        dc.DrawRectangle(LinearBrush(0, sea, 0, h, Rgb(146, 116, 116), Rgb(12, 28, 50)), null, new Rect(0, sea, w, h - sea));
        for (int i = 0; i < 300; i++)
        {
            double d = Math.Pow(rng.NextDouble(), 1.7), y = sea + (h - sea) * d, x = rng.NextDouble() * w, len = w * (0.006 + d * 0.045);
            bool warm = Math.Abs(x - w * 0.26) < w * (0.04 + d * 0.11);
            var color = warm ? Rgb(255, 204, 146, (byte)(80 + rng.Next(110))) : rng.Next(2) == 0 ? Rgb(168, 192, 214, (byte)(30 + rng.Next(55))) : Rgb(6, 16, 34, 90);
            dc.DrawLine(FrozenPen(color, Math.Max(0.6, h * (0.0010 + d * 0.0030))), new Point(x, y), new Point(x + len, y));
        }

        double lx = w * 0.765, baseY = h * 0.545, tall = h * 0.36, half = u * 0.040, lampY = baseY - tall;
        DrawBeam(dc, lx, lampY, -w * 0.95, -h * 0.02, h * 0.13, Rgb(255, 238, 190, 150));
        DrawBeam(dc, lx, lampY, w * 0.45, h * 0.01, h * 0.07, Rgb(255, 238, 190, 110));

        // Headland with a snowy top.
        var cliff = CreatePoly((w * 0.50, h * 0.70), (w * 0.545, h * 0.645), (w * 0.585, h * 0.63), (w * 0.62, h * 0.575), (w * 0.68, h * 0.55),
            (w * 0.84, h * 0.535), (w * 0.93, h * 0.56), (w, h * 0.55), (w, h * 0.86), (w * 0.86, h * 0.81), (w * 0.72, h * 0.77), (w * 0.60, h * 0.735));
        dc.DrawGeometry(LinearBrush(0, h * 0.54, 0, h * 0.84, Rgb(62, 66, 86), Rgb(14, 22, 40)), null, cliff);
        dc.PushClip(cliff);
        for (int i = 0; i < 70; i++)
        {
            double x = w * (0.52 + rng.NextDouble() * 0.48), y = h * (0.58 + rng.NextDouble() * 0.24);
            if (i % 3 == 0) DrawSnowLedge(dc, x, y, w * (0.012 + rng.NextDouble() * 0.03), h * 0.007);
            else dc.DrawGeometry(FrozenBrush(Rgb(8, 14, 30, 90)), null, CreatePoly((x, y), (x + w * 0.022, y + h * 0.012), (x + w * 0.017, y + h * 0.065), (x - w * 0.004, y + h * 0.050)));
        }
        dc.Pop();
        dc.DrawGeometry(LinearBrush(0, h * 0.53, 0, h * 0.60, Rgb(240, 240, 248), Rgb(150, 166, 200)), null, CreatePoly((w * 0.60, h * 0.605),
            (w * 0.625, h * 0.565), (w * 0.68, h * 0.538), (w * 0.76, h * 0.53), (w * 0.84, h * 0.522), (w * 0.93, h * 0.546), (w, h * 0.536),
            (w, h * 0.585), (w * 0.93, h * 0.592), (w * 0.86, h * 0.565), (w * 0.78, h * 0.575), (w * 0.70, h * 0.572), (w * 0.65, h * 0.60)));

        // Keeper's house.
        double hx = w * 0.845, hy = h * 0.535, hw = u * 0.13, hh = u * 0.060;
        dc.DrawRectangle(FrozenBrush(Rgb(92, 92, 116)), null, new Rect(hx, hy - hh, hw, hh));
        dc.DrawGeometry(FrozenBrush(Rgb(236, 240, 250)), null, CreatePoly((hx - hw * 0.07, hy - hh), (hx + hw * 0.14, hy - hh * 1.75), (hx + hw * 0.86, hy - hh * 1.75), (hx + hw * 1.07, hy - hh)));
        foreach (double wx in new[] { 0.18, 0.62 })
        {
            DrawGlow(dc, hx + hw * (wx + 0.09), hy - hh * 0.55, hh * 0.9, Rgb(255, 196, 104, 130));
            dc.DrawRectangle(FrozenBrush(Rgb(255, 214, 132)), null, new Rect(hx + hw * wx, hy - hh * 0.75, hw * 0.18, hh * 0.42));
        }

        // Tower, gallery and lamp.
        var tower = CreatePoly((lx - half, baseY), (lx - half * 0.62, lampY + half * 0.9), (lx + half * 0.62, lampY + half * 0.9), (lx + half, baseY));
        dc.DrawGeometry(LinearBrush(lx - half, 0, lx + half, 0, Rgb(250, 244, 238), Rgb(136, 144, 172)), null, tower);
        dc.PushClip(tower);
        for (int i = 0; i < 2; i++) dc.DrawRectangle(LinearBrush(lx - half, 0, lx + half, 0, Rgb(44, 92, 116), Rgb(18, 44, 66)), null, new Rect(lx - half, lampY + tall * (0.27 + i * 0.36), half * 2, tall * 0.17));
        dc.Pop();
        for (int i = 0; i < 3; i++) dc.DrawRectangle(FrozenBrush(Rgb(255, 212, 134)), null, new Rect(lx - half * 0.10, lampY + tall * (0.20 + i * 0.26), half * 0.20, half * 0.42));
        dc.DrawRectangle(FrozenBrush(Rgb(26, 34, 54)), null, new Rect(lx - half * 0.95, lampY + half * 0.66, half * 1.9, half * 0.24));
        dc.DrawRectangle(FrozenBrush(Rgb(240, 244, 252)), null, new Rect(lx - half * 0.98, lampY + half * 0.58, half * 1.96, half * 0.11));
        dc.DrawRectangle(FrozenBrush(Rgb(255, 240, 192)), null, new Rect(lx - half * 0.44, lampY - half * 0.42, half * 0.88, half * 1.02));
        foreach (double bar in new[] { -0.44, 0.0, 0.44 }) dc.DrawLine(FrozenPen(Rgb(26, 34, 54), Math.Max(0.7, half * 0.07)), new Point(lx + half * bar, lampY - half * 0.42), new Point(lx + half * bar, lampY + half * 0.60));
        dc.DrawGeometry(FrozenBrush(Rgb(26, 34, 54)), null, CreateTriangle(lx, lampY - half * 1.25, lx - half * 0.66, lampY - half * 0.40, lx + half * 0.66, lampY - half * 0.40));
        dc.DrawGeometry(FrozenBrush(Rgb(240, 244, 252)), null, CreateTriangle(lx, lampY - half * 1.30, lx - half * 0.40, lampY - half * 0.76, lx + half * 0.40, lampY - half * 0.76));
        DrawGlow(dc, lx, lampY, u * 0.15, Rgb(255, 238, 180, 215));

        foreach (var (x, y, s) in new[] { (0.10, 0.90, 0.085), (0.20, 0.955, 0.060), (0.40, 0.86, 0.045), (0.55, 0.93, 0.075) })
        {
            double rx = w * x, ry = h * y, r = u * s;
            dc.DrawGeometry(FrozenBrush(Rgb(12, 20, 36)), null, CreatePoly((rx - r * 1.5, ry), (rx - r * 0.8, ry - r * 0.55), (rx - r * 0.1, ry - r * 0.80), (rx + r * 0.7, ry - r * 0.42), (rx + r * 1.4, ry)));
            dc.DrawGeometry(FrozenBrush(Rgb(222, 230, 244)), null, CreatePoly((rx - r * 0.95, ry - r * 0.42), (rx - r * 0.75, ry - r * 0.66), (rx - r * 0.1, ry - r * 0.92), (rx + r * 0.72, ry - r * 0.48), (rx + r * 0.3, ry - r * 0.46), (rx - r * 0.15, ry - r * 0.62)));
            dc.DrawLine(FrozenPen(Rgb(216, 230, 244, 150), Math.Max(0.8, r * 0.06)), new Point(rx - r * 1.7, ry), new Point(rx + r * 1.6, ry));
        }
        DrawSnowDust(dc, w, h, 110, 2309, 170);
    }

    // 4. Midnight Avenue: a snowy city street under its lamps.
    private static void DrawMidnightAvenue(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), vx = w * 0.52, vy = h * 0.60;
        var rng = new Random(2401);
        DrawSky(dc, w, h, (0.0, Rgb(18, 20, 48)), (0.40, Rgb(52, 48, 92)), (0.62, Rgb(150, 104, 116)), (1.0, Rgb(150, 104, 116)));
        DrawGlow(dc, vx, vy, u * 0.55, Rgb(255, 180, 118, 130));

        // Clock tower closing the street.
        double tw = u * 0.050, tTop = vy - h * 0.30;
        dc.DrawRectangle(LinearBrush(vx - tw, 0, vx + tw, 0, Rgb(66, 56, 92), Rgb(42, 38, 72)), null, new Rect(vx - tw, tTop, tw * 2, vy - tTop + h * 0.02));
        dc.DrawGeometry(FrozenBrush(Rgb(38, 34, 66)), null, CreateTriangle(vx, tTop - tw * 2.4, vx - tw * 1.15, tTop, vx + tw * 1.15, tTop));
        dc.DrawGeometry(FrozenBrush(Rgb(226, 228, 246)), null, CreatePoly((vx, tTop - tw * 2.5), (vx - tw * 0.62, tTop - tw * 1.1), (vx - tw * 0.12, tTop - tw * 1.3), (vx + tw * 0.5, tTop - tw * 1.2)));
        DrawGlow(dc, vx, tTop + tw * 1.15, tw * 2.2, Rgb(255, 226, 160, 150));
        dc.DrawEllipse(FrozenBrush(Rgb(255, 238, 196)), null, new Point(vx, tTop + tw * 1.15), tw * 0.68, tw * 0.68);
        var hand = FrozenPen(Rgb(60, 44, 60), Math.Max(0.8, tw * 0.10));
        dc.DrawLine(hand, new Point(vx, tTop + tw * 1.15), new Point(vx - tw * 0.05, tTop + tw * 0.66));
        dc.DrawLine(hand, new Point(vx, tTop + tw * 1.15), new Point(vx - tw * 0.22, tTop + tw * 0.86));

        dc.DrawRectangle(LinearBrush(0, vy, 0, h, Rgb(206, 160, 156), Rgb(108, 120, 172)), null, new Rect(0, vy, w, h - vy));
        double X(double side, double z) => vx + side * w * 0.60 / z;
        double Y(double height, double z) => vy + (h * 0.44 - h * height) / z;
        dc.DrawGeometry(LinearBrush(0, vy, 0, h, Rgb(176, 128, 132), Rgb(66, 74, 124)), null,
            CreatePoly((vx - w * 0.006, vy), (vx + w * 0.006, vy), (vx + w * 0.40, h), (vx - w * 0.40, h)));
        foreach (double track in new[] { -0.21, -0.13, 0.13, 0.21 })
            dc.DrawGeometry(FrozenBrush(Rgb(48, 52, 96, 120)), null, CreatePoly((vx, vy), (vx + w * (track + 0.012), h), (vx + w * (track - 0.012), h)));

        double[] depth = [0.92, 1.35, 1.9, 2.7, 3.9, 5.8, 9];
        for (int b = depth.Length - 2; b >= 0; b--)
        {
            double near = depth[b], far = depth[b + 1], haze = Math.Clamp((near - 0.9) / 6, 0, 1);
            foreach (int side in new[] { -1, 1 })
            {
                double tall = 0.98 + rng.NextDouble() * 0.42 + (b % 2) * 0.12;
                Color[] walls = [Rgb(54, 46, 82), Rgb(66, 48, 74), Rgb(42, 48, 86), Rgb(58, 58, 92)];
                Color face = Mix(walls[rng.Next(walls.Length)], Rgb(150, 104, 122), haze * 0.72);
                Point P(double z, double height) => new(X(side, z), Y(height, z));
                FillQuad(dc, face, P(near, 0), P(near, tall), P(far, tall), P(far, 0));
                int cols = 4, rows = 6;
                for (int c = 0; c < cols; c++)
                {
                    double z0 = near + (far - near) * (c + 0.24) / cols, z1 = near + (far - near) * (c + 0.76) / cols;
                    for (int r = 0; r < rows; r++)
                    {
                        double y0 = tall * (0.22 + 0.125 * r), y1 = y0 + tall * 0.075;
                        bool lit = rng.NextDouble() < 0.46;
                        Color pane = lit ? Mix(Rgb(255, 206, 122), Rgb(255, 234, 178), rng.NextDouble()) : Mix(Rgb(30, 32, 66), face, 0.35);
                        FillQuad(dc, pane, P(z0, y0), P(z0, y1), P(z1, y1), P(z1, y0));
                        FillQuad(dc, Rgb(228, 230, 246, 215), P(z0, y0 - tall * 0.012), P(z0, y0), P(z1, y0), P(z1, y0 - tall * 0.012));
                    }
                    // Shop fronts glow at street level.
                    FillQuad(dc, Mix(Rgb(255, 188, 104), Rgb(238, 132, 104), rng.NextDouble()), P(z0, 0.03), P(z0, 0.145), P(z1, 0.145), P(z1, 0.03));
                }
                FillQuad(dc, Mix(Rgb(178, 62, 78), Rgb(52, 104, 118), rng.Next(2)), P(near, 0.155), P(near, 0.185), P(far, 0.185), P(far, 0.155));
                FillQuad(dc, Rgb(236, 236, 250), P(near, 0.183), P(near, 0.198), P(far, 0.198), P(far, 0.183));
                FillQuad(dc, Rgb(232, 234, 250), P(near, tall), P(near, tall + 0.030), P(far, tall + 0.030), P(far, tall));

            }
        }

        foreach (double z in new[] { 6.0, 4.0, 2.75, 1.9, 1.3 })
            foreach (int side in new[] { -1, 1 })
            {
                double x = vx + side * w * 0.43 / z, foot = Y(0, z), top = Y(0.36, z), s = u * 0.050 / z;
                dc.DrawEllipse(RadialEllipse(x, foot, s * 6, s * 1.7, Rgb(255, 206, 140), 150), null, new Point(x, foot), s * 6, s * 1.7);
                dc.DrawLine(FrozenPen(Rgb(24, 22, 46), Math.Max(0.9, s * 0.20)), new Point(x, foot), new Point(x, top));
                DrawGlow(dc, x, top, s * 5.2, Rgb(255, 208, 138, 150));
                dc.DrawEllipse(FrozenBrush(Rgb(255, 240, 200)), null, new Point(x, top), s * 0.62, s * 0.74);
                dc.DrawEllipse(FrozenBrush(Rgb(242, 244, 255)), null, new Point(x, top - s * 0.70), s * 0.74, s * 0.26);
            }
        DrawSnowDust(dc, w, h, 260, 2409, 215);
    }

    // 5. Quiet Bamboo: snow resting on bamboo in a misty jade grove.
    private static void DrawQuietBamboo(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h);
        var rng = new Random(2501);
        DrawSky(dc, w, h, (0.0, Rgb(20, 58, 58)), (0.45, Rgb(74, 128, 116)), (0.80, Rgb(176, 208, 190)), (1.0, Rgb(226, 238, 230)));
        DrawGlow(dc, w * 0.58, h * 0.52, u * 0.62, Rgb(232, 246, 214, 165));

        (int Count, double Width, Color Dark, Color Light)[] layers =
        [
            (22, 0.0052, Rgb(104, 154, 138), Rgb(142, 184, 166)),
            (15, 0.0100, Rgb(48, 104, 86), Rgb(112, 164, 128)),
            (8, 0.0185, Rgb(16, 62, 50), Rgb(98, 154, 98))
        ];
        for (int layer = 0; layer < layers.Length; layer++)
        {
            var (count, width, dark, light) = layers[layer];
            for (int i = 0; i < count; i++)
            {
                double x = w * ((i + 0.1 + rng.NextDouble() * 0.8) / count);
                // Keep a clearing so the light shows through.
                if (layer == 2 && x > w * 0.40 && x < w * 0.76) continue;
                double lean = (rng.NextDouble() - 0.5) * w * 0.05, half = w * width * (0.40 + rng.NextDouble() * 0.22);
                DrawBamboo(dc, x, lean, h * (0.86 + layer * 0.05), h, half, dark, light, layer, rng);
            }
            if (layer < 2)
                dc.DrawRectangle(LinearBrush(0, h * 0.35, 0, h * 0.95, Rgb(196, 222, 206, 0), Rgb(214, 232, 222, 120)), null, new Rect(0, h * 0.35, w, h * 0.65));
        }

        dc.DrawGeometry(LinearBrush(0, h * 0.84, 0, h, Rgb(248, 252, 250), Rgb(158, 192, 188)), null,
            CreateWaveHill(w, h, (0, 0.87), (0.22, 0.90), (0.46, 0.875), (0.70, 0.91), (1, 0.865)));
        for (int i = 0; i < 6; i++)
        {
            double t = i / 5.0, x = w * (0.46 + 0.085 * Math.Sin(t * 4.2)), y = h * (0.905 + t * 0.085), r = u * (0.020 + t * 0.036);
            dc.DrawEllipse(FrozenBrush(Rgb(98, 134, 134, 150)), null, new Point(x, y + r * 0.16), r * 1.5, r * 0.40);
            dc.DrawEllipse(FrozenBrush(Rgb(70, 96, 100)), null, new Point(x, y), r * 1.4, r * 0.36);
            dc.DrawEllipse(FrozenBrush(Rgb(236, 244, 242)), null, new Point(x - r * 0.1, y - r * 0.10), r * 1.12, r * 0.24);
        }
        DrawSnowDust(dc, w, h, 110, 2509, 190);
    }

    // 6. Iceberg Bay: blue icebergs drifting in still, turquoise water.
    private static void DrawIcebergBay(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), sea = h * 0.54;
        var rng = new Random(2601);
        DrawSky(dc, w, h, (0.0, Rgb(76, 124, 176)), (0.30, Rgb(158, 178, 214)), (0.54, Rgb(252, 214, 200)), (1.0, Rgb(252, 214, 200)));
        DrawGlow(dc, w * 0.36, sea - h * 0.05, u * 0.44, Rgb(255, 240, 214, 190));
        dc.DrawEllipse(FrozenBrush(Rgb(255, 250, 232)), null, new Point(w * 0.36, sea - h * 0.06), u * 0.026, u * 0.026);
        DrawRidge(dc, w, h, 0.525, 0.05, 2602, 13, Rgb(178, 176, 206), Rgb(236, 214, 220));
        dc.DrawRectangle(LinearBrush(0, sea, 0, h, Rgb(186, 206, 212), Rgb(6, 74, 104)), null, new Rect(0, sea, w, h - sea));
        for (int i = 0; i < 170; i++)
        {
            double d = Math.Pow(rng.NextDouble(), 1.8), y = sea + (h - sea) * d;
            bool path = rng.Next(3) == 0;
            double x = path ? w * (0.36 + (rng.NextDouble() - 0.5) * (0.05 + d * 0.2)) : rng.NextDouble() * w, len = w * (0.008 + d * 0.05);
            dc.DrawLine(FrozenPen(path ? Rgb(255, 240, 218, 130) : Rgb(214, 244, 244, 50), Math.Max(0.6, h * (0.001 + d * 0.002))), new Point(x - len / 2, y), new Point(x + len / 2, y));
        }

        DrawIceberg(dc, w * 0.20, h * 0.565, w * 0.12, h * 0.085, 2611, 0.45);
        DrawIceberg(dc, w * 0.52, h * 0.575, w * 0.16, h * 0.12, 2612, 0.35);
        DrawIceberg(dc, w * 0.93, h * 0.60, w * 0.22, h * 0.20, 2613, 0.22);
        DrawIceberg(dc, w * 0.70, h * 0.70, w * 0.36, h * 0.42, 2614, 0.0);
        DrawIceberg(dc, w * 0.13, h * 0.76, w * 0.19, h * 0.17, 2615, 0.0);

        for (int i = 0; i < 24; i++)
        {
            double d = 0.45 + rng.NextDouble() * 0.55, x = rng.NextDouble() * w, y = sea + (h - sea) * d, r = u * (0.010 + d * d * 0.052) * (0.5 + rng.NextDouble());
            var floe = CreatePoly((x - r * 1.6, y), (x - r * 0.8, y - r * 0.32), (x + r * 0.5, y - r * 0.36), (x + r * 1.7, y - r * 0.04), (x + r * 0.9, y + r * 0.26), (x - r * 0.7, y + r * 0.28));
            dc.PushTransform(new TranslateTransform(0, r * 0.16));
            dc.DrawGeometry(FrozenBrush(Rgb(94, 184, 200)), null, floe);
            dc.Pop();
            dc.DrawGeometry(FrozenBrush(Rgb(244, 250, 253)), null, floe);
        }
    }

    // 7. Night Train: a lit train crossing a stone viaduct above a frozen river.
    private static void DrawNightTrain(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), deck = h * 0.56;
        var rng = new Random(2701);
        DrawSky(dc, w, h, (0.0, Rgb(12, 16, 42)), (0.40, Rgb(34, 50, 94)), (0.68, Rgb(92, 112, 154)), (1.0, Rgb(120, 140, 176)));
        DrawStars(dc, w, h * 0.46, 150, 2702);
        DrawRidge(dc, w, h, 0.48, 0.20, 2703, 7, Rgb(44, 60, 104), Rgb(126, 148, 192));
        DrawRidge(dc, w, h, 0.60, 0.13, 2704, 9, Rgb(30, 44, 82), Rgb(98, 122, 168));
        dc.DrawGeometry(LinearBrush(0, h * 0.62, 0, h, Rgb(118, 142, 188), Rgb(72, 96, 146)), null,
            CreateWaveHill(w, h, (0, 0.68), (0.24, 0.74), (0.50, 0.82), (0.76, 0.75), (1, 0.66)));

        // Viaduct, with the arches cut out of one solid wall.
        double span = w / 8.0, pier = span * 0.17, spring = deck + h * 0.105;
        var stone = new PathGeometry { FillRule = FillRule.EvenOdd };
        stone.AddGeometry(new RectangleGeometry(new Rect(-span, deck, w + span * 2, h * 0.40)));
        for (int i = -1; i < 9; i++)
        {
            double x0 = i * span + span * 0.5 + pier / 2, x1 = x0 + span - pier, rx = (x1 - x0) / 2, ry = Math.Min(rx, h * 0.072);
            stone.AddGeometry(Geo(g =>
            {
                g.BeginFigure(new Point(x0, h * 1.02), true, true);
                g.LineTo(new Point(x0, spring), true, false);
                g.ArcTo(new Point(x1, spring), new Size(rx, ry), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(new Point(x1, h * 1.02), true, false);
            }));
        }
        stone.Freeze();
        dc.DrawGeometry(LinearBrush(0, deck, 0, h * 0.86, Rgb(94, 98, 132), Rgb(30, 38, 70)), null, stone);
        dc.PushClip(stone);
        for (double y = deck + h * 0.03; y < h * 0.88; y += h * 0.021)
            dc.DrawLine(FrozenPen(Rgb(18, 24, 52, 70), Math.Max(0.6, h * 0.0014)), new Point(0, y), new Point(w, y));
        dc.Pop();
        dc.DrawGeometry(LinearBrush(0, h * 0.70, 0, h, Rgb(204, 218, 242), Rgb(84, 108, 160)), null,
            CreateWaveHill(w, h, (0, 0.73), (0.24, 0.80), (0.50, 0.865), (0.76, 0.81), (1, 0.71)));

        // River below the arches.
        var river = Geo(g =>
        {
            g.BeginFigure(new Point(w * 0.470, h * 0.866), true, true);
            g.BezierTo(new Point(w * 0.40, h * 0.88), new Point(w * 0.58, h * 0.92), new Point(w * 0.30, h), true, false);
            g.LineTo(new Point(w * 0.70, h), true, false);
            g.BezierTo(new Point(w * 0.72, h * 0.91), new Point(w * 0.56, h * 0.88), new Point(w * 0.535, h * 0.866), true, false);
        });
        dc.DrawGeometry(LinearBrush(0, h * 0.86, 0, h, Rgb(110, 142, 190), Rgb(36, 62, 112)), null, river);
        dc.PushClip(river);
        for (int i = 0; i < 40; i++)
        {
            double d = rng.NextDouble(), y = h * (0.875 + d * 0.125), x = w * (0.32 + rng.NextDouble() * 0.38);
            dc.DrawLine(FrozenPen(rng.Next(3) == 0 ? Rgb(255, 208, 134, 130) : Rgb(204, 224, 248, 80), Math.Max(0.6, h * 0.002)), new Point(x, y), new Point(x + w * (0.01 + d * 0.03), y));
        }
        dc.Pop();

        dc.DrawRectangle(FrozenBrush(Rgb(56, 62, 98)), null, new Rect(0, deck - h * 0.004, w, h * 0.020));
        dc.DrawRectangle(FrozenBrush(Rgb(232, 240, 252)), null, new Rect(0, deck - h * 0.013, w, h * 0.012));

        // Train.
        double ch = h * 0.058, cw = w * 0.108, rail = deck - h * 0.010, front = w * 0.70;
        DrawBeam(dc, front + cw * 0.80, rail - ch * 0.62, w * 0.34, h * 0.012, h * 0.055, Rgb(255, 236, 176, 170));
        for (int c = 0; c < 7; c++)
        {
            double x = front - (c + 1) * (cw * 1.035);
            var body = new Rect(x, rail - ch, cw, ch * 0.86);
            DrawGlow(dc, x + cw / 2, rail - ch * 0.5, cw * 0.62, Rgb(255, 190, 96, 90));
            dc.DrawRoundedRectangle(LinearBrush(0, body.Top, 0, body.Bottom, Rgb(38, 92, 92), Rgb(14, 40, 52)), null, body, ch * 0.14, ch * 0.14);
            for (int k = 0; k < 6; k++)
                dc.DrawRectangle(FrozenBrush(Mix(Rgb(255, 206, 116), Rgb(255, 238, 186), rng.NextDouble())), null, new Rect(x + cw * (0.06 + k * 0.152), body.Top + ch * 0.22, cw * 0.105, ch * 0.30));
            dc.DrawRoundedRectangle(FrozenBrush(Rgb(236, 242, 252)), null, new Rect(x - cw * 0.005, body.Top - ch * 0.09, cw * 1.01, ch * 0.17), ch * 0.08, ch * 0.08);
            foreach (double wx in new[] { 0.16, 0.28, 0.72, 0.84 }) dc.DrawEllipse(FrozenBrush(Rgb(12, 14, 30)), null, new Point(x + cw * wx, rail - ch * 0.08), ch * 0.10, ch * 0.10);
        }
        var iron = FrozenBrush(Rgb(18, 22, 42));
        dc.DrawRectangle(iron, null, new Rect(front, rail - ch * 1.10, cw * 0.26, ch * 0.98));
        dc.DrawRectangle(FrozenBrush(Rgb(255, 206, 122)), null, new Rect(front + cw * 0.06, rail - ch * 0.92, cw * 0.13, ch * 0.30));
        dc.DrawRoundedRectangle(LinearBrush(0, rail - ch * 0.86, 0, rail - ch * 0.2, Rgb(74, 84, 118), Rgb(14, 18, 36)), null, new Rect(front + cw * 0.22, rail - ch * 0.86, cw * 0.58, ch * 0.62), ch * 0.24, ch * 0.24);
        dc.DrawRectangle(iron, null, new Rect(front + cw * 0.62, rail - ch * 1.24, cw * 0.075, ch * 0.46));
        dc.DrawGeometry(iron, null, CreateTriangle(front + cw * 0.76, rail - ch * 0.26, front + cw * 0.95, rail - ch * 0.02, front + cw * 0.72, rail - ch * 0.02));
        foreach (double wx in new[] { 0.12, 0.34, 0.50, 0.66 }) dc.DrawEllipse(iron, FrozenPen(Rgb(112, 122, 156), Math.Max(0.6, ch * 0.03)), new Point(front + cw * wx, rail - ch * 0.16), ch * 0.17, ch * 0.17);
        dc.DrawRoundedRectangle(FrozenBrush(Rgb(236, 242, 252)), null, new Rect(front - cw * 0.02, rail - ch * 1.19, cw * 0.30, ch * 0.13), ch * 0.06, ch * 0.06);
        DrawGlow(dc, front + cw * 0.81, rail - ch * 0.62, ch * 0.9, Rgb(255, 240, 190, 230));
        for (int i = 0; i < 46; i++)
        {
            double t = i / 45.0, x = front + cw * 0.65 - t * w * 0.52, y = rail - ch * 1.35 - Math.Pow(t, 0.62) * h * 0.13 + (rng.NextDouble() - 0.5) * h * 0.022 * (0.3 + t);
            double r = ch * (0.22 + t * 1.25);
            dc.DrawEllipse(RadialEllipse(x, y, r * 1.5, r, Rgb(222, 226, 244), (byte)(165 * (1 - t) + 14)), null, new Point(x, y), r * 1.5, r);
        }
        DrawSnowDust(dc, w, h, 120, 2709, 180);
    }

    // 8. Windmill Dusk: windmills beside a frozen canal at sunset.
    private static void DrawWindmillDusk(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), field = h * 0.68;
        var rng = new Random(2801);
        DrawSky(dc, w, h, (0.0, Rgb(48, 40, 96)), (0.30, Rgb(124, 78, 140)), (0.52, Rgb(226, 122, 134)), (0.68, Rgb(255, 196, 132)), (1.0, Rgb(255, 210, 160)));
        for (int i = 0; i < 18; i++)
        {
            double y = h * (0.14 + rng.NextDouble() * 0.44), x = rng.NextDouble() * w, rx = w * (0.10 + rng.NextDouble() * 0.20), ry = h * (0.006 + rng.NextDouble() * 0.014);
            dc.DrawEllipse(RadialEllipse(x, y, rx, ry, Mix(Rgb(178, 98, 154), Rgb(255, 198, 164), y / (h * 0.6)), 150), null, new Point(x, y), rx, ry);
        }
        double sx = w * 0.36, sy = field - h * 0.045;
        DrawGlow(dc, sx, sy, u * 0.52, Rgb(255, 222, 150, 190));
        dc.DrawEllipse(FrozenBrush(Rgb(255, 244, 206)), null, new Point(sx, sy), u * 0.052, u * 0.052);

        dc.DrawGeometry(FrozenBrush(Rgb(156, 98, 138)), null, CreateWaveHill(w, h, (0, 0.665), (0.3, 0.672), (0.55, 0.662), (0.8, 0.672), (1, 0.66)));
        dc.DrawRectangle(LinearBrush(0, field, 0, h, Rgb(250, 206, 188), Rgb(112, 104, 168)), null, new Rect(0, field, w, h - field));
        for (int i = 0; i < 26; i++)
        {
            double t = Math.Pow((i + 1) / 26.0, 1.9), y = field + (h - field) * t;
            dc.DrawLine(FrozenPen(Rgb(150, 118, 172, 60), Math.Max(0.6, h * 0.004 * t)), new Point(0, y), new Point(w, y + h * 0.012 * t));
        }
        // Canal reflecting the sky.
        var canal = Geo(g =>
        {
            g.BeginFigure(new Point(w * 0.352, field), true, true);
            g.BezierTo(new Point(w * 0.34, h * 0.76), new Point(w * 0.22, h * 0.84), new Point(w * 0.10, h), true, false);
            g.LineTo(new Point(w * 0.56, h), true, false);
            g.BezierTo(new Point(w * 0.46, h * 0.84), new Point(w * 0.385, h * 0.76), new Point(w * 0.368, field), true, false);
        });
        dc.DrawGeometry(LinearBrush(0, field, 0, h, Rgb(255, 214, 150), Rgb(92, 66, 134)), FrozenPen(Rgb(255, 246, 240), Math.Max(1, h * 0.006)), canal);
        dc.PushClip(canal);
        for (int i = 0; i < 34; i++)
        {
            double d = rng.NextDouble(), y = field + (h - field) * d, x = w * (0.34 - d * 0.12 + rng.NextDouble() * (0.04 + d * 0.32));
            dc.DrawLine(FrozenPen(Rgb(255, 240, 214, 100), Math.Max(0.6, h * 0.0022)), new Point(x, y), new Point(x + w * (0.01 + d * 0.05), y));
        }
        dc.Pop();

        DrawWindmill(dc, w * 0.145, field + h * 0.012, h * 0.115, 0.35, Rgb(122, 76, 124), Rgb(92, 60, 112));
        DrawWindmill(dc, w * 0.50, field + h * 0.008, h * 0.085, 0.95, Rgb(150, 92, 132), Rgb(124, 78, 124));
        DrawWindmill(dc, w * 0.755, h * 0.835, h * 0.43, 0.52, Rgb(84, 54, 92), Rgb(36, 28, 64));

        dc.DrawGeometry(LinearBrush(0, h * 0.80, 0, h, Rgb(255, 236, 228), Rgb(140, 128, 190)), null,
            CreateWaveHill(w, h, (0, 1.02), (0.46, 1.01), (0.62, 0.86), (0.78, 0.795), (1, 0.815)));
        for (int i = 0; i < 9; i++)
        {
            double t = i / 8.0, x = w * (0.585 + t * 0.44), y = h * (0.915 - 0.055 * Math.Sin(t * 2.6)), s = u * 0.050;
            dc.DrawLine(FrozenPen(Rgb(58, 42, 78), Math.Max(1, s * 0.14)), new Point(x, y), new Point(x, y - s));
            dc.DrawEllipse(FrozenBrush(Rgb(255, 246, 244)), null, new Point(x, y - s * 1.04), s * 0.15, s * 0.10);
            if (i == 8) break;
            double t2 = (i + 1) / 8.0, x2 = w * (0.585 + t2 * 0.44), y2 = h * (0.915 - 0.055 * Math.Sin(t2 * 2.6));
            foreach (double rail in new[] { 0.42, 0.78 }) dc.DrawLine(FrozenPen(Rgb(74, 54, 92), Math.Max(0.8, s * 0.07)), new Point(x, y - s * rail), new Point(x2, y2 - s * rail));
        }
        for (int i = 0; i < 9; i++)
        {
            double row = (i + 1) / 2, side = i % 2 == 0 ? 1 : -1, x = w * 0.20 + row * u * 0.026 * (side > 0 ? 1 : 0.8), y = h * 0.24 + side * row * u * 0.014, s = u * 0.011;
            var wing = FrozenPen(Rgb(52, 36, 78), Math.Max(0.8, s * 0.20));
            dc.DrawLine(wing, new Point(x - s, y - s * 0.55), new Point(x, y));
            dc.DrawLine(wing, new Point(x, y), new Point(x + s, y - s * 0.65));
        }
        DrawSnowDust(dc, w, h, 50, 2809, 120);
    }

    // 9. Turning Stars: star trails wheeling over a summit observatory.
    private static void DrawTurningStars(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h), px = w * 0.60, py = h * 0.30;
        var rng = new Random(2901);
        DrawSky(dc, w, h, (0.0, Rgb(6, 10, 30)), (0.45, Rgb(18, 34, 76)), (0.74, Rgb(56, 88, 134)), (1.0, Rgb(140, 158, 184)));
        double reach = Math.Sqrt(w * w + h * h) * 0.72;
        Color[] hues = [Rgb(214, 228, 255), Rgb(255, 255, 255), Rgb(255, 226, 184), Rgb(164, 200, 255)];
        for (int i = 0; i < 270; i++)
        {
            double r = reach * (0.012 + 0.988 * Math.Pow((i + rng.NextDouble()) / 270, 0.86)), a = rng.NextDouble() * Math.Tau, sweep = 0.45 + rng.NextDouble() * 0.32;
            Color hue = hues[rng.Next(hues.Length)];
            var pen = FrozenPen(Color.FromArgb((byte)(45 + rng.Next(150)), hue.R, hue.G, hue.B), Math.Max(0.6, u * (0.0008 + rng.NextDouble() * 0.0016)));
            dc.DrawGeometry(null, pen, Geo(g =>
            {
                g.BeginFigure(new Point(px + Math.Cos(a) * r, py + Math.Sin(a) * r), false, false);
                g.ArcTo(new Point(px + Math.Cos(a + sweep) * r, py + Math.Sin(a + sweep) * r), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
            }));
        }
        DrawGlow(dc, px, py, u * 0.012, Rgb(255, 255, 255, 230));

        // Peaks standing in a sea of cloud.
        DrawRidge(dc, w, h, 0.76, 0.12, 2902, 8, Rgb(44, 66, 112), Rgb(118, 146, 188));
        for (int layer = 0; layer < 7; layer++)
            for (int i = 0; i < 14; i++)
            {
                double x = w * ((i + rng.NextDouble()) / 13 - 0.03), y = h * (0.785 + layer * 0.035 + (rng.NextDouble() - 0.5) * 0.02), rx = w * (0.07 + rng.NextDouble() * 0.07), ry = h * (0.022 + rng.NextDouble() * 0.020);
                dc.DrawEllipse(RadialEllipse(x, y, rx, ry, Mix(Rgb(112, 138, 180), Rgb(198, 212, 234), layer / 6.0), 185), null, new Point(x, y), rx, ry);
            }

        var summit = CreatePoly((-w * 0.01, h * 0.93), (w * 0.07, h * 0.90), (w * 0.13, h * 0.835), (w * 0.17, h * 0.80), (w * 0.205, h * 0.755), (w * 0.335, h * 0.75),
            (w * 0.38, h * 0.795), (w * 0.43, h * 0.83), (w * 0.50, h * 0.885), (w * 0.60, h * 0.91), (w * 0.74, h * 0.955), (w * 0.90, h * 0.965), (w * 1.01, h * 0.99), (w * 1.01, h * 1.01), (-w * 0.01, h * 1.01));
        dc.DrawGeometry(LinearBrush(0, h * 0.75, 0, h, Rgb(226, 236, 252), Rgb(84, 112, 166)), null, summit);
        dc.PushClip(summit);
        for (int i = 0; i < 34; i++)
        {
            double x = w * (0.04 + rng.NextDouble() * 0.60), y = h * (0.79 + rng.NextDouble() * 0.20), s = u * (0.02 + rng.NextDouble() * 0.05);
            dc.DrawGeometry(FrozenBrush(Rgb(58, 82, 134, 85)), null, CreatePoly((x, y), (x + s * 1.3, y + s * 0.9), (x + s * 0.7, y + s * 1.5), (x + s * 0.1, y + s * 0.7)));
        }
        dc.Pop();

        double ox = w * 0.27, oy = h * 0.755, or = u * 0.092;
        dc.DrawRectangle(LinearBrush(ox - or, 0, ox + or, 0, Rgb(70, 88, 132), Rgb(196, 210, 236)), null, new Rect(ox - or, oy - or * 0.72, or * 2, or * 0.76));
        var dome = Geo(g =>
        {
            g.BeginFigure(new Point(ox - or * 1.06, oy - or * 0.70), true, true);
            g.ArcTo(new Point(ox + or * 1.06, oy - or * 0.70), new Size(or * 1.06, or * 1.10), 0, false, SweepDirection.Clockwise, true, false);
        });
        dc.DrawGeometry(LinearBrush(ox - or, 0, ox + or, 0, Rgb(104, 124, 170), Rgb(240, 246, 255)), null, dome);
        dc.PushClip(dome);
        for (int i = 1; i < 6; i++) dc.DrawEllipse(null, FrozenPen(Rgb(70, 90, 138, 90), Math.Max(0.6, or * 0.014)), new Point(ox, oy - or * 0.70), or * 1.06 * i / 6, or * 1.10);
        dc.DrawGeometry(LinearBrush(0, oy - or * 1.8, 0, oy - or * 0.7, Rgb(255, 190, 108), Rgb(255, 232, 168)), null,
            CreatePoly((ox + or * 0.14, oy - or * 0.70), (ox + or * 0.12, oy - or * 1.85), (ox + or * 0.40, oy - or * 1.85), (ox + or * 0.50, oy - or * 0.70)));
        dc.Pop();
        DrawGlow(dc, ox + or * 0.30, oy - or * 1.25, or * 1.5, Rgb(255, 204, 128, 105));
        dc.DrawRectangle(FrozenBrush(Rgb(58, 74, 116)), null, new Rect(ox - or * 1.10, oy - or * 0.76, or * 2.2, or * 0.10));
        DrawGlow(dc, ox - or * 0.42, oy - or * 0.2, or * 0.6, Rgb(255, 196, 112, 130));
        dc.DrawRectangle(FrozenBrush(Rgb(255, 214, 140)), null, new Rect(ox - or * 0.54, oy - or * 0.44, or * 0.24, or * 0.46));
        dc.DrawGeometry(FrozenBrush(Rgb(236, 244, 255)), null, CreatePoly((ox - or * 1.7, oy + or * 0.22), (ox - or * 1.1, oy - or * 0.02), (ox, oy + or * 0.03), (ox + or * 1.2, oy - or * 0.04), (ox + or * 1.9, oy + or * 0.26)));
    }

    // 10. Frost Ferns: frost growing across a window, with blurred lights outside.
    private static void DrawFrostFerns(DrawingContext dc, double w, double h)
    {
        double u = Math.Min(w, h);
        var rng = new Random(3001);
        DrawSky(dc, w, h, (0.0, Rgb(12, 22, 54)), (0.50, Rgb(30, 54, 104)), (0.80, Rgb(76, 84, 134)), (1.0, Rgb(110, 98, 138)));
        Color[] lights = [Rgb(255, 188, 98), Rgb(255, 222, 156), Rgb(238, 112, 104), Rgb(110, 196, 210), Rgb(255, 160, 86)];
        for (int i = 0; i < 38; i++)
        {
            double x = w * (0.10 + rng.NextDouble() * 0.84), y = h * (0.46 + (rng.NextDouble() - 0.5) * (rng.NextDouble() < 0.7 ? 0.24 : 0.52)), r = u * (0.018 + rng.NextDouble() * 0.046);
            Color c = lights[rng.Next(lights.Length)];
            byte alpha = (byte)(40 + rng.Next(80));
            DrawGlow(dc, x, y, r * 2.4, Color.FromArgb((byte)(alpha / 2), c.R, c.G, c.B));
            dc.DrawEllipse(FrozenBrush(Color.FromArgb(alpha, c.R, c.G, c.B)), FrozenPen(Color.FromArgb((byte)(alpha * 0.8), c.R, c.G, c.B), Math.Max(0.6, r * 0.05)), new Point(x, y), r, r);
        }

        // Frosted haze gathers at the edges of the glass.
        dc.DrawRectangle(LinearBrush(0, h * 0.52, 0, h, Rgb(206, 230, 248, 0), Rgb(214, 234, 250, 165)), null, new Rect(0, h * 0.5, w, h * 0.5));
        DrawGlow(dc, 0, h, u * 0.85, Rgb(222, 240, 252, 130));
        DrawGlow(dc, w, h, u * 0.95, Rgb(222, 240, 252, 130));
        DrawGlow(dc, w, 0, u * 0.45, Rgb(214, 234, 250, 85));

        // The finest needles are invisible in a small preview, so skip them there.
        int deepest = u < 420 ? 1 : 2;
        var stems = new List<(Point A, Point B)>[] { [], [], [] };
        for (int i = 0; i < 17; i++)
        {
            double t = (i + 0.2 + rng.NextDouble() * 0.6) / 17, edge = Math.Abs(t - 0.45) * 2;
            GrowFern(stems, new Point(w * t, h * 1.01), -Math.PI / 2 + (0.45 - t) * -0.5 + (rng.NextDouble() - 0.5) * 0.7, h * (0.20 + 0.34 * edge * edge + rng.NextDouble() * 0.14), 0, (rng.NextDouble() - 0.5) * 1.5, rng, deepest);
        }
        for (int i = 0; i < 5; i++)
        {
            GrowFern(stems, new Point(w * 1.005, h * (0.18 + i * 0.16)), Math.PI + 0.35 + (rng.NextDouble() - 0.5) * 0.6, u * (0.18 + rng.NextDouble() * 0.17), 0, (rng.NextDouble() - 0.5) * 1.6, rng, deepest);
            if (i > 1) GrowFern(stems, new Point(-w * 0.005, h * (0.28 + i * 0.15)), -0.35 + (rng.NextDouble() - 0.5) * 0.6, u * (0.15 + rng.NextDouble() * 0.15), 0, (rng.NextDouble() - 0.5) * 1.6, rng, deepest);
        }
        for (int i = 0; i < 4; i++)
            GrowFern(stems, new Point(w * (0.74 + i * 0.075), -h * 0.005), Math.PI / 2 + 0.2 + (rng.NextDouble() - 0.5) * 0.6, u * (0.12 + i * 0.045), 0, (rng.NextDouble() - 0.5) * 1.6, rng, deepest);

        (double Width, Color Color)[] pens = [(0.0036, Rgb(250, 254, 255, 235)), (0.0019, Rgb(232, 246, 255, 205)), (0.0011, Rgb(212, 236, 252, 165))];
        for (int level = 2; level >= 0; level--)
        {
            var lines = stems[level];
            dc.DrawGeometry(null, FrozenPen(pens[level].Color, Math.Max(0.45, u * pens[level].Width)), Geo(g =>
            {
                foreach (var (a, b) in lines) { g.BeginFigure(a, false, false); g.LineTo(b, true, true); }
            }));
        }
        for (int i = 0; i < 130; i++)
        {
            double x = rng.NextDouble() * w, y = h * Math.Pow(rng.NextDouble(), 0.55), r = u * (0.0010 + rng.NextDouble() * 0.0026);
            dc.DrawEllipse(FrozenBrush(Rgb(246, 252, 255, (byte)(60 + rng.Next(150)))), null, new Point(x, y), Math.Max(0.5, r), Math.Max(0.5, r));
        }
    }

    // --- Shapes used by the scenes ---

    private static void DrawSnowLedge(DrawingContext dc, double x, double y, double width, double height) =>
        dc.DrawGeometry(LinearBrush(0, y - height, 0, y + height, Rgb(244, 250, 255), Rgb(172, 198, 220)), null, Geo(g =>
        {
            g.BeginFigure(new Point(x - width / 2, y + height * 0.5), true, true);
            g.QuadraticBezierTo(new Point(x - width * 0.1, y - height * 1.5), new Point(x + width / 2, y + height * 0.2), true, false);
            g.QuadraticBezierTo(new Point(x, y + height * 0.9), new Point(x - width / 2, y + height * 0.5), true, false);
        }));

    private static void DrawIceColumn(DrawingContext dc, double topX, double top, double x, double bottom, double half, bool full, Color tint)
    {
        double tip = full ? half * 1.25 : half * 0.06, mid = (top + bottom) / 2, midX = (topX + x) / 2;
        var shape = Geo(g =>
        {
            g.BeginFigure(new Point(topX - half, top), true, true);
            g.QuadraticBezierTo(new Point(midX - half * 0.85, mid), new Point(x - tip, bottom), true, false);
            g.LineTo(new Point(x + tip, bottom), true, false);
            g.QuadraticBezierTo(new Point(midX + half * 0.85, mid), new Point(topX + half, top), true, false);
        });
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(225, tint.R, tint.G, tint.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(240, 250, 254, 255), 0.32));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(205, (byte)(tint.R * 0.55), (byte)(tint.G * 0.76), (byte)(tint.B * 0.86)), 1));
        brush.Freeze();
        dc.DrawGeometry(brush, null, shape);
    }

    private static Color IceShade(double depth, double lightTop, Random rng)
    {
        Color near = Mix(Rgb(178, 236, 248), Rgb(44, 146, 206), Math.Min(1, depth * 2));
        Color shade = Mix(near, Rgb(6, 26, 66), Math.Clamp((depth - 0.18) * 1.15, 0, 1));
        shade = Mix(shade, Rgb(196, 242, 255), Math.Max(0, 0.20 * lightTop * (1 - depth)));
        double jitter = rng.NextDouble() - 0.5;
        return jitter > 0 ? Mix(shade, Rgb(226, 250, 255), jitter * 0.34) : Mix(shade, Rgb(2, 16, 50), -jitter * 0.55);
    }

    private static void FillFacet(DrawingContext dc, Color color, Point a, Point b, Point c)
    {
        var brush = FrozenBrush(color);
        // The matching outline hides hairline gaps between neighbours.
        dc.DrawGeometry(brush, FrozenPen(color, 0.8), CreateTriangle(a.X, a.Y, b.X, b.Y, c.X, c.Y));
    }

    private static void FillQuad(DrawingContext dc, Color color, Point a, Point b, Point c, Point d) =>
        dc.DrawGeometry(FrozenBrush(color), null, CreatePoly((a.X, a.Y), (b.X, b.Y), (c.X, c.Y), (d.X, d.Y)));

    private static void DrawBeam(DrawingContext dc, double x, double y, double dx, double dy, double spread, Color color) =>
        dc.DrawGeometry(LinearBrush(x, y, x + dx, y + dy, color, Color.FromArgb(0, color.R, color.G, color.B)), null,
            CreateTriangle(x, y, x + dx, y + dy - spread, x + dx, y + dy + spread));

    private static void DrawBamboo(DrawingContext dc, double x, double lean, double ground, double h, double half, Color dark, Color light, int layer, Random rng)
    {
        double y = ground + h * 0.04, step = h * (0.13 + rng.NextDouble() * 0.05);
        double At(double yy) => x + lean * (1 - yy / ground);
        while (y > -step)
        {
            double top = y - step, x0 = At(y), x1 = At(top);
            dc.DrawGeometry(LinearBrush(Math.Min(x0, x1) - half, 0, Math.Max(x0, x1) + half, 0, light, dark), null,
                CreatePoly((x0 - half, y), (x1 - half, top + h * 0.003), (x1 + half, top + h * 0.003), (x0 + half, y)));
            dc.DrawRoundedRectangle(FrozenBrush(Mix(light, Rgb(236, 244, 226), 0.35)), null, new Rect(x1 - half * 1.18, top - h * 0.002, half * 2.36, h * 0.006), h * 0.003, h * 0.003);
            if (layer > 0 && rng.NextDouble() < 0.42 + (y < h * 0.6 ? 0.25 : 0))
            {
                int side = rng.Next(2) == 0 ? -1 : 1;
                double reach = h * (0.05 + layer * 0.028) * (0.7 + rng.NextDouble() * 0.6), ex = x1 + side * reach * 1.3, ey = top - reach * 0.45;
                dc.DrawLine(FrozenPen(dark, Math.Max(0.7, half * 0.22)), new Point(x1, top), new Point(ex, ey));
                for (int leaf = 0; leaf < 6; leaf++)
                {
                    double t = 0.35 + leaf * 0.13, lx = x1 + (ex - x1) * t, ly = top + (ey - top) * t, a = side > 0 ? 0.25 + rng.NextDouble() * 0.9 : Math.PI - 0.25 - rng.NextDouble() * 0.9, len = reach * (0.55 + rng.NextDouble() * 0.35);
                    DrawLeaf(dc, lx, ly, a, len, len * 0.085, Mix(dark, light, 0.15 + rng.NextDouble() * 0.5));
                    if (leaf % 2 == 0) DrawLeaf(dc, lx, ly - len * 0.03, a, len * 0.72, len * 0.060, Rgb(244, 250, 248, (byte)(layer == 2 ? 240 : 190)));
                }
                dc.DrawEllipse(FrozenBrush(Rgb(246, 251, 250)), null, new Point(x1 + (ex - x1) * 0.62, top + (ey - top) * 0.62 - reach * 0.035), reach * 0.30, reach * 0.070);
            }
            y = top;
        }
    }

    private static void DrawLeaf(DrawingContext dc, double x, double y, double angle, double length, double width, Color color)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle), mx = x + cos * length * 0.4, my = y + sin * length * 0.4;
        dc.DrawGeometry(FrozenBrush(color), null, Geo(g =>
        {
            g.BeginFigure(new Point(x, y), true, true);
            g.QuadraticBezierTo(new Point(mx - sin * width * 2, my + cos * width * 2), new Point(x + cos * length, y + sin * length), true, false);
            g.QuadraticBezierTo(new Point(mx + sin * width * 2, my - cos * width * 2), new Point(x, y), true, false);
        }));
    }

    private static void DrawIceberg(DrawingContext dc, double cx, double water, double width, double height, int seed, double haze)
    {
        var rng = new Random(seed);
        const int n = 9;
        var top = new Point[n + 1];
        double peak = 0.32 + rng.NextDouble() * 0.30;
        for (int i = 0; i <= n; i++)
        {
            double t = (double)i / n, rise = t < peak ? t / peak : (1 - t) / (1 - peak);
            double y = i is 0 or n ? 0 : Math.Pow(rise, 0.80) * (0.78 + rng.NextDouble() * 0.30);
            top[i] = new Point(cx + (t - 0.5) * width, water - Math.Min(1, y) * height);
        }
        Color Air(Color c) => Mix(c, Rgb(214, 204, 222), haze);
        void Half(bool mirrored)
        {
            var shade = new Random(seed + 1);
            Point M(Point p) => mirrored ? new Point(p.X, water + (water - p.Y) * 0.62) : p;
            for (int i = 0; i < n; i++)
            {
                Point a = top[i], b = top[i + 1], ground0 = new(a.X, water), ground1 = new(b.X, water);
                double split = 0.35 + shade.NextDouble() * 0.4;
                Point mid = new((a.X + b.X) / 2 + (shade.NextDouble() - 0.5) * width * 0.05, water - (water - Math.Min(a.Y, b.Y)) * split);
                bool lit = (double)i / n < peak;
                Color light = Air(Rgb(250, 248, 250)), blue = Air(Rgb(118, 188, 220)), deep = Air(Rgb(54, 128, 178));
                Color upper = Mix(lit ? light : blue, lit ? blue : deep, shade.NextDouble() * 0.32);
                Color lower = Mix(lit ? Mix(light, blue, 0.35) : deep, blue, shade.NextDouble() * 0.45);
                if (mirrored) { upper = Mix(upper, Rgb(26, 112, 140), 0.55); lower = Mix(lower, Rgb(26, 112, 140), 0.55); }
                FillFacet(dc, upper, M(a), M(b), M(mid));
                FillFacet(dc, lower, M(a), M(mid), M(ground0));
                FillFacet(dc, Mix(lower, deep, 0.25), M(mid), M(b), M(ground1));
                FillFacet(dc, Mix(lower, blue, 0.30), M(mid), M(ground1), M(ground0));
            }
        }
        dc.PushOpacity(0.62);
        Half(true);
        dc.Pop();
        Half(false);
        dc.DrawLine(FrozenPen(Rgb(226, 250, 252, 190), Math.Max(0.8, height * 0.012)), new Point(cx - width * 0.52, water), new Point(cx + width * 0.52, water));
    }

    private static void DrawWindmill(DrawingContext dc, double x, double ground, double tall, double turn, Color light, Color dark)
    {
        double half = tall * 0.17, capY = ground - tall * 0.80;
        dc.DrawGeometry(LinearBrush(x - half, 0, x + half, 0, light, dark), null,
            CreatePoly((x - half, ground), (x - half * 0.56, capY), (x + half * 0.56, capY), (x + half, ground)));
        dc.DrawRectangle(FrozenBrush(dark), null, new Rect(x - half * 1.25, ground - tall * 0.285, half * 2.5, tall * 0.020));
        dc.DrawRectangle(FrozenBrush(Rgb(255, 244, 242)), null, new Rect(x - half * 1.27, ground - tall * 0.300, half * 2.54, tall * 0.016));
        foreach (var (wx, wy) in new[] { (-0.22, 0.42), (0.16, 0.58), (-0.10, 0.14) })
            dc.DrawRectangle(FrozenBrush(Rgb(255, 214, 136)), null, new Rect(x + half * wx, ground - tall * (wy + 0.05), half * 0.26, tall * 0.050));
        dc.DrawGeometry(FrozenBrush(dark), null, Geo(g =>
        {
            g.BeginFigure(new Point(x - half * 0.70, capY), true, true);
            g.QuadraticBezierTo(new Point(x - half * 0.50, capY - tall * 0.13), new Point(x + half * 0.05, capY - tall * 0.13), true, false);
            g.QuadraticBezierTo(new Point(x + half * 0.60, capY - tall * 0.12), new Point(x + half * 0.72, capY), true, false);
        }));
        dc.DrawGeometry(FrozenBrush(Rgb(255, 244, 242)), null, Geo(g =>
        {
            g.BeginFigure(new Point(x - half * 0.58, capY - tall * 0.055), true, true);
            g.QuadraticBezierTo(new Point(x - half * 0.42, capY - tall * 0.145), new Point(x + half * 0.05, capY - tall * 0.145), true, false);
            g.QuadraticBezierTo(new Point(x + half * 0.54, capY - tall * 0.135), new Point(x + half * 0.62, capY - tall * 0.055), true, false);
            g.QuadraticBezierTo(new Point(x, capY - tall * 0.10), new Point(x - half * 0.58, capY - tall * 0.055), true, false);
        }));
        double hubY = capY - tall * 0.045, arm = tall * 0.56, sail = tall * 0.085;
        var spar = FrozenPen(dark, Math.Max(1, tall * 0.013));
        var lath = FrozenPen(Color.FromArgb(220, dark.R, dark.G, dark.B), Math.Max(0.6, tall * 0.0050));
        for (int i = 0; i < 4; i++)
        {
            double a = turn + i * Math.PI / 2, cos = Math.Cos(a), sin = Math.Sin(a);
            Point P(double along, double across) => new(x + cos * along - sin * across, hubY + sin * along + cos * across);
            FillQuad(dc, Rgb(255, 236, 226, 70), P(arm * 0.20, 0), P(arm, 0), P(arm, sail), P(arm * 0.20, sail));
            for (int k = 0; k <= 9; k++) dc.DrawLine(lath, P(arm * (0.20 + k * 0.0889), 0), P(arm * (0.20 + k * 0.0889), sail));
            dc.DrawLine(lath, P(arm * 0.20, sail), P(arm, sail));
            dc.DrawLine(lath, P(arm * 0.20, sail * 0.5), P(arm, sail * 0.5));
            dc.DrawLine(spar, P(0, 0), P(arm * 1.01, 0));
        }
        dc.DrawEllipse(FrozenBrush(dark), null, new Point(x, hubY), tall * 0.022, tall * 0.022);
    }

    private static void GrowFern(List<(Point A, Point B)>[] lines, Point start, double angle, double length, int level, double curl, Random rng, int deepest = 2)
    {
        int steps = level == 0 ? 20 : level == 1 ? 9 : 1;
        Point at = start;
        for (int i = 0; i < steps; i++)
        {
            double t = (double)i / steps, step = length / steps;
            angle += curl / steps + (level == 2 ? 0 : (rng.NextDouble() - 0.5) * 0.05);
            var next = new Point(at.X + Math.Cos(angle) * step, at.Y + Math.Sin(angle) * step);
            lines[level].Add((at, next));
            if (level < deepest && i > 0)
            {
                double side = length * (level == 0 ? 0.34 : 0.36) * Math.Pow(1 - t, 0.75) * (0.75 + rng.NextDouble() * 0.4);
                GrowFern(lines, next, angle - 0.95, side, level + 1, 0.35, rng, deepest);
                GrowFern(lines, next, angle + 0.95, side, level + 1, -0.35, rng, deepest);
            }
            at = next;
        }
    }

    private static RadialGradientBrush RadialEllipse(double cx, double cy, double rx, double ry, Color color, byte alpha)
    {
        var brush = new RadialGradientBrush(Color.FromArgb(alpha, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B))
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(cx, cy),
            GradientOrigin = new Point(cx, cy),
            RadiusX = rx,
            RadiusY = ry
        };
        brush.Freeze();
        return brush;
    }

    private static StreamGeometry Geo(Action<StreamGeometryContext> draw)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open()) draw(context);
        geometry.Freeze();
        return geometry;
    }

    private static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    }
}
