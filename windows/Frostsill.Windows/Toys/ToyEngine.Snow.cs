using System.Numerics;
using Frostsill.Core;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Toys;

/// <summary>A snowball that broke apart, for the powder and the snow it leaves behind.</summary>
public readonly record struct SnowBurst(string ScreenId, Vector2 Position, float Radius, Vector2 Velocity);

/// <summary>Snowballs made from the snow on the desktop, and the snowman built from them.</summary>
public sealed partial class ToyEngine
{
    // Snowballs are easy to make, so the oldest ones melt before they fill the toy limit.
    internal const int MaxSnowballs = 12;
    internal const float SnowmanFullScale = PlacedToy.SnowmanMaxScale;
    private const float SnowballRadius = 17f;
    private const float SnowmanGrowth = 0.18f;

    private readonly List<SnowBurst> _snowBursts = new(8);
    private bool _toysChanged;

    private static bool RestsInSnow(ToyKind kind) => kind is ToyKind.Snowball or ToyKind.Snowman || AnimalTraits.IsAnimal(kind);

    /// <summary>Takes over a snowball rolled from the snow: throws it, or puts it down where it was let go.</summary>
    public Guid ReleaseSnowball(DesktopScreen screen, ReleasedSnowball ball, bool reducedMotion)
    {
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) return Guid.Empty;
        if (!IsFinite(ball.Position) || !IsFinite(ball.Velocity) || !float.IsFinite(ball.Radius) || ball.Radius <= 0f)
            return Guid.Empty;

        PlacedToy[] snapshot;
        long saveSequence;
        Guid id;
        lock (_gate)
        {
            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            while (_placed.Count(p => p.Kind == ToyKind.Snowball) >= MaxSnowballs)
            {
                var oldest = _placed.FindIndex(p => p.Kind == ToyKind.Snowball && p.Id != _draggingId);
                if (oldest < 0) break;
                RemoveAtLocked(oldest);
            }
            if (_placed.Count >= ToyStore.MaxToys)
            {
                _snowBursts.Add(new SnowBurst(screen.Id, ball.Position, ball.Radius, ball.Velocity));
                return Guid.Empty;
            }

            var bodies = GetBodiesForScreenLocked(screen.Id, dipW, dipH);
            var scale = ball.Radius / SnowballRadius;
            var ground = ResolveGroundY(bodies, Math.Clamp(ball.Position.X, 0f, dipW), dipH);
            var bottom = Math.Clamp(ball.Position.Y + ball.Radius, MathF.Min(ball.Radius * 2f, ground), ground);
            var placed = new PlacedToy
            {
                Id = id = Guid.NewGuid(),
                Kind = ToyKind.Snowball,
                ScreenId = screen.Id.Trim(),
                NormalizedX = ball.Position.X / dipW,
                NormalizedY = bottom / dipH,
                Scale = scale
            };
            placed.Normalize();
            _placed.Add(placed);
            var rt = CreateRuntime(placed, dipW, dipH, WalrusCoatStyle.Slate);
            SyncPlacementPosition(rt, dipW, dipH, bodies);
            rt.BaseY = rt.Y = bottom;
            _runtime[id] = rt;

            if (!reducedMotion && ball.Velocity.LengthSquared() >= FlickThreshold * FlickThreshold)
                StartFlight(rt, placed, ball.Velocity);
            else
                PutDownSnowballLocked(rt, placed, reducedMotion);
            snapshot = ClonePlacedLocked();
            saveSequence = ++_saveSequence;
            _toysChanged = false;
        }

        SaveSnapshot(snapshot, saveSequence);
        Changed?.Invoke();
        return id;
    }

    /// <summary>Presses a snowball into a snowman or a snow owl where it lies.</summary>
    public bool ShapeSnowball(Guid id, ToyKind figure)
    {
        if (figure is not (ToyKind.Snowman or ToyKind.SnowOwl)) return false;
        PlacedToy[] snapshot;
        long saveSequence;
        lock (_gate)
        {
            var index = FindPlacedIndexLocked(id);
            if (index < 0 || !_runtime.TryGetValue(id, out var rt) || rt.Kind != ToyKind.Snowball || rt.IsDragging || rt.InFlight)
                return false;
            BecomeLocked(rt, _placed[index], figure, figure == ToyKind.Snowman ? SnowmanStartScale(rt.Scale, rt.Scale) : 1f);
            snapshot = ClonePlacedLocked();
            saveSequence = ++_saveSequence;
        }
        SaveSnapshot(snapshot, saveSequence);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Snowballs that broke on this display since the last call.</summary>
    public void DrainSnowBursts(DesktopScreen screen, List<SnowBurst> target)
    {
        ArgumentNullException.ThrowIfNull(target);
        lock (_gate)
        {
            for (var i = _snowBursts.Count - 1; i >= 0; i--)
            {
                if (!string.Equals(_snowBursts[i].ScreenId, screen.Id, StringComparison.OrdinalIgnoreCase)) continue;
                target.Add(_snowBursts[i]);
                _snowBursts.RemoveAt(i);
            }
            // A display that went away never collects its own.
            if (_snowBursts.Count > 64) _snowBursts.Clear();
        }
    }

    // A ball let go in the air falls. One let go on a window or on the ground stays there.
    private void PutDownSnowballLocked(RuntimeToy rt, PlacedToy placed, bool reducedMotion)
    {
        rt.Thrown = false;
        if (TryJoinLocked(rt)) return;
        if (!_lastScreenSizes.TryGetValue(rt.ScreenId, out var size)) return;
        var bodies = GetBodiesForScreenLocked(rt.ScreenId, size.Width, size.Height);
        var ground = ResolveGroundY(bodies, rt.X, size.Height);
        placed.AnchorBodyId = null;
        if (ground - rt.BaseY > DragSnapDip + SnowUnder(rt))
        {
            var nearest = DragSnapDip;
            foreach (var body in bodies)
            {
                if (!body.IsValid || body.Kind is BodyKind.Decoration or BodyKind.Cover) continue;
                if (rt.X < body.Left || rt.X > body.Right) continue;
                var distance = MathF.Abs(rt.BaseY - body.SurfaceY(rt.X));
                if (distance > nearest) continue;
                nearest = distance;
                placed.AnchorBodyId = body.Id;
            }
            if (placed.AnchorBodyId is null && !reducedMotion)
            {
                StartFlight(rt, placed, Vector2.Zero);
                return;
            }
        }
        rt.AnchorBodyId = placed.AnchorBodyId;
        if (placed.AnchorBodyId is null) placed.NormalizedY = 1.0;
        rt.NormalizedY = placed.NormalizedY;
        rt.SnowLift = SnowUnder(rt);
        EnqueueCueLocked(ToyAudioCue.Plop);
    }

    // Put one snowball on another to start a snowman, or on a snowman to make him bigger.
    private bool TryJoinLocked(RuntimeToy ball)
    {
        RuntimeToy? partner = null;
        var nearest = float.MaxValue;
        foreach (var other in _runtime.Values)
        {
            if (other.Id == ball.Id || other.IsGone || other.IsDragging || other.InFlight ||
                other.Kind is not (ToyKind.Snowball or ToyKind.Snowman) ||
                !string.Equals(other.ScreenId, ball.ScreenId, StringComparison.OrdinalIgnoreCase)) continue;
            var dx = MathF.Abs(other.X - ball.X);
            var dy = MathF.Abs(other.Y - other.ScaledHeight * 0.5f - (ball.Y - ball.ScaledHeight * 0.5f));
            if (dx > (other.ScaledWidth + ball.ScaledWidth) * 0.5f + 2f ||
                dy > (other.ScaledHeight + ball.ScaledHeight) * 0.5f + 4f) continue;
            if (dx + dy >= nearest) continue;
            nearest = dx + dy;
            partner = other;
        }
        var index = partner is null ? -1 : FindPlacedIndexLocked(partner.Id);
        if (index < 0) return false;

        if (partner!.Kind == ToyKind.Snowball)
        {
            BecomeLocked(partner, _placed[index], ToyKind.Snowman, SnowmanStartScale(partner.Scale, ball.Scale));
            partner.IsGone = false;
        }
        else if (partner.Scale < SnowmanFullScale - 0.001f)
        {
            partner.Scale = _placed[index].Scale = MathF.Min(SnowmanFullScale, partner.Scale + SnowmanGrowth * MathF.Max(0.6f, ball.Scale));
            CheerLocked(partner);
        }
        else
        {
            // He is as big as he gets, so the ball breaks on him.
            BurstLocked(ball, Vector2.Zero);
            HitBySnowballLocked(partner, 0f);
            return true;
        }
        ball.IsGone = true;
        ball.InFlight = false;
        RemoveAtLocked(FindPlacedIndexLocked(ball.Id));
        return true;
    }

    private static float SnowmanStartScale(float first, float second) => Math.Clamp(0.45f + 0.2f * (first + second), 0.65f, 1.05f);

    private void BecomeLocked(RuntimeToy rt, PlacedToy placed, ToyKind kind, float scale)
    {
        var entry = ToyCatalog.Get(kind);
        placed.Kind = rt.Kind = kind;
        placed.Scale = rt.Scale = scale;
        placed.StyleVariant = rt.StyleVariant = (int)(NextRandom() %
            (uint)(kind == ToyKind.Snowman ? PlacedToy.SnowmanVariantCount : PlacedToy.SnowOwlVariantCount));
        rt.Width = entry.Width;
        rt.Height = entry.Height;
        rt.VelocityX = 0f;
        if (!RestsInSnow(kind)) rt.SnowLift = 0f;
        CheerLocked(rt);
    }

    private void CheerLocked(RuntimeToy rt)
    {
        rt.SquashX = 1.18f;
        rt.SquashY = 0.84f;
        SpawnSparkleBurst(rt, rt.X, rt.Y - rt.ScaledHeight * 0.6f, 5);
        EnqueueCueLocked(ToyAudioCue.Pop);
    }

    private void BurstLocked(RuntimeToy ball, Vector2 velocity)
    {
        if (ball.IsGone) return;
        ball.IsGone = true;
        ball.InFlight = false;
        _snowBursts.Add(new SnowBurst(ball.ScreenId,
            new Vector2(ball.X, ball.Y - ball.ScaledHeight * 0.5f), SnowballRadius * ball.Scale, velocity));
        RemoveAtLocked(FindPlacedIndexLocked(ball.Id));
    }

    private void RemoveAtLocked(int index)
    {
        if (index < 0) return;
        _runtime.Remove(_placed[index].Id);
        _placed.RemoveAt(index);
        _saveLanding = _toysChanged = true;
    }

    private bool TakeToysChangedLocked()
    {
        var changed = _toysChanged;
        _toysChanged = false;
        return changed;
    }

    private void StepSnowballContact(List<RuntimeToy> toys, RuntimeToy ball)
    {
        if (ball.IsGone || !ball.InFlight) return;
        if (!ball.Thrown)
        {
            TryJoinLocked(ball);
            return;
        }
        // It has to leave the toys it was thrown from before it can hit anything.
        if (ball.FlightAge < 0.05f) return;
        for (var i = toys.Count - 1; i >= 0; i--)
        {
            var other = toys[i];
            if (other.Id == ball.Id || other.IsGone || other.IsDragging || (other.Kind == ToyKind.Snowball && other.InFlight)) continue;
            var dx = other.X - ball.X;
            var dy = other.Y - other.ScaledHeight * 0.5f - (ball.Y - ball.ScaledHeight * 0.5f);
            if (MathF.Abs(dx) > (other.ScaledWidth + ball.ScaledWidth) * 0.42f ||
                MathF.Abs(dy) > (other.ScaledHeight + ball.ScaledHeight) * 0.42f) continue;
            var velocity = new Vector2(ball.VelocityX, ball.VelocityY);
            BurstLocked(ball, velocity);
            HitBySnowballLocked(other, velocity.X);
            return;
        }
    }

    private void HitBySnowballLocked(RuntimeToy other, float speed)
    {
        other.SquashX = 1.11f;
        other.SquashY = 0.90f;
        switch (other.Kind)
        {
            case ToyKind.Balloon:
                other.SwayVelocity = Math.Clamp(other.SwayVelocity + MathF.CopySign(0.8f, speed), -1.2f, 1.2f);
                break;
            case ToyKind.Hedgehog:
                other.HedgehogState = HedgehogState.Curl;
                other.HedgehogStateTimer = 1.6f;
                EnqueueCueLocked(ToyAudioCue.Pop);
                break;
            default:
                if (AnimalTraits.IsAnimal(other.Kind)) GreetAnimalLocked(other);
                else BumpToyLocked(other, speed);
                break;
        }
    }

    private static void StepSnowball(RuntimeToy rt, float dipW, float dt)
    {
        var before = rt.X;
        // Snow grips it, so it stops much sooner than the yarn ball.
        rt.VelocityX *= MathF.Exp(-1.4f * dt);
        StepYarnBall(rt, dipW, dt);
        rt.RollAngle += (rt.X - before) / MathF.Max(6f, rt.ScaledWidth * 0.5f);
    }
}
