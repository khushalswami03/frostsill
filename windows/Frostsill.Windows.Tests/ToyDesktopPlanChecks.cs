using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;

internal static class ToyDesktopPlanChecks
{
    private static readonly DesktopScreen Screen1x = new(@"\\.\DISPLAY1", "Display 1", 0, 0, 1920, 1080, 1.0f);
    private static readonly DesktopScreen Screen15x = new(@"\\.\DISPLAY2", "Display 2", 1920, 0, 2880, 1800, 1.5f);

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("frostsill-desktop-plan-");
        try
        {
            TestSetScaleClampAndPersistence(folder.FullName);
            Console.WriteLine("PASS L6 ToyEngine.SetScale clamps to 0.5-2.0, raises Changed, and persists");

            TestClosestScalePreset();
            Console.WriteLine("PASS L6 ToyCatalog.ClosestScalePreset picks Small, Medium, or Large accurately");

            TestCrossDisplayDragAndUnplug(folder.FullName);
            Console.WriteLine("PASS L7 ToyEngine.DragTo crosses 1.0x and 1.5x displays in both directions and survives unplug");

            TestFindScreenAtPoint();
            Console.WriteLine("PASS L7 DesktopHost.FindScreenAtPoint resolves multi-DPI display bounds accurately");

            TestPowerConstrainedMatrix();
            Console.WriteLine("PASS R2 DesktopHost.IsPowerConstrained handles AC, battery, critical, saver, no battery, and unknown 255");

            TestDisplayDisabledHelper();
            Console.WriteLine("PASS L9 DesktopHost.IsDisplayDisabled matches hardware ID and screen ID case-insensitively");

            TestPlayLayerSignature();
            Console.WriteLine("PASS S2 DesktopHost play layer signature skips unchanged frames and detects visual changes");

            TestCachedFullscreenLookup();
            Console.WriteLine("PASS S3 DesktopHost.ResolveCachedFullscreen returns cached state and falls back to query");

            TestSlowEffectFrameRateCaps();
            Console.WriteLine("PASS S4 DesktopHost.FrameInterval caps Mist/Cloud at 30 fps, Fireflies at 60 fps, and restores full speed while interacting");
        }
        finally
        {
            try { folder.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestSetScaleClampAndPersistence(string folder)
    {
        var path = Path.Combine(folder, "set-scale.json");
        var store = new ToyStore(path);
        var engine = new ToyEngine(store);
        var changedCount = 0;
        engine.Changed += () => changedCount++;

        var id = engine.Spawn(ToyKind.SnowOwl, Screen1x, 0.5);
        Check(id != Guid.Empty, "Expected valid toy id.");
        changedCount = 0;

        Check(!engine.SetScale(Guid.Empty, 1.2f), "Empty id must return false.");
        Check(!engine.SetScale(Guid.NewGuid(), 1.2f), "Unknown id must return false.");
        Check(!engine.SetScale(id, float.NaN), "NaN scale must return false.");
        Check(!engine.SetScale(id, float.PositiveInfinity), "Infinity scale must return false.");
        Check(changedCount == 0, "Rejected SetScale calls must not raise Changed.");

        Check(engine.SetScale(id, 0.1f), "SetScale below min should succeed with clamp.");
        Check(changedCount == 1, "SetScale should raise Changed when scale changes.");
        var placedLow = engine.GetPlacedToys().Single(t => t.Id == id);
        Check(MathF.Abs(placedLow.Scale - 0.5f) < 1e-4f, $"Expected 0.1 to clamp to 0.5, got {placedLow.Scale}.");

        var reloadedLow = new ToyEngine(new ToyStore(path));
        var restoredLow = reloadedLow.GetPlacedToys().Single(t => t.Id == id);
        Check(MathF.Abs(restoredLow.Scale - 0.5f) < 1e-4f, $"Expected persisted scale 0.5, got {restoredLow.Scale}.");

        Check(engine.SetScale(id, 5.0f), "SetScale above max should succeed with clamp.");
        Check(changedCount == 2, "SetScale to max should raise Changed.");
        var placedHigh = engine.GetPlacedToys().Single(t => t.Id == id);
        Check(MathF.Abs(placedHigh.Scale - 2.0f) < 1e-4f, $"Expected 5.0 to clamp to 2.0, got {placedHigh.Scale}.");

        var reloadedHigh = new ToyEngine(new ToyStore(path));
        var restoredHigh = reloadedHigh.GetPlacedToys().Single(t => t.Id == id);
        Check(MathF.Abs(restoredHigh.Scale - 2.0f) < 1e-4f, $"Expected persisted scale 2.0, got {restoredHigh.Scale}.");

        // No-op set to same clamped value should succeed without extra change event.
        Check(engine.SetScale(id, 2.0f), "No-op SetScale should return true.");
        Check(changedCount == 2, "No-op SetScale should not raise duplicate Changed.");
    }

    private static void TestClosestScalePreset()
    {
        Check(MathF.Abs(ToyCatalog.ClosestScalePreset(0.5f) - 0.75f) < 1e-4f, "0.5 should map to Small (0.75).");
        Check(MathF.Abs(ToyCatalog.ClosestScalePreset(0.75f) - 0.75f) < 1e-4f, "0.75 should map to Small.");
        Check(MathF.Abs(ToyCatalog.ClosestScalePreset(1.0f) - 1.0f) < 1e-4f, "1.0 should map to Medium.");
        Check(MathF.Abs(ToyCatalog.ClosestScalePreset(1.4f) - 1.4f) < 1e-4f, "1.4 should map to Large.");
        Check(MathF.Abs(ToyCatalog.ClosestScalePreset(2.0f) - 1.4f) < 1e-4f, "2.0 should map to Large.");
        Check(MathF.Abs(ToyCatalog.ClosestScalePreset(float.NaN) - 1.0f) < 1e-4f, "NaN should map to Medium.");
    }

    private static void TestCrossDisplayDragAndUnplug(string folder)
    {
        var store = new ToyStore(Path.Combine(folder, "cross-drag.json"));
        var engine = new ToyEngine(store);
        var snap1 = new List<RuntimeToy>();
        var snap2 = new List<RuntimeToy>();

        var id = engine.Spawn(ToyKind.SnowOwl, Screen1x, 0.5);
        engine.UpdateScreen(Screen1x, Array.Empty<Body>(), null, 1f / 60f, false, WalrusCoatStyle.Slate);
        engine.UpdateScreen(Screen15x, Array.Empty<Body>(), null, 1f / 60f, false, WalrusCoatStyle.Slate);
        engine.SnapshotScreen(Screen1x, snap1);
        var startRt = snap1.Single(t => t.Id == id);
        var startPt = new Vector2(startRt.X, startRt.Y - startRt.ScaledHeight * 0.5f);

        // Cross 1.0x -> 1.5x
        Check(engine.BeginDrag(Screen1x, startPt, out var active) && active == id, "BeginDrag on 1.0x failed.");
        var destOn15x = new Vector2(400f, 600f);
        Check(engine.DragTo(id, Screen15x, destOn15x, 1f / 60f), "DragTo onto 1.5x display failed.");
        engine.SnapshotScreen(Screen1x, snap1);
        engine.SnapshotScreen(Screen15x, snap2);
        Check(snap1.Count == 0, "Toy should leave 1.0x display after crossing.");
        Check(snap2.Count == 1 && snap2[0].Id == id, "Toy should appear on 1.5x display after crossing.");
        Check(MathF.Abs(snap2[0].X - 400f) < 1f, $"Expected X near 400 DIP on 1.5x display, got {snap2[0].X}.");
        Check(engine.EndDrag(id, reducedMotion: true), "EndDrag on 1.5x failed.");
        Check(string.Equals(store.Load().Single().ScreenId, Screen15x.Id, StringComparison.OrdinalIgnoreCase),
            "Persisted toy should record 1.5x screen after drop.");

        // Cross back 1.5x -> 1.0x (also test identical local coordinates to confirm crossing always marks moved)
        engine.SnapshotScreen(Screen15x, snap2);
        var backStart = new Vector2(snap2[0].X, snap2[0].Y - snap2[0].ScaledHeight * 0.5f);
        Check(engine.BeginDrag(Screen15x, backStart, out active) && active == id, "BeginDrag on 1.5x failed.");
        Check(engine.DragTo(id, Screen1x, backStart, 1f / 60f), "DragTo back to 1.0x display failed.");
        engine.SnapshotScreen(Screen1x, snap1);
        engine.SnapshotScreen(Screen15x, snap2);
        Check(snap2.Count == 0 && snap1.Count == 1 && snap1[0].Id == id,
            "Toy should cross cleanly back from 1.5x to 1.0x display even with matching local coordinates.");
        Check(engine.EndDrag(id, reducedMotion: true), "EndDrag back on 1.0x failed.");
        Check(string.Equals(store.Load().Single().ScreenId, Screen1x.Id, StringComparison.OrdinalIgnoreCase),
            "Persisted toy should record 1.0x screen after return drop.");

        // Simulate starting screen unplugged/pruned mid-drag
        engine.SnapshotScreen(Screen1x, snap1);
        var unplugStart = new Vector2(snap1[0].X, snap1[0].Y - snap1[0].ScaledHeight * 0.5f);
        Check(engine.BeginDrag(Screen1x, unplugStart, out active) && active == id, "BeginDrag before unplug failed.");
        engine.PruneDisconnectedScreens(new[] { Screen15x.Id });
        Check(engine.EndDrag(id, reducedMotion: true), "EndDrag after starting screen disappeared must not fail or throw.");
        Check(engine.Count == 1, "Toy should remain present after safe drag end.");
    }

    private static void TestFindScreenAtPoint()
    {
        var screens = new[] { Screen1x, Screen15x };
        var onFirst = DesktopHost.FindScreenAtPoint(screens, 500, 400);
        var onSecond = DesktopHost.FindScreenAtPoint(screens, 2200, 400);
        var outside = DesktopHost.FindScreenAtPoint(screens, 10000, 400);

        Check(onFirst is { Id: var id1 } && id1 == Screen1x.Id, "Point (500, 400) should hit Display 1.");
        Check(onSecond is { Id: var id2 } && id2 == Screen15x.Id, "Point (2200, 400) should hit Display 2.");
        Check(outside is null, "Point outside all displays should return null.");
    }

    private static void TestPowerConstrainedMatrix()
    {
        Check(!DesktopHost.IsPowerConstrained(acLine: 1, batteryFlag: 8, systemStatusFlag: 0), "Plugged in must be false.");
        Check(DesktopHost.IsPowerConstrained(acLine: 0, batteryFlag: 1, systemStatusFlag: 0), "On battery must be true.");
        Check(DesktopHost.IsPowerConstrained(acLine: 0, batteryFlag: 255, systemStatusFlag: 0), "On battery with unknown flag must be true.");
        Check(DesktopHost.IsPowerConstrained(acLine: 1, batteryFlag: 4, systemStatusFlag: 0), "Critical flag on AC must be true.");
        Check(DesktopHost.IsPowerConstrained(acLine: 1, batteryFlag: 8, systemStatusFlag: 1), "Battery saver must be true.");
        Check(!DesktopHost.IsPowerConstrained(acLine: 1, batteryFlag: 128, systemStatusFlag: 0), "No system battery (128) must be false.");
        Check(!DesktopHost.IsPowerConstrained(acLine: 1, batteryFlag: 132, systemStatusFlag: 0), "No system battery + critical bit (132) must be false.");
        Check(!DesktopHost.IsPowerConstrained(acLine: 1, batteryFlag: 255, systemStatusFlag: 0), "Unknown battery flag (255) must be false.");
    }

    private static void TestDisplayDisabledHelper()
    {
        const string hwId = @"\\?\DISPLAY#DELA123#4&123456&0&UID4100#{e6f07b5f-ee97-4a90-b076-33f57bf4eaa7}";

        Check(!DesktopHost.IsDisplayDisabled(Screen1x, hwId, null), "Null disabled list must return false.");
        Check(!DesktopHost.IsDisplayDisabled(Screen1x, hwId, Array.Empty<string>()), "Empty disabled list must return false.");
        Check(!DesktopHost.IsDisplayDisabled(Screen1x, hwId, new[] { @"\\.\DISPLAY2" }), "Unmatched screen id must return false.");

        Check(DesktopHost.IsDisplayDisabled(Screen1x, hwId, new[] { hwId }), "Exact hardware ID must match.");
        Check(DesktopHost.IsDisplayDisabled(Screen1x, hwId, new[] { hwId.ToLowerInvariant() }), "Case-insensitive hardware ID must match.");
        Check(DesktopHost.IsDisplayDisabled(Screen1x, hwId, new[] { Screen1x.Id }), "Exact screen.Id must match.");
        Check(DesktopHost.IsDisplayDisabled(Screen1x, hwId, new[] { @"\\.\display1" }), "Case-insensitive screen.Id must match.");
        Check(DesktopHost.IsDisplayDisabled(Screen1x, hwId, new[] { $"  {hwId}  " }), "Trimmed hardware ID must match.");
        Check(!DesktopHost.IsDisplayDisabled(Screen1x, string.Empty, new[] { "   " }), "Whitespace entries must not match.");
    }

    private static void TestPlayLayerSignature()
    {
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var area = new Rect(0, 0, 1920, 1080);

        var toys = new[] { new DesktopHost.PlayToyVisual(id1, 100, 200, 80, 100, 1.0f) };
        var sig0 = DesktopHost.ComputePlaySignature(toys, null, 1, area);
        Check(DesktopHost.NeedsPlayRepaint(null, sig0), "Initial null previous signature must trigger repaint.");

        var same = DesktopHost.ComputePlaySignature(toys, null, 1, area);
        Check(!DesktopHost.NeedsPlayRepaint(sig0, same), "Unchanged signature must skip repaint.");

        var moved = DesktopHost.ComputePlaySignature(
            new[] { new DesktopHost.PlayToyVisual(id1, 105, 200, 80, 100, 1.0f) }, null, 1, area);
        Check(DesktopHost.NeedsPlayRepaint(sig0, moved), "Moved toy must trigger repaint.");

        var scaled = DesktopHost.ComputePlaySignature(
            new[] { new DesktopHost.PlayToyVisual(id1, 100, 200, 80, 100, 1.4f) }, null, 1, area);
        Check(DesktopHost.NeedsPlayRepaint(sig0, scaled), "Scaled toy must trigger repaint.");

        var highlighted = DesktopHost.ComputePlaySignature(toys, id1, 1, area);
        Check(DesktopHost.NeedsPlayRepaint(sig0, highlighted), "Highlight change must trigger repaint.");

        var areaVersionChanged = DesktopHost.ComputePlaySignature(toys, null, 2, area);
        Check(DesktopHost.NeedsPlayRepaint(sig0, areaVersionChanged), "Area version change must trigger repaint.");

        var areaBoundsChanged = DesktopHost.ComputePlaySignature(toys, null, 1, new Rect(0, 0, 1280, 720));
        Check(DesktopHost.NeedsPlayRepaint(sig0, areaBoundsChanged), "Area bounds change must trigger repaint.");

        var toyAdded = DesktopHost.ComputePlaySignature(
            new[]
            {
                new DesktopHost.PlayToyVisual(id1, 100, 200, 80, 100, 1.0f),
                new DesktopHost.PlayToyVisual(id2, 400, 200, 80, 100, 1.0f)
            }, null, 1, area);
        Check(DesktopHost.NeedsPlayRepaint(sig0, toyAdded), "Added toy must trigger repaint.");
    }

    private static void TestCachedFullscreenLookup()
    {
        var cache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            [Screen1x.Id] = true,
            [Screen15x.Id] = false
        };
        var win32Calls = 0;
        bool Query(bool answer)
        {
            win32Calls++;
            return answer;
        }

        Check(DesktopHost.ResolveCachedFullscreen(Screen1x.Id, cache, () => Query(false)),
            "Cached true must be returned without querying Win32.");
        Check(!DesktopHost.ResolveCachedFullscreen(Screen15x.Id, cache, () => Query(true)),
            "Cached false must be returned without querying Win32.");
        Check(!DesktopHost.ResolveCachedFullscreen(@"\\.\display2", cache, () => Query(true)),
            "Cache lookup must be case-insensitive.");
        Check(win32Calls == 0, $"Expected 0 Win32 calls for cached screens, got {win32Calls}.");

        Check(DesktopHost.ResolveCachedFullscreen(@"\\.\DISPLAY3", cache, () => Query(true)),
            "Uncached screen must fall back to Win32 query.");
        Check(win32Calls == 1, $"Expected 1 Win32 call for uncached screen, got {win32Calls}.");
    }

    private static void TestSlowEffectFrameRateCaps()
    {
        var baseOptions = new DesktopOptions(
            Enabled: true,
            Snowfall: Snowfall.Light,
            Wind: Vector2.Zero,
            Tool: SnowTool.Glove,
            Effect: WeatherEffect.Snow,
            Preset: WeatherPreset.Steady,
            SavePowerOnBattery: true,
            FrameRateLimit: 120);

        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Snow }) - 1.0 / 120.0) < 1e-9,
            "Snow at 120 fps AC must remain uncapped.");
        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Mist }) - 1.0 / 30.0) < 1e-9,
            "Mist idle must cap at 30 fps.");
        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Cloud }) - 1.0 / 30.0) < 1e-9,
            "Cloud idle must cap at 30 fps.");
        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Fireflies }) - 1.0 / 60.0) < 1e-9,
            "Fireflies idle must cap at 60 fps.");
        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Mist }, interactiveActive: true) - 1.0 / 120.0) < 1e-9,
            "Mist must return to full speed while dragging or ploughing.");
        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Cloud }, interactiveActive: true) - 1.0 / 120.0) < 1e-9,
            "Cloud must return to full speed while dragging or ploughing.");
        Check(Math.Abs(DesktopHost.FrameInterval(false, false, baseOptions with { Effect = WeatherEffect.Fireflies }, interactiveActive: true) - 1.0 / 120.0) < 1e-9,
            "Fireflies must return to full speed while dragging or ploughing.");
        Check(Math.Abs(DesktopHost.FrameInterval(true, false, baseOptions with { Effect = WeatherEffect.Mist }, interactiveActive: true) - 1.0 / 15.0) < 1e-9,
            "Reduced motion must still take priority over interactive speed.");
    }
}
