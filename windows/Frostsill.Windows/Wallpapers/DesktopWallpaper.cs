using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Wallpapers;

internal sealed class WallpaperBackup
{
    public Dictionary<string, string> Monitors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset SavedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

internal readonly record struct WallpaperRestoreResult(int Restored, int Disconnected, int Missing, int Failed);

internal static class DesktopWallpaper
{
    internal const string AllMonitorsKey = "__all__";
    private const int MaxBackupBytes = 64 * 1024;
    private static readonly Guid DesktopWallpaperClass = new("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string DefaultBackupPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Frostsill", "previous-wallpaper.json");

    public static string BackupPathFor(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        return Path.Combine(Path.GetFullPath(dataDirectory), "previous-wallpaper.json");
    }

    public static bool CanRestorePrevious => HasBackup(DefaultBackupPath);

    public static bool CanRestorePreviousFor(string dataDirectory) => HasBackup(BackupPathFor(dataDirectory));

    public static void Set(string path, DesktopScreen? screen) =>
        Set(path, screen, DefaultBackupPath);

    internal static void Set(string path, DesktopScreen? screen, string backupPath)
    {
        var desktop = CreateDesktopWallpaper();
        try
        {
            string? monitor = screen is { } target
                ? ResolveMonitorId(ActiveMonitors(desktop), target) ?? throw new IOException("The selected display is unavailable.")
                : null;
            TrySaveBackupWithCom(desktop, monitor, backupPath);
            desktop.SetWallpaper(monitor, path);
        }
        finally
        {
            Marshal.FinalReleaseComObject(desktop);
        }
    }

    public static string? GetWallpaper(DesktopScreen? screen)
    {
        try
        {
            var desktop = CreateDesktopWallpaper();
            try
            {
                if (screen is { } target)
                {
                    string? monitor = ResolveMonitorId(ActiveMonitors(desktop), target);
                    return monitor is null ? null : SafeGetWallpaper(desktop, monitor);
                }
                return SafeGetWallpaper(desktop, null);
            }
            finally
            {
                Marshal.FinalReleaseComObject(desktop);
            }
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static IReadOnlyList<string?> GetCurrentWallpapers(DesktopScreen? screen)
    {
        try
        {
            var desktop = CreateDesktopWallpaper();
            try
            {
                var monitors = ActiveMonitors(desktop);
                if (screen is { } target)
                {
                    string? monitor = ResolveMonitorId(monitors, target);
                    return monitor is null ? [] : [SafeGetWallpaper(desktop, monitor)];
                }
                if (monitors.Count == 0)
                {
                    string? fallback = SafeGetWallpaper(desktop, null);
                    return fallback is null ? [] : [fallback];
                }
                var paths = new List<string?>(monitors.Count);
                foreach (string monitorId in monitors.Keys)
                    paths.Add(SafeGetWallpaper(desktop, monitorId));
                return paths;
            }
            finally
            {
                Marshal.FinalReleaseComObject(desktop);
            }
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return [];
        }
    }

    private static string? SafeGetWallpaper(IDesktopWallpaper desktop, string? monitorId)
    {
        try { return desktop.GetWallpaper(monitorId); }
        catch (COMException) { return null; }
    }

    public static void SaveBackupIfNeeded(string? monitorId) =>
        SaveBackupIfNeededToPath(monitorId, DefaultBackupPath);

    public static void SaveBackupIfNeeded(string? monitorId, string dataDirectory) =>
        SaveBackupIfNeededToPath(monitorId, BackupPathFor(dataDirectory));

    private static void SaveBackupIfNeededToPath(string? monitorId, string backupPath)
    {
        try
        {
            var desktop = CreateDesktopWallpaper();
            try
            {
                TrySaveBackupWithCom(desktop, monitorId, backupPath);
            }
            finally
            {
                Marshal.FinalReleaseComObject(desktop);
            }
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Best-effort backup must never block caller if COM or disk is unavailable.
        }
    }

    public static bool RestorePrevious(string? monitorId) =>
        RestorePreviousWithCom(monitorId, DefaultBackupPath);

    public static bool RestorePrevious(string? monitorId, string dataDirectory) =>
        RestorePreviousWithCom(monitorId, BackupPathFor(dataDirectory));

    public static bool RestorePreviousForScreen(DesktopScreen? screen) =>
        RestorePreviousForScreen(screen, DefaultBackupPath).Restored > 0;

    internal static WallpaperRestoreResult RestorePreviousForScreen(DesktopScreen? screen, string backupPath) =>
        RestoreWithCom(screen, null, backupPath);

    internal static bool RestorePreviousWithCom(string? monitorId, string backupPath) =>
        RestoreWithCom(null, monitorId, backupPath).Restored > 0;

    private static WallpaperRestoreResult RestoreWithCom(DesktopScreen? screen, string? monitorId, string backupPath)
    {
        var desktop = CreateDesktopWallpaper();
        try
        {
            var monitors = ActiveMonitors(desktop);
            if (screen is { } target)
            {
                monitorId = ResolveMonitorId(monitors, target);
                // Null means all displays to Windows. Never widen a failed single-display lookup.
                if (monitorId is null) return new(0, 1, 0, 0);
            }
            return RestoreAvailable(monitorId, desktop.SetWallpaper, backupPath,
                connected: monitors.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
        }
        finally
        {
            Marshal.FinalReleaseComObject(desktop);
        }
    }

    internal static bool SaveBackupIfNeeded(string? monitorId, Func<string?, string?> getWallpaper, string backupPath)
    {
        var backup = LoadBackupFile(backupPath) ?? new WallpaperBackup();
        string key = monitorId ?? AllMonitorsKey;
        if (backup.Monitors.ContainsKey(key)) return false;

        string? current = getWallpaper(monitorId);
        if (!TryRecordMonitor(backup, monitorId, current)) return false;

        backup.SavedAtUtc = DateTimeOffset.UtcNow;
        SaveBackupFile(backupPath, backup);
        return true;
    }

    internal static bool RestorePrevious(string? monitorId, Action<string?, string> setWallpaper, string backupPath,
        Func<string, bool>? fileExists = null)
    {
        var result = RestoreAvailable(monitorId, setWallpaper, backupPath, fileExists);
        if (result.Restored == 0 && result.Missing > 0)
            throw new IOException("Your previous wallpaper file is no longer available.");
        return result.Restored > 0;
    }

    internal static WallpaperRestoreResult RestoreAvailable(string? monitorId, Action<string?, string> setWallpaper,
        string backupPath, Func<string, bool>? fileExists = null, IReadOnlySet<string>? connected = null)
    {
        var backup = LoadBackupFile(backupPath);
        if (backup is null || backup.Monitors.Count == 0) return default;

        fileExists ??= File.Exists;
        int restored = 0, disconnected = 0, missing = 0, failed = 0;
        var entries = backup.Monitors.ToArray();
        foreach (var (key, path) in entries)
        {
            if (monitorId is not null && !string.Equals(monitorId, key, StringComparison.OrdinalIgnoreCase))
                continue;

            // A legacy global backup must never override separate per-display entries.
            var global = string.Equals(key, AllMonitorsKey, StringComparison.OrdinalIgnoreCase);
            if (global && (monitorId is not null || entries.Length != 1))
                continue;
            if (connected is not null && (global ? connected.Count == 0 : !connected.Contains(key)))
            {
                disconnected++;
                continue;
            }
            // An empty path represents a solid background.
            if (path is null || (path.Length > 0 && !fileExists(path)))
            {
                missing++;
                continue;
            }
            try
            {
                setWallpaper(global ? null : key, path);
            }
            catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                failed++;
                continue;
            }
            backup.Monitors.Remove(key);
            restored++;
        }

        if (restored > 0)
        {
            if (backup.Monitors.Count == 0) DeleteBackupFile(backupPath);
            else SaveBackupFile(backupPath, backup);
        }
        return new(restored, disconnected, missing, failed);
    }

    internal static bool TryRecordMonitor(WallpaperBackup backup, string? monitorId, string? currentPath)
    {
        if (currentPath is null) return false;
        string key = monitorId ?? AllMonitorsKey;
        EnsureCaseInsensitive(backup);
        if (backup.Monitors.ContainsKey(key)) return false;
        backup.Monitors[key] = currentPath;
        return true;
    }

    internal static string SerializeBackup(WallpaperBackup backup)
    {
        EnsureCaseInsensitive(backup);
        return JsonSerializer.Serialize(backup, JsonOptions);
    }

    internal static WallpaperBackup? DeserializeBackup(string json)
    {
        try
        {
            var parsed = JsonSerializer.Deserialize<WallpaperBackup>(json);
            if (parsed is null) return null;
            EnsureCaseInsensitive(parsed);
            return parsed;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static bool HasBackup(string backupPath)
    {
        var backup = LoadBackupFile(backupPath);
        return backup is not null && backup.Monitors.Count > 0;
    }

    internal static WallpaperBackup? LoadBackupFile(string backupPath)
    {
        try
        {
            string? dir = Path.GetDirectoryName(backupPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) &&
                File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))
                return null;

            var file = new FileInfo(backupPath);
            if (!file.Exists || file.Length is <= 0 or > MaxBackupBytes ||
                file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return null;

            string json = File.ReadAllText(backupPath);
            return DeserializeBackup(json);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    internal static void SaveBackupFile(string backupPath, WallpaperBackup backup)
    {
        string? dir = Path.GetDirectoryName(backupPath);
        if (string.IsNullOrEmpty(dir)) return;

        Directory.CreateDirectory(dir);
        if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The wallpaper backup directory is redirected.");

        if (File.Exists(backupPath) && File.GetAttributes(backupPath).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("The wallpaper backup file is redirected.");

        string tempPath = Path.Combine(dir, $"{Guid.NewGuid():N}.tmp");
        try
        {
            var bytes = Encoding.UTF8.GetBytes(SerializeBackup(backup));
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(tempPath, backupPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static void DeleteBackupFile(string backupPath)
    {
        try
        {
            if (File.Exists(backupPath) && !File.GetAttributes(backupPath).HasFlag(FileAttributes.ReparsePoint))
                File.Delete(backupPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void TrySaveBackupWithCom(IDesktopWallpaper desktop, string? monitorId, string backupPath)
    {
        try
        {
            var backup = LoadBackupFile(backupPath) ?? new WallpaperBackup();
            bool changed = false;

            if (monitorId is not null)
            {
                if (!backup.Monitors.ContainsKey(monitorId))
                {
                    changed |= TryRecordMonitor(backup, monitorId, desktop.GetWallpaper(monitorId));
                }
            }
            else
            {
                uint count = desktop.GetMonitorDevicePathCount();
                if (count == 0)
                {
                    changed |= TryRecordMonitor(backup, null, desktop.GetWallpaper(null));
                }
                else
                {
                    for (uint i = 0; i < count; i++)
                    {
                        string path = desktop.GetMonitorDevicePathAt(i);
                        if (!string.IsNullOrEmpty(path) && !backup.Monitors.ContainsKey(path))
                            changed |= TryRecordMonitor(backup, path, desktop.GetWallpaper(path));
                    }
                }
            }

            if (changed)
            {
                backup.SavedAtUtc = DateTimeOffset.UtcNow;
                SaveBackupFile(backupPath, backup);
            }
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException)
        {
            // Keep wallpaper application resilient if a monitor query or backup write fails.
        }
    }

    private static void EnsureCaseInsensitive(WallpaperBackup backup)
    {
        backup.Monitors ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Equals(backup.Monitors.Comparer, StringComparer.OrdinalIgnoreCase))
        {
            backup.Monitors = new Dictionary<string, string>(backup.Monitors, StringComparer.OrdinalIgnoreCase);
        }
    }

    private static IDesktopWallpaper CreateDesktopWallpaper() =>
        (IDesktopWallpaper)Activator.CreateInstance(
            Type.GetTypeFromCLSID(DesktopWallpaperClass, throwOnError: true)!)!;

    private static Dictionary<string, Rect> ActiveMonitors(IDesktopWallpaper desktop)
    {
        var monitors = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);
        uint count = desktop.GetMonitorDevicePathCount();
        for (uint i = 0; i < count; i++)
        {
            try
            {
                var id = desktop.GetMonitorDevicePathAt(i);
                if (string.IsNullOrWhiteSpace(id)) continue;
                var rect = desktop.GetMonitorRECT(id);
                if (rect.Right > rect.Left && rect.Bottom > rect.Top)
                    monitors[id] = rect;
            }
            catch (COMException)
            {
                // A display may disconnect during enumeration. Keep its backup for later.
            }
        }
        return monitors;
    }

    private static string? ResolveMonitorId(Dictionary<string, Rect> monitors, DesktopScreen target)
    {
        string? match = null;
        foreach (var (id, rect) in monitors)
        {
            if (rect.Left != target.Left || rect.Top != target.Top ||
                rect.Right - rect.Left != target.Width || rect.Bottom - rect.Top != target.Height) continue;
            if (match is not null) return null; // Mirrored displays cannot be distinguished by bounds.
            match = id;
        }
        return match;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        Rect GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    }
}
