using System.Numerics;
using Frostsill.Core;

internal static class WeatherChecks
{
    public static void Run()
    {
        CheckSwitches();
        Console.WriteLine("PASS all weather modes clear old ambient particles without cancelling interactive tools");
        CheckLayerStartup();
        Console.WriteLine("PASS clouds, mist and meteors appear on selection and drifting layers follow wind reversals");
        CheckTallRain();
        Console.WriteLine("PASS sustained 4K rain and storms reach the floor without repeat impacts or unbounded particles");
        CheckWindows();
        Console.WriteLine("PASS closed windows stop collecting rain and over-app mode keeps taskbar impacts");
        CheckMotion();
        Console.WriteLine("PASS reduced motion removes active weather and storm flashes, then recovers");
    }

    private static void Require(bool valid, string message)
    {
        if (!valid) throw new InvalidOperationException(message);
    }

    private static void CheckSwitches()
    {
        var engine = new WeatherEngine();
        foreach (var effect in Enum.GetValues<WeatherEffect>())
        {
            for (int i = 0; i < 160; i++)
                engine.Step(0.05f, 1200, 750, Vector2.Zero, [], null, false, effect, WeatherPreset.Steady, false);
            if (effect == WeatherEffect.Storm) engine.TriggerLightning(1200, 750);
            engine.Step(0.05f, 1200, 750, Vector2.Zero, [], null, false, WeatherEffect.Clear, WeatherPreset.Steady, false);
            Require(engine.Particles.Count == 0 && engine.LightningBolts.Count == 0 && engine.FlashIntensity == 0,
                $"Stale particles after {effect} to Clear.");
            var cues = new List<WeatherAudioCue>();
            engine.DrainAudioCues(cues);
            Require(!cues.Contains(WeatherAudioCue.Thunder), "Queued thunder survived a switch away from Storm.");
        }

        engine.TriggerSnowGlobe(1200, 750);
        engine.StartPlough(725, 0, 1200);
        engine.Step(0.05f, 1200, 750, Vector2.Zero, [], null, false, WeatherEffect.Cloud, WeatherPreset.Steady, false);
        Require(engine.Plough.Active && engine.Particles.Any(p => p.Kind == AmbientParticleKind.Globe),
            "Switching weather cancelled an explicit globe or plough action.");
        engine.Step(0.05f, 1200, 750, Vector2.Zero, [], null, false, WeatherEffect.Rain, WeatherPreset.Steady, false);
        Require(engine.Particles.All(p => p.Kind != AmbientParticleKind.Cloud), "Previous cloud persisted in rain.");
    }

    private static void CheckLayerStartup()
    {
        foreach (var effect in new[] { WeatherEffect.Mist, WeatherEffect.Cloud, WeatherEffect.Meteors })
        {
            var engine = new WeatherEngine();
            engine.Step(0.016f, 1920, 1080, Vector2.UnitX, [], null, false, effect, WeatherPreset.Gentle, false);
            Require(engine.Particles.Any(p => p.Position.X is > 0 and < 1920 && p.Position.Y is > 0 and < 1080),
                $"{effect} starts with a blank screen.");
            if (effect == WeatherEffect.Meteors) continue;
            var first = engine.Particles[0];
            engine.Step(0.016f, 1920, 1080, -Vector2.UnitX, [], null, false, effect, WeatherPreset.Gentle, false);
            Require(first.Velocity.X > 0 && engine.Particles[0].Position.X < first.Position.X,
                $"{effect} did not respond to changed wind.");
        }
    }

    private static void CheckTallRain()
    {
        foreach (var effect in new[] { WeatherEffect.Rain, WeatherEffect.Storm })
        {
            var engine = new WeatherEngine();
            int hits = 0;
            var columns = new HashSet<int>();
            var origins = new Dictionary<Vector2, int>();
            for (int frame = 0; frame < 1000; frame++)
            {
                // Exercise a full pool with in-flight drops and explicit globe bursts.
                if (frame == 300 || frame == 301) engine.TriggerSnowGlobe(3840, 2160);
                engine.Step(0.05f, 3840, 2160, Vector2.Zero, [], null, false, effect, WeatherPreset.Heavy, false);
                Require(engine.Particles.Count <= 420, "Weather particle budget exceeded.");
                origins.Clear();
                foreach (var p in engine.Particles)
                {
                    if (p.Kind != AmbientParticleKind.Splash || p.Age != 0) continue;
                    Require(p.Position.Y == 2160, "Unexpected impact without a window.");
                    hits++;
                    columns.Add((int)p.Position.X / 320);
                    int count = origins[p.Position] = origins.GetValueOrDefault(p.Position) + 1;
                    Require(count <= (effect == WeatherEffect.Storm ? 3 : 2), "Repeated splash from one drop.");
                }
            }
            Require(hits > 100 && columns.Count >= 8, $"{effect} stopped reaching a tall screen's floor or fell from a single point.");
        }
    }

    private static void CheckWindows()
    {
        Body[] bodies =
        [
            new Body(1, new Vector2(-256, 160), new Vector2(1792, 260)),
            new Body(2, new Vector2(-256, 450), new Vector2(1792, 120), BodyKind.Search),
            new Body(3, new Vector2(-256, 680), new Vector2(1792, 40), BodyKind.Taskbar)
        ];
        foreach (var effect in new[] { WeatherEffect.Rain, WeatherEffect.Storm })
        {
            var engine = new WeatherEngine();
            int Impacts(Body[] current, bool over, float target)
            {
                int count = 0;
                for (int i = 0; i < 100; i++)
                {
                    engine.Step(0.05f, 1280, 720, Vector2.Zero, current, null, false, effect, WeatherPreset.Steady,
                        reducedMotion: false, rainOverWindows: over);
                    // A pre-existing drop below a newly added taskbar may still reach the floor.
                    if (over && i < 5) continue;
                    foreach (var p in engine.Particles)
                    {
                        if (p.Kind != AmbientParticleKind.Splash || p.Age != 0) continue;
                        Require(p.Position.Y == target, $"Unexpected splash at Y={p.Position.Y}, expected {target}.");
                        count++;
                    }
                }
                return count;
            }

            Require(Impacts(bodies, false, 160) > 0, "Window stops were lost.");
            Require(Impacts([], false, 720) > 0, "Drops did not reach floor after window closed.");
            Require(Impacts(bodies, true, 680) > 0, "Over-app rain did not reach the taskbar.");
        }
    }

    private static void CheckMotion()
    {
        var engine = new WeatherEngine();
        engine.Step(0.05f, 800, 600, Vector2.Zero, [], null, false, WeatherEffect.Storm, WeatherPreset.Steady, false);
        engine.TriggerLightning(800, 600);
        engine.Step(0.05f, 800, 600, Vector2.Zero, [], null, false, WeatherEffect.Storm, WeatherPreset.Steady, true);
        Require(engine.Particles.Count == 0 && engine.LightningBolts.Count == 0 && engine.FlashIntensity == 0,
            "Enabling reduced motion retained moving weather.");
        engine.Step(0.05f, 800, 600, Vector2.Zero, [], null, false, WeatherEffect.Storm, WeatherPreset.Steady, false);
        Require(engine.Particles.Any(p => p.Kind == AmbientParticleKind.Drop), "Storm failed to resume.");
    }
}
