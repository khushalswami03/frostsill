using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;

internal static class ToyPlayChecks
{
    private static readonly DesktopScreen Screen = new("PLAY", "Main", 0, 0, 1200, 800, 1);
    private static readonly Body[] Bodies = [new(321, new Vector2(0, 750), new Vector2(1200, 50), BodyKind.Taskbar, 0)];
    private static readonly List<RuntimeToy> Buffer = new();

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("frostsill-play-");
        try
        {
            ToyEngine New() => new(new ToyStore(Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.json")));
            TestFlight(folder.FullName);
            Console.WriteLine("PASS Flicks respect physical bounds, bounce, settle and save at 30/60/120 fps");
            TestPlacement(New());
            Console.WriteLine("PASS Slow placement, pause before release, cancellation and reduced motion prevent flicks");
            TestClick(New());
            Console.WriteLine("PASS A normal click makes no extra drop sound or accidental placement");
            TestContact(New(), ToyKind.Chimes, ToyAudioCue.Chime);
            TestContact(New(), ToyKind.CurlingStone, ToyAudioCue.Swoosh);
            TestContact(New(), ToyKind.PaperCrane, ToyAudioCue.Pop);
            Console.WriteLine("PASS A rolling yarn ball can ring, nudge and wake other toys without repeated triggers");
            foreach (var kind in Enum.GetValues<ToyKind>()) TestKinds(New(), kind);
            Console.WriteLine("PASS All 19 toys share their visible hit area, accept drag, and keep stationary props and the balloon in place");
            TestCharacters(New);
            Console.WriteLine("PASS Stones knock stones, the hedgehog curls up, the crane glides, the balloon rises, the seal answers and the walrus throws a fish");
            TestScale(folder.FullName);
            Console.WriteLine("PASS Restored toys and hit targets track the actual screen and DPI");
        }
        finally { folder.Delete(true); }
    }

    private static void Check(bool test, string message)
    {
        if (!test) throw new InvalidOperationException(message);
    }

    private static void Step(ToyEngine engine, float dt = 1f / 60, bool reducedMotion = false) =>
        engine.UpdateScreen(Screen, Bodies, null, dt, reducedMotion, WalrusCoatStyle.Slate);

    private static RuntimeToy Get(ToyEngine engine, Guid id)
    {
        engine.SnapshotScreen(Screen, Buffer);
        return Buffer.Single(t => t.Id == id);
    }

    private static Vector2 Center(RuntimeToy toy) => new(toy.X, toy.Y - toy.ScaledHeight * 0.5f);

    private static Vector2 Drag(ToyEngine engine, Guid id, Vector2 delta, int frames, float dt)
    {
        var point = Center(Get(engine, id));
        Check(engine.BeginDrag(Screen, point, out var active) && id == active, "Capture failed");
        for (int i = 1; i <= frames; i++)
        {
            Check(engine.DragTo(id, Screen, point + delta * (i / (float)frames), dt), "Drag failed");
            Step(engine, dt);
        }
        return point + delta;
    }

    private static void TestFlight(string folder)
    {
        float? previousX = null;
        foreach (var fps in new[] { 30, 60, 120 })
        {
            var store = new ToyStore(Path.Combine(folder, $"flight-{fps}.json"));
            var engine = new ToyEngine(store);
            var ball = engine.Spawn(ToyKind.YarnBall, Screen, 0.70);
            var dt = 1f / fps;
            Step(engine, dt);
            Drag(engine, ball, new Vector2(140, -100), fps / 10, dt);
            Check(engine.EndDrag(ball, reducedMotion: false), "Could not release the ball");
            bool turned = false, bounced = false;
            float vy = Get(engine, ball).VelocityY;
            for (int i = 0; i < fps * 5; i++)
            {
                Step(engine, dt);
                var rt = Get(engine, ball);
                Check(rt.X >= 21 && rt.X <= 1179 && rt.Y >= 42 && rt.Y <= 750, "Ball left the work area");
                turned |= rt.VelocityX < 0;
                bounced |= vy > 0 && rt.VelocityY < 0;
                vy = rt.VelocityY;
                if (i == fps / 5)
                    Check(rt.InFlight && rt.HitBounds.Contains(rt.X, rt.Y - 21) &&
                        engine.HitTest(Screen, Center(rt)) == ball, "Airborne toy lost its hit surface");
            }
            var settled = Get(engine, ball);
            Check(turned && bounced && !settled.InFlight && settled.Y == 750 && settled.VelocityX == 0, "Ball did not settle");
            Check(Math.Abs(store.Load().Single().NormalizedX * 1200 - settled.X) < 0.1, "Incorrect persisted landing");
            if (previousX is float x) Check(Math.Abs(x - settled.X) < 5, "Flick distance depends on frame rate");
            previousX = settled.X;
        }
    }

    private static void TestPlacement(ToyEngine engine)
    {
        var id = engine.Spawn(ToyKind.PaperCrane, Screen, 0.25);
        Step(engine);
        var release = Drag(engine, id, new Vector2(125, -160), 6, 1f / 60);
        for (int i = 0; i < 10; i++) engine.DragTo(id, Screen, release, 1f / 60);
        engine.EndDrag(id, false);
        Step(engine);
        Check(!Get(engine, id).InFlight && Math.Abs(Get(engine, id).Y - 590) < 1f, "A paused drag turned into a throw");
        Drag(engine, id, new Vector2(90, 0), 60, 1f / 60);
        engine.EndDrag(id, false);
        Check(!Get(engine, id).InFlight, "A slow drag turned into a throw");
        Drag(engine, id, new Vector2(160, -80), 6, 1f / 60);
        engine.EndDrag(id, true);
        Check(!Get(engine, id).InFlight, "Reduced motion allowed a throw");
        Drag(engine, id, new Vector2(160, -80), 6, 1f / 60);
        engine.EndDrag(id);
        Check(!Get(engine, id).InFlight, "Abandoned capture caused a throw");
        Drag(engine, id, new Vector2(160, -80), 6, 1f / 60);
        engine.EndDrag(id, false);
        Check(Get(engine, id).InFlight, "Expected a flick");
        Step(engine, reducedMotion: true);
        Check(!Get(engine, id).InFlight && Get(engine, id).Y == 750f, "Reduced motion did not settle a moving toy");
    }

    private static void TestClick(ToyEngine engine)
    {
        var jar = engine.Spawn(ToyKind.AuroraJar, Screen, 0.5);
        Step(engine);
        var point = Center(Get(engine, jar));
        var cues = new List<ToyAudioCue>();
        engine.DrainAudioCues(cues);
        cues.Clear();
        Check(engine.BeginDrag(Screen, point, out var id) && engine.EndDrag(id, false), "Click release failed");
        Check(engine.Click(Screen, point) && !Get(engine, jar).IsLit, "Aurora jar click did not toggle");
        engine.DrainAudioCues(cues);
        Check(cues.SequenceEqual(new[] { ToyAudioCue.Tink }), "Click caused duplicate sound");
    }

    private static void TestContact(ToyEngine engine, ToyKind kind, ToyAudioCue cue)
    {
        var ball = engine.Spawn(ToyKind.YarnBall, Screen, 0.25);
        var target = engine.Spawn(kind, Screen, 0.36);
        Step(engine);
        Check(engine.Click(Screen, Center(Get(engine, ball)) - new Vector2(10, 0)), "Roll failed");
        var cues = new List<ToyAudioCue>();
        engine.DrainAudioCues(cues);
        cues.Clear();
        bool reacted = false;
        for (int i = 0; i < 120; i++)
        {
            Step(engine);
            var toy = Get(engine, target);
            reacted |= kind switch
            {
                ToyKind.Chimes => MathF.Abs(toy.ChimeVelocity) > 1,
                ToyKind.CurlingStone => toy.X > 436,
                ToyKind.PaperCrane => toy.HopOffset < -5,
                _ => false
            };
        }
        engine.DrainAudioCues(cues);
        Check(reacted && cues.Count(c => c == cue) == 1, $"Expected one visible and audible reaction by {kind}");
    }

    private static void TestKinds(ToyEngine engine, ToyKind kind)
    {
        var id = engine.Spawn(kind, Screen, 0.33);
        Step(engine);
        var rt = Get(engine, id);
        Check(rt.HitBounds.Contains(Center(rt).X, Center(rt).Y), $"Incorrect hit rectangle for {kind}");
        Drag(engine, id, new Vector2(128, 0), 6, 1f / 60);
        engine.EndDrag(id, false);
        bool tossable = kind is not (ToyKind.Chimes or ToyKind.Stove or ToyKind.AuroraJar or ToyKind.Seal or ToyKind.Balloon);
        Check(Get(engine, id).InFlight == tossable, $"Unexpected flick behavior for {kind}");
    }

    private static void TestCharacters(Func<ToyEngine> create)
    {
        var engine = create();
        var first = engine.Spawn(ToyKind.CurlingStone, Screen, 0.30);
        var second = engine.Spawn(ToyKind.CurlingStone, Screen, 0.42);
        Step(engine);
        var restingX = Get(engine, second).X;
        engine.Click(Screen, Center(Get(engine, first)) - new Vector2(12, 0));
        for (int i = 0; i < 300; i++) Step(engine);
        Check(Get(engine, second).X > restingX + 60 && Get(engine, first).X < Get(engine, second).X, "One stone must knock the other along");

        engine = create();
        var hedgehog = engine.Spawn(ToyKind.Hedgehog, Screen, 0.5);
        Step(engine);
        var curled = false;
        for (int i = 0; i < 6; i++)
        {
            var near = Center(Get(engine, hedgehog)) + new Vector2(i % 2 == 0 ? -60 : 60, 0);
            engine.UpdateScreen(Screen, Bodies, near, 1f / 60, false, WalrusCoatStyle.Slate);
            curled |= Get(engine, hedgehog).HedgehogState == HedgehogState.Curl;
        }
        Check(curled, "A rushing pointer must make the hedgehog curl up");

        Check(AirTime(create(), ToyKind.PaperCrane) > AirTime(create(), ToyKind.SnowOwl) * 1.3f, "The paper crane must fall more slowly");

        engine = create();
        var balloon = engine.Spawn(ToyKind.Balloon, Screen, 0.5);
        for (int i = 0; i < 30; i++) Step(engine);
        var before = Get(engine, balloon).Y;
        engine.Click(Screen, Center(Get(engine, balloon)));
        Check(Get(engine, balloon).Burner > 0.9f, "Clicking must fire the burner");
        for (int i = 0; i < 45; i++) Step(engine);
        Check(Get(engine, balloon).Y < before - 10, "The balloon must rise after the burner fires");

        engine = create();
        var seal = engine.Spawn(ToyKind.Seal, Screen, 0.5);
        Step(engine);
        engine.Click(Screen, Center(Get(engine, seal)));
        for (int i = 0; i < 30; i++) Step(engine);
        Check(Get(engine, seal).SealRise > 0.9f, "The seal must pop up when called");
        engine.Click(Screen, Center(Get(engine, seal)));
        Check(Get(engine, seal).SealState == SealState.Bark, "The seal must answer a second click");

        engine = create();
        var walrus = engine.Spawn(ToyKind.Walrus, Screen, 0.3);
        engine.Spawn(ToyKind.Puffin, Screen, 0.6);
        Step(engine);
        engine.Click(Screen, Center(Get(engine, walrus)));
        Check(Get(engine, walrus).HasActiveFish, "The walrus must throw a fish to the puffin");
    }

    private static float AirTime(ToyEngine engine, ToyKind kind)
    {
        var id = engine.Spawn(kind, Screen, 0.4);
        Step(engine);
        Drag(engine, id, new Vector2(120, -220), 6, 1f / 60);
        engine.EndDrag(id, false);
        var frames = 0;
        while (Get(engine, id).InFlight && Get(engine, id).HopOffset < -1f && frames < 600) { Step(engine); frames++; }
        Check(frames is > 0 and < 600, $"{kind} did not fly and land");
        return frames;
    }

    private static void TestScale(string folder)
    {
        var store = new ToyStore(Path.Combine(folder, "scale.json"));
        new ToyEngine(store).Spawn(ToyKind.Chimes, Screen, 0.8);
        var restored = new ToyEngine(store);
        foreach (var scale in new[] { 1f, 1.5f, 2f })
        {
            var display = Screen with { Scale = scale };
            restored.UpdateScreen(display, [], null, 1f / 60, false, WalrusCoatStyle.Slate);
            restored.SnapshotScreen(display, Buffer);
            var toy = Buffer.Single();
            Check(MathF.Abs(toy.X - 960 / scale) < 0.1f && restored.HitTest(display, Center(toy)) == toy.Id,
                "Loaded position or hit target did not follow the display scale");
        }
    }
}
