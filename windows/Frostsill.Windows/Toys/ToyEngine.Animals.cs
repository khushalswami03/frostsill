using System.Numerics;
using Frostsill.Core;

namespace Frostsill.Windows.Toys;

public enum AnimalState
{
    Stand,
    Walk,
    Sit,
    Sleep,
    Follow,
    Play,
    Happy,
    Startled
}

/// <summary>What makes each animal behave differently. Speeds are DIPs per second.</summary>
internal readonly record struct AnimalTraits(
    float WalkSpeed,
    float RunSpeed,
    ToyAudioCue Voice,
    float FollowDistance,
    float StartleSpeed,
    bool ChasesYarn,
    float Sleepiness,
    float VoiceSeconds)
{
    internal static bool IsAnimal(ToyKind kind) => kind is ToyKind.Dog or ToyKind.Cat or ToyKind.Penguin or ToyKind.Duck or ToyKind.Sheep;

    internal static AnimalTraits Get(ToyKind kind) => kind switch
    {
        ToyKind.Dog => new(44, 140, ToyAudioCue.Bark, 340, float.MaxValue, true, 0.10f, 1.05f),
        ToyKind.Cat => new(34, 165, ToyAudioCue.Meow, 200, 1500, true, 0.38f, 0.95f),
        ToyKind.Penguin => new(24, 58, ToyAudioCue.Honk, 260, float.MaxValue, false, 0.10f, 0.58f),
        ToyKind.Duck => new(28, 84, ToyAudioCue.Quack, 280, float.MaxValue, false, 0.14f, 0.68f),
        _ => new(22, 110, ToyAudioCue.Baa, 0, 1000, false, 0.24f, 1.15f)
    };
}

/// <summary>
/// Animals wander along the snow, notice the pointer, play with yarn, rest and answer when clicked.
/// They only make a sound when someone clicks, places or throws them.
/// </summary>
public sealed partial class ToyEngine
{
    private const float AnimalSinks = 4f;
    private Func<long?, float, float>? _snowDepth;

    private float SnowUnder(RuntimeToy rt)
    {
        if (_snowDepth is null) return 0f;
        var depth = _snowDepth(rt.AnchorBodyId, rt.X);
        return float.IsFinite(depth) ? Math.Clamp(depth - AnimalSinks, 0f, 240f) : 0f;
    }

    private void GreetAnimalLocked(RuntimeToy rt, float seconds = 1.6f)
    {
        rt.AnimalState = AnimalState.Happy;
        rt.AnimalTimer = seconds;
        rt.IsBlinking = false;
        // Let it finish its call instead of piling calls on top of each other.
        if (rt.VoiceTimer > 0.1f) return;
        var traits = AnimalTraits.Get(rt.Kind);
        rt.VoiceTimer = traits.VoiceSeconds;
        EnqueueCueLocked(traits.Voice);
    }

    private void PetAnimalLocked(RuntimeToy rt, Vector2 point)
    {
        if (MathF.Abs(point.X - rt.X) > 6f) rt.Facing = point.X < rt.X ? -1f : 1f;
        if (rt.HopOffset >= -0.5f) rt.VelocityY = rt.Kind == ToyKind.Sheep ? -165f : -200f;
        rt.SquashX = 1.1f;
        rt.SquashY = 0.9f;
        GreetAnimalLocked(rt, 1.8f);
    }

    private void StepAnimal(RuntimeToy rt, float dipW, IReadOnlyList<Body> bodies, Vector2? cursor, float cursorSpeed,
        float dt, bool reducedMotion)
    {
        var traits = AnimalTraits.Get(rt.Kind);
        var left = 0f;
        var right = dipW;
        var standing = rt.NormalizedY >= 0.96;
        if (rt.AnchorBodyId is { } anchor)
        {
            // Before the first look at the desktop there are no windows to stand on yet.
            standing = bodies.Count == 0;
            for (var i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Id != anchor || !bodies[i].IsValid || bodies[i].Kind == BodyKind.Cover) continue;
                standing = rt.X >= bodies[i].Left - 8f && rt.X <= bodies[i].Right + 8f;
                left = MathF.Max(0f, bodies[i].Left);
                right = MathF.Min(dipW, bodies[i].Right);
                break;
            }
        }
        if (!standing)
        {
            // The window below it closed, or it was let go in the air.
            var index = FindPlacedIndexLocked(rt.Id);
            if (index >= 0)
            {
                StartFlight(rt, _placed[index], Vector2.Zero);
                return;
            }
        }

        rt.SnowLift += (SnowUnder(rt) - rt.SnowLift) * (1f - MathF.Exp(-12f * dt));
        rt.BaseY -= rt.SnowLift;
        rt.AnimalTimer -= dt;
        rt.VoiceTimer = MathF.Max(0f, rt.VoiceTimer - dt);
        rt.PlayCooldown = MathF.Max(0f, rt.PlayCooldown - dt);
        StepZzz(rt, dt);
        StepPrints(rt, dt);

        var target = float.NaN;
        var running = false;
        if (rt.AnimalState != AnimalState.Happy && !reducedMotion)
        {
            var distance = cursor is { } p && MathF.Abs(p.Y - (rt.BaseY - rt.ScaledHeight * 0.5f)) < 170f
                ? MathF.Abs(p.X - rt.X) : float.MaxValue;
            if (distance < 150f && cursorSpeed > traits.StartleSpeed && rt.AnimalState != AnimalState.Startled)
            {
                rt.AnimalState = AnimalState.Startled;
                rt.AnimalTimer = 0.9f;
                rt.Facing = cursor!.Value.X > rt.X ? -1f : 1f;
                if (rt.HopOffset >= -0.5f) rt.VelocityY = -150f;
            }
            else if (rt.AnimalState is not (AnimalState.Startled or AnimalState.Sleep))
            {
                if (traits.ChasesYarn && FindYarnFor(rt) is { } yarn)
                {
                    rt.AnimalState = AnimalState.Play;
                    rt.AnimalTimer = 0.4f;
                    target = yarn.X;
                    running = true;
                    if (MathF.Abs(yarn.X - rt.X) < (rt.ScaledWidth + yarn.ScaledWidth) * 0.42f && rt.PlayCooldown <= 0f)
                    {
                        // A paw bats the ball along.
                        var side = MathF.Abs(yarn.X - rt.X) > 3f ? MathF.Sign(yarn.X - rt.X) : rt.Facing;
                        if (yarn.X < 90f) side = 1f;
                        else if (yarn.X > dipW - 90f) side = -1f;
                        yarn.VelocityX = side * (210f + NextRandom01() * 130f);
                        yarn.ImpactCooldown = 0.5f;
                        rt.PlayCooldown = 14f + NextRandom01() * 16f;
                        if (rt.HopOffset >= -0.5f) rt.VelocityY = -130f;
                        EnqueueCueLocked(ToyAudioCue.Pop);
                    }
                }
                else if (distance < traits.FollowDistance && rt.AnimalState is not AnimalState.Play)
                {
                    // Start only when the pointer is clearly away, so it does not shuffle on the spot.
                    var near = rt.ScaledWidth * 0.5f + (rt.AnimalState == AnimalState.Follow ? 14f : 48f);
                    if (distance > near)
                    {
                        rt.AnimalState = AnimalState.Follow;
                        rt.AnimalTimer = 0.5f;
                        target = cursor!.Value.X;
                        running = distance > 170f;
                    }
                    else if (rt.AnimalState == AnimalState.Follow)
                    {
                        rt.AnimalState = AnimalState.Sit;
                        rt.AnimalTimer = 2.5f + NextRandom01() * 3f;
                    }
                    if (rt.AnimalState != AnimalState.Walk) rt.Facing = cursor!.Value.X < rt.X ? -1f : 1f;
                }
            }
        }

        if (rt.AnimalTimer <= 0f) PickAnimalState(rt, traits, reducedMotion);

        rt.BlinkTimer -= dt;
        if (rt.AnimalState == AnimalState.Sleep)
        {
            rt.ZzzEmitTimer -= dt;
            if (rt.ZzzEmitTimer <= 0f)
            {
                rt.ZzzEmitTimer = 1.1f;
                PushZzz(rt, new ZzzBubble(rt.X + rt.Facing * rt.ScaledWidth * 0.3f, rt.BaseY - rt.ScaledHeight * 0.6f,
                    0f, 2.6f, 9f + NextRandom01() * 4f));
            }
        }
        else if (rt.BlinkTimer <= 0f)
        {
            rt.IsBlinking = !rt.IsBlinking && !reducedMotion;
            rt.BlinkTimer = rt.IsBlinking ? 0.14f : 2.2f + NextRandom01() * 3.2f;
        }

        if (!float.IsNaN(target) && MathF.Abs(target - rt.X) > 3f) rt.Facing = target < rt.X ? -1f : 1f;
        var speed = rt.AnimalState switch
        {
            AnimalState.Walk => traits.WalkSpeed,
            AnimalState.Follow or AnimalState.Play when !float.IsNaN(target) => running ? traits.RunSpeed : traits.WalkSpeed * 1.4f,
            AnimalState.Startled => traits.RunSpeed,
            _ => 0f
        } * (reducedMotion ? 0.4f : 1f);
        rt.VelocityX += (rt.Facing * speed - rt.VelocityX) * (1f - MathF.Exp(-9f * dt));
        rt.X += rt.VelocityX * dt;
        rt.Stride += MathF.Abs(rt.VelocityX) * dt / (8.5f * rt.Scale);

        var half = rt.ScaledWidth * 0.5f;
        var minX = left + half * 0.7f + 6f;
        var maxX = MathF.Max(minX + 1f, right - half * 0.7f - 6f);
        if (rt.X <= minX || rt.X >= maxX)
        {
            var atLeft = rt.X <= minX;
            rt.X = atLeft ? minX : maxX;
            rt.VelocityX = 0f;
            if (rt.AnimalState is AnimalState.Walk or AnimalState.Startled) rt.Facing = atLeft ? 1f : -1f;
        }
        StepHopGravity(rt, dt);

        if (MathF.Abs(rt.VelocityX) > 14f && rt.HopOffset >= -2f)
        {
            rt.TinyPrintTimer -= dt * MathF.Abs(rt.VelocityX) / 34f;
            if (rt.TinyPrintTimer <= 0f)
            {
                rt.TinyPrintTimer = 0.32f;
                PushTinyPrint(rt, new TinyPrint(rt.X - rt.Facing * 10f * rt.Scale, rt.BaseY - 1f, 0f, 3.2f, rt.Facing < 0f));
            }
        }
    }

    private void PickAnimalState(RuntimeToy rt, AnimalTraits traits, bool reducedMotion)
    {
        var roll = NextRandom01();
        if (rt.AnimalState == AnimalState.Sleep) roll = 0.95f;
        if (roll < traits.Sleepiness && (rt.AnimalState is AnimalState.Sit or AnimalState.Stand))
        {
            rt.AnimalState = AnimalState.Sleep;
            rt.AnimalTimer = 9f + NextRandom01() * 12f;
            rt.IsBlinking = true;
            rt.ZzzEmitTimer = 0.6f;
            return;
        }
        rt.IsBlinking = false;
        if (roll < 0.62f)
        {
            rt.AnimalState = AnimalState.Walk;
            rt.AnimalTimer = 2f + NextRandom01() * 4.5f;
            if (NextRandom01() < 0.45f) rt.Facing = -rt.Facing;
        }
        else if (roll < 0.82f)
        {
            rt.AnimalState = AnimalState.Sit;
            rt.AnimalTimer = 3f + NextRandom01() * 5f;
        }
        else
        {
            rt.AnimalState = AnimalState.Stand;
            rt.AnimalTimer = 1.2f + NextRandom01() * 2.5f;
        }
        if (reducedMotion) rt.AnimalTimer += 3f;
    }

    /// <summary>A ball that is rolling nearby, or any ball nearby when it feels like playing again.</summary>
    private RuntimeToy? FindYarnFor(RuntimeToy rt)
    {
        RuntimeToy? best = null;
        var nearest = 430f;
        for (var i = 0; i < _screenScratch.Count; i++)
        {
            var ball = _screenScratch[i];
            if (ball.Kind != ToyKind.YarnBall || ball.IsDragging || ball.InFlight) continue;
            if (rt.AnchorBodyId != ball.AnchorBodyId) continue;
            if (rt.PlayCooldown > 0f && MathF.Abs(ball.VelocityX) < 45f) continue;
            var distance = MathF.Abs(ball.X - rt.X);
            if (distance >= nearest) continue;
            nearest = distance;
            best = ball;
        }
        return best;
    }

    private static void StepPrints(RuntimeToy rt, float dt)
    {
        var write = 0;
        for (var i = 0; i < rt.TinyPrintCount; i++)
        {
            var p = rt.TinyPrints[i];
            var age = p.Age + dt;
            if (age < p.Lifetime) rt.TinyPrints[write++] = p with { Age = age };
        }
        rt.TinyPrintCount = write;
    }
}
