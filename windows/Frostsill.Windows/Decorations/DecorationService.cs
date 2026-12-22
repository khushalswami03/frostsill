using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Frostsill.Core;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Decorations;

/// <summary>Per-monitor persisted pixel props and softly moving strings of lights.</summary>
public sealed class DecorationService
{
    private readonly string dataDirectory;
    private readonly DecorationCatalog catalog;
    private readonly Dictionary<string, DecorationScene> scenes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SceneHistory> history = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LightRuntime> lightRuntimes = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, float> propVelocities = [];
    private IReadOnlyDictionary<string, IReadOnlyList<Body>> iconBodies = new Dictionary<string, IReadOnlyList<Body>>(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();
    private readonly object persistGate = new();
    private long stateVersion;
    private long lastPersistedVersion;
    private DesktopHost? host;
    private bool loaded;
    private volatile bool unreadableOriginal;
    private const int LoadRetryCount = 5;
    private const int LoadRetryDelayMs = 100;
    private readonly Dictionary<string, Vector2> previousCursors = new(StringComparer.Ordinal);
    private DateTime lastMotionSave = DateTime.UtcNow;
    private DateTime lastIconPoll = DateTime.MinValue;
    private Task? iconPoll;
    private int activeIconWorkers;
    private const int MaxInFlightIconWorkers = 2;
    internal static readonly TimeSpan IconPollTimeout = TimeSpan.FromSeconds(2);
    private bool includeDesktopIcons;
    private DateTime lastIconSuccess = DateTime.MinValue;
    private bool editorOpen;
    private int iconGeneration;
    private SceneEditorWindow? editorWindow;

    private const int TwinkleTiers = 4;
    private readonly record struct BulbVisual(
        RadialGradientBrush[] OuterBloom,
        RadialGradientBrush[] InnerHalo,
        RadialGradientBrush GlassBody);
    private readonly record struct PropGlow(
        double NormX,
        double NormY,
        double RadiusXFactor,
        double RadiusYFactor,
        RadialGradientBrush Brush);

    private readonly Dictionary<string, DrawingGroup> spriteDrawings = new(StringComparer.Ordinal);
    private static readonly Pen WireOuterPen = CreateFrozenPen(Color.FromRgb(24, 40, 34), 2.6, round: true);
    private static readonly Pen WireSheenPen = CreateFrozenPen(Color.FromRgb(106, 134, 123), 0.95, round: true);
    private static readonly Pen SocketStemPen = CreateFrozenPen(Color.FromRgb(45, 66, 58), 1.9, round: true);
    private static readonly Pen SocketCapPen = CreateFrozenPen(Color.FromRgb(72, 94, 84), 2.8, round: true);
    private static readonly SolidColorBrush BulbGlintBrush = CreateFrozenBrush(Color.FromArgb(220, 255, 255, 255));
    private static readonly RadialGradientBrush PropShadowBrush = CreateContactShadowBrush();
    private static readonly Dictionary<LightPalette, BulbVisual[]> LightPalettes = BuildLightPalettes();
    private static readonly Dictionary<string, PropGlow[]> PropGlows = BuildPropGlows();

    public event EventHandler? Changed;
    public DecorationCatalog Catalog => catalog;
    public bool IncludeDesktopIcons
    {
        get { lock (gate) return includeDesktopIcons; }
    }

    public DecorationService(string dataDirectory, DecorationCatalog? catalog = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        this.dataDirectory = Path.GetFullPath(dataDirectory);
        this.catalog = catalog ?? new DecorationCatalog();
    }

    public void Attach(DesktopHost desktopHost) => host = desktopHost ?? throw new ArgumentNullException(nameof(desktopHost));

    public void SetDesktopIconAnchors(bool enabled)
    {
        EnsureLoaded();
        lock (gate)
        {
            if (includeDesktopIcons == enabled) return;
            includeDesktopIcons = enabled;
            iconGeneration++;
            try
            {
                Persist();
                if (!enabled) iconBodies = new Dictionary<string, IReadOnlyList<Body>>(StringComparer.OrdinalIgnoreCase);
            }
            catch
            {
                includeDesktopIcons = !enabled;
                iconGeneration++;
                throw;
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public DecorationScene Scene(string screenId)
    {
        EnsureLoaded();
        lock (gate) return scenes.GetValueOrDefault(screenId) ?? DecorationScene.Empty;
    }

    public void Save(string screenId, DecorationScene scene) => Commit(screenId, scene.Bounded(catalog.Ids));

    public void Clear(string screenId) => Commit(screenId, DecorationScene.Empty);

    internal bool CanUndo(string screenId) { lock (gate) return history.GetValueOrDefault(screenId)?.CanUndo == true; }
    internal bool CanRedo(string screenId) { lock (gate) return history.GetValueOrDefault(screenId)?.CanRedo == true; }
    internal bool Undo(string screenId) => Commit(screenId, null, redo: false);
    internal bool Redo(string screenId) => Commit(screenId, null, redo: true);

    // Only explicit changes enter history. Physics updates persist independently.
    private bool Commit(string screenId, DecorationScene? scene, bool? redo = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(screenId);
        EnsureLoaded();
        lock (gate)
        {
            var changes = history.GetValueOrDefault(screenId);
            if (redo.HasValue) scene = changes?.Peek(redo.Value);
            if (scene is null) return false;

            var previous = scenes.GetValueOrDefault(screenId);
            var before = previous ?? DecorationScene.Empty;
            if (!redo.HasValue && SceneHistory.Same(before, scene)) return false;

            if (scene.Props.Count == 0 && scene.Lights.Count == 0) scenes.Remove(screenId);
            else scenes[screenId] = scene;
            try { Persist(); }
            catch
            {
                if (previous is not null) scenes[screenId] = previous;
                else scenes.Remove(screenId);
                throw;
            }

            // Keep a complete snapshot, including light joints. Failed writes never consume an undo.
            changes ??= history[screenId] = new SceneHistory();
            if (redo.HasValue) changes.Move(redo.Value, before);
            else changes.Record(before);
            lightRuntimes.Remove(screenId);
            foreach (var prop in before.Props) propVelocities.Remove(prop.Id);
            previousCursors.Remove(screenId);
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void SelectPreset(string screenId, DecorationPreset preset, DesktopScreen screen)
    {
        Save(screenId, catalog.CreatePreset(preset, screen, GetHostBodies(screen)));
    }

    public IReadOnlyList<Body> GetBodies(DesktopScreen screen) =>
        BuildBodies(screen, GetHostBodies(screen));

    public IReadOnlyList<Body> GetBodies(DesktopFrameContext context) =>
        BuildBodies(context.Screen, context.Bodies);

    public void Render(DesktopFrameContext context)
    {
        var screen = context.Screen;
        EnsureLoaded();
        DecorationScene? placed;
        lock (gate) placed = scenes.GetValueOrDefault(screen.Id);
        if (placed is null || (placed.Props.Count == 0 && placed.Lights.Count == 0))
        {
            // Clear any old colliders without constructing a new scene for every empty frame.
            PublishBodies(screen, Array.Empty<Body>());
            return;
        }
        var current = AdvanceProps(screen, placed, context.Bodies, context.Pointer,
            context.DeltaSeconds, context.Tool);
        var currentBodies = BuildBodies(screen, context.Bodies);
        var id = screen.Id;
        var runtime = GetLightRuntime(id, current.Lights, screen);
        var hasIconAnchors = HasIconAnchors(current.Lights);
        runtime.Advance(current.Lights, screen, GetAnchorBodies(screen, editorOpen || hasIconAnchors), context.Wind,
            context.Pointer, context.DeltaSeconds, context.ReducedMotion);

        var drawing = context.Canvas;
        RenderProps(drawing, screen, context.Bodies, current.Props);
        RenderLights(drawing, runtime);
        PublishBodies(screen, currentBodies);
    }

    private DecorationScene AdvanceProps(DesktopScreen screen, DecorationScene current,
        IReadOnlyList<Body> bodies, Vector2? pointer, float elapsed, SnowTool tool)
    {
        var now = DateTime.UtcNow;
        var dt = PropPhysics.ClampDelta(elapsed);
        if (current.Props.Count == 0)
        {
            previousCursors.Remove(screen.Id);
            return current;
        }
        var hasCursorDelta = PropPhysics.ConsumeCursorDelta(previousCursors, screen.Id, pointer, out var horizontalDelta);
        var cursor = hasCursorDelta ? pointer!.Value : default;
        var multiplier = tool == SnowTool.Shovel ? 1.5f : 1f;
        var props = current.Props;
        List<PlacedDecoration>? updatedProps = null;
        var changed = false;
        var screenWidth = DipWidth(screen);
        for (var index = 0; index < props.Count; index++)
        {
            var prop = props[index];
            if (!prop.Pushes || catalog.Find(prop.AssetId) is not { } piece) continue;
            var velocity = propVelocities.GetValueOrDefault(prop.Id);
            if (!hasCursorDelta && velocity == 0f) continue;
            var frame = DecorationPlacement.Frame(prop, piece, screen, bodies);
            var width = (float)frame.Width;
            var height = (float)frame.Height;
            var left = (float)frame.Left;
            var top = (float)frame.Top;
            var propHorizontal = 0f;
            if (hasCursorDelta)
            {
                var closest = new Vector2(Math.Clamp(cursor.X, left, left + width), Math.Clamp(cursor.Y, top, top + height));
                if (Vector2.DistanceSquared(cursor, closest) <= 34f * 34f)
                    propHorizontal = horizontalDelta;
            }
            var (movement, nextVelocity) = PropPhysics.StepVelocity(velocity, propHorizontal, dt, multiplier);
            if (movement == 0f && nextVelocity == 0f)
            {
                if (velocity != 0f) propVelocities.Remove(prop.Id);
                continue;
            }
            var rail = DecorationPlacement.RailFor(prop.Support, screen, bodies);
            var requestedCenter = prop.X * screenWidth;
            var baseCenter = Math.Abs(requestedCenter - frame.CenterX) <= 2.0 ? requestedCenter : frame.CenterX;
            var center = baseCenter + movement;
            var minimumCenter = rail.Left + width / 2;
            var maximumCenter = rail.Right - width / 2;
            center = Math.Clamp(center, minimumCenter, Math.Max(minimumCenter, maximumCenter));
            var collisionList = updatedProps ?? props;
            for (var otherIndex = 0; otherIndex < collisionList.Count; otherIndex++)
            {
                var other = collisionList[otherIndex];
                if (other.Id == prop.Id || other.Support != prop.Support || catalog.Find(other.AssetId) is not { } otherPiece) continue;
                var otherFrame = DecorationPlacement.Frame(other, otherPiece, screen, bodies);
                if (frame.Top + frame.Height < otherFrame.Top + 2 || otherFrame.Top + otherFrame.Height < frame.Top + 2) continue;
                var otherWidth = otherFrame.Width;
                var otherCenter = otherFrame.CenterX;
                if (movement > 0 && otherCenter > baseCenter)
                    center = Math.Min(center, otherCenter - otherWidth / 2 - width / 2);
                else if (movement < 0 && otherCenter < baseCenter)
                    center = Math.Max(center, otherCenter + otherWidth / 2 + width / 2);
            }
            center = Math.Clamp(center, minimumCenter, Math.Max(minimumCenter, maximumCenter));
            velocity = Math.Abs(center - (baseCenter + movement)) > 0.01 ? 0f : nextVelocity;
            if (velocity == 0f) propVelocities.Remove(prop.Id);
            else propVelocities[prop.Id] = velocity;
            var x = Math.Clamp(center / screenWidth, 0, 1);
            if (Math.Abs(x - prop.X) * screenWidth > 0.001)
            {
                updatedProps ??= new List<PlacedDecoration>(props);
                updatedProps[index] = prop with { X = x };
                changed = true;
            }
        }
        if (!changed || updatedProps is null) return current;
        var updated = current with { Props = updatedProps };
        byte[]? snapshot = null;
        long snapshotVersion = 0;
        lock (gate)
        {
            scenes[screen.Id] = updated;
            stateVersion++;
            if ((now - lastMotionSave).TotalSeconds >= 1)
            {
                lastMotionSave = now;
                try
                {
                    snapshot = SerializeDocumentLocked();
                    snapshotVersion = stateVersion;
                }
                catch (InvalidDataException) { /* Keep the moving scene responsive if it exceeds the size limit. */ }
            }
        }
        if (snapshot is not null)
        {
            try { WriteDocumentBytes(snapshot, snapshotVersion); }
            catch (IOException) { /* Keep the moving scene responsive if storage is unavailable. */ }
            catch (UnauthorizedAccessException) { /* Keep the moving scene responsive if storage is unavailable. */ }
        }
        return updated;
    }

    private static bool HasIconAnchors(IReadOnlyList<HangingLight> lights)
    {
        for (var i = 0; i < lights.Count; i++)
        {
            var anchors = lights[i].Anchors;
            for (var j = 0; j < anchors.Count; j++)
                if (anchors[j].BodyId < 0) return true;
        }
        return false;
    }

    public void OpenEditor(DesktopHost host, string? screenId = null)
    {
        Attach(host);
        if (editorWindow is { IsVisible: true })
        {
            if (screenId is not null) editorWindow.SelectScreen(screenId);
            if (editorWindow.WindowState == WindowState.Minimized) editorWindow.WindowState = WindowState.Normal;
            editorWindow.Activate();
            return;
        }
        editorOpen = true;
        editorWindow = new SceneEditorWindow(this, host, catalog);
        if (screenId is not null) editorWindow.SelectScreen(screenId);
        editorWindow.Closed += (_, _) => { editorOpen = false; editorWindow = null; };
        editorWindow.Show();
    }

    public IReadOnlyList<Body> GetAnchorBodies(DesktopScreen screen, bool allowRefresh = false)
    {
        var bodies = GetHostBodies(screen);
        bool includeIcons;
        lock (gate) includeIcons = includeDesktopIcons;
        if (!includeIcons) return bodies;
        if (allowRefresh) RefreshIconGeometry();
        lock (gate)
            return includeDesktopIcons && iconBodies.TryGetValue(screen.Id, out var icons)
                ? bodies.Concat(icons).ToArray()
                : bodies;
    }

    private void RefreshIconGeometry()
    {
        var desktop = host;
        if (desktop is null) return;
        lock (gate)
        {
            if (!includeDesktopIcons || (DateTime.UtcNow - lastIconPoll).TotalSeconds < 1) return;
        }
        var screens = desktop.Screens.ToArray();
        if (screens.Length == 0) return;
        lock (gate)
        {
            if (!includeDesktopIcons || (DateTime.UtcNow - lastIconPoll).TotalSeconds < 1) return;
            if (lastIconSuccess != DateTime.MinValue && (DateTime.UtcNow - lastIconSuccess).TotalSeconds > 10)
                iconBodies = new Dictionary<string, IReadOnlyList<Body>>(StringComparer.OrdinalIgnoreCase);
            if (iconPoll is { IsCompleted: false }) return;
            if (Interlocked.Increment(ref activeIconWorkers) > MaxInFlightIconWorkers)
            {
                Interlocked.Decrement(ref activeIconWorkers);
                return;
            }
            lastIconPoll = DateTime.UtcNow;
            var generation = iconGeneration;
            iconPoll = PollWithTimeout(
                () => ExplorerIconGeometry.Read(screens),
                IconPollTimeout,
                () => Interlocked.Decrement(ref activeIconWorkers))
                .ContinueWith(task =>
                {
                    lock (gate)
                    {
                        iconPoll = null;
                        if (task.Status != TaskStatus.RanToCompletion || task.Result is null) return;
                        if (!includeDesktopIcons || generation != iconGeneration) return;
                        iconBodies = task.Result;
                        lastIconSuccess = DateTime.UtcNow;
                    }
                }, TaskScheduler.Default);
        }
    }

    internal static async Task<IReadOnlyDictionary<string, IReadOnlyList<Body>>?> PollWithTimeout(
        Func<IReadOnlyDictionary<string, IReadOnlyList<Body>>?> reader,
        TimeSpan timeout,
        Action? onWorkerExit = null)
    {
        var tcs = new TaskCompletionSource<IReadOnlyDictionary<string, IReadOnlyList<Body>>?>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new Thread(() =>
        {
            try { tcs.TrySetResult(reader()); }
            catch (Exception) { tcs.TrySetResult(null); }
            finally { onWorkerExit?.Invoke(); }
        })
        {
            IsBackground = true,
            Name = "Frostsill Icon Geometry"
        };
        worker.SetApartmentState(ApartmentState.MTA);
        try { worker.Start(); }
        catch (Exception)
        {
            onWorkerExit?.Invoke();
            return null;
        }
        try
        {
            return await tcs.Task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    private IReadOnlyList<Body> GetHostBodies(DesktopScreen screen) =>
        host?.GetBodies(screen) ?? Array.Empty<Body>();

    private IReadOnlyList<Body> BuildBodies(DesktopScreen screen, IReadOnlyList<Body> hostBodies)
    {
        var scene = Scene(screen.Id);
        var bodies = new List<Body>(scene.Props.Count * 6);
        foreach (var item in scene.Props)
        {
            var piece = catalog.Find(item.AssetId);
            if (piece is null) continue;
            var frame = DecorationPlacement.Frame(item, piece, screen, hostBodies);
            var scale = frame.Width / piece.Width;
            var bands = catalog.ColliderBands(item.AssetId);
            for (var index = 0; index < bands.Count; index++)
            {
                var band = bands[index];
                var bodyId = StableBodyId(item.Id, index);
                bodies.Add(new Body(bodyId,
                    new Vector2((float)(frame.Left + band.X * scale), (float)(frame.Top + band.Y * scale)),
                    new Vector2(Math.Max(8, band.Width * (float)scale), Math.Max(8, band.Height * (float)scale)), BodyKind.Decoration, 1));
            }
        }
        return bodies;
    }

    private void PublishBodies(DesktopScreen screen, IReadOnlyList<Body> bodies)
    {
        host?.SetDecorationBodies(screen, bodies);
    }

    private void RenderProps(DrawingContext drawing, DesktopScreen screen, IReadOnlyList<Body> hostBodies,
        IReadOnlyList<PlacedDecoration> props)
    {
        foreach (var item in props)
        {
            var piece = catalog.Find(item.AssetId);
            if (piece is null) continue;
            var frame = DecorationPlacement.Frame(item, piece, screen, hostBodies);
            var scale = frame.Width / Math.Max(1, piece.Width);
            if (PropGlows.TryGetValue(item.AssetId, out var glows))
            {
                foreach (var glow in glows)
                {
                    var center = new Point(frame.Left + frame.Width * glow.NormX, frame.Top + frame.Height * glow.NormY);
                    drawing.DrawEllipse(glow.Brush, null, center,
                        frame.Width * glow.RadiusXFactor, frame.Height * glow.RadiusYFactor);
                }
            }
            var baseY = frame.Top + piece.SolidBottom * scale;
            var shadowRadiusX = frame.Width * 0.56;
            var shadowRadiusY = Math.Clamp(frame.Width * 0.085, 3.0, 9.0);
            drawing.DrawEllipse(PropShadowBrush, null,
                new Point(frame.CenterX, baseY - 0.5), shadowRadiusX, shadowRadiusY);

            var transform = new MatrixTransform(scale, 0, 0, frame.Height / Math.Max(1, piece.Height), frame.Left, frame.Top);
            transform.Freeze();
            drawing.PushTransform(transform);
            drawing.DrawDrawing(GetSpriteDrawing(item.AssetId, piece));
            drawing.Pop();
        }
    }

    private DrawingGroup GetSpriteDrawing(string assetId, DecorationPiece piece)
    {
        if (spriteDrawings.TryGetValue(assetId, out var cached)) return cached;
        var group = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(group, BitmapScalingMode.NearestNeighbor);
        using (var context = group.Open())
            context.DrawImage(catalog.Image(assetId), new Rect(0, 0, piece.Width, piece.Height));
        group.Freeze();
        spriteDrawings[assetId] = group;
        return group;
    }

    private LightRuntime GetLightRuntime(string screenId, IReadOnlyList<HangingLight> lights, DesktopScreen screen)
    {
        lock (gate)
        {
            if (!lightRuntimes.TryGetValue(screenId, out var runtime))
                lightRuntimes[screenId] = runtime = new LightRuntime();
            runtime.Configure(lights, screen);
            return runtime;
        }
    }

    private static Dictionary<LightPalette, BulbVisual[]> BuildLightPalettes() => new()
    {
        [LightPalette.Classic] = CreatePalette(
            Color.FromRgb(255, 89, 105), Color.FromRgb(255, 215, 120),
            Color.FromRgb(103, 227, 172), Color.FromRgb(104, 183, 255), Color.FromRgb(222, 149, 255)),
        [LightPalette.WarmWhite] = CreatePalette(
            Color.FromRgb(255, 235, 194), Color.FromRgb(255, 215, 136), Color.FromRgb(255, 244, 223)),
        [LightPalette.Peppermint] = CreatePalette(
            Color.FromRgb(255, 83, 103), Color.FromRgb(255, 244, 220), Color.FromRgb(255, 131, 138)),
        [LightPalette.Frost] = CreatePalette(
            Color.FromRgb(128, 201, 255), Color.FromRgb(215, 246, 255),
            Color.FromRgb(158, 176, 255), Color.FromRgb(238, 247, 255))
    };

    private static Dictionary<string, PropGlow[]> BuildPropGlows()
    {
        var lampWide = CreateRadialGlow(Color.FromRgb(255, 203, 114), 86, 34);
        var lampCore = CreateRadialGlow(Color.FromRgb(255, 230, 168), 148, 62);
        var lanternWide = CreateRadialGlow(Color.FromRgb(255, 216, 132), 88, 34);
        var lanternCore = CreateRadialGlow(Color.FromRgb(255, 240, 190), 140, 52);
        var stallGlow = CreateRadialGlow(Color.FromRgb(255, 202, 118), 72, 28);
        var windowGlow = CreateRadialGlow(Color.FromRgb(255, 201, 122), 68, 24);
        var brickWindowGlow = CreateRadialGlow(Color.FromRgb(255, 190, 112), 58, 20);
        var starGlow = CreateRadialGlow(Color.FromRgb(255, 226, 140), 110, 42);
        var treeGlow = CreateRadialGlow(Color.FromRgb(255, 212, 138), 42, 16);
        return new Dictionary<string, PropGlow[]>(StringComparer.Ordinal)
        {
            ["Corner streetlamp"] =
            [
                new(7.0 / 14.0, 9.5 / 38.0, 2.8, 1.05, lampWide),
                new(7.0 / 14.0, 9.5 / 38.0, 1.25, 0.42, lampCore)
            ],
            ["Candle lantern"] =
            [
                new(7.5 / 15.0, 13.5 / 21.0, 2.4, 1.55, lanternWide),
                new(7.5 / 15.0, 13.5 / 21.0, 1.0, 0.65, lanternCore)
            ],
            ["Cocoa stall"] =
            [
                new(25.0 / 50.0, 14.5 / 34.0, 0.85, 0.65, stallGlow)
            ],
            ["Alpine chalet"] =
            [
                new(24.0 / 49.0, 12.5 / 34.0, 0.22, 0.32, windowGlow),
                new(12.0 / 49.0, 25.0 / 34.0, 0.28, 0.42, windowGlow),
                new(36.0 / 49.0, 25.0 / 34.0, 0.28, 0.42, windowGlow)
            ],
            ["Holiday brownstone"] =
            [
                new(11.0 / 45.0, 14.0 / 50.0, 0.26, 0.26, brickWindowGlow),
                new(22.0 / 45.0, 14.0 / 50.0, 0.26, 0.26, brickWindowGlow),
                new(33.0 / 45.0, 14.0 / 50.0, 0.26, 0.26, brickWindowGlow),
                new(11.0 / 45.0, 28.0 / 50.0, 0.26, 0.26, brickWindowGlow),
                new(22.0 / 45.0, 28.0 / 50.0, 0.26, 0.26, brickWindowGlow),
                new(33.0 / 45.0, 28.0 / 50.0, 0.26, 0.26, brickWindowGlow)
            ],
            ["Decorated fir"] =
            [
                new(19.5 / 39.0, 6.0 / 49.0, 0.52, 0.40, starGlow),
                new(19.5 / 39.0, 28.0 / 49.0, 0.72, 0.52, treeGlow)
            ]
        };
    }

    private static BulbVisual[] CreatePalette(params Color[] colors)
    {
        var entries = new BulbVisual[colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var color = colors[i];
            var outer = new RadialGradientBrush[TwinkleTiers];
            var inner = new RadialGradientBrush[TwinkleTiers];
            for (var tier = 0; tier < TwinkleTiers; tier++)
            {
                var scale = 0.72 + tier * 0.10;
                outer[tier] = CreateOuterBloomBrush(color, scale);
                inner[tier] = CreateInnerHaloBrush(color, scale);
            }
            entries[i] = new BulbVisual(outer, inner, CreateGlassBulbBrush(color));
        }
        return entries;
    }

    private static RadialGradientBrush CreateOuterBloomBrush(Color color, double scale)
    {
        var warmCore = LerpColor(color, Colors.White, 0.25);
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(WithAlpha(warmCore, (byte)Math.Clamp(Math.Round(78 * scale), 0, 255)), 0.0));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, (byte)Math.Clamp(Math.Round(40 * scale), 0, 255)), 0.28));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, (byte)Math.Clamp(Math.Round(14 * scale), 0, 255)), 0.62));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, 0), 1.0));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateInnerHaloBrush(Color color, double scale)
    {
        var hotCore = LerpColor(color, Colors.White, 0.65);
        var midTone = LerpColor(color, Colors.White, 0.25);
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(WithAlpha(hotCore, (byte)Math.Clamp(Math.Round(185 * scale), 0, 255)), 0.0));
        brush.GradientStops.Add(new GradientStop(WithAlpha(midTone, (byte)Math.Clamp(Math.Round(96 * scale), 0, 255)), 0.42));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, 0), 1.0));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateGlassBulbBrush(Color color)
    {
        var innerGlass = LerpColor(color, Colors.White, 0.52);
        var shadedEdge = LerpColor(color, Colors.Black, 0.26);
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.42, 0.36),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.52,
            RadiusY = 0.58
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(255, 253, 248), 0.0));
        brush.GradientStops.Add(new GradientStop(innerGlass, 0.32));
        brush.GradientStops.Add(new GradientStop(color, 0.78));
        brush.GradientStops.Add(new GradientStop(shadedEdge, 1.0));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateContactShadowBrush()
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(132, 6, 14, 28), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(58, 8, 18, 34), 0.55));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 18, 34), 1.0));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush CreateRadialGlow(Color color, byte centerAlpha, byte midAlpha)
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, centerAlpha), 0.0));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, midAlpha), 0.45));
        brush.GradientStops.Add(new GradientStop(WithAlpha(color, 0), 1.0));
        brush.Freeze();
        return brush;
    }

    private static Color LerpColor(Color first, Color second, double t) => Color.FromRgb(
        (byte)Math.Round(first.R + (second.R - first.R) * t),
        (byte)Math.Round(first.G + (second.G - first.G) * t),
        (byte)Math.Round(first.B + (second.B - first.B) * t));

    private static Color WithAlpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen CreateFrozenPen(Color color, double thickness, bool round = false)
    {
        var pen = new Pen(CreateFrozenBrush(color), thickness);
        if (round)
        {
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.LineJoin = PenLineJoin.Round;
        }
        pen.Freeze();
        return pen;
    }

    private static void RenderLights(DrawingContext drawing, LightRuntime runtime)
    {
        foreach (var line in runtime.Lines)
        {
            if (line.Points.Count < 2) continue;
            var palette = LightPalettes.GetValueOrDefault(line.Palette) ?? LightPalettes[LightPalette.Classic];
            var bulbs = line.BulbSpecs;

            // 1. Wide soft atmospheric bloom under the cord and bulbs.
            for (var index = 0; index < bulbs.Count; index++)
            {
                var bulb = bulbs[index];
                var visual = palette[bulb.ColorIndex % palette.Length];
                var tier = TwinkleTier(line, bulb.Phase);
                var center = new Point(bulb.Position.X, bulb.Position.Y + 3.7 + bulb.Height * 0.5);
                var bloomRadius = bulb.Width * 5.0;
                drawing.DrawEllipse(visual.OuterBloom[tier], null, center, bloomRadius, bloomRadius);
            }

            // 2. Smooth quadratic Bezier insulated cord + cool-sage specular sheen.
            var wire = BuildWireGeometry(line.Points);
            drawing.DrawGeometry(null, WireOuterPen, wire);
            drawing.DrawGeometry(null, WireSheenPen, wire);

            // 3. Socket stems attached to the cord.
            var stems = BuildSocketStemGeometry(bulbs);
            drawing.DrawGeometry(null, SocketStemPen, stems);

            // 4. Inner hot halos and teardrop glass bulbs.
            for (var index = 0; index < bulbs.Count; index++)
            {
                var bulb = bulbs[index];
                var visual = palette[bulb.ColorIndex % palette.Length];
                var tier = TwinkleTier(line, bulb.Phase);
                var center = new Point(bulb.Position.X, bulb.Position.Y + 3.7 + bulb.Height * 0.5);
                var innerRadius = bulb.Width * 2.0;
                drawing.DrawEllipse(visual.InnerHalo[tier], null, center, innerRadius, innerRadius);
                drawing.DrawEllipse(visual.GlassBody, null, center, bulb.Width * 0.5, bulb.Height * 0.5);
            }

            // 5. Socket collar caps hugging the top rim of each bulb.
            var caps = BuildSocketCapGeometry(bulbs);
            drawing.DrawGeometry(null, SocketCapPen, caps);

            // 6. Crisp upper-left glass specular glint.
            for (var index = 0; index < bulbs.Count; index++)
            {
                var bulb = bulbs[index];
                var center = new Point(bulb.Position.X, bulb.Position.Y + 3.7 + bulb.Height * 0.5);
                drawing.DrawEllipse(BulbGlintBrush, null,
                    new Point(center.X - bulb.Width * 0.16, center.Y - bulb.Height * 0.18),
                    Math.Max(0.7, bulb.Width * 0.17), Math.Max(0.9, bulb.Height * 0.16));
            }
        }
    }

    private static int TwinkleTier(RuntimeLine line, float phase)
    {
        if (line.ReducedMotion) return TwinkleTiers - 1;
        var wave = 0.5f + 0.5f * MathF.Sin(line.SimulationTime * 2.1f + phase);
        return Math.Clamp((int)(wave * TwinkleTiers), 0, TwinkleTiers - 1);
    }

    internal static StreamGeometry BuildWireGeometry(IReadOnlyList<Vector2> points)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(new Point(points[0].X, points[0].Y), false, false);
            if (points.Count == 2)
            {
                path.LineTo(new Point(points[1].X, points[1].Y), true, false);
            }
            else
            {
                for (var i = 1; i < points.Count - 1; i++)
                {
                    var control = points[i];
                    var next = points[i + 1];
                    var mid = new Point((control.X + next.X) * 0.5, (control.Y + next.Y) * 0.5);
                    path.QuadraticBezierTo(new Point(control.X, control.Y), mid, true, false);
                }
                var last = points[^1];
                path.LineTo(new Point(last.X, last.Y), true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private static StreamGeometry BuildSocketStemGeometry(IReadOnlyList<BulbDescriptor> bulbs)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            for (var i = 0; i < bulbs.Count; i++)
            {
                var p = bulbs[i].Position;
                path.BeginFigure(new Point(p.X, p.Y), false, false);
                path.LineTo(new Point(p.X, p.Y + 3.4), true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    private static StreamGeometry BuildSocketCapGeometry(IReadOnlyList<BulbDescriptor> bulbs)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            for (var i = 0; i < bulbs.Count; i++)
            {
                var bulb = bulbs[i];
                var half = Math.Min(1.5, bulb.Width * 0.30);
                var y = bulb.Position.Y + 3.7;
                path.BeginFigure(new Point(bulb.Position.X - half, y), false, false);
                path.LineTo(new Point(bulb.Position.X + half, y), true, false);
            }
        }
        geometry.Freeze();
        return geometry;
    }

    internal static LightAnchor SnapAnchor(Point point, DesktopScreen screen, IReadOnlyList<Body> bodies)
    {
        var best = point;
        long? bodyId = null;
        AnchorEdge? bestEdge = null;
        var persistBodyId = false;
        var fraction = 0.0;
        var shortest = 30.0;
        foreach (var body in bodies)
        {
            foreach (var edge in Enum.GetValues<AnchorEdge>())
            {
                var candidate = SnapToEdge(point, body.Left, body.Top, body.Right, body.Bottom, edge, out var edgeFraction);
                var distance = (candidate - point).Length;
                if (distance < shortest) shortest = distance; else continue;
                best = candidate;
                bodyId = body.Id;
                persistBodyId = body.Id > 0 && body.Kind == BodyKind.Decoration;
                bestEdge = edge;
                fraction = edgeFraction;
            }
        }
        foreach (var edge in new[] { AnchorEdge.Top, AnchorEdge.Left, AnchorEdge.Right })
        {
            var candidate = SnapToEdge(point, 0, 0, DipWidth(screen), DipHeight(screen), edge, out var edgeFraction);
            var distance = (candidate - point).Length;
            if (distance < shortest)
            {
                shortest = distance;
                best = candidate;
                bodyId = null;
                persistBodyId = false;
                bestEdge = edge;
                fraction = edgeFraction;
            }
        }
        return new LightAnchor(best.X / Math.Max(1, DipWidth(screen)), best.Y / Math.Max(1, DipHeight(screen)),
            bodyId, bestEdge, fraction, persistBodyId);
    }

    internal static double DipWidth(DesktopScreen screen) => screen.Width / Math.Max(.25, screen.Scale);
    internal static double DipHeight(DesktopScreen screen) => screen.Height / Math.Max(.25, screen.Scale);

    private static Point SnapToEdge(Point point, double left, double top, double right, double bottom,
        AnchorEdge edge, out double fraction)
    {
        if (edge is AnchorEdge.Top or AnchorEdge.Bottom)
        {
            fraction = Math.Clamp((point.X - left) / Math.Max(1, right - left), 0, 1);
            return new Point(left + fraction * (right - left), edge == AnchorEdge.Top ? top : bottom);
        }
        fraction = Math.Clamp((point.Y - top) / Math.Max(1, bottom - top), 0, 1);
        return new Point(edge == AnchorEdge.Left ? left : right, top + fraction * (bottom - top));
    }

    private void EnsureLoaded()
    {
        lock (gate)
        {
            if (loaded) return;
            loaded = true;
            var path = Path.Combine(dataDirectory, "scenes.json");
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var directoryInfo = new DirectoryInfo(dataDirectory);
                    if (!directoryInfo.Exists || directoryInfo.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                    var info = new FileInfo(path);
                    if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                    if (info.Length > DecorationJson.MaximumBytes)
                    {
                        unreadableOriginal = true;
                        return;
                    }
                    if (info.Length < 2)
                    {
                        if (info.Length > 0)
                            BackupCorruptSceneFile(path);
                        return;
                    }
                    var json = File.ReadAllBytes(path);
                    var doc = JsonSerializer.Deserialize<DecorationDocument>(json, DecorationJson.Options);
                    if (doc?.Version != 1 || doc.Scenes is null || doc.Scenes.Count > 32)
                    {
                        BackupCorruptSceneFile(path);
                        return;
                    }
                    includeDesktopIcons = doc.IncludeDesktopIcons;
                    foreach (var (screenId, scene) in doc.Scenes)
                        if (screenId is { Length: > 0 and <= 128 } && scene is not null)
                        {
                            var bounded = scene.Bounded(catalog.Ids);
                            // Transient shell handles can be recycled after restart. Keep each saved
                            // normalized position; only stable scene-decoration body IDs survive reload.
                            bounded = bounded with
                            {
                                Lights = bounded.Lights.Select(light => light with
                                {
                                    Anchors = light.Anchors.Select(anchor => anchor.BodyId is null or < 0 || anchor.PersistBodyId
                                        ? anchor : anchor with { BodyId = null, Edge = null, PersistBodyId = false }).ToList()
                                }).ToList()
                            };
                            scenes[screenId] = bounded;
                        }
                    return;
                }
                catch (Exception exception) when (exception is JsonException or NotSupportedException)
                {
                    BackupCorruptSceneFile(path);
                    return;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    if (attempt >= LoadRetryCount)
                    {
                        // Keep an inaccessible old scene from preventing Frostsill from starting,
                        // and protect it from being overwritten before a backup succeeds.
                        unreadableOriginal = true;
                        return;
                    }
                    Thread.Sleep(LoadRetryDelayMs);
                }
            }
        }
    }

    private static bool TryBackupUnreadableFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return true;
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;

            var backupPath = path + ".bak";
            if (File.Exists(backupPath))
            {
                var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                backupPath = $"{path}.unreadable-{stamp}.bak";
                for (var suffix = 1; File.Exists(backupPath) && suffix < 100; suffix++)
                    backupPath = $"{path}.unreadable-{stamp}-{suffix}.bak";
                if (File.Exists(backupPath)) return false;
            }
            var existingBackup = new FileInfo(backupPath);
            if (existingBackup.Exists && existingBackup.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            File.Copy(path, backupPath, overwrite: false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    private static void BackupCorruptSceneFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
            var backupPath = path + ".bak";
            var existingBackup = new FileInfo(backupPath);
            if (existingBackup.Exists && existingBackup.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
            File.Copy(path, backupPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Best-effort preservation; never block startup if backup copy fails.
        }
    }

    private void Persist()
    {
        var bytes = SerializeDocumentLocked();
        WriteDocumentBytes(bytes, ++stateVersion);
    }

    private byte[] SerializeDocumentLocked()
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new DecorationDocument(1, scenes, includeDesktopIcons), DecorationJson.Options);
        if (bytes.Length > DecorationJson.MaximumBytes)
            throw new InvalidDataException("The decoration scene file exceeded its size limit.");
        return bytes;
    }

    private void WriteDocumentBytes(byte[] bytes, long version)
    {
        lock (persistGate)
        {
            if (version <= lastPersistedVersion) return;
            Directory.CreateDirectory(dataDirectory);
            var directoryInfo = new DirectoryInfo(dataDirectory);
            if (directoryInfo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("The Frostsill scenes folder cannot be a link.");
            var path = Path.Combine(dataDirectory, "scenes.json");
            var existing = new FileInfo(path);
            if (existing.Exists && existing.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("The Frostsill scene file cannot be a link.");
            if (unreadableOriginal)
            {
                if (!TryBackupUnreadableFile(path))
                    throw new IOException("Could not back up the unreadable Frostsill scene file before saving.");
                unreadableOriginal = false;
            }
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                           8192, FileOptions.WriteThrough))
                {
                    stream.Write(bytes);
                    stream.Flush(true);
                }
                File.Move(temp, path, true);
                lastPersistedVersion = version;
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static long StableBodyId(Guid id, int band)
    {
        Span<byte> bytes = stackalloc byte[20];
        id.TryWriteBytes(bytes);
        BitConverter.TryWriteBytes(bytes[16..], band);
        var hash = SHA256.HashData(bytes);
        var value = BitConverter.ToInt64(hash, 0) & long.MaxValue;
        return value == 0 ? 1 : value;
    }

    internal static class PropPhysics
    {
        internal const float Drag = 7.5f;
        internal const float ImpulseGain = 4.8f; // 0.16f * 30f (original 30 fps tuning)
        internal const float MaxSpeed = 340f;
        internal const float StopSpeed = 0.5f;
        internal const float CursorMoveThreshold = 0.35f;
        internal const float MinDelta = 1f / 240f;
        internal const float MaxDelta = 1f / 20f;

        internal static float ClampDelta(float elapsed) =>
            Math.Clamp(float.IsFinite(elapsed) ? elapsed : 1f / 30f, MinDelta, MaxDelta);

        internal static bool ConsumeCursorDelta(Dictionary<string, Vector2> cursorsByScreen, string screenId,
            Vector2? pointer, out float horizontalDelta)
        {
            horizontalDelta = 0f;
            if (pointer is not { } cursor || !float.IsFinite(cursor.X) || !float.IsFinite(cursor.Y))
            {
                cursorsByScreen.Remove(screenId);
                return false;
            }
            if (!cursorsByScreen.TryGetValue(screenId, out var stored))
            {
                cursorsByScreen[screenId] = cursor;
                return false;
            }
            var delta = cursor - stored;
            if (delta.LengthSquared() < CursorMoveThreshold * CursorMoveThreshold)
                return false;
            cursorsByScreen[screenId] = cursor;
            horizontalDelta = delta.X;
            return MathF.Abs(horizontalDelta) > 0f;
        }

        internal static (float Movement, float NextVelocity) StepVelocity(float velocity, float horizontalDelta,
            float elapsed, float multiplier)
        {
            var dt = ClampDelta(elapsed);
            var decay = MathF.Exp(-Drag * dt);
            var decayedVelocity = velocity * decay;
            var impulse = MathF.Abs(horizontalDelta) > 0f
                ? horizontalDelta * ImpulseGain * multiplier * ((1f - decay) / (Drag * dt))
                : 0f;
            var nextVelocity = Math.Clamp(decayedVelocity + impulse, -MaxSpeed, MaxSpeed);
            var movement = impulse == 0f
                ? 0.5f * (velocity + decayedVelocity) * dt
                : 0.5f * (velocity + nextVelocity) * dt;
            if (impulse == 0f && MathF.Abs(nextVelocity) < StopSpeed) nextVelocity = 0f;
            return (movement, nextVelocity);
        }
    }

    private sealed class LightRuntime
    {
        private readonly Dictionary<Guid, RuntimeLine> lines = [];
        public IReadOnlyCollection<RuntimeLine> Lines => lines.Values;

        public void Configure(IReadOnlyList<HangingLight> strings, DesktopScreen screen)
        {
            var wanted = strings.Select(light => light.Id).ToHashSet();
            foreach (var id in lines.Keys.Where(id => !wanted.Contains(id)).ToArray()) lines.Remove(id);
            foreach (var light in strings)
            {
                if (!lines.TryGetValue(light.Id, out var line) || !line.HasSamePhysics(light))
                    lines[light.Id] = line = new RuntimeLine(light, screen);
                else
                    line.UpdateModel(light, screen);
                line.Screen = screen;
            }
        }

        public void Advance(IReadOnlyList<HangingLight> strings, DesktopScreen screen, IReadOnlyList<Body> bodies,
            Vector2 wind, Vector2? pointer, float elapsed, bool reducedMotion)
        {
            foreach (var light in strings)
            {
                if (!lines.TryGetValue(light.Id, out var line)) continue;
                line.Step(screen, bodies, wind, pointer, elapsed, reducedMotion);
            }
        }
    }

    internal readonly record struct BulbDescriptor(Vector2 Position, float Width, float Height, int ColorIndex, float Phase);

    internal sealed class RuntimeLine
    {
        private const float Gravity = 420f;
        private const float Damping = 0.92f;
        private const int ConstraintIterations = 6;
        internal const float FixedStep = 1f / 60f;
        internal const float MaxFrameDelta = 4f * FixedStep; // covers 15 fps Reduced Motion
        internal const int MaxSubsteps = 4;
        private const float StepEpsilon = 1e-5f;

        public HangingLight Model { get; private set; }
        public List<Vector2> Points { get; }
        public List<Vector2> Previous { get; }
        public List<Vector2> Bulbs { get; } = [];
        internal List<BulbDescriptor> BulbSpecs { get; } = [];
        public LightPalette Palette => Model.Palette;
        public DesktopScreen Screen { get; set; }
        internal bool ReducedMotion { get; private set; }
        internal float SimulationTime => simulationTime;
        private readonly List<int> Pins = [];
        private readonly List<bool> Held = [];
        private readonly List<bool> WasFollowing = [];
        private readonly List<float> LinkLengths = [];
        private float accumulator;
        private float simulationTime;

        public RuntimeLine(HangingLight model, DesktopScreen screen)
        {
            Model = model;
            Screen = screen;
            Points = BuildPoints(model, screen);
            Previous = Points.ToList();
            Pins.Add(0);
            Held.Add(true);
            WasFollowing.Add(false);
            var node = 0;
            for (var span = 0; span < model.Anchors.Count - 1; span++)
            {
                var start = ToVector(ResolveAnchor(model.Anchors[span], screen, []));
                var end = ToVector(ResolveAnchor(model.Anchors[span + 1], screen, []));
                var count = SpanNodeCount(start, end, model.Slack);
                node += count - 1;
                Pins.Add(node);
                Held.Add(true);
                WasFollowing.Add(false);
            }
            for (var index = 1; index < Points.Count; index++)
                LinkLengths.Add(Vector2.Distance(Points[index - 1], Points[index]));
            RebuildBulbs();
        }

        public bool HasSamePhysics(HangingLight other) => Model.Id == other.Id && Model.Slack == other.Slack &&
            Model.Anchors.SequenceEqual(other.Anchors);

        public void UpdateModel(HangingLight model, DesktopScreen screen)
        {
            Model = model;
            Screen = screen;
        }

        internal static Vector2 SafePushDirection(Vector2 current, Vector2 mouse)
        {
            var delta = current - mouse;
            var lengthSquared = delta.LengthSquared();
            return lengthSquared > 1e-6f && float.IsFinite(lengthSquared)
                ? delta / MathF.Sqrt(lengthSquared)
                : Vector2.UnitX;
        }

        public void Step(DesktopScreen screen, IReadOnlyList<Body> bodies, Vector2 wind, Vector2? cursor,
            float elapsed, bool reducedMotion)
        {
            Screen = screen;
            ReducedMotion = reducedMotion;
            if (Points.Count < 2 || !float.IsFinite(elapsed) || elapsed <= 0f) return;
            var anchors = Model.Anchors.Select(anchor => ToVector(ResolveAnchor(anchor, screen, bodies))).ToArray();
            for (var index = 0; index < Model.Anchors.Count && index < Pins.Count; index++)
            {
                if (!Held[index]) continue;
                var anchor = Model.Anchors[index];
                if (anchor.BodyId is not { } targetId) continue;
                if (bodies.Any(body => body.Id == targetId))
                {
                    WasFollowing[index] = true;
                    continue;
                }
                if (!WasFollowing[index]) continue;
                Held[index] = false;
                WasFollowing[index] = false;
            }
            for (var index = 0; index + 1 < Pins.Count && index + 1 < anchors.Length; index++)
            {
                var from = Pins[index];
                var to = Pins[index + 1];
                if (!Held[index] || !Held[index + 1]) continue;
                var reach = 0f;
                for (var link = from; link < to && link < LinkLengths.Count; link++) reach += LinkLengths[link];
                var distance = Vector2.Distance(anchors[index], anchors[index + 1]);
                if (distance <= reach * 1.22f + 9) continue;
                var movable = new[] { index, index + 1 }.Where(joint =>
                    Model.Anchors[joint].BodyId is not null && WasFollowing[joint] &&
                    Vector2.Distance(anchors[joint], Points[Pins[joint]]) > .25f).ToArray();
                if (movable.Length == 0) continue;
                var detach = movable.MaxBy(joint => Vector2.DistanceSquared(anchors[joint], Points[Pins[joint]]));
                Held[detach] = false;
                WasFollowing[detach] = false;
            }
            var pinMoved = false;
            for (var i = 0; i < Pins.Count && i < anchors.Length; i++)
            {
                var pin = Pins[i];
                if (Held[i] && pin < Points.Count)
                {
                    if (Points[pin] != anchors[i]) pinMoved = true;
                    Points[pin] = anchors[i];
                    Previous[pin] = anchors[i];
                }
            }
            accumulator += MathF.Min(elapsed, MaxFrameDelta);
            var steps = Math.Min(MaxSubsteps, (int)((accumulator + StepEpsilon) / FixedStep));
            if (steps == 0)
            {
                if (pinMoved) RebuildBulbs();
                return;
            }
            accumulator = Math.Clamp(accumulator - steps * FixedStep, 0f, FixedStep);
            var safeWind = float.IsFinite(wind.X) && float.IsFinite(wind.Y) ? wind : Vector2.Zero;
            Vector2? safeCursor = cursor is { } c && float.IsFinite(c.X) && float.IsFinite(c.Y) ? c : null;
            for (var step = 0; step < steps; step++)
            {
                simulationTime += FixedStep;
                StepOnce(safeWind, safeCursor, reducedMotion);
            }
            RebuildBulbs();
        }

        private void StepOnce(Vector2 wind, Vector2? cursor, bool reducedMotion)
        {
            for (var i = 0; i < Points.Count; i++)
            {
                if (IsPinned(i)) continue;
                var current = Points[i];
                var velocity = (current - Previous[i]) * Damping;
                Previous[i] = current;
                if (!reducedMotion)
                {
                    var gust = wind * (48f + 24f * MathF.Sin(simulationTime / 0.6f + i * 0.4f));
                    Points[i] = current + velocity + (new Vector2(0, Gravity) + gust) * (FixedStep * FixedStep);
                    if (cursor is { } mouse && Vector2.DistanceSquared(mouse, current) < 26f * 26f)
                        Points[i] += SafePushDirection(current, mouse) * (10f * FixedStep);
                }
                else Points[i] = current - velocity * 0.08f;
            }
            for (var pass = 0; pass < ConstraintIterations; pass++)
            {
                if (pass % 2 == 0)
                {
                    for (var i = 0; i < LinkLengths.Count && i + 1 < Points.Count; i++)
                        ConstrainLink(i);
                }
                else
                {
                    for (var i = Math.Min(LinkLengths.Count, Points.Count - 1) - 1; i >= 0; i--)
                        ConstrainLink(i);
                }
            }
        }

        private void ConstrainLink(int i)
        {
            var delta = Points[i + 1] - Points[i];
            var distance = MathF.Max(.001f, delta.Length());
            var pinnedA = IsPinned(i);
            var pinnedB = IsPinned(i + 1);
            if (pinnedA && pinnedB) return;
            var factor = pinnedA || pinnedB ? 1f : 0.5f;
            var correction = delta * ((distance - LinkLengths[i]) / distance * factor);
            if (!pinnedA) Points[i] += correction;
            if (!pinnedB) Points[i + 1] -= correction;
        }

        private bool IsPinned(int node)
        {
            for (var index = 0; index < Pins.Count; index++)
                if (Held[index] && Pins[index] == node) return true;
            return false;
        }

        private void RebuildBulbs()
        {
            Bulbs.Clear();
            BulbSpecs.Clear();
            if (Points.Count < 2) return;
            var length = 0f;
            for (var i = 1; i < Points.Count; i++) length += Vector2.Distance(Points[i - 1], Points[i]);
            var spacing = MathF.Max(26f, length / 56f);
            var state = SeedFromGuid(Model.Id);
            var colorCount = Model.Palette switch
            {
                LightPalette.WarmWhite or LightPalette.Peppermint => 3,
                LightPalette.Frost => 4,
                _ => 5
            };
            var distanceAlong = MathF.Min(length * 0.5f, 10f + spacing * 0.35f);
            var traveled = 0f;
            for (var i = 1; i < Points.Count && BulbSpecs.Count < 120; i++)
            {
                var segment = Vector2.Distance(Points[i - 1], Points[i]);
                while (distanceAlong <= traveled + segment && BulbSpecs.Count < 120)
                {
                    var fraction = (distanceAlong - traveled) / MathF.Max(.001f, segment);
                    var pos = Vector2.Lerp(Points[i - 1], Points[i], fraction);
                    var width = 3.6f + NextUnit(ref state) * 1.4f;
                    var height = width * (1.32f + NextUnit(ref state) * 0.28f);
                    var colorIndex = Math.Min(colorCount - 1, (int)(NextUnit(ref state) * colorCount));
                    var phase = NextUnit(ref state) * MathF.Tau;
                    Bulbs.Add(pos);
                    BulbSpecs.Add(new BulbDescriptor(pos, width, height, colorIndex, phase));
                    distanceAlong += spacing * (0.84f + NextUnit(ref state) * 0.34f);
                }
                traveled += segment;
            }
        }

        private static ulong SeedFromGuid(Guid id)
        {
            Span<byte> bytes = stackalloc byte[16];
            id.TryWriteBytes(bytes);
            var hash = 0xCBF2_9CE4_8422_2325UL;
            for (var i = 0; i < bytes.Length; i++)
                hash = (hash ^ bytes[i]) * 0x100_0000_01B3UL;
            return hash;
        }

        private static float NextUnit(ref ulong state)
        {
            state = state * 6_364_136_223_846_793_005UL + 1UL;
            return (float)(state >> 40) / (1 << 24);
        }

        private static int SpanNodeCount(Vector2 start, Vector2 end, double slack)
        {
            var rest = MathF.Max(14f, Vector2.Distance(start, end)) * (float)(1.0 + Math.Clamp(slack, .04, .65));
            return Math.Clamp((int)(rest / 24f) + 1, 6, 24);
        }

        private static List<Vector2> BuildPoints(HangingLight model, DesktopScreen screen)
        {
            var points = new List<Vector2>();
            var clampedSlack = Math.Clamp(model.Slack, .04, .65);
            for (var span = 0; span < model.Anchors.Count - 1; span++)
            {
                var start = ToVector(ResolveAnchor(model.Anchors[span], screen, []));
                var end = ToVector(ResolveAnchor(model.Anchors[span + 1], screen, []));
                var count = SpanNodeCount(start, end, clampedSlack);
                var spanPoints = BuildSpanPoints(start, end, clampedSlack, count);
                for (var index = span == 0 ? 0 : 1; index < spanPoints.Count; index++)
                    points.Add(spanPoints[index]);
            }
            return points;
        }

        private static List<Vector2> BuildSpanPoints(Vector2 start, Vector2 end, double slack, int nodeCount)
        {
            var delta = end - start;
            var distance = delta.Length();
            var target = MathF.Max(14f, distance) * (float)(1.0 + slack);
            var direction = delta.X < 0f ? -1f : 1f;
            var normal = distance > 1f
                ? new Vector2(-delta.Y / distance * direction, MathF.Abs(delta.X) / distance)
                : Vector2.UnitY;

            Vector2 SampleAt(float t, float sag)
            {
                var weight = 4f * t * (1f - t) * sag;
                return start + delta * t + normal * weight;
            }

            const int samples = 24;
            Span<float> lengths = stackalloc float[samples + 1];
            float Measure(float sag, Span<float> table)
            {
                table[0] = 0f;
                var prev = start;
                for (var i = 1; i <= samples; i++)
                {
                    var next = SampleAt((float)i / samples, sag);
                    table[i] = table[i - 1] + Vector2.Distance(prev, next);
                    prev = next;
                }
                return table[samples];
            }

            var low = 0f;
            var high = target * 0.5f;
            for (var i = 0; i < 10; i++)
            {
                var mid = (low + high) * 0.5f;
                if (Measure(mid, lengths) < target) low = mid;
                else high = mid;
            }
            var chosenSag = (low + high) * 0.5f;
            var totalLength = Measure(chosenSag, lengths);
            var result = new List<Vector2>(nodeCount) { start };
            var cursor = 1;
            for (var i = 1; i < nodeCount - 1; i++)
            {
                var goal = totalLength * i / (nodeCount - 1);
                while (cursor < samples && lengths[cursor] < goal) cursor++;
                var frac = (goal - lengths[cursor - 1]) / MathF.Max(.001f, lengths[cursor] - lengths[cursor - 1]);
                result.Add(SampleAt(((cursor - 1) + frac) / samples, chosenSag));
            }
            result.Add(end);
            return result;
        }
    }

    internal static Point ResolveAnchor(LightAnchor anchor, DesktopScreen screen, IReadOnlyList<Body> bodies)
    {
        if (anchor.BodyId is { } id && anchor.Edge is { } edge)
        {
            var body = bodies.FirstOrDefault(item => item.Id == id);
            if (body.IsValid)
                return edge switch
                {
                    AnchorEdge.Top => new Point(body.Left + body.Size.X * anchor.Fraction, body.Top),
                    AnchorEdge.Right => new Point(body.Right, body.Top + body.Size.Y * anchor.Fraction),
                    AnchorEdge.Bottom => new Point(body.Left + body.Size.X * anchor.Fraction, body.Bottom),
                    _ => new Point(body.Left, body.Top + body.Size.Y * anchor.Fraction)
                };
        }
        return new Point(anchor.X * DipWidth(screen), anchor.Y * DipHeight(screen));
    }

    private static Vector2 ToVector(Point point) => new((float)point.X, (float)point.Y);
}
