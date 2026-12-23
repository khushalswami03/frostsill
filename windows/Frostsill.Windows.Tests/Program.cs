using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;
using Frostsill.Windows.Wallpapers;

internal static partial class Program
{
    private static int passed;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--live")) return LiveChecks.Run();

        Run("DesktopHost excludes desktop shell classes from fullscreen detection", TestDesktopShellClasses);
        Run("DesktopHost targets 120 fps AC, 60 fps battery, and 15 fps reduced motion", TestTargetFrameIntervals);
        Run("DesktopHost frame pacer matches 120/60 fps cadence on 165 Hz and prevents wake bursts", TestFramePacerCadence);
        Run("DesktopHost treats taskbar as transient mask only when auto-hide is enabled", TestAutoHideTaskbarMaskPolicy);
        Run("Settled snow is solid and white", () =>
        {
            foreach (var name in new[] { "SnowFill", "LooseSnowFill" })
            {
                var brush = (System.Windows.Media.LinearGradientBrush)typeof(DesktopHost).GetField(name,
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
                Assert(brush.GradientStops.All(s => s.Color.A == 255 && Math.Min(s.Color.R, Math.Min(s.Color.G, s.Color.B)) >= 230),
                    $"{name} must not look grey or see-through.");
            }
        });
        Run("Maximized and top-snapped windows hold no snow, smaller windows do", () =>
        {
            Assert(DesktopHost.WindowKind(false, true, 0) == BodyKind.Cover, "A maximized window must not hold snow.");
            Assert(DesktopHost.WindowKind(false, false, 0) == BodyKind.Cover, "A window at the top edge must not hold snow.");
            Assert(DesktopHost.WindowKind(false, false, 120) == BodyKind.Window, "A smaller window must hold snow.");
            Assert(DesktopHost.WindowKind(true, true, 0) == BodyKind.Search, "Search keeps its own kind.");
        });
        Run("DecorationCatalog preserves collider bands across interior transparent columns", TestColliderBandsInteriorTransparency);
        Run("DecorationCatalog handles empty and invalid collider band inputs safely", TestColliderBandsInvalidInputs);
        Run("DecorationService.PropPhysics isolates cursors per display", TestPropPhysicsMultiMonitorCursorIsolation);
        Run("DecorationService.PropPhysics glides and decays smoothly after cursor exits display", TestPropPhysicsExitCoasting);
        Run("DecorationService.PropPhysics accumulates slow drags below 0.35 DIP at 120 fps", TestPropPhysicsSlowDragAccumulation);
        Run("DecorationService.PropPhysics stays frame-rate independent across 120/60/30 fps", TestPropPhysicsFrameRateParity);
        Run("DecorationService.PropPhysics combined slow drag (24 DIP/s) matches across 120/60/30 fps", TestPropPhysicsCombinedSlowDragParity);
        Run("DecorationService.RuntimeLine matches across 120/60/30 fps via fixed timestep", TestRuntimeLineFrameRateParity);
        Run("DecorationService.RuntimeLine SafePushDirection guards zero and cancelling offsets", TestRuntimeLineSafePushDirection);
        Run("AppTheme resolves dark mode across registry values and High Contrast", TestAppThemeResolveDarkMode);
        Run("AppTheme palettes freeze all brushes/pens and meet WCAG AA contrast", TestAppThemePalettesAndContrast);
        Run("AppTheme chooses CenterScreen when owner is null and CenterOwner otherwise", TestAppThemeStartupLocation);
        Run("DecorationCatalog creates balanced 5-prop + light presets with DIP-constant spacing", TestCatalogPresetsAndDipSpacing);
        Run("DecorationService.BuildWireGeometry emits frozen smooth quadratic Bezier curves", TestBuildWireGeometry);
        Run("DecorationService.RuntimeLine populates finite varied BulbSpecs and tracks ReducedMotion", TestRuntimeLineBulbSpecsAndReducedMotion);
        Run("ToyEngine spawns, steps, interacts, and AI-updates all 19 toy kinds", TestToyEngineAllKindsAndInteractions);
        Run("ToyStore round-trips placed toys safely in a temp file", TestToyStoreRoundTrip);
        Run("ToyRenderer freezes all static resources and draws icons for all 19 toys", TestToyRendererFrozenAndIcons);
        Run("SoundEngine synthesizes all 20 SFX and 3 loops within safe bounded PCM", TestSoundEngineSynthesis);
        Run("ProceduralWallpapers renders all 10 scenes as non-blank frozen bitmaps", TestProceduralWallpapersRender);
        Run("DesktopWallpaper backs up and restores previous wallpaper via injected delegates", TestDesktopWallpaperBackupAndRestore);
        Run("WeatherSettings, LaunchAtLogin formatting, and DesktopHost exclusion/power helpers work", TestSettingsAndDesktopHelpers);
        Run("TrayPopover, SettingsPanel, and WallpaperPanel lay out cleanly across Dark/Light/HighContrast", TestNewUiPanelsThemeSmoke);
        Run("SoundEngine ignores calls safely after Dispose without throwing", TestSoundEnginePostDisposeSafety);
        Run("ToyEngine.UpdateScreen isolates multi-monitor floors and cursors", TestToyEngineMultiMonitorIsolation);

        LocalChecks();
        ToyPlayChecks.Run();
        AnimalChecks.Run();
        SnowballChecks.Run();
        CorePerfFixChecks.Run();
        AudioShellFixChecks.Run();
        ScenePkgFixChecks.Run();
        WallpaperPlanChecks.Run();
        ToyDesktopPlanChecks.Run();
        SettingsPlanChecks.Run();
        LookPlanChecks.Run();
        Console.WriteLine("ALL WINDOWS TESTS PASSED");
        return 0;
    }

    private static void Run(string name, Action test)
    {
        test();
        passed++;
        Console.WriteLine($"PASS {name}");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void AssertClose(double actual, double expected, double tolerance, string message)
    {
        if (!double.IsFinite(actual) || Math.Abs(actual - expected) > tolerance)
            throw new InvalidOperationException($"{message} (expected {expected:F6}, got {actual:F6}, tol {tolerance:F6})");
    }

    private static void TestDesktopShellClasses()
    {
        Assert(DesktopHost.IsDesktopShellClass("Progman"), "Progman must be treated as desktop shell.");
        Assert(DesktopHost.IsDesktopShellClass("progman"), "Progman matching must be case-insensitive.");
        Assert(DesktopHost.IsDesktopShellClass("WorkerW"), "WorkerW must be treated as desktop shell.");
        Assert(DesktopHost.IsDesktopShellClass("workerw"), "WorkerW matching must be case-insensitive.");
        Assert(DesktopHost.IsDesktopShellClass("SHELLDLL_DefView"), "SHELLDLL_DefView must be treated as desktop shell.");
        Assert(DesktopHost.IsDesktopShellClass("shelldll_defview"), "SHELLDLL_DefView matching must be case-insensitive.");

        Assert(!DesktopHost.IsDesktopShellClass(null), "null class name must not match.");
        Assert(!DesktopHost.IsDesktopShellClass(""), "empty class name must not match.");
        Assert(!DesktopHost.IsDesktopShellClass("Chrome_WidgetWin_1"), "Browser window must not match.");
        Assert(!DesktopHost.IsDesktopShellClass("CabinetWClass"), "Explorer window must not match.");
        Assert(!DesktopHost.IsDesktopShellClass("Shell_TrayWnd"), "Taskbar must not match desktop shell class.");
    }

    private static void TestTargetFrameIntervals()
    {
        AssertClose(DesktopHost.TargetFrameIntervalSeconds(reducedMotion: false, powerConstrained: false),
            1.0 / 120.0, 1e-9, "AC interval must target 120 fps.");
        AssertClose(DesktopHost.TargetFrameIntervalSeconds(reducedMotion: false, powerConstrained: true),
            1.0 / 60.0, 1e-9, "Battery interval must target 60 fps.");
        AssertClose(DesktopHost.TargetFrameIntervalSeconds(reducedMotion: true, powerConstrained: false),
            1.0 / 15.0, 1e-9, "Reduced Motion on AC must target 15 fps.");
        AssertClose(DesktopHost.TargetFrameIntervalSeconds(reducedMotion: true, powerConstrained: true),
            1.0 / 15.0, 1e-9, "Reduced Motion on battery must target 15 fps.");
    }

    private static void TestFramePacerCadence()
    {
        const long freq = 10_000_000; // 100 ns ticks
        const int durationSeconds = 2;
        const int vsyncHz = 165;

        int acRenders = SimulateCadence(freq, vsyncHz, durationSeconds, DesktopHost.TargetFrameIntervalSeconds(false, false));
        double acFps = (double)acRenders / durationSeconds;
        Assert(acFps is >= 115 and <= 125, $"AC cadence on 165 Hz should average ~120 fps, got {acFps:F2} fps.");

        int batteryRenders = SimulateCadence(freq, vsyncHz, durationSeconds, DesktopHost.TargetFrameIntervalSeconds(false, true));
        double batteryFps = (double)batteryRenders / durationSeconds;
        Assert(batteryFps is >= 57 and <= 63, $"Battery cadence on 165 Hz should average ~60 fps, got {batteryFps:F2} fps.");

        // Wake burst prevention: sleeping for 5 seconds must advance next deadline ahead of now (no catch-up burst).
        double interval = DesktopHost.TargetFrameIntervalSeconds(false, false);
        long intervalTicks = (long)Math.Round(interval * freq);
        long initialDeadline = freq; // t = 1s
        long wakeTime = 6 * freq;    // t = 6s
        var decision = DesktopHost.EvaluateFramePace(wakeTime, initialDeadline, interval, freq);
        Assert(decision.ShouldRender, "First frame after long sleep should render.");
        Assert(decision.NextDeadlineTimestamp > wakeTime, "Deadline after wake must jump past now to prevent bursts.");
        AssertClose(decision.NextDeadlineTimestamp - wakeTime, intervalTicks, 2, "Deadline after wake should wait one target interval.");

        // Immediate next poll (e.g. 1 ms later) must skip.
        var next = DesktopHost.EvaluateFramePace(wakeTime + freq / 1000, decision.NextDeadlineTimestamp, interval, freq);
        Assert(!next.ShouldRender, "Frame immediately after wakeup must not burst.");
    }

    private static int SimulateCadence(long freq, int vsyncHz, int seconds, double targetInterval)
    {
        long deadline = 0;
        int renders = 0;
        int totalTicks = vsyncHz * seconds;
        for (int i = 0; i < totalTicks; i++)
        {
            long now = (long)Math.Round((double)i * freq / vsyncHz);
            var decision = DesktopHost.EvaluateFramePace(now, deadline, targetInterval, freq);
            deadline = decision.NextDeadlineTimestamp;
            if (decision.ShouldRender) renders++;
        }
        return renders;
    }

    private static void TestAutoHideTaskbarMaskPolicy()
    {
        Assert(DesktopHost.ShouldTreatTaskbarAsTransientMask(autoHideEnabled: true),
            "Auto-hide taskbar must be mask-only.");
        Assert(!DesktopHost.ShouldTreatTaskbarAsTransientMask(autoHideEnabled: false),
            "Fixed taskbar must remain a solid snow/prop support.");
    }

    private static void TestColliderBandsInteriorTransparency()
    {
        // 24x12 sprite: columns 0..7 opaque (rows 2..10), columns 8..15 transparent gap, columns 16..23 opaque (rows 3..9).
        const int width = 24;
        const int height = 12;
        var pixels = new byte[width * height * 4];
        for (int y = 2; y < 10; y++)
            for (int x = 0; x < 8; x++)
                SetOpaque(pixels, width, x, y);
        for (int y = 3; y < 9; y++)
            for (int x = 16; x < 24; x++)
                SetOpaque(pixels, width, x, y);

        var bands = DecorationCatalog.CalculateColliderBands(pixels, width, height);
        Assert(bands.Count >= 2, $"Expected separate solid spans across transparent gap, got {bands.Count}.");
        Assert(bands.Any(b => b.X == 0 && b.Width >= 4 && b.Y == 2 && b.Height == 8),
            "Left solid span was lost or malformed.");
        Assert(bands.Any(b => b.X >= 16 && b.Width >= 4 && b.Y == 3 && b.Height == 6),
            "Right solid span was lost or malformed.");

        // Single band (width 4) with transparent column inside: columns 0, 2, 3 opaque, column 1 transparent.
        var tops = new[] { 1, 10, 2, 2 };
        var bottoms = new[] { 9, 0, 8, 8 };
        var singleBand = DecorationCatalog.AggregateColliderBands(tops, bottoms, 4, 10);
        Assert(singleBand.Count == 2, $"Expected 2 spans within band split by empty interior column, got {singleBand.Count}.");
        Assert(singleBand.Any(b => b.X == 0 && b.Width == 1 && b.Y == 1 && b.Height == 8), "Column 0 span missing.");
        Assert(singleBand.Any(b => b.X == 2 && b.Width == 2 && b.Y == 2 && b.Height == 6), "Columns 2..3 span missing.");
    }

    private static void TestColliderBandsInvalidInputs()
    {
        Assert(DecorationCatalog.CalculateColliderBands(ReadOnlySpan<byte>.Empty, 0, 0).Count == 0, "Zero size must return empty.");
        Assert(DecorationCatalog.CalculateColliderBands(new byte[8], 4, 4).Count == 0, "Short buffer must return empty.");
        Assert(DecorationCatalog.AggregateColliderBands(ReadOnlySpan<int>.Empty, ReadOnlySpan<int>.Empty, 4, 4).Count == 0,
            "Short top/bottom spans must return empty.");
        Assert(DecorationCatalog.CalculateColliderBands(new byte[16 * 16 * 4], 16, 16).Count == 0,
            "Fully transparent sprite must return empty.");
    }

    private static void SetOpaque(byte[] pbgra, int width, int x, int y)
    {
        int i = (y * width + x) * 4;
        pbgra[i] = 255;
        pbgra[i + 1] = 255;
        pbgra[i + 2] = 255;
        pbgra[i + 3] = 255;
    }

    private static void TestPropPhysicsMultiMonitorCursorIsolation()
    {
        var cursors = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);

        Assert(!DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "DISPLAY1", new Vector2(100, 100), out _),
            "First cursor sample on DISPLAY1 should seed state.");
        Assert(!DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "DISPLAY2", null, out _),
            "Null cursor on DISPLAY2 must return false.");
        Assert(DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "DISPLAY1", new Vector2(110, 100), out var dx),
            "DISPLAY2 null sample must not wipe DISPLAY1 cursor state.");
        AssertClose(dx, 10f, 1e-4, "DISPLAY1 delta should match movement since its own previous sample.");

        Assert(!DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "DISPLAY1", null, out _),
            "Null cursor on DISPLAY1 should clear DISPLAY1.");
        Assert(!cursors.ContainsKey("DISPLAY1"), "DISPLAY1 entry should be removed when cursor leaves.");
    }

    private static void TestPropPhysicsExitCoasting()
    {
        float velocity = 200f;
        float distance = 0f;
        float dt = 1f / 60f;
        for (int i = 0; i < 60; i++)
        {
            var (movement, nextVelocity) = DecorationService.PropPhysics.StepVelocity(velocity, 0f, dt, 1f);
            distance += movement;
            velocity = nextVelocity;
        }
        Assert(distance > 20f && distance < 30f, $"Coasting prop should glide smoothly ~26.7 DIP (got {distance:F2}).");
        AssertClose(velocity, 0f, 1e-4, "Coasting prop should come to rest below StopSpeed.");
    }

    private static void TestPropPhysicsSlowDragAccumulation()
    {
        var cursors = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
        Assert(!DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "D1", new Vector2(10f, 50f), out _),
            "Initial sample seeds cursor.");

        float totalDelta = 0f;
        int triggered = 0;
        for (int frame = 1; frame <= 120; frame++)
        {
            var pointer = new Vector2(10f + frame * 0.2f, 50f); // < 0.35 DIP/frame at 120 fps
            if (DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "D1", pointer, out var dx))
            {
                totalDelta += dx;
                triggered++;
            }
        }
        Assert(triggered >= 40, $"Sub-threshold slow drag should accumulate and trigger repeatedly (triggered {triggered}).");
        AssertClose(totalDelta, 24f, 0.5, "Accumulated slow drag distance should match total cursor travel.");
    }

    private static void TestPropPhysicsFrameRateParity()
    {
        (float Distance, float EndVelocity) RunSweep(int fps)
        {
            float dt = 1f / fps;
            float velocity = 0f;
            float distance = 0f;
            float speed = 60f; // 60 DIP/s over 0.5s = 30 DIP total
            int frames = fps / 2;
            for (int i = 0; i < frames; i++)
            {
                var (move, nextV) = DecorationService.PropPhysics.StepVelocity(velocity, speed * dt, dt, 1f);
                distance += move;
                velocity = nextV;
            }
            return (distance, velocity);
        }

        var r120 = RunSweep(120);
        var r60 = RunSweep(60);
        var r30 = RunSweep(30);

        AssertClose(r120.EndVelocity, r60.EndVelocity, 10.0, "120 vs 60 fps prop velocity must match.");
        AssertClose(r60.EndVelocity, r30.EndVelocity, 15.0, "60 vs 30 fps prop velocity must match.");
        AssertClose(r120.Distance, r60.Distance, 3.0, "120 vs 60 fps prop distance must match.");
        AssertClose(r60.Distance, r30.Distance, 5.0, "60 vs 30 fps prop distance must match.");
    }

    private static void TestPropPhysicsCombinedSlowDragParity()
    {
        (float Distance, float EndVelocity) RunSlowDrag(int fps)
        {
            const float speed = 24f; // 24 DIP/s over 1.0s => 0.2 DIP/frame at 120 fps (< 0.35 DIP threshold)
            float dt = 1f / fps;
            var cursors = new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);
            DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "D1", new Vector2(100f, 50f), out _);
            float velocity = 0f;
            float distance = 0f;
            for (int frame = 1; frame <= fps; frame++)
            {
                var pointer = new Vector2(100f + speed * frame * dt, 50f);
                var dx = DecorationService.PropPhysics.ConsumeCursorDelta(cursors, "D1", pointer, out var delta)
                    ? delta
                    : 0f;
                var (move, nextV) = DecorationService.PropPhysics.StepVelocity(velocity, dx, dt, 1f);
                distance += move;
                velocity = nextV;
            }
            return (distance, velocity);
        }

        var r120 = RunSlowDrag(120);
        var r60 = RunSlowDrag(60);
        var r30 = RunSlowDrag(30);

        Assert(r120.Distance > 10f, $"120 fps slow drag must displace prop significantly (got {r120.Distance:F2} DIP).");
        AssertClose(r120.Distance, r60.Distance, 1.5, "120 vs 60 fps slow-drag displacement must match.");
        AssertClose(r60.Distance, r30.Distance, 1.5, "60 vs 30 fps slow-drag displacement must match.");
        AssertClose(r120.EndVelocity, r60.EndVelocity, 3.0, "120 vs 60 fps slow-drag end velocity must match.");
        AssertClose(r60.EndVelocity, r30.EndVelocity, 3.0, "60 vs 30 fps slow-drag end velocity must match.");
    }

    private static void TestRuntimeLineFrameRateParity()
    {
        var screen = new DesktopScreen("TEST", "Test", 0, 0, 1000, 600, 1f);
        var light = new HangingLight(
            Guid.NewGuid(),
            [new LightAnchor(0.2, 0.2), new LightAnchor(0.8, 0.2)],
            LightPalette.Classic,
            Slack: 0.22);

        List<Vector2> RunLine(int fps)
        {
            var line = new DecorationService.RuntimeLine(light, screen);
            float dt = 1f / fps;
            var wind = new Vector2(0.8f, 0f);
            for (int i = 0; i < fps; i++)
                line.Step(screen, [], wind, null, dt, reducedMotion: false);
            return line.Points.ToList();
        }

        var p120 = RunLine(120);
        var p60 = RunLine(60);
        var p30 = RunLine(30);

        Assert(p120.Count == p60.Count && p60.Count == p30.Count, "Point counts must match across frame rates.");
        for (int i = 0; i < p60.Count; i++)
        {
            Assert(float.IsFinite(p120[i].X) && float.IsFinite(p120[i].Y), $"120 fps point {i} must be finite.");
            AssertClose(p120[i].X, p60[i].X, 0.05, $"120 vs 60 fps X mismatch at point {i}");
            AssertClose(p120[i].Y, p60[i].Y, 0.05, $"120 vs 60 fps Y mismatch at point {i}");
            AssertClose(p30[i].X, p60[i].X, 0.05, $"30 vs 60 fps X mismatch at point {i}");
            AssertClose(p30[i].Y, p60[i].Y, 0.05, $"30 vs 60 fps Y mismatch at point {i}");
        }
    }

    private static void TestRuntimeLineSafePushDirection()
    {
        var exactZero = DecorationService.RuntimeLine.SafePushDirection(new Vector2(50, 50), new Vector2(50, 50));
        Assert(float.IsFinite(exactZero.X) && float.IsFinite(exactZero.Y), "Exact zero offset must not produce NaN.");
        AssertClose(exactZero.Length(), 1f, 1e-5, "Exact zero fallback must be unit length.");

        // Old buggy formula normalized (current - mouse + (0.001, 0)) which became (0, 0) for (-0.001, 0)!
        var cancelling = DecorationService.RuntimeLine.SafePushDirection(new Vector2(49.999f, 50), new Vector2(50, 50));
        Assert(float.IsFinite(cancelling.X) && float.IsFinite(cancelling.Y), "(-0.001, 0) offset must not produce NaN.");
        AssertClose(cancelling.Length(), 1f, 1e-5, "Cancelling offset fallback must be unit length.");

        var normal = DecorationService.RuntimeLine.SafePushDirection(new Vector2(10, 0), new Vector2(0, 0));
        AssertClose(normal.X, 1f, 1e-5, "Positive X direction should normalize to (1, 0).");
        AssertClose(normal.Y, 0f, 1e-5, "Positive X direction Y component should be 0.");
    }

    private static void TestAppThemeResolveDarkMode()
    {
        Assert(AppTheme.ResolveDarkMode(0, highContrast: false), "Registry value 0 must resolve to dark mode.");
        Assert(!AppTheme.ResolveDarkMode(1, highContrast: false), "Registry value 1 must resolve to light mode.");
        Assert(!AppTheme.ResolveDarkMode(null, highContrast: false), "Missing registry value must default to light mode.");
        Assert(!AppTheme.ResolveDarkMode(0, highContrast: true), "High Contrast must disable custom dark mode.");
        Assert(!AppTheme.ResolveDarkMode(1, highContrast: true), "High Contrast must override light/dark selection.");
    }

    private static void TestAppThemePalettesAndContrast()
    {
        var light = AppTheme.PaletteFor(dark: false, highContrast: false);
        var dark = AppTheme.PaletteFor(dark: true, highContrast: false);
        Assert(!light.IsDark && !light.IsHighContrast, "Light palette flags mismatch.");
        Assert(dark.IsDark && !dark.IsHighContrast, "Dark palette flags mismatch.");

        VerifyAllFreezablesFrozen(light, "LightPalette");
        VerifyAllFreezablesFrozen(dark, "DarkPalette");

        VerifyPaletteContrast(light, "Light");
        VerifyPaletteContrast(dark, "Dark");
    }

    private static void VerifyAllFreezablesFrozen(ThemePalette palette, string name)
    {
        foreach (var prop in typeof(ThemePalette).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetValue(palette) is Freezable freezable)
                Assert(freezable.IsFrozen, $"{name}.{prop.Name} must be frozen.");
        }
    }

    private static void VerifyPaletteContrast(ThemePalette p, string name)
    {
        CheckContrast(p.TextPrimary.Color, p.WindowBackground.Color, $"{name} TextPrimary/WindowBackground");
        CheckContrast(p.TextPrimary.Color, p.Card.Color, $"{name} TextPrimary/Card");
        CheckContrast(p.TextPrimary.Color, p.ControlBackground.Color, $"{name} TextPrimary/ControlBackground");
        CheckContrast(p.TextSecondary.Color, p.WindowBackground.Color, $"{name} TextSecondary/WindowBackground");
        CheckContrast(p.TextSecondary.Color, p.Card.Color, $"{name} TextSecondary/Card");
        CheckContrast(p.AccentForeground.Color, p.Accent.Color, $"{name} AccentForeground/Accent");
        CheckContrast(p.LinkText.Color, p.WindowBackground.Color, $"{name} LinkText/WindowBackground");
        CheckContrast(p.MenuText.Color, p.MenuBackground.Color, $"{name} MenuText/MenuBackground");
    }

    private static void CheckContrast(Color fg, Color bg, string label)
    {
        double ratio = AppTheme.ContrastRatio(fg, bg);
        Assert(ratio >= 4.5, $"{label} contrast {ratio:F2}:1 is below WCAG AA 4.5:1.");
    }

    private static void TestAppThemeStartupLocation()
    {
        Assert(AppTheme.StartupLocationFor(null) == WindowStartupLocation.CenterScreen,
            "Null owner must use CenterScreen.");
        var owner = new Window();
        Assert(AppTheme.StartupLocationFor(owner) == WindowStartupLocation.CenterOwner,
            "Non-null owner must use CenterOwner.");
    }

    private static void TestCatalogPresetsAndDipSpacing()
    {
        EnsureFrostsillAppLoaded();
        var catalog = new DecorationCatalog();
        var screen1x = new DesktopScreen("D1", "1x", 0, 0, 1920, 1080, 1f);
        var screen2x = new DesktopScreen("D2", "2x", 0, 0, 3840, 2160, 2f);
        var taskbar = new Body(10, new Vector2(0, 1032), new Vector2(1920, 48), BodyKind.Taskbar, 0);

        var none = catalog.CreatePreset(DecorationPreset.None, screen1x, [taskbar]);
        Assert(none.Props.Count == 0 && none.Lights.Count == 0, "None preset must be empty.");

        foreach (var preset in new[]
        {
            DecorationPreset.ChristmasTree,
            DecorationPreset.NewYork,
            DecorationPreset.AlpineVillage,
            DecorationPreset.WinterMarket
        })
        {
            var scene = catalog.CreatePreset(preset, screen1x, [taskbar]);
            Assert(scene.Props.Count == 5, $"{preset} must contain 5 props (got {scene.Props.Count}).");
            Assert(scene.Lights.Count == 1, $"{preset} must include 1 hanging light strand (got {scene.Lights.Count}).");
            Assert(scene.Lights[0].Id == DecorationCatalog.PresetLightId(preset),
                $"{preset} light ID must match PresetLightId.");
            Assert(scene.Lights[0].Anchors.Count >= 2, $"{preset} light strand needs at least 2 anchors.");
        }

        // Verify inter-prop spacing stays ~16 DIP constant across 1x and 2x DPI scales.
        AssertPresetGapNear(catalog, DecorationPreset.ChristmasTree, screen1x, [taskbar], 16.0);
        AssertPresetGapNear(catalog, DecorationPreset.ChristmasTree, screen2x, [taskbar], 16.0);
    }

    private static void AssertPresetGapNear(DecorationCatalog catalog, DecorationPreset preset,
        DesktopScreen screen, IReadOnlyList<Body> bodies, double expectedGap)
    {
        var scene = catalog.CreatePreset(preset, screen, bodies);
        var frames = scene.Props
            .Select(p => DecorationPlacement.Frame(p, catalog.Find(p.AssetId)!, screen, bodies))
            .OrderBy(f => f.Left)
            .ToList();
        for (int i = 1; i < frames.Count; i++)
        {
            double gap = frames[i].Left - (frames[i - 1].Left + frames[i - 1].Width);
            Assert(gap is >= 13.0 and <= 19.0,
                $"{preset} at {screen.Scale}x gap {i - 1}->{i} should be ~{expectedGap} DIP, got {gap:F2} DIP.");
        }
    }

    private static void TestBuildWireGeometry()
    {
        var two = DecorationService.BuildWireGeometry([new Vector2(0, 0), new Vector2(100, 10)]);
        Assert(two.IsFrozen, "2-point wire geometry must be frozen.");
        Assert(!two.Bounds.IsEmpty, "2-point wire bounds must not be empty.");

        var curve = DecorationService.BuildWireGeometry([new Vector2(0, 0), new Vector2(50, 40), new Vector2(100, 0)]);
        Assert(curve.IsFrozen, "Multi-point wire geometry must be frozen.");
        // Unfilled StreamGeometry flattens to empty in WPF; inspect exact curve bounds and widened stroke geometry.
        var stroked = curve.GetWidenedPathGeometry(new Pen(Brushes.Black, 1.0));
        var segments = stroked.Figures.Sum(f => f.Segments.Count);
        var bounds = curve.Bounds;
        Assert(segments > 0 && bounds.Height > 15 && bounds.Height < 35,
            $"Quadratic Bezier spline should sag smoothly between endpoints (segments={segments}, height={bounds.Height:F2}).");
        AssertClose(bounds.Height, 80.0 / 3.0, 0.25, "Midpoint quadratic Bezier peak should equal 26.67.");
    }

    private static void TestRuntimeLineBulbSpecsAndReducedMotion()
    {
        var screen = new DesktopScreen("TEST", "Test", 0, 0, 1280, 800, 1f);
        var light = new HangingLight(
            Guid.NewGuid(),
            [new LightAnchor(0.1, 0.1), new LightAnchor(0.9, 0.1)],
            LightPalette.Classic,
            Slack: 0.18);
        var line = new DecorationService.RuntimeLine(light, screen);

        Assert(line.BulbSpecs.Count > 5, $"Expected populated BulbSpecs, got {line.BulbSpecs.Count}.");
        Assert(line.BulbSpecs.Count == line.Bulbs.Count, "BulbSpecs count must match Bulbs count.");
        foreach (var bulb in line.BulbSpecs)
        {
            Assert(float.IsFinite(bulb.Position.X) && float.IsFinite(bulb.Position.Y), "Bulb position must be finite.");
            Assert(bulb.Width is >= 3.0f and <= 6.0f && bulb.Height is >= 4.0f and <= 8.5f,
                $"Bulb dimensions out of expected range ({bulb.Width:F2}x{bulb.Height:F2}).");
            Assert(float.IsFinite(bulb.Phase), "Bulb phase must be finite.");
        }
        Assert(line.BulbSpecs.Select(b => b.Width).Distinct().Count() > 1, "Bulb widths should vary organically.");

        line.Step(screen, [], Vector2.Zero, null, 1f / 60f, reducedMotion: true);
        Assert(line.ReducedMotion, "RuntimeLine.ReducedMotion must reflect true when passed true.");
        line.Step(screen, [], Vector2.Zero, null, 1f / 60f, reducedMotion: false);
        Assert(!line.ReducedMotion, "RuntimeLine.ReducedMotion must reflect false when passed false.");
    }

    private static void TestToyEngineAllKindsAndInteractions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var store = new ToyStore(Path.Combine(tempDir, "toys.json"));
            var engine = new ToyEngine(store);
            engine.SetSeed(12345u);
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var taskbar = new Body(1, new Vector2(0, 752), new Vector2(1280, 48), BodyKind.Taskbar, 0);
            IReadOnlyList<Body> bodies = [taskbar];
            IReadOnlyList<DesktopScreen> screens = [screen];

            Assert(ToyEngine.Catalog.Count == 19, $"Expected 19 toy catalog entries, got {ToyEngine.Catalog.Count}.");
            var ids = new Dictionary<ToyKind, Guid>();
            int idx = 0;
            foreach (var kind in Enum.GetValues<ToyKind>())
            {
                double nx = 0.08 + (idx++ / 19.0) * 0.84;
                var id = engine.Spawn(kind, screen, nx);
                Assert(id != Guid.Empty, $"Spawning {kind} must return valid ID.");
                ids[kind] = id;
            }
            Assert(engine.Count == 19, $"Expected 19 active toys, got {engine.Count}.");
            Assert(engine.HasLitStove, "A lit stove must report HasLitStove == true.");

            var cues = new List<ToyAudioCue>();
            engine.DrainAudioCues(cues);
            Assert(cues.Contains(ToyAudioCue.FireStart), "Stove spawn should emit FireStart cue.");

            // The walrus and puffin share one coat setting.
            var snap = new List<RuntimeToy>(16);
            engine.Update(screens, bodies, null, 1f / 60f, reducedMotion: false, WalrusCoatStyle.Cinnamon);
            engine.SnapshotScreen(screen, snap);
            var walrusRt = snap.First(t => t.Kind == ToyKind.Walrus);
            var puffinRt = snap.First(t => t.Kind == ToyKind.Puffin);
            Assert(walrusRt.WalrusCoat == WalrusCoatStyle.Cinnamon && puffinRt.WalrusCoat == WalrusCoatStyle.Cinnamon,
                "Walrus coat must propagate to runtime toys.");

            // Run simulation for ~10s at 60 fps and watch the seal, hedgehog footprints and balloon.
            var sealBefore = snap.First(t => t.Kind == ToyKind.Seal);
            var balloonBeforeX = snap.First(t => t.Kind == ToyKind.Balloon).X;
            bool sawSeal = false;
            bool sawFootprints = false;
            for (int f = 0; f < 600; f++)
            {
                engine.Update(screens, bodies, null, 1f / 60f, reducedMotion: false, WalrusCoatStyle.Slate);
                if (f % 15 == 0)
                {
                    engine.SnapshotScreen(screen, snap);
                    var seal = snap.First(t => t.Kind == ToyKind.Seal);
                    if (seal.SealState != SealState.Hidden) sawSeal = true;
                    var hedgehog = snap.First(t => t.Kind == ToyKind.Hedgehog);
                    if (hedgehog.TinyPrintCount > 0) sawFootprints = true;
                }
            }
            engine.SnapshotScreen(screen, snap);
            var balloonAfterX = snap.First(t => t.Kind == ToyKind.Balloon).X;
            Assert(sawSeal, "The seal must surface on its own.");
            Assert(sawFootprints, "A walking hedgehog must leave footprints.");
            Assert(MathF.Abs(balloonAfterX - balloonBeforeX) > 5f, $"The balloon must drift (moved {balloonAfterX - balloonBeforeX:F2}).");

            // Anything that walks can stand in front of the other toys and take the click.
            foreach (var kind in new[] { ToyKind.Dog, ToyKind.Cat, ToyKind.Penguin, ToyKind.Duck, ToyKind.Sheep, ToyKind.Hedgehog })
                engine.Remove(ids[kind]);

            // Test hit-test, click interactions (chimes, aurora jar, snow owl styles), and drag.
            var chimesRt = snap.First(t => t.Kind == ToyKind.Chimes);
            var chimesPt = new Vector2(chimesRt.X, chimesRt.BaseY - chimesRt.ScaledHeight * 0.5f);
            Assert(engine.HitTest(screen, chimesPt) == chimesRt.Id, "HitTest must detect the chimes.");
            cues.Clear();
            Assert(engine.Click(screen, chimesPt), "Clicking the chimes must succeed.");
            engine.DrainAudioCues(cues);
            Assert(cues.Any(c => c is ToyAudioCue.Ding or ToyAudioCue.Chime), "Clicking the chimes must ring them.");

            var jarRt = snap.First(t => t.Kind == ToyKind.AuroraJar);
            var jarPt = new Vector2(jarRt.X, jarRt.BaseY - jarRt.ScaledHeight * 0.5f);
            bool wasLit = jarRt.IsLit;
            cues.Clear();
            Assert(engine.Click(screen, jarPt), "Clicking the aurora jar must succeed.");
            engine.DrainAudioCues(cues);
            engine.SnapshotScreen(screen, snap);
            Assert(snap.First(t => t.Id == jarRt.Id).IsLit != wasLit, "Clicking the aurora jar must toggle IsLit.");
            Assert(cues.Contains(ToyAudioCue.Tink), "Clicking the aurora jar must emit Tink cue.");

            var owlRt = snap.First(t => t.Kind == ToyKind.SnowOwl);
            int prevVariant = owlRt.StyleVariant;
            Assert(engine.Click(screen, new Vector2(owlRt.X, owlRt.BaseY - owlRt.ScaledHeight * 0.5f)), "Clicking the snow owl must succeed.");
            engine.SnapshotScreen(screen, snap);
            Assert(snap.First(t => t.Id == owlRt.Id).StyleVariant != prevVariant,
                "Clicking the snow owl must change its style.");

            var stoneRt = snap.First(t => t.Kind == ToyKind.CurlingStone);
            var stonePt = new Vector2(stoneRt.X, stoneRt.BaseY - stoneRt.ScaledHeight * 0.5f);
            Assert(engine.BeginDrag(screen, stonePt, out var draggedId) && draggedId == stoneRt.Id, "BeginDrag must capture the stone.");
            Assert(engine.DragTo(draggedId, screen, new Vector2(stonePt.X + 80f, stonePt.Y)), "DragTo must move the stone.");
            Assert(engine.EndDrag(draggedId), "EndDrag must release the stone cleanly.");

            // Test PutAllAway stops the stove cleanly.
            engine.PutAllAway();
            Assert(engine.Count == 0, "PutAllAway must remove all toys.");
            Assert(!engine.HasLitStove, "HasLitStove must be false after PutAllAway.");
        }
        finally { TryDeleteDirectory(tempDir); }
    }

    private static void TestToyStoreRoundTrip()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-toystore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var path = Path.Combine(tempDir, "toys.json");
            var store = new ToyStore(path);
            var items = new List<PlacedToy>
            {
                new() { Id = Guid.NewGuid(), Kind = ToyKind.Stove, ScreenId = "D1", NormalizedX = 0.25, NormalizedY = 1.0, IsLit = true, Scale = 1.1f },
                new() { Id = Guid.NewGuid(), Kind = ToyKind.SnowOwl, ScreenId = "D1", NormalizedX = 0.72, NormalizedY = 1.0, StyleVariant = 5, Scale = 0.9f }
            };
            Assert(store.Save(items), "ToyStore.Save must succeed in temp directory.");
            var loaded = store.Load();
            Assert(loaded.Count == 2, $"Expected 2 round-tripped toys, got {loaded.Count}.");
            Assert(loaded[0].Kind == ToyKind.Stove && loaded[1].Kind == ToyKind.SnowOwl && loaded[1].StyleVariant == 5,
                "ToyStore round-trip must preserve Kind and StyleVariant.");

            // Corrupt JSON must degrade cleanly to empty list.
            File.WriteAllText(path, "{ broken json");
            Assert(store.Load().Count == 0, "Corrupt toys.json must return empty list.");
        }
        finally { TryDeleteDirectory(tempDir); }
    }

    private static void TestToyRendererFrozenAndIcons()
    {
        Assert(ToyRenderer.FrozenResourceCount > 0, "ToyRenderer must pre-freeze static vector resources.");
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            int x = 0;
            foreach (var kind in Enum.GetValues<ToyKind>())
            {
                ToyRenderer.DrawToyIcon(dc, kind, new Rect(x, 0, 32, 32), WalrusCoatStyle.Slate);
                ToyRenderer.DrawToyIcon(dc, kind, new Rect(x, 36, 32, 32), WalrusCoatStyle.Cinnamon);
                x += 34;
            }
        }
        var rtb = new RenderTargetBitmap(12 * 34, 72, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        var pixels = new byte[rtb.PixelWidth * rtb.PixelHeight * 4];
        rtb.CopyPixels(pixels, rtb.PixelWidth * 4, 0);
        int nonTransparent = 0;
        for (int i = 3; i < pixels.Length; i += 4)
            if (pixels[i] > 0) nonTransparent++;
        Assert(nonTransparent > 1000, $"DrawToyIcon must render visible artwork for all 19 toys (opaque px={nonTransparent}).");
    }

    private static void TestSoundEngineSynthesis()
    {
        foreach (var effect in Enum.GetValues<SoundEffect>())
        {
            var pcm = SoundEngine.SynthesizeEffect(effect, SoundEngine.DefaultSampleRate);
            VerifyPcmWaveform(pcm, $"SoundEffect.{effect}");
        }
        foreach (var loop in Enum.GetValues<AmbientSoundLoop>())
        {
            var pcm = SoundEngine.SynthesizeLoop(loop, SoundEngine.DefaultSampleRate);
            VerifyPcmWaveform(pcm, $"AmbientSoundLoop.{loop}");
        }
    }

    private static void VerifyPcmWaveform(short[] pcm, string name)
    {
        Assert(pcm.Length >= 1000, $"{name} waveform too short ({pcm.Length} samples).");
        int maxAbs = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            short s = pcm[i];
            Assert(s is >= -28000 and <= 28000, $"{name} sample {i} exceeded safe clamp [-28000, 28000] ({s}).");
            int abs = s == short.MinValue ? 32768 : Math.Abs((int)s);
            if (abs > maxAbs) maxAbs = abs;
        }
        Assert(maxAbs >= 500, $"{name} waveform appears silent (peak={maxAbs}).");
    }

    private static void TestProceduralWallpapersRender()
    {
        Assert(ProceduralWallpapers.All.Count == 10, $"Expected 10 procedural wallpapers, got {ProceduralWallpapers.All.Count}.");
        foreach (var spec in ProceduralWallpapers.All)
        {
            var bmp = ProceduralWallpapers.RenderBitmap(spec.Id, 160, 100);
            Assert(bmp.IsFrozen, $"Procedural wallpaper '{spec.Id}' must be frozen.");
            Assert(bmp.PixelWidth == 160 && bmp.PixelHeight == 100, $"Unexpected size for '{spec.Id}'.");
            var px = new byte[160 * 100 * 4];
            bmp.CopyPixels(px, 160 * 4, 0);
            int minLum = 255, maxLum = 0;
            for (int i = 0; i < px.Length; i += 16)
            {
                int lum = (px[i] + px[i + 1] + px[i + 2]) / 3;
                if (lum < minLum) minLum = lum;
                if (lum > maxLum) maxLum = lum;
            }
            Assert(maxLum - minLum >= 12, $"Procedural wallpaper '{spec.Id}' appears flat/blank (lum range {minLum}..{maxLum}).");
        }
    }

    private static void TestDesktopWallpaperBackupAndRestore()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-wp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var backupPath = Path.Combine(tempDir, "previous-wallpaper.json");
            var original = @"C:\Wallpapers\original.jpg";
            var json = DesktopWallpaper.SerializeBackup(new WallpaperBackup
            {
                Monitors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["MON1"] = original }
            });
            var roundTrip = DesktopWallpaper.DeserializeBackup(json);
            Assert(roundTrip is not null && roundTrip.Monitors["MON1"] == original,
                "Backup serialize/deserialize must preserve monitor path.");

            // First SaveBackupIfNeeded records original; second call must NOT overwrite original with a Frostsill path.
            Assert(DesktopWallpaper.SaveBackupIfNeeded("MON1", _ => original, backupPath), "First backup should save.");
            Assert(!DesktopWallpaper.SaveBackupIfNeeded("MON1", _ => @"C:\Frostsill\frozen-falls.jpg", backupPath),
                "Second backup must not overwrite original pre-Frostsill wallpaper.");

            string? restoredMonitor = null;
            string? restoredPath = null;
            Assert(DesktopWallpaper.RestorePrevious("MON1", (m, p) => { restoredMonitor = m; restoredPath = p; },
                backupPath, _ => true), "RestorePrevious should succeed.");
            Assert(restoredMonitor == "MON1" && restoredPath == original,
                $"RestorePrevious sent wrong path ({restoredMonitor} -> {restoredPath}).");
        }
        finally { TryDeleteDirectory(tempDir); }
    }

    private static void TestSettingsAndDesktopHelpers()
    {
        var settings = new WeatherSettings
        {
            Effect = "invalid",
            Preset = "ultra",
            WalrusCoat = "neon",
            SoundVolume = double.NaN,
            WindX = 10f,
            WindY = 0f,
            SnowlessApps = Enumerable.Range(0, 150).Select(i => i == 0 ? "  Code.EXE " : i == 1 ? "code" : $"app{i}").ToList()
        };
        settings.Normalize();
        Assert(settings.Effect == "Snow", "Invalid Effect must normalize to Snow.");
        Assert(settings.Preset == "Steady", "Invalid Preset must normalize to Steady.");
        Assert(settings.WalrusCoat == "Slate", "Invalid WalrusCoat must normalize to Slate.");
        AssertClose(settings.SoundVolume, 0.45, 1e-6, "NaN SoundVolume must normalize to 0.45.");
        AssertClose(settings.Wind.Length(), 1f, 1e-4, "Oversized wind must normalize to unit length.");
        Assert(settings.SnowlessApps.Count == WeatherSettings.MaxSnowlessApps,
            $"SnowlessApps must cap at {WeatherSettings.MaxSnowlessApps} (got {settings.SnowlessApps.Count}).");
        Assert(settings.SnowlessApps[0] == "code" && settings.SnowlessApps.Distinct(StringComparer.OrdinalIgnoreCase).Count() == settings.SnowlessApps.Count,
            "SnowlessApps must lowercase, strip .exe, and deduplicate.");

        var cmd = LaunchAtLogin.FormatCommandLine(@"C:\Program Files\Frostsill\Frostsill.exe");
        Assert(cmd == "\"C:\\Program Files\\Frostsill\\Frostsill.exe\"", $"Unexpected LaunchAtLogin command line: {cmd}");

        var excluded = new[] { "obs64", "discord" };
        Assert(DesktopHost.IsProcessExcluded("OBS64.EXE", excluded), "IsProcessExcluded must match case-insensitively and strip .exe.");
        Assert(DesktopHost.IsProcessExcluded("discord", excluded), "IsProcessExcluded must match exact name.");
        Assert(!DesktopHost.IsProcessExcluded("notepad", excluded), "Unlisted process must not be excluded.");
        Assert(!DesktopHost.IsProcessExcluded(null, excluded), "Null process name must not be excluded.");

        AssertClose(DesktopHost.TargetFrameIntervalSeconds(false, true, savePowerOnBattery: true), 1.0 / 60.0, 1e-9,
            "Battery with power saving enabled must target 60 fps.");
        AssertClose(DesktopHost.TargetFrameIntervalSeconds(false, true, savePowerOnBattery: false), 1.0 / 120.0, 1e-9,
            "Battery with power saving disabled must target 120 fps.");
        AssertClose(DesktopHost.TargetFrameIntervalSeconds(true, true, savePowerOnBattery: false), 1.0 / 15.0, 1e-9,
            "Reduced Motion must always target 15 fps.");
    }

    private static void TestNewUiPanelsThemeSmoke()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var app = EnsureFrostsillAppLoaded();
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHeadlessHost(screen);
            var toys = new ToyEngine(new ToyStore(Path.Combine(tempDir, "toys.json")));
            using var sound = new SoundEngine { Enabled = false };
            var settings = new WeatherSettings();
            var library = new WallpaperLibrary(tempDir);

            var popover = new TrayPopover(settings, host, toys, () => { }, () => { }, _ => { }, () => { });
            var popoverContent = (FrameworkElement)popover.Content;
            var settingsPanel = new SettingsPanel(settings, host, sound, () => { }, @"C:\Frostsill\Frostsill.exe");
            var wallpaperPanel = new WallpaperPanel(library, host);

            var themeStates = new (bool Dark, bool HighContrast)[]
            {
                (true, false),
                (false, false),
                (false, true),
                (true, false)
            };
            foreach (var (dark, hc) in themeStates)
            {
                ApplyTestTheme(app, dark, hc);
                LayoutElement(popoverContent, 396, 660);
                LayoutElement(settingsPanel, 718, 648);
                LayoutElement(wallpaperPanel, 718, 648);
            }
            popover.Close();
        }
        finally { TryDeleteDirectory(tempDir); }
    }

    private static Application EnsureFrostsillAppLoaded()
    {
        if (Application.Current is { } existing && existing.Resources.Contains("ThemedControlStyles"))
            return existing;
        var frostsillAssembly = typeof(Frostsill.Windows.App).Assembly;
        typeof(Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, frostsillAssembly);
        var app = Application.Current ?? new Frostsill.Windows.App();
        if (app is Frostsill.Windows.App frostsillApp && !app.Resources.Contains("ThemedControlStyles"))
            frostsillApp.InitializeComponent();
        return app;
    }

    private static void ApplyTestTheme(Application app, bool dark, bool highContrast)
    {
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var palette = AppTheme.PaletteFor(dark, highContrast);
        var styles = app.Resources["ThemedControlStyles"] as ResourceDictionary;
        typeof(AppTheme).GetField("application", flags)!.SetValue(null, app);
        typeof(AppTheme).GetField("themedStyles", flags)!.SetValue(null, styles);
        typeof(AppTheme).GetProperty("Current", flags)!.SetValue(null, palette);
        typeof(AppTheme).GetProperty("SystemMenuCurrent", flags)!.SetValue(null, palette);
        typeof(AppTheme).GetMethod("SyncThemedControlStyles", flags)!.Invoke(null, [app.Resources, !highContrast]);
        typeof(AppTheme).GetMethod("WritePalette", flags)!.Invoke(null, [app.Resources, palette]);
    }

    private static void LayoutElement(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    private static DesktopHost CreateMinimalHeadlessHost(DesktopScreen screen)
    {
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var host = (DesktopHost)RuntimeHelpers.GetUninitializedObject(typeof(DesktopHost));
        var displayType = typeof(DesktopHost).GetNestedType("DisplayRuntime", flags)!;
        var display = RuntimeHelpers.GetUninitializedObject(displayType);
        displayType.GetField("<Screen>k__BackingField", flags)!.SetValue(display, screen);
        displayType.GetField("<Bodies>k__BackingField", flags)!.SetValue(display, Array.Empty<Body>());
        var dictType = typeof(Dictionary<,>).MakeGenericType(typeof(string), displayType);
        var dict = Activator.CreateInstance(dictType, StringComparer.OrdinalIgnoreCase)!;
        dictType.GetMethod("Add")!.Invoke(dict, [screen.Id, display]);
        typeof(DesktopHost).GetField("_displays", flags)!.SetValue(host, dict);
        typeof(DesktopHost).GetField("_overlayHandles", flags)!.SetValue(host, new HashSet<IntPtr>());
        return host;
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TestSoundEnginePostDisposeSafety()
    {
        var engine = new SoundEngine();
        engine.Dispose();
        engine.Dispose(); // idempotent double-dispose
        engine.Enabled = true;
        engine.Enabled = false;
        engine.Volume = 0.7;
        engine.Play(SoundEffect.Chime);
        engine.SetLoopActive(AmbientSoundLoop.Rain, true);
        engine.SetLoopActive(AmbientSoundLoop.Motor, true);
        engine.SetLoopActive(AmbientSoundLoop.Fire, false);
        engine.StopAll();
    }

    private static void TestToyEngineMultiMonitorIsolation()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-multimon-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var engine = new ToyEngine(new ToyStore(Path.Combine(tempDir, "toys.json")));
            engine.SetSeed(99u);
            var primary = new DesktopScreen("D1", "Primary", 0, 0, 1920, 1080, 1f);
            var secondary = new DesktopScreen("D2", "Secondary", 1920, 0, 1280, 720, 1f);
            var primaryTaskbar = new Body(1, new Vector2(0, 1032), new Vector2(1920, 48), BodyKind.Taskbar, 0);

            engine.Spawn(ToyKind.SnowOwl, primary, 0.5);
            engine.Spawn(ToyKind.Hedgehog, secondary, 0.5);

            // Step primary with taskbar + fast cursor movement near center; step secondary with NO taskbar and NO cursor.
            for (int f = 0; f < 10; f++)
            {
                var fastCursor = new Vector2(640f + (f % 2 == 0 ? -120f : 120f), 690f);
                engine.UpdateScreen(primary, [primaryTaskbar], fastCursor, 1f / 60f, reducedMotion: false, WalrusCoatStyle.Slate);
                engine.UpdateScreen(secondary, [], null, 1f / 60f, reducedMotion: false, WalrusCoatStyle.Slate);
            }

            var pSnap = new List<RuntimeToy>(4);
            var sSnap = new List<RuntimeToy>(4);
            engine.SnapshotScreen(primary, pSnap);
            engine.SnapshotScreen(secondary, sSnap);

            var owl = pSnap.Single(t => t.Kind == ToyKind.SnowOwl);
            var hedgehog = sSnap.Single(t => t.Kind == ToyKind.Hedgehog);
            AssertClose(owl.BaseY, 1032f, 1.0, "The primary snow owl must rest on primary taskbar (Y=1032).");
            AssertClose(hedgehog.BaseY, 720f, 1.0, "The secondary hedgehog must rest on its own floor (Y=720), not primary taskbar.");
            Assert(hedgehog.HedgehogState != HedgehogState.Curl, "A fast pointer on one display must not curl up a hedgehog on another.");
        }
        finally { TryDeleteDirectory(tempDir); }
    }
}
