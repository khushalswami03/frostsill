using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using Microsoft.Win32;
using Frostsill.Core;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Shell;

internal sealed class WeatherMood
{
    public string Name { get; set; } = "";
    public string Effect { get; set; } = "Snow";
    public string Preset { get; set; } = "Cozy";
    public float WindX { get; set; }
    public float WindY { get; set; }
    public double WeatherOpacity { get; set; } = 0.55;
    public bool SoundEnabled { get; set; } = true;
    public double SoundVolume { get; set; } = 0.45;
}

internal sealed class WeatherSettings
{
    public const int MaxSnowlessApps = 128;
    public const int MaxDisabledDisplays = 16;
    public const int MaxMoods = 20;
    private const int MaxMoodNameLength = 48;
    private const int MaxDisplayIdLength = 256;
    private const int MaxFileBytes = 65_536;
    private const int LoadRetryCount = 5;
    private const int LoadRetryDelayMs = 100;

    private static readonly WeatherMood[] BuiltInMoodItems =
    [
        new()
        {
            Name = "Quiet snow",
            Effect = "Snow",
            Preset = "Light",
            WindX = 0.08f,
            WindY = 0f,
            WeatherOpacity = 0.45,
            SoundEnabled = true,
            SoundVolume = 0.25
        },
        new()
        {
            Name = "Rainy focus",
            Effect = "Rain",
            Preset = "Cozy",
            WindX = -0.18f,
            WindY = 0f,
            WeatherOpacity = 0.55,
            SoundEnabled = true,
            SoundVolume = 0.45
        },
        new()
        {
            Name = "Summer fireflies",
            Effect = "Fireflies",
            Preset = "Cozy",
            WindX = 0.05f,
            WindY = -0.04f,
            WeatherOpacity = 0.65,
            SoundEnabled = true,
            SoundVolume = 0.30
        },
        new()
        {
            Name = "Blizzard",
            Effect = "Snow",
            Preset = "Blizzard",
            WindX = 0.78f,
            WindY = 0.12f,
            WeatherOpacity = 0.75,
            SoundEnabled = true,
            SoundVolume = 0.60
        }
    ];

    public static IReadOnlyList<WeatherMood> BuiltInMoods { get; } = Array.AsReadOnly(BuiltInMoodItems);

    public static readonly string[] ValidEffects =
    [
        "Snow", "Rain", "Storm", "Leaves", "Petals",
        "Fireflies", "Meteors", "Mist", "Cloud", "Clear"
    ];

    public static readonly string[] ValidPresets =
    [
        "Light", "Cozy", "Blizzard"
    ];

    public static readonly string[] ValidGiantFurs =
    [
        "White", "Cocoa"
    ];

    // Existing persisted fields (names & defaults kept 100% backward-compatible).
    public bool Enabled { get; set; } = true;
    public bool SawWalkthrough { get; set; }
    public Snowfall Snowfall { get; set; } = Snowfall.Steady;
    public SnowTool Tool { get; set; } = SnowTool.Glove;
    public float WindX { get; set; }
    public float WindY { get; set; }

    // Expanded weather, display, audio & toy settings.
    public string Effect { get; set; } = "Snow";
    public string Preset { get; set; } = "Cozy";
    public bool OverApps { get; set; } = true;
    public bool PlayOverApps { get; set; }
    public double WeatherOpacity { get; set; } = 0.55;
    public bool BehindWindows { get; set; }
    public bool PilesInFront { get; set; } = true;
    public bool FullscreenSnow { get; set; }
    public bool PointerShakeGlobe { get; set; } = true;
    public bool SavePowerOnBattery { get; set; } = true;
    public int FrameRateLimit { get; set; } = 120;
    public bool TaskbarSnow { get; set; } = true;
    public bool SoundEnabled { get; set; } = true;
    public double SoundVolume { get; set; } = 0.45;
    public bool CheckForUpdates { get; set; } = false;
    public string GiantFur { get; set; } = "White";
    public List<string> SnowlessApps { get; set; } = [];
    public List<string> DisabledDisplays { get; set; } = [];
    public List<WeatherMood> Moods { get; set; } = [];
    public bool PauseHotkeyEnabled { get; set; } = false;

    private string? unreadableOriginalPath;

    [JsonIgnore] internal bool HasUnreadableOriginal => unreadableOriginalPath is not null;
    [JsonIgnore] internal string? PauseHotkeyError { get; set; }

    [JsonIgnore]
    public IReadOnlyList<WeatherMood> AllMoods
    {
        get
        {
            var all = new List<WeatherMood>(BuiltInMoodItems.Length + (Moods?.Count ?? 0));
            all.AddRange(BuiltInMoodItems);
            if (Moods is not null)
                all.AddRange(Moods);
            return all;
        }
    }

    internal event Action? Changed;
    internal void NotifyChanged() => Changed?.Invoke();

    [JsonIgnore] public Vector2 Wind => new(WindX, WindY);
    [JsonIgnore] public DesktopOptions Desktop => new(Enabled, Snowfall, Wind, Tool);

    internal static string IntensityLabel(string effect, WeatherPreset preset) =>
        effect == nameof(WeatherEffect.Snow) ? preset.ToString() :
        preset switch { WeatherPreset.Light => "Light", WeatherPreset.Cozy => "Steady", _ => "Heavy" };

    public void SetWind(Vector2 wind)
    {
        if (!float.IsFinite(wind.LengthSquared())) wind = Vector2.Zero;
        if (wind.LengthSquared() > 1) wind = Vector2.Normalize(wind);
        WindX = wind.X;
        WindY = wind.Y;
    }

    public void Normalize()
    {
        WeatherOpacity = double.IsFinite(WeatherOpacity) ? Math.Clamp(WeatherOpacity, 0.15, 1.0) : 0.55;
        if (FrameRateLimit is not (30 or 60 or 120)) FrameRateLimit = 120;
        if (!Enum.IsDefined(Snowfall)) Snowfall = Snowfall.Steady;
        if (!Enum.IsDefined(Tool)) Tool = SnowTool.Glove;

        var wind = Wind;
        if (!float.IsFinite(wind.LengthSquared())) wind = Vector2.Zero;
        if (wind.LengthSquared() > 1) wind = Vector2.Normalize(wind);
        WindX = wind.X;
        WindY = wind.Y;

        Effect = NormalizeChoice(Effect, ValidEffects, "Snow");
        Preset = NormalizeChoice(Preset, ValidPresets, "Cozy");
        GiantFur = NormalizeChoice(GiantFur, ValidGiantFurs, "White");
        SoundVolume = double.IsFinite(SoundVolume) ? Math.Clamp(SoundVolume, 0.0, 1.0) : 0.45;

        var normalizedApps = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (SnowlessApps is not null)
        {
            foreach (var raw in SnowlessApps)
            {
                if (normalizedApps.Count >= MaxSnowlessApps) break;
                string app = NormalizeProcessName(raw);
                if (app.Length == 0 || !seen.Add(app)) continue;
                normalizedApps.Add(app);
            }
        }
        SnowlessApps = normalizedApps;

        var normalizedDisplays = new List<string>();
        var seenDisplays = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (DisabledDisplays is not null)
        {
            foreach (var raw in DisabledDisplays)
            {
                if (normalizedDisplays.Count >= MaxDisabledDisplays) break;
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string trimmed = raw.Trim();
                if (trimmed.Length == 0 || trimmed.Length > MaxDisplayIdLength || trimmed.Any(char.IsControl)) continue;
                if (!seenDisplays.Add(trimmed)) continue;
                normalizedDisplays.Add(trimmed);
            }
        }
        DisabledDisplays = normalizedDisplays;

        var normalizedMoods = new List<WeatherMood>();
        var seenMoods = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Moods is not null)
        {
            foreach (var raw in Moods)
            {
                if (normalizedMoods.Count >= MaxMoods) break;
                if (raw is null) continue;
                var normalized = NormalizeMood(raw);
                if (normalized is null) continue;
                if (IsBuiltInMoodName(normalized.Name)) continue;
                if (!seenMoods.Add(normalized.Name)) continue;
                normalizedMoods.Add(normalized);
            }
        }
        Moods = normalizedMoods;
    }

    public void ApplyMood(WeatherMood mood)
    {
        if (mood is null) return;
        Effect = NormalizeChoice(mood.Effect, ValidEffects, "Snow");
        Preset = NormalizeChoice(mood.Preset, ValidPresets, "Cozy");
        if (Enum.TryParse<WeatherPreset>(Preset, true, out var parsedPreset))
            Snowfall = WeatherEngine.ToSnowfall(parsedPreset);
        SetWind(new Vector2(mood.WindX, mood.WindY));
        WeatherOpacity = double.IsFinite(mood.WeatherOpacity) ? Math.Clamp(mood.WeatherOpacity, 0.15, 1.0) : 0.55;
        // Moods must never unmute sound that the user turned off, either with the switch or by setting the volume to 0.
        if (SoundVolume != 0)
            SoundVolume = double.IsFinite(mood.SoundVolume) ? Math.Clamp(mood.SoundVolume, 0.0, 1.0) : 0.45;
        SoundEnabled = SoundEnabled && mood.SoundEnabled;
    }

    public WeatherMood CaptureMood(string name) => new()
    {
        Name = NormalizeMoodName(name),
        Effect = NormalizeChoice(Effect, ValidEffects, "Snow"),
        Preset = NormalizeChoice(Preset, ValidPresets, "Cozy"),
        WindX = Wind.X,
        WindY = Wind.Y,
        WeatherOpacity = double.IsFinite(WeatherOpacity) ? Math.Clamp(WeatherOpacity, 0.15, 1.0) : 0.55,
        SoundEnabled = SoundEnabled,
        SoundVolume = double.IsFinite(SoundVolume) ? Math.Clamp(SoundVolume, 0.0, 1.0) : 0.45
    };

    public bool SaveMood(WeatherMood mood)
    {
        if (mood is null) return false;
        var normalized = NormalizeMood(mood);
        if (normalized is null || IsBuiltInMoodName(normalized.Name)) return false;

        Moods ??= [];
        for (var i = 0; i < Moods.Count; i++)
        {
            if (Moods[i] is not null && string.Equals(Moods[i].Name?.Trim(), normalized.Name, StringComparison.OrdinalIgnoreCase))
            {
                Moods[i] = normalized;
                return true;
            }
        }
        if (Moods.Count >= MaxMoods) return false;
        Moods.Add(normalized);
        return true;
    }

    public bool RemoveMood(string name)
    {
        var clean = NormalizeMoodName(name);
        if (clean.Length == 0 || Moods is null) return false;
        return Moods.RemoveAll(m => m is not null && string.Equals(m.Name?.Trim(), clean, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    internal static bool IsBuiltInMoodName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        foreach (var builtIn in BuiltInMoodItems)
        {
            if (string.Equals(builtIn.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string NormalizeMoodName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var trimmed = name.Trim();
        if (trimmed.Any(char.IsControl)) return string.Empty;
        return trimmed.Length > MaxMoodNameLength ? trimmed[..MaxMoodNameLength].Trim() : trimmed;
    }

    private static WeatherMood? NormalizeMood(WeatherMood mood)
    {
        var name = NormalizeMoodName(mood.Name);
        if (name.Length == 0) return null;
        var wind = new Vector2(mood.WindX, mood.WindY);
        if (!float.IsFinite(wind.LengthSquared())) wind = Vector2.Zero;
        if (wind.LengthSquared() > 1f) wind = Vector2.Normalize(wind);
        return new WeatherMood
        {
            Name = name,
            Effect = NormalizeChoice(mood.Effect, ValidEffects, "Snow"),
            Preset = NormalizeChoice(mood.Preset, ValidPresets, "Cozy"),
            WindX = wind.X,
            WindY = wind.Y,
            WeatherOpacity = double.IsFinite(mood.WeatherOpacity) ? Math.Clamp(mood.WeatherOpacity, 0.15, 1.0) : 0.55,
            SoundEnabled = mood.SoundEnabled,
            SoundVolume = double.IsFinite(mood.SoundVolume) ? Math.Clamp(mood.SoundVolume, 0.0, 1.0) : 0.45
        };
    }

    public static string NormalizeProcessName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        string trimmed = name.Trim().Trim('"', '\'');
        if (trimmed.Length == 0 || trimmed.Any(char.IsControl)) return string.Empty;

        string fileName;
        try { fileName = Path.GetFileName(trimmed); }
        catch (ArgumentException) { return string.Empty; }

        if (fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            fileName = fileName[..^4];
        fileName = fileName.Trim().ToLowerInvariant();
        if (fileName.Length is 0 or > 128) return string.Empty;
        return fileName.Any(char.IsControl) ? string.Empty : fileName;
    }

    private static string NormalizeChoice(string? value, string[] allowed, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        string trimmed = value.Trim();
        foreach (var candidate in allowed)
        {
            if (string.Equals(trimmed, candidate, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }
        return fallback;
    }

    public static WeatherSettings Load(string directory)
    {
        var path = Path.Combine(directory, "settings.json");
        var unreadableOriginal = false;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (Directory.Exists(directory) && File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                    return new WeatherSettings();
                var file = new FileInfo(path);
                if (!file.Exists) return new WeatherSettings();
                if (file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return new WeatherSettings();
                if (file.Length > MaxFileBytes)
                {
                    unreadableOriginal = true;
                    break;
                }
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var settings = JsonSerializer.Deserialize<WeatherSettings>(stream);
                if (settings is not null)
                {
                    settings.Normalize();
                    return settings;
                }
                BackupCorruptSettings(path);
                break;
            }
            catch (JsonException)
            {
                if (!BackupCorruptSettings(path))
                    unreadableOriginal = true;
                break;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt >= LoadRetryCount)
                {
                    unreadableOriginal = true;
                    break;
                }
                Thread.Sleep(LoadRetryDelayMs);
            }
        }
        var fallback = new WeatherSettings();
        if (unreadableOriginal)
            fallback.unreadableOriginalPath = Path.GetFullPath(path);
        return fallback;
    }

    private static bool BackupCorruptSettings(string path)
    {
        try
        {
            if (File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            {
                File.Copy(path, path + ".bak", overwrite: true);
                return true;
            }
            return !File.Exists(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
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
            File.Copy(path, backupPath, overwrite: false);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    public void Save(string directory)
    {
        Normalize();
        try
        {
            Directory.CreateDirectory(directory);
            if (File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)) return;
            var targetPath = Path.GetFullPath(Path.Combine(directory, "settings.json"));
            if (unreadableOriginalPath is not null &&
                string.Equals(unreadableOriginalPath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                if (!TryBackupUnreadableFile(targetPath))
                    return;
                unreadableOriginalPath = null;
            }
            var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
                {
                    JsonSerializer.Serialize(stream, this);
                    stream.Flush(true);
                }
                File.Move(temporary, targetPath, true);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

internal enum LaunchAtLoginStatus { Off, ThisCopy, OtherCopy, MissingFile }

internal readonly record struct LaunchAtLoginState(LaunchAtLoginStatus Status, string? RegisteredPath);

/// <summary>
/// Manages HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Frostsill strictly on explicit user action.
/// </summary>
internal static class LaunchAtLogin
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Frostsill";

    public static string FormatCommandLine(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            throw new ArgumentException("Executable path is required.", nameof(exePath));
        string clean = exePath.Trim().Trim('"');
        if (clean.Length == 0 || clean.Contains('"') || clean.Any(char.IsControl))
            throw new ArgumentException("Executable path contains invalid characters.", nameof(exePath));
        return $"\"{clean}\"";
    }

    internal static string ExtractExecutablePath(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine)) return string.Empty;
        string trimmed = commandLine.Trim();
        if (trimmed.StartsWith('"'))
        {
            int closing = trimmed.IndexOf('"', 1);
            return closing > 1 ? trimmed[1..closing].Trim() : string.Empty;
        }
        if (File.Exists(trimmed)) return trimmed;
        int space = trimmed.IndexOf(' ');
        return (space > 0 ? trimmed[..space] : trimmed).Trim();
    }

    internal static LaunchAtLoginState Evaluate(string? registryValue, string runningPath, Func<string, bool> fileExists)
    {
        if (string.IsNullOrWhiteSpace(registryValue))
            return new LaunchAtLoginState(LaunchAtLoginStatus.Off, null);

        string exePath = ExtractExecutablePath(registryValue);
        if (exePath.Length == 0 || exePath.Any(char.IsControl))
            return new LaunchAtLoginState(LaunchAtLoginStatus.Off, null);

        string fullRegistered;
        try { fullRegistered = Path.GetFullPath(exePath); }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return new LaunchAtLoginState(LaunchAtLoginStatus.MissingFile, exePath);
        }

        if (!fileExists(fullRegistered))
            return new LaunchAtLoginState(LaunchAtLoginStatus.MissingFile, fullRegistered);

        if (!string.IsNullOrWhiteSpace(runningPath))
        {
            try
            {
                string fullRunning = Path.GetFullPath(runningPath);
                if (string.Equals(fullRegistered, fullRunning, StringComparison.OrdinalIgnoreCase))
                    return new LaunchAtLoginState(LaunchAtLoginStatus.ThisCopy, fullRegistered);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
            {
            }
        }

        return new LaunchAtLoginState(LaunchAtLoginStatus.OtherCopy, fullRegistered);
    }

    internal static LaunchAtLoginState GetState(string? runningPath = null)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var value = key?.GetValue(ValueName) as string;
            return Evaluate(value, runningPath ?? Environment.ProcessPath ?? string.Empty, File.Exists);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or IOException or System.Security.SecurityException or ArgumentException)
        {
            return new LaunchAtLoginState(LaunchAtLoginStatus.Off, null);
        }
    }

    public static bool IsLaunchAtLoginEnabled() => GetState().Status == LaunchAtLoginStatus.ThisCopy;

    public static void SetLaunchAtLogin(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        if (key is null) return;
        if (enabled)
        {
            key.SetValue(ValueName, FormatCommandLine(exePath), RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }
}
