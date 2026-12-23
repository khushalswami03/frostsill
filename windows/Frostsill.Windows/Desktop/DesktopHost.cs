using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Toys;

namespace Frostsill.Windows.Desktop;

/// <summary>Display bounds and origin are physical pixels. Scale is physical pixels per WPF DIP.</summary>
public readonly record struct DesktopScreen(
    string Id, string Name, int Left, int Top, int Width, int Height, float Scale);

public readonly record struct DesktopOptions(
    bool Enabled,
    Snowfall Snowfall,
    Vector2 Wind,
    SnowTool Tool,
    WeatherEffect Effect = WeatherEffect.Snow,
    WeatherPreset Preset = WeatherPreset.Steady,
    bool BehindWindows = false,
    bool PilesInFront = true,
    bool FullscreenSnow = false,
    bool PointerShakeGlobe = true,
    bool SavePowerOnBattery = true,
    bool TaskbarSnow = true,
    WalrusCoatStyle WalrusCoat = WalrusCoatStyle.Slate,
    IReadOnlyCollection<string>? SnowlessApps = null,
    int FrameRateLimit = 120,
    bool OverApps = false,
    bool PlayOverApps = false,
    double WeatherOpacity = 0.55,
    IReadOnlyCollection<string>? DisabledDisplays = null);

/// <summary>Paint context valid only while the DesktopHost.Frame event is running.</summary>
public sealed class DesktopFrameContext(
    DesktopScreen screen,
    IReadOnlyList<Body> bodies,
    DrawingContext canvas,
    float deltaSeconds,
    Vector2? pointer,
    Vector2 wind,
    SnowTool tool,
    bool reducedMotion)
{
    public DesktopScreen Screen { get; } = screen;
    public IReadOnlyList<Body> Bodies { get; } = bodies;
    public DrawingContext Canvas { get; } = canvas;
    public float DeltaSeconds { get; } = deltaSeconds;
    public Vector2? Pointer { get; } = pointer;
    public Vector2 Wind { get; } = wind;
    public SnowTool Tool { get; } = tool;
    public bool ReducedMotion { get; } = reducedMotion;
}

/// <summary>
/// Runs a transparent, click-through desktop layer per display. Samples visible top-level HWND
/// geometry and the bottom taskbar using read-only Win32/DWM APIs. All body coordinates are
/// display-local DIPs. The overlay hides snow beneath window rectangles and reveals the settled
/// profile above their top edges.
/// </summary>
public sealed partial class DesktopHost : IDisposable
{
    private const int GeometryMilliseconds = 100;
    private const int WakePollMilliseconds = 250;
    private const int IdleDetachFrames = 6;
    private const int MaxDisplays = 6;
    private const int MaxPixels = 16_777_216;
    private const long MaxTotalPixels = 24_000_000;
    private const int MaxBodies = 512;
    private const int FullscreenEdgeTolerance = 4;
    private const double ActiveFrameIntervalSeconds = 1.0 / 120.0;
    private const double BatteryFrameIntervalSeconds = 1.0 / 60.0;
    private const double ReducedMotionFrameIntervalSeconds = 1.0 / 15.0;
    private const float WindowCornerDip = 8;
    private const int MaxSprayParticles = 72;
    private static readonly Brush SnowFill = CreateSnowFill();
    private static readonly Brush LooseSnowFill = CreateLooseSnowFill();
    private static readonly Pen SnowShadowPen = CreateSnowShadowPen();
    private static readonly Pen SnowFeatherPen = CreateSnowFeatherPen();
    private static readonly Pen SnowHighlight = CreateSnowHighlight();
    private static readonly Pen LooseShadowPen = CreateLooseShadowPen();
    private static readonly Pen LooseOutlinePen = CreateLooseOutlinePen();
    private static readonly Brush[] FlakeHaloBrushes = CreateFlakeHaloBrushes();
    private readonly Func<DesktopOptions> _getOptions;
    private readonly ToyEngine? _toys;
    private readonly SoundEngine? _sound;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _wakeTimer;
    private readonly Dictionary<string, DisplayRuntime> _displays = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _displayHardwareIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _fullscreenCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<Body>> _decorationBodies = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<IntPtr> _overlayHandles = new();
    private readonly List<WeatherAudioCue> _weatherCueScratch = new(16);
    private readonly List<ToyAudioCue> _toyCueScratch = new(16);
    private readonly List<RuntimeToy> _toyScratch = new(32);
    private readonly List<TrackedWindow> _windowScratch = new(64);
    private readonly List<TrackedTaskbar> _taskbarScratch = new(8);
    private readonly List<long> _staleSnowCacheKeys = new(16);
    private DesktopOptions _currentOptions;
    private DesktopOptions _lastWakeOptions;
    private bool _hasLastWakeOptions;
    private int _idleDetachCounter;
    private bool _detachedForIdleOrOccluded;
    private bool _wakeRequested;
    private bool _wasMouseDown;
    private Guid? _draggingToyId;
    private string? _draggingToyScreen;
    private Vector2 _dragStartCursor;
    private bool _dragMoved;
    private bool _glitterReducedMotion;
    private bool _currentPilesInFront = true;
    private double _glitterClock;
    private Point[] _upperScratch = Array.Empty<Point>();
    private Point[] _lowerScratch = Array.Empty<Point>();
    private readonly Dictionary<(int X, int Y), float> _contourSamples = new(512);
    private readonly HashSet<(int X, int Y)> _contourSquares = new(2048);
    private readonly List<ContourSegment> _contourSegments = new(1024);
    private readonly Dictionary<ContourEdge, Point> _contourPositions = new(1024);
    private readonly Dictionary<ContourEdge, List<int>> _contourAdjacency = new(1024);
    private readonly Stack<List<int>> _adjacencyListPool = new();
    private readonly List<Point> _contourLoopPoints = new(256);
    private bool[] _contourVisited = Array.Empty<bool>();
    private long _lastFrame;
    private long _lastGeometry;
    private long _nextFrameDeadline;
    private TimeSpan _lastRenderingTime = TimeSpan.MinValue;
    private bool _renderAttached;
    private bool _disposed;
    private bool _started;
    private bool _powerConstrained;
    private bool _currentReducedMotion;
    private uint _spraySeed = 0x9E3779B9;
    private static readonly bool FrameStatsEnabled = string.Equals(
        Environment.GetEnvironmentVariable("FROSTSILL_FRAME_STATS"), "1", StringComparison.Ordinal);
    private int _frameStatsCount;
    private long _frameStatsWindowStart;
    private static readonly Brush[] FlakeBrushes = CreateFlakeBrushes();

    /// <summary>Draw decoration content while the screen's DrawingContext is active.</summary>
    public event Action<DesktopFrameContext>? Frame;

    /// <summary>Raised when a non-fatal rendering exception is caught inside Render.</summary>
    internal event Action<string, Exception>? RenderError;

    /// <summary>Native GDI device names, for example \.\DISPLAY1.</summary>
    public IReadOnlyList<DesktopScreen> Screens => _displays.Values.Select(item => item.Screen).ToArray();

    /// <summary>The host starts itself on the calling WPF dispatcher.</summary>
    public DesktopHost(Func<DesktopOptions> getOptions, ToyEngine? toys = null, SoundEngine? sound = null)
    {
        _getOptions = getOptions ?? throw new ArgumentNullException(nameof(getOptions));
        _toys = toys;
        _sound = sound;
        _dispatcher = Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("DesktopHost requires a running WPF application.");
        _dispatcher.VerifyAccess();
        _wakeTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(WakePollMilliseconds)
        };
        _wakeTimer.Tick += OnWakeTick;
        if (_toys is not null) _toys.Changed += OnToysChanged;
        Start();
    }

    public void Start()
    {
        ThrowIfDisposed();
        _dispatcher.VerifyAccess();
        if (_started) return;
        _started = true;
        try { _currentOptions = _getOptions(); }
        catch (Exception error)
        {
            Debug.WriteLine($"Frostsill settings unavailable ({error.GetType().Name}).");
        }
        RebuildDisplays();
        _lastFrame = Stopwatch.GetTimestamp();
        _lastGeometry = _lastFrame;
        _nextFrameDeadline = 0;
        _powerConstrained = Win32.IsPowerConstrained();
        if (ShouldRenderNow(out _))
            AttachRendering();
        else
            _wakeTimer.Start();
    }

    /// <summary>Returns current window, taskbar, search and decoration bodies for a monitor.</summary>
    public IReadOnlyList<Body> GetBodies(DesktopScreen screen) =>
        _displays.TryGetValue(screen.Id, out var runtime) ? runtime.Bodies : Array.Empty<Body>();

    /// <summary>Returns the cached monitor device-interface path for a display, falling back to screen.Id.</summary>
    public string HardwareIdFor(DesktopScreen screen)
    {
        if (string.IsNullOrWhiteSpace(screen.Id)) return string.Empty;
        if (_displayHardwareIds is not null &&
            _displayHardwareIds.TryGetValue(screen.Id, out var cached) &&
            !string.IsNullOrWhiteSpace(cached))
            return cached;
        return screen.Id;
    }

    internal static bool IsDisplayDisabled(
        DesktopScreen screen,
        string hardwareId,
        IReadOnlyCollection<string>? disabledDisplays)
    {
        if (disabledDisplays is null || disabledDisplays.Count == 0) return false;
        foreach (var entry in disabledDisplays)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            var candidate = entry.Trim();
            if (!string.IsNullOrWhiteSpace(hardwareId) &&
                string.Equals(candidate, hardwareId, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrWhiteSpace(screen.Id) &&
                string.Equals(candidate, screen.Id, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private bool IsRuntimeDisabled(DisplayRuntime runtime, DesktopOptions options) =>
        IsDisplayDisabled(runtime.Screen, HardwareIdFor(runtime.Screen), options.DisabledDisplays);

    private bool IsScreenEligible(DesktopScreen screen) =>
        _displays.TryGetValue(screen.Id, out var runtime) && !IsRuntimeDisabled(runtime, _currentOptions);

    private bool TryGetAnyEligibleScreen(out DesktopScreen screen)
    {
        foreach (var runtime in _displays.Values)
        {
            if (IsRuntimeDisabled(runtime, _currentOptions)) continue;
            screen = runtime.Screen;
            return true;
        }
        screen = default;
        return false;
    }

    private bool TryResolveDragTarget(PixelPoint cursor, out DesktopScreen targetScreen, out Vector2 localPoint)
    {
        foreach (var runtime in _displays.Values)
        {
            if (IsRuntimeDisabled(runtime, _currentOptions)) continue;
            if (!_currentOptions.FullscreenSnow && IsFullscreen(runtime.Screen)) continue;
            if (LocalPointer(cursor, runtime.Screen) is { } pt)
            {
                targetScreen = runtime.Screen;
                localPoint = pt;
                return true;
            }
        }
        targetScreen = default;
        localPoint = default;
        return false;
    }

    internal static DesktopScreen? FindScreenAtPoint(IReadOnlyList<DesktopScreen> screens, int x, int y)
    {
        for (var i = 0; i < screens.Count; i++)
        {
            if (LocalPointer(x, y, screens[i]) is not null)
                return screens[i];
        }
        return null;
    }

    internal static bool ResolveCachedFullscreen(
        string screenId,
        IReadOnlyDictionary<string, bool> cache,
        Func<bool> queryWin32)
    {
        if (!string.IsNullOrWhiteSpace(screenId) && cache.TryGetValue(screenId, out var cached))
            return cached;
        return queryWin32();
    }

    internal static bool IsPowerConstrained(byte acLine, byte batteryFlag, byte systemStatusFlag)
    {
        if (acLine == 0 || systemStatusFlag == 1) return true;
        if (batteryFlag == 255 || (batteryFlag & 128) != 0) return false;
        return (batteryFlag & 0x04) != 0;
    }

    /// <summary>Publishes decoration colliders in display-local DIPs. Safe to call off-dispatcher.</summary>
    public void SetDecorationBodies(DesktopScreen screen, IReadOnlyList<Body> bodies)
    {
        ArgumentNullException.ThrowIfNull(bodies);
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(() => SetDecorationBodies(screen, bodies));
            return;
        }
        if (!_displays.ContainsKey(screen.Id)) return;
        _decorationBodies[screen.Id] = bodies;
        _displays[screen.Id].SetDecorationBodies(bodies);
        RequestWake();
    }

    public void Clear()
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(Clear);
            return;
        }
        foreach (var runtime in _displays.Values)
        {
            runtime.Simulation.Clear();
            runtime.Weather.Clear();
            runtime.ClearSpray();
            runtime.SnowGeometryCache.Clear();
            runtime.View.InvalidateVisual();
        }
        RequestWake();
    }

    public void TriggerSnowGlobe()
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(TriggerSnowGlobe);
            return;
        }
        foreach (var runtime in _displays.Values)
        {
            runtime.Weather.TriggerSnowGlobe(
                runtime.Screen.Width / Math.Max(0.5f, runtime.Screen.Scale),
                runtime.Screen.Height / Math.Max(0.5f, runtime.Screen.Scale));
            runtime.View.InvalidateVisual();
        }
        FlushWeatherAudioCues();
        RequestWake();
    }

    /// <summary>Snow above the taskbar gets as deep as the snow machine is tall, or less on a very low screen.</summary>
    internal static float GroundSnowLimit(DesktopScreen screen) =>
        MathF.Min(WeatherEngine.GroundMachineHeight, screen.Height / Math.Max(0.5f, screen.Scale) / 6f);

    private static void StartPlough(DisplayRuntime runtime, bool automatic)
    {
        var scale = Math.Max(0.5f, runtime.Screen.Scale);
        var ledgeY = (float)(runtime.Screen.Height / scale);
        var minX = 0f;
        var maxX = (float)(runtime.Screen.Width / scale);
        var taskbar = runtime.Bodies.FirstOrDefault(b => b.Kind == BodyKind.Taskbar);
        if (taskbar.IsValid)
        {
            ledgeY = taskbar.Top;
            minX = taskbar.Left;
            maxX = taskbar.Right;
        }
        var direction = automatic && runtime.PloughFromRight ? -1f : 1f;
        if (automatic) runtime.PloughFromRight = !runtime.PloughFromRight;
        var depth = runtime.Simulation.GroundDepth;
        // A thin layer can be pushed along. A deep bank has to be carried away.
        if (automatic || depth > 28f)
            runtime.Weather.StartGroundClearing(ledgeY, minX, maxX, runtime.Simulation.GroundDepthLimit, automatic ? 10f : 0f, direction);
        else runtime.Weather.StartPlough(ledgeY, minX, maxX, direction);
    }

    /// <summary>Windows with no visible gap above them have nowhere for snow to rest.</summary>
    internal static BodyKind WindowKind(bool isSearch, bool isMaximized, float localTop) =>
        isSearch ? BodyKind.Search : isMaximized || localTop <= 4f ? BodyKind.Cover : BodyKind.Window;

    public void TriggerPlough()
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(TriggerPlough);
            return;
        }
        foreach (var runtime in _displays.Values)
        {
            StartPlough(runtime, automatic: false);
            runtime.View.InvalidateVisual();
        }
        FlushWeatherAudioCues();
        RequestWake();
    }

    public IReadOnlyList<string> GetRunningAppProcessNames()
    {
        var windows = NativeTracker.VisibleWindows(_overlayHandles);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var window in windows)
        {
            if (!window.HasSurface || string.IsNullOrWhiteSpace(window.ProcessName)) continue;
            var name = window.ProcessName.Trim().ToLowerInvariant();
            if (name.Length == 0 || name is "searchhost" or "searchapp" or "startmenuexperiencehost" or "explorer" or "frostsill")
                continue;
            names.Add(name);
        }
        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public void Dispose()
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Invoke(Dispose);
            return;
        }
        if (_disposed) return;
        _disposed = true;
        _started = false;
        _wakeTimer.Stop();
        _wakeTimer.Tick -= OnWakeTick;
        if (_toys is not null) _toys.Changed -= OnToysChanged;
        DetachRendering(restartWakeTimer: false);
        Frame = null;
        foreach (var runtime in _displays.Values) runtime.Dispose();
        _displays.Clear();
        _displayHardwareIds.Clear();
        _fullscreenCache.Clear();
        _decorationBodies.Clear();
        _overlayHandles.Clear();
    }

    internal static bool IsDesktopShellClass(string? className) =>
        className is not null &&
        (string.Equals(className, "Progman", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(className, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(className, "SHELLDLL_DefView", StringComparison.OrdinalIgnoreCase));

    internal static bool IsProcessExcluded(string? processName, IReadOnlyCollection<string>? excluded)
    {
        if (string.IsNullOrWhiteSpace(processName) || excluded is null || excluded.Count == 0) return false;
        var normalized = processName.Trim();
        if (normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            normalized = normalized[..^4];
        foreach (var item in excluded)
        {
            if (string.IsNullOrWhiteSpace(item)) continue;
            var candidate = item.Trim();
            if (candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                candidate = candidate[..^4];
            if (string.Equals(normalized, candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static double TargetFrameIntervalSeconds(bool reducedMotion, bool powerConstrained) =>
        TargetFrameIntervalSeconds(reducedMotion, powerConstrained, savePowerOnBattery: true);

    internal static double TargetFrameIntervalSeconds(bool reducedMotion, bool powerConstrained, bool savePowerOnBattery) =>
        reducedMotion
            ? ReducedMotionFrameIntervalSeconds
            : powerConstrained && savePowerOnBattery
                ? BatteryFrameIntervalSeconds
                : ActiveFrameIntervalSeconds;

    internal static double FrameInterval(bool reducedMotion, bool onBattery, DesktopOptions options) =>
        FrameInterval(reducedMotion, onBattery, options, interactiveActive: false);

    internal static double FrameInterval(bool reducedMotion, bool onBattery, DesktopOptions options, bool interactiveActive)
    {
        var interval = Math.Max(TargetFrameIntervalSeconds(reducedMotion, onBattery, options.SavePowerOnBattery),
            1.0 / (options.FrameRateLimit is 30 or 60 ? options.FrameRateLimit : 120));
        if (!interactiveActive)
        {
            interval = options.Effect switch
            {
                WeatherEffect.Mist or WeatherEffect.Cloud => Math.Max(interval, 1.0 / 30.0),
                WeatherEffect.Fireflies => Math.Max(interval, 1.0 / 60.0),
                _ => interval
            };
        }
        return interval;
    }

    private bool IsInteractiveMotionActive()
    {
        if (_draggingToyId is not null) return true;
        foreach (var runtime in _displays.Values)
            if (runtime.IsHoldingToy || runtime.Weather.Plough.Active || runtime.Weather.Snowball.Active)
                return true;
        return false;
    }

    internal readonly record struct FramePaceDecision(bool ShouldRender, long NextDeadlineTimestamp);

    internal static FramePaceDecision EvaluateFramePace(
        long nowTimestamp,
        long nextDeadlineTimestamp,
        double targetIntervalSeconds,
        long stopwatchFrequency)
    {
        var intervalTicks = Math.Max(1L, (long)Math.Round(targetIntervalSeconds * stopwatchFrequency));
        if (nextDeadlineTimestamp == 0)
            return new FramePaceDecision(true, nowTimestamp + intervalTicks);
        if (nowTimestamp < nextDeadlineTimestamp)
            return new FramePaceDecision(false, nextDeadlineTimestamp);
        // Advance from the previous deadline so a 165 Hz VSync averages ~120 fps on AC
        // and ~60 fps on battery instead of aliasing down to 82.5 / 55 fps. Clamp catch-up
        // so wakeups never burst multiple simulation steps.
        var advanced = nextDeadlineTimestamp + intervalTicks;
        if (advanced <= nowTimestamp)
            advanced = nowTimestamp + intervalTicks;
        return new FramePaceDecision(true, advanced);
    }

    internal static bool ShouldTreatTaskbarAsTransientMask(bool autoHideEnabled) => autoHideEnabled;

    internal static int ResolvePrimaryMouseVirtualKey(bool buttonsSwapped) =>
        buttonsSwapped ? Win32.VkRbutton : Win32.VkLbutton;

    internal static bool CanRollSnowball(WeatherEffect effect, float looseMass, bool hasSettledNearPointer) =>
        effect == WeatherEffect.Snow && (looseMass > 0.01f || hasSettledNearPointer);

    internal static bool IsDisplayOccluded(bool overApps, bool visibleAreaEmpty) =>
        !overApps && visibleAreaEmpty;

    internal static bool IsDisplayIdleClear(
        WeatherEffect effect,
        float settledMass,
        float looseMass,
        int fallingFlakeCount,
        int weatherParticleCount,
        int lightningBoltCount,
        float flashIntensity,
        bool ploughActive,
        bool snowballActive,
        int sprayCount,
        bool hasToysOnScreen) =>
        effect == WeatherEffect.Clear &&
        settledMass <= 0.001f &&
        looseMass <= 0.001f &&
        fallingFlakeCount == 0 &&
        weatherParticleCount == 0 &&
        lightningBoltCount == 0 &&
        flashIntensity <= 0.02f &&
        !ploughActive &&
        !snowballActive &&
        sprayCount == 0 &&
        !hasToysOnScreen;

    internal static bool IsFullscreenRect(int left, int top, int right, int bottom, DesktopScreen screen) =>
        Math.Abs(left - screen.Left) <= FullscreenEdgeTolerance &&
        Math.Abs(top - screen.Top) <= FullscreenEdgeTolerance &&
        Math.Abs(right - (screen.Left + screen.Width)) <= FullscreenEdgeTolerance &&
        Math.Abs(bottom - (screen.Top + screen.Height)) <= FullscreenEdgeTolerance;

    internal static float GetScaleAtCenter(int left, int top, int width, int height) =>
        Win32.GetScaleAt(left + width / 2, top + height / 2);

    internal static bool MatchesScreenSpec(
        DesktopScreen target,
        string deviceName,
        int left,
        int top,
        int width,
        int height,
        float scale) =>
        string.Equals(deviceName, target.Id, StringComparison.OrdinalIgnoreCase) &&
        left == target.Left && top == target.Top &&
        width == target.Width && height == target.Height &&
        MathF.Abs(scale - target.Scale) <= 0.01f;

    private void OnToysChanged()
    {
        if (_disposed) return;
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(OnToysChanged);
            return;
        }
        RequestWake();
    }

    private void RequestWake()
    {
        _idleDetachCounter = 0;
        _detachedForIdleOrOccluded = false;
        _wakeRequested = true;
        if (!_disposed && _started && _currentOptions.Enabled && !_renderAttached)
        {
            foreach (var runtime in _displays.Values)
                if (runtime.Visible) runtime.View.InvalidateVisual();
            AttachRendering();
        }
    }

    private bool AllDisplaysIdleOrOccluded(DesktopOptions options)
    {
        if (_displays.Count == 0) return true;
        foreach (var runtime in _displays.Values)
        {
            if (IsRuntimeDisabled(runtime, options)) continue;
            if (!options.FullscreenSnow && IsFullscreen(runtime.Screen)) continue;
            if (IsDisplayOccluded(options.OverApps, runtime.VisibleAreaEmpty)) continue;
            var hasToys = _toys?.HasToysOnScreen(runtime.Screen.Id) == true;
            if (IsDisplayIdleClear(
                options.Effect,
                runtime.Simulation.TotalSettledMass,
                runtime.Simulation.TotalLooseMass,
                runtime.Simulation.Flakes.Count,
                runtime.Weather.Particles.Count,
                runtime.Weather.LightningBolts.Count,
                runtime.Weather.FlashIntensity,
                runtime.Weather.Plough.Active,
                runtime.Weather.Snowball.Active,
                runtime.SprayCount,
                hasToys))
                continue;
            return false;
        }
        return true;
    }

    private void AttachRendering()
    {
        if (_renderAttached || _disposed) return;
        _renderAttached = true;
        _lastRenderingTime = TimeSpan.MinValue;
        _nextFrameDeadline = 0;
        _lastFrame = Stopwatch.GetTimestamp();
        _wakeTimer.Stop();
        CompositionTarget.Rendering += OnRendering;
    }

    private void DetachRendering(bool restartWakeTimer)
    {
        if (_renderAttached)
        {
            _renderAttached = false;
            CompositionTarget.Rendering -= OnRendering;
        }
        foreach (var runtime in _displays.Values) runtime.StopPlay();
        if (_draggingToyId is { } active) _toys?.EndDrag(active);
        _draggingToyId = null;
        _draggingToyScreen = null;
        _wasMouseDown = false;
        // Pause, fullscreen, settings errors and disposal all stop the ambience.
        UpdateAmbientLoops(anyVisible: false);
        if (restartWakeTimer && !_disposed && _started && !_wakeTimer.IsEnabled)
            _wakeTimer.Start();
    }

    private bool ShouldRenderNow(out DesktopOptions options)
    {
        options = default;
        try { options = _getOptions(); }
        catch (Exception error)
        {
            Debug.WriteLine($"Frostsill settings unavailable ({error.GetType().Name}).");
            return false;
        }
        if (!options.Enabled) return false;
        _currentOptions = options;
        var anyEnabled = false;
        foreach (var runtime in _displays.Values)
        {
            if (!IsRuntimeDisabled(runtime, options))
            {
                anyEnabled = true;
                break;
            }
        }
        if (!anyEnabled) return false;
        if (options.FullscreenSnow) return true;
        foreach (var runtime in _displays.Values)
        {
            if (IsRuntimeDisabled(runtime, options)) continue;
            if (!IsFullscreen(runtime.Screen)) return true;
        }
        return false;
    }

    private void OnWakeTick(object? sender, EventArgs e)
    {
        if (_disposed || !_started) return;
        var now = Stopwatch.GetTimestamp();
        DesktopOptions options;
        try { options = _getOptions(); }
        catch (Exception error)
        {
            Debug.WriteLine($"Frostsill settings unavailable ({error.GetType().Name}).");
            return;
        }
        _currentOptions = options;
        if (!options.Enabled) return;
        var optionsChanged = !_hasLastWakeOptions || !options.Equals(_lastWakeOptions);
        UpdateGeometry();
        _powerConstrained = Win32.IsPowerConstrained();
        _lastGeometry = now;

        if (!SyncDisplayVisibility(options))
        {
            _detachedForIdleOrOccluded = false;
            _idleDetachCounter = 0;
            return;
        }

        if (_detachedForIdleOrOccluded && !_wakeRequested && !optionsChanged && AllDisplaysIdleOrOccluded(options))
            return;

        _detachedForIdleOrOccluded = false;
        _wakeRequested = false;
        _idleDetachCounter = 0;
        _lastWakeOptions = options;
        _hasLastWakeOptions = true;

        AttachRendering();
        var reduceMotion = !SystemParameters.ClientAreaAnimation;
        var dt = Math.Clamp((float)Stopwatch.GetElapsedTime(_lastFrame, now).TotalSeconds, 1e-4f, 0.05f);
        _lastFrame = now;
        _nextFrameDeadline = EvaluateFramePace(now, 0,
            FrameInterval(reduceMotion, _powerConstrained, options, IsInteractiveMotionActive()),
            Stopwatch.Frequency).NextDeadlineTimestamp;
        StepAndRenderVisible(dt, options, reduceMotion);
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (_disposed || !_started) return;
        if (e is RenderingEventArgs renderingArgs)
        {
            if (renderingArgs.RenderingTime == _lastRenderingTime) return;
            _lastRenderingTime = renderingArgs.RenderingTime;
        }

        DesktopOptions options;
        try { options = _getOptions(); }
        catch (Exception error)
        {
            Debug.WriteLine($"Frostsill settings unavailable ({error.GetType().Name}).");
            DetachRendering(restartWakeTimer: true);
            return;
        }
        if (!_hasLastWakeOptions || !options.Equals(_lastWakeOptions))
        {
            _idleDetachCounter = 0;
            _detachedForIdleOrOccluded = false;
            _lastWakeOptions = options;
            _hasLastWakeOptions = true;
        }
        _currentOptions = options;

        var now = Stopwatch.GetTimestamp();
        var geometryChanged = false;
        if (Stopwatch.GetElapsedTime(_lastGeometry, now).TotalMilliseconds >= GeometryMilliseconds)
        {
            geometryChanged = UpdateGeometry();
            _powerConstrained = Win32.IsPowerConstrained();
            _lastGeometry = now;
        }

        if (!options.Enabled)
        {
            foreach (var runtime in _displays.Values)
            {
                if (runtime.Visible) runtime.Window.Hide();
                runtime.Visible = false;
            }
            DetachRendering(restartWakeTimer: true);
            return;
        }

        var reduceMotion = !SystemParameters.ClientAreaAnimation;
        var pace = EvaluateFramePace(now, _nextFrameDeadline,
            FrameInterval(reduceMotion, _powerConstrained, options, IsInteractiveMotionActive()),
            Stopwatch.Frequency);
        if (!pace.ShouldRender)
        {
            if (geometryChanged)
                foreach (var runtime in _displays.Values)
                    if (runtime.Visible) runtime.View.InvalidateVisual();
            return;
        }
        _nextFrameDeadline = pace.NextDeadlineTimestamp;

        var dt = Math.Clamp((float)Stopwatch.GetElapsedTime(_lastFrame, now).TotalSeconds, 1e-4f, 0.05f);
        _lastFrame = now;
        if (!StepAndRenderVisible(dt, options, reduceMotion))
            DetachRendering(restartWakeTimer: true);
    }

    private bool SyncDisplayVisibility(DesktopOptions options)
    {
        var anyVisible = false;
        foreach (var runtime in _displays.Values)
        {
            if (IsRuntimeDisabled(runtime, options) || (!options.FullscreenSnow && IsFullscreen(runtime.Screen)))
            {
                runtime.StopPlay();
                if (runtime.Visible) runtime.Window.Hide();
                runtime.Visible = false;
                continue;
            }
            if (!runtime.Visible || runtime.BehindWindows != options.BehindWindows)
            {
                if (!runtime.Visible) runtime.Window.Show();
                runtime.Window.Anchor(runtime.Screen, options.BehindWindows);
                runtime.Visible = true;
                runtime.BehindWindows = options.BehindWindows;
            }
            anyVisible = true;
        }
        return anyVisible;
    }

    private bool StepAndRenderVisible(float dt, DesktopOptions options, bool reduceMotion)
    {
        var (cursorX, cursorY, mouseDown, altDown, ctrlDown) = HandOverride?.Invoke() ?? ReadHand();
        var cursor = new PixelPoint(cursorX, cursorY);
        var reach = options.OverApps && altDown && ctrlDown;
        var play = options.OverApps && options.PlayOverApps || reach;
        var pressedEdge = mouseDown && !_wasMouseDown;
        var releasedEdge = !mouseDown && _wasMouseDown;
        _wasMouseDown = mouseDown;

        var wind = ClampWind(options.Wind);
        var snowfall = options.Effect == WeatherEffect.Snow
            ? WeatherEngine.ToSnowfall(options.Preset)
            : options.Snowfall;
        var anyVisible = false;
        var anyPloughActive = false;
        var allIdleOrOccluded = true;
        var elapsed = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        var isSnow = options.Effect == WeatherEffect.Snow;

        var anyHoldingToy = false;
        foreach (var d in _displays.Values)
        {
            if (d.IsHoldingToy) { anyHoldingToy = true; break; }
        }

        if (_draggingToyId is { } activeDragId)
        {
            if (_toys is null ||
                _draggingToyScreen is null ||
                !_displays.TryGetValue(_draggingToyScreen, out var dragSource) ||
                IsRuntimeDisabled(dragSource, options))
            {
                if (TryResolveDragTarget(cursor, out var fallbackScreen, out var fallbackPt))
                {
                    _toys?.DragTo(activeDragId, fallbackScreen, fallbackPt, dt);
                }
                else if (TryGetAnyEligibleScreen(out var remainingScreen))
                {
                    var scale = Math.Max(0.5f, float.IsFinite(remainingScreen.Scale) ? remainingScreen.Scale : 1f);
                    var center = new Vector2(remainingScreen.Width / scale * 0.5f, remainingScreen.Height / scale * 0.5f);
                    _toys?.DragTo(activeDragId, remainingScreen, center, dt);
                }
                _toys?.EndDrag(activeDragId);
                _draggingToyId = null;
                _draggingToyScreen = null;
            }
            else if (mouseDown)
            {
                if (TryResolveDragTarget(cursor, out var targetScreen, out var targetPt))
                {
                    var crossed = !string.Equals(targetScreen.Id, _draggingToyScreen, StringComparison.OrdinalIgnoreCase);
                    if (crossed || Vector2.Distance(targetPt, _dragStartCursor) >= 3f) _dragMoved = true;
                    if (_dragMoved)
                    {
                        if (_toys.DragTo(activeDragId, targetScreen, targetPt, dt))
                        {
                            if (crossed)
                            {
                                _draggingToyScreen = targetScreen.Id;
                                _dragStartCursor = targetPt;
                            }
                        }
                        else
                        {
                            _toys.EndDrag(activeDragId);
                            _draggingToyId = null;
                            _draggingToyScreen = null;
                        }
                    }
                }
            }
            else if (releasedEdge || !mouseDown)
            {
                if (TryResolveDragTarget(cursor, out var endScreen, out var endPt))
                {
                    _toys.EndDrag(activeDragId, reduceMotion);
                    if (!_dragMoved) _toys.Click(endScreen, endPt);
                }
                else if (_displays.TryGetValue(_draggingToyScreen, out var prevRt) &&
                         LocalPointer(cursor, prevRt.Screen) is { } prevPt)
                {
                    _toys.EndDrag(activeDragId, reduceMotion);
                    if (!_dragMoved) _toys.Click(prevRt.Screen, prevPt);
                }
                else
                {
                    _toys.EndDrag(activeDragId, reduceMotion);
                }
                _draggingToyId = null;
                _draggingToyScreen = null;
            }
        }

        foreach (var runtime in _displays.Values)
        {
            if (IsRuntimeDisabled(runtime, options) || (!options.FullscreenSnow && IsFullscreen(runtime.Screen)))
            {
                runtime.StopPlay();
                if (runtime.Visible) runtime.Window.Hide();
                runtime.Visible = false;
                continue;
            }
            if (!runtime.Visible || runtime.BehindWindows != options.BehindWindows)
            {
                if (!runtime.Visible) runtime.Window.Show();
                runtime.Window.Anchor(runtime.Screen, options.BehindWindows);
                runtime.Visible = true;
                runtime.BehindWindows = options.BehindWindows;
            }

            var pointer = LocalPointer(cursor, runtime.Screen);
            var uncovered = pointer is { } pt && !runtime.IsPointMasked(pt);
            var isDraggingSnow = false;

            // Never keep the pointer once the button is up, even if its message went missing.
            if (!mouseDown) runtime.LetGoOfSnow();
            // The Snowball tool, or Ctrl+Alt with any tool, makes snow solid enough to grab, even over an app.
            // Without the keys only the snow itself catches clicks, so the app around it keeps working.
            var snowballTool = options.Tool == SnowTool.Snowball;
            var handful = isSnow && options.OverApps && (reach || snowballTool) && pointer is { } reachPt &&
                (runtime.IsGrabbingSnow || (reach
                    ? runtime.Simulation.HasSnowNear(reachPt, 24f)
                    : runtime.Simulation.HasSnowNear(reachPt, 6f, settledOnly: true))) ? pointer : null;
            var usePlay = _toys is not null && _draggingToyId is null &&
                (play && _toys.Count > 0 || handful is not null || runtime.IsHoldingToy || runtime.IsGrabbingSnow);
            if (!usePlay && !anyHoldingToy && _toys is not null && pointer is { } toyPt &&
                pressedEdge && uncovered && _draggingToyId is null)
            {
                if (_toys.BeginDrag(runtime.Screen, toyPt, out var toyId))
                {
                    _draggingToyId = toyId;
                    _draggingToyScreen = runtime.Screen.Id;
                    _dragStartCursor = toyPt;
                    _dragMoved = false;
                }
            }

            var previousLoose = runtime.Simulation.TotalLooseMass;
            var previousPointer = runtime.Pointer;
            var hasSettledNearPointer = isSnow && pointer is { } snowPt && runtime.Simulation.HasSnowNear(snowPt, 32f);
            if (mouseDown && _draggingToyId is null && !runtime.IsHoldingToy &&
                CanRollSnowball(options.Effect, previousLoose, hasSettledNearPointer || runtime.Weather.Snowball.Active))
            {
                // Once a ball is rolling it stays in hand, wherever the pointer goes.
                isDraggingSnow = runtime.Weather.Snowball.Active || runtime.IsGrabbingSnow ||
                    (uncovered && (options.Tool == SnowTool.Shovel || snowballTool || altDown) &&
                     pointer is { } rollPt && _toys?.HitTest(runtime.Screen, rollPt) is null);
            }

            runtime.Simulation.GroundDepthLimit = options.TaskbarSnow
                ? GroundSnowLimit(runtime.Screen) : 0f;
            // A hand that is about to pick up snow must not brush it away first.
            var brush = reach || snowballTool || runtime.Weather.Snowball.Active ? null : pointer;
            runtime.Simulation.Step(dt, snowfall, wind, brush, options.Tool,
                reducedMotion: reduceMotion || !isSnow, depositSnow: isSnow, flakesOverWindows: options.OverApps);

            if (isSnow && !reduceMotion && !runtime.Weather.Plough.Active && runtime.Simulation.GroundNeedsClearing)
                StartPlough(runtime, automatic: true);

            var dipW = runtime.Screen.Width / Math.Max(0.5f, runtime.Screen.Scale);
            var dipH = runtime.Screen.Height / Math.Max(0.5f, runtime.Screen.Scale);
            runtime.Weather.Step(dt, dipW, dipH, wind, runtime.Bodies, pointer, isDraggingSnow,
                options.Effect, options.Preset, reduceMotion, options.PointerShakeGlobe, runtime.Simulation, rainOverWindows: options.OverApps);

            if (runtime.Weather.ConsumeReleasedSnowball() is { } ball)
                _toys?.ReleaseSnowball(runtime.Screen, ball, reduceMotion);

            _toys?.UpdateScreen(runtime.Screen, runtime.Bodies, pointer, dt, reduceMotion, options.WalrusCoat, runtime.Simulation.DepthAt);
            BreakSnowballs(runtime, isSnow, dipH);

            if (usePlay) runtime.Play(this, pointer, handful);
            else runtime.StopPlay();
            if (runtime.Weather.Plough.Active) anyPloughActive = true;
            UpdateSpray(runtime, dt, pointer, previousPointer, options.Tool, wind,
                runtime.Simulation.TotalLooseMass - previousLoose + runtime.Simulation.DisturbedMass, reduceMotion);
            runtime.ElapsedSeconds = elapsed;
            runtime.SetFrame(dt, pointer, wind, options.Tool, reduceMotion);
            runtime.View.InvalidateVisual();
            anyVisible = true;

            var occluded = IsDisplayOccluded(options.OverApps, runtime.VisibleAreaEmpty);
            var hasToysOnScreen = _toys?.HasToysOnScreen(runtime.Screen.Id) == true;
            var idleClear = IsDisplayIdleClear(
                options.Effect,
                runtime.Simulation.TotalSettledMass,
                runtime.Simulation.TotalLooseMass,
                runtime.Simulation.Flakes.Count,
                runtime.Weather.Particles.Count,
                runtime.Weather.LightningBolts.Count,
                runtime.Weather.FlashIntensity,
                runtime.Weather.Plough.Active,
                runtime.Weather.Snowball.Active,
                runtime.SprayCount,
                hasToysOnScreen);
            if (!(occluded || idleClear))
                allIdleOrOccluded = false;
        }

        if (releasedEdge && _draggingToyId is { } orphanId)
        {
            _toys?.EndDrag(orphanId);
            _draggingToyId = null;
            _draggingToyScreen = null;
        }

        FlushWeatherAudioCues();
        FlushToyAudioCues();
        UpdateAmbientLoops(anyVisible, anyPloughActive);

        if (anyVisible && allIdleOrOccluded)
        {
            _idleDetachCounter++;
            if (_idleDetachCounter >= IdleDetachFrames)
            {
                _detachedForIdleOrOccluded = true;
                _wakeRequested = false;
                _lastWakeOptions = options;
                _hasLastWakeOptions = true;
                return false;
            }
        }
        else
        {
            _idleDetachCounter = 0;
            _detachedForIdleOrOccluded = false;
            _wakeRequested = false;
        }
        if (anyVisible && FrameStatsEnabled)
            RecordFrameStat(options);
        return anyVisible;
    }

    private readonly List<SnowBurst> _snowBursts = [];

    // A broken snowball turns to powder, and its snow goes back on the pile if it broke near the ground.
    private void BreakSnowballs(DisplayRuntime runtime, bool isSnow, float height)
    {
        if (_toys is null) return;
        _snowBursts.Clear();
        _toys.DrainSnowBursts(runtime.Screen, _snowBursts);
        foreach (var burst in _snowBursts)
        {
            runtime.Weather.BurstSnowball(burst.Position, burst.Radius, burst.Velocity);
            if (isSnow && burst.Position.Y > height - 140f)
                runtime.Simulation.AddGroundSnow(burst.Position.X, burst.Radius * 2.2f, MathF.PI * burst.Radius * burst.Radius * 0.6f);
        }
    }

    private void RecordFrameStat(DesktopOptions options)
    {
        var now = Stopwatch.GetTimestamp();
        if (_frameStatsWindowStart == 0)
        {
            _frameStatsWindowStart = now;
            _frameStatsCount = 0;
        }
        _frameStatsCount++;
        var elapsed = Stopwatch.GetElapsedTime(_frameStatsWindowStart, now).TotalSeconds;
        if (elapsed < 5.0) return;
        var fps = _frameStatsCount / Math.Max(0.001, elapsed);
        var activeDisplays = 0;
        foreach (var runtime in _displays.Values)
            if (runtime.Visible && !IsRuntimeDisabled(runtime, options))
                activeDisplays++;
        _frameStatsWindowStart = now;
        _frameStatsCount = 0;
        try
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData)) return;
            var logsDir = System.IO.Path.Combine(localAppData, "Frostsill", "logs");
            System.IO.Directory.CreateDirectory(logsDir);
            var logPath = System.IO.Path.Combine(logsDir, "frames.log");
            var line = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{0:O} fps={1:F2} effect={2} preset={3} overApps={4} playOverApps={5} displayCount={6}{7}",
                DateTimeOffset.Now,
                fps,
                options.Effect,
                options.Preset,
                options.OverApps,
                options.PlayOverApps,
                activeDisplays,
                Environment.NewLine);
            System.IO.File.AppendAllText(logPath, line, Encoding.UTF8);
        }
        catch
        {
            // Opt-in diagnostics must never interrupt rendering.
        }
    }

    private void FlushWeatherAudioCues()
    {
        if (_sound is null) return;
        _weatherCueScratch.Clear();
        foreach (var runtime in _displays.Values)
            runtime.Weather.DrainAudioCues(_weatherCueScratch);
        for (var i = 0; i < _weatherCueScratch.Count; i++)
        {
            switch (_weatherCueScratch[i])
            {
                case WeatherAudioCue.Crunch: _sound.Play(SoundEffect.Crunch); break;
                case WeatherAudioCue.Thud: _sound.Play(SoundEffect.Thud); break;
                case WeatherAudioCue.Brush: _sound.Play(SoundEffect.Brush); break;
                case WeatherAudioCue.Whoosh: _sound.Play(SoundEffect.Whoosh); break;
                case WeatherAudioCue.Sparkle: _sound.Play(SoundEffect.Sparkle); break;
                case WeatherAudioCue.Thunder: _sound.Play(SoundEffect.Thunder); break;
                case WeatherAudioCue.Plop: _sound.Play(SoundEffect.Plop); break;
                case WeatherAudioCue.Pop: _sound.Play(SoundEffect.Pop); break;
                case WeatherAudioCue.Swoosh: _sound.Play(SoundEffect.Swoosh); break;
            }
        }
    }

    private void FlushToyAudioCues()
    {
        if (_sound is null || _toys is null) return;
        _toyCueScratch.Clear();
        _toys.DrainAudioCues(_toyCueScratch);
        for (var i = 0; i < _toyCueScratch.Count; i++)
        {
            switch (_toyCueScratch[i])
            {
                case ToyAudioCue.Ding: _sound.Play(SoundEffect.Ding); break;
                case ToyAudioCue.Chime: _sound.Play(SoundEffect.Chime); break;
                case ToyAudioCue.Chirp: _sound.Play(SoundEffect.Chirp); break;
                case ToyAudioCue.Hoo: _sound.Play(SoundEffect.Hoo); break;
                case ToyAudioCue.Swoosh: _sound.Play(SoundEffect.Swoosh); break;
                case ToyAudioCue.Plop: _sound.Play(SoundEffect.Plop); break;
                case ToyAudioCue.Pop: _sound.Play(SoundEffect.Pop); break;
                case ToyAudioCue.Tink: _sound.Play(SoundEffect.Tink); break;
                case ToyAudioCue.Bells: _sound.Play(SoundEffect.Bells); break;
                case ToyAudioCue.Crunch: _sound.Play(SoundEffect.Crunch); break;
                case ToyAudioCue.Bark: _sound.Play(SoundEffect.Bark); break;
                case ToyAudioCue.Meow: _sound.Play(SoundEffect.Meow); break;
                case ToyAudioCue.Honk: _sound.Play(SoundEffect.Honk); break;
                case ToyAudioCue.Quack: _sound.Play(SoundEffect.Quack); break;
                case ToyAudioCue.Baa: _sound.Play(SoundEffect.Baa); break;
            }
        }
    }

    private void UpdateAmbientLoops(bool anyVisible, bool anyPloughActive = false)
    {
        if (_sound is null) return;
        var active = anyVisible && _currentOptions.Enabled;
        _sound.SetLoopActive(AmbientSoundLoop.Rain, active && WeatherEngine.IsRainActive(_currentOptions.Effect));
        _sound.SetLoopActive(AmbientSoundLoop.Motor, active && anyPloughActive);
        _sound.SetLoopActive(AmbientSoundLoop.Fire, active && (_toys?.HasLitStove == true));
    }

    private void RebuildDisplays(Forms.Screen[]? currentScreens = null)
    {
        var allScreens = currentScreens ?? Forms.Screen.AllScreens;
        var screens = EligibleScreens(allScreens).Select(CreateScreen).ToArray();
        var validIds = screens.Select(s => s.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var staleId in _displays.Keys.Where(id => !validIds.Contains(id)).ToArray())
        {
            _displays[staleId].RemovePlayHandle(_overlayHandles);
            _overlayHandles.Remove(_displays[staleId].Window.Handle);
            _displays[staleId].Dispose();
            _displays.Remove(staleId);
            _displayHardwareIds.Remove(staleId);
            _fullscreenCache.Remove(staleId);
            _decorationBodies.Remove(staleId);
        }
        foreach (var screen in screens)
        {
            _displayHardwareIds[screen.Id] = Win32.ResolveHardwareId(screen.Id);
            if (_displays.TryGetValue(screen.Id, out var current) && current.Screen == screen) continue;
            if (current is not null)
            {
                current.RemovePlayHandle(_overlayHandles);
                _overlayHandles.Remove(current.Window.Handle);
                current.Dispose();
                _displays.Remove(screen.Id);
            }
            var runtime = new DisplayRuntime(this, screen);
            _overlayHandles.Add(runtime.Window.Handle);
            if (_decorationBodies.TryGetValue(screen.Id, out var decorations))
                runtime.SetDecorationBodies(decorations);
            _displays.Add(screen.Id, runtime);
        }
        if (validIds.Count == 0 && _draggingToyId is { } orphanDragId)
        {
            _toys?.EndDrag(orphanDragId);
            _draggingToyId = null;
            _draggingToyScreen = null;
        }
        _toys?.PruneDisconnectedScreens(validIds);
        UpdateGeometryCore(allScreens);
    }

    private bool UpdateGeometry()
    {
        var allScreens = Forms.Screen.AllScreens;
        if (EligibleScreens(allScreens).Length != _displays.Count ||
            _displays.Values.Any(item => !item.Screen.MatchesCurrentScreen(allScreens)))
        {
            RebuildDisplays(allScreens);
            return true;
        }
        return UpdateGeometryCore(allScreens);
    }

    private bool UpdateGeometryCore(Forms.Screen[] nativeScreens)
    {
        NativeTracker.EnumerateShell(_overlayHandles, _windowScratch, _taskbarScratch);
        var windows = _windowScratch;
        var taskbars = _taskbarScratch;
        var globalFullscreen = Win32.IsExclusiveFullscreenOrPresentation();
        var taskbarAsTransientMask = !_currentOptions.TaskbarSnow ||
            ShouldTreatTaskbarAsTransientMask(Win32.IsTaskbarAutoHideEnabled());
        var changed = false;
        foreach (var runtime in _displays.Values)
        {
            var screen = runtime.Screen;
            if (IsRuntimeDisabled(runtime, _currentOptions))
            {
                _fullscreenCache.Remove(screen.Id);
                continue;
            }
            var nativeScreen = nativeScreens.FirstOrDefault(item =>
                string.Equals(item.DeviceName, screen.Id, StringComparison.OrdinalIgnoreCase));
            var workArea = nativeScreen is null
                ? new PixelRect(screen.Left, screen.Top, screen.Left + screen.Width, screen.Top + screen.Height)
                : ToPixelRect(nativeScreen.WorkingArea);
            var bodies = new List<Body>(Math.Min(MaxBodies, windows.Count + taskbars.Count));
            var masks = new List<Body>(windows.Count + taskbars.Count);
            var protectedMasks = new List<Body>();
            var reservedBodySlots = taskbarAsTransientMask ? 0 : Math.Min(MaxBodies, Math.Max(1, taskbars.Count));
            TrackedTaskbar? bottomTaskbar = null;
            var hasFullscreenWindow = globalFullscreen;
            foreach (var window in windows)
            {
                if (!hasFullscreenWindow && window.IsFullscreenCandidate &&
                    IsFullscreenRect(window.RawBounds.Left, window.RawBounds.Top, window.RawBounds.Right, window.RawBounds.Bottom, screen))
                    hasFullscreenWindow = true;
                if (!Intersects(window.Bounds, screen)) continue;
                var bounds = LocalBounds(window.Bounds, screen);
                var body = new Body(window.Id, bounds.Position, bounds.Size,
                    WindowKind(window.IsSearch, window.IsMaximized, bounds.Position.Y),
                    window.IsMaximized ? 0f : WindowCornerDip);
                masks.Add(body);
                var excluded = IsProcessExcluded(window.ProcessName, _currentOptions.SnowlessApps);
                if (excluded || window.KeepClear) protectedMasks.Add(body);
                if (window.HasSurface && !excluded && bodies.Count < MaxBodies - reservedBodySlots) bodies.Add(body);
            }
            if (runtime.IsFullscreen != hasFullscreenWindow)
            {
                runtime.IsFullscreen = hasFullscreenWindow;
                changed = true;
            }
            _fullscreenCache[screen.Id] = hasFullscreenWindow;
            foreach (var taskbar in taskbars)
            {
                if (!Intersects(taskbar.Bounds, screen)) continue;
                var bounds = LocalBounds(taskbar.Bounds, screen);
                var body = new Body(taskbar.Id, bounds.Position, bounds.Size, BodyKind.Taskbar, 0);
                masks.Add(body);
                protectedMasks.Add(body);
                // When taskbar auto-hide is enabled, treat it like a transient shell flyout so
                // snow rests stably on the screen bottom edge and props never jump on hover.
                if (!taskbarAsTransientMask && IsBottomTaskbar(taskbar.Bounds, screen) &&
                    (bottomTaskbar is null ||
                     taskbar.Bounds.Right - taskbar.Bounds.Left > bottomTaskbar.Value.Bounds.Right - bottomTaskbar.Value.Bounds.Left))
                    bottomTaskbar = taskbar;
            }

            if (!taskbarAsTransientMask)
            {
                PixelRect? supportBounds = bottomTaskbar?.Bounds;
                if (supportBounds is null && TryGetBottomTaskbarReservation(workArea, screen, out var reservedStrip))
                    supportBounds = reservedStrip;
                if (supportBounds is { } taskbarBounds)
                {
                    runtime.BottomTaskbarBodyId ??= bottomTaskbar?.Id ?? StableTaskbarBodyId(screen.Id);
                    var local = LocalBounds(taskbarBounds, screen);
                    var body = new Body(runtime.BottomTaskbarBodyId.Value, local.Position, local.Size, BodyKind.Taskbar, 0);
                    if (bodies.Count < MaxBodies) bodies.Add(body);
                    if (bottomTaskbar is null) { masks.Add(body); protectedMasks.Add(body); }
                }
            }
            changed |= runtime.SetShellBodies(bodies, masks, protectedMasks);
        }
        return changed;
    }

    private static PixelRect ToPixelRect(System.Drawing.Rectangle rectangle) =>
        new(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);

    private static bool TryGetBottomTaskbarReservation(PixelRect workArea, DesktopScreen screen,
        out PixelRect taskbarBounds)
    {
        taskbarBounds = default;
        var screenRight = screen.Left + screen.Width;
        var screenBottom = screen.Top + screen.Height;
        var tolerance = Math.Max(8, screen.Scale * 4);
        var bottom = screenBottom - workArea.Bottom;
        var minimumReservation = Math.Max(12, screen.Scale * 8);
        var maximumReservation = Math.Min(256, Math.Max(48, screen.Height * 0.12));
        if (Math.Abs(workArea.Left - screen.Left) > tolerance ||
            Math.Abs(workArea.Right - screenRight) > tolerance ||
            Math.Abs(workArea.Top - screen.Top) > tolerance ||
            bottom < minimumReservation || bottom > maximumReservation) return false;

        taskbarBounds = new PixelRect(screen.Left, workArea.Bottom, screenRight, screenBottom);
        return true;
    }

    private static long StableTaskbarBodyId(string screenId)
    {
        const ulong offset = 14_695_981_039_346_656_037UL;
        const ulong prime = 1_099_511_628_211UL;
        ulong hash = offset;
        foreach (var character in screenId.ToUpperInvariant())
            hash = (hash ^ character) * prime;
        return (long)(0x4000_0000_0000_0000UL | (hash & 0x3FFF_FFFF_FFFF_FFFFUL));
    }

    private void ReportRenderError(string stage, Exception error)
    {
        Debug.WriteLine($"Frostsill {stage} rendering failed ({error.GetType().Name}).");
        try { RenderError?.Invoke(stage, error); }
        catch { /* ignore subscriber errors inside render loop */ }
    }

    private void Render(DisplayRuntime runtime, DrawingContext canvas)
    {
        var screen = runtime.Screen;
        var overApps = _currentOptions.OverApps;
        var clipPushed = false;
        var opacityPushed = false;
        // This cached region is rebuilt on the geometry poll, rather than for each paint.
        // The topmost transparent window excludes real HWND interiors so snow stays behind them.
        try
        {
            canvas.PushClip(runtime.VisibleArea);
            clipPushed = true;
            try
            {
                Frame?.Invoke(new DesktopFrameContext(screen, runtime.Bodies, canvas,
                    runtime.DeltaSeconds, runtime.Pointer, runtime.Wind, runtime.Tool, runtime.ReducedMotion));
            }
            catch (Exception error)
            {
                ReportRenderError("Frame", error);
            }
            _currentReducedMotion = runtime.ReducedMotion;
            _glitterReducedMotion = runtime.ReducedMotion;
            _currentPilesInFront = _currentOptions.PilesInFront;
            _glitterClock = runtime.ElapsedSeconds;
            var dipW = screen.Width / Math.Max(0.5f, screen.Scale);
            var dipH = screen.Height / Math.Max(0.5f, screen.Scale);
            if (overApps)
            {
                canvas.Pop();
                clipPushed = false;
                canvas.PushClip(runtime.OverAppArea);
                clipPushed = true;
            }
            var weatherAreaEmpty = overApps ? runtime.OverAppAreaEmpty : runtime.VisibleAreaEmpty;
            if (!weatherAreaEmpty)
            {
                // Settled snow is always solid. See-through snow looks grey over a dark app.
                try { DrawSnow(canvas, runtime, runtime.Simulation, runtime.Bodies); }
                catch (Exception error) { ReportRenderError("DrawSnow", error); }
                try { DrawSpray(canvas, runtime); }
                catch (Exception error) { ReportRenderError("DrawSpray", error); }
                if (overApps)
                {
                    canvas.PushOpacity(Math.Clamp(_currentOptions.WeatherOpacity, 0.15, 1.0));
                    opacityPushed = true;
                }
                try
                {
                    DrawFlakes(canvas, runtime.Simulation);
                    WeatherRenderer.RenderWeather(canvas, runtime.Weather, dipW, dipH, runtime.ElapsedSeconds, runtime.ReducedMotion, solids: false);
                }
                catch (Exception error)
                {
                    ReportRenderError("RenderWeather", error);
                }
                finally
                {
                    if (opacityPushed)
                    {
                        canvas.Pop();
                        opacityPushed = false;
                    }
                }
                try { WeatherRenderer.RenderSolids(canvas, runtime.Weather, runtime.ElapsedSeconds, runtime.ReducedMotion); }
                catch (Exception error) { ReportRenderError("RenderSolids", error); }
                try { if (_toys is not null) ToyRenderer.Render(canvas, screen, _toys, _toyScratch); }
                catch (Exception error) { ReportRenderError("ToyRenderer", error); }
            }
        }
        finally
        {
            if (opacityPushed) canvas.Pop();
            if (clipPushed) canvas.Pop();
        }
    }

    internal static void RenderCompositeForPreview(
        DrawingContext dc,
        DesktopScreen screen,
        SnowSimulation simulation,
        WeatherEngine weather,
        DecorationService? decorations,
        ToyEngine? toys,
        double elapsedSeconds,
        bool reducedMotion)
    {
        var dipW = screen.Width / Math.Max(0.5f, screen.Scale);
        var dipH = screen.Height / Math.Max(0.5f, screen.Scale);
        var bodies = decorations?.GetBodies(screen) ?? Array.Empty<Body>();
        decorations?.Render(new DesktopFrameContext(screen, bodies, dc, 1f / 60f, null, Vector2.Zero, SnowTool.Glove, reducedMotion));
        DrawSnowPreview(dc, simulation, bodies, elapsedSeconds, reducedMotion);
        WeatherRenderer.RenderWeather(dc, weather, dipW, dipH, elapsedSeconds, reducedMotion);
        if (toys is not null)
        {
            var scratch = new List<RuntimeToy>(16);
            ToyRenderer.Render(dc, screen, toys, scratch);
        }
    }

    internal static bool HasVisibleSnow(float[] heights)
    {
        foreach (var h in heights)
            if (h > 0.025f && float.IsFinite(h)) return true;
        return false;
    }

    private static void DrawSnowPreview(DrawingContext canvas, SnowSimulation simulation, IReadOnlyList<Body> bodies,
        double elapsedSeconds, bool reducedMotion)
    {
        const float VisibleHeightCutoff = 0.025f;
        foreach (var profile in simulation.Profiles)
        {
            var count = profile.Heights.Length;
            if (count < 2 || profile.Spacing <= 0 || !HasVisibleSnow(profile.Heights)) continue;
            Body? support = null;
            foreach (var body in bodies)
            {
                if (body.Id != profile.Id) continue;
                support = body;
                break;
            }
            var upper = new Point[count];
            var lower = new Point[count];
            for (var index = 0; index < count; index++)
            {
                var x = profile.X + index * profile.Spacing;
                var baseY = support is { } body ? body.SurfaceY(x) : profile.Y;
                upper[index] = new Point(x, baseY - SafeHeight(profile.Heights[index]));
                lower[index] = new Point(x, baseY + 0.45);
            }
            var geometry = new StreamGeometry();
            var shadowGeometry = new StreamGeometry();
            var hasSnow = false;
            using (var path = geometry.Open())
            using (var shadowPath = shadowGeometry.Open())
            {
                var start = 0;
                while (start < count - 1)
                {
                    while (start < count - 1 &&
                        Math.Max(SafeHeight(profile.Heights[start]), SafeHeight(profile.Heights[start + 1])) <= VisibleHeightCutoff)
                        start++;
                    if (start >= count - 1) break;
                    var end = start + 1;
                    while (end < count - 1 &&
                        Math.Max(SafeHeight(profile.Heights[end]), SafeHeight(profile.Heights[end + 1])) > VisibleHeightCutoff)
                        end++;
                    path.BeginFigure(upper[start], true, true);
                    AppendMidpointSmoothCurve(path, upper, start, end);
                    path.LineTo(lower[end], true, false);
                    AppendMidpointSmoothCurve(path, lower, end, start);
                    shadowPath.BeginFigure(new Point(lower[start].X, lower[start].Y + 0.45), false, false);
                    AppendOffsetMidpointSmoothCurve(shadowPath, lower, start, end, 0.45);
                    hasSnow = true;
                    start = end;
                }
            }
            if (!hasSnow) continue;
            shadowGeometry.Freeze();
            geometry.Freeze();
            canvas.DrawGeometry(null, SnowShadowPen, shadowGeometry);
            canvas.DrawGeometry(SnowFill, null, geometry);
            WeatherRenderer.DrawDriftGlitter(canvas, profile, support, elapsedSeconds, reducedMotion);
            var rimGeo = new StreamGeometry();
            var hasRim = false;
            using (var rimPath = rimGeo.Open())
            {
                var start = 0;
                while (start < count - 1)
                {
                    while (start < count - 1 &&
                        Math.Max(SafeHeight(profile.Heights[start]), SafeHeight(profile.Heights[start + 1])) < 0.35f)
                        start++;
                    if (start >= count - 1) break;
                    var end = start + 1;
                    while (end < count - 1 &&
                        Math.Max(SafeHeight(profile.Heights[end]), SafeHeight(profile.Heights[end + 1])) >= 0.35f)
                        end++;
                    rimPath.BeginFigure(upper[start], false, false);
                    AppendMidpointSmoothCurve(rimPath, upper, start, end);
                    hasRim = true;
                    start = end;
                }
            }
            if (hasRim)
            {
                rimGeo.Freeze();
                canvas.DrawGeometry(null, SnowFeatherPen, rimGeo);
                canvas.DrawGeometry(null, SnowHighlight, rimGeo);
            }
        }
        var cells = simulation.LooseCells;
        for (var i = 0; i < cells.Count; i++)
        {
            var cell = cells[i];
            if (!float.IsFinite(cell.Fill) || cell.Fill <= 0.15f) continue;
            canvas.DrawEllipse(LooseSnowFill, LooseOutlinePen, new Point(cell.Center.X, cell.Center.Y),
                Math.Max(2, cell.Size.X * 0.65), Math.Max(2, cell.Size.Y * 0.65));
        }
        var flakes = simulation.Flakes;
        for (var i = 0; i < flakes.Count; i++)
        {
            var flake = flakes[i];
            if (!float.IsFinite(flake.Position.X) || !float.IsFinite(flake.Position.Y) ||
                !float.IsFinite(flake.Radius) || !float.IsFinite(flake.Opacity)) continue;
            var center = new Point(flake.Position.X, flake.Position.Y);
            var tier = Math.Clamp((int)Math.Round(flake.Opacity * (FlakeBrushes.Length - 1)), 0, FlakeBrushes.Length - 1);
            if (flake.Radius >= 2.2f)
            {
                var haloTier = Math.Clamp((int)Math.Round(flake.Opacity * (FlakeHaloBrushes.Length - 1)), 0, FlakeHaloBrushes.Length - 1);
                var haloRadius = flake.Radius * 2.1 + 1.5;
                canvas.DrawEllipse(FlakeHaloBrushes[haloTier], null, center, haloRadius, haloRadius);
            }
            var drawRadius = flake.Radius + 1.1;
            canvas.DrawEllipse(FlakeBrushes[tier], null, center, drawRadius, drawRadius);
        }
    }

    private void DrawSnow(DrawingContext canvas, DisplayRuntime runtime, SnowSimulation simulation, IReadOnlyList<Body> bodies)
    {
        const float VisibleHeightCutoff = 0.025f;
        const float MinimumHighlightHeight = 0.35f;
        var profiles = simulation.Profiles;
        var cache = runtime.SnowGeometryCache;
        var stamp = ++runtime.SnowRenderStamp;
        for (var p = 0; p < profiles.Count; p++)
        {
            var profile = profiles[p];
            var count = profile.Heights.Length;
            if (count < 2 || profile.Spacing <= 0 || !HasVisibleSnow(profile.Heights)) continue;
            Body? support = null;
            for (var b = 0; b < bodies.Count; b++)
            {
                if (bodies[b].Id != profile.Id) continue;
                support = bodies[b];
                break;
            }
            if (!_currentPilesInFront && support is { Kind: BodyKind.Window or BodyKind.Search })
                continue;

            if (!cache.TryGetValue(profile.Id, out var entry))
            {
                entry = new SnowGeometryCacheEntry();
                cache[profile.Id] = entry;
            }
            entry.LastSeenStamp = stamp;

            var hasSupport = support.HasValue;
            var supportValue = support.GetValueOrDefault();
            var matches = entry.HeightCount == count &&
                          entry.ProfileX == profile.X &&
                          entry.ProfileY == profile.Y &&
                          entry.ProfileSpacing == profile.Spacing &&
                          entry.HasSupport == hasSupport &&
                          (!hasSupport || entry.Support == supportValue) &&
                          entry.HeightsSnapshot.AsSpan(0, count).SequenceEqual(profile.Heights.AsSpan(0, count));

            if (!matches)
            {
                if (entry.HeightsSnapshot.Length < count) entry.HeightsSnapshot = new float[count];
                Array.Copy(profile.Heights, entry.HeightsSnapshot, count);
                entry.HeightCount = count;
                entry.ProfileX = profile.X;
                entry.ProfileY = profile.Y;
                entry.ProfileSpacing = profile.Spacing;
                entry.HasSupport = hasSupport;
                entry.Support = supportValue;

                if (_upperScratch.Length < count) _upperScratch = new Point[count];
                if (_lowerScratch.Length < count) _lowerScratch = new Point[count];
                var upper = _upperScratch;
                var lower = _lowerScratch;
                for (var index = 0; index < count; index++)
                {
                    var x = profile.X + index * profile.Spacing;
                    var baseY = hasSupport ? supportValue.SurfaceY(x) : profile.Y;
                    var height = SafeHeight(profile.Heights[index]);
                    upper[index] = new Point(x, baseY - height);
                    lower[index] = new Point(x, baseY + 0.45);
                }

                var geometry = new StreamGeometry();
                var shadowGeometry = new StreamGeometry();
                var rimGeo = new StreamGeometry();
                var hasSnow = false;
                var hasRim = false;
                using (var path = geometry.Open())
                using (var shadowPath = shadowGeometry.Open())
                {
                    var start = 0;
                    while (start < count - 1)
                    {
                        while (start < count - 1 &&
                            Math.Max(SafeHeight(profile.Heights[start]), SafeHeight(profile.Heights[start + 1])) <= VisibleHeightCutoff)
                            start++;
                        if (start >= count - 1) break;

                        var end = start + 1;
                        while (end < count - 1 &&
                            Math.Max(SafeHeight(profile.Heights[end]), SafeHeight(profile.Heights[end + 1])) > VisibleHeightCutoff)
                            end++;

                        path.BeginFigure(upper[start], true, true);
                        AppendMidpointSmoothCurve(path, upper, start, end);
                        path.LineTo(lower[end], true, false);
                        AppendMidpointSmoothCurve(path, lower, end, start);

                        shadowPath.BeginFigure(new Point(lower[start].X, lower[start].Y + 0.45), false, false);
                        AppendOffsetMidpointSmoothCurve(shadowPath, lower, start, end, 0.45);
                        hasSnow = true;
                        start = end;
                    }
                }
                if (hasSnow)
                {
                    using (var rimPath = rimGeo.Open())
                    {
                        var start = 0;
                        while (start < count - 1)
                        {
                            while (start < count - 1 &&
                                Math.Max(SafeHeight(profile.Heights[start]), SafeHeight(profile.Heights[start + 1])) < MinimumHighlightHeight)
                                start++;
                            if (start >= count - 1) break;

                            var end = start + 1;
                            while (end < count - 1 &&
                                Math.Max(SafeHeight(profile.Heights[end]), SafeHeight(profile.Heights[end + 1])) >= MinimumHighlightHeight)
                                end++;
                            rimPath.BeginFigure(upper[start], false, false);
                            AppendMidpointSmoothCurve(rimPath, upper, start, end);
                            hasRim = true;
                            start = end;
                        }
                    }
                    shadowGeometry.Freeze();
                    geometry.Freeze();
                    entry.BodyGeometry = geometry;
                    entry.ShadowGeometry = shadowGeometry;
                    if (hasRim)
                    {
                        rimGeo.Freeze();
                        entry.RimGeometry = rimGeo;
                    }
                    else
                    {
                        entry.RimGeometry = null;
                    }
                }
                else
                {
                    entry.BodyGeometry = null;
                    entry.ShadowGeometry = null;
                    entry.RimGeometry = null;
                }
                entry.HasSnow = hasSnow;
                entry.HasRim = hasRim;
            }

            if (!entry.HasSnow) continue;
            canvas.DrawGeometry(null, SnowShadowPen, entry.ShadowGeometry);
            canvas.DrawGeometry(SnowFill, null, entry.BodyGeometry);
            WeatherRenderer.DrawDriftGlitter(canvas, profile, support, _glitterClock, _glitterReducedMotion);
            if (entry.HasRim)
            {
                canvas.DrawGeometry(null, SnowFeatherPen, entry.RimGeometry);
                canvas.DrawGeometry(null, SnowHighlight, entry.RimGeometry);
            }
        }

        if (cache.Count > profiles.Count * 2 + 16)
        {
            _staleSnowCacheKeys.Clear();
            foreach (var pair in cache)
                if (pair.Value.LastSeenStamp != stamp) _staleSnowCacheKeys.Add(pair.Key);
            for (var i = 0; i < _staleSnowCacheKeys.Count; i++)
                cache.Remove(_staleSnowCacheKeys[i]);
            _staleSnowCacheKeys.Clear();
        }

        DrawLooseCells(canvas, simulation.LooseCells, simulation.LooseCellPitch);
    }

    private void DrawFlakes(DrawingContext canvas, SnowSimulation simulation)
    {
        var flakes = simulation.Flakes;
        var twinkleClock = _currentReducedMotion ? 0.0 : Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        for (var i = 0; i < flakes.Count; i++)
        {
            var flake = flakes[i];
            if (!float.IsFinite(flake.Position.X) || !float.IsFinite(flake.Position.Y) ||
                !float.IsFinite(flake.Radius) || !float.IsFinite(flake.Opacity)) continue;
            var center = new Point(flake.Position.X, flake.Position.Y);
            var shimmer = !_currentReducedMotion && flake.Radius >= 2.4f
                ? 0.06 * Math.Sin(twinkleClock * 2.1 + i * 1.73)
                : 0.0;
            var opacity = Math.Clamp(flake.Opacity + shimmer, 0.08, 0.96);
            var tier = Math.Clamp((int)Math.Round(opacity * (FlakeBrushes.Length - 1)), 0, FlakeBrushes.Length - 1);
            if (flake.Radius >= 2.2f)
            {
                var haloTier = Math.Clamp((int)Math.Round(opacity * (FlakeHaloBrushes.Length - 1)), 0, FlakeHaloBrushes.Length - 1);
                var haloRadius = flake.Radius * 2.1 + 1.5;
                canvas.DrawEllipse(FlakeHaloBrushes[haloTier], null, center, haloRadius, haloRadius);
            }
            var drawRadius = flake.Radius + 1.1;
            canvas.DrawEllipse(FlakeBrushes[tier], null, center, drawRadius, drawRadius);
        }
    }

    private static void DrawSpray(DrawingContext canvas, DisplayRuntime runtime)
    {
        if (runtime.SprayCount == 0) return;
        for (var i = 0; i < runtime.SprayCount; i++)
        {
            var puff = runtime.Spray[i];
            var alpha = Math.Clamp(puff.Opacity * (puff.Life / puff.MaxLife), 0f, 0.9f);
            if (alpha <= 0.02f) continue;
            var tier = Math.Clamp((int)Math.Round(alpha * (FlakeBrushes.Length - 1)), 0, FlakeBrushes.Length - 1);
            var radius = puff.Radius + 0.8;
            canvas.DrawEllipse(FlakeBrushes[tier], null, new Point(puff.Position.X, puff.Position.Y), radius, radius);
        }
    }

    private void UpdateSpray(DisplayRuntime runtime, float dt, Vector2? pointer, Vector2? previousPointer,
        SnowTool tool, Vector2 wind, float addedLooseMass, bool reducedMotion)
    {
        if (reducedMotion)
        {
            runtime.ClearSpray();
            return;
        }
        var drag = MathF.Exp(-3.5f * dt);
        for (var i = runtime.SprayCount - 1; i >= 0; i--)
        {
            var puff = runtime.Spray[i];
            puff.Life -= dt;
            if (puff.Life <= 0)
            {
                runtime.Spray[i] = runtime.Spray[--runtime.SprayCount];
                continue;
            }
            puff.Velocity = new Vector2((puff.Velocity.X + wind.X * 60f * dt) * drag,
                (puff.Velocity.Y + (180f + wind.Y * 40f) * dt) * drag);
            puff.Position += puff.Velocity * dt;
            runtime.Spray[i] = puff;
        }
        if (pointer is not { } current || addedLooseMass <= 0.5f) return;
        var delta = previousPointer is { } prev ? current - prev : Vector2.Zero;
        var motion = delta.LengthSquared() > 0.25f ? Vector2.Normalize(delta) : new Vector2(0, -1);
        var spawnCount = Math.Clamp((int)MathF.Ceiling(addedLooseMass / (tool == SnowTool.Shovel ? 14f : 18f)), 1, tool == SnowTool.Shovel ? 6 : 4);
        for (var i = 0; i < spawnCount && runtime.SprayCount < MaxSprayParticles; i++)
        {
            var spreadX = (NextSprayRandom() * 2f - 1f) * 62f;
            var spreadY = -45f - NextSprayRandom() * 75f;
            var speedScale = tool == SnowTool.Shovel ? 125f : 85f;
            var life = 0.28f + NextSprayRandom() * 0.34f;
            var offset = new Vector2((NextSprayRandom() * 2f - 1f) * 14f, (NextSprayRandom() * 2f - 1f) * 8f);
            runtime.Spray[runtime.SprayCount++] = new SprayParticle
            {
                Position = current + offset,
                Velocity = motion * speedScale + new Vector2(spreadX, spreadY),
                Life = life,
                MaxLife = life,
                Radius = 1.1f + NextSprayRandom() * 2.1f,
                Opacity = 0.45f + NextSprayRandom() * 0.35f
            };
        }
    }

    private float NextSprayRandom()
    {
        var value = _spraySeed;
        value ^= value << 13;
        value ^= value >> 17;
        value ^= value << 5;
        _spraySeed = value == 0 ? 0x9E3779B9 : value;
        return _spraySeed / (float)uint.MaxValue;
    }

    private static float SafeHeight(float height) =>
        float.IsFinite(height) ? Math.Max(0, height) : 0;

    private static void AppendMidpointSmoothCurve(StreamGeometryContext path, Point[] points, int first, int last)
    {
        if (first == last) return;
        var step = first < last ? 1 : -1;
        var count = Math.Abs(last - first) + 1;
        if (count == 2)
        {
            path.LineTo(points[last], true, true);
            return;
        }
        var current = first + step;
        var firstMid = new Point((points[first].X + points[current].X) * 0.5, (points[first].Y + points[current].Y) * 0.5);
        path.LineTo(firstMid, true, true);
        while (current != last)
        {
            var next = current + step;
            var mid = new Point((points[current].X + points[next].X) * 0.5, (points[current].Y + points[next].Y) * 0.5);
            path.QuadraticBezierTo(points[current], mid, true, true);
            current = next;
        }
        path.LineTo(points[last], true, true);
    }

    private static void AppendOffsetMidpointSmoothCurve(StreamGeometryContext path, Point[] points, int first, int last, double offsetY)
    {
        if (first == last) return;
        var step = first < last ? 1 : -1;
        var count = Math.Abs(last - first) + 1;
        if (count == 2)
        {
            path.LineTo(new Point(points[last].X, points[last].Y + offsetY), true, true);
            return;
        }
        var current = first + step;
        var firstMid = new Point((points[first].X + points[current].X) * 0.5, (points[first].Y + points[current].Y) * 0.5 + offsetY);
        path.LineTo(firstMid, true, true);
        while (current != last)
        {
            var next = current + step;
            var mid = new Point((points[current].X + points[next].X) * 0.5, (points[current].Y + points[next].Y) * 0.5 + offsetY);
            path.QuadraticBezierTo(new Point(points[current].X, points[current].Y + offsetY), mid, true, true);
            current = next;
        }
        path.LineTo(new Point(points[last].X, points[last].Y + offsetY), true, true);
    }

    private void DrawLooseCells(DrawingContext canvas, IReadOnlyList<SnowCell> cells, float pitch)
    {
        if (cells.Count == 0 || !float.IsFinite(pitch) || pitch <= 0) return;
        const float contourLevel = 0.15f;
        // Cell extents may be clipped at the right and bottom monitor edges. Use the
        // nominal coarse grid pitch for contour topology, not the first cell's extent.
        var samples = _contourSamples;
        var squares = _contourSquares;
        samples.Clear();
        squares.Clear();
        foreach (var cell in cells)
        {
            if (!float.IsFinite(cell.Center.X) || !float.IsFinite(cell.Center.Y) ||
                !float.IsFinite(cell.Fill) || !float.IsFinite(cell.Size.X) || !float.IsFinite(cell.Size.Y) ||
                cell.Size.X <= 0 || cell.Size.Y <= 0) continue;
            var x = (int)MathF.Round((cell.Center.X - cell.Size.X * 0.5f) / pitch);
            var y = (int)MathF.Round((cell.Center.Y - cell.Size.Y * 0.5f) / pitch);
            var key = (x, y);
            samples[key] = Math.Max(samples.GetValueOrDefault(key), Math.Clamp(cell.Fill, 0, 1));
            squares.Add((x - 1, y - 1));
            squares.Add((x, y - 1));
            squares.Add((x - 1, y));
            squares.Add((x, y));
        }
        if (samples.Count == 0) return;

        // Stitch marching-squares crossings into continuous loops before smoothing. This
        // keeps the mass connected and avoids drawing one angular rounded blob per cell.
        var segments = _contourSegments;
        var positions = _contourPositions;
        segments.Clear();
        positions.Clear();
        foreach (var (x, y) in squares)
        {
            var va = samples.GetValueOrDefault((x, y));
            var vb = samples.GetValueOrDefault((x + 1, y));
            var vc = samples.GetValueOrDefault((x + 1, y + 1));
            var vd = samples.GetValueOrDefault((x, y + 1));
            var bits = (va >= contourLevel ? 1 : 0) | (vb >= contourLevel ? 2 : 0) |
                (vc >= contourLevel ? 4 : 0) | (vd >= contourLevel ? 8 : 0);
            if (bits is 0 or 15) continue;

            var a = new Point((x + 0.5) * pitch, (y + 0.5) * pitch);
            var b = new Point(a.X + pitch, a.Y);
            var c = new Point(a.X + pitch, a.Y + pitch);
            var d = new Point(a.X, a.Y + pitch);
            var top = new ContourEdge(false, x, y);
            var right = new ContourEdge(true, x + 1, y);
            var bottom = new ContourEdge(false, x, y + 1);
            var left = new ContourEdge(true, x, y);

            switch (bits)
            {
                case 1: AddContourSegment(segments, positions, top, left, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(d, a, vd, va, contourLevel)); break;
                case 2: AddContourSegment(segments, positions, right, top, ContourEdgePoint(b, c, vb, vc, contourLevel), ContourEdgePoint(a, b, va, vb, contourLevel)); break;
                case 3: AddContourSegment(segments, positions, right, left, ContourEdgePoint(b, c, vb, vc, contourLevel), ContourEdgePoint(d, a, vd, va, contourLevel)); break;
                case 4: AddContourSegment(segments, positions, bottom, right, ContourEdgePoint(c, d, vc, vd, contourLevel), ContourEdgePoint(b, c, vb, vc, contourLevel)); break;
                case 5:
                    AddContourSegment(segments, positions, top, left, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(d, a, vd, va, contourLevel));
                    AddContourSegment(segments, positions, bottom, right, ContourEdgePoint(c, d, vc, vd, contourLevel), ContourEdgePoint(b, c, vb, vc, contourLevel));
                    break;
                case 6: AddContourSegment(segments, positions, top, bottom, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(c, d, vc, vd, contourLevel)); break;
                case 7: AddContourSegment(segments, positions, left, bottom, ContourEdgePoint(d, a, vd, va, contourLevel), ContourEdgePoint(c, d, vc, vd, contourLevel)); break;
                case 8: AddContourSegment(segments, positions, left, bottom, ContourEdgePoint(d, a, vd, va, contourLevel), ContourEdgePoint(c, d, vc, vd, contourLevel)); break;
                case 9: AddContourSegment(segments, positions, top, bottom, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(c, d, vc, vd, contourLevel)); break;
                case 10:
                    AddContourSegment(segments, positions, top, right, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(b, c, vb, vc, contourLevel));
                    AddContourSegment(segments, positions, left, bottom, ContourEdgePoint(d, a, vd, va, contourLevel), ContourEdgePoint(c, d, vc, vd, contourLevel));
                    break;
                case 11: AddContourSegment(segments, positions, right, bottom, ContourEdgePoint(b, c, vb, vc, contourLevel), ContourEdgePoint(c, d, vc, vd, contourLevel)); break;
                case 12: AddContourSegment(segments, positions, right, left, ContourEdgePoint(b, c, vb, vc, contourLevel), ContourEdgePoint(d, a, vd, va, contourLevel)); break;
                case 13: AddContourSegment(segments, positions, top, right, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(b, c, vb, vc, contourLevel)); break;
                case 14: AddContourSegment(segments, positions, top, left, ContourEdgePoint(a, b, va, vb, contourLevel), ContourEdgePoint(d, a, vd, va, contourLevel)); break;
            }
        }

        if (segments.Count == 0) return;
        var adjacency = _contourAdjacency;
        foreach (var existing in adjacency.Values)
        {
            existing.Clear();
            _adjacencyListPool.Push(existing);
        }
        adjacency.Clear();
        for (var index = 0; index < segments.Count; index++)
        {
            AddContourAdjacency(adjacency, segments[index].Start, index);
            AddContourAdjacency(adjacency, segments[index].End, index);
        }

        if (_contourVisited.Length < segments.Count) _contourVisited = new bool[segments.Count];
        Array.Clear(_contourVisited, 0, segments.Count);
        var visited = _contourVisited;
        var points = _contourLoopPoints;
        var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };
        using (var path = geometry.Open())
        {
            for (var index = 0; index < segments.Count; index++)
            {
                if (visited[index]) continue;
                var firstEdge = segments[index].Start;
                var currentEdge = segments[index].End;
                points.Clear();
                points.Add(positions[firstEdge]);
                points.Add(positions[currentEdge]);
                visited[index] = true;
                var steps = 0;
                while (currentEdge != firstEdge && steps++ <= segments.Count)
                {
                    if (!adjacency.TryGetValue(currentEdge, out var touching)) break;
                    var nextSegment = -1;
                    foreach (var candidate in touching)
                    {
                        if (visited[candidate]) continue;
                        nextSegment = candidate;
                        break;
                    }
                    if (nextSegment < 0) break;
                    visited[nextSegment] = true;
                    var segment = segments[nextSegment];
                    currentEdge = segment.Start == currentEdge ? segment.End : segment.Start;
                    points.Add(positions[currentEdge]);
                }
                if (currentEdge != firstEdge || points.Count < 4) continue;
                points.RemoveAt(points.Count - 1);
                AppendClosedSmoothContour(path, points);
            }
        }
        geometry.Freeze();
        canvas.DrawGeometry(null, LooseShadowPen, geometry);
        canvas.DrawGeometry(LooseSnowFill, LooseOutlinePen, geometry);
    }

    private static Point ContourEdgePoint(Point start, Point end, float startValue, float endValue, float level)
    {
        var delta = endValue - startValue;
        var fraction = Math.Abs(delta) < 0.0001f ? 0.5 : Math.Clamp((level - startValue) / delta, 0, 1);
        return new Point(start.X + (end.X - start.X) * fraction,
            start.Y + (end.Y - start.Y) * fraction);
    }

    private static void AddContourSegment(List<ContourSegment> segments, Dictionary<ContourEdge, Point> positions,
        ContourEdge start, ContourEdge end, Point startPoint, Point endPoint)
    {
        positions.TryAdd(start, startPoint);
        positions.TryAdd(end, endPoint);
        segments.Add(new ContourSegment(start, end));
    }

    private void AddContourAdjacency(Dictionary<ContourEdge, List<int>> adjacency, ContourEdge edge, int segment)
    {
        if (!adjacency.TryGetValue(edge, out var touching))
        {
            touching = _adjacencyListPool.Count > 0 ? _adjacencyListPool.Pop() : new List<int>(2);
            adjacency[edge] = touching;
        }
        touching.Add(segment);
    }

    private static void AppendClosedSmoothContour(StreamGeometryContext path, IReadOnlyList<Point> points)
    {
        var count = points.Count;
        var last = points[count - 1];
        var first = points[0];
        path.BeginFigure(new Point((last.X + first.X) * 0.5, (last.Y + first.Y) * 0.5), true, true);
        for (var index = 0; index < count; index++)
        {
            var current = points[index];
            var next = points[(index + 1) % count];
            var mid = new Point((current.X + next.X) * 0.5, (current.Y + next.Y) * 0.5);
            path.QuadraticBezierTo(current, mid, true, true);
        }
    }

    private readonly record struct ContourEdge(bool Vertical, int X, int Y);
    private readonly record struct ContourSegment(ContourEdge Start, ContourEdge End);

    private static Brush CreateSnowFill()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.0),
                new GradientStop(Color.FromArgb(255, 252, 254, 255), 0.4),
                new GradientStop(Color.FromArgb(255, 246, 250, 255), 0.8),
                new GradientStop(Color.FromArgb(255, 234, 242, 251), 1.0)
            ]
        };
        brush.Freeze();
        return brush;
    }

    private static Brush CreateLooseSnowFill()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(255, 255, 255, 255), 0.0),
                new GradientStop(Color.FromArgb(255, 251, 253, 255), 0.52),
                new GradientStop(Color.FromArgb(255, 238, 245, 252), 1.0)
            ]
        };
        brush.Freeze();
        return brush;
    }

    private static Pen CreateSnowShadowPen()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0x34, 0x08, 0x14, 0x26));
        brush.Freeze();
        var pen = new Pen(brush, 2.6)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Pen CreateSnowFeatherPen()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0x78, 0xB4, 0xC8, 0xDE));
        brush.Freeze();
        var pen = new Pen(brush, 2.6)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Pen CreateSnowHighlight()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0xE8, 0xFF, 0xFF, 0xFF));
        brush.Freeze();
        var pen = new Pen(brush, 1.0)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Pen CreateLooseShadowPen()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0x2C, 0x08, 0x14, 0x26));
        brush.Freeze();
        var pen = new Pen(brush, 2.4)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Pen CreateLooseOutlinePen()
    {
        var brush = new SolidColorBrush(Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF));
        brush.Freeze();
        var pen = new Pen(brush, 1.3)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();
        return pen;
    }

    private static Brush[] CreateFlakeBrushes()
    {
        const int tiers = 32;
        var brushes = new Brush[tiers];
        for (var i = 0; i < tiers; i++)
        {
            var alpha = (i + 1) / (double)tiers * 0.94;
            var centerAlpha = (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255);
            var innerAlpha = (byte)Math.Clamp(Math.Round(alpha * 240), 0, 255);
            var midAlpha = (byte)Math.Clamp(Math.Round(alpha * 108), 0, 255);
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(centerAlpha, 248, 252, 255), 0.0),
                    new GradientStop(Color.FromArgb(innerAlpha, 245, 251, 255), 0.28),
                    new GradientStop(Color.FromArgb(midAlpha, 232, 244, 255), 0.65),
                    new GradientStop(Color.FromArgb(0, 224, 240, 255), 1.0)
                ]
            };
            brush.Freeze();
            brushes[i] = brush;
        }
        return brushes;
    }

    private static Brush[] CreateFlakeHaloBrushes()
    {
        const int tiers = 8;
        var brushes = new Brush[tiers];
        for (var i = 0; i < tiers; i++)
        {
            var alpha = (i + 1) / (double)tiers * 0.18;
            var centerAlpha = (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255);
            var midAlpha = (byte)Math.Clamp(Math.Round(alpha * 96), 0, 255);
            var brush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(centerAlpha, 236, 247, 255), 0.0),
                    new GradientStop(Color.FromArgb(midAlpha, 218, 236, 252), 0.55),
                    new GradientStop(Color.FromArgb(0, 210, 232, 250), 1.0)
                ]
            };
            brush.Freeze();
            brushes[i] = brush;
        }
        return brushes;
    }

    private static Forms.Screen[] EligibleScreens(Forms.Screen[] allScreens)
    {
        var selected = new List<Forms.Screen>(MaxDisplays);
        long totalPixels = 0;
        foreach (var screen in allScreens)
        {
            if (selected.Count >= MaxDisplays) break;
            var area = (long)screen.Bounds.Width * screen.Bounds.Height;
            if (screen.Bounds.Width <= 0 || screen.Bounds.Height <= 0 || area > MaxPixels ||
                totalPixels + area > MaxTotalPixels) continue;
            selected.Add(screen);
            totalPixels += area;
        }
        return selected.ToArray();
    }

    private static DesktopScreen CreateScreen(Forms.Screen screen)
    {
        var rect = screen.Bounds;
        var scale = Win32.GetScaleAt(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        const string devicePrefix = @"\\.\DISPLAY";
        var name = screen.DeviceName.StartsWith(devicePrefix, StringComparison.OrdinalIgnoreCase)
            ? $"Display {screen.DeviceName[devicePrefix.Length..]}"
            : screen.DeviceName;
        return new DesktopScreen(screen.DeviceName, name,
            rect.Left, rect.Top, rect.Width, rect.Height, scale);
    }

    private static bool Intersects(PixelRect rect, DesktopScreen screen) =>
        rect.Right > screen.Left && rect.Left < screen.Left + screen.Width &&
        rect.Bottom > screen.Top && rect.Top < screen.Top + screen.Height;

    private static bool IsBottomTaskbar(PixelRect rect, DesktopScreen screen)
    {
        if (!Intersects(rect, screen)) return false;
        var nearBottom = Math.Abs(rect.Bottom - (screen.Top + screen.Height)) <= Math.Max(24, screen.Height * 0.04);
        var width = rect.Right - rect.Left;
        var visibleHeight = Math.Min(rect.Bottom, screen.Top + screen.Height) - Math.Max(rect.Top, screen.Top);
        return nearBottom && width >= screen.Width * 0.55 &&
            visibleHeight >= Math.Max(12, screen.Scale * 8) && width > (rect.Bottom - rect.Top) * 2;
    }

    private static (Vector2 Position, Vector2 Size) LocalBounds(PixelRect rect, DesktopScreen screen)
    {
        var left = Math.Max(rect.Left, screen.Left);
        var top = Math.Max(rect.Top, screen.Top);
        var right = Math.Min(rect.Right, screen.Left + screen.Width);
        var bottom = Math.Min(rect.Bottom, screen.Top + screen.Height);
        var scale = Math.Max(0.5f, screen.Scale);
        return (new Vector2((left - screen.Left) / scale, (top - screen.Top) / scale),
            new Vector2((right - left) / scale, (bottom - top) / scale));
    }

    private static Vector2 ClampWind(Vector2 wind)
    {
        if (!float.IsFinite(wind.X) || !float.IsFinite(wind.Y)) return Vector2.Zero;
        var length = wind.Length();
        return length > 1 ? wind / length : wind;
    }

    internal readonly record struct Hand(int X, int Y, bool Button, bool Alt, bool Ctrl);

    /// <summary>Lets the on-screen checks play without touching the real mouse and keyboard.</summary>
    internal Func<Hand>? HandOverride { get; set; }

    private static Hand ReadHand()
    {
        var point = Win32.GetCursorPos(out var cursor) ? cursor : default;
        return new Hand(point.X, point.Y,
            (Win32.GetAsyncKeyState(Win32.PrimaryMouseVirtualKey()) & 0x8000) != 0,
            (Win32.GetAsyncKeyState(Win32.VkMenu) & 0x8000) != 0,
            (Win32.GetAsyncKeyState(0x11) & 0x8000) != 0);
    }

    private static Vector2? LocalPointer(PixelPoint point, DesktopScreen screen) =>
        LocalPointer(point.X, point.Y, screen);

    internal static Vector2? LocalPointer(int x, int y, DesktopScreen screen)
    {
        if (x < screen.Left || x >= screen.Left + screen.Width ||
            y < screen.Top || y >= screen.Top + screen.Height) return null;
        var scale = Math.Max(0.5f, float.IsFinite(screen.Scale) ? screen.Scale : 1f);
        return new Vector2((x - screen.Left) / scale, (y - screen.Top) / scale);
    }

    private bool IsFullscreen(DesktopScreen screen) =>
        ResolveCachedFullscreen(screen.Id, _fullscreenCache, () => QueryFullscreenWin32(screen));

    private bool QueryFullscreenWin32(DesktopScreen screen)
    {
        if (Win32.IsExclusiveFullscreenOrPresentation()) return true;
        var handle = Win32.GetForegroundWindow();
        if (handle == IntPtr.Zero || _overlayHandles.Contains(handle) || !Win32.GetWindowRect(handle, out var rect)) return false;
        if (!Win32.IsWindowVisible(handle) || Win32.IsIconic(handle)) return false;
        if (Win32.DwmGetWindowAttribute(handle, Win32.DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;
        var className = Win32.ClassName(handle);
        if (IsDesktopShellClass(className) || className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" || Win32.LooksLikeSearchClass(className))
            return false;
        var style = Win32.GetWindowLongPtr(handle, Win32.GwlExStyle).ToInt64();
        if ((style & Win32.WsExToolWindow) != 0 || Win32.IsPassThroughOverlay(handle, style))
            return false;
        Win32.GetWindowThreadProcessId(handle, out var pid);
        if (pid == Environment.ProcessId) return false;
        return IsFullscreenRect(rect.Left, rect.Top, rect.Right, rect.Bottom, screen);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(DesktopHost));
    }

    private struct SprayParticle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Life;
        public float MaxLife;
        public float Radius;
        public float Opacity;
    }

    private sealed class SnowGeometryCacheEntry
    {
        public float[] HeightsSnapshot = Array.Empty<float>();
        public int HeightCount;
        public float ProfileX;
        public float ProfileY;
        public float ProfileSpacing;
        public bool HasSupport;
        public Body Support;
        public StreamGeometry? BodyGeometry;
        public StreamGeometry? ShadowGeometry;
        public StreamGeometry? RimGeometry;
        public bool HasSnow;
        public bool HasRim;
        public long LastSeenStamp;
    }

    private sealed class DisplayRuntime : IDisposable
    {
        private IReadOnlyList<Body> _decorationBodies = Array.Empty<Body>();
        public readonly SprayParticle[] Spray = new SprayParticle[MaxSprayParticles];
        public int SprayCount;
        public void ClearSpray() => SprayCount = 0;
        public readonly Dictionary<long, SnowGeometryCacheEntry> SnowGeometryCache = new();
        public long SnowRenderStamp;
        public DesktopScreen Screen { get; }
        public OverlayWindow Window { get; }
        public OverlayCanvas View { get; }
        public SnowSimulation Simulation { get; }
        public WeatherEngine Weather { get; } = new();
        public Geometry VisibleArea { get; private set; }
        public Geometry OverAppArea { get; private set; }
        public int OverAppAreaVersion { get; private set; }
        public bool VisibleAreaEmpty { get; private set; }
        public bool OverAppAreaEmpty { get; private set; }
        public bool IsFullscreen { get; set; }
        private IReadOnlyList<Body> _protectedMasks = Array.Empty<Body>();
        private ToyPlayWindow? play;
        public bool IsHoldingToy => play?.Dragging == true;
        public bool IsGrabbingSnow => play?.GrabbingSnow == true;
        public void LetGoOfSnow() => play?.LetGoOfSnow();

        public void Play(DesktopHost host, Vector2? pointer, Vector2? handful)
        {
            if (host._toys is null) return;
            play ??= new ToyPlayWindow(host, Screen, host._toys);
            play.Refresh(OverAppArea, OverAppAreaVersion, pointer, handful);
            if (play.Handle != IntPtr.Zero) host._overlayHandles.Add(play.Handle);
        }
        public void StopPlay() => play?.Suspend();
        public void RemovePlayHandle(HashSet<IntPtr> handles)
        {
            if (play is not null) handles.Remove(play.Handle);
        }
        public IReadOnlyList<Body> ShellBodies { get; private set; } = Array.Empty<Body>();
        private IReadOnlyList<Body> _masks = Array.Empty<Body>();
        public IReadOnlyList<Body> Bodies { get; private set; } = Array.Empty<Body>();
        public long? BottomTaskbarBodyId { get; set; }
        public bool PloughFromRight { get; set; }
        public bool Visible { get; set; }
        public bool BehindWindows { get; set; }
        public double ElapsedSeconds { get; set; }
        public float DeltaSeconds { get; private set; }
        public Vector2? Pointer { get; private set; }
        public Vector2 Wind { get; private set; }
        public SnowTool Tool { get; private set; }
        public bool ReducedMotion { get; private set; }

        public bool IsPointMasked(Vector2 point)
        {
            for (var i = 0; i < _masks.Count; i++)
                if (_masks[i].Contains(point)) return true;
            return false;
        }

        public DisplayRuntime(DesktopHost host, DesktopScreen screen)
        {
            Screen = screen;
            Simulation = new SnowSimulation(
                Math.Max(1, (int)Math.Ceiling(screen.Width / screen.Scale)),
                Math.Max(1, (int)Math.Ceiling(screen.Height / screen.Scale)), depositSnow: host._currentOptions.Effect == WeatherEffect.Snow);
            VisibleArea = new RectangleGeometry(new Rect(0, 0, screen.Width / screen.Scale, screen.Height / screen.Scale));
            OverAppArea = VisibleArea;
            View = new OverlayCanvas(host, this);
            Window = new OverlayWindow(screen, View);
            Window.Show();
            Visible = true;
            Window.Anchor(screen);
        }

        public bool SetShellBodies(IReadOnlyList<Body> bodies, IReadOnlyList<Body> masks, IReadOnlyList<Body> protectedMasks)
        {
            var bodiesChanged = !ShellBodies.SequenceEqual(bodies);
            var masksChanged = !_masks.SequenceEqual(masks);
            if (bodiesChanged)
            {
                ShellBodies = bodies;
                MergeBodies();
            }
            if (masksChanged)
            {
                _masks = masks;
                VisibleArea = BuildVisibleArea(_masks);
                VisibleAreaEmpty = ComputeAreaEmpty(_masks, VisibleArea);
            }
            if (!_protectedMasks.SequenceEqual(protectedMasks))
            {
                _protectedMasks = protectedMasks;
                OverAppArea = BuildVisibleArea(protectedMasks);
                OverAppAreaVersion++;
                OverAppAreaEmpty = ComputeAreaEmpty(_protectedMasks, OverAppArea);
                masksChanged = true;
            }
            return bodiesChanged || masksChanged;
        }

        private bool ComputeAreaEmpty(IReadOnlyList<Body> masks, Geometry visibleArea)
        {
            if (masks.Count == 0) return false;
            var scale = Math.Max(0.5f, float.IsFinite(Screen.Scale) ? Screen.Scale : 1f);
            var dipW = Screen.Width / scale;
            var dipH = Screen.Height / scale;
            for (var i = 0; i < masks.Count; i++)
            {
                var m = masks[i];
                if (m.CornerRadius <= 0.01f && m.Left <= 0f && m.Top <= 0f && m.Right >= dipW && m.Bottom >= dipH)
                    return true;
            }
            return visibleArea.GetArea(1.0, ToleranceType.Absolute) < 1.0;
        }

        public void SetDecorationBodies(IReadOnlyList<Body> bodies)
        {
            if (_decorationBodies.SequenceEqual(bodies)) return;
            _decorationBodies = bodies;
            MergeBodies();
        }

        private void MergeBodies()
        {
            var merged = new List<Body>(ShellBodies.Count + _decorationBodies.Count);
            merged.AddRange(ShellBodies);
            merged.AddRange(_decorationBodies);
            Bodies = merged;
            Simulation.SetBodies(Bodies);
        }

        private Geometry BuildVisibleArea(IReadOnlyList<Body> masks)
        {
            var bounds = new RectangleGeometry(new Rect(0, 0,
                Screen.Width / Screen.Scale, Screen.Height / Screen.Scale));
            var occluders = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var body in masks)
            {
                var rect = new Rect(body.Position.X, body.Position.Y,
                    Math.Max(0, body.Size.X), Math.Max(0, body.Size.Y));
                if (!rect.IsEmpty && rect.IntersectsWith(bounds.Rect))
                {
                    var radius = Math.Clamp(body.CornerRadius, 0, (float)Math.Min(rect.Width, rect.Height) * 0.5f);
                    occluders.Children.Add(new RectangleGeometry(rect, radius, radius));
                }
            }
            occluders.Freeze();
            var visible = new CombinedGeometry(GeometryCombineMode.Exclude, bounds, occluders);
            visible.Freeze();
            return visible;
        }

        public void SetFrame(float dt, Vector2? pointer, Vector2 wind, SnowTool tool, bool reducedMotion)
        {
            DeltaSeconds = dt;
            Pointer = pointer;
            Wind = wind;
            Tool = tool;
            ReducedMotion = reducedMotion;
        }

        public void Dispose()
        {
            ClearSpray();
            SnowGeometryCache.Clear();
            Weather.Clear();
            Simulation.Clear();
            StopPlay();
            play?.Close();
            Window.Close();
        }
    }

    private sealed class OverlayCanvas : FrameworkElement
    {
        private readonly DesktopHost _host;
        private readonly DisplayRuntime _runtime;

        public OverlayCanvas(DesktopHost host, DisplayRuntime runtime)
        {
            _host = host;
            _runtime = runtime;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            _host.Render(_runtime, drawingContext);
        }
    }

    private sealed class OverlayWindow : Window
    {
        private readonly DesktopScreen _screen;
        private IntPtr _handle;
        public IntPtr Handle => _handle;

        public OverlayWindow(DesktopScreen screen, FrameworkElement content)
        {
            _screen = screen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowActivated = false;
            ShowInTaskbar = false;
            Focusable = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Content = content;
            Left = screen.Left / screen.Scale;
            Top = screen.Top / screen.Scale;
            Width = screen.Width / screen.Scale;
            Height = screen.Height / screen.Scale;
            SourceInitialized += OnSourceInitialized;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            _handle = new WindowInteropHelper(this).Handle;
            var style = Win32.GetWindowLongPtr(_handle, Win32.GwlExStyle).ToInt64();
            style |= Win32.WsExTransparent | Win32.WsExToolWindow | Win32.WsExNoActivate | Win32.WsExLayered;
            Win32.SetWindowLongPtr(_handle, Win32.GwlExStyle, new IntPtr(style));
            Anchor(_screen);
        }

        public void Anchor(DesktopScreen screen, bool behindWindows = false)
        {
            Topmost = !behindWindows;
            if (_handle != IntPtr.Zero)
                Win32.SetWindowPos(_handle, behindWindows ? Win32.HwndBottom : Win32.HwndTopmost,
                    screen.Left, screen.Top, screen.Width, screen.Height,
                    Win32.SwpNoActivate | Win32.SwpShowWindow);
        }
    }

    private readonly record struct TrackedWindow(
        long Id,
        PixelRect Bounds,
        PixelRect RawBounds,
        bool IsSearch,
        bool HasSurface,
        string? ProcessName,
        bool KeepClear,
        bool IsMaximized,
        bool IsFullscreenCandidate);
    private readonly record struct TrackedTaskbar(long Id, PixelRect Bounds);

    private static class NativeTracker
    {
        private readonly record struct CachedProcessName(string? Name, long ExpiresTimestamp);
        private static readonly HashSet<string> SearchProcesses = new(StringComparer.OrdinalIgnoreCase)
        {
            "SearchHost", "SearchApp", "StartMenuExperienceHost"
        };
        private static readonly HashSet<string> TransientShellProcesses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Widgets", "WidgetService", "ShellExperienceHost", "ShellHost"
        };
        private static readonly object ProcessCacheGate = new();
        private static readonly Dictionary<uint, CachedProcessName> ProcessNameCache = new();
        private static readonly long ProcessCacheTtlTicks = Stopwatch.Frequency * 2;
        private static long _lastCachePrune;

        public static List<TrackedWindow> VisibleWindows(IReadOnlySet<IntPtr> overlayHandles)
        {
            var windows = new List<TrackedWindow>();
            var taskbars = new List<TrackedTaskbar>();
            EnumerateShell(overlayHandles, windows, taskbars);
            return windows;
        }

        public static void EnumerateShell(
            IReadOnlySet<IntPtr> overlayHandles,
            List<TrackedWindow> windows,
            List<TrackedTaskbar> taskbars)
        {
            windows.Clear();
            taskbars.Clear();
            var surfaceCount = 0;
            var now = Stopwatch.GetTimestamp();
            var ownPid = Environment.ProcessId;
            Win32.EnumWindows((handle, _) =>
            {
                if (!Win32.IsWindowVisible(handle)) return true;
                var className = Win32.ClassName(handle);
                if (className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                {
                    if (Win32.DwmGetWindowAttribute(handle, Win32.DwmwaCloaked, out int tbCloaked, sizeof(int)) == 0 && tbCloaked != 0)
                        return true;
                    if (Win32.GetWindowRect(handle, out var tbBounds))
                        taskbars.Add(new TrackedTaskbar(handle.ToInt64(), tbBounds));
                    return true;
                }
                if (surfaceCount >= MaxBodies || windows.Count >= MaxBodies * 4) return true;
                if (overlayHandles.Contains(handle)) return true;
                if (Win32.IsIconic(handle) || !Win32.GetWindowRect(handle, out var bounds)) return true;
                if (bounds.Right - bounds.Left < 40 || bounds.Bottom - bounds.Top < 40) return true;
                if (IsDesktopShellClass(className)) return true;
                if (Win32.DwmGetWindowAttribute(handle, Win32.DwmwaCloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                    return true;
                var style = Win32.GetWindowLongPtr(handle, Win32.GwlExStyle).ToInt64();
                if (Win32.IsPassThroughOverlay(handle, style)) return true;
                Win32.GetWindowThreadProcessId(handle, out var processId);
                var process = GetCachedProcessName(processId, now);
                var looksLikeSearch = Win32.LooksLikeSearchClass(className);
                var search = SearchProcesses.Contains(process ?? string.Empty) || looksLikeSearch;
                var actualBounds = bounds;
                if (Win32.DwmGetWindowAttribute(handle, Win32.DwmwaExtendedFrameBounds, out PixelRect extended, Marshal.SizeOf<PixelRect>()) == 0 &&
                    extended.Right > extended.Left && extended.Bottom > extended.Top)
                    actualBounds = extended;
                // Snap previews and shell flyouts occlude the animation while visible. They do
                // not become solids that erase snow or leave piles when they dismiss.
                var transientShell = TransientShellProcesses.Contains(process ?? string.Empty) ||
                    (string.Equals(process, "explorer", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(className, "CabinetWClass", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(className, "ExploreWClass", StringComparison.OrdinalIgnoreCase)) ||
                    className.Contains("SnapAssist", StringComparison.OrdinalIgnoreCase) ||
                    className.Contains("SnapBar", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(className, "MultitaskingViewFrame", StringComparison.OrdinalIgnoreCase);
                var isToolWindow = (style & Win32.WsExToolWindow) != 0;
                var isOwnProcess = processId == ownPid;
                var hasSurface = search || (!transientShell && !isToolWindow);
                var isMaximized = Win32.IsZoomed(handle);
                var isFullscreenCandidate = !search && !looksLikeSearch && !transientShell && !isToolWindow && !isOwnProcess;
                windows.Add(new TrackedWindow(handle.ToInt64(), actualBounds, bounds, search, hasSurface, process,
                    search || transientShell || isOwnProcess, isMaximized, isFullscreenCandidate));
                if (hasSurface) surfaceCount++;
                return true;
            }, IntPtr.Zero);
            PruneProcessCacheIfNeeded(now);
        }

        private static string? GetCachedProcessName(uint processId, long now)
        {
            if (processId == 0) return null;
            lock (ProcessCacheGate)
            {
                if (ProcessNameCache.TryGetValue(processId, out var entry) && now < entry.ExpiresTimestamp)
                    return entry.Name;
            }
            var resolved = Win32.TryGetProcessName((int)processId);
            lock (ProcessCacheGate)
            {
                ProcessNameCache[processId] = new CachedProcessName(resolved, now + ProcessCacheTtlTicks);
            }
            return resolved;
        }

        private static void PruneProcessCacheIfNeeded(long now)
        {
            if (now - _lastCachePrune < ProcessCacheTtlTicks * 5) return;
            lock (ProcessCacheGate)
            {
                if (now - _lastCachePrune < ProcessCacheTtlTicks * 5) return;
                _lastCachePrune = now;
                if (ProcessNameCache.Count < 16) return;
                List<uint>? expired = null;
                foreach (var pair in ProcessNameCache)
                {
                    if (now < pair.Value.ExpiresTimestamp) continue;
                    expired ??= new List<uint>();
                    expired.Add(pair.Key);
                }
                if (expired is not null)
                {
                    for (var i = 0; i < expired.Count; i++)
                        ProcessNameCache.Remove(expired[i]);
                }
            }
        }
    }

    private readonly record struct PixelRect(int Left, int Top, int Right, int Bottom);
    private readonly record struct PixelPoint(int X, int Y);

    private static class Win32
    {
        public const int GwlExStyle = -20;
        public const long WsExTransparent = 0x00000020L;
        public const long WsExToolWindow = 0x00000080L;
        public const long WsExLayered = 0x00080000L;
        public const long WsExNoActivate = 0x08000000L;
        public const uint LwaAlpha = 0x00000002;
        public const uint DwmwaExtendedFrameBounds = 9;
        public const uint DwmwaCloaked = 14;
        public const uint SwpNoActivate = 0x0010;
        public const uint SwpShowWindow = 0x0040;
        public const int VkLbutton = 0x01;
        public const int VkRbutton = 0x02;
        public const int VkMenu = 0x12;
        public const int SmSwapButton = 23;
        private const int QunsRunningD3dFullScreen = 3;
        private const int QunsPresentationMode = 4;
        [ThreadStatic] private static StringBuilder? _classNameBuffer;
        [ThreadStatic] private static StringBuilder? _processPathBuffer;
        public static readonly IntPtr HwndTopmost = new(-1);
        public static readonly IntPtr HwndBottom = new(1);
        public delegate bool EnumWindowProc(IntPtr handle, IntPtr data);

        [DllImport("user32.dll")]
        internal static extern short GetAsyncKeyState(int virtualKey);
        [DllImport("user32.dll")]
        internal static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnumWindows(EnumWindowProc callback, IntPtr data);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsZoomed(IntPtr handle);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(IntPtr handle, out PixelRect rect);
        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindow(string className, string? windowName);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        internal static extern IntPtr GetWindowLongPtr(IntPtr handle, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        internal static extern IntPtr SetWindowLongPtr(IntPtr handle, int index, IntPtr value);
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out PixelPoint point);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumDisplayDevices(string? device, uint devNum, ref DisplayDevice displayDevice, uint flags);
        private const uint EddGetDeviceInterfaceName = 0x00000001;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            public int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string DeviceKey;
        }

        internal static string ResolveHardwareId(string screenId)
        {
            if (string.IsNullOrWhiteSpace(screenId)) return string.Empty;
            try
            {
                var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
                if (EnumDisplayDevices(screenId, 0, ref device, EddGetDeviceInterfaceName) &&
                    !string.IsNullOrWhiteSpace(device.DeviceID))
                {
                    return device.DeviceID.Trim();
                }
            }
            catch (Exception)
            {
            }
            return screenId;
        }
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetLayeredWindowAttributes(IntPtr handle, out uint key, out byte alpha, out uint flags);
        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(IntPtr handle, uint attribute, out int value, int size);
        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(IntPtr handle, uint attribute, out PixelRect value, int size);
        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(PixelPoint point, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
        private static extern int GetClassNameNative(IntPtr handle, StringBuilder text, int capacity);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern IntPtr SHAppBarMessage(uint message, ref AppBarData data);
        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int state);

        private const uint AbmGetState = 0x00000004;
        private const uint AbsAutohide = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        private struct AppBarData
        {
            public int Size;
            public IntPtr Window;
            public uint CallbackMessage;
            public uint Edge;
            public PixelRect Rect;
            public IntPtr LParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus
        {
            public byte AcLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        internal static int PrimaryMouseVirtualKey() =>
            ResolvePrimaryMouseVirtualKey(GetSystemMetrics(SmSwapButton) != 0);

        internal static bool IsExclusiveFullscreenOrPresentation() =>
            SHQueryUserNotificationState(out var state) == 0 &&
            (state == QunsRunningD3dFullScreen || state == QunsPresentationMode);

        internal static bool IsPowerConstrained() =>
            GetSystemPowerStatus(out var status) &&
            DesktopHost.IsPowerConstrained(status.AcLineStatus, status.BatteryFlag, status.SystemStatusFlag);

        internal static bool IsTaskbarAutoHideEnabled()
        {
            var data = new AppBarData { Size = Marshal.SizeOf<AppBarData>() };
            return (SHAppBarMessage(AbmGetState, ref data).ToInt64() & AbsAutohide) != 0;
        }

        // Overlays such as NVIDIA's keep an invisible window over the whole display, even when
        // nothing is showing. Like Frostsill's own layer, a layered window that lets clicks through
        // or is fully transparent isn't one the user sees or uses: it neither hides snow nor
        // collects it. Windows that draw per-pixel alpha can't report a constant opacity, so
        // only the click-through style identifies those.
        internal static bool IsPassThroughOverlay(IntPtr handle, long exStyle)
        {
            if ((exStyle & WsExLayered) == 0) return false;
            if ((exStyle & WsExTransparent) != 0) return true;
            return GetLayeredWindowAttributes(handle, out _, out var alpha, out var flags) &&
                (flags & LwaAlpha) != 0 && alpha == 0;
        }

        internal static string ClassName(IntPtr handle)
        {
            var buffer = _classNameBuffer ??= new StringBuilder(256);
            buffer.Clear();
            var length = GetClassNameNative(handle, buffer, buffer.Capacity);
            return length > 0 ? buffer.ToString(0, length) : string.Empty;
        }

        internal static string? TryGetProcessName(int processId)
        {
            if (processId <= 0) return null;
            var process = OpenProcess(0x1000, false, processId);
            if (process == IntPtr.Zero) return null;
            try
            {
                var buffer = _processPathBuffer ??= new StringBuilder(1024);
                buffer.Clear();
                var size = buffer.Capacity;
                return QueryFullProcessImageName(process, 0, buffer, ref size) && size > 0
                    ? Path.GetFileNameWithoutExtension(buffer.ToString(0, size))
                    : null;
            }
            finally { CloseHandle(process); }
        }

        internal static bool LooksLikeSearchClass(string className)
        {
            if (className.Contains("Search", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("StartMenuExperienceHost", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("WidgetBoard", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("WidgetsBoard", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        internal static float GetScaleAt(int x, int y)
        {
            var monitor = MonitorFromPoint(new PixelPoint(x, y), 2);
            if (monitor == IntPtr.Zero || GetDpiForMonitor(monitor, 0, out var dpiX, out _) != 0 || dpiX == 0)
                return 1f;
            return Math.Clamp(dpiX / 96f, 0.75f, 4f);
        }
    }
}

internal static class ScreenIdentity
{
    internal static bool MatchesCurrentScreen(this DesktopScreen target, Forms.Screen[] currentScreens) =>
        target.MatchesCurrentScreen(currentScreens, screen =>
            DesktopHost.GetScaleAtCenter(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height));

    internal static bool MatchesCurrentScreen(this DesktopScreen target, Forms.Screen[] currentScreens,
        Func<Forms.Screen, float> getScale) =>
        currentScreens.Any(screen =>
            DesktopHost.MatchesScreenSpec(target, screen.DeviceName,
                screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height,
                getScale(screen)));
}
