using System.Numerics;
using Frostsill.Core;

/// <summary>Where snow settles while apps are open, how deep it gets, and how it is cleared.</summary>
internal static class GroundSnowChecks
{
    private const float Limit = WeatherEngine.GroundMachineHeight;
    private static readonly Body Taskbar = new(9, new Vector2(0, 672), new Vector2(1280, 48), BodyKind.Taskbar, 0);
    private static readonly Body Maximized = new(1, Vector2.Zero, new Vector2(1280, 672), BodyKind.Cover, 0);
    private static readonly Body Small = new(2, new Vector2(300, 200), new Vector2(500, 300));

    public static void Run()
    {
        Case("snow settles above the taskbar in front of a maximized app", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 20);
            Require(Heights(snow, 9).Min() > 2, "Every part of the taskbar must collect snow.");
            Require(snow.Profiles.All(p => p.Id != 1), "A maximized window must not hold snow.");
        });
        Case("minimizing a maximized app drops no bundle of snow", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 60);
            var before = Heights(snow, 9).Sum();
            snow.SetBodies([Taskbar]);
            Require(snow.TotalLooseMass == 0, "Snow fell from a window that should not have held any.");
            Require(MathF.Abs(Heights(snow, 9).Sum() - before) < 1, "Minimizing must leave the taskbar snow alone.");
            snow.SetBodies([Small, Taskbar]);
            Advance(snow, 30);
            var ground = Heights(snow, 9).Sum();
            snow.SetBodies([Small with { Position = Vector2.Zero, Size = Maximized.Size, Kind = BodyKind.Cover, CornerRadius = 0 }, Taskbar]);
            Require(snow.TotalLooseMass == 0 && Heights(snow, 9).Sum() >= ground, "Maximizing must not throw snow around.");
        });
        Case("a smaller window collects snow on top and the taskbar collects below it", () =>
        {
            foreach (var bodies in new[] { new[] { Small, Taskbar }, new[] { Small, Maximized, Taskbar } })
            {
                var snow = Create(bodies);
                Advance(snow, 30);
                Require(Heights(snow, 2).Max() > 4, "The smaller window must collect snow.");
                Require(Heights(snow, 9).Min() > 4, "The taskbar must collect snow, also under the window.");
            }
        });
        Case("snow from a closed small window falls and settles above the taskbar", () =>
        {
            foreach (var behind in new[] { new[] { Taskbar }, new[] { Maximized, Taskbar } })
            {
                var snow = Create([Small, .. behind]);
                Advance(snow, 60);
                var spacing = snow.Profiles.Single(p => p.Id == 9).Spacing;
                var onWindow = Heights(snow, 2).Sum() * snow.Profiles.Single(p => p.Id == 2).Spacing;
                var ground = Heights(snow, 9).Sum() * spacing;
                snow.SetBodies(behind);
                Require(snow.TotalLooseMass > onWindow * 0.8f, $"The window's snow must fall, got {snow.TotalLooseMass:F0} of {onWindow:F0}.");
                var seconds = 0f;
                while (snow.TotalLooseMass > onWindow * 0.02f && seconds < 15)
                {
                    // No new snowfall, so anything that lands came from the window.
                    snow.Step(1f / 60, Snowfall.Light, Vector2.Zero, null, SnowTool.Glove,
                        reducedMotion: false, depositSnow: false, flakesOverWindows: true);
                    seconds += 1f / 60;
                }
                var gained = Heights(snow, 9).Sum() * spacing - ground;
                Require(gained > onWindow * 0.8f, $"Only {gained:F0} of {onWindow:F0} settled above the taskbar.");
            }
        });
        Case("a window hidden behind another holds no snow in front of it", () =>
        {
            var snow = Create(Small, Taskbar);
            Advance(snow, 30);
            snow.SetBodies([Maximized, Small, Taskbar]);
            Advance(snow, 5);
            Require(Heights(snow, 2).Max() == 0, "Snow of a hidden window would show on the app in front.");
        });
        Case("ground snow stops at the height of the snow machine", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 30);
            Require(!snow.GroundNeedsClearing, "The snow machine must not come early.");
            Advance(snow, 500);
            Require(snow.GroundDepth <= Limit + 0.01f && snow.GroundDepth > Limit * 0.9f, $"Expected about {Limit}, got {snow.GroundDepth}.");
            Require(snow.GroundNeedsClearing, "Deep snow must call the snow machine.");
            snow.GroundDepthLimit = 0;
            Require(snow.GroundDepth <= 13.01f, "Turning the deep layer off must bring back the thin one.");
        });
        foreach (var direction in new[] { 1f, -1f })
            Case($"the snow machine lowers deep snow driving {(direction > 0 ? "right" : "left")}", () =>
            {
                var snow = Create(Maximized, Taskbar);
                Advance(snow, 530);
                var engine = new WeatherEngine();
                engine.StartGroundClearing(672, 0, 1280, snow.GroundDepthLimit, 10, direction);
                Require(MathF.Abs(engine.Plough.Height - Limit) < 0.01f && snow.GroundDepth <= engine.Plough.Height + 0.01f, "Snow must not be taller than the machine.");
                for (var i = 0; i < 900 && engine.Plough.Active; i++)
                {
                    Step(snow);
                    engine.Step(1f / 60, 1280, 720, Vector2.Zero, [Maximized, Taskbar], null, false,
                        WeatherEffect.Snow, WeatherPreset.Steady, false, false, snow, true);
                }
                Require(!engine.Plough.Active, "The machine must drive off the screen.");
                Require(Heights(snow, 9).Max() < 25 && Heights(snow, 9).Min() > 2, $"A thin layer must remain, got {Heights(snow, 9).Min():F1} to {Heights(snow, 9).Max():F1}.");
                Require(!snow.GroundNeedsClearing, "One pass must be enough.");
            });
        Case("a pointer leaves a groove that deep snow does not level like water", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 240);
            var flat = (float[])Heights(snow, 9).Clone();
            var top = 672 - flat[flat.Length / 2];
            var powder = 0f;
            for (var i = 0; i <= 40; i++)
            {
                Still(snow, new Vector2(500 + i * 6, top - 8));
                powder += snow.DisturbedMass;
            }
            Require(powder > 50, "Brushing must raise powder.");
            Still(snow, null);
            float Deepest() => flat.Zip(Heights(snow, 9), (a, b) => a - b).Max();
            var cut = Deepest();
            Require(cut is > 4 and < 40, $"The groove must be shallow but visible, got {cut:F1}.");
            Require(flat.Zip(Heights(snow, 9), (a, b) => b - a).Max() > 3, "A ridge must form ahead of the pointer.");
            Require(MathF.Abs(flat.Sum() - Heights(snow, 9).Sum()) < flat.Sum() * 0.05f, "Brushing must not make deep snow vanish.");
            for (var i = 0; i < 300; i++) Still(snow, null);
            Require(Deepest() > cut * 0.8f, $"The groove levelled out like water: {cut:F1} to {Deepest():F1}.");
        });
        Case("a fast pointer flick does not pile deep snow into a spike", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 240);
            var flat = (float[])Heights(snow, 9).Clone();
            var y = 672 - flat[flat.Length / 2];
            Still(snow, new Vector2(1100, y));
            Still(snow, new Vector2(200, y));
            Still(snow, null);
            var rise = flat.Zip(Heights(snow, 9), (a, b) => b - a).Max();
            Require(rise < 12, $"One flick raised a {rise:F1} high spike.");
        });
        Case("a pointer inside the snow does not stir it", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 240);
            Still(snow, new Vector2(400, 660));
            var before = (float[])Heights(snow, 9).Clone();
            for (var i = 0; i < 60; i++) Still(snow, new Vector2(400 + i * 8, 655));
            Require(before.Zip(Heights(snow, 9), (a, b) => MathF.Abs(a - b)).Max() < 1, "Using the app behind the snow must not move it.");
        });
        Case("a steep wall of snow slides down to a natural slope", () =>
        {
            var snow = Create(Maximized, Taskbar);
            Advance(snow, 400);
            snow.ClearGroundAt(0, 1280, 5);
            for (var i = 0; i < 900; i++) Still(snow, null);
            var h = Heights(snow, 9);
            var spacing = snow.Profiles.Single(p => p.Id == 9).Spacing;
            var steepest = h.Zip(h.Skip(1), (a, b) => MathF.Abs(a - b)).Max() / spacing;
            Require(steepest is > 0.5f and < 1.4f, $"Expected a slope near 0.85, got {steepest:F2}.");
        });
        Case("rain falls over a maximized app and not only along its top edge", () =>
        {
            var engine = new WeatherEngine();
            for (var i = 0; i < 180; i++)
                engine.Step(1f / 60, 1280, 720, Vector2.Zero, [Maximized, Taskbar], null, false,
                    WeatherEffect.Rain, WeatherPreset.Steady, false, false, null, rainOverWindows: true);
            Require(engine.Particles.Any(p => p.Kind == AmbientParticleKind.Drop && p.Position.Y > 300), "No rain fell over the app.");
            Require(!engine.Particles.Any(p => p.Kind == AmbientParticleKind.Splash && p.Position.Y < 200),
                "Rain splashed on the hidden top edge of the app.");
        });
    }

    private static SnowSimulation Create(params Body[] bodies)
    {
        var snow = new SnowSimulation(1280, 720) { GroundDepthLimit = Limit };
        Step(snow);
        snow.SetBodies(bodies);
        return snow;
    }

    private static void Step(SnowSimulation snow) => snow.Step(1f / 60, Snowfall.Steady, Vector2.Zero, null,
        SnowTool.Glove, reducedMotion: true, flakesOverWindows: true);

    private static void Still(SnowSimulation snow, Vector2? pointer) => snow.Step(1f / 60, Snowfall.Light, Vector2.Zero, pointer,
        SnowTool.Glove, reducedMotion: true, depositSnow: false, flakesOverWindows: true);

    private static void Advance(SnowSimulation snow, float seconds)
    {
        for (var t = 0f; t < seconds; t += 0.05f)
            snow.Step(0.05f, Snowfall.Steady, Vector2.Zero, null, SnowTool.Glove, reducedMotion: true, flakesOverWindows: true);
    }

    private static float[] Heights(SnowSimulation snow, long id) => snow.Profiles.Single(p => p.Id == id).Heights;

    private static void Case(string name, Action run)
    {
        run();
        Console.WriteLine($"PASS {name}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
