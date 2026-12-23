using System.Text.Json;
using System.Text.Json.Serialization;

namespace Frostsill.Windows.Toys;

public enum ToyKind
{
    Chimes,
    Stove,
    AuroraJar,
    Seal,
    Hedgehog,
    CurlingStone,
    Balloon,
    YarnBall,
    SnowOwl,
    PaperCrane,
    Walrus,
    Puffin,
    Dog,
    Cat,
    Penguin,
    Duck,
    Sheep,
    Snowman,
    Snowball
}

public enum WalrusCoatStyle
{
    Slate,
    Cinnamon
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
    FireStop,
    Bark,
    Meow,
    Honk,
    Quack,
    Baa
}

public enum SealState
{
    Hidden,
    Rising,
    Peek,
    Bark,
    Sinking
}

public enum HedgehogState
{
    Enter,
    Idle,
    Walk,
    Snooze,
    Sniff,
    Hop,
    Roll,
    Curl
}

public enum PairState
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
    bool FloatsHigh = false);

public readonly record struct SteamPuff(
    float X,
    float Y,
    float Radius,
    float Age,
    float Lifetime,
    float DriftX);

public readonly record struct TinyPrint(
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

public readonly record struct TossedFish(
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
    /// <summary>A snowman is built up from snowballs, so he can get taller than any other toy (about 260 DIP).</summary>
    public const float SnowmanMaxScale = 2.85f;
    public const int SnowOwlVariantCount = 27;
    public const int SnowmanVariantCount = 4;

    public Guid Id { get; set; }
    public ToyKind Kind { get; set; }
    public string ScreenId { get; set; } = string.Empty;
    public double NormalizedX { get; set; } = 0.5;
    public double NormalizedY { get; set; } = 1.0;
    public long? AnchorBodyId { get; set; }
    public bool IsLit { get; set; } = true;
    public int StyleVariant { get; set; }
    public float Scale { get; set; } = 1f;

    public static float MaxScaleFor(ToyKind kind) => kind == ToyKind.Snowman ? SnowmanMaxScale : MaxScale;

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
        Scale = Math.Clamp(Scale, MinScale, MaxScaleFor(Kind));
        if (AnchorBodyId is <= 0) AnchorBodyId = null;
        if (StyleVariant < 0 || StyleVariant > 1024) StyleVariant = 0;
        if (Kind == ToyKind.SnowOwl) StyleVariant %= SnowOwlVariantCount;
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
        // A snowman built up past every preset is none of them.
        if (scale > PlacedToy.MaxScale) return scale;
        var dSmall = MathF.Abs(scale - SmallScale);
        var dMedium = MathF.Abs(scale - MediumScale);
        var dLarge = MathF.Abs(scale - LargeScale);
        if (dSmall < dMedium && dSmall < dLarge) return SmallScale;
        if (dLarge < dMedium && dLarge < dSmall) return LargeScale;
        return MediumScale;
    }

    internal static readonly IReadOnlyList<ToyCatalogEntry> All =
    [
        new(ToyKind.Chimes, "Icicle Chimes", "Click to set the icicles ringing", 84, 112),
        new(ToyKind.Stove, "Kettle Stove", "Click to light the stove and boil the kettle", 84, 106),
        new(ToyKind.AuroraJar, "Aurora Jar", "Click to wake or rest the tiny aurora inside", 54, 74),
        new(ToyKind.Seal, "Peekaboo Seal", "Pops up through the ice. Click to say hello", 112, 74),
        new(ToyKind.Hedgehog, "Bobble Hedgehog", "Curls up if startled. Click to make it roll", 76, 54),
        new(ToyKind.CurlingStone, "Curling Stone", "Click to glide, or knock one stone into another", 64, 46),
        new(ToyKind.Balloon, "Drift Balloon", "Floats near the top. Click to fire the burner", 76, 108, FloatsHigh: true),
        new(ToyKind.YarnBall, "Yarn Ball", "Flick to bounce or roll into another toy", 42, 42),
        new(ToyKind.SnowOwl, "Snow Owl", "Click to change its hat, neckwear and eyes", 72, 90),
        new(ToyKind.PaperCrane, "Paper Crane", "Click to flap, or flick for a slow glide", 94, 64),
        new(ToyKind.Walrus, "Walrus", "Waves, naps and tosses fish to a Puffin", 124, 86),
        new(ToyKind.Puffin, "Puffin", "Plays catch with a nearby Walrus", 58, 74),
        new(ToyKind.Dog, "Dog", "Runs to your pointer and fetches yarn. Click to hear it bark", 98, 70),
        new(ToyKind.Cat, "Cat", "Naps, prowls and bats yarn. Click to hear it meow", 90, 68),
        new(ToyKind.Penguin, "Penguin", "Waddles after your pointer. Click to hear it honk", 56, 72),
        new(ToyKind.Duck, "Duck", "Follows along behind you. Click to hear it quack", 66, 56),
        new(ToyKind.Sheep, "Sheep", "Grazes quietly and startles easily. Click to hear it baa", 88, 66),
        new(ToyKind.Snowman, "Snowman", "Put more snowballs on him and he grows. Click to change his outfit", 72, 92),
        new(ToyKind.Snowball, "Snowball", "Throw it, or put it on another one to start a snowman", 34, 34)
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
    public const int MaxSteamPuffs = 16;
    public const int MaxTinyPrints = 24;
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
    public float Alertness { get; internal set; }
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

    // Icicle Chimes
    public float ChimeSwing { get; internal set; }
    public float ChimeVelocity { get; internal set; }

    // Kettle Stove
    public float FireFlicker { get; internal set; } = 0.85f;
    internal float SteamEmitTimer { get; set; }
    public SteamPuff[] SteamPuffs { get; } = new SteamPuff[MaxSteamPuffs];
    public int SteamCount { get; internal set; }

    // Peekaboo Seal: Rise runs from 0 (under the ice) to 1 (fully up)
    public SealState SealState { get; internal set; } = SealState.Hidden;
    public float SealStateTimer { get; internal set; } = 1.2f;
    public float SealRise { get; internal set; }

    // Bobble Hedgehog
    public HedgehogState HedgehogState { get; internal set; } = HedgehogState.Idle;
    public float HedgehogStateTimer { get; internal set; } = 2.0f;
    internal float TinyPrintTimer { get; set; }
    public TinyPrint[] TinyPrints { get; } = new TinyPrint[MaxTinyPrints];
    public int TinyPrintCount { get; internal set; }

    // Rolling hedgehog and spinning curling stone, in radians
    public float RollAngle { get; internal set; }

    // Drift Balloon
    public float FloatY { get; internal set; } = 96f;
    public float DriftDirection { get; internal set; } = 1f;
    public float Sway { get; internal set; }
    public float SwayVelocity { get; internal set; }
    public float Lift { get; internal set; }
    internal float LiftVelocity { get; set; }
    public float Burner { get; internal set; }
    internal float PuffCooldown { get; set; }

    // Paper Crane
    public float FlapStrength { get; internal set; }
    public float FlapPhase { get; internal set; }

    // Walrus / Puffin
    public PairState PairState { get; internal set; } = PairState.Idle;
    public float PairStateTimer { get; internal set; } = 2.5f;
    public WalrusCoatStyle WalrusCoat { get; internal set; } = WalrusCoatStyle.Slate;
    public float WavePhase { get; internal set; }
    internal float TossCooldown { get; set; } = 4.5f;
    public Guid? TossTargetId { get; internal set; }
    public bool HasActiveFish { get; internal set; }
    public TossedFish ActiveFish { get; internal set; }
    internal float ZzzEmitTimer { get; set; }
    public ZzzBubble[] ZzzBubbles { get; } = new ZzzBubble[MaxZzzBubbles];
    public int ZzzCount { get; internal set; }

    // Animals
    public AnimalState AnimalState { get; internal set; } = AnimalState.Stand;
    internal float AnimalTimer { get; set; } = 1.5f;
    internal float PlayCooldown { get; set; }
    /// <summary>Time left in the call it is making.</summary>
    public float VoiceTimer { get; internal set; }
    /// <summary>Whether its mouth is open. The dog barks twice and the duck quacks three times, with gaps between.</summary>
    public bool IsCalling => VoiceTimer > 0f && Kind switch
    {
        ToyKind.Dog => VoiceTimer is > 0.80f or < 0.36f,
        ToyKind.Duck => (0.68f - VoiceTimer) % 0.25f < 0.17f,
        _ => true
    };
    /// <summary>Walking phase in radians, driven by distance so feet do not slide.</summary>
    public float Stride { get; internal set; }
    /// <summary>How far the snow under it holds it above the taskbar or window.</summary>
    public float SnowLift { get; internal set; }

    // Sparkles (shared celebratory feedback)
    public SparkleBurst[] Sparkles { get; } = new SparkleBurst[MaxSparkles];
    public int SparkleCount { get; internal set; }

    // Snowballs: a thrown one bursts on impact, one that was put down can join another
    internal bool Thrown { get; set; }
    /// <summary>It burst or joined a snowman during this frame.</summary>
    internal bool IsGone { get; set; }

    // Snow Owl customization slots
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
        target.Alertness = Alertness;
        target.TiltAngle = TiltAngle;
        target.SquashX = SquashX;
        target.SquashY = SquashY;
        target.IsDragging = IsDragging;
        target.InFlight = InFlight;
        target.FlightAge = FlightAge;
        target.ImpactCooldown = ImpactCooldown;
        target.WarmGlow = WarmGlow;
        target.ChimeSwing = ChimeSwing;
        target.ChimeVelocity = ChimeVelocity;
        target.FireFlicker = FireFlicker;
        target.SteamEmitTimer = SteamEmitTimer;
        target.SteamCount = SteamCount;
        if (SteamCount > 0) Array.Copy(SteamPuffs, target.SteamPuffs, SteamCount);

        target.SealState = SealState;
        target.SealStateTimer = SealStateTimer;
        target.SealRise = SealRise;

        target.HedgehogState = HedgehogState;
        target.HedgehogStateTimer = HedgehogStateTimer;
        target.TinyPrintTimer = TinyPrintTimer;
        target.TinyPrintCount = TinyPrintCount;
        if (TinyPrintCount > 0) Array.Copy(TinyPrints, target.TinyPrints, TinyPrintCount);
        target.RollAngle = RollAngle;

        target.FloatY = FloatY;
        target.DriftDirection = DriftDirection;
        target.Sway = Sway;
        target.SwayVelocity = SwayVelocity;
        target.Lift = Lift;
        target.LiftVelocity = LiftVelocity;
        target.Burner = Burner;
        target.PuffCooldown = PuffCooldown;
        target.FlapStrength = FlapStrength;
        target.FlapPhase = FlapPhase;

        target.PairState = PairState;
        target.PairStateTimer = PairStateTimer;
        target.WalrusCoat = WalrusCoat;
        target.WavePhase = WavePhase;
        target.TossCooldown = TossCooldown;
        target.TossTargetId = TossTargetId;
        target.HasActiveFish = HasActiveFish;
        target.ActiveFish = ActiveFish;
        target.ZzzEmitTimer = ZzzEmitTimer;
        target.ZzzCount = ZzzCount;
        if (ZzzCount > 0) Array.Copy(ZzzBubbles, target.ZzzBubbles, ZzzCount);

        target.AnimalState = AnimalState;
        target.AnimalTimer = AnimalTimer;
        target.PlayCooldown = PlayCooldown;
        target.VoiceTimer = VoiceTimer;
        target.Stride = Stride;
        target.SnowLift = SnowLift;
        target.Thrown = Thrown;
        target.IsGone = IsGone;

        target.SparkleCount = SparkleCount;
        if (SparkleCount > 0) Array.Copy(Sparkles, target.Sparkles, SparkleCount);
    }
}
