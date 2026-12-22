using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frostsill.Windows.Wallpapers;

public sealed record ProceduralWallpaperSpec(string Id, string Title, string Subtitle);

/// <summary>
/// Clean-room generator for 10 original procedural winter wallpapers rendered offscreen
/// with frozen WPF brushes, gradients, and vector geometry.
/// </summary>
public static class ProceduralWallpapers
{
    public const int DefaultWidth = 1920;
    public const int DefaultHeight = 1080;

    public static IReadOnlyList<ProceduralWallpaperSpec> All { get; } =
    [
        new("emerald-ribbons", "Emerald Ribbons", "Aurora ribbons glowing above mountain pines"),
        new("amber-lake", "Amber Lake", "Amber-violet sky mirrored on frozen water"),
        new("powder-dawn", "Powder Dawn", "Crisp dawn alpenglow and sweeping powder lines"),
        new("hearthlight", "Hearthlight", "Snow-roofed cabin with golden windows and smoke"),
        new("moonlit-crest", "Moonlit Crest", "Moonlit alpine crest with a lone fox"),
        new("slate-storm", "Slate Storm", "Misty slate storm sky over frosted evergreens"),
        new("rose-summit", "Rose Summit", "Rose-gold sunrise and suspended sky tram"),
        new("starlit-drifts", "Starlit Drifts", "Starry midnight drifts with a cozy snowman"),
        new("lantern-valley", "Lantern Valley", "Twilight snow slopes and distant lantern"),
        new("frosted-boughs", "Frosted Boughs", "Frosted boughs and winter robin at blue hour")
    ];

    public static ProceduralWallpaperSpec? Find(string id) =>
        All.FirstOrDefault(spec => string.Equals(spec.Id, id, StringComparison.OrdinalIgnoreCase));

    public static string StorageDirectory(string dataDirectory) =>
        Path.Combine(dataDirectory, "Wallpapers", "Procedural");

    public static string FilePathFor(string dataDirectory, string id, int width = DefaultWidth, int height = DefaultHeight)
    {
        var spec = Find(id) ?? throw new ArgumentException($"Unknown procedural wallpaper '{id}'.", nameof(id));
        var (w, h) = ClampDimensions(width, height);
        return Path.Combine(StorageDirectory(dataDirectory), $"{spec.Id}-{w}x{h}.jpg");
    }

    public static string EnsureSaved(string dataDirectory, string id, int width = DefaultWidth, int height = DefaultHeight)
    {
        var spec = Find(id) ?? throw new ArgumentException($"Unknown procedural wallpaper '{id}'.", nameof(id));
        string targetPath = FilePathFor(dataDirectory, spec.Id, width, height);
        VerifyDirectory(dataDirectory);

        var info = new FileInfo(targetPath);
        if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The procedural wallpaper file is redirected.");
        if (info.Exists && info.Length > 0)
            return targetPath;

        return RenderAndSaveJpeg(dataDirectory, spec.Id, width, height);
    }

    public static string RenderAndSaveJpeg(string dataDirectory, string id, int width = DefaultWidth, int height = DefaultHeight)
    {
        var spec = Find(id) ?? throw new ArgumentException($"Unknown procedural wallpaper '{id}'.", nameof(id));
        var (w, h) = ClampDimensions(width, height);
        VerifyDirectory(dataDirectory);

        string directory = StorageDirectory(dataDirectory);
        string targetPath = Path.Combine(directory, $"{spec.Id}-{w}x{h}.jpg");
        string tempPath = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");

        BitmapSource bitmap = RenderBitmap(spec.Id, w, h);
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       8192, FileOptions.WriteThrough))
            {
                var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                encoder.Save(stream);
                stream.Flush(true);
            }
            File.Move(tempPath, targetPath, overwrite: true);
            return targetPath;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static BitmapSource RenderBitmap(string id, int width, int height)
    {
        var spec = Find(id) ?? throw new ArgumentException($"Unknown procedural wallpaper '{id}'.", nameof(id));
        var (w, h) = ClampDimensions(width, height);

        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            var clip = new RectangleGeometry(new Rect(0, 0, w, h));
            clip.Freeze();
            dc.PushClip(clip);
            switch (spec.Id)
            {
                case "moonlit-crest": DrawMoonlitCrest(dc, w, h); break;
                case "rose-summit": DrawRoseSummit(dc, w, h); break;
                case "lantern-valley": DrawLanternValley(dc, w, h); break;
                case "frosted-boughs": DrawFrostedBoughs(dc, w, h); break;
                case "amber-lake": DrawAmberLake(dc, w, h); break;
                case "starlit-drifts": DrawStarlitDrifts(dc, w, h); break;
                case "emerald-ribbons": DrawEmeraldRibbons(dc, w, h); break;
                case "hearthlight": DrawHearthlight(dc, w, h); break;
                case "powder-dawn": DrawPowderDawn(dc, w, h); break;
                case "slate-storm": DrawSlateStorm(dc, w, h); break;
            }
            dc.Pop();
        }

        var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    private static (int Width, int Height) ClampDimensions(int width, int height)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        return (Math.Clamp(width, 64, 5120), Math.Clamp(height, 64, 3840));
    }

    private static void VerifyDirectory(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        if (File.GetAttributes(dataDirectory).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The wallpaper directory is redirected.");

        string wallpapers = Path.Combine(dataDirectory, "Wallpapers");
        Directory.CreateDirectory(wallpapers);
        if (File.GetAttributes(wallpapers).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The wallpaper directory is redirected.");

        string procedural = StorageDirectory(dataDirectory);
        Directory.CreateDirectory(procedural);
        if (File.GetAttributes(procedural).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The procedural wallpaper directory is redirected.");
    }

    // 1. Moonlit Crest: deep moonlit alpine ridge, layered silhouettes, lone fox on crest.
    private static void DrawMoonlitCrest(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(9, 16, 36)),
            (0.42, Rgb(20, 35, 68)),
            (0.76, Rgb(47, 68, 108)),
            (1.0, Rgb(106, 128, 162)));
        DrawStars(dc, w, h * 0.62, 110, 401);
        DrawMoon(dc, w * 0.68, h * 0.28, Math.Min(w, h) * 0.085, Rgb(246, 249, 255), Rgb(155, 195, 255));

        DrawRidge(dc, w, h, 0.56, 0.14, 411, 7, Rgb(30, 48, 82), Rgb(76, 100, 138));
        DrawRidge(dc, w, h, 0.66, 0.11, 412, 6, Rgb(20, 34, 62), Rgb(98, 126, 168));
        DrawPineBelt(dc, w, h, 0.72, 0.06, 16, 413, Rgb(13, 25, 45), Rgb(168, 195, 224));

        // Foreground moonlit snow ridge
        var fg = CreateWaveHill(w, h,
            (0.00, 0.76), (0.28, 0.72), (0.52, 0.69), (0.76, 0.75), (1.00, 0.80));
        var fgBrush = LinearBrush(0, h * 0.68, 0, h, Rgb(205, 220, 240), Rgb(62, 86, 124));
        dc.DrawGeometry(fgBrush, null, fg);

        // Rim highlight along ridge crest
        var crestPen = FrozenPen(Rgb(236, 244, 255, 190), Math.Max(1.0, h * 0.0028));
        var crestGeo = CreateWaveCurve(w, h,
            (0.00, 0.76), (0.28, 0.72), (0.52, 0.69), (0.76, 0.75), (1.00, 0.80));
        dc.DrawGeometry(null, crestPen, crestGeo);

        // Lone fox silhouette perched on the moonlit crest near x = 0.50
        double foxX = w * 0.50;
        double foxY = h * 0.696;
        double s = Math.Min(w, h) * 0.092;
        DrawFoxSilhouette(dc, foxX, foxY, s);

        DrawSnowDust(dc, w, h, 65, 419, 130);
    }

    // 2. Rose Summit: pastel rose-gold sunrise over alpine peaks with suspended sky tram.
    private static void DrawRoseSummit(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(62, 84, 128)),
            (0.32, Rgb(155, 134, 166)),
            (0.60, Rgb(240, 174, 152)),
            (0.84, Rgb(254, 222, 184)),
            (1.0, Rgb(255, 242, 220)));

        // Low morning sun glow behind peaks
        DrawGlow(dc, w * 0.28, h * 0.60, Math.Min(w, h) * 0.42, Rgb(255, 232, 188, 170));
        DrawGlow(dc, w * 0.28, h * 0.60, Math.Min(w, h) * 0.14, Rgb(255, 250, 235, 235));

        DrawRidge(dc, w, h, 0.52, 0.22, 511, 6, Rgb(178, 136, 152), Rgb(252, 212, 188));
        DrawRidge(dc, w, h, 0.64, 0.16, 512, 7, Rgb(118, 98, 134), Rgb(232, 186, 176));
        DrawRidge(dc, w, h, 0.78, 0.10, 513, 6, Rgb(66, 68, 102), Rgb(176, 158, 178));

        // Sweeping cable from upper left toward distant ridge tower
        double x0 = -w * 0.04, y0 = h * 0.20;
        double x1 = w * 0.52, y1 = h * 0.39;
        double x2 = w * 1.04, y2 = h * 0.50;
        var cable = new StreamGeometry();
        using (var ctx = cable.Open())
        {
            ctx.BeginFigure(new Point(x0, y0), false, false);
            ctx.QuadraticBezierTo(new Point(x1, y1), new Point(x2, y2), true, false);
        }
        cable.Freeze();
        dc.DrawGeometry(null, FrozenPen(Rgb(40, 38, 62, 210), Math.Max(1.0, h * 0.0028)), cable);

        // Secondary return cable
        var cable2 = new StreamGeometry();
        using (var ctx = cable2.Open())
        {
            ctx.BeginFigure(new Point(x0, y0 - h * 0.018), false, false);
            ctx.QuadraticBezierTo(new Point(x1, y1 - h * 0.016), new Point(x2, y2 - h * 0.010), true, false);
        }
        cable2.Freeze();
        dc.DrawGeometry(null, FrozenPen(Rgb(46, 44, 70, 120), Math.Max(0.7, h * 0.0018)), cable2);

        // Distant steel pylon tower
        double tx = w * 0.80, ty = h * 0.448;
        var towerPen = FrozenPen(Rgb(48, 46, 74), Math.Max(1.2, h * 0.004));
        dc.DrawLine(towerPen, new Point(tx, ty - h * 0.012), new Point(tx - w * 0.022, h * 0.78));
        dc.DrawLine(towerPen, new Point(tx, ty - h * 0.012), new Point(tx + w * 0.022, h * 0.78));
        dc.DrawLine(towerPen, new Point(tx - w * 0.024, ty), new Point(tx + w * 0.024, ty));

        // Suspended sky tram at t = 0.42
        const double ct = 0.42;
        double gx = (1 - ct) * (1 - ct) * x0 + 2 * (1 - ct) * ct * x1 + ct * ct * x2;
        double gy = (1 - ct) * (1 - ct) * y0 + 2 * (1 - ct) * ct * y1 + ct * ct * y2;
        double gs = Math.Min(w, h) * 0.072;
        var dark = FrozenBrush(Rgb(44, 38, 60));
        var cabinBody = FrozenBrush(Rgb(166, 62, 68));
        var glassWarm = LinearBrush(gx - gs * 0.45, gy + gs * 0.65, gx + gs * 0.45, gy + gs * 1.1,
            Rgb(255, 224, 152), Rgb(242, 168, 108));

        // Hanger arm & grip
        var armPen = FrozenPen(Rgb(44, 38, 60), Math.Max(1.4, gs * 0.075));
        dc.DrawRectangle(dark, null, new Rect(gx - gs * 0.16, gy - gs * 0.09, gs * 0.32, gs * 0.16));
        dc.DrawLine(armPen, new Point(gx, gy), new Point(gx, gy + gs * 0.56));
        // Cabin shell
        dc.DrawRoundedRectangle(cabinBody, null, new Rect(gx - gs * 0.55, gy + gs * 0.50, gs * 1.10, gs * 0.76), gs * 0.20, gs * 0.20);
        // Roof highlight & glowing windows
        dc.DrawRoundedRectangle(FrozenBrush(Rgb(246, 220, 212)), null, new Rect(gx - gs * 0.50, gy + gs * 0.47, gs * 1.00, gs * 0.11), gs * 0.05, gs * 0.05);
        dc.DrawRoundedRectangle(glassWarm, null, new Rect(gx - gs * 0.42, gy + gs * 0.66, gs * 0.38, gs * 0.30), gs * 0.05, gs * 0.05);
        dc.DrawRoundedRectangle(glassWarm, null, new Rect(gx + gs * 0.04, gy + gs * 0.66, gs * 0.38, gs * 0.30), gs * 0.05, gs * 0.05);
        // Soft morning rim
        DrawSnowDust(dc, w, h, 35, 520, 100);
    }

    // 3. Lantern Valley: twilight snowy curves, pine clusters, distant warm lantern glow.
    private static void DrawLanternValley(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(18, 22, 54)),
            (0.45, Rgb(54, 48, 96)),
            (0.80, Rgb(126, 98, 138)),
            (1.0, Rgb(198, 146, 152)));
        DrawStars(dc, w, h * 0.52, 85, 601);

        // Soft distant moon
        DrawMoon(dc, w * 0.22, h * 0.26, Math.Min(w, h) * 0.055, Rgb(255, 240, 228), Rgb(218, 165, 178));

        // Distant hills
        var h1 = CreateWaveHill(w, h, (0.0, 0.62), (0.35, 0.53), (0.72, 0.60), (1.0, 0.56));
        dc.DrawGeometry(LinearBrush(0, h * 0.50, 0, h * 0.78, Rgb(110, 108, 152), Rgb(62, 68, 114)), null, h1);

        // Sweeping sled slope from left down toward cozy valley
        var h2 = CreateWaveHill(w, h, (0.0, 0.56), (0.28, 0.66), (0.62, 0.79), (1.0, 0.72));
        dc.DrawGeometry(LinearBrush(0, h * 0.56, 0, h, Rgb(214, 222, 242), Rgb(112, 128, 168)), null, h2);

        // Sled tracks sweeping down the slope
        var trackPen = FrozenPen(Rgb(136, 154, 194, 185), Math.Max(1.2, h * 0.0045));
        for (int offset = -1; offset <= 1; offset += 2)
        {
            double d = offset * Math.Min(w, h) * 0.011;
            var track = new StreamGeometry();
            using (var ctx = track.Open())
            {
                ctx.BeginFigure(new Point(w * 0.08 + d, h * 0.60), false, false);
                ctx.BezierTo(
                    new Point(w * 0.26 + d * 1.4, h * 0.69),
                    new Point(w * 0.44 + d * 1.8, h * 0.80),
                    new Point(w * 0.74 + d * 2.1, h * 0.83),
                    true, false);
            }
            track.Freeze();
            dc.DrawGeometry(null, trackPen, track);
        }

        // Foreground curved snowbank
        var h3 = CreateWaveHill(w, h, (0.0, 0.88), (0.38, 0.84), (0.76, 0.78), (1.0, 0.83));
        dc.DrawGeometry(LinearBrush(0, h * 0.78, 0, h, Rgb(178, 194, 224), Rgb(76, 94, 136)), null, h3);

        // Pine clusters framing hill
        DrawPine(dc, w * 0.11, h * 0.68, h * 0.20, Rgb(24, 38, 62), Rgb(200, 214, 238));
        DrawPine(dc, w * 0.18, h * 0.71, h * 0.15, Rgb(30, 46, 72), Rgb(210, 222, 244));
        DrawPine(dc, w * 0.90, h * 0.82, h * 0.24, Rgb(20, 32, 54), Rgb(192, 208, 236));
        DrawPine(dc, w * 0.83, h * 0.80, h * 0.17, Rgb(28, 44, 68), Rgb(205, 218, 240));

        // Tiny distant cabin lantern glow at bottom valley
        double cx = w * 0.74, cy = h * 0.74;
        double cs = Math.Min(w, h) * 0.045;
        DrawGlow(dc, cx + cs * 0.2, cy + cs * 0.2, cs * 3.8, Rgb(255, 194, 96, 130));
        dc.DrawRectangle(FrozenBrush(Rgb(36, 30, 48)), null, new Rect(cx - cs * 0.5, cy, cs, cs * 0.72));
        var roof = CreateTriangle(cx - cs * 0.68, cy + cs * 0.04, cx, cy - cs * 0.45, cx + cs * 0.68, cy + cs * 0.04);
        dc.DrawGeometry(FrozenBrush(Rgb(220, 226, 242)), null, roof);
        dc.DrawRectangle(FrozenBrush(Rgb(255, 210, 118)), null, new Rect(cx - cs * 0.16, cy + cs * 0.20, cs * 0.34, cs * 0.28));

        DrawSnowDust(dc, w, h, 75, 618, 150);
    }

    // 4. Frosted Boughs: frosted blue-hour garden boughs, snow-laden evergreens, perched robin.
    private static void DrawFrostedBoughs(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(22, 42, 76)),
            (0.46, Rgb(54, 86, 128)),
            (0.80, Rgb(142, 162, 188)),
            (1.0, Rgb(232, 196, 178)));

        DrawGlow(dc, w * 0.66, h * 0.86, Math.Min(w, h) * 0.52, Rgb(250, 200, 164, 105));
        DrawPineBelt(dc, w, h, 0.86, 0.16, 12, 701, Rgb(30, 52, 78, 180), Rgb(212, 226, 242, 170));

        // Soft garden snow mound
        var ground = CreateWaveHill(w, h, (0.0, 0.88), (0.42, 0.84), (0.78, 0.89), (1.0, 0.86));
        dc.DrawGeometry(LinearBrush(0, h * 0.83, 0, h, Rgb(220, 232, 246), Rgb(148, 170, 200)), null, ground);

        // Arching frosted foreground branch across upper-left to center-right
        var branchPen = FrozenPen(Rgb(46, 38, 42), Math.Max(3.0, Math.Min(w, h) * 0.018));
        var snowCapPen = FrozenPen(Rgb(238, 246, 255, 230), Math.Max(1.8, Math.Min(w, h) * 0.010));
        var branch = new StreamGeometry();
        using (var ctx = branch.Open())
        {
            ctx.BeginFigure(new Point(-w * 0.04, h * 0.42), false, false);
            ctx.BezierTo(new Point(w * 0.24, h * 0.34), new Point(w * 0.46, h * 0.50), new Point(w * 0.72, h * 0.44), true, false);
        }
        branch.Freeze();
        var branchSnow = new StreamGeometry();
        using (var ctx = branchSnow.Open())
        {
            ctx.BeginFigure(new Point(-w * 0.04, h * 0.408), false, false);
            ctx.BezierTo(new Point(w * 0.24, h * 0.328), new Point(w * 0.46, h * 0.488), new Point(w * 0.72, h * 0.428), true, false);
        }
        branchSnow.Freeze();
        dc.DrawGeometry(null, branchPen, branch);
        dc.DrawGeometry(null, snowCapPen, branchSnow);

        // Secondary twig & winter berries
        var twigPen = FrozenPen(Rgb(54, 44, 48), Math.Max(1.5, Math.Min(w, h) * 0.007));
        dc.DrawLine(twigPen, new Point(w * 0.18, h * 0.39), new Point(w * 0.28, h * 0.26));
        dc.DrawLine(twigPen, new Point(w * 0.52, h * 0.45), new Point(w * 0.64, h * 0.56));
        var berry = FrozenBrush(Rgb(206, 48, 52));
        var berryGlow = FrozenBrush(Rgb(240, 118, 108));
        double br = Math.Max(2.2, Math.Min(w, h) * 0.011);
        foreach (var (bx, by) in new[] { (0.25, 0.30), (0.27, 0.28), (0.29, 0.31), (0.60, 0.52), (0.62, 0.54), (0.64, 0.51) })
        {
            dc.DrawEllipse(berry, null, new Point(w * bx, h * by), br, br);
            dc.DrawEllipse(berryGlow, null, new Point(w * bx - br * 0.28, h * by - br * 0.28), br * 0.28, br * 0.28);
        }

        // Perched robin silhouette with warm russet breast
        double rx = w * 0.42, ry = h * 0.42;
        double rs = Math.Min(w, h) * 0.092;
        DrawRobin(dc, rx, ry, rs);

        DrawSnowDust(dc, w, h, 90, 712, 165);
    }

    // 5. Amber Lake: frozen alpine pond reflecting soft amber-violet dusk sky & peaks.
    private static void DrawAmberLake(DrawingContext dc, double w, double h)
    {
        double horizon = h * 0.54;
        // Upper sky
        DrawSky(dc, w, horizon,
            (0.0, Rgb(42, 34, 78)),
            (0.45, Rgb(128, 78, 126)),
            (0.80, Rgb(232, 144, 120)),
            (1.0, Rgb(255, 206, 150)));
        DrawStars(dc, w, horizon * 0.55, 45, 801);
        DrawGlow(dc, w * 0.50, horizon, Math.Min(w, h) * 0.38, Rgb(255, 212, 148, 175));

        // Upper mountain silhouettes
        DrawRidge(dc, w, horizon, 0.68, 0.34, 811, 7, Rgb(86, 58, 98), Rgb(228, 158, 138));
        DrawRidge(dc, w, horizon, 0.84, 0.22, 812, 8, Rgb(46, 36, 68), Rgb(168, 114, 128));

        // Frozen pond surface (inverted muted sky reflection)
        dc.DrawRectangle(LinearBrush(0, horizon, 0, h, Rgb(236, 178, 146), Rgb(54, 48, 88)), null,
            new Rect(0, horizon, w, h - horizon));
        DrawGlow(dc, w * 0.50, horizon + (h - horizon) * 0.22, Math.Min(w, h) * 0.35, Rgb(255, 216, 168, 110));

        // Mirrored distant mountain reflection
        dc.PushTransform(new ScaleTransform(1, -0.78, 0, horizon));
        DrawRidge(dc, w, horizon, 0.68, 0.34, 811, 7, Rgb(78, 62, 102, 145), Rgb(192, 146, 152, 95));
        dc.Pop();

        // Crisp translucent ice sheen lines
        var icePen = FrozenPen(Rgb(245, 240, 255, 58), Math.Max(1.0, h * 0.0022));
        var rng = new Random(820);
        for (int i = 0; i < 24; i++)
        {
            double iy = horizon + (h - horizon) * (0.06 + 0.88 * rng.NextDouble());
            double ix = w * rng.NextDouble() * 0.82;
            double len = w * (0.08 + 0.20 * rng.NextDouble());
            dc.DrawLine(icePen, new Point(ix, iy), new Point(ix + len, iy));
        }

        // Frostsill shoreline banks hugging left & right edges
        var leftBank = new StreamGeometry();
        using (var ctx = leftBank.Open())
        {
            ctx.BeginFigure(new Point(0, horizon - h * 0.01), true, true);
            ctx.QuadraticBezierTo(new Point(w * 0.24, horizon + h * 0.04), new Point(w * 0.20, h), true, false);
            ctx.LineTo(new Point(0, h), true, false);
        }
        leftBank.Freeze();
        dc.DrawGeometry(LinearBrush(0, horizon, w * 0.22, h, Rgb(208, 186, 206), Rgb(44, 42, 74)), null, leftBank);

        var rightBank = new StreamGeometry();
        using (var ctx = rightBank.Open())
        {
            ctx.BeginFigure(new Point(w, horizon - h * 0.01), true, true);
            ctx.QuadraticBezierTo(new Point(w * 0.72, horizon + h * 0.05), new Point(w * 0.82, h), true, false);
            ctx.LineTo(new Point(w, h), true, false);
        }
        rightBank.Freeze();
        dc.DrawGeometry(LinearBrush(w, horizon, w * 0.78, h, Rgb(208, 186, 206), Rgb(44, 42, 74)), null, rightBank);

        DrawPine(dc, w * 0.09, horizon + h * 0.08, h * 0.26, Rgb(26, 26, 48), Rgb(192, 166, 184));
        DrawPine(dc, w * 0.16, horizon + h * 0.04, h * 0.18, Rgb(34, 30, 56), Rgb(206, 180, 192));
        DrawPine(dc, w * 0.91, horizon + h * 0.10, h * 0.28, Rgb(24, 24, 46), Rgb(188, 166, 184));
        DrawSnowDust(dc, w, h, 35, 825, 110);
    }

    // 6. Starlit Drifts: starry midnight meadow, rolling drifts, pines & cozy snowman.
    private static void DrawStarlitDrifts(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(7, 14, 34)),
            (0.45, Rgb(16, 30, 64)),
            (0.82, Rgb(34, 58, 102)),
            (1.0, Rgb(86, 118, 160)));
        DrawStars(dc, w, h * 0.62, 140, 901);
        DrawMoon(dc, w * 0.76, h * 0.24, Math.Min(w, h) * 0.080, Rgb(248, 250, 255), Rgb(150, 192, 255));

        DrawPineBelt(dc, w, h, 0.66, 0.09, 18, 911, Rgb(14, 28, 52), Rgb(178, 206, 236));

        var backDrift = CreateWaveHill(w, h, (0.0, 0.70), (0.32, 0.64), (0.68, 0.71), (1.0, 0.66));
        dc.DrawGeometry(LinearBrush(0, h * 0.64, 0, h, Rgb(174, 198, 228), Rgb(84, 112, 152)), null, backDrift);

        var frontDrift = CreateWaveHill(w, h, (0.0, 0.78), (0.40, 0.74), (0.72, 0.80), (1.0, 0.76));
        dc.DrawGeometry(LinearBrush(0, h * 0.74, 0, h, Rgb(224, 236, 250), Rgb(118, 148, 188)), null, frontDrift);

        // Snowman silhouette with scarf & top hat casting a moonlit shadow
        double sx = w * 0.42, sy = h * 0.78;
        double ss = Math.Min(w, h) * 0.22;
        dc.DrawEllipse(FrozenBrush(Rgb(48, 72, 110, 95)), null,
            new Point(sx - ss * 0.42, sy + ss * 0.02), ss * 0.62, ss * 0.09);

        var snowGrad = RadialBrush(sx + ss * 0.08, sy - ss * 0.24, ss * 0.34, Rgb(244, 249, 255), Rgb(168, 192, 222));
        dc.DrawEllipse(snowGrad, null, new Point(sx, sy - ss * 0.16), ss * 0.26, ss * 0.23);
        dc.DrawEllipse(snowGrad, null, new Point(sx, sy - ss * 0.46), ss * 0.19, ss * 0.17);
        dc.DrawEllipse(snowGrad, null, new Point(sx, sy - ss * 0.69), ss * 0.135, ss * 0.13);

        // Twig arms
        var twig = FrozenPen(Rgb(48, 36, 36), Math.Max(1.5, ss * 0.022));
        dc.DrawLine(twig, new Point(sx - ss * 0.16, sy - ss * 0.48), new Point(sx - ss * 0.42, sy - ss * 0.62));
        dc.DrawLine(twig, new Point(sx + ss * 0.16, sy - ss * 0.48), new Point(sx + ss * 0.40, sy - ss * 0.64));

        // Crimson scarf fluttering left
        var scarf = FrozenBrush(Rgb(194, 48, 56));
        dc.DrawRoundedRectangle(scarf, null, new Rect(sx - ss * 0.16, sy - ss * 0.60, ss * 0.32, ss * 0.075), ss * 0.03, ss * 0.03);
        var scarfTail = CreatePoly((sx - ss * 0.10, sy - ss * 0.56), (sx - ss * 0.24, sy - ss * 0.42),
            (sx - ss * 0.16, sy - ss * 0.39), (sx - ss * 0.04, sy - ss * 0.54));
        dc.DrawGeometry(scarf, null, scarfTail);

        // Classic top hat
        var hat = FrozenBrush(Rgb(24, 28, 42));
        dc.DrawRoundedRectangle(hat, null, new Rect(sx - ss * 0.19, sy - ss * 0.81, ss * 0.38, ss * 0.045), ss * 0.02, ss * 0.02);
        dc.DrawRoundedRectangle(hat, null, new Rect(sx - ss * 0.115, sy - ss * 0.99, ss * 0.23, ss * 0.20), ss * 0.02, ss * 0.02);
        dc.DrawRectangle(scarf, null, new Rect(sx - ss * 0.115, sy - ss * 0.84, ss * 0.23, ss * 0.038));

        DrawSnowDust(dc, w, h, 85, 922, 165);
    }

    // 7. Emerald Ribbons: emerald, teal & violet aurora ribbons above mountain pines.
    private static void DrawEmeraldRibbons(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(4, 12, 28)),
            (0.38, Rgb(8, 28, 48)),
            (0.72, Rgb(14, 48, 66)),
            (1.0, Rgb(22, 62, 78)));
        DrawStars(dc, w, h * 0.68, 165, 1001);

        // Multi-layered undulating aurora curtains
        DrawAuroraRibbon(dc, w, h,
            yBase: 0.34, amp: 0.09, curtainHeight: 0.28, phase: 0.3,
            bottomColor: Rgb(62, 245, 168, 185), midColor: Rgb(44, 206, 188, 130), topColor: Rgb(142, 76, 224, 0));
        DrawAuroraRibbon(dc, w, h,
            yBase: 0.40, amp: 0.07, curtainHeight: 0.22, phase: 2.1,
            bottomColor: Rgb(118, 255, 186, 150), midColor: Rgb(58, 188, 214, 105), topColor: Rgb(168, 92, 240, 0));
        DrawAuroraRibbon(dc, w, h,
            yBase: 0.24, amp: 0.06, curtainHeight: 0.20, phase: 4.0,
            bottomColor: Rgb(92, 222, 204, 95), midColor: Rgb(138, 86, 232, 70), topColor: Rgb(138, 86, 232, 0));

        // Ambient emerald wash in sky
        DrawGlow(dc, w * 0.48, h * 0.38, Math.Min(w, h) * 0.62, Rgb(56, 228, 168, 52));

        // Mountain pass silhouettes framing central valley
        DrawRidge(dc, w, h, 0.64, 0.16, 1011, 7, Rgb(14, 30, 46), Rgb(62, 168, 148));
        var leftPoly = new StreamGeometry();
        using (var ctx = leftPoly.Open())
        {
            ctx.BeginFigure(new Point(0, h * 0.55), true, true);
            ctx.QuadraticBezierTo(new Point(w * 0.26, h * 0.66), new Point(w * 0.52, h * 0.82), true, false);
            ctx.LineTo(new Point(0, h), true, false);
        }
        leftPoly.Freeze();
        dc.DrawGeometry(LinearBrush(0, h * 0.56, 0, h, Rgb(16, 42, 54), Rgb(8, 22, 32)), null, leftPoly);

        var rightPoly = new StreamGeometry();
        using (var ctx = rightPoly.Open())
        {
            ctx.BeginFigure(new Point(w, h * 0.52), true, true);
            ctx.QuadraticBezierTo(new Point(w * 0.72, h * 0.66), new Point(w * 0.44, h * 0.84), true, false);
            ctx.LineTo(new Point(w, h), true, false);
        }
        rightPoly.Freeze();
        dc.DrawGeometry(LinearBrush(w, h * 0.52, w, h, Rgb(16, 42, 54), Rgb(8, 22, 32)), null, rightPoly);

        // Snow floor reflecting soft emerald aurora glow
        var snowFloor = CreateWaveHill(w, h, (0.0, 0.84), (0.48, 0.80), (1.0, 0.86));
        dc.DrawGeometry(LinearBrush(0, h * 0.80, 0, h, Rgb(92, 168, 160), Rgb(22, 52, 62)), null, snowFloor);

        // Foreground frosted pine silhouettes
        DrawPineBelt(dc, w, h, 0.89, 0.14, 14, 1020, Rgb(8, 18, 28), Rgb(118, 206, 188));
    }

    // 8. Hearthlight: cozy snow-roofed cabin, golden windows & curling smoke under stars.
    private static void DrawHearthlight(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(10, 18, 38)),
            (0.50, Rgb(24, 38, 70)),
            (0.85, Rgb(50, 68, 108)),
            (1.0, Rgb(92, 110, 146)));
        DrawStars(dc, w, h * 0.60, 120, 1101);
        DrawMoon(dc, w * 0.24, h * 0.23, Math.Min(w, h) * 0.060, Rgb(244, 246, 255), Rgb(148, 184, 240));

        DrawPineBelt(dc, w, h, 0.68, 0.11, 16, 1111, Rgb(16, 28, 50), Rgb(182, 200, 228));

        var ground = CreateWaveHill(w, h, (0.0, 0.74), (0.44, 0.71), (0.78, 0.76), (1.0, 0.73));
        dc.DrawGeometry(LinearBrush(0, h * 0.71, 0, h, Rgb(192, 208, 232), Rgb(78, 98, 134)), null, ground);

        double cx = w * 0.56, cy = h * 0.67;
        double cw = Math.Min(w, h) * 0.30;
        double ch = cw * 0.56;

        // Warm golden spill on surrounding snow
        DrawGlow(dc, cx, cy + ch * 0.65, cw * 1.35, Rgb(255, 188, 92, 105));

        // Curling hearthlight wisps rising from chimney
        double chX = cx + cw * 0.26;
        double chY = cy - ch * 0.72;
        var smokeRng = new Random(1122);
        for (int i = 0; i < 8; i++)
        {
            double u = i / 7.0;
            double sx = chX - cw * (0.08 + u * 0.55) + Math.Sin(u * 6.0) * cw * 0.06;
            double sy = chY - ch * (0.14 + u * 1.35);
            double r = cw * (0.045 + u * 0.12);
            byte alpha = (byte)Math.Clamp((1.0 - u * 0.72) * 85, 12, 95);
            dc.DrawEllipse(FrozenBrush(Rgb(218, 228, 242, alpha)), null,
                new Point(sx + (smokeRng.NextDouble() - 0.5) * cw * 0.02, sy), r * 1.15, r * 0.85);
        }

        // Stone chimney
        dc.DrawRectangle(FrozenBrush(Rgb(58, 56, 70)), null,
            new Rect(chX - cw * 0.06, chY, cw * 0.12, ch * 0.56));

        // Timber cabin walls
        dc.DrawRoundedRectangle(FrozenBrush(Rgb(66, 44, 38)), null,
            new Rect(cx - cw * 0.50, cy, cw, ch), cw * 0.02, cw * 0.02);

        // Thick curved snow roof
        var roof = new StreamGeometry();
        using (var ctx = roof.Open())
        {
            ctx.BeginFigure(new Point(cx - cw * 0.62, cy + ch * 0.08), true, true);
            ctx.LineTo(new Point(cx, cy - ch * 0.78), true, false);
            ctx.LineTo(new Point(cx + cw * 0.62, cy + ch * 0.08), true, false);
        }
        roof.Freeze();
        dc.DrawGeometry(FrozenBrush(Rgb(46, 36, 42)), null, roof);

        var snowRoof = new StreamGeometry();
        using (var ctx = snowRoof.Open())
        {
            ctx.BeginFigure(new Point(cx - cw * 0.65, cy + ch * 0.04), true, true);
            ctx.QuadraticBezierTo(new Point(cx - cw * 0.25, cy - ch * 0.42), new Point(cx, cy - ch * 0.82), true, false);
            ctx.QuadraticBezierTo(new Point(cx + cw * 0.25, cy - ch * 0.42), new Point(cx + cw * 0.65, cy + ch * 0.04), true, false);
            ctx.QuadraticBezierTo(new Point(cx + cw * 0.40, cy + ch * 0.14), new Point(cx, cy - ch * 0.52), true, false);
            ctx.QuadraticBezierTo(new Point(cx - cw * 0.40, cy + ch * 0.14), new Point(cx - cw * 0.65, cy + ch * 0.04), true, false);
        }
        snowRoof.Freeze();
        dc.DrawGeometry(LinearBrush(cx, cy - ch * 0.82, cx, cy + ch * 0.14, Rgb(238, 245, 255), Rgb(172, 194, 224)), null, snowRoof);

        // Glowing golden paned windows & cozy door
        var winBrush = LinearBrush(cx, cy + ch * 0.24, cx, cy + ch * 0.68, Rgb(255, 232, 152), Rgb(246, 162, 66));
        double wy = cy + ch * 0.26, ww = cw * 0.21, wh = ch * 0.38;
        dc.DrawRoundedRectangle(winBrush, FrozenPen(Rgb(42, 28, 24), Math.Max(1.0, cw * 0.015)),
            new Rect(cx - cw * 0.36, wy, ww, wh), cw * 0.01, cw * 0.01);
        dc.DrawRoundedRectangle(winBrush, FrozenPen(Rgb(42, 28, 24), Math.Max(1.0, cw * 0.015)),
            new Rect(cx + cw * 0.15, wy, ww, wh), cw * 0.01, cw * 0.01);
        // Mullions
        var mulPen = FrozenPen(Rgb(54, 34, 28), Math.Max(1.0, cw * 0.010));
        foreach (double wx in new[] { cx - cw * 0.36, cx + cw * 0.15 })
        {
            dc.DrawLine(mulPen, new Point(wx + ww * 0.5, wy), new Point(wx + ww * 0.5, wy + wh));
            dc.DrawLine(mulPen, new Point(wx, wy + wh * 0.5), new Point(wx + ww, wy + wh * 0.5));
        }
        // Door
        dc.DrawRoundedRectangle(FrozenBrush(Rgb(96, 48, 36)), null,
            new Rect(cx - cw * 0.08, cy + ch * 0.38, cw * 0.16, ch * 0.62), cw * 0.02, cw * 0.02);

        DrawSnowDust(dc, w, h, 80, 1130, 160);
    }

    // 9. Powder Dawn: crisp dawn alpenglow over powder slopes with curved ski/sled tracks.
    private static void DrawPowderDawn(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(68, 92, 148)),
            (0.45, Rgb(172, 152, 186)),
            (0.76, Rgb(250, 192, 172)),
            (1.0, Rgb(255, 228, 206)));
        DrawGlow(dc, w * 0.72, h * 0.42, Math.Min(w, h) * 0.42, Rgb(255, 214, 184, 130));

        // Alpenglow high peaks
        DrawRidge(dc, w, h, 0.44, 0.20, 1201, 6, Rgb(172, 148, 182), Rgb(255, 206, 184));
        DrawRidge(dc, w, h, 0.56, 0.14, 1202, 7, Rgb(134, 136, 178), Rgb(252, 224, 210));

        // Sweeping fresh powder slope
        var slopeBack = CreateWaveHill(w, h, (0.0, 0.54), (0.36, 0.60), (0.72, 0.52), (1.0, 0.58));
        dc.DrawGeometry(LinearBrush(0, h * 0.52, w, h * 0.85, Rgb(252, 236, 232), Rgb(172, 196, 230)), null, slopeBack);

        var slopeFront = CreateWaveHill(w, h, (0.0, 0.68), (0.30, 0.62), (0.64, 0.74), (1.0, 0.66));
        dc.DrawGeometry(LinearBrush(0, h * 0.62, w * 0.5, h, Rgb(255, 246, 240), Rgb(156, 186, 224)), null, slopeFront);

        // Graceful S-curve powder tracks with cool shadow & warm highlight edges
        var shadowPen = FrozenPen(Rgb(126, 156, 204, 185), Math.Max(1.6, Math.Min(w, h) * 0.0085));
        var hiPen = FrozenPen(Rgb(255, 250, 244, 210), Math.Max(1.0, Math.Min(w, h) * 0.0040));
        foreach (double shift in new[] { -0.015, 0.015 })
        {
            double dx = w * shift;
            var trackShadow = new StreamGeometry();
            using (var ctx = trackShadow.Open())
            {
                ctx.BeginFigure(new Point(w * 0.34 + dx * 0.35, h * 0.62), false, false);
                ctx.BezierTo(new Point(w * 0.58 + dx * 0.6, h * 0.68),
                    new Point(w * 0.22 + dx * 1.1, h * 0.79),
                    new Point(w * 0.62 + dx * 1.7, h * 0.99), true, false);
            }
            trackShadow.Freeze();
            var trackHi = new StreamGeometry();
            using (var ctx = trackHi.Open())
            {
                ctx.BeginFigure(new Point(w * 0.34 + dx * 0.35 + shadowPen.Thickness * 0.65, h * 0.62), false, false);
                ctx.BezierTo(new Point(w * 0.58 + dx * 0.6 + shadowPen.Thickness * 0.65, h * 0.68),
                    new Point(w * 0.22 + dx * 1.1 + shadowPen.Thickness * 0.65, h * 0.79),
                    new Point(w * 0.62 + dx * 1.7 + shadowPen.Thickness * 0.65, h * 0.99), true, false);
            }
            trackHi.Freeze();
            dc.DrawGeometry(null, shadowPen, trackShadow);
            dc.DrawGeometry(null, hiPen, trackHi);
        }
    }

    // 10. Slate Storm: dramatic misty slate-blue storm sky with layered frosted evergreens.
    private static void DrawSlateStorm(DrawingContext dc, double w, double h)
    {
        DrawSky(dc, w, h,
            (0.0, Rgb(44, 62, 82)),
            (0.45, Rgb(78, 102, 126)),
            (0.80, Rgb(134, 158, 178)),
            (1.0, Rgb(186, 204, 218)));

        // Four misty depth layers of snow-laden pines separated by fog bands
        DrawPineBelt(dc, w, h, 0.56, 0.14, 18, 1301, Rgb(72, 94, 114, 165), Rgb(216, 228, 238, 165));
        dc.DrawRectangle(LinearBrush(0, h * 0.45, 0, h * 0.70, Rgb(164, 186, 204, 0), Rgb(164, 186, 204, 110)),
            null, new Rect(0, h * 0.45, w, h * 0.25));

        DrawPineBelt(dc, w, h, 0.72, 0.20, 15, 1302, Rgb(46, 68, 86, 215), Rgb(224, 236, 246, 215));
        dc.DrawRectangle(LinearBrush(0, h * 0.62, 0, h * 0.88, Rgb(178, 198, 214, 0), Rgb(178, 198, 214, 115)),
            null, new Rect(0, h * 0.62, w, h * 0.26));

        DrawPineBelt(dc, w, h, 0.90, 0.28, 11, 1303, Rgb(26, 44, 60), Rgb(232, 242, 250));

        // Soft drifting snow bank at bottom
        var bank = CreateWaveHill(w, h, (0.0, 0.88), (0.35, 0.84), (0.72, 0.90), (1.0, 0.87));
        dc.DrawGeometry(LinearBrush(0, h * 0.84, 0, h, Rgb(214, 228, 240), Rgb(154, 178, 198)), null, bank);

        // Wind-swept storm streaks
        var rng = new Random(1320);
        var streakPen = FrozenPen(Rgb(240, 248, 255, 72), Math.Max(0.8, h * 0.0018));
        for (int i = 0; i < 42; i++)
        {
            double sx = rng.NextDouble() * w;
            double sy = rng.NextDouble() * h;
            double len = w * (0.025 + rng.NextDouble() * 0.055);
            dc.DrawLine(streakPen, new Point(sx, sy), new Point(sx + len, sy + len * 0.22));
        }

        DrawSnowDust(dc, w, h, 145, 1330, 190);
    }

    // --- Reusable procedural primitives (all frozen for thread-safety & speed) ---

    private static void DrawAuroraRibbon(DrawingContext dc, double w, double h, double yBase, double amp,
        double curtainHeight, double phase, Color bottomColor, Color midColor, Color topColor)
    {
        const int steps = 28;
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            for (int i = 0; i <= steps; i++)
            {
                double u = (double)i / steps;
                double y = h * (yBase + Math.Sin(u * Math.Tau * 1.15 + phase) * amp + Math.Sin(u * Math.Tau * 2.3 + phase * 0.6) * amp * 0.28);
                var pt = new Point(u * w, y);
                if (i == 0) ctx.BeginFigure(pt, true, true);
                else ctx.LineTo(pt, true, false);
            }
            for (int i = steps; i >= 0; i--)
            {
                double u = (double)i / steps;
                double yBot = h * (yBase + Math.Sin(u * Math.Tau * 1.15 + phase) * amp + Math.Sin(u * Math.Tau * 2.3 + phase * 0.6) * amp * 0.28);
                double yTop = yBot - h * curtainHeight * (0.72 + 0.28 * Math.Sin(u * Math.PI));
                ctx.LineTo(new Point(u * w, yTop), true, false);
            }
        }
        geo.Freeze();

        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 1),
            EndPoint = new Point(0, 0),
            MappingMode = BrushMappingMode.RelativeToBoundingBox
        };
        brush.GradientStops.Add(new GradientStop(bottomColor, 0.0));
        brush.GradientStops.Add(new GradientStop(midColor, 0.38));
        brush.GradientStops.Add(new GradientStop(topColor, 1.0));
        brush.Freeze();
        dc.DrawGeometry(brush, null, geo);
    }

    private static void DrawSky(DrawingContext dc, double w, double h, params (double Stop, Color Color)[] stops)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, h),
            MappingMode = BrushMappingMode.Absolute
        };
        foreach (var (stop, color) in stops)
            brush.GradientStops.Add(new GradientStop(color, stop));
        brush.Freeze();
        dc.DrawRectangle(brush, null, new Rect(0, 0, w, h));
    }

    private static void DrawMoon(DrawingContext dc, double cx, double cy, double r, Color core, Color halo)
    {
        DrawGlow(dc, cx, cy, r * 3.8, Color.FromArgb(95, halo.R, halo.G, halo.B));
        DrawGlow(dc, cx, cy, r * 1.85, Color.FromArgb(145, core.R, core.G, core.B));
        var brush = RadialBrush(cx - r * 0.25, cy - r * 0.25, r * 1.1, core, Rgb(212, 224, 240));
        dc.DrawEllipse(brush, null, new Point(cx, cy), r, r);
    }

    private static void DrawGlow(DrawingContext dc, double cx, double cy, double r, Color color)
    {
        var brush = new RadialGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(cx, cy),
            GradientOrigin = new Point(cx, cy),
            RadiusX = r,
            RadiusY = r
        };
        brush.GradientStops.Add(new GradientStop(color, 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.0));
        brush.Freeze();
        dc.DrawEllipse(brush, null, new Point(cx, cy), r, r);
    }

    private static void DrawStars(DrawingContext dc, double w, double maxH, int count, int seed)
    {
        var rng = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            double x = rng.NextDouble() * w;
            double y = Math.Pow(rng.NextDouble(), 1.25) * maxH;
            double r = Math.Max(0.6, Math.Min(w, maxH) * (0.0014 + rng.NextDouble() * 0.0032));
            byte a = (byte)(95 + rng.Next(160));
            dc.DrawEllipse(FrozenBrush(Rgb(245, 248, 255, a)), null, new Point(x, y), r, r);
        }
    }

    private static void DrawSnowDust(DrawingContext dc, double w, double h, int count, int seed, byte maxAlpha)
    {
        var rng = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            double x = rng.NextDouble() * w;
            double y = rng.NextDouble() * h;
            double r = Math.Max(0.7, Math.Min(w, h) * (0.0015 + rng.NextDouble() * 0.0035));
            byte a = (byte)(35 + rng.Next(Math.Max(20, maxAlpha - 35)));
            dc.DrawEllipse(FrozenBrush(Rgb(248, 251, 255, a)), null, new Point(x, y), r, r);
        }
    }

    private static void DrawRidge(DrawingContext dc, double w, double h, double baseY, double variance,
        int seed, int peaks, Color shadowColor, Color rimColor)
    {
        var rng = new Random(seed);
        var geo = new StreamGeometry();
        var rim = new StreamGeometry();
        var points = new Point[peaks + 2];
        points[0] = new Point(0, h * (baseY + (rng.NextDouble() - 0.3) * variance * 0.5));
        for (int i = 1; i <= peaks; i++)
        {
            double x = w * i / (peaks + 1);
            double delta = (i % 2 == 1 ? -1.0 : 0.45) * variance * (0.45 + 0.55 * rng.NextDouble());
            points[i] = new Point(x, h * (baseY + delta));
        }
        points[^1] = new Point(w, h * (baseY + (rng.NextDouble() - 0.3) * variance * 0.5));

        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(points[0], true, true);
            for (int i = 1; i < points.Length; i++) ctx.LineTo(points[i], true, false);
            ctx.LineTo(new Point(w, h), true, false);
            ctx.LineTo(new Point(0, h), true, false);
        }
        geo.Freeze();

        using (var ctx = rim.Open())
        {
            ctx.BeginFigure(points[0], false, false);
            for (int i = 1; i < points.Length; i++) ctx.LineTo(points[i], true, false);
        }
        rim.Freeze();

        dc.DrawGeometry(LinearBrush(0, h * (baseY - variance), 0, h, rimColor, shadowColor), null, geo);
        dc.DrawGeometry(null, FrozenPen(Color.FromArgb(140, rimColor.R, rimColor.G, rimColor.B), Math.Max(0.8, h * 0.002)), rim);
    }

    private static void DrawPineBelt(DrawingContext dc, double w, double h, double baseY, double heightBase,
        int count, int seed, Color treeColor, Color snowColor)
    {
        var rng = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            double x = w * ((i + 0.15 + rng.NextDouble() * 0.70) / count);
            double treeH = h * (heightBase + rng.NextDouble() * heightBase * 0.95);
            double y = h * (baseY + (rng.NextDouble() - 0.5) * 0.05);
            DrawPine(dc, x, y, treeH, treeColor, snowColor);
        }
    }

    private static void DrawPine(DrawingContext dc, double cx, double baseY, double height, Color treeColor, Color snowColor)
    {
        var body = FrozenBrush(treeColor);
        var cap = FrozenBrush(snowColor);
        int tiers = 4;
        for (int t = 0; t < tiers; t++)
        {
            double frac = (double)t / tiers;
            double tierTop = baseY - height * (1.0 - frac * 0.62);
            double tierBottom = tierTop + height * (0.34 + frac * 0.10);
            double halfW = height * (0.14 + frac * 0.12);
            dc.DrawGeometry(body, null, CreateTriangle(cx, tierTop, cx - halfW, tierBottom, cx + halfW, tierBottom));
            // Snow cap accent on upper slopes of each tier
            double capBottom = tierTop + (tierBottom - tierTop) * 0.42;
            double capHalfW = halfW * 0.42;
            dc.DrawGeometry(cap, null, CreateTriangle(cx, tierTop, cx - capHalfW, capBottom, cx + capHalfW, capBottom));
        }
    }

    private static void DrawFoxSilhouette(DrawingContext dc, double x, double y, double s)
    {
        var fur = FrozenBrush(Rgb(20, 22, 34));
        var rim = FrozenPen(Rgb(230, 240, 255, 195), Math.Max(0.8, s * 0.025));

        // Seated fox body
        var body = new StreamGeometry();
        using (var ctx = body.Open())
        {
            ctx.BeginFigure(new Point(x - s * 0.22, y + s * 0.02), true, true);
            ctx.QuadraticBezierTo(new Point(x - s * 0.28, y - s * 0.36), new Point(x - s * 0.04, y - s * 0.62), true, false);
            ctx.LineTo(new Point(x + s * 0.10, y - s * 0.56), true, false);
            ctx.QuadraticBezierTo(new Point(x + s * 0.22, y - s * 0.28), new Point(x + s * 0.16, y + s * 0.02), true, false);
        }
        body.Freeze();
        dc.DrawGeometry(fur, rim, body);

        // Bushy curved tail
        var tail = new StreamGeometry();
        using (var ctx = tail.Open())
        {
            ctx.BeginFigure(new Point(x - s * 0.18, y - s * 0.04), true, true);
            ctx.BezierTo(new Point(x - s * 0.72, y + s * 0.02), new Point(x - s * 0.80, y - s * 0.42),
                new Point(x - s * 0.56, y - s * 0.44), true, false);
            ctx.BezierTo(new Point(x - s * 0.54, y - s * 0.18), new Point(x - s * 0.34, y - s * 0.16),
                new Point(x - s * 0.16, y - s * 0.12), true, false);
        }
        tail.Freeze();
        dc.DrawGeometry(fur, rim, tail);

        // Head, snout & pointed ears
        dc.DrawEllipse(fur, rim, new Point(x + s * 0.04, y - s * 0.68), s * 0.15, s * 0.125);
        dc.DrawGeometry(fur, null, CreateTriangle(x + s * 0.12, y - s * 0.73, x + s * 0.32, y - s * 0.65, x + s * 0.12, y - s * 0.61));
        dc.DrawGeometry(fur, rim, CreateTriangle(x - s * 0.08, y - s * 0.76, x - s * 0.03, y - s * 0.96, x + s * 0.04, y - s * 0.78));
        dc.DrawGeometry(fur, rim, CreateTriangle(x + s * 0.04, y - s * 0.77, x + s * 0.13, y - s * 0.95, x + s * 0.15, y - s * 0.75));
    }

    private static void DrawRobin(DrawingContext dc, double x, double y, double s)
    {
        // Tail feathers
        dc.DrawGeometry(FrozenBrush(Rgb(66, 56, 52)), null,
            CreatePoly((x - s * 0.28, y - s * 0.10), (x - s * 0.85, y - s * 0.42),
                (x - s * 0.76, y - s * 0.54), (x - s * 0.18, y - s * 0.22)));
        // Thin legs gripping branch
        var legPen = FrozenPen(Rgb(48, 38, 36), Math.Max(1.0, s * 0.045));
        dc.DrawLine(legPen, new Point(x - s * 0.08, y + s * 0.08), new Point(x - s * 0.10, y + s * 0.26));
        dc.DrawLine(legPen, new Point(x + s * 0.08, y + s * 0.08), new Point(x + s * 0.10, y + s * 0.26));
        // Plump body & warm russet breast
        dc.DrawEllipse(FrozenBrush(Rgb(84, 70, 62)), null, new Point(x, y - s * 0.10), s * 0.36, s * 0.28);
        dc.DrawEllipse(FrozenBrush(Rgb(220, 96, 52)), null, new Point(x + s * 0.16, y - s * 0.12), s * 0.23, s * 0.24);
        // Head & beak
        dc.DrawEllipse(FrozenBrush(Rgb(80, 66, 60)), null, new Point(x + s * 0.22, y - s * 0.36), s * 0.20, s * 0.19);
        dc.DrawEllipse(FrozenBrush(Rgb(226, 108, 60)), null, new Point(x + s * 0.28, y - s * 0.33), s * 0.13, s * 0.13);
        dc.DrawGeometry(FrozenBrush(Rgb(42, 34, 34)), null,
            CreateTriangle(x + s * 0.39, y - s * 0.40, x + s * 0.56, y - s * 0.35, x + s * 0.39, y - s * 0.30));
        // Bright eye
        double er = Math.Max(1.2, s * 0.042);
        dc.DrawEllipse(FrozenBrush(Rgb(16, 16, 20)), null, new Point(x + s * 0.30, y - s * 0.40), er, er);
        dc.DrawEllipse(FrozenBrush(Rgb(255, 255, 255)), null, new Point(x + s * 0.315, y - s * 0.415), er * 0.35, er * 0.35);
    }

    private static StreamGeometry CreateWaveHill(double w, double h, params (double X, double Y)[] knots)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(knots[0].X * w, knots[0].Y * h), true, true);
            for (int i = 0; i < knots.Length - 1; i++)
            {
                double x0 = knots[i].X * w, y0 = knots[i].Y * h;
                double x1 = knots[i + 1].X * w, y1 = knots[i + 1].Y * h;
                double midX = (x0 + x1) * 0.5;
                ctx.BezierTo(new Point(midX, y0), new Point(midX, y1), new Point(x1, y1), true, false);
            }
            ctx.LineTo(new Point(w, h), true, false);
            ctx.LineTo(new Point(0, h), true, false);
        }
        geo.Freeze();
        return geo;
    }

    private static StreamGeometry CreateWaveCurve(double w, double h, params (double X, double Y)[] knots)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(knots[0].X * w, knots[0].Y * h), false, false);
            for (int i = 0; i < knots.Length - 1; i++)
            {
                double x0 = knots[i].X * w, y0 = knots[i].Y * h;
                double x1 = knots[i + 1].X * w, y1 = knots[i + 1].Y * h;
                double midX = (x0 + x1) * 0.5;
                ctx.BezierTo(new Point(midX, y0), new Point(midX, y1), new Point(x1, y1), true, false);
            }
        }
        geo.Freeze();
        return geo;
    }

    private static StreamGeometry CreateTriangle(double x1, double y1, double x2, double y2, double x3, double y3)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(x1, y1), true, true);
            ctx.LineTo(new Point(x2, y2), true, false);
            ctx.LineTo(new Point(x3, y3), true, false);
        }
        geo.Freeze();
        return geo;
    }

    private static StreamGeometry CreatePoly(params (double X, double Y)[] pts)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(pts[0].X, pts[0].Y), true, true);
            for (int i = 1; i < pts.Length; i++) ctx.LineTo(new Point(pts[i].X, pts[i].Y), true, false);
        }
        geo.Freeze();
        return geo;
    }

    private static Color Rgb(byte r, byte g, byte b, byte a = 255) => Color.FromArgb(a, r, g, b);

    private static SolidColorBrush FrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double thickness)
    {
        var pen = new Pen(FrozenBrush(color), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static LinearGradientBrush LinearBrush(double x0, double y0, double x1, double y1, Color start, Color end)
    {
        var brush = new LinearGradientBrush(start, end, new Point(x0, y0), new Point(x1, y1))
        {
            MappingMode = BrushMappingMode.Absolute
        };
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush RadialBrush(double cx, double cy, double r, Color inner, Color outer)
    {
        var brush = new RadialGradientBrush(inner, outer)
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = new Point(cx, cy),
            GradientOrigin = new Point(cx, cy),
            RadiusX = r,
            RadiusY = r
        };
        brush.Freeze();
        return brush;
    }
}
