using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;

internal static class AudioShellFixChecks
{
    public static void Run()
    {
        Check("SoundEngine clears mixerThread in finally and keeps wait handles when stalled", TestSoundEngineRecoveryAndDisposeSafety);
        Check("CrashLog writes UTF-8 entries and rotates at 256 KB", TestCrashLogWriteAndRotate);
        Check("PackageUpdater parses 3-part and 4-part release versions safely", TestPackageUpdaterVersions);
        Check("TrayPopover sets TabIndex order so scrollViewer precedes footer", TestTrayPopoverTabOrder);
        Check("WindPad.DescribeWind adapts high-speed wording to WeatherEffect", TestWindPadDescribeWind);
        Check("WeatherSettings backs up corrupt JSON and defaults CheckForUpdates to false", TestWeatherSettingsAndLaunchAtLogin);
        Check("AppTheme computes High Contrast luminance, TextSecondary, and COLORREF", TestAppThemeHelpers);
    }

    private static void Check(string name, Action test)
    {
        test();
        Console.WriteLine($"PASS {name}");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void TestSoundEngineRecoveryAndDisposeSafety()
    {
        const BindingFlags instanceFlags = BindingFlags.NonPublic | BindingFlags.Instance;
        const BindingFlags staticFlags = BindingFlags.NonPublic | BindingFlags.Static;

        // 1. MixerLoop finally clears mixerThread when exiting.
        using (var engine = new SoundEngine())
        {
            var threadField = typeof(SoundEngine).GetField("mixerThread", instanceFlags)!;
            var stopField = typeof(SoundEngine).GetField("stop", instanceFlags)!;
            var loopMethod = typeof(SoundEngine).GetMethod("MixerLoop", instanceFlags)!;

            var stopEvent = (ManualResetEventSlim)stopField.GetValue(engine)!;
            stopEvent.Set();
            threadField.SetValue(engine, Thread.CurrentThread);
            loopMethod.Invoke(engine, null);
            Assert(threadField.GetValue(engine) is null, "MixerLoop finally must clear mixerThread.");
        }

        // 2. Dispose disposes wake/stop when no mixer thread is running.
        {
            var engine = new SoundEngine();
            var wakeEvent = (ManualResetEventSlim)typeof(SoundEngine).GetField("wake", instanceFlags)!.GetValue(engine)!;
            var stopEvent = (ManualResetEventSlim)typeof(SoundEngine).GetField("stop", instanceFlags)!.GetValue(engine)!;
            engine.Dispose();
            bool wakeDisposed = false;
            bool stopDisposed = false;
            try { _ = wakeEvent.Wait(0); } catch (ObjectDisposedException) { wakeDisposed = true; }
            try { _ = stopEvent.Wait(0); } catch (ObjectDisposedException) { stopDisposed = true; }
            Assert(wakeDisposed && stopDisposed, "Dispose must dispose wait handles when no mixer thread is alive.");
        }

        // 3. Dispose leaves wake/stop alive when mixerThread fails to join within 2s.
        {
            var engine = new SoundEngine();
            var threadField = typeof(SoundEngine).GetField("mixerThread", instanceFlags)!;
            var wakeEvent = (ManualResetEventSlim)typeof(SoundEngine).GetField("wake", instanceFlags)!.GetValue(engine)!;
            var stopEvent = (ManualResetEventSlim)typeof(SoundEngine).GetField("stop", instanceFlags)!.GetValue(engine)!;

            using var release = new ManualResetEventSlim(false);
            var stalled = new Thread(() => release.Wait(5000)) { IsBackground = true, Name = "StalledMixerTest" };
            stalled.Start();
            try
            {
                threadField.SetValue(engine, stalled);
                engine.Dispose();
                Assert(stopEvent.IsSet, "Dispose must set stop event.");
                Assert(wakeEvent.Wait(0), "wake must remain set and undisposed when mixer thread does not exit.");
            }
            finally
            {
                release.Set();
                stalled.Join(2000);
            }
        }

        // 4. WaveBuffer.IsDone honors WHDR_DONE and WHDR_PREPARED flags safely.
        {
            var waveBufferType = typeof(SoundEngine).GetNestedType("WaveBuffer", BindingFlags.NonPublic)!;
            var headerFlagsOffset = (int)typeof(SoundEngine).GetField("HeaderFlagsOffset", staticFlags)!.GetValue(null)!;
            using var buffer = (IDisposable)Activator.CreateInstance(waveBufferType, 16)!;
            var preparedProp = waveBufferType.GetProperty("Prepared")!;
            var headerPtrProp = waveBufferType.GetProperty("HeaderPtr")!;
            var isDoneMethod = waveBufferType.GetMethod("IsDone")!;

            Assert((bool)isDoneMethod.Invoke(buffer, null)!, "Unprepared WaveBuffer must report IsDone() == true.");
            var headerPtr = (IntPtr)headerPtrProp.GetValue(buffer)!;
            Marshal.WriteInt32(headerPtr, headerFlagsOffset, 0x00000002); // WHDR_PREPARED only
            preparedProp.SetValue(buffer, true);
            Assert(!(bool)isDoneMethod.Invoke(buffer, null)!, "Prepared WaveBuffer without WHDR_DONE must report IsDone() == false.");
            Marshal.WriteInt32(headerPtr, headerFlagsOffset, 0x00000003); // WHDR_DONE | WHDR_PREPARED
            Assert((bool)isDoneMethod.Invoke(buffer, null)!, "Prepared WaveBuffer with WHDR_DONE must report IsDone() == true.");
        }
    }

    private static void TestCrashLogWriteAndRotate()
    {
        var tempDir = Directory.CreateTempSubdirectory("frostsill-crashlog-").FullName;
        try
        {
            CrashLog.Initialize("");
            CrashLog.Log("", null!);

            CrashLog.Initialize(tempDir);
            var logPath = Path.Combine(tempDir, "logs", "frostsill.log");
            var backupPath = Path.Combine(tempDir, "logs", "frostsill.1.log");
            Assert(string.Equals(CrashLog.LogFilePath, logPath, StringComparison.OrdinalIgnoreCase),
                "CrashLog.LogFilePath must point to <dataDirectory>\\logs\\frostsill.log.");

            CrashLog.Log("TestContext", new InvalidOperationException("Boom crash message"));
            Assert(File.Exists(logPath), "CrashLog must create frostsill.log.");
            var initialText = File.ReadAllText(logPath);
            Assert(initialText.Contains("TestContext", StringComparison.Ordinal) &&
                   initialText.Contains("Boom crash message", StringComparison.Ordinal),
                "CrashLog entry must contain context and exception details.");

            var payload = new string('X', 12 * 1024);
            for (int i = 0; i < 28; i++)
                CrashLog.Log($"Rotate{i}", new Exception(payload));

            Assert(File.Exists(backupPath), "CrashLog must rotate to frostsill.1.log after exceeding 256 KB.");
            var currentSize = new FileInfo(logPath).Length;
            var backupSize = new FileInfo(backupPath).Length;
            Assert(currentSize > 0 && currentSize <= CrashLog.MaxLogBytes,
                $"Active frostsill.log size must stay within 256 KB (got {currentSize}).");
            Assert(backupSize > 0 && backupSize <= CrashLog.MaxLogBytes,
                $"Rotated frostsill.1.log size must stay within 256 KB (got {backupSize}).");
        }
        finally
        {
            // Clear static CrashLog paths so subsequent code does not write to the deleted temp dir.
            const BindingFlags staticFlags = BindingFlags.NonPublic | BindingFlags.Static;
            typeof(CrashLog).GetField("logPath", staticFlags)?.SetValue(null, null);
            typeof(CrashLog).GetField("backupPath", staticFlags)?.SetValue(null, null);
            TryDeleteDirectory(tempDir);
        }
    }

    private static void TestPackageUpdaterVersions()
    {
        Assert(PackageUpdater.TryParseReleaseVersion("0.1.6", out var v3) && v3 == new Version(0, 1, 6, 0),
            "3-part version 0.1.6 must normalize to 0.1.6.0.");
        Assert(PackageUpdater.TryParseReleaseVersion("0.1.6.2", out var v4) && v4 == new Version(0, 1, 6, 2),
            "4-part version 0.1.6.2 must parse accurately.");

        Assert(PackageUpdater.IsNewerReleaseVersion("0.1.6", new Version(0, 1, 5, 0)), "0.1.6 > 0.1.5.0");
        Assert(PackageUpdater.IsNewerReleaseVersion("0.1.6.0", new Version(0, 1, 5, 0)), "0.1.6.0 > 0.1.5.0");
        Assert(PackageUpdater.IsNewerReleaseVersion("0.1.5.1", new Version(0, 1, 5, 0)), "0.1.5.1 > 0.1.5.0");
        Assert(PackageUpdater.IsNewerReleaseVersion("0.1.6", new Version(0, 1, 5)), "0.1.6 > 0.1.5");
        Assert(!PackageUpdater.IsNewerReleaseVersion("0.1.5", new Version(0, 1, 5, 0)), "0.1.5 == 0.1.5.0");
        Assert(!PackageUpdater.IsNewerReleaseVersion("0.1.5.0", new Version(0, 1, 5, 0)), "0.1.5.0 == 0.1.5.0");
        Assert(!PackageUpdater.IsNewerReleaseVersion("0.1.4.9", new Version(0, 1, 5, 0)), "0.1.4.9 < 0.1.5.0");
        Assert(!PackageUpdater.IsNewerReleaseVersion("0.1.6", null), "Null current version must return false.");

        string?[] invalid =
        [
            null, "", "   ", "0.1", "0.1.6.0.1", "0.1.6-beta", "0.1.6-rc.1",
            "0.1.65536", "0.01.6", " 0.1.6", "0.1.6 ", "abc", "0.1.-1", "1.2.3."
        ];
        foreach (var bad in invalid)
        {
            Assert(!PackageUpdater.TryParseReleaseVersion(bad, out _), $"Invalid version '{bad}' must be rejected.");
            Assert(!PackageUpdater.IsNewerReleaseVersion(bad, new Version(0, 0, 0, 0)),
                $"Invalid version '{bad}' must not be considered newer.");
        }
    }

    private static void TestTrayPopoverTabOrder()
    {
        var tempDir = Directory.CreateTempSubdirectory("frostsill-popover-tab-").FullName;
        try
        {
            EnsureAppLoaded();
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHost(screen);
            var toys = new ToyEngine(new ToyStore(Path.Combine(tempDir, "toys.json")));
            var settings = new WeatherSettings();

            var popover = new TrayPopover(settings, host, toys, () => { }, () => { }, _ => { }, () => { });
            try
            {
                var card = (Border)popover.Content;
                var layout = (Grid)card.Child;
                var scrollViewer = layout.Children.OfType<ScrollViewer>().Single();
                var footer = layout.Children.OfType<Grid>().Single();
                var scrollIndex = layout.Children.IndexOf(scrollViewer);
                var footerIndex = layout.Children.IndexOf(footer);
                var scrollTab = KeyboardNavigation.GetTabIndex(scrollViewer);
                var footerTab = KeyboardNavigation.GetTabIndex(footer);
                var scrollNav = KeyboardNavigation.GetTabNavigation(scrollViewer);
                var footerNav = KeyboardNavigation.GetTabNavigation(footer);
                Assert(scrollIndex >= 0 && footerIndex >= 0 && scrollIndex < footerIndex,
                    $"Expected ScrollViewer before footer in visual tree (got {scrollIndex} vs {footerIndex}).");
                Assert(scrollTab == 0 && footerTab == 1 && scrollTab < footerTab,
                    $"Expected ScrollViewer TabIndex < footer TabIndex (got {scrollTab} vs {footerTab}).");
                Assert(scrollNav == KeyboardNavigationMode.Local && footerNav == KeyboardNavigationMode.Local,
                    $"Expected Local TabNavigation on both containers (got {scrollNav} / {footerNav}).");
            }
            finally
            {
                popover.Close();
            }
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private static void TestWindPadDescribeWind()
    {
        var strong = new Vector2(0.95f, 0f);
        Assert(WindPad.DescribeWind(strong, WeatherEffect.Storm).StartsWith("Gale ·", StringComparison.Ordinal),
            "Storm at >= 0.85 must describe wind as Gale.");
        Assert(WindPad.DescribeWind(strong, WeatherEffect.Rain).StartsWith("Gale ·", StringComparison.Ordinal),
            "Rain at >= 0.85 must describe wind as Gale.");
        Assert(WindPad.DescribeWind(strong, WeatherEffect.Snow).StartsWith("Snow squall ·", StringComparison.Ordinal),
            "Snow at >= 0.85 must describe wind as Snow squall.");
        Assert(WindPad.DescribeWind(strong).StartsWith("Snow squall ·", StringComparison.Ordinal),
            "Default DescribeWind overload must stay compatible with Snow squall.");
        Assert(WindPad.DescribeWind(strong, WeatherEffect.Leaves).StartsWith("Strong gust ·", StringComparison.Ordinal),
            "Other effects at >= 0.85 must describe wind as Strong gust.");
        Assert(WindPad.DescribeWind(Vector2.Zero, WeatherEffect.Storm) == "Calm",
            "Zero wind must describe as Calm.");
    }

    private static void TestWeatherSettingsAndLaunchAtLogin()
    {
        var defaults = new WeatherSettings();
        Assert(!defaults.CheckForUpdates, "CheckForUpdates must default to false.");
        Assert(defaults.FrameRateLimit == 120, "FrameRateLimit must default to 120.");

        var tempDir = Directory.CreateTempSubdirectory("frostsill-settings-").FullName;
        try
        {
            defaults.CheckForUpdates = true;
            defaults.Save(tempDir);
            var reloaded = WeatherSettings.Load(tempDir);
            Assert(reloaded.CheckForUpdates, "CheckForUpdates must round-trip through Save/Load.");

            const string corrupt = "{ invalid json payload";
            var settingsPath = Path.Combine(tempDir, "settings.json");
            var backupPath = settingsPath + ".bak";
            File.WriteAllText(settingsPath, corrupt);

            var recovered = WeatherSettings.Load(tempDir);
            Assert(!recovered.CheckForUpdates && recovered.FrameRateLimit == 120,
                "Corrupt settings.json must fall back to defaults.");
            Assert(File.Exists(backupPath), "Corrupt settings.json must be backed up to settings.json.bak.");
            Assert(File.ReadAllText(backupPath) == corrupt, "settings.json.bak must preserve corrupt contents.");
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }

        Assert(LaunchAtLogin.ExtractExecutablePath("\"C:\\Program Files\\Frostsill\\Frostsill.exe\" --minimized") == @"C:\Program Files\Frostsill\Frostsill.exe",
            "Quoted command line must extract exact executable path.");
        Assert(LaunchAtLogin.ExtractExecutablePath(@"C:\Frostsill\Frostsill.exe --minimized") == @"C:\Frostsill\Frostsill.exe",
            "Unquoted command line with args must extract executable path.");
        Assert(LaunchAtLogin.ExtractExecutablePath("\"\"") == string.Empty, "Empty quotes must return empty string.");
        Assert(LaunchAtLogin.ExtractExecutablePath("\"C:\\unterminated") == string.Empty, "Unterminated quote must return empty string.");
    }

    private static void TestAppThemeHelpers()
    {
        Assert(AppTheme.ResolveHighContrastIsDark(Colors.Black), "Black HC window must resolve dark.");
        Assert(AppTheme.ResolveHighContrastIsDark(Color.FromRgb(40, 40, 40)), "Dark gray HC window must resolve dark.");
        Assert(AppTheme.ResolveHighContrastIsDark(Color.FromRgb(127, 127, 127)), "Luminance < 128 must resolve dark.");
        Assert(!AppTheme.ResolveHighContrastIsDark(Color.FromRgb(128, 128, 128)), "Luminance >= 128 must resolve light.");
        Assert(!AppTheme.ResolveHighContrastIsDark(Colors.White), "White HC window must resolve light.");

        Assert(AppTheme.ToColorRef(Color.FromRgb(0xFF, 0x00, 0x00)) == 0x000000FF, "Red COLORREF mismatch.");
        Assert(AppTheme.ToColorRef(Color.FromRgb(0x00, 0xFF, 0x00)) == 0x0000FF00, "Green COLORREF mismatch.");
        Assert(AppTheme.ToColorRef(Color.FromRgb(0x00, 0x00, 0xFF)) == 0x00FF0000, "Blue COLORREF mismatch.");
        Assert(AppTheme.ToColorRef(Color.FromRgb(0x14, 0x1C, 0x29)) == 0x00291C14, "Arbitrary RGB COLORREF mismatch.");

        var hc = AppTheme.PaletteFor(dark: false, highContrast: true);
        Assert(hc.IsHighContrast, "HC palette must mark IsHighContrast.");
        Assert(hc.IsDark == AppTheme.ResolveHighContrastIsDark(SystemColors.WindowColor),
            "HC IsDark must match SystemColors.WindowColor luminance.");
        Assert(hc.TextSecondary.Color == SystemColors.WindowTextColor,
            "HC TextSecondary must use SystemColors.WindowTextColor.");
    }

    private static void EnsureAppLoaded()
    {
        if (Application.Current is { } existing && existing.Resources.Contains("ThemedControlStyles"))
            return;
        var frostsillAssembly = typeof(Frostsill.Windows.App).Assembly;
        typeof(Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, frostsillAssembly);
        var app = Application.Current ?? new Frostsill.Windows.App();
        if (app is Frostsill.Windows.App frostsillApp && !app.Resources.Contains("ThemedControlStyles"))
            frostsillApp.InitializeComponent();
    }

    private static DesktopHost CreateMinimalHost(DesktopScreen screen)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var host = (DesktopHost)RuntimeHelpers.GetUninitializedObject(typeof(DesktopHost));
        var displayType = typeof(DesktopHost).GetNestedType("DisplayRuntime", flags)!;
        var display = RuntimeHelpers.GetUninitializedObject(displayType);
        displayType.GetField("<Screen>k__BackingField", flags)!.SetValue(display, screen);
        displayType.GetField("<Bodies>k__BackingField", flags)!.SetValue(display, Array.Empty<Body>());
        var dictType = typeof(Dictionary<,>).MakeGenericType(typeof(string), displayType);
        var dict = Activator.CreateInstance(dictType, StringComparer.OrdinalIgnoreCase)!;
        dictType.GetMethod("Add")!.Invoke(dict, [screen.Id, display]);
        typeof(DesktopHost).GetField("_displays", flags)!.SetValue(host, dict);
        typeof(DesktopHost).GetField("_overlayHandles", flags)!.SetValue(host, new HashSet<IntPtr>());
        return host;
    }

    private static void TryDeleteDirectory(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
