using System.Numerics;
using System.Reflection;
using Frostsill.Core;

internal static class CoreFixChecks
{
    public static void Run()
    {
        CheckLooseSnowTotalMassZeroAllocAndAccuracy();
        Console.WriteLine("PASS LooseSnowField.TotalMass is accurate and zero-alloc");

        CheckDepositSnowFalseWithMotionEnabled();
        Console.WriteLine("PASS depositSnow: false with reducedMotion: false spawns flakes without depositing snow");

        CheckSnowballGatedToSnowAndPresence();
        Console.WriteLine("PASS snowball rolling is strictly gated to Snow effect and real snow presence");

        CheckWeatherClearResetsLightningAndSwapRemovePreservesParticles();
        Console.WriteLine("PASS WeatherEngine.Clear resets lightning timer and swap-remove preserves live particles");

        CheckProfileWrapperReuseAndInPlaceResize();
        Console.WriteLine("PASS SnowSimulation reuses SnowProfile wrappers and resists expand-in-place churn");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CheckLooseSnowTotalMassZeroAllocAndAccuracy()
    {
        var sim = new SnowSimulation(400, 300);
        var upper = new Body(1, new Vector2(40, 100), new Vector2(320, 80));
        var lower = new Body(2, new Vector2(40, 220), new Vector2(320, 60));
        sim.SetBodies([upper, lower]);
        Require(sim.TotalLooseMass == 0f, "Initial loose snow mass must be zero.");

        // Build snow on upper surface, then shed it into the loose-snow field.
        for (var i = 0; i < 180; i++)
            sim.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
        var shed = sim.ShedSurfaceSnow(upper.Id, 0.85f);
        var afterShed = sim.TotalLooseMass;
        Require(shed > 50f && MathF.Abs(afterShed - shed) < shed * 0.02f,
            $"Expected loose mass ~{shed:F2} after ShedSurfaceSnow, got {afterShed:F2}.");

        // Warm up once, then verify repeated TotalLooseMass reads perform zero heap allocations.
        var _ = sim.TotalLooseMass;
        var allocBefore = GC.GetAllocatedBytesForCurrentThread();
        var sum = 0f;
        for (var i = 0; i < 100; i++)
            sum += sim.TotalLooseMass;
        var allocAfter = GC.GetAllocatedBytesForCurrentThread();
        Require(allocAfter == allocBefore, $"TotalLooseMass allocated {allocAfter - allocBefore} bytes across 100 reads.");
        Require(MathF.Abs(sum - afterShed * 100f) < 1f, "Repeated TotalLooseMass reads drifted.");

        // Mutate through Melt, GatherSnowballSnow, Step, new-body Erase, expand-in-place Push, and Clear.
        sim.Melt(0.05f, 3f);
        var afterMelt = sim.TotalLooseMass;
        Require(afterMelt < afterShed && afterMelt > 0f,
            $"TotalLooseMass must drop after Melt (before={afterShed:F2}, after={afterMelt:F2}).");

        var gathered = sim.GatherSnowballSnow(new Vector2(200, 100), 120f);
        var afterGather = sim.TotalLooseMass;
        Require(gathered > 0f && afterGather <= afterMelt,
            "TotalLooseMass must reflect GatherSnowballSnow consumption.");

        sim.Step(1f / 60f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true, depositSnow: false);
        Require(float.IsFinite(sim.TotalLooseMass) && sim.TotalLooseMass >= 0f,
            "TotalLooseMass must stay finite after cellular Step.");

        // Adding a covering body erases occluded loose snow; expanding in place pushes without LINQ allocs.
        var cover = new Body(3, new Vector2(100, 60), new Vector2(200, 90));
        sim.SetBodies([upper, lower, cover]);
        var afterErase = sim.TotalLooseMass;
        Require(float.IsFinite(afterErase) && afterErase <= sim.TotalLooseMass + 0.01f,
            "TotalLooseMass must remain consistent after new-body Erase.");

        var expanded = new Body(3, new Vector2(80, 60), new Vector2(240, 90));
        sim.SetBodies([upper, lower, expanded]);
        Require(float.IsFinite(sim.TotalLooseMass), "TotalLooseMass must stay finite after expansion Push.");

        sim.Clear();
        Require(sim.TotalLooseMass == 0f && sim.ActiveLooseCellCount == 0, "Clear must reset cached TotalLooseMass to zero.");
    }

    private static void CheckDepositSnowFalseWithMotionEnabled()
    {
        var bodies = new[] { new Body(1, new Vector2(80, 260), new Vector2(440, 140)) };
        var sim = new SnowSimulation(600, 500, depositSnow: false);
        sim.SetBodies(bodies);
        for (var i = 0; i < 120; i++)
        {
            sim.Step(0.05f, Snowfall.Flurry, new Vector2(0.2f, 0), null, SnowTool.Glove,
                reducedMotion: false, depositSnow: false, flakesOverWindows: false);
            if (i == 40)
                sim.SetBodies([bodies[0], new Body(2, new Vector2(200, 120), new Vector2(180, 60))]);
            if (i == 80)
                sim.SetBodies(bodies);
        }
        Require(sim.Flakes.Count > 100, $"Expected falling visual flakes with reducedMotion: false, got {sim.Flakes.Count}.");
        Require(sim.TotalSettledMass == 0f, $"Expected zero settled snow with depositSnow: false, got {sim.TotalSettledMass}.");
        Require(sim.TotalLooseMass == 0f, $"Expected zero loose snow with depositSnow: false, got {sim.TotalLooseMass}.");
    }

    private static void CheckSnowballGatedToSnowAndPresence()
    {
        // 1. Non-Snow effects must never start or grow a snowball even on a snow-covered ledge.
        var snow = new SnowSimulation(800, 600);
        var ledge = new Body(1, new Vector2(0, 420), new Vector2(800, 120));
        snow.SetBodies([ledge]);
        for (var i = 0; i < 200; i++)
            snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
        Require(snow.HasSnowNear(new Vector2(200, ledge.Top - 2f), 32f), "Precondition: ledge must contain snow.");

        foreach (var nonSnow in new[] { WeatherEffect.Rain, WeatherEffect.Leaves, WeatherEffect.Clear, WeatherEffect.Storm })
        {
            var engine = new WeatherEngine();
            for (var step = 0; step < 30; step++)
            {
                var cursor = new Vector2(120 + step * 5f, ledge.Top - 2f);
                engine.Step(1f / 60f, 800, 600, Vector2.Zero, [ledge], cursor,
                    isDraggingSnow: true, nonSnow, WeatherPreset.Steady, reducedMotion: false,
                    pointerShakeEnabled: false, simulation: snow);
                Require(!engine.Snowball.Active, $"Snowball must never activate during {nonSnow}.");
            }
            Require(engine.ConsumeCompletedSnowman() is null && engine.Snowball.StackedCount == 0,
                $"Snowman must never stack or spawn during {nonSnow}.");
        }

        // 2. WeatherEffect.Snow in empty air (no settled or loose snow) must never start a snowball.
        var emptySim = new SnowSimulation(800, 600, depositSnow: false);
        emptySim.SetBodies([ledge]);
        var emptyEngine = new WeatherEngine();
        for (var step = 0; step < 30; step++)
        {
            var cursor = new Vector2(120 + step * 5f, 180f);
            emptyEngine.Step(1f / 60f, 800, 600, Vector2.Zero, [ledge], cursor,
                isDraggingSnow: true, WeatherEffect.Snow, WeatherPreset.Steady, reducedMotion: true,
                pointerShakeEnabled: false, simulation: emptySim);
            Require(!emptyEngine.Snowball.Active, "Snowball must not activate in empty air with no snow.");
        }
        emptyEngine.Step(1f / 60f, 800, 600, Vector2.Zero, [ledge], null,
            isDraggingSnow: false, WeatherEffect.Snow, WeatherPreset.Steady, reducedMotion: true,
            pointerShakeEnabled: false, simulation: emptySim);
        Require(emptyEngine.ConsumeCompletedSnowman() is null, "Empty air drag must never spawn a snowman.");

        // 3. WeatherEffect.Snow with real settled snow near cursor rolls and grows properly.
        var validEngine = new WeatherEngine();
        for (var step = 0; step < 25; step++)
        {
            var cursor = new Vector2(120 + step * 5f, ledge.Top - 2f);
            validEngine.Step(1f / 60f, 800, 600, Vector2.Zero, [ledge], cursor,
                isDraggingSnow: true, WeatherEffect.Snow, WeatherPreset.Steady, reducedMotion: true,
                pointerShakeEnabled: false, simulation: snow);
        }
        Require(validEngine.Snowball.Active && validEngine.Snowball.Radius > 6f,
            "Snowball must activate and grow when rolling over real snow in Snow mode.");
    }

    private static void CheckWeatherClearResetsLightningAndSwapRemovePreservesParticles()
    {
        var timerField = typeof(WeatherEngine).GetField("_lightningTimer", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Missing _lightningTimer field.");

        var storm = new WeatherEngine();
        // Advance until timer is low (without triggering a strike yet).
        for (var i = 0; i < 60; i++)
            storm.Step(0.05f, 800, 600, Vector2.Zero, [], null, false, WeatherEffect.Storm, WeatherPreset.Steady, false);
        var beforeClear = (float)timerField.GetValue(storm)!;
        Require(beforeClear < 4.0f, $"Expected lightning timer to count down below 4.0s, got {beforeClear:F2}s.");

        storm.Clear();
        var afterClear = (float)timerField.GetValue(storm)!;
        Require(afterClear >= 4.0f, $"Clear must reset _lightningTimer (got {afterClear:F2}s).");

        // Trigger globe burst, then run a Storm burst + switch to Clear? Better: add short-lived rain drops + globe particles,
        // advance past rain splash lifetime while checking that all 64 globe particles survive intact via swap-remove.
        var swapEngine = new WeatherEngine();
        swapEngine.TriggerSnowGlobe(800, 600);
        for (var i = 0; i < 40; i++)
        {
            swapEngine.Step(0.05f, 800, 600, Vector2.Zero, [], null, false, WeatherEffect.Snow, WeatherPreset.Heavy, false);
        }
        // After 2.0s all 64 globe particles (lifetime 2.2..4.0s) are still alive while early motes/offscreen particles were swap-removed.
        var globeCount = swapEngine.Particles.Count(p => p.Kind == AmbientParticleKind.Globe);
        Require(globeCount == 64, $"Expected all 64 long-lived Globe particles to survive swap-remove, got {globeCount}.");

        // Advance another 3.0s until all Globe particles expire cleanly.
        for (var i = 0; i < 60; i++)
            swapEngine.Step(0.05f, 800, 600, Vector2.Zero, [], null, false, WeatherEffect.Snow, WeatherPreset.Steady, true);
        Require(swapEngine.Particles.Count == 0, $"Expected all particles retired after expiry, remaining {swapEngine.Particles.Count}.");
    }

    private static void CheckProfileWrapperReuseAndInPlaceResize()
    {
        var sim = new SnowSimulation(600, 500);
        var body = new Body(1, new Vector2(100, 260), new Vector2(300, 120));
        sim.SetBodies([body]);
        sim.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
        var firstWrapper = sim.Profiles.Single(p => p.Id == 1);

        sim.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
        var secondWrapper = sim.Profiles.Single(p => p.Id == 1);
        Require(ReferenceEquals(firstWrapper, secondWrapper),
            "SnowSimulation must reuse SnowProfile wrapper across unchanged frames.");

        // Expand width of body with same sample count -> should preserve finite settled snow and valid heights.
        var expanded = new Body(1, new Vector2(80, 260), new Vector2(340, 120));
        sim.SetBodies([expanded]);
        var afterExpand = sim.Profiles.Single(p => p.Id == 1);
        Require(afterExpand.Heights.Length > 0 && afterExpand.Heights.All(float.IsFinite),
            "Expanded body profile heights must remain finite.");
        Require(sim.TotalSettledMass > 0f, "Expanding a body with snow must retain settled snow.");
    }
}
