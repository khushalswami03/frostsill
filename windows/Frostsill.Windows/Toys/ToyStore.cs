using System.Globalization;
using System.Text.Json;
using System.Threading;

namespace Frostsill.Windows.Toys;

/// <summary>
/// Safe JSON persistence for placed desktop toys at %LocalAppData%\Frostsill\toys.json.
/// Guards against reparse points, oversized files, corrupt payloads, and partial writes.
/// </summary>
public sealed class ToyStore
{
    public const int MaxBytes = 256_000;
    public const int MaxToys = 64;
    public const int CurrentVersion = 1;
    private const int LoadRetryCount = 5;
    private const int LoadRetryDelayMs = 100;

    private readonly object unreadableGate = new();
    private bool unreadableOriginal;

    public string FilePath { get; }
    internal bool HasUnreadableOriginal
    {
        get { lock (unreadableGate) return unreadableOriginal; }
    }

    public ToyStore(string? filePath = null)
    {
        FilePath = string.IsNullOrWhiteSpace(filePath)
            ? GetDefaultFilePath()
            : Path.GetFullPath(filePath);
    }

    internal static string GetDefaultFilePath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "Frostsill", "toys.json");
    }

    internal static bool IsReparsePoint(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                return File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return true;
        }
        return false;
    }

    internal static byte[] Serialize(IReadOnlyList<PlacedToy> toys)
    {
        var normalized = new List<PlacedToy>(Math.Min(toys?.Count ?? 0, MaxToys));
        if (toys is not null)
        {
            var seen = new HashSet<Guid>();
            for (var i = 0; i < toys.Count && normalized.Count < MaxToys; i++)
            {
                var item = toys[i];
                if (item is null) continue;
                var clone = item.Clone();
                if (!clone.Normalize()) continue;
                if (!seen.Add(clone.Id)) continue;
                normalized.Add(clone);
            }
        }

        var doc = new ToyDocument
        {
            Version = CurrentVersion,
            Toys = normalized
        };
        return JsonSerializer.SerializeToUtf8Bytes(doc, ToyJson.Options);
    }

    internal static List<PlacedToy> Deserialize(ReadOnlySpan<byte> utf8Json) =>
        Deserialize(utf8Json, out _);

    private static List<PlacedToy> Deserialize(ReadOnlySpan<byte> utf8Json, out bool preserveBackup)
    {
        preserveBackup = false;
        var result = new List<PlacedToy>();
        if (utf8Json.IsEmpty || utf8Json.Length > MaxBytes) return result;

        try
        {
            var doc = JsonSerializer.Deserialize<ToyDocument>(utf8Json, ToyJson.Options);
            if (doc?.Toys is null || doc.Version < 1 || doc.Version > CurrentVersion)
            {
                preserveBackup = true;
                return result;
            }

            var seen = new HashSet<Guid>();
            for (var i = 0; i < doc.Toys.Count && result.Count < MaxToys; i++)
            {
                var item = doc.Toys[i];
                if (item is null) continue;
                var clone = item.Clone();
                if (!clone.Normalize()) continue;
                if (!seen.Add(clone.Id)) continue;
                result.Add(clone);
            }
        }
        catch (JsonException)
        {
            preserveBackup = true;
            return new List<PlacedToy>();
        }

        return result;
    }

    private static void PreserveBackup(string filePath)
    {
        try
        {
            var backupPath = filePath + ".bak";
            if (IsReparsePoint(backupPath) || IsReparsePoint(filePath)) return;
            if (File.Exists(filePath))
                File.Copy(filePath, backupPath, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
    }

    private static bool TryBackupUnreadableFile(string filePath)
    {
        try
        {
            var info = new FileInfo(filePath);
            if (!info.Exists) return true;
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;

            var backupPath = filePath + ".bak";
            if (File.Exists(backupPath))
            {
                var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                backupPath = $"{filePath}.unreadable-{stamp}.bak";
                for (var suffix = 1; File.Exists(backupPath) && suffix < 100; suffix++)
                    backupPath = $"{filePath}.unreadable-{stamp}-{suffix}.bak";
                if (File.Exists(backupPath)) return false;
            }
            if (File.Exists(backupPath) && IsReparsePoint(backupPath)) return false;
            File.Copy(filePath, backupPath, overwrite: false);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
    }

    public List<PlacedToy> Load()
    {
        var markUnreadable = false;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var directory = Path.GetDirectoryName(FilePath);
                if (string.IsNullOrWhiteSpace(directory)) return new List<PlacedToy>();
                if (IsReparsePoint(directory) || IsReparsePoint(FilePath)) return new List<PlacedToy>();

                var info = new FileInfo(FilePath);
                if (!info.Exists)
                {
                    lock (unreadableGate) unreadableOriginal = false;
                    return new List<PlacedToy>();
                }
                if (info.Length > MaxBytes)
                {
                    markUnreadable = true;
                    break;
                }
                if (info.Length <= 0)
                {
                    lock (unreadableGate) unreadableOriginal = false;
                    return new List<PlacedToy>();
                }

                byte[] buffer;
                var total = 0;
                using (var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    buffer = new byte[MaxBytes + 1];
                    while (total < buffer.Length)
                    {
                        var read = stream.Read(buffer, total, buffer.Length - total);
                        if (read == 0) break;
                        total += read;
                    }
                }
                if (total > MaxBytes)
                {
                    markUnreadable = true;
                    break;
                }
                if (total == 0)
                {
                    lock (unreadableGate) unreadableOriginal = false;
                    return new List<PlacedToy>();
                }

                var toys = Deserialize(buffer.AsSpan(0, total), out var preserveBackup);
                if (preserveBackup) PreserveBackup(FilePath);
                lock (unreadableGate) unreadableOriginal = false;
                return toys;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (attempt >= LoadRetryCount)
                {
                    markUnreadable = true;
                    break;
                }
                Thread.Sleep(LoadRetryDelayMs);
            }
            catch (Exception error) when (error is JsonException or NotSupportedException)
            {
                PreserveBackup(FilePath);
                lock (unreadableGate) unreadableOriginal = false;
                return new List<PlacedToy>();
            }
        }
        if (markUnreadable)
        {
            lock (unreadableGate) unreadableOriginal = true;
        }
        return new List<PlacedToy>();
    }

    public bool Save(IReadOnlyList<PlacedToy> toys)
    {
        string? temporary = null;
        try
        {
            var directory = Path.GetDirectoryName(FilePath);
            if (string.IsNullOrWhiteSpace(directory)) return false;
            if (IsReparsePoint(directory)) return false;

            Directory.CreateDirectory(directory);
            if (IsReparsePoint(directory) || IsReparsePoint(FilePath)) return false;

            lock (unreadableGate)
            {
                if (unreadableOriginal)
                {
                    if (!TryBackupUnreadableFile(FilePath))
                        return false;
                    unreadableOriginal = false;
                }
            }

            var payload = Serialize(toys);
            if (payload.Length > MaxBytes) return false;

            temporary = Path.Combine(directory, $".{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(payload, 0, payload.Length);
                stream.Flush(true);
            }

            if (IsReparsePoint(FilePath)) return false;
            File.Move(temporary, FilePath, overwrite: true);
            temporary = null;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return false;
        }
        finally
        {
            if (temporary is not null)
            {
                try
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
