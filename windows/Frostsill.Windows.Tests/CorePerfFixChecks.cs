using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;

internal static class CorePerfFixChecks
{
    public static void Run()
    {
        CheckScreenScaleMatching();
        Console.WriteLine("PASS ScreenIdentity detects monitor DPI scale changes");

        CheckLocalPointerSafeScale();
        Console.WriteLine("PASS DesktopHost.LocalPointer guards zero, negative, tiny, and non-finite scales");

        CheckFullscreenRectAndPrimaryMouseKey();
        Console.WriteLine("PASS DesktopHost fullscreen rect tolerance and swapped primary mouse key work");

        CheckSnowballRollingGate();
        Console.WriteLine("PASS DesktopHost.CanRollSnowball restricts rolling to Snow with real snow");

        CheckVisibleAreaEmptyAndIdleClearLogic();
        Console.WriteLine("PASS DisplayRuntime.SetShellBodies occlusion cache and idle-clear logic work");

        CheckToyStorePreservesBackups();
        Console.WriteLine("PASS ToyStore preserves corrupt and future-version files as toys.json.bak");

        CheckToyEngineSpreadPruningAndSerializedSaves();
        Console.WriteLine("PASS ToyEngine spreads multiple Giants, prunes disconnected screens, and serializes saves");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckScreenScaleMatching()
    {
        var screen = new DesktopScreen(@"\\.\DISPLAY1", "Display 1", 0, 0, 1920, 1080, 1.0f);
        Require(DesktopHost.MatchesScreenSpec(screen, @"\\.\display1", 0, 0, 1920, 1080, 1.005f),
            "Scale within 0.01 tolerance must match.");
        Require(!DesktopHost.MatchesScreenSpec(screen, @"\\.\DISPLAY1", 0, 0, 1920, 1080, 1.25f),
            "DPI scale change 1.0 -> 1.25 must trigger display rebuild.");
        Require(!DesktopHost.MatchesScreenSpec(screen, @"\\.\DISPLAY1", 0, 0, 1920, 1080, 1.5f),
            "DPI scale change 1.0 -> 1.5 must trigger display rebuild.");
        Require(!DesktopHost.MatchesScreenSpec(screen, @"\\.\DISPLAY1", 0, 0, 2560, 1440, 1.0f),
            "Resolution change must trigger display rebuild.");
        Require(!DesktopHost.MatchesScreenSpec(screen, @"\\.\DISPLAY2", 0, 0, 1920, 1080, 1.0f),
            "Device name mismatch must return false.");
    }

    private static void CheckLocalPointerSafeScale()
    {
        var normal = new DesktopScreen("D1", "Main", 100, 50, 1920, 1080, 2.0f);
        var mapped = DesktopHost.LocalPointer(500, 250, normal);
        Require(mapped.HasValue && MathF.Abs(mapped.Value.X - 200f) < 0.001f && MathF.Abs(mapped.Value.Y - 100f) < 0.001f,
            "Expected LocalPointer at 2x scale to map (500,250) -> (200,100).");
        Require(DesktopHost.LocalPointer(99, 250, normal) is null,
            "Pointer outside left bound must return null.");
        Require(DesktopHost.LocalPointer(2020, 250, normal) is null,
            "Pointer at or beyond right bound must return null.");

        foreach (var badScale in new[] { 0f, -2f, 0.1f, float.NaN, float.PositiveInfinity })
        {
            var badScreen = new DesktopScreen("D1", "Main", 0, 0, 1000, 800, badScale);
            var pt = DesktopHost.LocalPointer(100, 200, badScreen);
            Require(pt.HasValue && float.IsFinite(pt.Value.X) && float.IsFinite(pt.Value.Y),
                $"LocalPointer produced non-finite coordinate for scale={badScale}.");
            var point = pt.GetValueOrDefault();
            if (float.IsFinite(badScale) && badScale < 0.5f)
                Require(MathF.Abs(point.X - 200f) < 0.001f && MathF.Abs(point.Y - 400f) < 0.001f,
                    $"Expected scale={badScale} to clamp to 0.5f.");
            else
                Require(MathF.Abs(point.X - 100f) < 0.001f && MathF.Abs(point.Y - 200f) < 0.001f,
                    $"Expected non-finite scale={badScale} to fall back to 1.0f.");
        }
    }

    private static void CheckFullscreenRectAndPrimaryMouseKey()
    {
        var secondary = new DesktopScreen("D2", "Secondary", 1920, 0, 2560, 1440, 1.0f);
        Require(DesktopHost.IsFullscreenRect(1920, 0, 4480, 1440, secondary),
            "Exact secondary monitor rect must match fullscreen.");
        Require(DesktopHost.IsFullscreenRect(1923, 2, 4477, 1438, secondary),
            "Rect within edge tolerance must match fullscreen.");
        Require(!DesktopHost.IsFullscreenRect(1912, -8, 4488, 1448, secondary),
            "Maximized window with invisible resize border (-8) must not falsely match borderless fullscreen.");
        Require(!DesktopHost.IsFullscreenRect(1920, 0, 4480, 1392, secondary),
            "Window leaving taskbar strip must not match fullscreen.");

        Require(DesktopHost.ResolvePrimaryMouseVirtualKey(buttonsSwapped: false) == 0x01,
            "Unswapped mouse must use VK_LBUTTON (0x01).");
        Require(DesktopHost.ResolvePrimaryMouseVirtualKey(buttonsSwapped: true) == 0x02,
            "Swapped mouse must use VK_RBUTTON (0x02).");
    }

    private static void CheckSnowballRollingGate()
    {
        Require(!DesktopHost.CanRollSnowball(WeatherEffect.Rain, looseMass: 100f, hasSettledNearPointer: true),
            "Rain must never roll snowballs.");
        Require(!DesktopHost.CanRollSnowball(WeatherEffect.Leaves, looseMass: 100f, hasSettledNearPointer: true),
            "Leaves must never roll snowballs.");
        Require(!DesktopHost.CanRollSnowball(WeatherEffect.Clear, looseMass: 100f, hasSettledNearPointer: true),
            "Clear must never roll snowballs.");
        Require(!DesktopHost.CanRollSnowball(WeatherEffect.Snow, looseMass: 0f, hasSettledNearPointer: false),
            "Snow with no loose or nearby settled snow must not roll snowballs.");
        Require(DesktopHost.CanRollSnowball(WeatherEffect.Snow, looseMass: 0.5f, hasSettledNearPointer: false),
            "Snow with loose snow must allow rolling.");
        Require(DesktopHost.CanRollSnowball(WeatherEffect.Snow, looseMass: 0f, hasSettledNearPointer: true),
            "Snow with settled snow near pointer must allow rolling.");
    }

    private static void CheckVisibleAreaEmptyAndIdleClearLogic()
    {
        Require(DesktopHost.IsDisplayOccluded(overApps: false, visibleAreaEmpty: true),
            "Desktop mode with empty visible area must be occluded.");
        Require(!DesktopHost.IsDisplayOccluded(overApps: true, visibleAreaEmpty: true),
            "OverApps mode must not be treated as occluded solely by VisibleAreaEmpty.");
        Require(!DesktopHost.IsDisplayOccluded(overApps: false, visibleAreaEmpty: false),
            "Visible desktop must not be occluded.");

        Require(DesktopHost.IsDisplayIdleClear(
            WeatherEffect.Clear, 0f, 0f, 0, 0, 0, 0f, false, false, 0, hasToysOnScreen: false),
            "Empty Clear display with no toys/effects must be idle.");
        Require(!DesktopHost.IsDisplayIdleClear(
            WeatherEffect.Snow, 0f, 0f, 0, 0, 0, 0f, false, false, 0, hasToysOnScreen: false),
            "Snow mode must not be idle-clear.");
        Require(!DesktopHost.IsDisplayIdleClear(
            WeatherEffect.Clear, 1f, 0f, 0, 0, 0, 0f, false, false, 0, hasToysOnScreen: false),
            "Melting settled snow must keep Clear active.");
        Require(!DesktopHost.IsDisplayIdleClear(
            WeatherEffect.Clear, 0f, 0f, 0, 1, 0, 0f, false, false, 0, hasToysOnScreen: false),
            "Active weather particle (e.g. snow globe) must keep Clear active.");
        Require(!DesktopHost.IsDisplayIdleClear(
            WeatherEffect.Clear, 0f, 0f, 0, 0, 0, 0f, true, false, 0, hasToysOnScreen: false),
            "Active plough must keep Clear active.");
        Require(!DesktopHost.IsDisplayIdleClear(
            WeatherEffect.Clear, 0f, 0f, 0, 0, 0, 0f, false, false, 0, hasToysOnScreen: true),
            "Toys on screen must keep Clear active.");

        // Exercise DisplayRuntime.SetShellBodies occlusion flags headlessly without creating an HWND.
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var displayType = typeof(DesktopHost).GetNestedType("DisplayRuntime", flags)
            ?? throw new InvalidOperationException("Missing DisplayRuntime nested type.");
        var runtime = RuntimeHelpers.GetUninitializedObject(displayType);
        var screen = new DesktopScreen("D1", "Main", 0, 0, 1280, 720, 1f);
        displayType.GetField("<Screen>k__BackingField", flags)!.SetValue(runtime, screen);
        displayType.GetField("<Simulation>k__BackingField", flags)!.SetValue(runtime, new SnowSimulation(1280, 720, depositSnow: false));
        displayType.GetField("<ShellBodies>k__BackingField", flags)!.SetValue(runtime, Array.Empty<Body>());
        displayType.GetField("<Bodies>k__BackingField", flags)!.SetValue(runtime, Array.Empty<Body>());
        displayType.GetField("_decorationBodies", flags)!.SetValue(runtime, Array.Empty<Body>());
        displayType.GetField("_masks", flags)!.SetValue(runtime, Array.Empty<Body>());
        displayType.GetField("_protectedMasks", flags)!.SetValue(runtime, Array.Empty<Body>());

        var setShell = displayType.GetMethod("SetShellBodies", flags)!;
        var fullCover = new Body(1, Vector2.Zero, new Vector2(1280, 720), BodyKind.Window, 0f);
        setShell.Invoke(runtime, [new[] { fullCover }, new[] { fullCover }, Array.Empty<Body>()]);
        Require((bool)displayType.GetProperty("VisibleAreaEmpty", flags)!.GetValue(runtime)!,
            "Full-screen square mask must mark VisibleAreaEmpty true.");
        Require(!(bool)displayType.GetProperty("OverAppAreaEmpty", flags)!.GetValue(runtime)!,
            "Empty protectedMasks must keep OverAppAreaEmpty false.");

        var partial = new Body(2, new Vector2(100, 100), new Vector2(400, 300), BodyKind.Window, 8f);
        setShell.Invoke(runtime, [new[] { partial }, new[] { partial }, new[] { fullCover }]);
        Require(!(bool)displayType.GetProperty("VisibleAreaEmpty", flags)!.GetValue(runtime)!,
            "Partial mask must mark VisibleAreaEmpty false.");
        Require((bool)displayType.GetProperty("OverAppAreaEmpty", flags)!.GetValue(runtime)!,
            "Full-screen protected mask must mark OverAppAreaEmpty true.");
    }

    private static void CheckToyStorePreservesBackups()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-toystore-bak-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var path = Path.Combine(tempDir, "toys.json");
            var bakPath = path + ".bak";
            var store = new ToyStore(path);

            const string corruptPayload = "{ broken json :::";
            File.WriteAllText(path, corruptPayload);
            var corruptLoaded = store.Load();
            Require(corruptLoaded.Count == 0, "Corrupt toys.json must return empty list.");
            Require(File.Exists(bakPath) && File.ReadAllText(bakPath) == corruptPayload,
                "Corrupt toys.json must be preserved verbatim as toys.json.bak.");

            File.Delete(bakPath);
            const string futurePayload = "{\"version\":99,\"toys\":[]}";
            File.WriteAllText(path, futurePayload);
            var futureLoaded = store.Load();
            Require(futureLoaded.Count == 0, "Future schema version must return empty list.");
            Require(File.Exists(bakPath) && File.ReadAllText(bakPath) == futurePayload,
                "Future schema version toys.json must be preserved verbatim as toys.json.bak.");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void CheckToyEngineSpreadPruningAndSerializedSaves()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "frostsill-toyengine-fixes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var path = Path.Combine(tempDir, "toys.json");
            var store = new ToyStore(path);
            var engine = new ToyEngine(store);
            var d1 = new DesktopScreen("D1", "Primary", 0, 0, 1920, 1080, 1f);
            var d2 = new DesktopScreen("D2", "Secondary", 1920, 0, 1280, 720, 1f);

            // Spawn 3 Giants and 3 GiantPals without explicit normX -> none should stack on top of another of same kind.
            for (var i = 0; i < 3; i++)
            {
                engine.Spawn(ToyKind.Giant, d1);
                engine.Spawn(ToyKind.GiantPal, d1);
            }
            var placed = engine.GetPlacedToys();
            var giants = placed.Where(t => t.Kind == ToyKind.Giant).Select(t => t.NormalizedX).OrderBy(x => x).ToArray();
            var friends = placed.Where(t => t.Kind == ToyKind.GiantPal).Select(t => t.NormalizedX).OrderBy(x => x).ToArray();
            for (var i = 1; i < giants.Length; i++)
                Require(giants[i] - giants[i - 1] >= 0.05, $"Multiple Giants stacked too closely: {string.Join(", ", giants)}");
            for (var i = 1; i < friends.Length; i++)
                Require(friends[i] - friends[i - 1] >= 0.05, $"Multiple GiantPals stacked too closely: {string.Join(", ", friends)}");

            Require(engine.HasToysOnScreen("D1"), "D1 must report HasToysOnScreen == true.");
            Require(!engine.HasToysOnScreen("D2"), "D2 must report HasToysOnScreen == false.");

            // Update both screens so caches populate, then disconnect D2 and verify dictionary entries are pruned.
            engine.UpdateScreen(d1, [], new Vector2(100, 100), 1f / 60f, reducedMotion: true, GiantFurStyle.White);
            engine.UpdateScreen(d2, [], new Vector2(200, 200), 1f / 60f, reducedMotion: true, GiantFurStyle.White);
            engine.PruneDisconnectedScreens(["D1"]);

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var sizes = (System.Collections.IDictionary)typeof(ToyEngine).GetField("_lastScreenSizes", flags)!.GetValue(engine)!;
            var cursors = (System.Collections.IDictionary)typeof(ToyEngine).GetField("_prevCursors", flags)!.GetValue(engine)!;
            var bodies = (System.Collections.IDictionary)typeof(ToyEngine).GetField("_bodiesByScreen", flags)!.GetValue(engine)!;
            Require(sizes.Contains("D1") && !sizes.Contains("D2"), "Disconnected D2 must be pruned from _lastScreenSizes.");
            Require(cursors.Contains("D1") && !cursors.Contains("D2"), "Disconnected D2 must be pruned from _prevCursors.");
            Require(bodies.Contains("D1") && !bodies.Contains("D2"), "Disconnected D2 must be pruned from _bodiesByScreen.");

            // Concurrent spawns serialize saves cleanly and persist the final exact toy count.
            var concurrentPath = Path.Combine(tempDir, "concurrent.json");
            var concurrentStore = new ToyStore(concurrentPath);
            var concurrentEngine = new ToyEngine(concurrentStore);
            Parallel.For(0, 12, i =>
            {
                concurrentEngine.Spawn(ToyKind.Lantern, d1, 0.1 + i * 0.07);
            });
            var reloaded = concurrentStore.Load();
            Require(reloaded.Count == 12, $"Expected all 12 concurrently spawned toys persisted, got {reloaded.Count}.");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
