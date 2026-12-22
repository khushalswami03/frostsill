using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Wallpapers;

internal static class WallpaperPlanChecks
{
    public static void Run()
    {
        WithTempDirectory(TestProceduralWallpapersSizeAwareFilenames);
        Console.WriteLine("PASS ProceduralWallpapers saves distinct size-specific JPEGs with exact dimensions and preserves legacy files");

        TestWallpaperLibraryProceduralSizeFor();
        Console.WriteLine("PASS WallpaperLibrary.ProceduralSizeFor returns native display pixel size and default fallback");

        TestWallpaperInUseMatchingLogic();
        Console.WriteLine("PASS WallpaperLibrary in-use matching handles single, all, mixed, external, and empty display paths");

        WithTempDirectory(TestInUseAcrossDifferentlySizedDisplays);
        Console.WriteLine("PASS WallpaperLibrary marks a generated scene in use across displays of different sizes");

        TestWallpaperPanelPreviewCache();
        Console.WriteLine("PASS WallpaperPanel caches frozen procedural previews across requests");

        TestWallpaperTileInUseBadgeAndAutomation();
        Console.WriteLine("PASS WallpaperTile toggles In use label and automation name accurately");
    }

    private static void TestProceduralWallpapersSizeAwareFilenames(string folder)
    {
        string legacyDir = ProceduralWallpapers.StorageDirectory(folder);
        Directory.CreateDirectory(legacyDir);
        string legacyPath = Path.Combine(legacyDir, "moonlit-crest.jpg");
        byte[] legacyBytes = [1, 2, 3, 4, 5];
        File.WriteAllBytes(legacyPath, legacyBytes);

        string path1080 = ProceduralWallpapers.FilePathFor(folder, "moonlit-crest", 1920, 1080);
        string path1200 = ProceduralWallpapers.FilePathFor(folder, "moonlit-crest", 1920, 1200);
        Assert(!string.Equals(path1080, path1200, StringComparison.OrdinalIgnoreCase),
            "Distinct sizes must produce distinct filenames.");
        Assert(Path.GetFileName(path1080).Equals("moonlit-crest-1920x1080.jpg", StringComparison.OrdinalIgnoreCase),
            $"Unexpected 1080p filename: {path1080}");
        Assert(Path.GetFileName(path1200).Equals("moonlit-crest-1920x1200.jpg", StringComparison.OrdinalIgnoreCase),
            $"Unexpected 1200p filename: {path1200}");

        string saved1080 = ProceduralWallpapers.EnsureSaved(folder, "moonlit-crest", 1920, 1080);
        string saved1200 = ProceduralWallpapers.EnsureSaved(folder, "moonlit-crest", 1920, 1200);
        Assert(string.Equals(saved1080, path1080, StringComparison.OrdinalIgnoreCase), "EnsureSaved mismatch for 1920x1080.");
        Assert(string.Equals(saved1200, path1200, StringComparison.OrdinalIgnoreCase), "EnsureSaved mismatch for 1920x1200.");
        Assert(File.Exists(saved1080) && File.Exists(saved1200), "Both sized JPEGs must exist.");

        var (w1, h1) = ReadJpegDimensions(saved1080);
        var (w2, h2) = ReadJpegDimensions(saved1200);
        Assert(w1 == 1920 && h1 == 1080, $"Expected 1920x1080 JPEG, got {w1}x{h1}.");
        Assert(w2 == 1920 && h2 == 1200, $"Expected 1920x1200 JPEG, got {w2}x{h2}.");

        // Re-requesting an existing size returns the same path without removing other sizes or legacy files.
        string cached1080 = ProceduralWallpapers.EnsureSaved(folder, "moonlit-crest", 1920, 1080);
        Assert(string.Equals(cached1080, saved1080, StringComparison.OrdinalIgnoreCase), "Cached EnsureSaved path changed.");
        Assert(File.Exists(saved1200), "Other size file must remain intact.");
        Assert(File.Exists(legacyPath) && File.ReadAllBytes(legacyPath).SequenceEqual(legacyBytes),
            "Legacy size-less wallpaper file must be preserved untouched.");
    }

    private static void TestWallpaperLibraryProceduralSizeFor()
    {
        var defaultSize = WallpaperLibrary.ProceduralSizeFor(null);
        Assert(defaultSize == (ProceduralWallpapers.DefaultWidth, ProceduralWallpapers.DefaultHeight),
            "Null screen must fall back to default procedural dimensions.");

        var laptop = new DesktopScreen("L1", "Laptop", 0, 0, 1920, 1200, 1.25f);
        Assert(WallpaperLibrary.ProceduralSizeFor(laptop) == (1920, 1200),
            "Laptop screen must map to 1920x1200.");

        var portrait = new DesktopScreen("P1", "Portrait", 1920, 0, 1080, 2560, 1f);
        Assert(WallpaperLibrary.ProceduralSizeFor(portrait) == (1080, 2560),
            "Portrait screen must preserve height above 2160.");

        var invalid = new DesktopScreen("Z1", "Invalid", 0, 0, 0, 0, 1f);
        Assert(WallpaperLibrary.ProceduralSizeFor(invalid) == (ProceduralWallpapers.DefaultWidth, ProceduralWallpapers.DefaultHeight),
            "Zero-sized screen must fall back to default dimensions.");
    }

    private static void TestWallpaperInUseMatchingLogic()
    {
        string target = @"C:\Frostsill\Wallpapers\Procedural\moonlit-crest-1920x1200.jpg";
        string other = @"C:\Frostsill\Wallpapers\Procedural\hearthlight-1920x1200.jpg";
        string external = @"C:\Users\me\Pictures\vacation.jpg";

        var list = new[]
        {
            new Wallpaper("Moonlit Crest", "moonlit-crest.jpg", BuiltIn: true, Procedural: true),
            new Wallpaper("Hearthlight", "hearthlight.jpg", BuiltIn: true, Procedural: true)
        };
        string Resolve(Wallpaper w) => w.ProceduralId == "moonlit-crest" ? target : other;

        // Single display matching (including case & slash differences).
        Assert(WallpaperLibrary.IsWallpaperInUse(target, [target]), "Single display exact match failed.");
        Assert(WallpaperLibrary.IsWallpaperInUse(target, [target.Replace('\\', '/').ToUpperInvariant()]),
            "Single display case/separator-insensitive match failed.");
        Assert(WallpaperLibrary.FindInUseFileName(list, Resolve, [target]) == "moonlit-crest.jpg",
            "FindInUseFileName should return moonlit-crest.jpg for single display match.");
        Assert(!WallpaperLibrary.IsWallpaperInUse(target, [other]), "Single display mismatch must be false.");

        // All displays matching exact same file.
        Assert(WallpaperLibrary.IsWallpaperInUse(target, [target, target]),
            "All displays using the exact same file must be true.");
        Assert(WallpaperLibrary.FindInUseFileName(list, Resolve, [target, target]) == "moonlit-crest.jpg",
            "FindInUseFileName should return moonlit-crest.jpg when all displays match.");

        // Mixed displays (different files or one null/failed query).
        Assert(!WallpaperLibrary.IsWallpaperInUse(target, [target, other]),
            "Mixed displays must not mark any tile as In use.");
        Assert(WallpaperLibrary.FindInUseFileName(list, Resolve, [target, other]) is null,
            "FindInUseFileName must return null for mixed displays.");
        Assert(!WallpaperLibrary.IsWallpaperInUse(target, [target, null]),
            "Null monitor wallpaper must prevent All displays match.");

        // External picture set outside Frostsill.
        Assert(!WallpaperLibrary.IsWallpaperInUse(target, [external]),
            "External picture on single display must not match.");
        Assert(WallpaperLibrary.FindInUseFileName(list, Resolve, [external, external]) is null,
            "External picture on all displays must yield no In use label.");

        // Unavailable / empty COM response.
        Assert(!WallpaperLibrary.IsWallpaperInUse(target, []), "Empty monitor list must be false.");
        Assert(!WallpaperLibrary.IsWallpaperInUse(target, [null]), "Single null monitor path must be false.");
        Assert(!WallpaperLibrary.IsWallpaperInUse(null, [target]), "Null expected path must be false.");
    }

    private static void TestInUseAcrossDifferentlySizedDisplays(string folder)
    {
        var library = new WallpaperLibrary(folder);
        var fox = library.List().First(item => item.ProceduralId == "moonlit-crest");
        var other = library.List().First(item => item.ProceduralId == "hearthlight");
        var laptop = new DesktopScreen("L1", "Laptop", 0, 0, 1920, 1200, 1.25f);
        var monitor = new DesktopScreen("M1", "Monitor", 1920, 0, 1920, 1080, 1f);
        string laptopPath = library.ResolvedPathFor(fox, laptop);
        string monitorPath = library.ResolvedPathFor(fox, monitor);

        Assert(library.IsInUse(fox, [(laptop, [laptopPath])]), "All displays must match on one 1920x1200 laptop.");
        Assert(library.IsInUse(fox, [(laptop, [laptopPath]), (monitor, [monitorPath])]),
            "All displays must match when each display has its own size.");
        Assert(!library.IsInUse(other, [(laptop, [laptopPath]), (monitor, [monitorPath])]), "Another scene must not match.");
        Assert(!library.IsInUse(fox, [(laptop, [laptopPath]), (monitor, [library.ResolvedPathFor(other, monitor)])]),
            "Displays with different scenes must not match.");
        Assert(!library.IsInUse(fox, [(laptop, [laptopPath]), (monitor, [])]), "An unreadable display must not match.");
        Assert(!library.IsInUse(fox, []), "No displays must not match.");
    }

    private static void TestWallpaperPanelPreviewCache()
    {
        WallpaperPanel.ClearPreviewCache();
        try
        {
            var wallpaper = new Wallpaper("Moonlit Crest", "moonlit-crest.jpg", BuiltIn: true, Procedural: true);
            int renders = 0;
            ImageSource? Render(Wallpaper w)
            {
                renders++;
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                    dc.DrawRectangle(Brushes.SteelBlue, null, new Rect(0, 0, 32, 20));
                var rtb = new RenderTargetBitmap(32, 20, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(visual);
                return rtb;
            }

            var first = WallpaperPanel.LoadOrCacheProceduralPreview(wallpaper, Render);
            var second = WallpaperPanel.LoadOrCacheProceduralPreview(wallpaper, Render);
            Assert(first is not null && second is not null, "Preview cache returned null.");
            Assert(first!.IsFrozen, "Cached preview must be frozen.");
            Assert(ReferenceEquals(first, second), "Second request must return cached instance.");
            Assert(renders == 1, $"Expected exactly 1 render, got {renders}.");
        }
        finally
        {
            WallpaperPanel.ClearPreviewCache();
        }
    }

    private static void TestWallpaperTileInUseBadgeAndAutomation()
    {
        var wallpaper = new Wallpaper("Moonlit Crest", "moonlit-crest.jpg", BuiltIn: true, Procedural: true);
        var tile = new WallpaperPanel.WallpaperTile(wallpaper, image: null, subtitle: "Moonlit ridge");
        Assert(!tile.HasImage, "Placeholder tile should not report HasImage.");
        Assert(!tile.IsInUse, "Tile should start not in use.");
        Assert(AutomationProperties.GetName(tile) == "Moonlit Crest", "Unexpected initial tile automation name.");

        tile.SetInUse(true);
        Assert(tile.IsInUse, "Tile should report IsInUse after SetInUse(true).");
        Assert(AutomationProperties.GetName(tile) == "Moonlit Crest, in use",
            "Automation name must announce in use state.");

        tile.SetInUse(false);
        Assert(!tile.IsInUse, "Tile should clear IsInUse after SetInUse(false).");
        Assert(AutomationProperties.GetName(tile) == "Moonlit Crest",
            "Automation name must revert when no longer in use.");
    }

    private static (int Width, int Height) ReadJpegDimensions(string path)
    {
        using var stream = File.OpenRead(path);
        var decoder = new JpegBitmapDecoder(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        return (frame.PixelWidth, frame.PixelHeight);
    }

    private static void WithTempDirectory(Action<string> action)
    {
        string folder = Directory.CreateTempSubdirectory("frostsill-wallpaper-plan-").FullName;
        try { action(folder); }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
