using System.Diagnostics;
using System.Text;

namespace Frostsill.Windows.Shell;

internal static class CrashLog
{
    internal const int MaxLogBytes = 256 * 1024;
    private const int MaxEntryChars = 32 * 1024;
    private static readonly object Sync = new();
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static string? logsDirectory;
    private static string? logPath;
    private static string? backupPath;
    private static string? crashFlagPath;

    internal static string? LogsDirectory
    {
        get { lock (Sync) return logsDirectory; }
    }

    internal static string? LogFilePath
    {
        get { lock (Sync) return logPath; }
    }

    internal static string? CrashFlagPath
    {
        get { lock (Sync) return crashFlagPath; }
    }

    public static void Initialize(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) return;
        try
        {
            var logsDir = Path.Combine(dataDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            if (File.GetAttributes(logsDir).HasFlag(FileAttributes.ReparsePoint)) return;

            lock (Sync)
            {
                logsDirectory = logsDir;
                logPath = Path.Combine(logsDir, "frostsill.log");
                backupPath = Path.Combine(logsDir, "frostsill.1.log");
                crashFlagPath = Path.Combine(logsDir, "crash-pending.flag");
            }
        }
        catch (Exception)
        {
            // Crash logging must never throw.
        }
    }

    internal static void LogCrash(string context, Exception error)
    {
        Log(context, error);
        WriteCrashFlag();
    }

    internal static void WriteCrashFlag()
    {
        try
        {
            lock (Sync)
            {
                var flag = crashFlagPath;
                var dir = logsDirectory;
                if (string.IsNullOrEmpty(flag) || string.IsNullOrEmpty(dir)) return;
                Directory.CreateDirectory(dir);
                if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) return;
                if (File.Exists(flag) && File.GetAttributes(flag).HasFlag(FileAttributes.ReparsePoint)) return;
                File.WriteAllText(flag, DateTimeOffset.UtcNow.ToString("O"), Utf8NoBom);
            }
        }
        catch (Exception)
        {
            // Crash logging must never throw.
        }
    }

    internal static bool ConsumeCrashFlag()
    {
        try
        {
            lock (Sync)
            {
                var flag = crashFlagPath;
                if (string.IsNullOrEmpty(flag) || !File.Exists(flag)) return false;
                if (File.GetAttributes(flag).HasFlag(FileAttributes.ReparsePoint)) return false;
                File.Delete(flag);
                return true;
            }
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static bool OpenLogsFolder(out string? errorMessage)
    {
        errorMessage = null;
        try
        {
            var dir = LogsDirectory;
            if (string.IsNullOrWhiteSpace(dir))
            {
                dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Frostsill",
                    "logs");
            }
            Directory.CreateDirectory(dir);
            if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))
            {
                errorMessage = "The logs folder cannot be a link.";
                return false;
            }
            Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            errorMessage = "Could not open the logs folder.";
            return false;
        }
    }

    public static void Log(string context, Exception error)
    {
        try
        {
            string? path;
            string? backup;
            lock (Sync)
            {
                path = logPath;
                backup = backupPath;
                if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(backup)) return;

                var logsDir = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(logsDir)) return;
                Directory.CreateDirectory(logsDir);
                if (File.GetAttributes(logsDir).HasFlag(FileAttributes.ReparsePoint)) return;

                var safeContext = string.IsNullOrWhiteSpace(context) ? "Unhandled" : context.Trim();
                var detail = error?.ToString() ?? "Unknown exception";
                var entry = $"[{DateTimeOffset.UtcNow:O}] [{safeContext}] {detail}{Environment.NewLine}{Environment.NewLine}";
                if (entry.Length > MaxEntryChars)
                    entry = entry[..MaxEntryChars] + "...(truncated)" + Environment.NewLine + Environment.NewLine;

                var entryBytes = Utf8NoBom.GetBytes(entry);
                if (entryBytes.Length > MaxLogBytes)
                    Array.Resize(ref entryBytes, MaxLogBytes);

                var info = new FileInfo(path);
                if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
                if (info.Exists && info.Length + entryBytes.Length > MaxLogBytes)
                {
                    if (File.Exists(backup) && File.GetAttributes(backup).HasFlag(FileAttributes.ReparsePoint))
                        return;
                    File.Move(path, backup, overwrite: true);
                }

                using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                stream.Write(entryBytes, 0, entryBytes.Length);
                stream.Flush(flushToDisk: true);
            }
        }
        catch (Exception)
        {
            // Crash logging must never throw.
        }
    }
}
