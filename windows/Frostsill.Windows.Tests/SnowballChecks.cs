using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;

/// <summary>Snow can be rolled into balls, thrown, put down and built into a snowman.</summary>
internal static class SnowballChecks
{
    private static readonly DesktopScreen Screen = new("D1", "Primary", 0, 0, 1280, 800, 1f);
    private static readonly Body Taskbar = new(1, new Vector2(0, 752), new Vector2(1280, 48), BodyKind.Taskbar, 0);
    private static readonly Body Window = new(7, new Vector2(300, 400), new Vector2(400, 200));

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("frostsill-snowballs-");
        try
        {
            ToyEngine New() => new(new ToyStore(Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.json")));
            Throw(New);
            Console.WriteLine("PASS A thrown snowball flies, bursts on the ground or the screen edge, and leaves the toy list");
            PutDown(New);
            Console.WriteLine("PASS A snowball put down stays whole, falls if let go in the air, rests on windows and on snow");
            Hits(New);
            Console.WriteLine("PASS A thrown snowball bursts on a toy, and the toy reacts");
            Build(New);
            Console.WriteLine("PASS One snowball on another makes a snowman, more snowballs make him grow, up to a limit");
            Shape(New());
            Console.WriteLine("PASS A snowball can be shaped into a snowman or a snow owl from its menu");
            Limits(New);
            Console.WriteLine("PASS The oldest snowballs melt, a full desktop loses nothing, and reduced motion never throws");
            Saved(folder.FullName);
            Console.WriteLine("PASS Snowballs and the snowman are saved, and burst snowballs do not come back");
        }
        finally { folder.Delete(true); }
    }

    private static void Require(bool test, string message)
    {
        if (!test) throw new InvalidOperationException(message);
    }

    private static void Step(ToyEngine engine, float seconds, float snow = 0, bool reduced = false, params Body[] windows)
    {
        for (var i = 0; i < seconds * 60; i++)
            engine.UpdateScreen(Screen, [Taskbar, .. windows], null, 1f / 60, reduced, WalrusCoatStyle.Slate, (_, _) => snow);
    }

    private static List<RuntimeToy> All(ToyEngine engine)
    {
        var all = new List<RuntimeToy>();
        engine.SnapshotScreen(Screen, all);
        return all;
    }

    private static RuntimeToy Get(ToyEngine engine, Guid id) => All(engine).Single(t => t.Id == id);

    private static Guid Drop(ToyEngine engine, float x, float y, float radius = 17, float vx = 0, float vy = 0, bool reduced = false) =>
        engine.ReleaseSnowball(Screen, new ReleasedSnowball(new Vector2(x, y), radius, new Vector2(vx, vy)), reduced);

    private static List<SnowBurst> Bursts(ToyEngine engine)
    {
        var bursts = new List<SnowBurst>();
        engine.DrainSnowBursts(Screen, bursts);
        return bursts;
    }

    private static void Throw(Func<ToyEngine> create)
    {
        var engine = create();
        var changes = 0;
        engine.Changed += () => changes++;
        Step(engine, 0.1f);
        var id = Drop(engine, 300, 600, vx: 900, vy: -700);
        Require(Get(engine, id) is { InFlight: true, Kind: ToyKind.Snowball }, "A fast release must throw the ball");
        Step(engine, 0.3f);
        Require(Get(engine, id).X > 380 && Bursts(engine).Count == 0, "The ball must fly along");
        Step(engine, 3f);
        var burst = Bursts(engine);
        Require(engine.Count == 0 && burst.Count == 1 && burst[0].Position.X > 480 && burst[0].Position.Y > 700, "It must burst where it lands");
        Require(changes == 2 && Bursts(engine).Count == 0, $"Throwing and bursting must each be announced once, got {changes}");

        engine = create();
        Step(engine, 0.1f);
        Drop(engine, 1150, 500, vx: 1500, vy: -500);
        Step(engine, 1f);
        Require(engine.Count == 0 && Bursts(engine) is [{ Position.X: > 1240 }], "It must burst against the edge of the screen");

        // One that is already lying around can be picked up and thrown too.
        engine = create();
        id = engine.Spawn(ToyKind.Snowball, Screen, 0.3);
        Step(engine, 0.2f);
        var at = Get(engine, id);
        var hand = new Vector2(at.X, at.Y - 17);
        Require(engine.BeginDrag(Screen, hand, out _), "A snowball must be easy to pick up");
        for (var i = 1; i <= 8; i++) engine.DragTo(id, Screen, hand + new Vector2(i * 20, i * -18), 1f / 60);
        engine.EndDrag(id, false);
        Require(Get(engine, id).InFlight, "A flicked snowball must fly");
        Step(engine, 4f);
        Require(engine.Count == 0 && Bursts(engine).Count == 1, "It must burst when it lands");
    }

    private static void PutDown(Func<ToyEngine> create)
    {
        var engine = create();
        Step(engine, 0.1f);
        var ground = Drop(engine, 200, 735, 12);
        Require(!Get(engine, ground).InFlight, "A ball let go on the ground must stay");
        Require(MathF.Abs(Get(engine, ground).ScaledHeight - 24) < 0.1f, "It must keep the size it was rolled to");
        var air = Drop(engine, 500, 300);
        Require(Get(engine, air).InFlight, "A ball let go in the air must fall");
        Step(engine, 3f);
        Require(engine.Count == 2 && Bursts(engine).Count == 0 && Get(engine, air) is { InFlight: false, Y: 752 } a && MathF.Abs(a.X - 500) < 1,
            "It must land whole, straight below");

        engine = create();
        Step(engine, 0.1f, 0, false, Window);
        var ledge = Drop(engine, 400, 385);
        Step(engine, 0.5f, 0, false, Window);
        Require(MathF.Abs(Get(engine, ledge).Y - 400) < 1, "It must rest on a window");
        Step(engine, 3f);
        Require(MathF.Abs(Get(engine, ledge).Y - 752) < 1, "It must fall when the window closes");
        Step(engine, 1.5f, 30);
        Require(Get(engine, ledge).Y is < 735 and > 715, "It must sit on top of the snow");
        Require(engine.Click(Screen, new Vector2(Get(engine, ledge).X - 8, Get(engine, ledge).Y - 17)), "Click failed");
        var before = Get(engine, ledge).X;
        Step(engine, 2f, 30);
        Require(Get(engine, ledge).X > before + 30 && MathF.Abs(Get(engine, ledge).RollAngle) > 1, "A click must roll it away from the pointer");
    }

    private static void Hits(Func<ToyEngine> create)
    {
        foreach (var kind in Enum.GetValues<ToyKind>())
        {
            var engine = create();
            var target = engine.Spawn(kind, Screen, 0.5);
            // Animals call out when they arrive, so let that finish first.
            Step(engine, 1.5f);
            var cues = new List<ToyAudioCue>();
            engine.DrainAudioCues(cues);
            cues.Clear();
            var toy = Get(engine, target);
            var from = new Vector2(toy.X - 170, toy.Y - toy.ScaledHeight * 0.5f);
            Drop(engine, from.X, from.Y - 12, vx: 1300, vy: -80);
            for (var i = 0; i < 90 && engine.Count == 2; i++) Step(engine, 1f / 60);
            var burst = Bursts(engine);
            Require(engine.Count == 1 && burst.Count == 1 && MathF.Abs(burst[0].Position.X - toy.X) < 100, $"It must burst on the {kind}");
            var after = Get(engine, target);
            Require(MathF.Abs(after.SquashX - 1f) > 0.02f, $"The {kind} must react");
            engine.DrainAudioCues(cues);
            if (kind == ToyKind.Dog) Require(cues.Contains(ToyAudioCue.Bark), "The dog must bark");
            if (kind == ToyKind.Chimes) Require(cues.Contains(ToyAudioCue.Chime), "The chimes must ring");
            if (kind == ToyKind.Hedgehog) Require(after.HedgehogState == HedgehogState.Curl, "The hedgehog must curl up");
            Step(engine, 4f);
            Require(engine.Count == 1 && float.IsFinite(Get(engine, target).X + Get(engine, target).Y), $"The {kind} must survive");
        }
    }

    private static void Build(Func<ToyEngine> create)
    {
        var engine = create();
        Step(engine, 0.1f);
        var first = Drop(engine, 600, 735);
        Step(engine, 0.3f);
        Drop(engine, 604, 700);
        Step(engine, 0.3f);
        var man = All(engine).Single();
        Require(man.Kind == ToyKind.Snowman && man.Id == first && man.X == Get(engine, first).X, "Two snowballs must become one snowman");
        var sizes = new List<float> { man.Scale };
        for (var i = 0; i < 24; i++)
        {
            // From well above him, so the ball drops onto his head.
            Drop(engine, 600, 380);
            Step(engine, 1.5f);
            sizes.Add(All(engine).Single().Scale);
        }
        Require(sizes[1] > sizes[0] && sizes[2] > sizes[1] && MathF.Abs(sizes[^1] - ToyEngine.SnowmanFullScale) < 0.001f,
            $"He must grow to his full size and stop: {string.Join(", ", sizes)}");
        Require(Bursts(engine).Count >= 1, "Snowballs must break on him once he is full size");

        man = All(engine).Single();
        Require(man.ScaledHeight is > 250 and < 270 && man.HitBounds.Height > 240, $"Full size is {man.ScaledHeight} tall");
        var saved = engine.GetPlacedToys().Single();
        Require(saved.Clone() is var copy && copy.Normalize() && copy.Scale == man.Scale, "His full size must survive a restart");
        copy.Kind = ToyKind.Dog;
        Require(copy.Normalize() && copy.Scale == PlacedToy.MaxScale, "Other toys keep their own limit");
        Require(ToyCatalog.ClosestScalePreset(man.Scale) == man.Scale, "No size preset describes a full-size snowman");
        engine.Click(Screen, new Vector2(man.X, man.Y - 30));
        Require(All(engine).Single().StyleVariant == (man.StyleVariant + 1) % PlacedToy.SnowmanVariantCount, "A click must change his outfit");

        // Far apart, or thrown, snowballs never turn into a snowman.
        engine = create();
        Step(engine, 0.1f);
        Drop(engine, 300, 735);
        Drop(engine, 400, 735);
        Drop(engine, 100, 730, vx: 1300, vy: -60);
        Step(engine, 3f);
        Require(All(engine) is [{ Kind: ToyKind.Snowball }, { Kind: ToyKind.Snowball }], "Only a ball put on another may build");
    }

    private static void Shape(ToyEngine engine)
    {
        Step(engine, 0.1f);
        var a = Drop(engine, 300, 735);
        var b = Drop(engine, 700, 735);
        Require(engine.ShapeSnowball(a, ToyKind.Snowman) && engine.ShapeSnowball(b, ToyKind.SnowOwl), "Shaping failed");
        Require(!engine.ShapeSnowball(a, ToyKind.SnowOwl) && !engine.ShapeSnowball(Guid.NewGuid(), ToyKind.Snowman), "Only snowballs can be shaped");
        Step(engine, 0.5f);
        Require(Get(engine, a).Kind == ToyKind.Snowman && Get(engine, b) is { Kind: ToyKind.SnowOwl, Width: 72, Height: 90, Y: 752 }, "Wrong figures");
    }

    private static void Limits(Func<ToyEngine> create)
    {
        var engine = create();
        Step(engine, 0.1f);
        var first = Drop(engine, 40, 735, 10);
        for (var i = 1; i < 16; i++) Drop(engine, 40 + i * 75, 735, 10);
        Require(engine.Count == ToyEngine.MaxSnowballs && All(engine).All(t => t.Id != first), "The oldest snowballs must melt");

        engine = create();
        for (var i = 0; i < ToyStore.MaxToys; i++) engine.Spawn(ToyKind.AuroraJar, Screen);
        Step(engine, 0.1f);
        Require(Drop(engine, 600, 500) == Guid.Empty && engine.Count == ToyStore.MaxToys && Bursts(engine).Count == 1,
            "With no room left the ball must break and every toy must stay");

        engine = create();
        Step(engine, 0.1f, reduced: true);
        var calm = Drop(engine, 600, 300, vx: 1500, vy: -400, reduced: true);
        Step(engine, 0.1f, reduced: true);
        Require(Get(engine, calm) is { InFlight: false, Y: 752 }, "Reduced motion must put it straight down");
        Require(Drop(engine, float.NaN, 0) == Guid.Empty && Drop(engine, 10, 10, 0) == Guid.Empty, "Invalid snowballs must be ignored");
    }

    private static void Saved(string folder)
    {
        var store = new ToyStore(Path.Combine(folder, "saved.json"));
        var engine = new ToyEngine(store);
        Step(engine, 0.1f);
        Drop(engine, 200, 735);
        Drop(engine, 600, 735);
        Drop(engine, 600, 715);
        Drop(engine, 900, 500, vx: 800, vy: -400);
        Step(engine, 4f);
        var kinds = store.Load().Select(t => t.Kind).OrderBy(k => k).ToArray();
        Require(kinds.SequenceEqual([ToyKind.Snowman, ToyKind.Snowball]), $"Wrong toys saved: {string.Join(", ", kinds)}");
    }
}
