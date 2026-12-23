using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Frostsill.Windows.Wallpapers;

public sealed record ProceduralWallpaperSpec(string Id, string Title, string Subtitle);

/// <summary>
/// Generator for 10 original procedural winter wallpapers rendered offscreen
/// with frozen WPF brushes, gradients, and vector geometry.
/// </summary>
public static partial class ProceduralWallpapers
{
    public const int DefaultWidth = 1920;
    public const int DefaultHeight = 1080;

    public static IReadOnlyList<ProceduralWallpaperSpec> All { get; } =
    [
        new("frozen-falls", "Frozen Falls", "A waterfall stopped mid-drop between snowy cliffs"),
        new("glacier-hall", "Glacier Hall", "Morning light at the mouth of a blue ice cave"),
        new("winter-beacon", "Winter Beacon", "A lighthouse sweeping its beam over a cold sea"),
        new("midnight-avenue", "Midnight Avenue", "A snowy city street under warm lamps"),
        new("quiet-bamboo", "Quiet Bamboo", "Snow resting on bamboo in a misty grove"),
        new("iceberg-bay", "Iceberg Bay", "Blue icebergs drifting in still water"),
        new("night-train", "Night Train", "A lit train crossing a stone viaduct"),
        new("windmill-dusk", "Windmill Dusk", "Windmills beside a frozen canal at sunset"),
        new("turning-stars", "Turning Stars", "Star trails above a summit observatory"),
        new("frost-ferns", "Frost Ferns", "Frost growing across a window at night")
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
                case "frozen-falls": DrawFrozenFalls(dc, w, h); break;
                case "glacier-hall": DrawGlacierHall(dc, w, h); break;
                case "winter-beacon": DrawWinterBeacon(dc, w, h); break;
                case "midnight-avenue": DrawMidnightAvenue(dc, w, h); break;
                case "quiet-bamboo": DrawQuietBamboo(dc, w, h); break;
                case "iceberg-bay": DrawIcebergBay(dc, w, h); break;
                case "night-train": DrawNightTrain(dc, w, h); break;
                case "windmill-dusk": DrawWindmillDusk(dc, w, h); break;
                case "turning-stars": DrawTurningStars(dc, w, h); break;
                case "frost-ferns": DrawFrostFerns(dc, w, h); break;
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

    // --- Reusable procedural primitives (all frozen for thread-safety & speed) ---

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
            points[i] = new Point(x + (rng.NextDouble() - 0.5) * w * 0.35 / (peaks + 1), h * (baseY + delta));
        }
        points[^1] = new Point(w, h * (baseY + (rng.NextDouble() - 0.3) * variance * 0.5));
        var summits = points;
        // Break the straight slopes into rougher and rougher rock.
        for (int pass = 0; pass < 4; pass++)
        {
            var rough = new Point[points.Length * 2 - 1];
            for (int i = 0; i < points.Length - 1; i++)
            {
                Point a = points[i], b = points[i + 1];
                rough[i * 2] = a;
                rough[i * 2 + 1] = new Point((a.X + b.X) / 2 + (rng.NextDouble() - 0.5) * (b.X - a.X) * 0.3,
                    (a.Y + b.Y) / 2 + (rng.NextDouble() - 0.5) * (Math.Abs(b.Y - a.Y) * 0.34 + h * variance * 0.10 / (pass + 1)));
            }
            rough[^1] = points[^1];
            points = rough;
        }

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
        // One side of each summit falls into shade.
        dc.PushClip(geo);
        for (int i = 1; i < summits.Length - 1; i++)
        {
            if (summits[i].Y >= Math.Min(summits[i - 1].Y, summits[i + 1].Y)) continue;
            double drop = h * variance * 1.5, reach = summits[i + 1].X - summits[i].X;
            Point top = summits[i];
            dc.DrawGeometry(LinearBrush(0, top.Y, 0, top.Y + drop, Color.FromArgb(130, shadowColor.R, shadowColor.G, shadowColor.B), Color.FromArgb(0, shadowColor.R, shadowColor.G, shadowColor.B)), null,
                CreatePoly((top.X, top.Y - h * 0.01), (top.X + reach * 0.10, top.Y + drop * 0.22), (top.X - reach * 0.06, top.Y + drop * 0.42),
                    (top.X + reach * 0.14, top.Y + drop * 0.68), (top.X + reach * 0.04, top.Y + drop), (top.X + reach * 1.3, top.Y + drop), (top.X + reach * 1.1, top.Y - h * 0.01)));
        }
        dc.Pop();
        dc.DrawGeometry(null, FrozenPen(Color.FromArgb(140, rimColor.R, rimColor.G, rimColor.B), Math.Max(0.8, h * 0.002)), rim);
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
