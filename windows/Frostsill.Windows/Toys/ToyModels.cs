using System.Text.Json;
using System.Text.Json.Serialization;

namespace Frostsill.Windows.Toys;

public enum ToyKind
{
    Tree,
    Cabin,
    Lantern,
    Feeder,
    Fox,
    Sled,
    SkyTram,
    Snowball,
    Snowman,
    FrostCat,
    Giant,
    GiantPal
}

public enum GiantFurStyle
{
    White,
    Cocoa
}

public enum ToyAudioCue
{
    None,
    Ding,
    Chime,
    Chirp,
    Hoo,
    Swoosh,
    Plop,
    Pop,
    Tink,
    Bells,
    Crunch,
    FireStart,
    FireStop
}

public enum RobinState
{
    Hidden,
    FlyIn,
    Perch,
    Peck,
    Chirp,
    FlyOut
}

public enum FoxState
{
    Enter,
    Idle,
    Walk,
    Sit,
    Sniff,
    Hop,
    Slip,
    Startled
}

public enum GiantState
{
    Idle,
    Wave,
    Hop,
    Nap,
    Toss
}

public readonly record struct ToyCatalogEntry(
    ToyKind Kind,
    string Name,
    string Summary,
    float Width,
    float Height,
    bool PrefersUpperWire = false);

public readonly record struct SmokePuff(
    float X,
    float Y,
    float Radius,
    float Age,
    float Lifetime,
    float DriftX);

public readonly record struct PawPrint(
    float X,
    float Y,
    float Age,
    float Lifetime,
    bool FlipX);

public readonly record struct SparkleBurst(
    float X,
    float Y,
    float Age,
    float Lifetime,
    float Phase);

public readonly record struct ZzzBubble(
    float X,
    float Y,
    float Age,
    float Lifetime,
    float Size);

public readonly record struct TossedSnowball(
    float StartX,
    float StartY,
    float EndX,
    float EndY,
    float Progress,
    float ArcHeight,
    float Radius);

/// <summary>Serializable persistent placement record for a single desktop toy.</summary>
public sealed class PlacedToy
{
    public const float MinScale = 0.5f;
    public const float MaxScale = 2.0f;
    public const int SnowmanVariantCount = 27;

    public Guid Id { get; set; }
    public ToyKind Kind { get; set; }
    public string ScreenId { get; set; } = string.Empty;
    public double NormalizedX { get; set; } = 0.5;
    public double NormalizedY { get; set; } = 1.0;
    public long? AnchorBodyId { get; set; }
    public bool IsLit { get; set; } = true;
    public int StyleVariant { get; set; }
    public float Scale { get; set; } = 1f;

    public PlacedToy Clone() => new()
    {
        Id = Id,
        Kind = Kind,
        ScreenId = ScreenId,
        NormalizedX = NormalizedX,
        NormalizedY = NormalizedY,
        AnchorBodyId = AnchorBodyId,
        IsLit = IsLit,
        StyleVariant = StyleVariant,
        Scale = Scale
    };

    public bool Normalize()
    {
        if (Id == Guid.Empty) return false;
        if (!Enum.IsDefined(Kind)) return false;
        if (string.IsNullOrWhiteSpace(ScreenId) || ScreenId.Length > 256) return false;
        if (!double.IsFinite(NormalizedX) || !double.IsFinite(NormalizedY)) return false;
        if (!float.IsFinite(Scale)) Scale = 1f;

        ScreenId = ScreenId.Trim();
        NormalizedX = Math.Clamp(NormalizedX, 0.0, 1.0);
        NormalizedY = Math.Clamp(NormalizedY, 0.0, 1.0);
        Scale = Math.Clamp(Scale, MinScale, MaxScale);
        if (AnchorBodyId is <= 0) AnchorBodyId = null;
        if (StyleVariant < 0 || StyleVariant > 1024) StyleVariant = 0;
        if (Kind == ToyKind.Snowman) StyleVariant %= SnowmanVariantCount;
        return true;
    }
}

internal sealed class ToyDocument
{
    public int Version { get; set; } = ToyStore.CurrentVersion;
    public List<PlacedToy> Toys { get; set; } = new();
}

internal static class ToyJson
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        MaxDepth = 16,
        WriteIndented = true
    };
}

internal static class ToyCatalog
{
    internal const float SmallScale = 0.75f;
    internal const float MediumScale = 1.0f;
    internal const float LargeScale = 1.4f;

    internal static float ClosestScalePreset(float scale)
    {
        if (!float.IsFinite(scale)) return MediumScale;
        var dSmall = MathF.Abs(scale - SmallScale);
        var dMedium = MathF.Abs(scale - MediumScale);
        var dLarge = MathF.Abs(scale - LargeScale);
        if (dSmall < dMedium && dSmall < dLarge) return SmallScale;
        if (dLarge < dMedium && dLarge < dSmall) return LargeScale;
        return MediumScale;
    }

    internal static readonly IReadOnlyList<ToyCatalogEntry> All =
    [
        new(ToyKind.Tree, "Bauble Spruce", "Click a branch to ring a bauble", 96, 128),
        new(ToyKind.Cabin, "Hearth Hut", "Click to light or douse the fire", 132, 102),
        new(ToyKind.Lantern, "Glow Lantern", "Click to glow on or off", 46, 80),
        new(ToyKind.Feeder, "Seed House", "A small bird drops by for a snack", 68, 92),
        new(ToyKind.Fox, "Ember Fox", "Click to hop or flick for a leap", 86, 56),
        new(ToyKind.Sled, "Wooden Toboggan", "Click to glide or flick to jump", 92, 46),
        new(ToyKind.SkyTram, "Sky Tram", "Glides along a wire near the top", 88, 64, PrefersUpperWire: true),
        new(ToyKind.Snowball, "Snowball", "Flick to bounce or roll into another toy", 42, 42),
        new(ToyKind.Snowman, "Snow Pal", "Click to swap hat, scarf & face or flick to toss", 72, 108),
        new(ToyKind.FrostCat, "Frost Cat", "Tap to hop or flick to toss", 96, 58),
        new(ToyKind.Giant, "Frost Giant", "Waves hello and dozes off", 102, 118),
        new(ToyKind.GiantPal, "Giant's Pal", "Plays catch with a nearby Frost Giant", 84, 96)
    ];

    internal static ToyCatalogEntry Get(ToyKind kind)
    {
        var index = (int)kind;
        if ((uint)index < (uint)All.Count && All[index].Kind == kind)
            return All[index];
        for (var i = 0; i < All.Count; i++)
        {
            if (All[i].Kind == kind) return All[i];
        }
        return All[0];
    }
}

/// <summary>
/// Live simulation snapshot for a single toy in display-local DIPs.
/// Uses fixed-capacity arrays so frame snapshots allocate nothing after warmup.
/// </summary>
public sealed class RuntimeToy
{
    public const int MaxSmokePuffs = 16;
    public const int MaxPawPrints = 24;
    public const int MaxSparkles = 12;
    public const int MaxZzzBubbles = 6;

    public Guid Id { get; internal set; }
    public ToyKind Kind { get; internal set; }
    public string ScreenId { get; internal set; } = string.Empty;
    public double NormalizedX { get; internal set; } = 0.5;
    public double NormalizedY { get; internal set; } = 1.0;
    public long? AnchorBodyId { get; internal set; }
    public bool IsLit { get; internal set; } = true;
    public int StyleVariant { get; internal set; }
    public float Scale { get; internal set; } = 1f;
    public float Width { get; internal set; }
    public float Height { get; internal set; }

    /// <summary>Bottom-center horizontal position in display-local DIPs.</summary>
    public float X { get; internal set; }

    /// <summary>Bottom-center vertical position in display-local DIPs (includes hop offset).</summary>
    public float Y { get; internal set; }

    /// <summary>Grounded baseline Y before hop offset.</summary>
    public float BaseY { get; internal set; }

    public float VelocityX { get; internal set; }
    public float VelocityY { get; internal set; }
    public float HopOffset { get; internal set; }
    public float Facing { get; internal set; } = 1f;
    public float Age { get; internal set; }
    public float AnimPhase { get; internal set; }
    public float BlinkTimer { get; internal set; } = 3f;
    public bool IsBlinking { get; internal set; }
    public float EarPerk { get; internal set; }
    public float TiltAngle { get; internal set; }
    public float SquashX { get; internal set; } = 1f;
    public float SquashY { get; internal set; } = 1f;
    public bool IsDragging { get; internal set; }
    public bool InFlight { get; internal set; }
    internal float FlightAge { get; set; }
    internal float ImpactCooldown { get; set; }

    // A single hit rectangle shared by the desktop and the temporary play surface.
    public System.Windows.Rect HitBounds => new(
        X - ScaledWidth * 0.5 - 6, Y - ScaledHeight - 6, ScaledWidth + 12, ScaledHeight + 12);
    public float WarmGlow { get; internal set; } = 1f;

    // Tree
    public float BaubleSwing { get; internal set; }
    public float BaubleVelocity { get; internal set; }

    // Cabin
    public float FireFlicker { get; internal set; } = 0.85f;
    internal float SmokeEmitTimer { get; set; }
    public SmokePuff[] SmokePuffs { get; } = new SmokePuff[MaxSmokePuffs];
    public int SmokeCount { get; internal set; }

    // Feeder / Robin
    public RobinState RobinState { get; internal set; } = RobinState.Hidden;
    public float RobinStateTimer { get; internal set; } = 1.5f;
    public float RobinX { get; internal set; }
    public float RobinY { get; internal set; }
    public float RobinFacing { get; internal set; } = 1f;
    public float RobinWingPhase { get; internal set; }
    public float RobinPeckPhase { get; internal set; }
    public float RobinChirpTimer { get; internal set; }

    // Fox
    public FoxState FoxState { get; internal set; } = FoxState.Idle;
    public float FoxStateTimer { get; internal set; } = 2.0f;
    internal float PawPrintTimer { get; set; }
    public PawPrint[] PawPrints { get; } = new PawPrint[MaxPawPrints];
    public int PawPrintCount { get; internal set; }

    // SkyTram
    public float WireY { get; internal set; } = 96f;
    public float WireStartX { get; internal set; } = 48f;
    public float WireEndX { get; internal set; } = 800f;
    public float CableDirection { get; internal set; } = 1f;
    public float CableSway { get; internal set; }
    public float CableSwayVel { get; internal set; }
    internal float BellCooldown { get; set; }

    // Giant / GiantPal
    public GiantState GiantState { get; internal set; } = GiantState.Idle;
    public float GiantStateTimer { get; internal set; } = 2.5f;
    public GiantFurStyle GiantFur { get; internal set; } = GiantFurStyle.White;
    public float WavePhase { get; internal set; }
    internal float TossCooldown { get; set; } = 4.5f;
    public Guid? TossTargetId { get; internal set; }
    public bool HasActiveSnowball { get; internal set; }
    public TossedSnowball ActiveSnowball { get; internal set; }
    internal float ZzzEmitTimer { get; set; }
    public ZzzBubble[] ZzzBubbles { get; } = new ZzzBubble[MaxZzzBubbles];
    public int ZzzCount { get; internal set; }

    // Sparkles (shared celebratory feedback)
    public SparkleBurst[] Sparkles { get; } = new SparkleBurst[MaxSparkles];
    public int SparkleCount { get; internal set; }

    // Snowman customization slots
    public int HatStyle => Math.Abs(StyleVariant) % 3;
    public int ScarfStyle => (Math.Abs(StyleVariant) / 3) % 3;
    public int FaceStyle => (Math.Abs(StyleVariant) / 9) % 3;

    // Grounded visual width/height including scale
    public float ScaledWidth => Width * Scale;
    public float ScaledHeight => Height * Scale;

    internal void CopyTo(RuntimeToy target)
    {
        target.Id = Id;
        target.Kind = Kind;
        target.ScreenId = ScreenId;
        target.NormalizedX = NormalizedX;
        target.NormalizedY = NormalizedY;
        target.AnchorBodyId = AnchorBodyId;
        target.IsLit = IsLit;
        target.StyleVariant = StyleVariant;
        target.Scale = Scale;
        target.Width = Width;
        target.Height = Height;
        target.X = X;
        target.Y = Y;
        target.BaseY = BaseY;
        target.VelocityX = VelocityX;
        target.VelocityY = VelocityY;
        target.HopOffset = HopOffset;
        target.Facing = Facing;
        target.Age = Age;
        target.AnimPhase = AnimPhase;
        target.BlinkTimer = BlinkTimer;
        target.IsBlinking = IsBlinking;
        target.EarPerk = EarPerk;
        target.TiltAngle = TiltAngle;
        target.SquashX = SquashX;
        target.SquashY = SquashY;
        target.IsDragging = IsDragging;
        target.InFlight = InFlight;
        target.FlightAge = FlightAge;
        target.ImpactCooldown = ImpactCooldown;
        target.WarmGlow = WarmGlow;
        target.BaubleSwing = BaubleSwing;
        target.BaubleVelocity = BaubleVelocity;
        target.FireFlicker = FireFlicker;
        target.SmokeEmitTimer = SmokeEmitTimer;
        target.SmokeCount = SmokeCount;
        if (SmokeCount > 0) Array.Copy(SmokePuffs, target.SmokePuffs, SmokeCount);

        target.RobinState = RobinState;
        target.RobinStateTimer = RobinStateTimer;
        target.RobinX = RobinX;
        target.RobinY = RobinY;
        target.RobinFacing = RobinFacing;
        target.RobinWingPhase = RobinWingPhase;
        target.RobinPeckPhase = RobinPeckPhase;
        target.RobinChirpTimer = RobinChirpTimer;

        target.FoxState = FoxState;
        target.FoxStateTimer = FoxStateTimer;
        target.PawPrintTimer = PawPrintTimer;
        target.PawPrintCount = PawPrintCount;
        if (PawPrintCount > 0) Array.Copy(PawPrints, target.PawPrints, PawPrintCount);

        target.WireY = WireY;
        target.WireStartX = WireStartX;
        target.WireEndX = WireEndX;
        target.CableDirection = CableDirection;
        target.CableSway = CableSway;
        target.CableSwayVel = CableSwayVel;
        target.BellCooldown = BellCooldown;

        target.GiantState = GiantState;
        target.GiantStateTimer = GiantStateTimer;
        target.GiantFur = GiantFur;
        target.WavePhase = WavePhase;
        target.TossCooldown = TossCooldown;
        target.TossTargetId = TossTargetId;
        target.HasActiveSnowball = HasActiveSnowball;
        target.ActiveSnowball = ActiveSnowball;
        target.ZzzEmitTimer = ZzzEmitTimer;
        target.ZzzCount = ZzzCount;
        if (ZzzCount > 0) Array.Copy(ZzzBubbles, target.ZzzBubbles, ZzzCount);

        target.SparkleCount = SparkleCount;
        if (SparkleCount > 0) Array.Copy(Sparkles, target.Sparkles, SparkleCount);
    }
}
