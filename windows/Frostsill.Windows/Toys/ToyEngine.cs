using System.Numerics;
using Frostsill.Core;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Toys;

/// <summary>
/// Thread-safe simulation, AI, hit-testing, drag handling, and persistence coordinator
/// for all interactive desktop toys.
/// </summary>
public sealed partial class ToyEngine
{
    private const float MaxDeltaSeconds = 0.25f;
    private const float MaxSubstepSeconds = 1f / 120f;
    private const int MaxSubsteps = 30;
    private const int MaxAudioCues = 64;
    private const float FlickThreshold = 470f; // DIP/s
    private const float MinFlickTravel = 25f;
    private const float DragSnapDip = 32f;
    private const float FloatMinNormY = 0.07f;
    private const float FloatMaxNormY = 0.42f;
    private const float DefaultFloatNormY = 0.14f;

    private readonly object _gate = new();
    private readonly object _saveGate = new();
    private long _saveSequence;
    private long _lastSavedSequence;
    private readonly ToyStore _store;
    private readonly List<PlacedToy> _placed = new();
    private readonly Dictionary<Guid, RuntimeToy> _runtime = new();
    private readonly Queue<ToyAudioCue> _audioQueue = new(MaxAudioCues);
    private readonly List<RuntimeToy> _screenScratch = new(16);
    private readonly Dictionary<string, (float Width, float Height)> _lastScreenSizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Vector2> _prevCursors = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Body>> _bodiesByScreen = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _activeScreenIdsScratch = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _staleScreenIdsScratch = new(8);
    private readonly List<Body> _lastPrimaryBodies = new(32);

    private uint _rng = 0x7F4A7C15u;
    private uint _interactionCounter;
    private Vector2? _prevCursor;
    private Guid? _draggingId;
    private Vector2 _dragOffset;
    private Vector2 _dragStart;
    private Vector2 _dragVelocity;
    private float _dragTravel;
    private bool _saveLanding;
    private bool _hasLastBodies;

    public static IReadOnlyList<ToyCatalogEntry> Catalog => ToyCatalog.All;

    public event Action? Changed;

    public int Count
    {
        get
        {
            lock (_gate) return _placed.Count;
        }
    }

    public bool HasLitStove
    {
        get
        {
            lock (_gate)
            {
                for (var i = 0; i < _placed.Count; i++)
                {
                    if (_placed[i].Kind == ToyKind.Stove && _placed[i].IsLit)
                        return true;
                }
                return false;
            }
        }
    }

    public ToyEngine(ToyStore? store = null)
    {
        _store = store ?? new ToyStore();
        var loaded = _store.Load();
        lock (_gate)
        {
            for (var i = 0; i < loaded.Count && _placed.Count < ToyStore.MaxToys; i++)
            {
                var item = loaded[i];
                if (!item.Normalize()) continue;
                _placed.Add(item);
                _runtime[item.Id] = CreateRuntime(item, 1920f, 1080f, WalrusCoatStyle.Slate);
            }
        }
    }

    internal void SetSeed(uint seed)
    {
        lock (_gate)
        {
            _rng = seed == 0 ? 0x9E3779B9u : seed;
        }
    }

    public IReadOnlyList<PlacedToy> GetPlacedToys()
    {
        lock (_gate)
        {
            var copy = new List<PlacedToy>(_placed.Count);
            for (var i = 0; i < _placed.Count; i++)
                copy.Add(_placed[i].Clone());
            return copy;
        }
    }

    public Guid Spawn(ToyKind kind, DesktopScreen screen, double? normX = null)
    {
        if (!Enum.IsDefined(kind)) return Guid.Empty;
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) return Guid.Empty;

        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        Guid id;
        lock (_gate)
        {
            if (_placed.Count >= ToyStore.MaxToys) return Guid.Empty;

            var entry = ToyCatalog.Get(kind);
            var x = normX.HasValue && double.IsFinite(normX.Value)
                ? Math.Clamp(normX.Value, 0.04, 0.96)
                : ChooseSpreadNormX(screen.Id, kind);
            var y = entry.FloatsHigh ? DefaultFloatNormY : 1.0;

            id = Guid.NewGuid();
            var placed = new PlacedToy
            {
                Id = id,
                Kind = kind,
                ScreenId = screen.Id.Trim(),
                NormalizedX = x,
                NormalizedY = y,
                IsLit = true,
                // Each extra animal of a kind gets another coat.
                StyleVariant = AnimalTraits.IsAnimal(kind) ? _placed.Count(p => p.Kind == kind) % 3 : 0,
                Scale = 1f
            };
            placed.Normalize();
            _placed.Add(placed);

            var rt = CreateRuntime(placed, dipW, dipH, WalrusCoatStyle.Slate);
            SyncPlacementPosition(rt, dipW, dipH, GetBodiesForScreenLocked(screen.Id, dipW, dipH));
            if (AnimalTraits.IsAnimal(kind))
            {
                rt.AnimalState = AnimalState.Happy;
                rt.AnimalTimer = 1.6f;
                rt.VoiceTimer = AnimalTraits.Get(kind).VoiceSeconds;
                rt.Facing = x > 0.5 ? -1f : 1f;
            }
            else if (kind == ToyKind.Hedgehog)
            {
                rt.HedgehogState = HedgehogState.Enter;
                rt.HedgehogStateTimer = 1.4f;
                rt.Facing = x > 0.5 ? -1f : 1f;
            }
            else if (kind == ToyKind.PaperCrane)
            {
                rt.FlapStrength = 1f;
            }
            else if (kind == ToyKind.Walrus || kind == ToyKind.Puffin)
            {
                rt.PairState = PairState.Wave;
                rt.PairStateTimer = 1.8f;
            }
            SpawnSparkleBurst(rt, rt.X, rt.BaseY - rt.ScaledHeight * 0.55f, 4);

            _runtime[id] = rt;
            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            EnqueueCueLocked(kind switch
            {
                ToyKind.Stove => ToyAudioCue.FireStart,
                ToyKind.Balloon or ToyKind.PaperCrane => ToyAudioCue.Swoosh,
                ToyKind.AuroraJar => ToyAudioCue.Tink,
                ToyKind.Chimes => ToyAudioCue.Chime,
                ToyKind.CurlingStone => ToyAudioCue.Swoosh,
                ToyKind.Snowball => ToyAudioCue.Crunch,
                ToyKind.YarnBall => ToyAudioCue.Pop,
                ToyKind.Walrus or ToyKind.Puffin => ToyAudioCue.Hoo,
                _ when AnimalTraits.IsAnimal(kind) => AnimalTraits.Get(kind).Voice,
                _ => ToyAudioCue.Plop
            });
            snapshot = ClonePlacedLocked();
            saveSequence = ++_saveSequence;
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        Changed?.Invoke();
        return id;
    }

    public Guid SpawnSnowOwlAt(DesktopScreen screen, Vector2 position)
    {
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) return Guid.Empty;
        if (!IsFinite(position)) return Guid.Empty;

        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        Guid id;
        lock (_gate)
        {
            if (_placed.Count >= ToyStore.MaxToys) return Guid.Empty;

            var entry = ToyCatalog.Get(ToyKind.SnowOwl);
            var halfW = entry.Width * 0.5f;
            var normX = Math.Clamp(Math.Clamp(position.X, halfW, MathF.Max(halfW, dipW - halfW)) / dipW, 0.03, 0.97);
            var groundY = ResolveGroundY(GetBodiesForScreenLocked(screen.Id, dipW, dipH), Math.Clamp(position.X, 0f, dipW), dipH);
            var dropY = Math.Clamp(position.Y, MathF.Min(entry.Height * 0.5f, groundY), groundY);
            var normY = groundY - dropY <= DragSnapDip
                ? 1.0
                : Math.Clamp(dropY / dipH, 0.15, 1.0);

            id = Guid.NewGuid();
            var placed = new PlacedToy
            {
                Id = id,
                Kind = ToyKind.SnowOwl,
                ScreenId = screen.Id.Trim(),
                NormalizedX = normX,
                NormalizedY = normY,
                IsLit = true,
                StyleVariant = (int)(NextRandom() % (uint)PlacedToy.SnowOwlVariantCount),
                Scale = 1f
            };
            placed.Normalize();
            _placed.Add(placed);

            var rt = CreateRuntime(placed, dipW, dipH, WalrusCoatStyle.Slate);
            SyncPlacementPosition(rt, dipW, dipH, GetBodiesForScreenLocked(screen.Id, dipW, dipH));
            rt.SquashX = 1.18f;
            rt.SquashY = 0.84f;
            SpawnSparkleBurst(rt, rt.X, rt.BaseY - rt.ScaledHeight * 0.6f, 5);

            _runtime[id] = rt;
            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            EnqueueCueLocked(ToyAudioCue.Pop);
            snapshot = ClonePlacedLocked();
            saveSequence = ++_saveSequence;
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        Changed?.Invoke();
        return id;
    }

    public bool Remove(Guid id)
    {
        if (id == Guid.Empty) return false;
        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        lock (_gate)
        {
            var index = FindPlacedIndexLocked(id);
            if (index < 0) return false;

            var hadFire = HasLitStoveLocked();
            _placed.RemoveAt(index);
            _runtime.Remove(id);
            if (_draggingId == id) _draggingId = null;
            if (hadFire && !HasLitStoveLocked())
                EnqueueCueLocked(ToyAudioCue.FireStop);
            snapshot = ClonePlacedLocked();
            saveSequence = ++_saveSequence;
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        Changed?.Invoke();
        return true;
    }

    public bool SetScale(Guid id, float scale)
    {
        if (id == Guid.Empty || !float.IsFinite(scale)) return false;
        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        var changed = false;
        lock (_gate)
        {
            var index = FindPlacedIndexLocked(id);
            if (index < 0 || !_runtime.TryGetValue(id, out var rt)) return false;
            var placed = _placed[index];
            var clamped = Math.Clamp(scale, PlacedToy.MinScale, PlacedToy.MaxScaleFor(placed.Kind));
            if (MathF.Abs(placed.Scale - clamped) < 0.0001f && MathF.Abs(rt.Scale - clamped) < 0.0001f)
                return true;

            placed.Scale = clamped;
            rt.Scale = clamped;
            if (_lastScreenSizes.TryGetValue(rt.ScreenId, out var size) && !rt.IsDragging && !rt.InFlight)
            {
                var bodies = GetBodiesForScreenLocked(rt.ScreenId, size.Width, size.Height);
                SyncPlacementPosition(rt, size.Width, size.Height, bodies);
            }
            snapshot = ClonePlacedLocked();
            saveSequence = ++_saveSequence;
            changed = true;
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        if (changed) Changed?.Invoke();
        return true;
    }

    public void PutAllAway()
    {
        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        var changed = false;
        lock (_gate)
        {
            if (_placed.Count == 0 && _runtime.Count == 0) return;
            var hadFire = HasLitStoveLocked();
            _placed.Clear();
            _runtime.Clear();
            _draggingId = null;
            if (hadFire) EnqueueCueLocked(ToyAudioCue.FireStop);
            snapshot = Array.Empty<PlacedToy>();
            saveSequence = ++_saveSequence;
            changed = true;
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        if (changed) Changed?.Invoke();
    }

    public void DrainAudioCues(List<ToyAudioCue> target)
    {
        ArgumentNullException.ThrowIfNull(target);
        lock (_gate)
        {
            while (_audioQueue.Count > 0)
                target.Add(_audioQueue.Dequeue());
        }
    }

    public void SnapshotScreen(DesktopScreen screen, List<RuntimeToy> target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH))
        {
            target.Clear();
            return;
        }

        lock (_gate)
        {
            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            _screenScratch.Clear();
            for (var i = 0; i < _placed.Count; i++)
            {
                var p = _placed[i];
                if (!string.Equals(p.ScreenId, screen.Id, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (_runtime.TryGetValue(p.Id, out var rt))
                {
                    _screenScratch.Add(rt);
                }
            }

            _screenScratch.Sort(CompareDrawOrder);

            var needed = _screenScratch.Count;
            while (target.Count < needed) target.Add(new RuntimeToy());
            if (target.Count > needed) target.RemoveRange(needed, target.Count - needed);
            for (var i = 0; i < needed; i++)
                _screenScratch[i].CopyTo(target[i]);
            _screenScratch.Clear();
        }
    }

    public void Update(
        IReadOnlyList<DesktopScreen> screens,
        IReadOnlyList<Body> bodies,
        Vector2? cursor,
        float dt,
        bool reducedMotion,
        WalrusCoatStyle walrusCoat)
    {
        if (screens is null || screens.Count == 0) return;
        if (!float.IsFinite(dt) || dt <= 0f) return;
        dt = Math.Clamp(dt, 0f, MaxDeltaSeconds);
        if (!Enum.IsDefined(walrusCoat)) walrusCoat = WalrusCoatStyle.Slate;

        Vector2? cleanCursor = cursor.HasValue && IsFinite(cursor.Value) ? cursor.Value : null;
        PlacedToy[]? landing = null;
        bool changed;
        long saveSequence = 0;
        lock (_gate)
        {
            var cursorSpeed = 0f;
            if (cleanCursor.HasValue && _prevCursor.HasValue)
            {
                var delta = cleanCursor.Value - _prevCursor.Value;
                var dist = delta.Length();
                if (float.IsFinite(dist))
                    cursorSpeed = dist / MathF.Max(dt, 1f / 240f);
            }
            _prevCursor = cleanCursor;

            if (bodies is not null)
            {
                _lastPrimaryBodies.Clear();
                for (var i = 0; i < bodies.Count && i < 256; i++)
                {
                    if (bodies[i].IsValid) _lastPrimaryBodies.Add(bodies[i]);
                }
                _hasLastBodies = true;
            }

            _activeScreenIdsScratch.Clear();
            var steps = Math.Clamp((int)MathF.Ceiling(dt / MaxSubstepSeconds), 1, MaxSubsteps);
            var stepDt = dt / steps;

            for (var s = 0; s < screens.Count; s++)
            {
                var screen = screens[s];
                if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) continue;
                _activeScreenIdsScratch.Add(screen.Id);
                EnsureScreenSizeLocked(screen.Id, dipW, dipH);

                IReadOnlyList<Body> screenBodies = GetBodiesForScreenLocked(screen.Id, dipW, dipH);

                UpdateScreenLocked(screen, dipW, dipH, screenBodies, cleanCursor, cursorSpeed, steps, stepDt, reducedMotion, walrusCoat);
            }
            if (_activeScreenIdsScratch.Count > 0)
                PruneDisconnectedScreensLocked(_activeScreenIdsScratch);
            landing = TakeLandingSnapshotLocked(out saveSequence);
            changed = TakeToysChangedLocked();
        }
        if (landing is not null) SaveSnapshot(landing, saveSequence);
        if (changed) Changed?.Invoke();
    }

    public void UpdateScreen(
        DesktopScreen screen,
        IReadOnlyList<Body> bodies,
        Vector2? cursor,
        float dt,
        bool reducedMotion,
        WalrusCoatStyle walrusCoat,
        Func<long?, float, float>? snowDepth = null)
    {
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) return;
        if (!float.IsFinite(dt) || dt <= 0f) return;
        dt = Math.Clamp(dt, 0f, MaxDeltaSeconds);
        if (!Enum.IsDefined(walrusCoat)) walrusCoat = WalrusCoatStyle.Slate;

        Vector2? cleanCursor = cursor.HasValue && IsFinite(cursor.Value) ? cursor.Value : null;
        PlacedToy[]? landing = null;
        bool changed;
        long saveSequence = 0;
        lock (_gate)
        {
            var cursorSpeed = 0f;
            if (cleanCursor.HasValue)
            {
                if (_prevCursors.TryGetValue(screen.Id, out var prevCursor))
                {
                    var delta = cleanCursor.Value - prevCursor;
                    var dist = delta.Length();
                    if (float.IsFinite(dist))
                        cursorSpeed = dist / MathF.Max(dt, 1f / 240f);
                }
                _prevCursors[screen.Id] = cleanCursor.Value;
            }
            else
            {
                _prevCursors.Remove(screen.Id);
            }

            _snowDepth = snowDepth;
            if (!_bodiesByScreen.TryGetValue(screen.Id, out var screenBodies))
            {
                screenBodies = new List<Body>(32);
                _bodiesByScreen[screen.Id] = screenBodies;
            }
            screenBodies.Clear();
            if (bodies is not null)
            {
                for (var i = 0; i < bodies.Count && i < 256; i++)
                {
                    if (bodies[i].IsValid) screenBodies.Add(bodies[i]);
                }
            }

            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            var steps = Math.Clamp((int)MathF.Ceiling(dt / MaxSubstepSeconds), 1, MaxSubsteps);
            var stepDt = dt / steps;
            UpdateScreenLocked(screen, dipW, dipH, screenBodies, cleanCursor, cursorSpeed, steps, stepDt, reducedMotion, walrusCoat);
            landing = TakeLandingSnapshotLocked(out saveSequence);
            changed = TakeToysChangedLocked();
        }
        if (landing is not null) SaveSnapshot(landing, saveSequence);
        if (changed) Changed?.Invoke();
    }

    internal bool HasToysOnScreen(string screenId)
    {
        if (string.IsNullOrWhiteSpace(screenId)) return false;
        lock (_gate)
        {
            for (var i = 0; i < _placed.Count; i++)
            {
                if (string.Equals(_placed[i].ScreenId, screenId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }

    internal void PruneDisconnectedScreens(IReadOnlyCollection<string> activeScreenIds)
    {
        ArgumentNullException.ThrowIfNull(activeScreenIds);
        lock (_gate)
        {
            _activeScreenIdsScratch.Clear();
            foreach (var id in activeScreenIds)
                if (!string.IsNullOrWhiteSpace(id)) _activeScreenIdsScratch.Add(id);
            PruneDisconnectedScreensLocked(_activeScreenIdsScratch);
            _activeScreenIdsScratch.Clear();
        }
    }

    private void PruneDisconnectedScreensLocked(HashSet<string> activeScreenIds)
    {
        PruneDictionaryKeysLocked(_lastScreenSizes, activeScreenIds);
        PruneDictionaryKeysLocked(_prevCursors, activeScreenIds);
        PruneDictionaryKeysLocked(_bodiesByScreen, activeScreenIds);
    }

    private void PruneDictionaryKeysLocked<TValue>(Dictionary<string, TValue> dict, HashSet<string> activeScreenIds)
    {
        if (dict.Count == 0) return;
        _staleScreenIdsScratch.Clear();
        foreach (var key in dict.Keys)
            if (!activeScreenIds.Contains(key)) _staleScreenIdsScratch.Add(key);
        for (var i = 0; i < _staleScreenIdsScratch.Count; i++)
            dict.Remove(_staleScreenIdsScratch[i]);
        _staleScreenIdsScratch.Clear();
    }

    private PlacedToy[]? TakeLandingSnapshotLocked(out long saveSequence)
    {
        if (!_saveLanding)
        {
            saveSequence = 0;
            return null;
        }
        _saveLanding = false;
        saveSequence = ++_saveSequence;
        return ClonePlacedLocked();
    }

    private void SaveSnapshot(PlacedToy[] snapshot, long sequence)
    {
        lock (_saveGate)
        {
            if (sequence <= _lastSavedSequence) return;
            if (_store.Save(snapshot))
                _lastSavedSequence = sequence;
        }
    }

    private void UpdateScreenLocked(
        DesktopScreen screen,
        float dipW,
        float dipH,
        IReadOnlyList<Body> screenBodies,
        Vector2? cleanCursor,
        float cursorSpeed,
        int steps,
        float stepDt,
        bool reducedMotion,
        WalrusCoatStyle walrusCoat)
    {
        _screenScratch.Clear();
        for (var i = 0; i < _placed.Count; i++)
        {
            var p = _placed[i];
            if (!string.Equals(p.ScreenId, screen.Id, StringComparison.OrdinalIgnoreCase)) continue;
            if (_runtime.TryGetValue(p.Id, out var rt))
                _screenScratch.Add(rt);
        }
        if (_screenScratch.Count == 0) return;

        for (var step = 0; step < steps; step++)
        {
            for (var i = 0; i < _screenScratch.Count; i++)
                if (!_screenScratch[i].IsGone) StepToyLocked(_screenScratch[i], dipW, dipH, screenBodies, cleanCursor, cursorSpeed, stepDt, reducedMotion, walrusCoat);

            if (!reducedMotion && _screenScratch.Count > 1)
            {
                foreach (var rt in _screenScratch)
                {
                    if (rt.IsGone) continue;
                    if (rt.Kind == ToyKind.YarnBall) StepBallPlay(_screenScratch, rt);
                    else if (rt.Kind == ToyKind.Snowball) StepSnowballContact(_screenScratch, rt);
                    else if (rt.Kind == ToyKind.CurlingStone) StepStoneKnock(_screenScratch, rt);
                }
            }
            StepFishCatchLocked(_screenScratch, stepDt, reducedMotion);
        }
        _screenScratch.Clear();
    }

    public Guid? HitTest(DesktopScreen screen, Vector2 point)
    {
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) return null;
        if (!IsFinite(point)) return null;

        lock (_gate)
        {
            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            _screenScratch.Clear();
            for (var i = 0; i < _placed.Count; i++)
            {
                var p = _placed[i];
                if (!string.Equals(p.ScreenId, screen.Id, StringComparison.OrdinalIgnoreCase)) continue;
                if (_runtime.TryGetValue(p.Id, out var rt))
                {
                    _screenScratch.Add(rt);
                }
            }

            _screenScratch.Sort(CompareDrawOrder);
            for (var i = _screenScratch.Count - 1; i >= 0; i--)
            {
                if (_screenScratch[i].HitBounds.Contains(point.X, point.Y))
                {
                    var hitId = _screenScratch[i].Id;
                    _screenScratch.Clear();
                    return hitId;
                }
            }
            _screenScratch.Clear();
            return null;
        }
    }

    public bool Click(DesktopScreen screen, Vector2 point)
    {
        var hit = HitTest(screen, point);
        if (!hit.HasValue) return false;

        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        var changed = false;

        lock (_gate)
        {
            var index = FindPlacedIndexLocked(hit.Value);
            if (index < 0 || !_runtime.TryGetValue(hit.Value, out var rt)) return false;
            var placed = _placed[index];
            _interactionCounter++;

            switch (rt.Kind)
            {
                case ToyKind.Chimes:
                    rt.ChimeVelocity = Math.Clamp(rt.ChimeVelocity + ((_interactionCounter & 1) == 0 ? 7.5f : -7.5f), -12f, 12f);
                    rt.SquashX = 1.04f;
                    rt.SquashY = 0.96f;
                    SpawnSparkleBurst(rt, rt.X, rt.BaseY - rt.ScaledHeight * 0.56f, 6);
                    EnqueueCueLocked((_interactionCounter & 1) == 0 ? ToyAudioCue.Ding : ToyAudioCue.Chime);
                    break;

                case ToyKind.Stove:
                    placed.IsLit = !placed.IsLit;
                    rt.IsLit = placed.IsLit;
                    EnqueueCueLocked(placed.IsLit ? ToyAudioCue.FireStart : ToyAudioCue.FireStop);
                    snapshot = ClonePlacedLocked();
                    saveSequence = ++_saveSequence;
                    changed = true;
                    break;

                case ToyKind.AuroraJar:
                    placed.IsLit = !placed.IsLit;
                    rt.IsLit = placed.IsLit;
                    rt.SquashX = 1.06f;
                    rt.SquashY = 0.95f;
                    if (placed.IsLit)
                        SpawnSparkleBurst(rt, rt.X, rt.BaseY - rt.ScaledHeight * 0.6f, 4);
                    EnqueueCueLocked(ToyAudioCue.Tink);
                    snapshot = ClonePlacedLocked();
                    saveSequence = ++_saveSequence;
                    changed = true;
                    break;

                case ToyKind.Seal:
                    if (rt.SealState is SealState.Hidden or SealState.Sinking)
                    {
                        rt.SealState = SealState.Rising;
                        rt.SealStateTimer = 0.7f;
                        EnqueueCueLocked(ToyAudioCue.Plop);
                    }
                    else
                    {
                        rt.SealState = SealState.Bark;
                        rt.SealStateTimer = 1.1f;
                        EnqueueCueLocked(ToyAudioCue.Hoo);
                    }
                    break;

                case ToyKind.Hedgehog:
                    rt.SquashX = 1.12f;
                    rt.SquashY = 0.89f;
                    if (rt.HedgehogState == HedgehogState.Roll)
                    {
                        rt.HedgehogState = HedgehogState.Hop;
                        rt.HedgehogStateTimer = 0.72f;
                        rt.VelocityY = -200f;
                        EnqueueCueLocked(ToyAudioCue.Pop);
                    }
                    else
                    {
                        rt.Facing = MathF.Abs(point.X - rt.X) > 4f ? (point.X < rt.X ? 1f : -1f) : rt.Facing;
                        rt.HedgehogState = HedgehogState.Roll;
                        rt.HedgehogStateTimer = 1.1f;
                        rt.VelocityX = rt.Facing * 230f;
                        EnqueueCueLocked(ToyAudioCue.Swoosh);
                    }
                    break;

                case ToyKind.CurlingStone:
                {
                    var pushDir = MathF.Abs(point.X - rt.X) > 4f
                        ? (point.X < rt.X ? 1f : -1f)
                        : rt.Facing;
                    rt.Facing = pushDir;
                    rt.VelocityX = Math.Clamp(rt.VelocityX + pushDir * 280f, -420f, 420f);
                    rt.SquashX = 1.08f;
                    rt.SquashY = 0.93f;
                    EnqueueCueLocked(ToyAudioCue.Swoosh);
                    break;
                }

                case ToyKind.Balloon:
                    rt.Burner = 1f;
                    rt.LiftVelocity = MathF.Max(rt.LiftVelocity - 85f, -140f);
                    rt.SwayVelocity = Math.Clamp(rt.SwayVelocity + ((_interactionCounter & 1) == 0 ? 0.5f : -0.5f), -1.2f, 1.2f);
                    if (rt.PuffCooldown <= 0f)
                    {
                        EnqueueCueLocked(ToyAudioCue.Swoosh);
                        rt.PuffCooldown = 0.45f;
                    }
                    break;

                case ToyKind.YarnBall:
                {
                    var pushDir = MathF.Abs(point.X - rt.X) > 2f
                        ? (point.X < rt.X ? 1f : -1f)
                        : ((_interactionCounter & 1) == 0 ? 1f : -1f);
                    rt.VelocityX = Math.Clamp(rt.VelocityX + pushDir * 260f, -380f, 380f);
                    rt.SquashX = 1.12f;
                    rt.SquashY = 0.89f;
                    EnqueueCueLocked((_interactionCounter & 1) == 0 ? ToyAudioCue.Plop : ToyAudioCue.Pop);
                    break;
                }

                case ToyKind.SnowOwl:
                    placed.StyleVariant = (placed.StyleVariant + 1) % PlacedToy.SnowOwlVariantCount;
                    rt.StyleVariant = placed.StyleVariant;
                    rt.SquashX = 1.18f;
                    rt.SquashY = 0.84f;
                    SpawnSparkleBurst(rt, rt.X, rt.BaseY - rt.ScaledHeight * 0.72f, 5);
                    EnqueueCueLocked((_interactionCounter & 1) == 0 ? ToyAudioCue.Pop : ToyAudioCue.Plop);
                    snapshot = ClonePlacedLocked();
                    saveSequence = ++_saveSequence;
                    changed = true;
                    break;

                case ToyKind.Snowman:
                    placed.StyleVariant = (placed.StyleVariant + 1) % PlacedToy.SnowmanVariantCount;
                    rt.StyleVariant = placed.StyleVariant;
                    if (!rt.InFlight) rt.VelocityY = -120f;
                    CheerLocked(rt);
                    snapshot = ClonePlacedLocked();
                    saveSequence = ++_saveSequence;
                    changed = true;
                    break;

                case ToyKind.Snowball:
                    rt.VelocityX = Math.Clamp(rt.VelocityX + (point.X < rt.X ? 260f : -260f), -380f, 380f);
                    EnqueueCueLocked(ToyAudioCue.Crunch);
                    break;

                case ToyKind.PaperCrane:
                    rt.VelocityY = -230f;
                    rt.FlapStrength = 1f;
                    rt.Alertness = 1f;
                    EnqueueCueLocked(ToyAudioCue.Swoosh);
                    break;

                case ToyKind.Dog:
                case ToyKind.Cat:
                case ToyKind.Penguin:
                case ToyKind.Duck:
                case ToyKind.Sheep:
                    PetAnimalLocked(rt, point);
                    break;

                case ToyKind.Walrus:
                case ToyKind.Puffin:
                {
                    var partner = FindCatchPartnerLocked(rt);
                    if (partner is not null && !rt.InFlight && !partner.InFlight && !partner.IsDragging && !rt.HasActiveFish && rt.PairState != PairState.Toss &&
                        MathF.Abs(partner.X - rt.X) >= 80f)
                    {
                        StartFishTossLocked(rt, partner);
                    }
                    else if ((_interactionCounter & 1) == 0)
                    {
                        rt.PairState = PairState.Wave;
                        rt.PairStateTimer = 1.8f;
                        rt.WavePhase = 0f;
                        EnqueueCueLocked(ToyAudioCue.Hoo);
                    }
                    else
                    {
                        rt.PairState = PairState.Hop;
                        rt.PairStateTimer = 0.7f;
                        rt.VelocityY = -205f;
                        rt.SquashX = 1.15f;
                        rt.SquashY = 0.86f;
                        EnqueueCueLocked(ToyAudioCue.Plop);
                    }
                    break;
                }
            }
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        if (changed) Changed?.Invoke();
        return true;
    }

    public bool BeginDrag(DesktopScreen screen, Vector2 point, out Guid toyId)
    {
        toyId = Guid.Empty;
        var hit = HitTest(screen, point);
        if (!hit.HasValue) return false;

        lock (_gate)
        {
            if (_draggingId.HasValue || !_runtime.TryGetValue(hit.Value, out var rt)) return false;
            _draggingId = rt.Id;
            _dragStart = point;
            _dragOffset = new Vector2(point.X - rt.X, point.Y - rt.Y);
            _dragTravel = 0f;
            _dragVelocity = Vector2.Zero;
            rt.IsDragging = true;
            toyId = rt.Id;
            return true;
        }
    }

    public bool DragTo(Guid id, DesktopScreen screen, Vector2 point) => DragTo(id, screen, point, 0f);

    // Sample every held frame, including stationary frames, so a deliberate pause
    // at the end of a fast drag always produces a normal placement.
    public bool DragTo(Guid id, DesktopScreen screen, Vector2 point, float dt)
    {
        if (id == Guid.Empty || !IsFinite(point)) return false;
        if (!TryGetScreenDipSize(screen, out var dipW, out var dipH)) return false;

        lock (_gate)
        {
            if (_draggingId != id) return false;
            var index = FindPlacedIndexLocked(id);
            if (index < 0 || !_runtime.TryGetValue(id, out var rt)) return false;

            var placed = _placed[index];
            var entry = ToyCatalog.Get(rt.Kind);
            var halfW = entry.Width * rt.Scale * 0.5f;
            var targetX = Math.Clamp(point.X - _dragOffset.X, halfW, MathF.Max(halfW, dipW - halfW));
            var targetY = point.Y - _dragOffset.Y;

            bool sameDisplay = string.Equals(rt.ScreenId, screen.Id, StringComparison.OrdinalIgnoreCase);
            _dragTravel = sameDisplay
                ? MathF.Max(_dragTravel, Vector2.Distance(_dragStart, point))
                : MathF.Max(_dragTravel, 3f);
            if (_dragTravel < 3f) return true;
            var previous = new Vector2(rt.X, rt.Y);
            rt.InFlight = false;
            rt.VelocityX = rt.VelocityY = rt.HopOffset = rt.TiltAngle = 0f;

            placed.ScreenId = screen.Id.Trim();
            rt.ScreenId = placed.ScreenId;
            placed.AnchorBodyId = null;
            rt.AnchorBodyId = null;

            if (rt.Kind == ToyKind.Balloon)
            {
                var minY = dipH * FloatMinNormY;
                var maxY = dipH * FloatMaxNormY;
                var topY = Math.Clamp(targetY - rt.ScaledHeight, minY, MathF.Max(minY + 1f, maxY));
                placed.NormalizedY = Math.Clamp(topY / dipH, FloatMinNormY, FloatMaxNormY);
                rt.FloatY = topY;
                rt.Lift = rt.LiftVelocity = 0f;
                rt.BaseY = topY + rt.ScaledHeight;
                rt.Y = rt.BaseY;
            }
            else
            {
                var bodies = GetBodiesForScreenLocked(screen.Id, dipW, dipH);
                var groundY = ResolveGroundY(bodies, targetX, dipH);
                var clampedY = Math.Clamp(targetY, MathF.Min(rt.ScaledHeight, groundY), groundY);
                placed.NormalizedY = Math.Clamp(clampedY / dipH, 0.08, 1.0);
                rt.BaseY = clampedY;
                rt.Y = clampedY;
            }

            placed.NormalizedX = Math.Clamp(targetX / dipW, 0.02, 0.98);
            rt.NormalizedX = placed.NormalizedX;
            rt.NormalizedY = placed.NormalizedY;
            rt.X = targetX;
            EnsureScreenSizeLocked(screen.Id, dipW, dipH);
            if (sameDisplay && dt is > 0 and <= 0.1f)
            {
                var sample = (new Vector2(rt.X, rt.Y) - previous) / MathF.Max(1f / 240f, dt);
                if (sample.LengthSquared() > 2000f * 2000f) sample = Vector2.Normalize(sample) * 2000f;
                _dragVelocity = Vector2.Lerp(_dragVelocity, sample, 1f - MathF.Exp(-dt / 0.034f));
            }
            else _dragVelocity = Vector2.Zero;
            return true;
        }
    }

    // The one-argument form also releases abandoned captures without throwing.
    public bool EndDrag(Guid id) => EndDrag(id, reducedMotion: true);

    public bool EndDrag(Guid id, bool reducedMotion)
    {
        if (id == Guid.Empty) return false;
        PlacedToy[]? snapshot = null;
        long saveSequence = 0;
        lock (_gate)
        {
            if (_draggingId != id) return false;
            _draggingId = null;

            var index = FindPlacedIndexLocked(id);
            if (index >= 0 && _runtime.TryGetValue(id, out var rt))
            {
                var placed = _placed[index];
                rt.IsDragging = false;
                // A press/release with no movement is a click. Do not play a second
                // drop sound, snap to another window or rewrite toys.json.
                if (_dragTravel < 3f) return true;
                if (!reducedMotion && _dragTravel >= MinFlickTravel &&
                    _dragVelocity.LengthSquared() >= FlickThreshold * FlickThreshold && CanFlick(rt.Kind))
                {
                    StartFlight(rt, placed, _dragVelocity);
                    return true;
                }
                if (rt.Kind == ToyKind.Snowball)
                {
                    PutDownSnowballLocked(rt, placed, reducedMotion);
                    _toysChanged = false;
                }
                else if (rt.Kind != ToyKind.Balloon && _lastScreenSizes.TryGetValue(rt.ScreenId, out var size))
                {
                    var bodies = GetBodiesForScreenLocked(rt.ScreenId, size.Width, size.Height);
                    var groundY = ResolveGroundY(bodies, rt.X, size.Height);

                    if (groundY - rt.BaseY <= DragSnapDip)
                    {
                        placed.NormalizedY = 1.0;
                        placed.AnchorBodyId = null;
                        rt.BaseY = groundY;
                        rt.Y = groundY;
                    }
                    else
                    {
                        // Check if resting near a window top edge for anchoring.
                        long? bestBody = null;
                        var bestDist = DragSnapDip;
                        var bestY = rt.BaseY;
                        for (var i = 0; i < bodies.Count; i++)
                        {
                            var b = bodies[i];
                            if (!b.IsValid || b.Kind is BodyKind.Decoration or BodyKind.Cover) continue;
                            if (rt.X < b.Left - 8f || rt.X > b.Right + 8f) continue;
                            var surfY = b.SurfaceY(Math.Clamp(rt.X, b.Left, b.Right));
                            var d = MathF.Abs(rt.BaseY - surfY);
                            if (d <= bestDist)
                            {
                                bestDist = d;
                                bestBody = b.Id;
                                bestY = surfY;
                            }
                        }

                        if (bestBody.HasValue)
                        {
                            placed.AnchorBodyId = bestBody;
                            placed.NormalizedY = Math.Clamp(bestY / size.Height, 0.08, 1.0);
                            rt.BaseY = bestY;
                            rt.Y = bestY;
                        }
                    }

                    rt.NormalizedY = placed.NormalizedY;
                    rt.AnchorBodyId = placed.AnchorBodyId;
                }
                if (rt.Kind != ToyKind.Snowball)
                {
                    rt.SquashX = 1.1f;
                    rt.SquashY = 0.91f;
                    EnqueueCueLocked(ToyAudioCue.Plop);
                }
                snapshot = ClonePlacedLocked();
                saveSequence = ++_saveSequence;
            }
        }

        if (snapshot is not null) SaveSnapshot(snapshot, saveSequence);
        Changed?.Invoke();
        return true;
    }

    private static bool CanFlick(ToyKind kind) => kind is ToyKind.CurlingStone or ToyKind.YarnBall or
        ToyKind.Hedgehog or ToyKind.PaperCrane or ToyKind.SnowOwl or ToyKind.Walrus or ToyKind.Puffin or
        ToyKind.Snowman or ToyKind.Snowball || AnimalTraits.IsAnimal(kind);

    private void StartFlight(RuntimeToy rt, PlacedToy placed, Vector2 velocity)
    {
        rt.FlightAge = 0f;
        rt.InFlight = true;
        rt.Thrown = velocity != Vector2.Zero;
        rt.AnchorBodyId = placed.AnchorBodyId = null;
        rt.NormalizedY = placed.NormalizedY = 1;
        rt.VelocityX = Math.Clamp(velocity.X * 0.54f, -740f, 740f);
        rt.VelocityY = Math.Clamp(velocity.Y * 0.50f, -640f, 560f);
        if (MathF.Abs(rt.VelocityX) > 20f) rt.Facing = MathF.Sign(rt.VelocityX);
        // A horizontal flick along the taskbar needs a little lift to clear the edge.
        if (_lastScreenSizes.TryGetValue(rt.ScreenId, out var size))
        {
            var ground = ResolveGroundY(GetBodiesForScreenLocked(rt.ScreenId, size.Width, size.Height), rt.X, size.Height);
            if (ground - rt.Y < 20f && MathF.Abs(rt.VelocityX) > 150f)
                rt.VelocityY = MathF.Min(rt.VelocityY, -145f - 0.14f * MathF.Abs(rt.VelocityX));
            rt.BaseY = ground;
            rt.HopOffset = rt.Y - ground;
        }
        if (rt.Kind == ToyKind.Hedgehog)
        {
            rt.HedgehogState = HedgehogState.Roll;
            rt.HedgehogStateTimer = 0.4f;
        }
        if (rt.Kind is ToyKind.Walrus or ToyKind.Puffin)
        {
            rt.IsBlinking = false;
            rt.PairState = PairState.Wave;
            rt.PairStateTimer = 1.4f;
        }
        rt.Alertness = 1f;
        rt.FlapStrength = 1f;
        if (AnimalTraits.IsAnimal(rt.Kind) && velocity != Vector2.Zero) GreetAnimalLocked(rt, 1.2f);
        else if (rt.Kind != ToyKind.Snowball || rt.Thrown) EnqueueCueLocked(ToyAudioCue.Swoosh);
    }

    private void StepFlight(RuntimeToy rt, float width, float height, IReadOnlyList<Body> bodies,
        float dt, bool reducedMotion)
    {
        // Folded paper catches the air, so the crane sinks far more slowly than it climbs.
        var floats = rt.Kind == ToyKind.PaperCrane;
        var gravity = floats && rt.VelocityY > 0f ? 420f : 1270f;
        rt.FlightAge += dt;
        var half = MathF.Min(width * 0.5f, rt.ScaledWidth * 0.5f + 4f);
        var previousX = rt.X;
        var nextX = rt.X + rt.VelocityX * dt;
        rt.X = Math.Clamp(nextX, half, MathF.Max(half, width - half));
        if (rt.X != nextX)
        {
            if (rt.Kind == ToyKind.Snowball && rt.Thrown && MathF.Abs(rt.VelocityX) > 155f)
            {
                BurstLocked(rt, new Vector2(-rt.VelocityX, rt.VelocityY));
                return;
            }
            rt.VelocityX *= -0.48f;
        }
        if (MathF.Abs(rt.VelocityX) > 10f) rt.Facing = MathF.Sign(rt.VelocityX);
        if (rt.Kind == ToyKind.YarnBall)
            rt.AnimPhase += (rt.X - previousX) / MathF.Max(8f, half - 4f);
        if (rt.Kind == ToyKind.Hedgehog)
            rt.RollAngle += (rt.X - previousX) / (22f * rt.Scale);
        if (rt.Kind == ToyKind.Snowball)
            rt.RollAngle += (rt.X - previousX) / (SnowballRadius * rt.Scale);
        if (floats) StepFlap(rt, dt, reducedMotion);

        rt.BaseY = ResolveGroundY(bodies, rt.X, height);
        if (RestsInSnow(rt.Kind))
        {
            rt.SnowLift = SnowUnder(rt);
            rt.BaseY -= rt.SnowLift;
            rt.VoiceTimer = MathF.Max(0f, rt.VoiceTimer - dt);
        }
        var ceiling = MathF.Min(rt.ScaledHeight + 2f, rt.BaseY);
        rt.Y += (rt.VelocityY + 0.5f * gravity * dt) * dt;
        rt.VelocityY += gravity * dt;
        if (rt.Y < ceiling)
        {
            rt.Y = ceiling;
            rt.VelocityY = MathF.Abs(rt.VelocityY) * 0.30f;
        }

        var glides = rt.Kind is ToyKind.YarnBall or ToyKind.CurlingStone;
        if (rt.Y >= rt.BaseY)
        {
            rt.Y = rt.BaseY;
            if (rt.Kind == ToyKind.Snowball && rt.VelocityY > 60f)
            {
                if (rt.Thrown && rt.VelocityY > 155f && !reducedMotion)
                {
                    BurstLocked(rt, new Vector2(rt.VelocityX, 0f));
                    return;
                }
                // Snow does not bounce.
                rt.VelocityY = 0f;
                EnqueueCueLocked(ToyAudioCue.Plop);
            }
            if (rt.VelocityY > 155f && !floats && !reducedMotion && ceiling < rt.BaseY)
            {
                rt.VelocityY *= rt.Kind == ToyKind.YarnBall ? -0.46f : -0.31f;
                rt.VelocityX *= glides ? 0.90f : 0.63f;
                rt.SquashX = 1.12f;
                rt.SquashY = 0.89f;
                SpawnSparkleBurst(rt, rt.X, rt.Y - 14f, 3);
                EnqueueCueLocked(ToyAudioCue.Plop);
            }
            else rt.VelocityY = 0f;
        }

        var resting = rt.Y >= rt.BaseY && rt.VelocityY == 0f;
        var friction = resting ? (glides ? 2.8f : 9f) : 0.58f;
        rt.VelocityX *= MathF.Exp(-friction * dt);
        rt.HopOffset = rt.Y - rt.BaseY;
        rt.NormalizedX = rt.X / width;
        rt.TiltAngle = resting ? 0 : rt.VelocityX * 0.00016f;

        if (!reducedMotion && rt.FlightAge < 4f && (!resting || MathF.Abs(rt.VelocityX) >= 5f)) return;
        rt.InFlight = false;
        rt.Y = rt.BaseY;
        rt.HopOffset = rt.VelocityX = rt.VelocityY = rt.TiltAngle = 0f;
        var index = FindPlacedIndexLocked(rt.Id);
        if (index >= 0)
        {
            _placed[index].NormalizedX = rt.NormalizedX;
            _saveLanding = true;
        }
    }

    // A yarn ball can ring the chimes, start a curling stone or make a companion jump.
    // The speed threshold and cooldown keep overlaps from retriggering indefinitely.
    private void StepBallPlay(List<RuntimeToy> toys, RuntimeToy ball)
    {
        if (ball.IsDragging || ball.ImpactCooldown > 0f || MathF.Abs(ball.VelocityX) < 70f) return;
        var cx = ball.X;
        var cy = ball.Y - ball.ScaledHeight * 0.5f;
        for (var i = toys.Count - 1; i >= 0; i--)
        {
            var other = toys[i];
            if (other.IsGone || other.IsDragging || other.InFlight || other.Kind is ToyKind.YarnBall or ToyKind.Balloon) continue;
            var dx = other.X - cx;
            if (dx * ball.VelocityX <= 0f) continue;
            var dy = other.Y - other.ScaledHeight * 0.5f - cy;
            if (MathF.Abs(dx) > (other.ScaledWidth + ball.ScaledWidth) * 0.45f ||
                MathF.Abs(dy) > (other.ScaledHeight + ball.ScaledHeight) * 0.45f) continue;
            var speed = ball.VelocityX;
            ball.VelocityX *= -0.55f;
            ball.ImpactCooldown = 0.38f;
            other.SquashX = 1.11f;
            other.SquashY = 0.90f;
            SpawnSparkleBurst(other, cx, cy, 5);
            BumpToyLocked(other, speed);
            return;
        }
    }

    private void BumpToyLocked(RuntimeToy other, float speed)
    {
        switch (other.Kind)
        {
            case ToyKind.Chimes:
                other.ChimeVelocity = MathF.CopySign(8f, speed);
                EnqueueCueLocked(ToyAudioCue.Chime);
                break;
            case ToyKind.Seal:
                other.SealState = SealState.Rising;
                other.SealStateTimer = 0.7f;
                EnqueueCueLocked(ToyAudioCue.Hoo);
                break;
            case ToyKind.CurlingStone:
                other.Facing = MathF.Sign(speed);
                other.VelocityX = Math.Clamp(other.VelocityX + speed * 0.85f, -420f, 420f);
                EnqueueCueLocked(ToyAudioCue.Swoosh);
                break;
            case ToyKind.YarnBall:
            case ToyKind.Snowball:
                other.VelocityX = Math.Clamp(other.VelocityX + speed * 0.6f, -380f, 380f);
                EnqueueCueLocked(ToyAudioCue.Plop);
                break;
            default:
                if (CanFlick(other.Kind))
                {
                    other.VelocityY = -180f;
                    other.Alertness = 1f;
                    other.FlapStrength = 1f;
                }
                EnqueueCueLocked(ToyAudioCue.Pop);
                break;
        }
    }

    // Curling's one real rule: a gliding stone hands its speed to the stone it hits.
    private void StepStoneKnock(List<RuntimeToy> toys, RuntimeToy stone)
    {
        if (stone.IsDragging || stone.InFlight || stone.ImpactCooldown > 0f || MathF.Abs(stone.VelocityX) < 40f) return;
        for (var i = 0; i < toys.Count; i++)
        {
            var other = toys[i];
            if (other.Id == stone.Id || other.Kind != ToyKind.CurlingStone || other.IsDragging || other.InFlight) continue;
            var dx = other.X - stone.X;
            if (dx * stone.VelocityX <= 0f || MathF.Abs(other.Y - stone.Y) > 20f) continue;
            if (MathF.Abs(dx) > (other.ScaledWidth + stone.ScaledWidth) * 0.48f) continue;
            if (MathF.Abs(other.VelocityX) >= MathF.Abs(stone.VelocityX) && other.VelocityX * stone.VelocityX > 0f) continue;
            other.VelocityX = Math.Clamp(other.VelocityX + stone.VelocityX * 0.88f, -420f, 420f);
            other.Facing = MathF.Sign(stone.VelocityX);
            stone.VelocityX *= 0.08f;
            stone.ImpactCooldown = other.ImpactCooldown = 0.3f;
            SpawnSparkleBurst(other, (stone.X + other.X) * 0.5f, stone.Y - stone.ScaledHeight * 0.4f, 3);
            EnqueueCueLocked(ToyAudioCue.Tink);
            return;
        }
    }

    private void StepToyLocked(
        RuntimeToy rt,
        float dipW,
        float dipH,
        IReadOnlyList<Body> bodies,
        Vector2? cursor,
        float cursorSpeed,
        float dt,
        bool reducedMotion,
        WalrusCoatStyle walrusCoat)
    {
        rt.Age += dt;
        rt.AnimPhase += dt * (reducedMotion ? 0.35f : 1f);
        rt.PuffCooldown = MathF.Max(0f, rt.PuffCooldown - dt);

        // Relax squash/stretch & tilt exponentially (dt-independent).
        var relax = MathF.Exp(-11f * dt);
        rt.SquashX = 1f + (rt.SquashX - 1f) * relax;
        rt.SquashY = 1f + (rt.SquashY - 1f) * relax;
        rt.TiltAngle *= MathF.Exp(-8f * dt);

        StepSparkles(rt, dt);

        if (rt.IsDragging) return;
        rt.ImpactCooldown = MathF.Max(0, rt.ImpactCooldown - dt);
        if (rt.InFlight)
        {
            StepFlight(rt, dipW, dipH, bodies, dt, reducedMotion);
            return;
        }

        var groundY = ResolveGroundY(bodies, rt.X, dipH);
        if (rt.Kind != ToyKind.Balloon)
        {
            if (rt.AnchorBodyId.HasValue)
            {
                var found = false;
                for (var i = 0; i < bodies.Count; i++)
                {
                    var b = bodies[i];
                    if (b.Id == rt.AnchorBodyId.Value && b.IsValid && b.Kind != BodyKind.Cover && rt.X >= b.Left - 8f && rt.X <= b.Right + 8f)
                    {
                        rt.BaseY = b.SurfaceY(Math.Clamp(rt.X, b.Left, b.Right));
                        found = true;
                        break;
                    }
                }
                if (!found)
                    rt.BaseY = Math.Clamp((float)rt.NormalizedY * dipH, MathF.Min(rt.ScaledHeight, groundY), groundY);
            }
            else if (rt.NormalizedY >= 0.96)
            {
                rt.BaseY = groundY;
            }
            else
            {
                rt.BaseY = Math.Clamp((float)rt.NormalizedY * dipH, MathF.Min(rt.ScaledHeight, groundY), groundY);
            }
        }

        if (rt.Kind is ToyKind.Snowball or ToyKind.Snowman)
        {
            if (rt.AnchorBodyId is { } window && !bodies.Any(b => b.Id == window && b.IsValid && rt.X >= b.Left - 8f && rt.X <= b.Right + 8f))
            {
                // The window below it closed or moved away.
                var index = FindPlacedIndexLocked(rt.Id);
                if (index >= 0)
                {
                    StartFlight(rt, _placed[index], Vector2.Zero);
                    return;
                }
            }
            rt.SnowLift += (SnowUnder(rt) - rt.SnowLift) * (1f - MathF.Exp(-12f * dt));
            rt.BaseY -= rt.SnowLift;
        }

        switch (rt.Kind)
        {
            case ToyKind.Chimes:
                StepChimes(rt, dt, reducedMotion);
                break;
            case ToyKind.Stove:
                StepStove(rt, dt, reducedMotion);
                break;
            case ToyKind.AuroraJar:
                StepAuroraJar(rt, dt);
                break;
            case ToyKind.Seal:
                StepSeal(rt, dt, reducedMotion);
                break;
            case ToyKind.Hedgehog:
                StepHedgehog(rt, dipW, cursor, cursorSpeed, dt, reducedMotion);
                break;
            case ToyKind.CurlingStone:
                StepCurlingStone(rt, dipW, dt, reducedMotion);
                break;
            case ToyKind.Balloon:
                StepBalloon(rt, dipW, dipH, dt, reducedMotion);
                break;
            case ToyKind.YarnBall:
                StepYarnBall(rt, dipW, dt);
                break;
            case ToyKind.Snowball:
                StepSnowball(rt, dipW, dt);
                break;
            case ToyKind.SnowOwl:
            case ToyKind.Snowman:
                StepHopGravity(rt, dt);
                break;
            case ToyKind.PaperCrane:
                StepPaperCrane(rt, cursor, dt, reducedMotion);
                break;
            case ToyKind.Dog:
            case ToyKind.Cat:
            case ToyKind.Penguin:
            case ToyKind.Duck:
            case ToyKind.Sheep:
                StepAnimal(rt, dipW, bodies, cursor, cursorSpeed, dt, reducedMotion);
                if (rt.InFlight) return;
                break;
            case ToyKind.Walrus:
            case ToyKind.Puffin:
                StepPair(rt, dipW, dt, reducedMotion, walrusCoat);
                break;
        }

        // Sync back normalized X for autonomous movers so snapshot/hit-test stay exact.
        if (dipW > 1f)
            rt.NormalizedX = Math.Clamp(rt.X / dipW, 0.0, 1.0);

        rt.Y = rt.BaseY + rt.HopOffset;

        // Sanitize against any impossible non-finite drift.
        rt.X = SanitizeFinite(rt.X, dipW * 0.5f);
        rt.BaseY = SanitizeFinite(rt.BaseY, dipH);
        rt.HopOffset = SanitizeFinite(rt.HopOffset, 0f);
        rt.Y = SanitizeFinite(rt.Y, dipH);
        rt.VelocityX = SanitizeFinite(rt.VelocityX, 0f);
        rt.VelocityY = SanitizeFinite(rt.VelocityY, 0f);
        rt.ChimeSwing = SanitizeFinite(rt.ChimeSwing, 0f);
        rt.Sway = SanitizeFinite(rt.Sway, 0f);
    }

    private static void StepChimes(RuntimeToy rt, float dt, bool reducedMotion)
    {
        // Damped spring for the hanging icicles.
        var stiffness = 42f;
        var damping = 3.2f;
        var accel = -stiffness * rt.ChimeSwing - damping * rt.ChimeVelocity;
        rt.ChimeVelocity += accel * dt;
        rt.ChimeSwing = Math.Clamp(rt.ChimeSwing + rt.ChimeVelocity * dt, -1.2f, 1.2f);
        if (!reducedMotion && MathF.Abs(rt.ChimeSwing) < 0.002f && MathF.Abs(rt.ChimeVelocity) < 0.01f)
            rt.ChimeSwing = MathF.Sin(rt.Age * 1.1f) * 0.025f;
    }

    private void StepStove(RuntimeToy rt, float dt, bool reducedMotion)
    {
        var targetGlow = rt.IsLit ? 1f : 0f;
        rt.WarmGlow += (targetGlow - rt.WarmGlow) * (1f - MathF.Exp(-4f * dt));

        if (rt.IsLit)
        {
            rt.FireFlicker = reducedMotion
                ? 0.8f
                : 0.78f + 0.14f * MathF.Sin(rt.Age * 4.3f) + 0.08f * MathF.Sin(rt.Age * 9.1f + 1.4f);

            rt.SteamEmitTimer -= dt;
            if (rt.SteamEmitTimer <= 0f)
            {
                rt.SteamEmitTimer = reducedMotion ? 1.1f : 0.42f + NextRandom01() * 0.22f;
                var spoutX = rt.X + rt.ScaledWidth * 0.40f;
                var spoutY = rt.BaseY - rt.ScaledHeight * 0.80f;
                PushSteamPuff(rt, new SteamPuff(
                    spoutX,
                    spoutY,
                    4f * rt.Scale,
                    0f,
                    3.6f,
                    12f + NextRandom01() * 16f));
            }
        }
        else
        {
            rt.FireFlicker *= MathF.Exp(-5f * dt);
        }

        // Advance existing puffs cleanly in-place.
        var write = 0;
        for (var i = 0; i < rt.SteamCount; i++)
        {
            var p = rt.SteamPuffs[i];
            var age = p.Age + dt;
            if (age >= p.Lifetime) continue;
            var curl = reducedMotion ? 0f : MathF.Sin(age * 2.1f + i * 0.7f) * 14f;
            rt.SteamPuffs[write++] = new SteamPuff(
                p.X + (p.DriftX + curl) * dt,
                p.Y - 24f * dt,
                p.Radius + 4.4f * dt,
                age,
                p.Lifetime,
                p.DriftX);
        }
        rt.SteamCount = write;
    }

    private static void StepAuroraJar(RuntimeToy rt, float dt)
    {
        var target = rt.IsLit ? 1f : 0f;
        rt.WarmGlow += (target - rt.WarmGlow) * (1f - MathF.Exp(-7f * dt));
    }

    private void StepSeal(RuntimeToy rt, float dt, bool reducedMotion)
    {
        rt.SealStateTimer -= dt;
        var up = rt.SealState is SealState.Rising or SealState.Peek or SealState.Bark;
        rt.SealRise += ((up ? 1f : 0f) - rt.SealRise) * (1f - MathF.Exp((up ? -7f : -4.5f) * dt));

        rt.BlinkTimer -= dt;
        if (rt.BlinkTimer <= 0f)
        {
            rt.IsBlinking = !rt.IsBlinking && !reducedMotion;
            rt.BlinkTimer = rt.IsBlinking ? 0.14f : 2.4f + NextRandom01() * 2.6f;
        }

        if (rt.SealStateTimer > 0f) return;
        switch (rt.SealState)
        {
            case SealState.Hidden:
                rt.SealState = SealState.Rising;
                rt.SealStateTimer = 0.7f;
                EnqueueCueLocked(ToyAudioCue.Plop);
                break;
            case SealState.Rising:
            case SealState.Bark:
                rt.SealState = SealState.Peek;
                rt.SealStateTimer = 2.6f + NextRandom01() * 3f;
                break;
            case SealState.Peek:
                rt.SealState = SealState.Sinking;
                rt.SealStateTimer = 0.9f;
                break;
            default:
                rt.SealState = SealState.Hidden;
                rt.SealStateTimer = 6f + NextRandom01() * 7f;
                break;
        }
    }

    private void StepHedgehog(
        RuntimeToy rt,
        float dipW,
        Vector2? cursor,
        float cursorSpeed,
        float dt,
        bool reducedMotion)
    {
        var halfW = rt.ScaledWidth * 0.5f;
        var minX = halfW + 8f;
        var maxX = MathF.Max(minX + 1f, dipW - halfW - 8f);

        var rolledUp = rt.HedgehogState is HedgehogState.Curl or HedgehogState.Roll;
        if (cursor.HasValue)
        {
            var dx = cursor.Value.X - rt.X;
            var dy = cursor.Value.Y - (rt.BaseY - rt.ScaledHeight * 0.45f);
            var distSq = dx * dx + dy * dy;
            rt.Alertness += ((distSq < 180f * 180f ? 1f : 0f) - rt.Alertness) * (1f - MathF.Exp(-8f * dt));

            // A pointer rushing past makes it curl up on the spot, then roll clear.
            if (!rolledUp && !reducedMotion && distSq < 130f * 130f && cursorSpeed > 260f)
            {
                rt.HedgehogState = HedgehogState.Curl;
                rt.HedgehogStateTimer = 1.2f;
                rt.Facing = dx >= 0f ? -1f : 1f;
                rt.VelocityX = 0f;
                rt.SquashX = 0.9f;
                rt.SquashY = 1.12f;
                EnqueueCueLocked(ToyAudioCue.Pop);
            }
        }
        else
        {
            rt.Alertness *= MathF.Exp(-5f * dt);
        }

        // Advance fading footprints.
        var write = 0;
        for (var i = 0; i < rt.TinyPrintCount; i++)
        {
            var p = rt.TinyPrints[i];
            var age = p.Age + dt;
            if (age >= p.Lifetime) continue;
            rt.TinyPrints[write++] = p with { Age = age };
        }
        rt.TinyPrintCount = write;

        rt.HedgehogStateTimer -= dt;
        var targetVx = 0f;
        switch (rt.HedgehogState)
        {
            case HedgehogState.Enter:
                targetVx = rt.Facing * (reducedMotion ? 16f : 38f);
                if (rt.HedgehogStateTimer <= 0f) PickNextHedgehogState(rt);
                break;

            case HedgehogState.Idle:
                targetVx = 0f;
                if (rt.HedgehogStateTimer <= 0f) PickNextHedgehogState(rt);
                break;

            case HedgehogState.Walk:
                targetVx = rt.Facing * (reducedMotion ? 14f : 34f);
                if (rt.HedgehogStateTimer <= 0f) PickNextHedgehogState(rt);
                break;

            case HedgehogState.Snooze:
            case HedgehogState.Sniff:
                if (rt.HedgehogStateTimer <= 0f) PickNextHedgehogState(rt);
                break;

            case HedgehogState.Hop:
                targetVx = rt.Facing * 54f;
                if (rt.HedgehogStateTimer <= 0f && rt.HopOffset >= -0.5f)
                    PickNextHedgehogState(rt);
                break;

            case HedgehogState.Curl:
                if (rt.HedgehogStateTimer <= 0f)
                {
                    rt.HedgehogState = HedgehogState.Roll;
                    rt.HedgehogStateTimer = 0.9f;
                    rt.VelocityX = rt.Facing * (reducedMotion ? 60f : 190f);
                }
                break;

            case HedgehogState.Roll:
                if (rt.HedgehogStateTimer <= 0f)
                {
                    rt.HedgehogState = HedgehogState.Idle;
                    rt.HedgehogStateTimer = 1.6f;
                }
                break;
        }

        var accelRate = rt.HedgehogState == HedgehogState.Roll ? 1.5f : 6.0f;
        rt.VelocityX += (targetVx - rt.VelocityX) * (1f - MathF.Exp(-accelRate * dt));
        rt.X += rt.VelocityX * dt;
        if (rt.HedgehogState == HedgehogState.Roll)
            rt.RollAngle += rt.VelocityX * dt / (22f * rt.Scale);
        else if (rt.HedgehogState != HedgehogState.Curl)
            rt.RollAngle = 0f;

        if (rt.X <= minX)
        {
            rt.X = minX;
            rt.Facing = 1f;
            rt.VelocityX = MathF.Abs(rt.VelocityX) * 0.5f;
        }
        else if (rt.X >= maxX)
        {
            rt.X = maxX;
            rt.Facing = -1f;
            rt.VelocityX = -MathF.Abs(rt.VelocityX) * 0.5f;
        }

        StepHopGravity(rt, dt);

        // Leave tiny fading footprints while walking.
        if (rt.HedgehogState != HedgehogState.Roll && MathF.Abs(rt.VelocityX) > 20f && rt.HopOffset >= -2f)
        {
            rt.TinyPrintTimer -= dt;
            if (rt.TinyPrintTimer <= 0f)
            {
                rt.TinyPrintTimer = 0.24f;
                PushTinyPrint(rt, new TinyPrint(rt.X - rt.Facing * 8f * rt.Scale, rt.BaseY - 1f, 0f, 3.8f, rt.Facing < 0f));
            }
        }
    }

    private void PickNextHedgehogState(RuntimeToy rt)
    {
        var roll = NextRandom() % 100u;
        if (roll < 36u)
        {
            rt.HedgehogState = HedgehogState.Walk;
            rt.HedgehogStateTimer = 2.6f + NextRandom01() * 3.0f;
            if ((NextRandom() % 3u) == 0u) rt.Facing = -rt.Facing;
        }
        else if (roll < 56u)
        {
            rt.HedgehogState = HedgehogState.Idle;
            rt.HedgehogStateTimer = 1.6f + NextRandom01() * 2.0f;
        }
        else if (roll < 72u)
        {
            rt.HedgehogState = HedgehogState.Snooze;
            rt.HedgehogStateTimer = 2.2f + NextRandom01() * 2.4f;
        }
        else if (roll < 86u)
        {
            rt.HedgehogState = HedgehogState.Sniff;
            rt.HedgehogStateTimer = 1.6f + NextRandom01() * 1.4f;
        }
        else if (roll < 95u)
        {
            rt.HedgehogState = HedgehogState.Hop;
            rt.HedgehogStateTimer = 0.7f;
            rt.VelocityY = -175f;
        }
        else
        {
            rt.HedgehogState = HedgehogState.Roll;
            rt.HedgehogStateTimer = 0.9f;
            rt.VelocityX = rt.Facing * 150f;
        }
    }

    private static void StepCurlingStone(RuntimeToy rt, float dipW, float dt, bool reducedMotion)
    {
        var halfW = rt.ScaledWidth * 0.5f;
        var minX = halfW + 4f;
        var maxX = MathF.Max(minX + 1f, dipW - halfW - 4f);

        // Granite on ice: a long, slow-fading glide with a lazy spin.
        rt.VelocityX *= MathF.Exp((reducedMotion ? -2.4f : -0.85f) * dt);
        rt.RollAngle += rt.VelocityX * 0.018f * dt;
        if (MathF.Abs(rt.VelocityX) < 3f) rt.VelocityX = 0f;
        rt.X += rt.VelocityX * dt;

        if (rt.X < minX)
        {
            rt.X = minX;
            rt.VelocityX = MathF.Abs(rt.VelocityX) * 0.45f;
            rt.Facing = 1f;
        }
        else if (rt.X > maxX)
        {
            rt.X = maxX;
            rt.VelocityX = -MathF.Abs(rt.VelocityX) * 0.45f;
            rt.Facing = -1f;
        }
    }

    private static void StepBalloon(RuntimeToy rt, float dipW, float dipH, float dt, bool reducedMotion)
    {
        rt.FloatY = BalloonTop(rt, dipH);
        var halfW = rt.ScaledWidth * 0.5f;
        var minX = halfW + 12f;
        var maxX = MathF.Max(minX + 1f, dipW - halfW - 12f);
        if (rt.X >= maxX) rt.DriftDirection = -1f;
        else if (rt.X <= minX) rt.DriftDirection = 1f;

        // Ease into each turn like something carried by the wind, not pulled along a line.
        var targetVx = rt.DriftDirection * (reducedMotion ? 9f : 26f);
        rt.VelocityX += (targetVx - rt.VelocityX) * (1f - MathF.Exp(-0.9f * dt));
        rt.X = Math.Clamp(rt.X + rt.VelocityX * dt, minX, maxX);

        rt.Burner *= MathF.Exp(-1.6f * dt);
        rt.LiftVelocity += (-1.5f * rt.Lift - 1.5f * rt.LiftVelocity) * dt;
        rt.Lift = Math.Clamp(rt.Lift + rt.LiftVelocity * dt, -90f, 24f);

        rt.SwayVelocity += (-5f * rt.Sway - 1.1f * rt.SwayVelocity) * dt;
        rt.Sway = Math.Clamp(rt.Sway + rt.SwayVelocity * dt, -0.22f, 0.22f);

        var bob = reducedMotion ? 0f : MathF.Sin(rt.Age * 0.9f) * 5f;
        rt.BaseY = MathF.Max(4f, rt.FloatY + rt.Lift + bob) + rt.ScaledHeight;
    }

    private static float BalloonTop(RuntimeToy rt, float dipH) => Math.Clamp(
        (float)rt.NormalizedY * dipH, dipH * FloatMinNormY, MathF.Max(dipH * FloatMinNormY + 1f, dipH * FloatMaxNormY));

    private static void StepYarnBall(RuntimeToy rt, float dipW, float dt)
    {
        var halfW = rt.ScaledWidth * 0.5f;
        var minX = halfW + 4f;
        var maxX = MathF.Max(minX + 1f, dipW - halfW - 4f);

        rt.VelocityX *= MathF.Exp(-1.65f * dt);
        if (MathF.Abs(rt.VelocityX) < 0.8f) rt.VelocityX = 0f;
        var dx = rt.VelocityX * dt;
        rt.X += dx;
        rt.AnimPhase += dx / MathF.Max(8f, halfW);
        if (MathF.Abs(rt.VelocityX) > 10f) rt.Facing = MathF.Sign(rt.VelocityX);

        if (rt.X < minX)
        {
            rt.X = minX;
            rt.VelocityX = MathF.Abs(rt.VelocityX) * 0.55f;
        }
        else if (rt.X > maxX)
        {
            rt.X = maxX;
            rt.VelocityX = -MathF.Abs(rt.VelocityX) * 0.55f;
        }
    }

    private static void StepPaperCrane(RuntimeToy rt, Vector2? cursor, float dt, bool reducedMotion)
    {
        // The wings lift a little when the pointer comes near.
        var target = 0f;
        if (cursor.HasValue)
        {
            var dx = cursor.Value.X - rt.X;
            var dy = cursor.Value.Y - (rt.BaseY - rt.ScaledHeight * 0.5f);
            if (dx * dx + dy * dy < 180f * 180f) target = 1f;
        }
        rt.Alertness += (target - rt.Alertness) * (1f - MathF.Exp(-7f * dt));
        StepFlap(rt, dt, reducedMotion);
        StepHopGravity(rt, dt, fallGravity: 170f);
    }

    private static void StepFlap(RuntimeToy rt, float dt, bool reducedMotion)
    {
        rt.FlapPhase = (rt.FlapPhase + dt * (reducedMotion ? 4f : 13f)) % MathF.Tau;
        rt.FlapStrength *= MathF.Exp(-1.1f * dt);
    }

    private static void StepZzz(RuntimeToy rt, float dt)
    {
        var write = 0;
        for (var i = 0; i < rt.ZzzCount; i++)
        {
            var z = rt.ZzzBubbles[i];
            var age = z.Age + dt;
            if (age >= z.Lifetime) continue;
            rt.ZzzBubbles[write++] = new ZzzBubble(
                z.X + MathF.Sin(age * 2.5f) * 8f * dt + 6f * dt,
                z.Y - 20f * dt,
                age,
                z.Lifetime,
                z.Size + 2.5f * dt);
        }
        rt.ZzzCount = write;
    }

    private void StepPair(RuntimeToy rt, float dipW, float dt, bool reducedMotion, WalrusCoatStyle walrusCoat)
    {
        rt.WalrusCoat = walrusCoat;
        rt.TossCooldown = MathF.Max(0f, rt.TossCooldown - dt);
        rt.PairStateTimer -= dt;

        // Blinking when not napping.
        if (rt.PairState != PairState.Nap)
        {
            rt.BlinkTimer -= dt;
            if (rt.IsBlinking && rt.BlinkTimer <= 0f)
            {
                rt.IsBlinking = false;
                rt.BlinkTimer = 2.9f + NextRandom01() * 3.0f;
            }
            else if (!rt.IsBlinking && rt.BlinkTimer <= 0f && !reducedMotion)
            {
                rt.IsBlinking = true;
                rt.BlinkTimer = 0.15f;
            }
        }
        else
        {
            rt.IsBlinking = true;
            rt.ZzzEmitTimer -= dt;
            if (rt.ZzzEmitTimer <= 0f)
            {
                rt.ZzzEmitTimer = 0.9f;
                PushZzz(rt, new ZzzBubble(
                    rt.X + rt.Facing * rt.ScaledWidth * 0.3f,
                    rt.BaseY - rt.ScaledHeight * 0.85f,
                    0f,
                    2.6f,
                    10f + NextRandom01() * 4f));
            }
        }

        StepZzz(rt, dt);

        switch (rt.PairState)
        {
            case PairState.Wave:
                rt.WavePhase += dt * (reducedMotion ? 2f : 8f);
                if (rt.PairStateTimer <= 0f) PickNextPairState(rt);
                break;

            case PairState.Hop:
                if (rt.PairStateTimer <= 0f && rt.HopOffset >= -0.5f) PickNextPairState(rt);
                break;

            case PairState.Nap:
                if (rt.PairStateTimer <= 0f)
                {
                    rt.IsBlinking = false;
                    rt.BlinkTimer = 2.8f;
                    PickNextPairState(rt);
                }
                break;

            case PairState.Toss:
                if (rt.PairStateTimer <= 0f && !rt.HasActiveFish)
                {
                    rt.PairState = PairState.Idle;
                    rt.PairStateTimer = 2.2f + NextRandom01() * 1.5f;
                }
                break;

            default:
                if (rt.PairStateTimer <= 0f) PickNextPairState(rt);
                break;
        }

        // Slight playful sway / keep inside screen.
        var halfW = rt.ScaledWidth * 0.5f;
        rt.X = Math.Clamp(rt.X, halfW + 4f, MathF.Max(halfW + 5f, dipW - halfW - 4f));
        StepHopGravity(rt, dt);
    }

    private void PickNextPairState(RuntimeToy rt)
    {
        var roll = NextRandom() % 100u;
        if (roll < 36u)
        {
            rt.PairState = PairState.Idle;
            rt.PairStateTimer = 2.4f + NextRandom01() * 2.5f;
        }
        else if (roll < 64u)
        {
            rt.PairState = PairState.Wave;
            rt.PairStateTimer = 1.8f + NextRandom01() * 1.1f;
            rt.WavePhase = 0f;
        }
        else if (roll < 82u)
        {
            rt.PairState = PairState.Hop;
            rt.PairStateTimer = 0.72f;
            rt.VelocityY = -175f;
        }
        else
        {
            rt.PairState = PairState.Nap;
            rt.PairStateTimer = 4.6f + NextRandom01() * 2.8f;
            rt.ZzzEmitTimer = 0.25f;
        }
    }

    private void StepFishCatchLocked(List<RuntimeToy> screenToys, float dt, bool reducedMotion)
    {
        for (var i = 0; i < screenToys.Count; i++)
        {
            var thrower = screenToys[i];
            if (thrower.Kind != ToyKind.Walrus && thrower.Kind != ToyKind.Puffin) continue;

            if (thrower.HasActiveFish)
            {
                var sb = thrower.ActiveFish;
                var span = MathF.Max(80f, MathF.Abs(sb.EndX - sb.StartX));
                var flightSpeed = Math.Clamp(260f / span, 0.75f, 1.45f) * (reducedMotion ? 0.65f : 1f);
                var progress = sb.Progress + flightSpeed * dt;
                if (progress >= 1f)
                {
                    thrower.HasActiveFish = false;
                    thrower.TossTargetId = null;
                    if (thrower.PairState == PairState.Toss)
                    {
                        thrower.PairState = PairState.Idle;
                        thrower.PairStateTimer = 2.2f;
                    }

                    // Let the receiver react and ready a return throw.
                    for (var j = 0; j < screenToys.Count; j++)
                    {
                        var candidate = screenToys[j];
                        if (candidate.Id == thrower.Id) continue;
                        if (candidate.Kind == ToyKind.Walrus || candidate.Kind == ToyKind.Puffin)
                        {
                            var dx = MathF.Abs(candidate.X - sb.EndX);
                            if (dx < 80f)
                            {
                                candidate.SquashX = 1.15f;
                                candidate.SquashY = 0.87f;
                                candidate.TossCooldown = MathF.Min(candidate.TossCooldown, 1.35f);
                                SpawnSparkleBurst(candidate, sb.EndX, sb.EndY, 3);
                                EnqueueCueLocked(ToyAudioCue.Plop);
                                break;
                            }
                        }
                    }
                }
                else
                {
                    thrower.ActiveFish = sb with { Progress = progress };
                }
                continue;
            }

            if (thrower.InFlight || thrower.IsDragging || thrower.PairState == PairState.Nap || thrower.TossCooldown > 0f)
                continue;

            var partner = FindCatchPartnerLocked(thrower, screenToys);
            if (partner is null || partner.InFlight || partner.IsDragging || partner.PairState == PairState.Nap || partner.HasActiveFish)
                continue;
            if (MathF.Abs(partner.X - thrower.X) < 85f) continue;

            StartFishTossLocked(thrower, partner);
        }
    }

    private RuntimeToy? FindCatchPartnerLocked(RuntimeToy rt, List<RuntimeToy>? screenToys = null)
    {
        var targetKind = rt.Kind == ToyKind.Walrus ? ToyKind.Puffin : ToyKind.Walrus;
        if (screenToys is not null)
        {
            for (var i = 0; i < screenToys.Count; i++)
            {
                var other = screenToys[i];
                if (other.Id != rt.Id && other.Kind == targetKind) return other;
            }
            return null;
        }

        foreach (var other in _runtime.Values)
        {
            if (other.Id != rt.Id &&
                other.Kind == targetKind &&
                string.Equals(other.ScreenId, rt.ScreenId, StringComparison.OrdinalIgnoreCase))
            {
                return other;
            }
        }
        return null;
    }

    private void StartFishTossLocked(RuntimeToy thrower, RuntimeToy partner)
    {
        var dir = partner.X >= thrower.X ? 1f : -1f;
        thrower.Facing = dir;
        partner.Facing = -dir;
        thrower.PairState = PairState.Toss;
        thrower.PairStateTimer = 0.85f;
        thrower.TossCooldown = 6.2f + NextRandom01() * 3.0f;
        thrower.TossTargetId = partner.Id;
        if (partner.PairState == PairState.Nap)
        {
            partner.PairState = PairState.Idle;
            partner.PairStateTimer = 2.4f;
            partner.IsBlinking = false;
        }
        thrower.SquashX = 1.09f;
        thrower.SquashY = 0.92f;

        var startX = thrower.X + dir * 24f * thrower.Scale;
        var startY = thrower.BaseY - thrower.ScaledHeight * 0.62f;
        var endX = partner.X - dir * 18f * partner.Scale;
        var endY = partner.BaseY - partner.ScaledHeight * 0.60f;
        var dist = MathF.Abs(endX - startX);
        var arc = Math.Clamp(dist * 0.28f, 52f, 156f);

        thrower.HasActiveFish = true;
        thrower.ActiveFish = new TossedFish(startX, startY, endX, endY, 0f, arc, 9.5f);
        EnqueueCueLocked(ToyAudioCue.Swoosh);
    }

    private static void StepHopGravity(RuntimeToy rt, float dt, float fallGravity = 680f)
    {
        if (rt.HopOffset < 0f || rt.VelocityY < 0f)
        {
            rt.VelocityY += (rt.VelocityY > 0f ? fallGravity : 680f) * dt;
            rt.HopOffset += rt.VelocityY * dt;
            if (rt.HopOffset >= 0f)
            {
                rt.HopOffset = 0f;
                if (rt.VelocityY > 80f)
                {
                    rt.SquashX = 1.14f;
                    rt.SquashY = 0.87f;
                }
                rt.VelocityY = 0f;
            }
        }
    }

    private static void StepSparkles(RuntimeToy rt, float dt)
    {
        var write = 0;
        for (var i = 0; i < rt.SparkleCount; i++)
        {
            var s = rt.Sparkles[i];
            var age = s.Age + dt;
            if (age >= s.Lifetime) continue;
            rt.Sparkles[write++] = new SparkleBurst(s.X, s.Y - 14f * dt, age, s.Lifetime, s.Phase);
        }
        rt.SparkleCount = write;
    }

    private void SpawnSparkleBurst(RuntimeToy rt, float cx, float cy, int count)
    {
        for (var i = 0; i < count; i++)
        {
            var angle = (i / (float)Math.Max(1, count)) * MathF.Tau + NextRandom01() * 0.6f;
            var dist = 16f + NextRandom01() * 24f;
            PushSparkle(rt, new SparkleBurst(
                cx + MathF.Cos(angle) * dist,
                cy + MathF.Sin(angle) * dist * 0.8f,
                0f,
                0.55f + NextRandom01() * 0.35f,
                NextRandom01() * MathF.Tau));
        }
    }

    private static void PushSteamPuff(RuntimeToy rt, SteamPuff puff)
    {
        if (rt.SteamCount < RuntimeToy.MaxSteamPuffs)
        {
            rt.SteamPuffs[rt.SteamCount++] = puff;
        }
        else
        {
            Array.Copy(rt.SteamPuffs, 1, rt.SteamPuffs, 0, RuntimeToy.MaxSteamPuffs - 1);
            rt.SteamPuffs[RuntimeToy.MaxSteamPuffs - 1] = puff;
        }
    }

    private static void PushTinyPrint(RuntimeToy rt, TinyPrint print)
    {
        if (rt.TinyPrintCount < RuntimeToy.MaxTinyPrints)
        {
            rt.TinyPrints[rt.TinyPrintCount++] = print;
        }
        else
        {
            Array.Copy(rt.TinyPrints, 1, rt.TinyPrints, 0, RuntimeToy.MaxTinyPrints - 1);
            rt.TinyPrints[RuntimeToy.MaxTinyPrints - 1] = print;
        }
    }

    private static void PushZzz(RuntimeToy rt, ZzzBubble bubble)
    {
        if (rt.ZzzCount < RuntimeToy.MaxZzzBubbles)
        {
            rt.ZzzBubbles[rt.ZzzCount++] = bubble;
        }
        else
        {
            Array.Copy(rt.ZzzBubbles, 1, rt.ZzzBubbles, 0, RuntimeToy.MaxZzzBubbles - 1);
            rt.ZzzBubbles[RuntimeToy.MaxZzzBubbles - 1] = bubble;
        }
    }

    private static void PushSparkle(RuntimeToy rt, SparkleBurst sparkle)
    {
        if (rt.SparkleCount < RuntimeToy.MaxSparkles)
        {
            rt.Sparkles[rt.SparkleCount++] = sparkle;
        }
        else
        {
            Array.Copy(rt.Sparkles, 1, rt.Sparkles, 0, RuntimeToy.MaxSparkles - 1);
            rt.Sparkles[RuntimeToy.MaxSparkles - 1] = sparkle;
        }
    }

    private static RuntimeToy CreateRuntime(PlacedToy placed, float dipW, float dipH, WalrusCoatStyle walrusCoat)
    {
        var entry = ToyCatalog.Get(placed.Kind);
        var rt = new RuntimeToy
        {
            Id = placed.Id,
            Kind = placed.Kind,
            ScreenId = placed.ScreenId,
            NormalizedX = placed.NormalizedX,
            NormalizedY = placed.NormalizedY,
            AnchorBodyId = placed.AnchorBodyId,
            IsLit = placed.IsLit,
            StyleVariant = placed.StyleVariant,
            Scale = placed.Scale,
            Width = entry.Width,
            Height = entry.Height,
            WarmGlow = placed.IsLit ? 1f : 0f,
            FireFlicker = placed.IsLit ? 0.85f : 0f,
            WalrusCoat = walrusCoat,
            DriftDirection = 1f,
            Facing = placed.Kind == ToyKind.Puffin ? -1f : 1f
        };
        SyncPlacementPosition(rt, dipW, dipH, Array.Empty<Body>());
        return rt;
    }

    // Restored toys are constructed before the host reports the real monitor size.
    // Reproject their normalized coordinates on first use and after DPI/resolution changes.
    private void EnsureScreenSizeLocked(string id, float width, float height)
    {
        if (_lastScreenSizes.TryGetValue(id, out var size) && size == (width, height)) return;
        _lastScreenSizes[id] = (width, height);
        var bodies = GetBodiesForScreenLocked(id, width, height);
        foreach (var toy in _runtime.Values)
            if (string.Equals(toy.ScreenId, id, StringComparison.OrdinalIgnoreCase) && !toy.IsDragging)
                SyncPlacementPosition(toy, width, height, bodies);
    }

    private static void SyncPlacementPosition(RuntimeToy rt, float dipW, float dipH, IReadOnlyList<Body> bodies)
    {
        var halfW = rt.ScaledWidth * 0.5f;
        rt.X = Math.Clamp((float)rt.NormalizedX * dipW, halfW, MathF.Max(halfW, dipW - halfW));
        if (rt.Kind == ToyKind.Balloon)
        {
            rt.FloatY = BalloonTop(rt, dipH);
            rt.BaseY = rt.FloatY + rt.ScaledHeight;
        }
        else
        {
            var groundY = ResolveGroundY(bodies, rt.X, dipH);
            rt.BaseY = rt.NormalizedY >= 0.96
                ? groundY
                : Math.Clamp((float)rt.NormalizedY * dipH, MathF.Min(rt.ScaledHeight, groundY), groundY);
        }
        rt.Y = rt.BaseY + rt.HopOffset;
    }

    private IReadOnlyList<Body> GetBodiesForScreenLocked(string screenId, float dipW, float dipH)
    {
        _ = dipW;
        _ = dipH;
        if (!string.IsNullOrWhiteSpace(screenId) && _bodiesByScreen.TryGetValue(screenId, out var perScreen))
            return perScreen;
        if (!_hasLastBodies || _lastPrimaryBodies.Count == 0)
            return Array.Empty<Body>();
        return _lastPrimaryBodies;
    }

    private static float ResolveGroundY(IReadOnlyList<Body> bodies, float x, float dipH)
    {
        var groundY = dipH;
        for (var i = 0; i < bodies.Count; i++)
        {
            var b = bodies[i];
            if (!b.IsValid || b.Kind != BodyKind.Taskbar) continue;
            if (b.Top < dipH * 0.65f || b.Top > dipH) continue;
            if (x < b.Left - 8f || x > b.Right + 8f) continue;
            if (b.Top < groundY) groundY = b.Top;
        }
        return groundY;
    }

    private double ChooseSpreadNormX(string screenId, ToyKind kind)
    {
        var countOnScreen = 0;
        var sameKindCount = 0;
        for (var i = 0; i < _placed.Count; i++)
        {
            if (!string.Equals(_placed[i].ScreenId, screenId, StringComparison.OrdinalIgnoreCase)) continue;
            countOnScreen++;
            if (_placed[i].Kind == kind) sameKindCount++;
        }

        // Golden-ratio horizontal spread keeps toys apart across the desktop.
        if (kind == ToyKind.Walrus && sameKindCount == 0) return 0.34;
        if (kind == ToyKind.Puffin && sameKindCount == 0) return 0.56;
        var slot = (countOnScreen * 0.6180339887 + 0.19) % 0.84;
        var candidate = 0.08 + slot;
        if (kind is ToyKind.Walrus or ToyKind.Puffin)
        {
            for (var attempt = 0; attempt < 8 && HasNearbyToyLocked(screenId, kind, candidate, 0.06); attempt++)
            {
                slot = (slot + 0.19) % 0.84;
                candidate = 0.08 + slot;
            }
        }
        return candidate;
    }

    private bool HasNearbyToyLocked(string screenId, ToyKind kind, double normX, double minDistance)
    {
        for (var i = 0; i < _placed.Count; i++)
        {
            var item = _placed[i];
            if (item.Kind != kind) continue;
            if (!string.Equals(item.ScreenId, screenId, StringComparison.OrdinalIgnoreCase)) continue;
            if (Math.Abs(item.NormalizedX - normX) < minDistance) return true;
        }
        return false;
    }

    private int FindPlacedIndexLocked(Guid id)
    {
        for (var i = 0; i < _placed.Count; i++)
        {
            if (_placed[i].Id == id) return i;
        }
        return -1;
    }

    private bool HasLitStoveLocked()
    {
        for (var i = 0; i < _placed.Count; i++)
        {
            if (_placed[i].Kind == ToyKind.Stove && _placed[i].IsLit) return true;
        }
        return false;
    }

    private PlacedToy[] ClonePlacedLocked()
    {
        var arr = new PlacedToy[_placed.Count];
        for (var i = 0; i < _placed.Count; i++)
            arr[i] = _placed[i].Clone();
        return arr;
    }

    private void EnqueueCueLocked(ToyAudioCue cue)
    {
        if (cue == ToyAudioCue.None) return;
        while (_audioQueue.Count >= MaxAudioCues)
            _audioQueue.Dequeue();
        _audioQueue.Enqueue(cue);
    }

    private uint NextRandom()
    {
        var x = _rng;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        _rng = x == 0 ? 0x6D2B79F5u : x;
        return _rng;
    }

    private float NextRandom01() => (NextRandom() & 0x00FFFFFFu) / 16777216f;

    private static int CompareDrawOrder(RuntimeToy a, RuntimeToy b)
    {
        if (a.IsDragging != b.IsDragging) return a.IsDragging ? 1 : -1;
        if (a.InFlight != b.InFlight) return a.InFlight ? 1 : -1;
        var pa = GetLayerOrder(a.Kind);
        var pb = GetLayerOrder(b.Kind);
        if (pa != pb) return pa.CompareTo(pb);
        return a.Id.CompareTo(b.Id);
    }

    private static int GetLayerOrder(ToyKind kind) => kind switch
    {
        ToyKind.Balloon => 0,
        ToyKind.Stove => 1,
        ToyKind.Chimes => 2,
        ToyKind.Seal => 3,
        ToyKind.AuroraJar => 4,
        ToyKind.SnowOwl => 5,
        ToyKind.CurlingStone => 6,
        ToyKind.YarnBall => 7,
        ToyKind.Walrus => 8,
        ToyKind.Puffin => 9,
        ToyKind.PaperCrane => 10,
        ToyKind.Hedgehog => 11,
        ToyKind.Sheep => 12,
        ToyKind.Penguin => 13,
        ToyKind.Dog => 14,
        ToyKind.Duck => 15,
        ToyKind.Cat => 16,
        ToyKind.Snowman => 5,
        ToyKind.Snowball => 17,
        _ => 18
    };

    private static bool TryGetScreenDipSize(DesktopScreen screen, out float dipW, out float dipH)
    {
        dipW = 0f;
        dipH = 0f;
        if (string.IsNullOrWhiteSpace(screen.Id)) return false;
        if (screen.Width <= 0 || screen.Height <= 0) return false;
        if (!float.IsFinite(screen.Scale) || screen.Scale <= 0.1f) return false;
        dipW = screen.Width / screen.Scale;
        dipH = screen.Height / screen.Scale;
        return float.IsFinite(dipW) && float.IsFinite(dipH) && dipW >= 64f && dipH >= 64f;
    }

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static float SanitizeFinite(float value, float fallback) =>
        float.IsFinite(value) ? value : fallback;
}
