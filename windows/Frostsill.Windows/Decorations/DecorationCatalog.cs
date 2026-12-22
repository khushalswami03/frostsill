using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Decorations;

public sealed class DecorationCatalog
{
    private readonly record struct PresetProp(string Id, double Scale = 1.0);
    private readonly record struct PresetLight(LightPalette Palette, double Slack, double[] Anchors);

    private static readonly PresetProp[][] PresetSpecs =
    [
        [],
        [
            new("Red present", 1.0),
            new("Candle lantern", 1.0),
            new("Decorated fir", 1.22),
            new("Blue present", 1.0),
            new("Candy cane", 0.98)
        ],
        [
            new("Snowy park bench", 1.0),
            new("Corner streetlamp", 1.12),
            new("Holiday brownstone", 1.20),
            new("Holiday mailbox", 1.0),
            new("Red fire hydrant", 1.0)
        ],
        [
            new("Wooden sled", 1.0),
            new("Frosted pine", 1.10),
            new("Alpine chalet", 1.22),
            new("Snowman", 1.0),
            new("Potted evergreen", 1.0)
        ],
        [
            new("Cocoa chalkboard", 1.0),
            new("Candle lantern", 1.0),
            new("Cocoa stall", 1.20),
            new("Cocoa supplies", 1.0),
            new("Gingerbread friend", 1.0)
        ]
    ];

    private static readonly PresetLight?[] PresetLights =
    [
        null,
        new(LightPalette.Classic, 0.075, [0.0, 0.33, 0.67, 1.0]),
        new(LightPalette.WarmWhite, 0.065, [0.0, 0.5, 1.0]),
        new(LightPalette.Frost, 0.06, [0.0, 0.33, 0.67, 1.0]),
        new(LightPalette.Peppermint, 0.08, [0.0, 0.25, 0.5, 0.75, 1.0])
    ];
    private readonly Dictionary<string, BitmapSource> images;
    private readonly Dictionary<string, DecorationPiece> piecesById;
    private readonly Dictionary<string, IReadOnlyList<(int X, int Y, int Width, int Height)>> colliderCache = new(StringComparer.Ordinal);

    public IReadOnlyList<DecorationPiece> Pieces { get; }
    public IReadOnlySet<string> Ids { get; }

    public DecorationCatalog()
    {
        var jsonUri = new Uri("pack://application:,,,/Frostsill;component/Decorations/Assets/catalog.json", UriKind.Absolute);
        var info = Application.GetResourceStream(jsonUri)
                   ?? throw new InvalidOperationException("The decoration catalog resource is missing.");
        using var stream = info.Stream;
        var entries = JsonSerializer.Deserialize<List<DecorationPiece>>(stream, DecorationJson.Options)
                      ?? throw new InvalidDataException("The decoration catalog is empty.");
        if (entries.Count > 64 || entries.Any(entry => entry.Width is < 1 or > 256 || entry.Height is < 1 or > 256))
            throw new InvalidDataException("The decoration catalog exceeds its resource limits.");
        Pieces = entries;
        Ids = entries.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        piecesById = entries.ToDictionary(item => item.Id, StringComparer.Ordinal);
        images = new Dictionary<string, BitmapSource>(StringComparer.Ordinal);
        foreach (var piece in entries)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri($"pack://application:,,,/Frostsill;component/Decorations/Assets/{piece.Id}.png", UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            images.Add(piece.Id, bitmap);
            colliderCache.Add(piece.Id, CalculateColliderBands(bitmap));
        }
    }

    public BitmapSource Image(string id) => images.TryGetValue(id, out var image)
        ? image
        : throw new KeyNotFoundException("Unknown decoration asset.");

    public IReadOnlyList<DecorationPiece> ForPreset(DecorationPreset preset)
    {
        var index = (int)preset;
        return index is >= 0 and < 5
            ? PresetSpecs[index].Select(entry => Find(entry.Id)).Where(piece => piece is not null).Cast<DecorationPiece>().ToList()
            : [];
    }

    public DecorationPiece? Find(string id) => piecesById.GetValueOrDefault(id);

    public IReadOnlyList<(int X, int Y, int Width, int Height)> ColliderBands(string id) =>
        colliderCache.GetValueOrDefault(id) ?? [];

    internal static IReadOnlyList<(int X, int Y, int Width, int Height)> CalculateColliderBands(BitmapSource bitmap)
    {
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
        var width = converted.PixelWidth;
        var height = converted.PixelHeight;
        if (width <= 0 || height <= 0) return [];
        var pixels = new byte[width * height * 4];
        converted.CopyPixels(pixels, width * 4, 0);
        return CalculateColliderBands(pixels, width, height);
    }

    internal static IReadOnlyList<(int X, int Y, int Width, int Height)> CalculateColliderBands(
        ReadOnlySpan<byte> pbgraPixels, int width, int height)
    {
        if (width <= 0 || height <= 0 || pbgraPixels.Length < width * height * 4) return [];
        var tops = new int[width];
        Array.Fill(tops, height);
        var bottoms = new int[width];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            if (pbgraPixels[(y * width + x) * 4 + 3] == 0) continue;
            tops[x] = Math.Min(tops[x], y);
            bottoms[x] = y + 1;
        }
        return AggregateColliderBands(tops, bottoms, width, height);
    }

    internal static IReadOnlyList<(int X, int Y, int Width, int Height)> AggregateColliderBands(
        ReadOnlySpan<int> tops, ReadOnlySpan<int> bottoms, int width, int height)
    {
        if (width <= 0 || height <= 0 || tops.Length < width || bottoms.Length < width) return [];
        var bands = new List<(int X, int Y, int Width, int Height)>();
        var bandCount = Math.Min(6, Math.Max(1, width / 4));
        for (var band = 0; band < bandCount; band++)
        {
            var left = width * band / bandCount;
            var right = width * (band + 1) / bandCount;
            var x = left;
            while (x < right)
            {
                // Skip empty interior columns rather than letting them drop the whole band.
                while (x < right && (tops[x] >= height || bottoms[x] <= 0)) x++;
                if (x >= right) break;
                var spanStart = x;
                var top = tops[x];
                var bottom = bottoms[x];
                x++;
                while (x < right && tops[x] < height && bottoms[x] > 0)
                {
                    top = Math.Max(top, tops[x]);
                    bottom = Math.Min(bottom, bottoms[x]);
                    x++;
                }
                if (bottom > top) bands.Add((spanStart, top, x - spanStart, bottom - top));
            }
        }
        return bands.OrderByDescending(band => band.Width).ThenBy(band => band.Y).ToList();
    }

    public DecorationScene CreatePreset(DecorationPreset preset, DesktopScreen screen, IReadOnlyList<Frostsill.Core.Body> bodies)
    {
        var index = (int)preset;
        if (index is <= 0 or >= 5) return DecorationScene.Empty;
        var entries = PresetSpecs[index]
            .Select(entry => (Spec: entry, Piece: Find(entry.Id)))
            .Where(item => item.Piece is not null)
            .Select(item => (item.Spec, Piece: item.Piece!))
            .ToList();
        var taskbarAtBottom = DecorationPlacement.BottomTaskbar(bodies).HasValue;
        var support = taskbarAtBottom ? DecorationSupport.TaskbarTop : DecorationSupport.DesktopEdge;
        var rail = DecorationPlacement.RailFor(support, screen, bodies);
        const double gap = 16.0;
        var dipWidth = Math.Max(1, DecorationService.DipWidth(screen));
        var nativeWidth = entries.Sum(item => item.Piece.Width * DecorationPlacement.PixelScale(screen, item.Spec.Scale))
            + Math.Max(0, entries.Count - 1) * gap;
        var left = rail.Left + Math.Max(0, (rail.Right - rail.Left - nativeWidth) / 2);
        var props = new List<PlacedDecoration>(entries.Count);
        foreach (var (spec, piece) in entries)
        {
            var size = piece.Width * DecorationPlacement.PixelScale(screen, spec.Scale);
            var prop = new PlacedDecoration(Guid.NewGuid(), piece.Id,
                Math.Clamp((left + size / 2) / dipWidth, 0, 1),
                Scale: spec.Scale, Pushes: piece.PushesByDefault, Support: support);
            var frame = DecorationPlacement.Frame(prop, piece, screen, bodies);
            props.Add(prop with { X = frame.CenterX / dipWidth });
            left += size + gap;
        }
        var lights = new List<HangingLight>();
        if (PresetLights[index] is { } lightSpec)
        {
            var anchors = lightSpec.Anchors
                .Select(x => new LightAnchor(x, 0.004, null, AnchorEdge.Top, x, false))
                .ToList();
            lights.Add(new HangingLight(PresetLightId(preset), anchors, lightSpec.Palette, lightSpec.Slack));
        }
        return new DecorationScene(props, lights);
    }

    internal static Guid PresetLightId(DecorationPreset preset) =>
        new((int)preset, 0x534E, 0x4F57, 0x4C, 0x49, 0x47, 0x48, 0x54, 0x00, 0x00, (byte)preset);

}
