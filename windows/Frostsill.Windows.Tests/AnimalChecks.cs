using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;

/// <summary>Animals must walk on the snow, react to people, sound like themselves and stay quiet otherwise.</summary>
internal static class AnimalChecks
{
    private static readonly DesktopScreen Screen = new("D1", "Primary", 0, 0, 1280, 800, 1f);
    private static readonly Body Taskbar = new(1, new Vector2(0, 752), new Vector2(1280, 48), BodyKind.Taskbar, 0);
    private static readonly (ToyKind Kind, ToyAudioCue Voice)[] Animals =
    [
        (ToyKind.Dog, ToyAudioCue.Bark), (ToyKind.Cat, ToyAudioCue.Meow), (ToyKind.Penguin, ToyAudioCue.Honk),
        (ToyKind.Duck, ToyAudioCue.Quack), (ToyKind.Sheep, ToyAudioCue.Baa)
    ];
    private static readonly ToyAudioCue[] Voices = Animals.Select(a => a.Voice).ToArray();

    public static void Run()
    {
        var folder = Directory.CreateTempSubdirectory("frostsill-animals-");
        try
        {
            ToyEngine New() => new(new ToyStore(Path.Combine(folder.FullName, $"{Guid.NewGuid():N}.json")));
            Recordings();
            Console.WriteLine("PASS The dog, cat, penguin and sheep use their real recordings at an even loudness");
            foreach (var (kind, voice) in Animals) Voice(New(), kind, voice);
            Console.WriteLine("PASS Every animal has its own voice, answers a click once and is quiet on its own");
            foreach (var (kind, _) in Animals) Wander(New(), kind);
            Console.WriteLine("PASS Animals walk about on their own, rest, and stay on the screen");
            foreach (var (kind, _) in Animals) Snow(New(), kind);
            Console.WriteLine("PASS Animals stand on top of deep snow and come down when it is cleared");
            Pointer(New);
            Console.WriteLine("PASS The dog, cat, penguin and duck come to the pointer, and a rushing pointer startles the sheep");
            Yarn(New());
            Console.WriteLine("PASS A dog runs to the yarn ball and bats it along");
            WindowCloses(New());
            Console.WriteLine("PASS An animal on a window lands on the taskbar when the window closes");
            Saved(folder.FullName);
            Console.WriteLine("PASS Animals are saved, and a second one gets another coat");
        }
        finally { folder.Delete(true); }
    }

    private static void Require(bool test, string message)
    {
        if (!test) throw new InvalidOperationException(message);
    }

    private static void Step(ToyEngine engine, float seconds, Vector2? pointer = null, float snow = 0, IReadOnlyList<Body>? bodies = null)
    {
        for (var i = 0; i < seconds * 60; i++)
            engine.UpdateScreen(Screen, bodies ?? [Taskbar], pointer, 1f / 60, false, WalrusCoatStyle.Slate, (_, _) => snow);
    }

    private static RuntimeToy Get(ToyEngine engine, Guid id)
    {
        var all = new List<RuntimeToy>();
        engine.SnapshotScreen(Screen, all);
        return all.Single(t => t.Id == id);
    }

    private static List<ToyAudioCue> Heard(ToyEngine engine)
    {
        var cues = new List<ToyAudioCue>();
        engine.DrainAudioCues(cues);
        return cues.Where(Voices.Contains).ToList();
    }

    private static void Voice(ToyEngine engine, ToyKind kind, ToyAudioCue voice)
    {
        var id = engine.Spawn(kind, Screen, 0.5);
        Require(Heard(engine).SequenceEqual([voice]), $"{kind} must greet with {voice}.");
        for (var i = 0; i < 120; i++)
        {
            Step(engine, 1);
            Require(Heard(engine).Count == 0, $"{kind} must not make noise by itself.");
        }
        var toy = Get(engine, id);
        engine.Click(Screen, new Vector2(toy.X, toy.Y - toy.ScaledHeight * 0.4f));
        Require(Heard(engine).SequenceEqual([voice]), $"Clicking {kind} must play {voice} once.");
        Require(Get(engine, id) is { AnimalState: AnimalState.Happy, IsCalling: true }, $"{kind} must look happy when clicked.");
        engine.Click(Screen, new Vector2(toy.X, toy.Y - toy.ScaledHeight * 0.4f));
        Require(Heard(engine).Count == 0, $"{kind} must finish its call before starting another.");
    }

    private static void Recordings()
    {
        foreach (var (name, effect) in new[] { ("bark", SoundEffect.Bark), ("meow", SoundEffect.Meow), ("honk", SoundEffect.Honk), ("baa", SoundEffect.Baa) })
        {
            var recording = SoundEngine.LoadRecording(name, SoundEngine.DefaultSampleRate);
            Require(SoundEngine.SynthesizeEffect(effect).SequenceEqual(recording), $"{effect} must play the {name} recording.");
            Require(recording.Length is > 20000 and < 60000, $"{name} has an odd length: {recording.Length}.");
            Require(Math.Abs(recording[0]) < 400 && Math.Abs(recording[^1]) < 400, $"{name} must start and end without a click.");
            Require(Math.Abs(SoundEngine.LoadRecording(name, 22050).Length - recording.Length / 2) <= 1, $"{name} must keep its length at another rate.");
        }
        double Loudest(short[] pcm) => Enumerable.Range(0, pcm.Length / 1764).Max(i => Math.Sqrt(pcm.Skip(i * 1764).Take(1764).Average(x => (double)x * x)));
        var levels = new[] { SoundEffect.Bark, SoundEffect.Meow, SoundEffect.Honk, SoundEffect.Baa, SoundEffect.Quack }.Select(e => Loudest(SoundEngine.SynthesizeEffect(e))).ToArray();
        Require(levels.Max() / levels.Min() < 1.7, $"The animals must be about equally loud: {string.Join(", ", levels.Select(l => l.ToString("F0")))}.");
    }

    private static void Wander(ToyEngine engine, ToyKind kind)
    {
        var id = engine.Spawn(kind, Screen, 0.5);
        var states = new HashSet<AnimalState>();
        float low = float.MaxValue, high = 0;
        for (var i = 0; i < 600; i++)
        {
            Step(engine, 0.25f);
            var toy = Get(engine, id);
            states.Add(toy.AnimalState);
            low = MathF.Min(low, toy.X);
            high = MathF.Max(high, toy.X);
            Require(float.IsFinite(toy.X) && toy.X > 10 && toy.X < 1270 && toy.Y <= 752.5f, $"{kind} left the screen at {toy.X},{toy.Y}.");
        }
        Require(high - low > 80, $"{kind} only moved {high - low:F0}.");
        Require(states.Contains(AnimalState.Walk) && states.Contains(AnimalState.Sit) && states.Contains(AnimalState.Sleep),
            $"{kind} must walk, sit and sleep, saw {string.Join(",", states)}.");
    }

    private static void Snow(ToyEngine engine, ToyKind kind)
    {
        var id = engine.Spawn(kind, Screen, 0.5);
        Step(engine, 3, snow: 70);
        Require(MathF.Abs(Get(engine, id).BaseY - (752 - 66)) < 1.5f, $"{kind} must stand on the snow, not at {Get(engine, id).BaseY}.");
        Step(engine, 2);
        Require(MathF.Abs(Get(engine, id).BaseY - 752) < 1.5f, $"{kind} must come down when the snow goes.");
    }

    private static void Pointer(Func<ToyEngine> create)
    {
        foreach (var kind in new[] { ToyKind.Dog, ToyKind.Cat, ToyKind.Penguin, ToyKind.Duck })
        {
            var engine = create();
            var id = engine.Spawn(kind, Screen, 0.5);
            var pointer = new Vector2(Get(engine, id).X + 170, 720);
            var closest = float.MaxValue;
            for (var i = 0; i < 120 && closest > 75; i++)
            {
                Step(engine, 0.25f, pointer);
                closest = MathF.Min(closest, MathF.Abs(Get(engine, id).X - pointer.X));
            }
            Require(closest <= 75, $"{kind} must come to the pointer, stopped {closest:F0} away.");
        }
        var field = create();
        var sheep = field.Spawn(ToyKind.Sheep, Screen, 0.5);
        Step(field, 3);
        var x = Get(field, sheep).X;
        for (var i = 0; i < 12; i++) Step(field, 1f / 60, new Vector2(x + 220 - i * 30, 720));
        var state = Get(field, sheep).AnimalState;
        Require(state == AnimalState.Startled || Get(field, sheep).HopOffset < 0, $"A rushing pointer must startle the sheep, it was {state}.");
    }

    private static void Yarn(ToyEngine engine)
    {
        engine.Spawn(ToyKind.Dog, Screen, 0.35);
        var ball = engine.Spawn(ToyKind.YarnBall, Screen, 0.55);
        var start = Get(engine, ball).X;
        var moved = 0f;
        for (var i = 0; i < 160 && moved < 60; i++)
        {
            Step(engine, 0.25f);
            moved = MathF.Abs(Get(engine, ball).X - start);
        }
        Require(moved >= 60, $"The dog must bat the yarn, it moved {moved:F0}.");
    }

    private static void WindowCloses(ToyEngine engine)
    {
        var window = new Body(9, new Vector2(300, 400), new Vector2(600, 300), BodyKind.Window, 1);
        var bodies = new[] { Taskbar, window };
        var id = engine.Spawn(ToyKind.Cat, Screen, 0.4);
        Step(engine, 0.1f, bodies: bodies);
        var toy = Get(engine, id);
        var hold = new Vector2(toy.X, toy.Y - 20);
        Require(engine.BeginDrag(Screen, hold, out var held) && held == id, "The cat must be draggable.");
        for (var i = 1; i <= 40; i++)
        {
            engine.DragTo(id, Screen, new Vector2(600, float.Lerp(hold.Y, 380, i / 40f)), 1f / 20);
            Step(engine, 0.05f, bodies: bodies);
        }
        engine.EndDrag(id, false);
        Step(engine, 4, bodies: bodies);
        Require(MathF.Abs(Get(engine, id).BaseY - 400) < 2, $"The cat must stand on the window, not at {Get(engine, id).BaseY}.");
        Step(engine, 5);
        Require(MathF.Abs(Get(engine, id).BaseY - 752) < 2 && !Get(engine, id).InFlight, $"The cat must land on the taskbar, not at {Get(engine, id).BaseY}.");
    }

    private static void Saved(string folder)
    {
        var store = new ToyStore(Path.Combine(folder, "saved.json"));
        var engine = new ToyEngine(store);
        engine.Spawn(ToyKind.Dog, Screen, 0.2);
        engine.Spawn(ToyKind.Dog, Screen, 0.6);
        var loaded = store.Load();
        Require(loaded.Count == 2 && loaded.All(t => t.Kind == ToyKind.Dog) && loaded[0].StyleVariant != loaded[1].StyleVariant,
            "Two dogs must be saved with different coats.");
    }
}
