using System.Numerics;
using Frostsill.Core;

var cases = new (string Name, Action Run)[]
{
    ("snowfall collects on the upper surface without passing through windows", SnowfallStopsAtFirstSurface),
    ("a moving window hands overlapping snow to the window beneath it", MovingWindowTransfersOverlap),
    ("a newly opened window removes only the snow it covers", NewWindowRemovesCoveredMass),
    ("wind shadow blocks snowfall but shovel placement remains available", WindShadowDoesNotBlockSweeping),
    ("decorations accept falling snow as physical surfaces", DecorationsCatchSnow),
    ("snow from a closed support falls onto the lower exposed window", ClosedSupportSnowFallsDown),
    ("long-lived stacked windows release one finite, distributed cap", StackedWindowClosuresStop),
    ("wind and geometry refresh do not keep a closed window stream alive", WindowSnowLandsOnceWithWind),
    ("a stationary shovel does not pump snow into a column", StationaryShovelDoesNotPumpSnow),
    ("opening and closing windows in other weather does not create snow", SnowlessGeometryDoesNotSeedSnow),
    ("over-app flakes cross windows and settle at the bottom of the screen", FlakesCanPassOverApps),
    ("moving windows push covered snow toward either leading side", MovingWindowPushesBothWays),
    ("loose snow rebounds from a window wall on its entry side", ParcelReboundsFromRightWall),
    ("the snow cap continues falling after a surface reaches its limit", SnowfallContinuesAtCapacity),
    ("large synthetic decoration IDs retain a varied cap silhouette", LargeDecorationIdsKeepLobes),
    ("loose snow remains represented while in flight", PushedSnowKeepsVisibleMass),
    ("oversized rounded body corners remain safe and consistent", OversizedBodyCornersAreClamped),
    ("snowfall and settling remain consistent across 120, 60, and 30 fps", FrameRateParityAcross120And60And30Fps),
    ("slow glove drag under 0.5 DIP per frame still sweeps at 120 fps", SlowGloveSweepAccumulatesAt120Fps),
    ("loose snow keeps cached cells on skipped 120 fps subframes", LooseSnowSkippedFramePreservesRenderView),
    ("clear removes both settled and loose snow", ClearRemovesSettledAndLooseSnow),
    ("non-finite and invalid inputs never corrupt simulation state", NonFiniteAndInvalidInputsAreIgnored),
    ("body count is capped at 512 supports plus the floor", MaximumBodiesLimitIsEnforced),
    ("reduced motion suppresses falling flakes while keeping drifts finite", ReducedMotionHaltsFlakesAndAllowsDrift),
    ("flake budgets and depth parallax match lush visual targets", FlakeCountsAndDepthParallaxMatchMacOS),
    ("initial dusting appears on sky-exposed surfaces only and never re-dusts after clear", InitialDustingAppearsOnExposedSurfacesOnly),
    ("all 10 weather effects produce valid finite particles and states", AllWeatherEffectsProduceFiniteState),
    ("clear weather melts settled and loose snow to zero", ClearWeatherMeltsSettledAndLooseSnow),
    ("weather presets scale snowfall mapping and particle density", WeatherPresetsScaleDensityAndSnowfall),
    ("storm lightning generates jagged bolts, flash intensity, and thunder cue", StormLightningAndThunderCue),
    ("window shake reversals shed snow and emit whoosh", WindowShakeShedsSnowAndEmitsWhoosh),
    ("pointer shake and explicit trigger launch snow-globe burst with sparkle", PointerShakeAndExplicitSnowGlobeBurst),
    ("snow plough traverses a ledge, carves snow, and emits motor/crunch cues", SnowPloughTraversesLedgeAndCarvesSnow),
    ("a rolled snowball grows on snow, is thrown or put down, and bursts into powder", SnowballRollingReleaseAndBurst),
    ("a snowball can be started at the top, middle or bottom of shallow and deep snow", SnowballStartsAnywhereInDeepSnow),
    ("a burst snowball returns its snow to the ground within the depth limit", BurstSnowReturnsToTheGround),
    ("depositSnow false deposits no snow and Clear mode stays melted at zero", DepositSnowFalseAndClearStayZero),
};

foreach (var test in cases)
{
    test.Run();
    Console.WriteLine($"PASS {test.Name}");
}

WeatherChecks.Run();
CoreFixChecks.Run();
GroundSnowChecks.Run();

static void SnowfallStopsAtFirstSurface()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[]
    {
        new Body(1, Vector2.Zero, new Vector2(600, 150)),
        new Body(2, new Vector2(0, 250), new Vector2(600, 220)),
    });
    Advance(snow, 900);
    var upper = Profile(snow, 1);
    var lower = Profile(snow, 2);
    Check(upper.Heights.Max() > 1, "The exposed top window should collect snow.");
    Check(lower.Heights.Max() < 0.001f, "The covered lower window must stay clear.");
}

static void MovingWindowTransfersOverlap()
{
    var snow = new SnowSimulation(600, 500);
    var upper = new Body(1, new Vector2(0, 200), new Vector2(600, 190));
    var lower = new Body(2, new Vector2(0, 300), new Vector2(600, 190));
    snow.SetBodies(new[] { upper, lower });
    Advance(snow, 900);
    Check(Profile(snow, 1).Heights.Max() > 1, "The upper window needs a pile before moving.");
    snow.SetBodies(new[] { upper with { Position = new Vector2(0, 310) }, lower });
    Check(Profile(snow, 2).Heights.Max() > 0.1f, "Snow crossing the lower window's top should transfer onto it.");
}

static void NewWindowRemovesCoveredMass()
{
    var snow = new SnowSimulation(600, 500);
    var original = new Body(1, new Vector2(0, 250), new Vector2(600, 200));
    snow.SetBodies(new[] { original });
    Advance(snow, 900);
    var before = Profile(snow, 1);
    var coveredBefore = At(before, 140);
    var clearBefore = At(before, 420);
    Check(coveredBefore > 1 && clearBefore > 1, "The source cap should have snow on both sides.");
    snow.SetBodies(new[]
    {
        original,
        new Body(2, new Vector2(80, 220), new Vector2(140, 260)),
    });
    var after = Profile(snow, 1);
    Check(At(after, 140) < 0.001f, "Snow covered by the new window should be removed.");
    Check(MathF.Abs(At(after, 420) - clearBefore) < 0.05f, "Snow outside the new window must remain.");
}

static void WindShadowDoesNotBlockSweeping()
{
    var snow = new SnowSimulation(700, 500);
    snow.SetBodies(new[]
    {
        new Body(1, new Vector2(80, 260), new Vector2(600, 180)),
        new Body(2, new Vector2(320, 220), new Vector2(110, 30), BodyKind.Window, 0),
    });
    Advance(snow, 900);
    var profile = Profile(snow, 1);
    var before = At(profile, 460);
    Check(before > 1, "The downwind sample must initially have a snow pile.");
    var worldX = profile.X + 460;
    snow.Step(0.05f, Snowfall.Flurry, new Vector2(1, 0), null, SnowTool.Glove, false);
    Check(MathF.Abs(At(Profile(snow, 1), 460) - before) < 0.05f,
        "Changing wind must not eject existing snow from its shadow.");
    snow.Step(0.05f, Snowfall.Flurry, new Vector2(1, 0), new Vector2(worldX, profile.Y - before * 0.5f), SnowTool.Shovel, false);
    Check(At(Profile(snow, 1), 460) < before, "The shovel must still remove snow from a wind shadow.");
    Check(snow.TotalLooseMass > 0, "Swept snow must remain in the moving material field.");
    Check(snow.LooseCells.Count > 0 && snow.LooseCells.Count <= 4096 && snow.LooseCellPitch > 0,
        "Loose snow must remain visible in a bounded connected render grid.");
}

static void DecorationsCatchSnow()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[]
    {
        new Body(91, new Vector2(120, 320), new Vector2(360, 80), BodyKind.Decoration, 0),
    });
    Advance(snow, 900);
    Check(Profile(snow, 91).Heights.Max() > 1, "A decoration collider should accumulate snowfall.");
}

static void ClosedSupportSnowFallsDown()
{
    var snow = new SnowSimulation(600, 500);
    var upper = new Body(1, new Vector2(0, 160), new Vector2(600, 120));
    var lower = new Body(2, new Vector2(0, 310), new Vector2(600, 150));
    snow.SetBodies(new[] { upper, lower });
    Advance(snow, 900);
    var carriedMass = Profile(snow, 1).Heights.Sum() * Profile(snow, 1).Spacing;
    Check(carriedMass > 100, "The upper support should have substantial settled snow.");
    snow.SetBodies(new[] { lower });
    Check(snow.TotalLooseMass > carriedMass * 0.99f, "Closing the support should release its snow into gravity.");
    Advance(snow, 160);
    Check(Profile(snow, 2).Heights.Max() > 1, "Released snow should settle on the newly exposed lower window.");
}

static void StackedWindowClosuresStop()
{
    const int width = 1280, height = 720;
    var snow = new SnowSimulation(width, height);
    var windows = Enumerable.Range(1, 8)
        .Select(i => new Body(i, Vector2.Zero, new Vector2(width, height - 48)))
        .ToList();
    var taskbar = new Body(1000, new Vector2(0, height - 48), new Vector2(width, 48), BodyKind.Taskbar, 0);
    windows.Add(taskbar);
    snow.SetBodies(windows);
    // One minute of heavy snow, with all eight maximized windows stacked at Y=0.
    for (int i = 0; i < 1200; i++)
        snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
    while (windows.Count > 2)
    {
        windows.RemoveAt(0);
        snow.SetBodies(windows);
        for (int i = 0; i < 4; i++)
            snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, true, false);
        Check(snow.TotalLooseMass < 1f, $"Blocked caps created {snow.TotalLooseMass:F1} hidden mass.");
    }
    var cap = Profile(snow, windows[0].Id);
    var mass = cap.Heights.Sum() * cap.Spacing;
    Check(mass > width * 8f, "Expected a fully accumulated cap before the last close.");
    snow.SetBodies([taskbar]);
    Check(Math.Abs(snow.TotalLooseMass - mass) < mass * 0.01f, "Only the last, unblocked cap should fall.");
    Check(snow.LooseCells.Max(c => c.Center.X) - snow.LooseCells.Min(c => c.Center.X) > width * 0.9,
        "Window snow must fall across its original width.");
    for (int i = 0; i < 250; i++)
    {
        snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, true, false);
        if (i == 49) Check(snow.LooseCells.All(c => c.Center.Y > 180), "A second column is still pouring from the top.");
        if (i >= 99) Check(snow.TotalLooseMass == 0 && snow.LooseCells.Count == 0 && snow.ActiveLooseCellCount == 0,
            "No overflow or delayed stream should remain after the cap lands.");
    }
    Check(snow.TotalSettledMass > mass * 0.9f && Profile(snow, taskbar.Id).Heights.Max() <= 13.01f,
        "The taskbar should hold the fallen snow up to its height limit.");
}

static void WindowSnowLandsOnceWithWind()
{
    var snow = new SnowSimulation(800, 600);
    var upper = new Body(1, new Vector2(140, 90), new Vector2(510, 240));
    var lower = new Body(2, new Vector2(0, 410), new Vector2(800, 180));
    var wind = new Vector2(0.75f, 0);
    snow.SetBodies([upper, lower]);
    for (int i = 0; i < 1500; i++)
        snow.Step(0.05f, Snowfall.Flurry, wind, null, SnowTool.Glove, true);
    var before = snow.TotalSettledMass;
    snow.SetBodies([lower]);
    Check(snow.ActiveLooseCellCount > 0, "Wind should not delete falling window snow.");
    for (int i = 0; i < 140; i++)
    {
        if (i % 3 == 0) snow.SetBodies([lower]);
        snow.Step(0.05f, Snowfall.Flurry, wind, null, SnowTool.Glove, true, false);
    }
    Check(snow.TotalLooseMass == 0f && snow.ActiveLooseCellCount == 0, "Wind kept an endless stream active.");
    Check(Math.Abs(snow.TotalSettledMass - before) < before * 0.01f,
        $"The available lower cap must catch the snow (before {before:F2}, after {snow.TotalSettledMass:F2}).");
}

static void StationaryShovelDoesNotPumpSnow()
{
    var snow = new SnowSimulation(600, 400);
    var support = new Body(1, new Vector2(50, 140), new Vector2(500, 120));
    var resting = new Vector2(300, 136);
    snow.SetBodies([support]);
    snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, resting, SnowTool.Shovel, true);
    Check(snow.TotalLooseMass > 0, "First shovel placement must still work.");
    for (int i = 0; i < 500; i++)
        snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, resting, SnowTool.Shovel, true);
    Check(At(Profile(snow, 1), 250) > 1f && snow.TotalLooseMass == 0, "An idle pointer must not be a recurring snow source.");
}

static void SnowlessGeometryDoesNotSeedSnow()
{
    var snow = new SnowSimulation(800, 600, depositSnow: false);
    var body = new Body(1, new Vector2(140, 160), new Vector2(400, 220));
    snow.SetBodies([body]);
    Check(snow.TotalSettledMass == 0, "Starting in another effect seeded snow.");
    for (int i = 0; i < 50; i++)
    {
        snow.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, true, false);
        snow.SetBodies([body with { Id = i + 2 }]);
        Check(snow.TotalSettledMass + snow.TotalLooseMass == 0, "Changing windows created snow in another weather mode.");
    }
    snow.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, true, true);
    Check(snow.TotalSettledMass > 0, "Snow must start collecting again when selected.");
    snow.Clear();
    snow.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, true, false);
    snow.SetBodies([body]);
    Check(snow.TotalSettledMass + snow.TotalLooseMass == 0, "Turning off snowfall allowed fresh caps on newly opened windows.");
}

static void FlakesCanPassOverApps()
{
    var snow = new SnowSimulation(720, 420);
    var body = new Body(1, Vector2.Zero, new Vector2(720, 420), BodyKind.Window, 0);
    snow.SetBodies([body]);
    snow.Clear();
    void Step(bool over) => snow.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove,
        reducedMotion: false, flakesOverWindows: over);
    Step(false);
    Check(snow.Flakes.All(f => !body.Contains(f.Position)), "Desktop flakes should not be inside a window.");
    Step(true);
    Check(snow.Flakes.Count(f => f.Position.Y > 150 && f.Position.Y < 320) > 40,
        "Enabling over-app weather should immediately distribute flakes across a maximized window.");
    var inside = snow.Flakes.ToList().FindIndex(f => f.Position.Y > 150 && f.Position.Y < 320);
    var start = snow.Flakes[inside].Position;
    Step(true);
    Check(snow.Flakes[inside].Position.Y > start.Y, "Over-app flakes should fall through the window.");
    for (int i = 0; i < 500; i++) Step(true);
    Check(Profile(snow, 1).Heights.Max() > 1 && Profile(snow, long.MinValue).Heights.Min() > 1,
        "Over-app snow must settle on the window and in front of it at the bottom of the screen.");
    Step(false);
    Check(snow.Flakes.All(f => !body.Contains(f.Position)), "Disabling over-app weather should immediately mask the window.");
    snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, true, true, true);
    Check(snow.Flakes.Count == 0, "Reduced motion should still suppress over-app flakes.");
}

static void MovingWindowPushesBothWays()
{
    AssertLeadingPush(700, 100, expectRight: false);
    AssertLeadingPush(-180, 340, expectRight: true);
}

static void AssertLeadingPush(float startingX, float targetX, bool expectRight)
{
    var snow = new SnowSimulation(600, 500);
    var support = new Body(1, new Vector2(0, 300), new Vector2(600, 180));
    snow.SetBodies(new[] { support });
    Advance(snow, 900);
    Check(Profile(snow, 1).Heights.Max() > 1, "The stationary support should hold snow before the window arrives.");

    var oldWindow = new Body(2, new Vector2(startingX, 240), new Vector2(120, 120));
    var movedWindow = oldWindow with { Position = new Vector2(targetX, 240) };
    snow.SetBodies(new[] { support, oldWindow });
    snow.SetBodies(new[] { support, movedWindow });
    Check(snow.TotalLooseMass > 0, "The moving window should dislodge snow it sweeps through.");
    if (expectRight)
        Check(snow.LooseCells.Any(cell => cell.Center.X > targetX + movedWindow.Size.X),
            "Rightward motion should push snow beyond the right boundary.");
    else
        Check(snow.LooseCells.Any(cell => cell.Center.X < targetX),
            "Leftward motion should push snow beyond the left boundary.");
}

static void ParcelReboundsFromRightWall()
{
    var snow = new SnowSimulation(600, 500);
    var support = new Body(1, new Vector2(0, 300), new Vector2(600, 180));
    var wall = new Body(2, new Vector2(240, 260), new Vector2(105, 45), BodyKind.Window, 0);
    snow.SetBodies(new[] { support, wall });
    Advance(snow, 900);

    var oldMover = new Body(3, new Vector2(800, 240), new Vector2(120, 120));
    var newMover = oldMover with { Position = new Vector2(350, 240) };
    snow.SetBodies(new[] { support, wall, oldMover });
    snow.SetBodies(new[] { support, wall, newMover });
    Check(snow.LooseCells.Count > 0 && snow.LooseCells.Min(cell => cell.Center.X) < newMover.Left,
        "The leftward-moving window should eject material toward the nearby wall.");

    // Check the rebound while the snow is in flight. A one-second snapshot would now
    // miss the rebound because the narrow pile has already settled by then.
    Advance(snow, 5);
    Check(snow.LooseCells.Count > 0 && snow.LooseCells.All(cell => cell.Center.X > wall.Right),
        "Material arriving from the wall's right side should rebound to that side.");
    Advance(snow, 15);
    Check(snow.ActiveLooseCellCount == 0, "Snow squeezed between supports must settle instead of jamming forever.");
}

static void SnowfallContinuesAtCapacity()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[] { new Body(1, new Vector2(0, 300), new Vector2(600, 180)) });
    Advance(snow, 2200);
    Check(Profile(snow, 1).Heights.Max() <= 18.01f, "Snow depth remains capped.");
    var flakeCount = snow.Flakes.Count;
    Advance(snow, 40);
    Check(snow.Flakes.Count == flakeCount && flakeCount > 0, "Snowfall particles continue at the cap.");
}

static void LargeDecorationIdsKeepLobes()
{
    var snow = new SnowSimulation(700, 500);
    snow.SetBodies(new[] { new Body(8_000_000_000_000_123, new Vector2(40, 280), new Vector2(620, 100), BodyKind.Decoration, 0) });
    Advance(snow, 900);
    var heights = Profile(snow, 8_000_000_000_000_123).Heights;
    Check(heights.Max() - heights.Min() > 0.25f,
        "A large decoration ID must not erase the spatial variation in the snow cap.");
}

static void PushedSnowKeepsVisibleMass()
{
    var snow = new SnowSimulation(600, 500);
    var support = new Body(1, new Vector2(0, 300), new Vector2(600, 180));
    snow.SetBodies(new[] { support });
    Advance(snow, 900);
    var before = snow.TotalSettledMass;
    snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, new Vector2(300, 280), SnowTool.Shovel, false);
    Check(snow.TotalLooseMass > 0 && snow.LooseCells.Count > 0,
        "Swept mass must have a visible cellular representation while it moves.");
    Check(snow.TotalSettledMass < before,
        "Sweeping should take mass off the profile and move it into the field.");
}

static void OversizedBodyCornersAreClamped()
{
    var body = new Body(99, Vector2.Zero, new Vector2(8, 8), BodyKind.Decoration, 100);
    Check(body.Contains(new Vector2(4, 4)), "A tiny body should contain its center after radius clamping.");
    Check(!body.Contains(new Vector2(8, 8)), "The clamped rounded hit box should not include the distant corner.");
}

static void FrameRateParityAcross120And60And30Fps()
{
    var settled = new float[3];
    var rates = new[] { 30, 60, 120 };
    for (var i = 0; i < rates.Length; i++)
    {
        var snow = new SnowSimulation(600, 500);
        snow.SetBodies(new[] { new Body(1, new Vector2(80, 280), new Vector2(440, 160)) });
        var fps = rates[i];
        var dt = 1f / fps;
        for (var frame = 0; frame < fps * 4; frame++)
            snow.Step(dt, Snowfall.Flurry, new Vector2(0.25f, 0), null, SnowTool.Glove, false);
        settled[i] = snow.TotalSettledMass;
        Check(float.IsFinite(settled[i]) && settled[i] > 100, $"Expected finite snow accumulation at {fps} fps.");
    }
    var reference = settled[0];
    Check(MathF.Abs(settled[1] - reference) / reference < 0.15f, "60 fps accumulation should match 30 fps within 15%.");
    Check(MathF.Abs(settled[2] - reference) / reference < 0.15f, "120 fps accumulation should match 30 fps within 15%.");
}

static void SlowGloveSweepAccumulatesAt120Fps()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[] { new Body(1, new Vector2(60, 300), new Vector2(480, 160)) });
    Advance(snow, 900);
    var profile = Profile(snow, 1);
    var sampleX = 240f;
    var y = profile.Y - At(profile, sampleX) * 0.5f;
    var before = snow.TotalSettledMass;
    // 0.25 DIP/frame (30 DIP/s at 120 fps) stays below the 0.5 DIP threshold on single frames.
    for (var frame = 0; frame < 80; frame++)
        snow.Step(1f / 120f, Snowfall.Flurry, Vector2.Zero, new Vector2(profile.X + sampleX + frame * 0.25f, y), SnowTool.Glove, false);
    Check(snow.TotalSettledMass < before, $"Accumulated slow Glove motion at 120 fps must sweep settled snow (before={before:F1}, after={snow.TotalSettledMass:F1}, loose={snow.TotalLooseMass:F1}).");
    Check(snow.TotalLooseMass > 0, "Swept snow from a slow 120 fps Glove drag must enter the loose field.");
}

static void LooseSnowSkippedFramePreservesRenderView()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[] { new Body(1, new Vector2(60, 300), new Vector2(480, 160)) });
    Advance(snow, 900);
    var profile = Profile(snow, 1);
    snow.Step(1f / 120f, Snowfall.Flurry, Vector2.Zero, new Vector2(300, profile.Y - 4), SnowTool.Shovel, false);
    Check(snow.LooseCells.Count > 0, "Shovel sweep should populate loose cells.");
    // Frame 2 accumulates 1/120 + 1/120 = 1/60s and runs one cellular substep, resetting the accumulator.
    snow.Step(1f / 120f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, false);
    var snapshot = snow.LooseCells.ToArray();
    Check(snapshot.Length > 0, "Cellular substep should leave active loose cells in the render view.");
    // Frame 3 accumulates only 1/120s (< 1/60s), so it skips the substep and must retain the cached view.
    snow.Step(1f / 120f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, false);
    Check(snow.LooseCells.SequenceEqual(snapshot), "Skipped 120 fps subframe should retain the cached loose-cell view.");
}

static void ClearRemovesSettledAndLooseSnow()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[] { new Body(1, new Vector2(60, 300), new Vector2(480, 160)) });
    Advance(snow, 900);
    var profile = Profile(snow, 1);
    snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, new Vector2(300, profile.Y - 4), SnowTool.Shovel, false);
    Check(snow.TotalSettledMass > 0 && snow.TotalLooseMass > 0, "Precondition: settled and loose snow should exist.");
    snow.Clear();
    Check(snow.TotalSettledMass == 0, "Clear must zero settled mass.");
    Check(snow.TotalLooseMass == 0, "Clear must zero loose mass.");
    Check(snow.LooseCells.Count == 0, "Clear must empty loose cells.");
    Check(snow.Profiles.All(p => p.Heights.All(h => h == 0)), "Clear must zero all profile heights.");
}

static void NonFiniteAndInvalidInputsAreIgnored()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[]
    {
        new Body(1, new Vector2(40, 280), new Vector2(300, 120)),
        new Body(1, new Vector2(100, 280), new Vector2(300, 120)), // duplicate ID
        new Body(2, new Vector2(float.NaN, 100), new Vector2(120, 120)),
        new Body(3, new Vector2(10, 10), new Vector2(4, 120)), // below min size
        new Body(4, new Vector2(100000, 10), new Vector2(120, 120)), // outside bounds
    });
    Check(snow.Profiles.Count == 2, "Only the single valid body plus the floor should remain.");
    foreach (var badDt in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0f, -0.05f })
        snow.Step(badDt, Snowfall.Flurry, new Vector2(float.NaN, float.PositiveInfinity), new Vector2(float.NaN, 10), SnowTool.Shovel, false);
    snow.Step(0.05f, Snowfall.Flurry, new Vector2(float.NaN, float.NegativeInfinity), new Vector2(float.PositiveInfinity, 0), SnowTool.Shovel, false);
    snow.Step(0.05f, Snowfall.Flurry, new Vector2(0.5f, 0), null, SnowTool.Glove, false);
    Check(float.IsFinite(snow.TotalSettledMass) && float.IsFinite(snow.TotalLooseMass), "Totals must stay finite.");
    Check(snow.Profiles.All(p => p.Heights.All(float.IsFinite)), "Heights must stay finite.");
    Check(snow.Flakes.All(f => float.IsFinite(f.Position.X) && float.IsFinite(f.Position.Y)), "Flakes must stay finite.");
    Check(snow.LooseCells.All(c => float.IsFinite(c.Center.X) && float.IsFinite(c.Center.Y) && float.IsFinite(c.Fill)), "Loose cells must stay finite.");
}

static void MaximumBodiesLimitIsEnforced()
{
    var snow = new SnowSimulation(800, 600);
    var bodies = Enumerable.Range(1, 600)
        .Select(i => new Body(i, new Vector2((i % 30) * 20, (i / 30) * 20), new Vector2(16, 16)))
        .ToArray();
    snow.SetBodies(bodies);
    Check(snow.Profiles.Count == 513, $"Expected 512 bodies plus 1 floor (513), got {snow.Profiles.Count}.");
}

static void ReducedMotionHaltsFlakesAndAllowsDrift()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[] { new Body(1, new Vector2(60, 280), new Vector2(480, 140)) });
    for (var i = 0; i < 60; i++)
        snow.Step(1f / 15f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
    Check(snow.Flakes.Count == 0, "Reduced motion must not spawn decorative falling flakes.");
    Check(float.IsFinite(snow.TotalSettledMass) && snow.TotalSettledMass > 0, "Reduced motion keeps quiet drifts forming.");
}

static void FlakeCountsAndDepthParallaxMatchMacOS()
{
    var snow = new SnowSimulation(1200, 2000);
    snow.Step(1f / 60f, Snowfall.Light, Vector2.Zero, null, SnowTool.Glove, false);
    Check(snow.Flakes.Count == 112, $"Expected 112 Light flakes, got {snow.Flakes.Count}.");
    snow.Step(1f / 60f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, false);
    Check(snow.Flakes.Count == 224, $"Expected 224 Steady flakes, got {snow.Flakes.Count}.");
    snow.Step(1f / 60f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, false);
    Check(snow.Flakes.Count == 350, $"Expected 350 Flurry flakes, got {snow.Flakes.Count}.");

    var before = snow.Flakes.ToArray();
    Check(before.All(f => f.Radius is >= 0.8f and <= 3.4f && f.Opacity is >= 0.30f and <= 0.92f),
        "All flakes must lie inside depth-mapped radius and opacity ranges.");
    Check(before.Any(f => f.Radius < 1.2f) && before.Any(f => f.Radius >= 2.2f),
        "Flakes must include both distant fine snow and large foreground bokeh snow.");

    snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, false);
    var after = snow.Flakes.ToArray();
    var nearSpeeds = new List<float>();
    var farSpeeds = new List<float>();
    for (var i = 0; i < before.Length; i++)
    {
        if (before[i].Position.Y > 1800 || after[i].Position.Y < before[i].Position.Y) continue;
        var dy = after[i].Position.Y - before[i].Position.Y;
        if (before[i].Radius >= 2.2f) nearSpeeds.Add(dy);
        else if (before[i].Radius <= 1.2f) farSpeeds.Add(dy);
    }
    Check(nearSpeeds.Count > 5 && farSpeeds.Count > 5, "Need sufficient foreground and background samples.");
    Check(nearSpeeds.Average() > farSpeeds.Average() * 1.5f,
        $"Foreground flakes should fall faster than distant ones (near={nearSpeeds.Average():F3}, far={farSpeeds.Average():F3}).");
}

static void InitialDustingAppearsOnExposedSurfacesOnly()
{
    var snow = new SnowSimulation(600, 500);
    snow.SetBodies(new[]
    {
        new Body(1, Vector2.Zero, new Vector2(600, 150)),
        new Body(2, new Vector2(0, 260), new Vector2(600, 200)),
    });
    var upper = Profile(snow, 1);
    var lower = Profile(snow, 2);
    Check(upper.Heights.Max() >= 1.5f && upper.Heights.Max() <= 3.5f,
        $"Expected immediate natural dusting on exposed top window, got max {upper.Heights.Max():F2}.");
    Check(upper.Heights.Max() - upper.Heights.Min() > 0.25f,
        "Initial dusting should be organic and tapered, not a flat uniform bar.");
    Check(lower.Heights.Max() < 0.001f,
        "Covered lower window must stay completely clear (0.000) during initial dusting.");

    snow.Clear();
    snow.Step(0.05f, Snowfall.Light, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true);
    Check(Profile(snow, 1).Heights.Max() < 0.2f,
        "Clear must not re-apply the initial dusting on subsequent steps.");
}

static void AllWeatherEffectsProduceFiniteState()
{
    var bodies = new[] { new Body(1, new Vector2(120, 320), new Vector2(460, 160)) };
    foreach (var effect in Enum.GetValues<WeatherEffect>())
    {
        var engine = new WeatherEngine();
        var sawKind = new HashSet<AmbientParticleKind>();
        var frames = effect == WeatherEffect.Meteors ? 220 : 120;
        for (var i = 0; i < frames; i++)
        {
            engine.Step(0.05f, 800, 600, new Vector2(0.3f, 0.1f), bodies, null, false, effect, WeatherPreset.Steady, false);
            foreach (var p in engine.Particles)
            {
                Check(float.IsFinite(p.Position.X) && float.IsFinite(p.Position.Y) &&
                      float.IsFinite(p.Velocity.X) && float.IsFinite(p.Velocity.Y) &&
                      float.IsFinite(p.Size) && float.IsFinite(p.Alpha) && float.IsFinite(p.Rotation),
                    $"Non-finite particle emitted in {effect}.");
                sawKind.Add(p.Kind);
            }
        }
        var expected = effect switch
        {
            WeatherEffect.Snow => AmbientParticleKind.Clump,
            WeatherEffect.Rain => AmbientParticleKind.Drop,
            WeatherEffect.Storm => AmbientParticleKind.Drop,
            WeatherEffect.Leaves => AmbientParticleKind.Leaf,
            WeatherEffect.Petals => AmbientParticleKind.Petal,
            WeatherEffect.Fireflies => AmbientParticleKind.Firefly,
            WeatherEffect.Meteors => AmbientParticleKind.Meteor,
            WeatherEffect.Mist => AmbientParticleKind.Mist,
            WeatherEffect.Cloud => AmbientParticleKind.Cloud,
            _ => (AmbientParticleKind?)null
        };
        if (expected is { } kind)
            Check(sawKind.Contains(kind), $"Expected {kind} particles during {effect}.");
        if (effect == WeatherEffect.Rain)
            Check(sawKind.Contains(AmbientParticleKind.Splash), "Raindrops should splash on bodies or floor.");
    }
}

static void ClearWeatherMeltsSettledAndLooseSnow()
{
    var snow = new SnowSimulation(600, 500);
    var body = new Body(1, new Vector2(60, 260), new Vector2(480, 160));
    snow.SetBodies(new[] { body });
    Advance(snow, 300);
    var profile = Profile(snow, 1);
    snow.Step(0.05f, Snowfall.Flurry, Vector2.Zero, new Vector2(280, profile.Y - 3), SnowTool.Shovel, false);
    Check(snow.TotalSettledMass > 100 && snow.TotalLooseMass > 0, "Precondition: settled and loose snow must exist.");
    var engine = new WeatherEngine();
    for (var i = 0; i < 200; i++)
        engine.Step(0.05f, 600, 500, Vector2.Zero, new[] { body }, null, false, WeatherEffect.Clear, WeatherPreset.Steady, false, false, snow);
    Check(snow.TotalSettledMass < 0.001f, $"Expected Clear to melt settled snow, remaining {snow.TotalSettledMass:F2}.");
    Check(snow.TotalLooseMass < 0.001f, $"Expected Clear to melt loose snow, remaining {snow.TotalLooseMass:F2}.");
}

static void WeatherPresetsScaleDensityAndSnowfall()
{
    Check(WeatherEngine.ToSnowfall(WeatherPreset.Gentle) == Snowfall.Light, "Gentle maps to Snowfall.Light.");
    Check(WeatherEngine.ToSnowfall(WeatherPreset.Steady) == Snowfall.Steady, "Steady maps to Snowfall.Steady.");
    Check(WeatherEngine.ToSnowfall(WeatherPreset.Heavy) == Snowfall.Flurry, "Heavy maps to Snowfall.Flurry.");
    Check(WeatherEngine.DensityScale(WeatherPreset.Gentle) < WeatherEngine.DensityScale(WeatherPreset.Steady) &&
          WeatherEngine.DensityScale(WeatherPreset.Steady) < WeatherEngine.DensityScale(WeatherPreset.Heavy),
        "Preset densities must strictly increase from Gentle to Steady to Heavy.");

    var counts = new int[3];
    var presets = new[] { WeatherPreset.Gentle, WeatherPreset.Steady, WeatherPreset.Heavy };
    for (var i = 0; i < presets.Length; i++)
    {
        var engine = new WeatherEngine();
        for (var f = 0; f < 30; f++)
            engine.Step(0.03f, 800, 600, Vector2.Zero, Array.Empty<Body>(), null, false, WeatherEffect.Leaves, presets[i], false);
        counts[i] = engine.Particles.Count;
    }
    Check(counts[0] < counts[1] && counts[1] < counts[2],
        $"Expected particle counts Gentle < Steady < Heavy, got {counts[0]}/{counts[1]}/{counts[2]}.");
}

static void StormLightningAndThunderCue()
{
    var engine = new WeatherEngine();
    var cues = new List<WeatherAudioCue>();
    var sawBolt = false;
    var sawFlash = false;
    for (var i = 0; i < 220; i++)
    {
        engine.Step(0.05f, 1000, 700, new Vector2(0.5f, 0.2f), Array.Empty<Body>(), null, false, WeatherEffect.Storm, WeatherPreset.Heavy, false);
        if (engine.LightningBolts.Count > 0)
        {
            sawBolt = true;
            Check(engine.LightningBolts[0].Points.Count >= 4, "Lightning bolt must contain jagged segments.");
        }
        if (engine.FlashIntensity > 0.2f) sawFlash = true;
        engine.DrainAudioCues(cues);
    }
    Check(sawBolt && sawFlash, "Storm must generate jagged lightning bolts and sky flash.");
    Check(cues.Contains(WeatherAudioCue.Thunder), "Storm lightning must emit Thunder audio cue.");

    engine.TriggerLightning(1000, 700);
    Check(engine.LightningBolts.Count > 0 && engine.FlashIntensity >= 0.8f, "Explicit TriggerLightning must spawn bolt + flash.");
}

static void WindowShakeShedsSnowAndEmitsWhoosh()
{
    var snow = new SnowSimulation(800, 600);
    var body = new Body(7, new Vector2(200, 220), new Vector2(360, 140), BodyKind.Window);
    snow.SetBodies(new[] { body });
    Advance(snow, 300);
    var beforeWindow = Profile(snow, 7).Heights.Sum() * Profile(snow, 7).Spacing;
    Check(beforeWindow > 200, "Precondition: window needs substantial snow cap.");

    var engine = new WeatherEngine();
    var cues = new List<WeatherAudioCue>();
    var offsets = new[] { 0f, 48f, -48f, 48f, -48f };
    foreach (var dx in offsets)
    {
        var moved = body with { Position = new Vector2(body.Position.X + dx, body.Position.Y) };
        engine.Step(0.05f, 800, 600, Vector2.Zero, new[] { moved }, null, false, WeatherEffect.Snow, WeatherPreset.Steady, false, false, snow);
    }
    engine.DrainAudioCues(cues);
    var afterWindow = Profile(snow, 7).Heights.Sum() * Profile(snow, 7).Spacing;
    Check(afterWindow < beforeWindow * 0.35f, $"Window shake should shed most of its snow cap (before={beforeWindow:F1}, after={afterWindow:F1}).");
    Check(snow.TotalLooseMass > 100, "Shed snow must enter the loose-snow field.");
    Check(engine.Particles.Any(p => p.Kind is AmbientParticleKind.Powder or AmbientParticleKind.Crumb),
        "Window shake should spawn powder/crumb particles.");
    Check(cues.Contains(WeatherAudioCue.Whoosh), "Window shake must emit Whoosh audio cue.");
}

static void PointerShakeAndExplicitSnowGlobeBurst()
{
    var engine = new WeatherEngine();
    var cues = new List<WeatherAudioCue>();
    var xs = new[] { 300f, 360f, 290f, 360f, 290f };
    foreach (var x in xs)
        engine.Step(0.05f, 800, 600, Vector2.Zero, Array.Empty<Body>(), new Vector2(x, 250), false, WeatherEffect.Snow, WeatherPreset.Steady, false, pointerShakeEnabled: true);
    engine.DrainAudioCues(cues);
    Check(engine.Particles.Count(p => p.Kind == AmbientParticleKind.Globe) >= 32,
        "Pointer shake must trigger a swirling snow-globe burst.");
    Check(cues.Contains(WeatherAudioCue.Sparkle), "Snow-globe flurry must emit Sparkle cue.");

    var explicitEngine = new WeatherEngine();
    explicitEngine.TriggerSnowGlobe(800, 600);
    Check(explicitEngine.Particles.Count(p => p.Kind == AmbientParticleKind.Globe) == 64,
        "Explicit TriggerSnowGlobe must spawn 64 Globe particles.");
}

static void SnowPloughTraversesLedgeAndCarvesSnow()
{
    var snow = new SnowSimulation(800, 600);
    var ledge = new Body(11, new Vector2(80, 380), new Vector2(640, 140), BodyKind.Window);
    snow.SetBodies(new[] { ledge });
    Advance(snow, 300);
    var beforeCap = Profile(snow, 11).Heights.Sum() * Profile(snow, 11).Spacing;
    Check(beforeCap > 500, "Precondition: ledge must hold snow before ploughing.");

    var engine = new WeatherEngine();
    var cues = new List<WeatherAudioCue>();
    var sawSmoke = false;
    engine.StartPlough(ledge.Top, ledge.Left, ledge.Right, direction: 1f);
    for (var i = 0; i < 200 && engine.Plough.Active; i++)
    {
        engine.Step(0.05f, 800, 600, Vector2.Zero, new[] { ledge }, null, false, WeatherEffect.Snow, WeatherPreset.Steady, false, false, snow);
        if (engine.Particles.Any(p => p.Kind == AmbientParticleKind.Smoke)) sawSmoke = true;
        engine.DrainAudioCues(cues);
    }
    engine.DrainAudioCues(cues);
    Check(!engine.Plough.Active, "Plough must complete its traverse and deactivate.");
    Check(sawSmoke, "Active plough must emit Smoke exhaust puffs.");
    Check(cues.Contains(WeatherAudioCue.MotorStart) && cues.Contains(WeatherAudioCue.MotorStop) && cues.Contains(WeatherAudioCue.Crunch),
        "Plough pass must emit MotorStart, Crunch, and MotorStop cues.");
    var afterCap = Profile(snow, 11).Heights.Sum() * Profile(snow, 11).Spacing;
    Check(afterCap < beforeCap * 0.2f, $"Plough should carve ledge snow cleanly (before={beforeCap:F1}, after={afterCap:F1}).");
}

static void SnowballRollingReleaseAndBurst()
{
    var snow = new SnowSimulation(800, 600);
    var ground = new Body(2, new Vector2(0, 420), new Vector2(800, 120), BodyKind.Window);
    snow.SetBodies(new[] { ground });
    Advance(snow, 300);

    var engine = new WeatherEngine();
    var cues = new List<WeatherAudioCue>();
    void Roll(float from, int steps, float stride, float height = 4f)
    {
        for (var step = 0; step < steps; step++)
            engine.UpdateSnowballRoll(new Vector2(from + step * stride, ground.Top - height), isDragging: true, snow, 1f / 60f);
    }

    Roll(120, 30, 5f);
    var size = engine.Snowball.Radius;
    Check(engine.Snowball.Active && size >= 11f, "A rolled snowball must grow.");
    Roll(265, 20, 0f);
    engine.UpdateSnowballRoll(null, isDragging: false, snow, 1f / 60f);
    var placed = engine.ConsumeReleasedSnowball();
    Check(placed is { } p && p.Velocity.Length() < 30f && p.Radius >= size && !engine.Snowball.Active,
        "Stopping before letting go must hand over a still snowball.");
    Check(engine.ConsumeReleasedSnowball() is null, "A snowball must be handed over once.");

    Roll(300, 30, 9f);
    engine.UpdateSnowballRoll(null, isDragging: false, snow, 1f / 60f);
    Check(engine.ConsumeReleasedSnowball() is { } t && t.Velocity.X > 400f, "Letting go while moving must keep the speed for a throw.");

    Roll(620, 25, 4f);
    var lifted = engine.Snowball.Radius;
    Roll(620, 30, 4f, height: 260f);
    Check(MathF.Abs(engine.Snowball.Radius - lifted) < 0.01f, "A snowball must not grow in the air.");
    engine.UpdateSnowballRoll(null, isDragging: false, snow, 1f / 60f);
    engine.ConsumeReleasedSnowball();

    engine.UpdateSnowballRoll(new Vector2(300, 60), isDragging: true, snow, 1f / 60f);
    Check(!engine.Snowball.Active, "A snowball must start on snow, not in the air.");
    Roll(120, 2, 1f);
    engine.UpdateSnowballRoll(null, isDragging: false, snow, 1f / 60f);
    Check(engine.ConsumeReleasedSnowball() is null, "A click on snow must not leave a crumb of a snowball behind.");
    engine.DrainAudioCues(cues);
    Check(cues.Contains(WeatherAudioCue.Crunch), "Rolling snow must crunch.");

    engine.BurstSnowball(new Vector2(300, 300), 18f, new Vector2(700, 200));
    Check(engine.Particles.Count is >= 6 and <= 30 && engine.Particles.All(q => float.IsFinite(q.Position.X + q.Velocity.Y)),
        "A burst must make a small cloud of powder.");
    engine.BurstSnowball(new Vector2(float.NaN, 0), 18f, Vector2.Zero);
    Check(engine.Particles.Count <= 30, "An invalid burst must be ignored.");
}

static void SnowballStartsAnywhereInDeepSnow()
{
    foreach (var depth in new[] { 3f, 12f, 40f, 75f })
        foreach (var spot in new[] { 0f, 0.5f, 1f })
        {
            var snow = new SnowSimulation(1600, 1000) { GroundDepthLimit = 80f };
            snow.SetBodies(new[] { new Body(1, new Vector2(0, 952), new Vector2(1600, 48), BodyKind.Taskbar, 0) });
            for (var i = 0; i < 200 && snow.DepthAt(null, 800) < depth; i++)
                for (var x = 0; x <= 1600; x += 50) snow.AddGroundSnow(x, 100, 200);
            var y = 952 - snow.DepthAt(null, 800) * spot;
            var engine = new WeatherEngine();
            for (var step = 0; step < 40; step++)
                engine.UpdateSnowballRoll(new Vector2(700 + step * 4f, y), isDragging: true, snow, 1f / 60f);
            Check(engine.Snowball.Active && engine.Snowball.Radius >= 14f,
                $"Snow {depth} deep, pressed at {spot:P0} of its height, must roll into a ball (radius {engine.Snowball.Radius:F1}).");
            Check(snow.DepthAt(null, 1500) > depth * 0.8f && snow.DepthAt(null, 780) >= 0, "Rolling must only take snow along its path.");
        }
}

static void BurstSnowReturnsToTheGround()
{
    var snow = new SnowSimulation(800, 600) { GroundDepthLimit = 30f };
    snow.SetBodies(new[] { new Body(1, new Vector2(0, 560), new Vector2(800, 40), BodyKind.Taskbar, 0) });
    var before = snow.TotalSettledMass;
    var beside = snow.DepthAt(null, 460);
    var added = snow.AddGroundSnow(400, 40, 500);
    Check(added is > 380 and < 620 && MathF.Abs(snow.TotalSettledMass - before - added) < 1f, $"A burst must return its snow (added={added:F0}).");
    Check(snow.DepthAt(null, 400) > snow.DepthAt(null, 425) && snow.DepthAt(null, 460) == beside,
        $"The heap must be highest where the ball broke ({snow.DepthAt(null, 400):F1}, {snow.DepthAt(null, 425):F1}, {snow.DepthAt(null, 460):F1}).");
    for (var i = 0; i < 40; i++) snow.AddGroundSnow(400, 40, 500);
    Check(snow.DepthAt(null, 400) <= 30.01f, "Bursts must respect the ground depth limit.");
    Check(snow.AddGroundSnow(float.NaN, 40, 500) == 0 && snow.AddGroundSnow(400, 0, 500) == 0, "Invalid heaps must be ignored.");
}

static void DepositSnowFalseAndClearStayZero()
{
    var bodies = new[] { new Body(1, new Vector2(60, 260), new Vector2(480, 160)) };
    var quiet = new SnowSimulation(600, 500);
    quiet.SetBodies(bodies);
    quiet.Clear();
    for (var i = 0; i < 60; i++)
        quiet.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true, depositSnow: false);
    Check(quiet.TotalSettledMass == 0f && quiet.TotalLooseMass == 0f,
        $"depositSnow: false must deposit zero snow (settled={quiet.TotalSettledMass}, loose={quiet.TotalLooseMass}).");

    var clearSim = new SnowSimulation(600, 500);
    clearSim.SetBodies(bodies);
    Advance(clearSim, 240);
    var profile = Profile(clearSim, 1);
    clearSim.Step(0.05f, Snowfall.Flurry, Vector2.Zero, new Vector2(280, profile.Y - 3), SnowTool.Shovel, false);
    Check(clearSim.TotalSettledMass > 100f && clearSim.TotalLooseMass > 0f, "Precondition: settled and loose snow must exist.");

    var weather = new WeatherEngine();
    for (var i = 0; i < 200; i++)
    {
        clearSim.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true, depositSnow: false);
        weather.Step(0.05f, 600, 500, Vector2.Zero, bodies, null, false, WeatherEffect.Clear, WeatherPreset.Steady, false, false, clearSim);
    }
    Check(clearSim.TotalSettledMass == 0f && clearSim.TotalLooseMass == 0f,
        $"Clear + depositSnow: false must melt to zero (settled={clearSim.TotalSettledMass}, loose={clearSim.TotalLooseMass}).");

    for (var i = 0; i < 60; i++)
    {
        clearSim.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true, depositSnow: false);
        weather.Step(0.05f, 600, 500, Vector2.Zero, bodies, null, false, WeatherEffect.Clear, WeatherPreset.Steady, false, false, clearSim);
    }
    Check(clearSim.TotalSettledMass == 0f && clearSim.TotalLooseMass == 0f,
        $"Clear + depositSnow: false must stay at zero (settled={clearSim.TotalSettledMass}, loose={clearSim.TotalLooseMass}).");
}

static void Advance(SnowSimulation simulation, int frames)
{
    for (var i = 0; i < frames; i++) simulation.Step(0.05f, Snowfall.Flurry, Vector2.Zero, null, SnowTool.Glove, false);
}

static SnowProfile Profile(SnowSimulation simulation, long id) => simulation.Profiles.Single(profile => profile.Id == id);

static float At(SnowProfile profile, float x)
{
    var coordinate = x / profile.Spacing;
    var index = Math.Clamp((int)MathF.Floor(coordinate), 0, profile.Heights.Length - 2);
    var fraction = coordinate - index;
    return profile.Heights[index] + (profile.Heights[index + 1] - profile.Heights[index]) * fraction;
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
