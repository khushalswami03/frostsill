using System.Numerics;

namespace Frostsill.Core;

public enum WeatherEffect { Snow, Rain, Storm, Leaves, Petals, Fireflies, Meteors, Mist, Cloud, Clear }
public enum WeatherPreset { Gentle, Steady, Heavy }
public enum AmbientParticleKind { Flake, Clump, Globe, Drop, Splash, Leaf, Petal, Firefly, Meteor, Mist, Cloud, Mote, Spray, Smoke, Powder, Crumb }

public readonly record struct AmbientParticle(
    Vector2 Position,
    Vector2 Velocity,
    float Size,
    float Rotation,
    float Alpha,
    AmbientParticleKind Kind,
    int Variant,
    float Age,
    float Lifetime,
    float Depth);

public readonly record struct LightningBolt(IReadOnlyList<Vector2> Points, float Intensity);
public readonly record struct PloughState(bool Active, float X, float Y, float Direction, float Speed, float Width, float Height);
public readonly record struct RollingSnowball(bool Active, Vector2 Position, float Radius);
public readonly record struct ReleasedSnowball(Vector2 Position, float Radius, Vector2 Velocity);
public enum WeatherAudioCue { None, Crunch, Thud, Brush, Whoosh, Sparkle, Thunder, Plop, Pop, Swoosh, MotorStart, MotorStop }

/// <summary>
/// Pure-C# weather and interactive atmospheric effects engine layered alongside
/// <see cref="SnowSimulation"/>. Zero WPF/Win32 dependencies so it runs identically on Windows and macOS.
/// </summary>
public sealed class WeatherEngine
{
    private const int MaxParticles = 420;
    private const int MaxBolts = 3;
    private const float ShakeWindowSeconds = 0.65f;
    private const int ShakeReversalsRequired = 3;
    private const float WindowShakeMinStroke = 20f;
    private const float WindowShakeCooldown = 0.8f;
    private const float PointerShakeMinStroke = 28f;
    private const float PointerShakeCooldown = 1.5f;
    private const float PloughWidth = 68f;
    private const float PloughHeight = 34f;
    private const float PloughSpeed = 155f;
    private const float SnowballStartRadius = 6f;
    private const float SnowballMinRadius = 9f;
    private const float SnowballMaxSpeed = 2000f;
    private const float SnowballMaxRadius = 24f;

    private readonly List<AmbientParticle> _particles = new(MaxParticles);
    private readonly List<LightningBolt> _bolts = new(MaxBolts);
    private readonly List<WeatherAudioCue> _audioCues = new(16);
    private readonly Dictionary<long, MotionTracker> _windowTrackers = new();
    private readonly MotionTracker _pointerTracker = new(PointerShakeMinStroke, PointerShakeCooldown);
    private readonly List<long> _staleBodyIds = new();
    private readonly HashSet<long> _seenBodyIds = new();

    private WeatherEffect _lastEffect = WeatherEffect.Snow;
    private bool _lastReducedMotion;
    private bool _seedAmbient = true;
    private PloughState _plough;
    private bool _ploughClearsGround;
    private float _ploughKeepDepth;
    private float _ploughMinX;
    private float _ploughMaxX;
    private float _ploughSmokeTimer;
    private float _ploughCrunchTimer;
    private RollingSnowball _snowball;
    private Vector2? _lastSnowballCursor;
    private Vector2 _snowballVelocity;
    private ReleasedSnowball? _releasedSnowball;
    private float _snowballCrunchTimer;
    private float _elapsed;
    private float _flashIntensity;
    private float _lightningTimer = 4.2f;
    private float _spawnAccumulator;
    private int _stepCount;
    private uint _randomState = 0x7A35D1C3;

    public IReadOnlyList<AmbientParticle> Particles => _particles;
    public IReadOnlyList<LightningBolt> LightningBolts => _bolts;
    public float FlashIntensity => _flashIntensity;
    public PloughState Plough => _plough;
    public RollingSnowball Snowball => _snowball;

    public static Snowfall ToSnowfall(WeatherPreset preset) => preset switch
    {
        WeatherPreset.Gentle => Snowfall.Light,
        WeatherPreset.Heavy => Snowfall.Flurry,
        _ => Snowfall.Steady
    };

    public static float DensityScale(WeatherPreset preset) => preset switch
    {
        WeatherPreset.Gentle => 0.55f,
        WeatherPreset.Heavy => 1.75f,
        _ => 1.0f
    };

    public static bool IsRainActive(WeatherEffect effect) =>
        effect is WeatherEffect.Rain or WeatherEffect.Storm;

    public void DrainAudioCues(List<WeatherAudioCue> target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_audioCues.Count == 0) return;
        target.AddRange(_audioCues);
        _audioCues.Clear();
    }

    public void Clear()
    {
        _particles.Clear();
        _bolts.Clear();
        _audioCues.Clear();
        _windowTrackers.Clear();
        _seenBodyIds.Clear();
        _staleBodyIds.Clear();
        _pointerTracker.Reset();
        _plough = default;
        _snowball = default;
        _lastSnowballCursor = null;
        _snowballVelocity = Vector2.Zero;
        _releasedSnowball = null;
        _flashIntensity = 0f;
        _lightningTimer = 4.2f;
        _spawnAccumulator = 0f;
        _seedAmbient = true;
    }

    public void ResetDetectors()
    {
        _windowTrackers.Clear();
        _pointerTracker.Reset();
        _lastSnowballCursor = null;
    }

    public void TriggerSnowGlobe(float width, float height)
    {
        width = ClampExtent(width);
        height = ClampExtent(height);
        var center = new Vector2(width * 0.5f, height * 0.5f);
        const int burstCount = 64;
        for (var i = 0; i < burstCount; i++)
        {
            var angle = NextRandom() * (MathF.PI * 2f);
            var dist = NextRandom() * MathF.Min(width, height) * 0.55f;
            var pos = new Vector2(
                Math.Clamp(center.X + MathF.Cos(angle) * dist, 8f, Math.Max(8f, width - 8f)),
                Math.Clamp(center.Y + MathF.Sin(angle) * dist, 8f, Math.Max(8f, height - 8f)));
            var swirl = new Vector2(-MathF.Sin(angle), MathF.Cos(angle)) * (60f + NextRandom() * 90f);
            var radial = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (25f + NextRandom() * 65f);
            var depth = NextRandom();
            AddParticle(new AmbientParticle(
                pos,
                swirl + radial + new Vector2(0, -18f - NextRandom() * 32f),
                Size: 1.5f + depth * 2.8f,
                Rotation: NextRandom() * MathF.PI * 2f,
                Alpha: 0.45f + depth * 0.5f,
                AmbientParticleKind.Globe,
                Variant: i % 3,
                Age: 0f,
                Lifetime: 2.2f + NextRandom() * 1.8f,
                Depth: depth));
        }
        QueueCue(WeatherAudioCue.Sparkle);
    }

    public void TriggerLightning(float width, float height)
    {
        width = ClampExtent(width);
        height = ClampExtent(height);
        var startX = width * (0.14f + NextRandom() * 0.72f);
        var points = new List<Vector2>(10);
        var x = startX;
        var y = 0f;
        var endY = height * (0.45f + NextRandom() * 0.25f);
        const int segments = 8;
        points.Add(new Vector2(x, y));
        for (var i = 1; i <= segments; i++)
        {
            var t = (float)i / segments;
            x = Math.Clamp(x + (NextRandom() * 2f - 1f) * MathF.Min(70f, width * 0.08f), 12f, Math.Max(12f, width - 12f));
            y = endY * t;
            points.Add(new Vector2(x, y));
        }
        if (_bolts.Count >= MaxBolts) _bolts.RemoveAt(0);
        _bolts.Add(new LightningBolt(points, 1.0f));
        _flashIntensity = MathF.Max(_flashIntensity, 0.85f);
        QueueCue(WeatherAudioCue.Thunder);
    }

    /// <summary>Height of the snow machine that clears deep snow. Snow is never allowed above it.</summary>
    public const float GroundMachineHeight = PloughHeight * 2.2f;

    /// <summary>Sends in a snow machine sized for a deep bank. It removes the snow instead of pushing it along.</summary>
    public void StartGroundClearing(float ledgeY, float minX, float maxX, float depth, float keepDepth, float direction = 1f)
    {
        var scale = float.IsFinite(depth) ? Math.Clamp(depth, PloughHeight, GroundMachineHeight) / PloughHeight : 1f;
        StartPlough(ledgeY, minX, maxX, direction, scale);
        _ploughClearsGround = _plough.Active;
        _ploughKeepDepth = keepDepth;
    }

    public void StartPlough(float ledgeY, float minX, float maxX, float direction = 1f, float scale = 1f)
    {
        if (!float.IsFinite(ledgeY) || !float.IsFinite(minX) || !float.IsFinite(maxX)) return;
        if (maxX < minX) (minX, maxX) = (maxX, minX);
        var dir = direction >= 0f ? 1f : -1f;
        _ploughMinX = minX;
        _ploughMaxX = maxX;
        scale = float.IsFinite(scale) ? Math.Clamp(scale, 0.5f, 3f) : 1f;
        _ploughClearsGround = false;
        var startX = dir > 0 ? minX - PloughWidth * scale * 0.6f : maxX + PloughWidth * scale * 0.6f;
        _plough = new PloughState(true, startX, ledgeY, dir, PloughSpeed, PloughWidth * scale, PloughHeight * scale);
        _ploughSmokeTimer = 0f;
        _ploughCrunchTimer = 0f;
        QueueCue(WeatherAudioCue.MotorStart);
    }

    /// <summary>
    /// Rolls a snowball under the pointer while the button is held. Letting go hands the ball over
    /// through <see cref="ConsumeReleasedSnowball"/> with the speed it had, so it can be thrown.
    /// </summary>
    public void UpdateSnowballRoll(Vector2? cursor, bool isDragging, SnowSimulation? simulation, float dt)
    {
        if (!float.IsFinite(dt) || dt < 0f) dt = 0f;
        if (isDragging && cursor is { } current && IsFinite(current))
        {
            if (!_snowball.Active)
            {
                if (simulation is not null && !simulation.HasSnowNear(current, 32f))
                    return;
                _snowball = new RollingSnowball(true, current, SnowballStartRadius);
                _lastSnowballCursor = current;
                _snowballVelocity = Vector2.Zero;
                _snowballCrunchTimer = 0f;
                return;
            }
            var prev = _lastSnowballCursor ?? current;
            var travel = Vector2.Distance(prev, current);
            _lastSnowballCursor = current;
            if (dt > 0f)
            {
                var sample = (current - prev) / MathF.Max(1f / 240f, dt);
                if (sample.LengthSquared() > SnowballMaxSpeed * SnowballMaxSpeed)
                    sample = Vector2.Normalize(sample) * SnowballMaxSpeed;
                _snowballVelocity = Vector2.Lerp(_snowballVelocity, sample, 1f - MathF.Exp(-dt / 0.034f));
            }
            var radius = _snowball.Radius;
            if (travel >= 0.5f)
            {
                // Only snow makes it bigger, so it keeps its size once it is lifted off the pile.
                var gathered = simulation?.GatherSnowballSnow(current, radius + 12f) ?? 0f;
                if (gathered > 0f)
                {
                    radius = Math.Clamp(radius + MathF.Min(travel * 0.045f + gathered * 0.015f, 1.4f),
                        SnowballStartRadius, SnowballMaxRadius);
                    _snowballCrunchTimer -= dt;
                    if (_snowballCrunchTimer <= 0f)
                    {
                        QueueCue(WeatherAudioCue.Crunch);
                        _snowballCrunchTimer = 0.28f;
                    }
                }
            }
            _snowball = new RollingSnowball(true, current, radius);
            return;
        }

        if (!_snowball.Active) return;
        if (_snowball.Radius >= SnowballMinRadius)
            _releasedSnowball = new ReleasedSnowball(_snowball.Position, _snowball.Radius, _snowballVelocity);
        _snowball = default;
        _snowballVelocity = Vector2.Zero;
        _lastSnowballCursor = null;
    }

    /// <summary>The snowball that was just let go, once.</summary>
    public ReleasedSnowball? ConsumeReleasedSnowball()
    {
        var released = _releasedSnowball;
        _releasedSnowball = null;
        return released;
    }

    /// <summary>A snowball breaks into crumbs and powder, carried on a little in the direction it was going.</summary>
    public void BurstSnowball(Vector2 position, float radius, Vector2 velocity)
    {
        if (!IsFinite(position) || !IsFinite(velocity) || !float.IsFinite(radius) || radius <= 0f) return;
        radius = MathF.Min(radius, SnowballMaxRadius);
        var carry = new Vector2(Math.Clamp(velocity.X * 0.22f, -160f, 160f), 0f);
        var count = Math.Clamp((int)(radius * 1.3f), 6, 30);
        for (var i = 0; i < count; i++)
        {
            var angle = NextRandom() * MathF.Tau;
            var reach = MathF.Sqrt(NextRandom());
            var crumb = i % 3 == 0;
            var speed = (crumb ? 70f : 110f) + NextRandom() * 120f;
            AddParticle(new AmbientParticle(
                position + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius * reach,
                carry + new Vector2(MathF.Cos(angle) * speed, MathF.Sin(angle) * speed * 0.7f - 70f),
                crumb ? 2.2f + NextRandom() * 2.6f : 2.2f + NextRandom() * 3.2f,
                NextRandom() * MathF.PI * 2f,
                0.45f + NextRandom() * 0.4f,
                crumb ? AmbientParticleKind.Crumb : AmbientParticleKind.Powder,
                i % 3,
                0f,
                0.7f + NextRandom() * 0.5f,
                0.85f));
        }
        QueueCue(WeatherAudioCue.Crunch);
    }

    public void Step(
        float dt,
        float width,
        float height,
        Vector2 wind,
        IReadOnlyList<Body> bodies,
        Vector2? cursor,
        bool isDraggingSnow,
        WeatherEffect effect,
        WeatherPreset preset,
        bool reducedMotion,
        bool pointerShakeEnabled = true,
        SnowSimulation? simulation = null,
        bool rainOverWindows = false)
    {
        if (!float.IsFinite(dt) || dt <= 0f) return;
        dt = MathF.Min(dt, 0.05f);
        width = ClampExtent(width);
        height = ClampExtent(height);
        wind = ClampWind(wind);
        _elapsed += dt;
        _stepCount++;

        if (effect != _lastEffect || reducedMotion != _lastReducedMotion)
        {
            // A cloud can take minutes to cross a wide display. Retire the previous
            // weather now, while allowing explicit globe, plough and shake effects to finish.
            _particles.RemoveAll(static p => p.Kind is not (AmbientParticleKind.Globe or
                AmbientParticleKind.Smoke or AmbientParticleKind.Spray or
                AmbientParticleKind.Powder or AmbientParticleKind.Crumb));
            _bolts.Clear();
            _flashIntensity = 0f;
            _audioCues.RemoveAll(static cue => cue == WeatherAudioCue.Thunder);
            _lastEffect = effect;
            _lastReducedMotion = reducedMotion;
            _seedAmbient = true;
            _spawnAccumulator = 0f;
            _lightningTimer = 3.0f + NextRandom() * 3.5f;
        }

        if (effect == WeatherEffect.Clear)
        {
            simulation?.Melt(dt, rate: 3.6f);
        }

        TrackWindowShakes(bodies, dt, simulation);
        if (pointerShakeEnabled && !reducedMotion)
            TrackPointerShake(cursor, width, height);
        else
            _pointerTracker.Reset();

        UpdatePlough(dt, wind, simulation);
        UpdateSnowballRoll(cursor, isDraggingSnow && effect == WeatherEffect.Snow, simulation, dt);

        if (!reducedMotion)
            SpawnAmbientParticles(dt, width, height, wind, effect, preset);

        UpdateLightning(dt, width, height, effect, reducedMotion);
        UpdateParticles(dt, width, height, wind, bodies, effect, reducedMotion, rainOverWindows);
    }

    private void TrackWindowShakes(IReadOnlyList<Body> bodies, float dt, SnowSimulation? simulation)
    {
        // Only the periodic eviction pass needs the set of live window IDs.
        var prune = _stepCount % 60 == 0;
        if (prune) _seenBodyIds.Clear();
        for (var i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            if (!body.IsValid || body.Kind != BodyKind.Window) continue;
            if (prune) _seenBodyIds.Add(body.Id);
            if (!_windowTrackers.TryGetValue(body.Id, out var tracker))
            {
                tracker = new MotionTracker(WindowShakeMinStroke, WindowShakeCooldown);
                _windowTrackers[body.Id] = tracker;
            }
            if (!tracker.Update(body.Left, _elapsed)) continue;
            var shed = simulation?.ShedSurfaceSnow(body.Id, 0.72f) ?? 0f;
            if (shed <= 0f) continue;
            QueueCue(WeatherAudioCue.Whoosh);
            var burst = Math.Clamp((int)MathF.Ceiling(shed / 45f), 8, 28);
            for (var p = 0; p < burst; p++)
            {
                var px = body.Left + NextRandom() * body.Size.X;
                var py = body.Top + 1f;
                var kind = p % 3 == 0 ? AmbientParticleKind.Crumb : AmbientParticleKind.Powder;
                AddParticle(new AmbientParticle(
                    new Vector2(px, py),
                    new Vector2((NextRandom() * 2f - 1f) * 95f, -20f - NextRandom() * 60f),
                    kind == AmbientParticleKind.Crumb ? 2.4f + NextRandom() * 2.4f : 2.0f + NextRandom() * 2.6f,
                    NextRandom() * MathF.PI * 2f,
                    0.55f + NextRandom() * 0.35f,
                    kind,
                    p % 3,
                    0f,
                    0.65f + NextRandom() * 0.65f,
                    0.7f));
            }
        }

        if (prune && _windowTrackers.Count > 0)
        {
            _staleBodyIds.Clear();
            foreach (var key in _windowTrackers.Keys)
                if (!_seenBodyIds.Contains(key)) _staleBodyIds.Add(key);
            foreach (var key in _staleBodyIds) _windowTrackers.Remove(key);
        }
    }

    private void TrackPointerShake(Vector2? cursor, float width, float height)
    {
        if (cursor is not { } current || !IsFinite(current))
        {
            _pointerTracker.Reset();
            return;
        }
        if (_pointerTracker.Update(current.X, _elapsed))
            TriggerSnowGlobe(width, height);
    }

    private void UpdatePlough(float dt, Vector2 wind, SnowSimulation? simulation)
    {
        if (!_plough.Active) return;
        var nextX = _plough.X + _plough.Direction * _plough.Speed * dt;
        _plough = _plough with { X = nextX };
        var carved = simulation is null ? 0f : _ploughClearsGround
            ? simulation.ClearGroundAt(nextX, _plough.Width, _ploughKeepDepth)
            : simulation.CarveAt(nextX, _plough.Y, _plough.Width, _plough.Height, _plough.Direction);

        _ploughSmokeTimer -= dt;
        if (_ploughSmokeTimer <= 0f)
        {
            _ploughSmokeTimer = 0.09f;
            AddParticle(new AmbientParticle(
                new Vector2(nextX - _plough.Direction * _plough.Width * 0.32f, _plough.Y - _plough.Height + 2f),
                new Vector2(-_plough.Direction * 18f + wind.X * 28f, -34f - NextRandom() * 20f),
                4.5f + NextRandom() * 3.5f,
                NextRandom() * MathF.PI * 2f,
                0.42f,
                AmbientParticleKind.Smoke,
                0,
                0f,
                1.0f + NextRandom() * 0.6f,
                0.4f));
        }

        if (carved > 0f)
        {
            _ploughCrunchTimer -= dt;
            if (_ploughCrunchTimer <= 0f)
            {
                _ploughCrunchTimer = 0.32f;
                QueueCue(WeatherAudioCue.Crunch);
            }
            for (var i = 0; i < 3; i++)
            {
                var kind = i == 0 ? AmbientParticleKind.Crumb : AmbientParticleKind.Spray;
                AddParticle(new AmbientParticle(
                    new Vector2(nextX + _plough.Direction * _plough.Width * 0.45f, _plough.Y - 6f - NextRandom() * 12f),
                    new Vector2(_plough.Direction * (70f + NextRandom() * 65f), -55f - NextRandom() * 55f),
                    kind == AmbientParticleKind.Crumb ? 2.6f + NextRandom() * 2.0f : 1.6f + NextRandom() * 2.2f,
                    NextRandom() * MathF.PI * 2f,
                    0.78f,
                    kind,
                    i,
                    0f,
                    0.45f + NextRandom() * 0.4f,
                    0.85f));
            }
        }

        if ((_plough.Direction > 0 && nextX > _ploughMaxX + _plough.Width) ||
            (_plough.Direction < 0 && nextX < _ploughMinX - _plough.Width))
        {
            _plough = default;
            QueueCue(WeatherAudioCue.MotorStop);
        }
    }

    private void SpawnAmbientParticles(float dt, float width, float height, Vector2 wind, WeatherEffect effect, WeatherPreset preset)
    {
        if (effect == WeatherEffect.Clear) return;
        var scale = DensityScale(preset);
        var rate = effect switch
        {
            WeatherEffect.Snow => 10f * scale,
            WeatherEffect.Rain => 85f * scale,
            WeatherEffect.Storm => 140f * scale,
            WeatherEffect.Leaves => 4.2f * scale,
            WeatherEffect.Petals => 7.5f * scale,
            WeatherEffect.Fireflies => 3.5f * scale,
            WeatherEffect.Meteors => 0.48f * scale,
            WeatherEffect.Mist => 1.3f * scale,
            WeatherEffect.Cloud => 0.35f * scale,
            _ => 0f
        };
        if (_seedAmbient)
        {
            _seedAmbient = false;
            // Start slow, edge-entering layers in view instead of waiting for them
            // to cross the offscreen margin. Other spawns still enter from the edges.
            if (effect is WeatherEffect.Cloud or WeatherEffect.Mist)
            {
                var count = (int)MathF.Ceiling((effect == WeatherEffect.Cloud ? 3 : 6) * scale);
                for (var i = 0; i < count && _particles.Count < MaxParticles; i++)
                {
                    SpawnForEffect(width, height, wind, effect);
                    var p = _particles[^1];
                    var x = width * (i + 0.25f + NextRandom() * 0.5f) / count;
                    var progress = p.Velocity.X >= 0f ? x / width : 1f - x / width;
                    _particles[^1] = p with { Position = new Vector2(x, p.Position.Y),
                        Age = p.Lifetime * (0.18f + progress * 0.64f) };
                }
            }
            else if (effect == WeatherEffect.Meteors && _particles.Count < MaxParticles)
                SpawnForEffect(width, height, wind, effect);
        }

        if (IsRainActive(effect))
        {
            // Budget for the entire flight and its splashes. Otherwise heavy rain
            // can evict every drop before it reaches the bottom of a tall display.
            var storm = effect == WeatherEffect.Storm;
            var meanFlight = (height + 20f) / (storm ? 680f : 540f);
            var splashSeconds = (storm ? 3 : 2) * 0.30f;
            var share = preset switch { WeatherPreset.Gentle => 0.45f, WeatherPreset.Steady => 0.75f, _ => 1f };
            rate = MathF.Min(rate, (MaxParticles - 16) * share / (meanFlight + splashSeconds));
        }
        _spawnAccumulator += rate * dt;
        var maxPerStep = effect is WeatherEffect.Rain or WeatherEffect.Storm ? 14 : 6;
        var spawned = 0;
        while (_spawnAccumulator >= 1f && spawned++ < maxPerStep)
        {
            _spawnAccumulator -= 1f;
            // At capacity, skip a new spawn rather than cutting existing paths short.
            if (_particles.Count < MaxParticles) SpawnForEffect(width, height, wind, effect);
        }
    }

    private static float DropDrift(bool storm, float windX) =>
        storm ? windX * 290f - 85f : windX * 180f - 28f;

    private static float LayerDrift(bool mist, float depth, float windX)
    {
        var speed = mist ? 12f + depth * 14f : 8f + depth * 10f;
        return (windX >= -0.05f ? speed : -speed) + windX * (mist ? 25f : 18f);
    }

    private void SpawnForEffect(float width, float height, Vector2 wind, WeatherEffect effect)
    {
        var depth = NextRandom();
        switch (effect)
        {
            case WeatherEffect.Snow:
            {
                var isClump = NextRandom() < 0.32f;
                AddParticle(new AmbientParticle(
                    new Vector2(NextRandom() * width, -8f),
                    new Vector2((NextRandom() * 2f - 1f) * 12f + wind.X * 68f, (isClump ? 38f : 18f) + depth * 32f + wind.Y * 18f),
                    isClump ? 3.2f + depth * 2.6f : 0.7f + depth * 1.1f,
                    NextRandom() * MathF.PI * 2f,
                    isClump ? 0.48f + depth * 0.35f : 0.22f + depth * 0.28f,
                    isClump ? AmbientParticleKind.Clump : AmbientParticleKind.Mote,
                    (int)(NextRandom() * 3f),
                    0f,
                    height / 18f + 4f,
                    depth));
                break;
            }
            case WeatherEffect.Rain:
            case WeatherEffect.Storm:
            {
                var heavy = effect == WeatherEffect.Storm;
                var speedY = (heavy ? 580f : 460f) + depth * (heavy ? 240f : 190f);
                var vx = DropDrift(heavy, wind.X);
                AddParticle(new AmbientParticle(
                    new Vector2(NextRandom() * (width + 200f) - 100f, -20f),
                    new Vector2(vx, speedY),
                    (heavy ? 12f : 8f) + depth * (heavy ? 12f : 8f),
                    MathF.Atan2(speedY, vx),
                    (heavy ? 0.34f : 0.26f) + depth * 0.36f,
                    AmbientParticleKind.Drop,
                    heavy ? 1 : 0,
                    0f,
                    height / 360f + 1.2f,
                    depth));
                break;
            }
            case WeatherEffect.Leaves:
                AddParticle(new AmbientParticle(
                    new Vector2(NextRandom() * width, -18f),
                    new Vector2((NextRandom() * 2f - 1f) * 24f, 34f + depth * 36f),
                    6.5f + depth * 6.5f,
                    NextRandom() * MathF.PI * 2f,
                    0.78f + depth * 0.20f,
                    AmbientParticleKind.Leaf,
                    (int)(NextRandom() * 3f),
                    0f,
                    height / 24f + 5f,
                    depth));
                break;
            case WeatherEffect.Petals:
                AddParticle(new AmbientParticle(
                    new Vector2(NextRandom() * width, -14f),
                    new Vector2((NextRandom() * 2f - 1f) * 18f, 24f + depth * 28f),
                    4.5f + depth * 4.5f,
                    NextRandom() * MathF.PI * 2f,
                    0.68f + depth * 0.26f,
                    AmbientParticleKind.Petal,
                    (int)(NextRandom() * 3f),
                    0f,
                    height / 20f + 5f,
                    depth));
                break;
            case WeatherEffect.Fireflies:
                AddParticle(new AmbientParticle(
                    new Vector2(NextRandom() * width, height * (0.18f + NextRandom() * 0.72f)),
                    new Vector2((NextRandom() * 2f - 1f) * 18f, (NextRandom() * 2f - 1f) * 14f),
                    2.6f + depth * 2.8f,
                    NextRandom() * MathF.PI * 2f,
                    0.6f,
                    AmbientParticleKind.Firefly,
                    (int)(NextRandom() * 2f),
                    0f,
                    6.0f + NextRandom() * 5.0f,
                    depth));
                break;
            case WeatherEffect.Meteors:
            {
                var goingRight = NextRandom() >= 0.3f;
                var startX = goingRight ? NextRandom() * width * 0.65f : width * (0.35f + NextRandom() * 0.65f);
                var vx = (goingRight ? 1f : -1f) * (360f + NextRandom() * 220f);
                var vy = 150f + NextRandom() * 140f;
                AddParticle(new AmbientParticle(
                    new Vector2(startX, NextRandom() * height * 0.28f),
                    new Vector2(vx, vy),
                    42f + NextRandom() * 44f,
                    MathF.Atan2(vy, vx),
                    0.95f,
                    AmbientParticleKind.Meteor,
                    0,
                    0f,
                    0.55f + NextRandom() * 0.55f,
                    0.9f));
                break;
            }
            case WeatherEffect.Mist:
            {
                var vx = LayerDrift(true, depth, wind.X);
                AddParticle(new AmbientParticle(
                    new Vector2(vx >= 0 ? -160f : width + 160f, height * (0.68f + NextRandom() * 0.28f)),
                    new Vector2(vx, (NextRandom() * 2f - 1f) * 2f),
                    90f + depth * 130f,
                    0f,
                    0.07f + depth * 0.08f,
                    AmbientParticleKind.Mist,
                    0,
                    0f,
                    (width + 360f) / 14f,
                    depth));
                break;
            }
            case WeatherEffect.Cloud:
            {
                var vx = LayerDrift(false, depth, wind.X);
                AddParticle(new AmbientParticle(
                    new Vector2(vx >= 0 ? -260f : width + 260f, height * (0.06f + NextRandom() * 0.24f)),
                    new Vector2(vx, 0f),
                    140f + depth * 180f,
                    0f,
                    0.10f + depth * 0.12f,
                    AmbientParticleKind.Cloud,
                    (int)(NextRandom() * 2f),
                    0f,
                    (width + 580f) / 10f,
                    depth));
                break;
            }
        }
    }

    private void UpdateLightning(float dt, float width, float height, WeatherEffect effect, bool reducedMotion)
    {
        if (_flashIntensity > 0f)
            _flashIntensity = MathF.Max(0f, _flashIntensity - dt * 2.8f);

        for (var i = _bolts.Count - 1; i >= 0; i--)
        {
            var nextIntensity = _bolts[i].Intensity - dt * 3.8f;
            if (nextIntensity <= 0.02f) RemoveBoltAt(i);
            else _bolts[i] = _bolts[i] with { Intensity = nextIntensity };
        }

        if (effect != WeatherEffect.Storm || reducedMotion) return;
        _lightningTimer -= dt;
        if (_lightningTimer <= 0f)
        {
            TriggerLightning(width, height);
            _lightningTimer = 4.5f + NextRandom() * 5.0f;
        }
    }

    private void UpdateParticles(float dt, float width, float height, Vector2 wind, IReadOnlyList<Body> bodies,
        WeatherEffect effect, bool reducedMotion, bool rainOverWindows)
    {
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            var age = p.Age + dt;
            if (age >= p.Lifetime)
            {
                RemoveParticleAt(i);
                continue;
            }

            var pos = p.Position;
            var vel = p.Velocity;
            var rot = p.Rotation;
            var alpha = p.Alpha;

            switch (p.Kind)
            {
                case AmbientParticleKind.Globe:
                {
                    var drag = MathF.Exp(-0.9f * dt);
                    vel = new Vector2((vel.X + MathF.Sin(age * 4f + p.Rotation) * 28f * dt + wind.X * 24f * dt) * drag,
                        (vel.Y + 42f * dt) * drag);
                    pos += vel * dt;
                    break;
                }
                case AmbientParticleKind.Drop:
                {
                    var prevPos = pos;
                    vel.X = DropDrift(effect == WeatherEffect.Storm, wind.X);
                    pos += vel * dt;
                    if (TryFindDropImpact(prevPos, pos, height, bodies, rainOverWindows, out var hitPos))
                    {
                        // Retire first. Splash emission must never evict a different drop
                        // and shift the indices in this reverse traversal.
                        RemoveParticleAt(i);
                        if (hitPos.X >= 0 && hitPos.X <= width)
                            SpawnSplashes(hitPos, effect == WeatherEffect.Storm ? 3 : 2);
                        continue;
                    }
                    break;
                }
                case AmbientParticleKind.Splash:
                case AmbientParticleKind.Spray:
                case AmbientParticleKind.Crumb:
                case AmbientParticleKind.Powder:
                {
                    var gravity = p.Kind switch
                    {
                        AmbientParticleKind.Splash => 380f,
                        AmbientParticleKind.Crumb => 320f,
                        AmbientParticleKind.Powder => 120f,
                        _ => 210f
                    };
                    var drag = MathF.Exp((p.Kind == AmbientParticleKind.Powder ? -2.8f : -1.2f) * dt);
                    vel = new Vector2((vel.X + wind.X * 45f * dt) * drag, (vel.Y + gravity * dt) * drag);
                    pos += vel * dt;
                    break;
                }
                case AmbientParticleKind.Leaf:
                case AmbientParticleKind.Petal:
                {
                    var sway = MathF.Sin(age * (p.Kind == AmbientParticleKind.Leaf ? 2.4f : 1.8f) + p.Variant * 2.1f) * 38f;
                    var drift = wind.X * (p.Kind == AmbientParticleKind.Leaf ? 94f : 79f);
                    pos += new Vector2(vel.X + sway + drift, vel.Y) * dt;
                    rot += (p.Kind == AmbientParticleKind.Leaf ? 1.9f : 1.1f) * dt * (p.Variant % 2 == 0 ? 1f : -1f);
                    break;
                }
                case AmbientParticleKind.Mist:
                case AmbientParticleKind.Cloud:
                {
                    // Existing, long-lived layers respond to a wind reversal as well.
                    vel.X = LayerDrift(p.Kind == AmbientParticleKind.Mist, p.Depth, wind.X);
                    pos += vel * dt;
                    if ((vel.X < 0 && pos.X + p.Size < 0) || (vel.X > 0 && pos.X - p.Size > width))
                    {
                        RemoveParticleAt(i);
                        continue;
                    }
                    break;
                }
                case AmbientParticleKind.Firefly:
                {
                    vel += new Vector2(MathF.Sin(age * 1.3f + p.Rotation) * 14f, MathF.Cos(age * 1.7f + p.Rotation) * 12f) * dt;
                    var speed = vel.Length();
                    if (speed > 26f) vel *= 26f / speed;
                    pos += vel * dt;
                    alpha = reducedMotion ? 0.55f : 0.15f + 0.80f * (0.5f + 0.5f * MathF.Sin(age * 3.1f + p.Rotation));
                    break;
                }
                case AmbientParticleKind.Smoke:
                    vel = new Vector2(vel.X + wind.X * 24f * dt, vel.Y * MathF.Exp(-0.4f * dt));
                    pos += vel * dt;
                    p = p with { Size = p.Size + dt * 9f };
                    break;
                default:
                    pos += vel * dt;
                    break;
            }

            if (p.Kind is AmbientParticleKind.Flake or AmbientParticleKind.Clump or AmbientParticleKind.Mote or AmbientParticleKind.Leaf or AmbientParticleKind.Petal)
            {
                if (pos.X < -24f) pos.X += width + 48f;
                else if (pos.X > width + 24f) pos.X -= width + 48f;
            }

            if (pos.Y > height + 40f && p.Kind is not (AmbientParticleKind.Mist or AmbientParticleKind.Cloud))
            {
                RemoveParticleAt(i);
                continue;
            }

            _particles[i] = p with { Position = pos, Velocity = vel, Rotation = rot, Alpha = alpha, Age = age };
        }
    }

    private static bool TryFindDropImpact(Vector2 start, Vector2 end, float height, IReadOnlyList<Body> bodies,
        bool rainOverWindows, out Vector2 hit)
    {
        hit = default;
        if (end.Y <= start.Y) return false;
        var bestT = 2f;
        if (end.Y >= height && start.Y <= height)
        {
            var t = (height - start.Y) / MathF.Max(0.001f, end.Y - start.Y);
            if (t < bestT)
            {
                bestT = t;
                hit = new Vector2(start.X + (end.X - start.X) * t, height);
            }
        }
        for (var i = 0; i < bodies.Count; i++)
        {
            var body = bodies[i];
            if (start.Y > body.Top || end.Y < body.Top || !body.IsValid) continue;
            if (rainOverWindows && body.Kind is BodyKind.Window or BodyKind.Search or BodyKind.Cover) continue;
            var t = (body.Top - start.Y) / MathF.Max(0.001f, end.Y - start.Y);
            if (t < 0f || t >= bestT) continue;
            var x = start.X + (end.X - start.X) * t;
            if (x >= body.Left && x <= body.Right)
            {
                bestT = t;
                hit = new Vector2(x, body.Top);
            }
        }
        return bestT <= 1f;
    }

    private void SpawnSplashes(Vector2 origin, int count)
    {
        for (var i = 0; i < count && _particles.Count < MaxParticles; i++)
        {
            AddParticle(new AmbientParticle(
                origin,
                new Vector2((NextRandom() * 2f - 1f) * 65f, -55f - NextRandom() * 65f),
                1.6f + NextRandom() * 1.4f,
                0f,
                0.55f,
                AmbientParticleKind.Splash,
                0,
                0f,
                0.22f + NextRandom() * 0.16f,
                0.8f));
        }
    }

    private void RemoveParticleAt(int index)
    {
        var last = _particles.Count - 1;
        if (index < last) _particles[index] = _particles[last];
        _particles.RemoveAt(last);
    }

    private void RemoveBoltAt(int index)
    {
        var last = _bolts.Count - 1;
        if (index < last) _bolts[index] = _bolts[last];
        _bolts.RemoveAt(last);
    }

    private void AddParticle(AmbientParticle particle)
    {
        if (!IsFinite(particle.Position) || !IsFinite(particle.Velocity)) return;
        if (_particles.Count >= MaxParticles)
            _particles.RemoveAt(0);
        _particles.Add(particle);
    }

    private void QueueCue(WeatherAudioCue cue)
    {
        if (_audioCues.Count < 32) _audioCues.Add(cue);
    }

    private static float ClampExtent(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 1f, 8192f) : 1024f;

    private static Vector2 ClampWind(Vector2 wind) =>
        IsFinite(wind) ? Vector2.Clamp(wind, new Vector2(-1f), new Vector2(1f)) : Vector2.Zero;

    private static bool IsFinite(Vector2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y);

    private float NextRandom()
    {
        var value = _randomState;
        value ^= value << 13;
        value ^= value >> 17;
        value ^= value << 5;
        _randomState = value == 0 ? 0x7A35D1C3 : value;
        return _randomState / (float)uint.MaxValue;
    }

    private sealed class MotionTracker(float minStroke, float cooldownSeconds)
    {
        private readonly Queue<float> _reversals = new(8);
        private float? _lastX;
        private float _anchorX;
        private int _direction;
        private float _cooldownUntil = float.NegativeInfinity;

        public void Reset()
        {
            _lastX = null;
            _direction = 0;
            _reversals.Clear();
        }

        public bool Update(float x, float now)
        {
            if (!float.IsFinite(x)) return false;
            while (_reversals.Count > 0 && now - _reversals.Peek() > ShakeWindowSeconds)
                _reversals.Dequeue();

            if (_lastX is null)
            {
                _lastX = x;
                _anchorX = x;
                _direction = 0;
                return false;
            }

            var delta = x - _lastX.Value;
            _lastX = x;
            if (MathF.Abs(delta) < 1f) return false;

            var dir = delta > 0 ? 1 : -1;
            if (_direction == 0)
            {
                _direction = dir;
                _anchorX = x - delta;
                return false;
            }

            if (dir != _direction)
            {
                var stroke = MathF.Abs((x - delta) - _anchorX);
                if (stroke >= minStroke)
                {
                    _reversals.Enqueue(now);
                    _direction = dir;
                    _anchorX = x - delta;
                    if (_reversals.Count >= ShakeReversalsRequired && now >= _cooldownUntil)
                    {
                        _reversals.Clear();
                        _cooldownUntil = now + cooldownSeconds;
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
