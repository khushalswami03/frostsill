using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using Frostsill.Core;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;

internal static class SettingsPlanChecks
{
    public static void Run()
    {
        Check("R1 protects locked and oversized settings.json, toys.json, and scenes.json", TestR1FileProtection);
        Check("R3 LaunchAtLogin.Evaluate distinguishes ThisCopy, OtherCopy, MissingFile, and Off", TestR3LaunchAtLoginEvaluate);
        Check("R4 CrashLog crash flag is only written on LogCrash and consumed once", TestR4CrashLogFlagLifecycle);
        Check("R4 background task errors are logged without a crash notice", TestR4BackgroundErrorIsNotACrash);
        Check("L8 WeatherSettings moods support built-ins, cap, replace, remove, mute safety, and legacy JSON", TestL8Moods);
        Check("L8 built-in moods keep a volume of 0 at 0", TestL8MoodsKeepZeroVolume);
        Check("L9 WeatherSettings.DisabledDisplays trims, deduplicates, caps at 16, and keeps unplugged IDs", TestL9DisabledDisplays);
        Check("L10 WeatherSettings.PauseHotkeyEnabled defaults to false and persists", TestL10PauseHotkeyDefault);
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

    private static void WithTempDir(Action<string> action)
    {
        var dir = Path.Combine(Path.GetTempPath(), "frostsill-settings-plan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            action(dir);
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void TestL8MoodsKeepZeroVolume()
    {
        foreach (var mood in WeatherSettings.BuiltInMoods)
        {
            var silent = new WeatherSettings { SoundEnabled = true, SoundVolume = 0 };
            silent.ApplyMood(mood);
            Assert(silent.SoundVolume == 0, $"{mood.Name} raised a volume of 0.");
            Assert(silent.Effect == mood.Effect, $"{mood.Name} must still change the weather.");

            var audible = new WeatherSettings { SoundEnabled = true, SoundVolume = 0.9 };
            audible.ApplyMood(mood);
            Assert(Math.Abs(audible.SoundVolume - mood.SoundVolume) < 1e-6, $"{mood.Name} must set an audible volume.");
        }
    }

    private static void TestR4BackgroundErrorIsNotACrash()
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var names = new[] { "logsDirectory", "logPath", "backupPath", "crashFlagPath" };
        var previous = names.Select(name => typeof(CrashLog).GetField(name, flags)!.GetValue(null)).ToArray();
        try
        {
            WithTempDir(dir =>
            {
                CrashLog.Initialize(dir);
                var args = new System.Threading.Tasks.UnobservedTaskExceptionEventArgs(
                    new AggregateException(new IOException("background error")));
                typeof(Frostsill.Windows.App).GetMethod("OnUnobservedTaskException", flags)!.Invoke(null, [null, args]);
                Assert(args.Observed, "The background error must be marked as handled.");
                Assert(File.ReadAllText(CrashLog.LogFilePath!).Contains("background error"), "The background error must be logged.");
                Assert(!CrashLog.ConsumeCrashFlag(), "A background error must not cause a crash notice.");
            });
        }
        finally
        {
            for (var i = 0; i < names.Length; i++)
                typeof(CrashLog).GetField(names[i], flags)!.SetValue(null, previous[i]);
        }
    }

    private static void TestR1FileProtection()
    {
        // 1. settings.json locked during Load -> unlocked before Save -> backed up to .bak
        WithTempDir(dir =>
        {
            var path = Path.Combine(dir, "settings.json");
            const string original = "{\"Effect\":\"Rain\",\"Preset\":\"Blizzard\",\"SoundVolume\":0.8}";
            File.WriteAllText(path, original, Encoding.UTF8);

            WeatherSettings loaded;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                loaded = WeatherSettings.Load(dir);
            }
            Assert(loaded.HasUnreadableOriginal, "Locked settings.json must set HasUnreadableOriginal.");
            loaded.Effect = "Mist";
            loaded.Save(dir);

            var bakPath = path + ".bak";
            Assert(File.Exists(bakPath), "First save after locked settings.json must create settings.json.bak.");
            Assert(File.ReadAllText(bakPath, Encoding.UTF8) == original, "settings.json.bak must preserve exact original bytes.");
            Assert(!loaded.HasUnreadableOriginal, "HasUnreadableOriginal should clear after safe backup.");
        });

        // 2. settings.json with existing .bak -> uses .unreadable-*.bak; locked during Save refuses overwrite
        WithTempDir(dir =>
        {
            var path = Path.Combine(dir, "settings.json");
            var existingBak = path + ".bak";
            const string original = "{\"Effect\":\"Fireflies\"}";
            const string olderBak = "{\"Effect\":\"Storm\"}";
            File.WriteAllText(path, original, Encoding.UTF8);
            File.WriteAllText(existingBak, olderBak, Encoding.UTF8);

            WeatherSettings loaded;
            using (var lockStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                loaded = WeatherSettings.Load(dir);
                Assert(loaded.HasUnreadableOriginal, "Locked settings.json must flag unreadable original.");
                loaded.Effect = "Clear";
                loaded.Save(dir); // Backup copy fails because lock is still held; must NOT overwrite.
            }
            Assert(File.ReadAllText(path, Encoding.UTF8) == original, "Save must not overwrite locked settings.json when backup fails.");
            Assert(loaded.HasUnreadableOriginal, "HasUnreadableOriginal must remain set when backup fails.");

            // Now unlocked: must preserve original into .unreadable-*.bak without overwriting existing .bak.
            loaded.Save(dir);
            Assert(File.ReadAllText(existingBak, Encoding.UTF8) == olderBak, "Existing settings.json.bak must not be overwritten.");
            var timestamped = Directory.GetFiles(dir, "settings.json.unreadable-*.bak");
            Assert(timestamped.Length == 1, $"Expected 1 settings.json.unreadable-*.bak file, found {timestamped.Length}.");
            Assert(File.ReadAllText(timestamped[0], Encoding.UTF8) == original, "Timestamped backup must preserve original settings.json.");
        });

        // 3. toys.json locked during Load -> unlocked before Save -> backed up to .bak
        WithTempDir(dir =>
        {
            var path = Path.Combine(dir, "toys.json");
            const string original = "{\"version\":1,\"toys\":[{\"id\":\"11111111-1111-1111-1111-111111111111\",\"kind\":0}]}";
            File.WriteAllText(path, original, Encoding.UTF8);

            var store = new ToyStore(path);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                var toys = store.Load();
                Assert(toys.Count == 0, "Locked toys.json should return empty list.");
                Assert(store.HasUnreadableOriginal, "Locked toys.json must set HasUnreadableOriginal.");
                Assert(!store.Save([]), "Save must return false while locked toys.json backup fails.");
            }
            Assert(File.ReadAllText(path, Encoding.UTF8) == original, "Locked toys.json must remain intact.");
            Assert(store.Save([]), "Save should succeed once unlocked.");
            Assert(File.Exists(path + ".bak"), "toys.json.bak must be created.");
            Assert(File.ReadAllText(path + ".bak", Encoding.UTF8) == original, "toys.json.bak must match original bytes.");
        });

        // 4. scenes.json locked during EnsureLoaded -> unlocked before Save -> backed up to .bak
        WithTempDir(dir =>
        {
            var path = Path.Combine(dir, "scenes.json");
            const string original = "{\"version\":1,\"scenes\":{},\"includeDesktopIcons\":false}";
            File.WriteAllText(path, original, Encoding.UTF8);

            var lightScene = new DecorationScene([], [
                new HangingLight(Guid.NewGuid(), [new LightAnchor(0.1, 0.2), new LightAnchor(0.9, 0.2)])
            ]);
            var service = new DecorationService(dir);
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                _ = service.Scene("D1"); // triggers EnsureLoaded
                var failed = false;
                try { service.Save("D1", lightScene); }
                catch (IOException) { failed = true; }
                Assert(failed, "Save must fail cleanly while locked scenes.json backup fails.");
                Assert(service.Scene("D1").Lights.Count == 0, "Failed Save must roll back in-memory scene.");
            }
            Assert(File.ReadAllText(path, Encoding.UTF8) == original, "Locked scenes.json must remain intact when backup fails.");

            service.Save("D1", lightScene);
            Assert(File.Exists(path + ".bak"), "scenes.json.bak must be created.");
            Assert(File.ReadAllText(path + ".bak", Encoding.UTF8) == original, "scenes.json.bak must match original bytes.");
            Assert(service.Scene("D1").Lights.Count == 1, "Save should succeed after original is backed up.");
        });

        // 5. Oversized settings.json, toys.json, and scenes.json are backed up on first Save
        WithTempDir(dir =>
        {
            var settingsPath = Path.Combine(dir, "settings.json");
            var oversizedSettings = new string('x', 70_000);
            File.WriteAllText(settingsPath, oversizedSettings, Encoding.UTF8);
            var settings = WeatherSettings.Load(dir);
            Assert(settings.HasUnreadableOriginal, "Oversized settings.json must set HasUnreadableOriginal.");
            settings.Save(dir);
            Assert(File.Exists(settingsPath + ".bak") && File.ReadAllText(settingsPath + ".bak", Encoding.UTF8) == oversizedSettings,
                "Oversized settings.json must be backed up before overwrite.");

            var toysPath = Path.Combine(dir, "toys.json");
            var oversizedToys = new string('y', ToyStore.MaxBytes + 16);
            File.WriteAllText(toysPath, oversizedToys, Encoding.UTF8);
            var store = new ToyStore(toysPath);
            _ = store.Load();
            Assert(store.HasUnreadableOriginal, "Oversized toys.json must set HasUnreadableOriginal.");
            Assert(store.Save([]), "ToyStore.Save should succeed after backing up oversized file.");
            Assert(File.Exists(toysPath + ".bak") && File.ReadAllText(toysPath + ".bak", Encoding.UTF8) == oversizedToys,
                "Oversized toys.json must be backed up before overwrite.");

            var scenesPath = Path.Combine(dir, "scenes.json");
            var oversizedScenes = new string('z', DecorationJson.MaximumBytes + 16);
            File.WriteAllText(scenesPath, oversizedScenes, Encoding.UTF8);
            var sceneService = new DecorationService(dir);
            var lightScene = new DecorationScene([], [
                new HangingLight(Guid.NewGuid(), [new LightAnchor(0.1, 0.2), new LightAnchor(0.9, 0.2)])
            ]);
            sceneService.Save("D1", lightScene);
            Assert(File.Exists(scenesPath + ".bak") && File.ReadAllText(scenesPath + ".bak", Encoding.UTF8) == oversizedScenes,
                "Oversized scenes.json must be backed up before overwrite.");
        });
    }

    private static void TestR3LaunchAtLoginEvaluate()
    {
        const string running = @"C:\Apps\Frostsill\Frostsill.exe";

        // Null / empty / whitespace -> Off
        Assert(LaunchAtLogin.Evaluate(null, running, _ => true).Status == LaunchAtLoginStatus.Off, "null registry value must be Off.");
        Assert(LaunchAtLogin.Evaluate("", running, _ => true).Status == LaunchAtLoginStatus.Off, "empty registry value must be Off.");
        Assert(LaunchAtLogin.Evaluate("   ", running, _ => true).Status == LaunchAtLoginStatus.Off, "whitespace registry value must be Off.");

        // Same copy (case-insensitive + relative segments) -> ThisCopy
        var same = LaunchAtLogin.Evaluate("\"c:\\apps\\frostsill\\sub\\..\\FROSTSILL.exe\"", running, _ => true);
        Assert(same.Status == LaunchAtLoginStatus.ThisCopy, $"Expected ThisCopy, got {same.Status}.");

        // Different copy (exists) -> OtherCopy with resolved path
        var other = LaunchAtLogin.Evaluate("\"D:\\Portable\\Frostsill.exe\"", running, _ => true);
        Assert(other.Status == LaunchAtLoginStatus.OtherCopy, $"Expected OtherCopy, got {other.Status}.");
        Assert(string.Equals(other.RegisteredPath, Path.GetFullPath(@"D:\Portable\Frostsill.exe"), StringComparison.OrdinalIgnoreCase),
            $"Unexpected OtherCopy path: {other.RegisteredPath}");

        // Missing file -> MissingFile
        var missing = LaunchAtLogin.Evaluate("\"C:\\Deleted\\Frostsill.exe\"", running, _ => false);
        Assert(missing.Status == LaunchAtLoginStatus.MissingFile, $"Expected MissingFile, got {missing.Status}.");
    }

    private static void TestR4CrashLogFlagLifecycle()
    {
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var prevDir = typeof(CrashLog).GetField("logsDirectory", flags)!.GetValue(null);
        var prevLog = typeof(CrashLog).GetField("logPath", flags)!.GetValue(null);
        var prevBak = typeof(CrashLog).GetField("backupPath", flags)!.GetValue(null);
        var prevFlag = typeof(CrashLog).GetField("crashFlagPath", flags)!.GetValue(null);

        try
        {
            WithTempDir(dir =>
            {
                CrashLog.Initialize(dir);
                Assert(CrashLog.LogsDirectory == Path.Combine(dir, "logs"), "LogsDirectory mismatch.");
                Assert(CrashLog.CrashFlagPath == Path.Combine(dir, "logs", "crash-pending.flag"), "CrashFlagPath mismatch.");

                CrashLog.Log("RenderError", new InvalidOperationException("recoverable"));
                Assert(!File.Exists(CrashLog.CrashFlagPath!), "Regular CrashLog.Log must not write crash-pending.flag.");
                Assert(!CrashLog.ConsumeCrashFlag(), "ConsumeCrashFlag must return false when no flag exists.");

                CrashLog.LogCrash("DispatcherUnhandledException", new InvalidOperationException("fatal"));
                Assert(File.Exists(CrashLog.CrashFlagPath!), "CrashLog.LogCrash must write crash-pending.flag.");
                Assert(CrashLog.ConsumeCrashFlag(), "ConsumeCrashFlag must return true once after LogCrash.");
                Assert(!File.Exists(CrashLog.CrashFlagPath!), "ConsumeCrashFlag must delete crash-pending.flag.");
                Assert(!CrashLog.ConsumeCrashFlag(), "ConsumeCrashFlag must return false on second call.");
            });
        }
        finally
        {
            typeof(CrashLog).GetField("logsDirectory", flags)!.SetValue(null, prevDir);
            typeof(CrashLog).GetField("logPath", flags)!.SetValue(null, prevLog);
            typeof(CrashLog).GetField("backupPath", flags)!.SetValue(null, prevBak);
            typeof(CrashLog).GetField("crashFlagPath", flags)!.SetValue(null, prevFlag);
        }
    }

    private static void TestL8Moods()
    {
        var builtIns = WeatherSettings.BuiltInMoods;
        Assert(builtIns.Count == 4, $"Expected 4 built-in moods, got {builtIns.Count}.");
        Assert(builtIns.Select(m => m.Name).SequenceEqual(["Quiet snow", "Rainy focus", "Summer fireflies", "Blizzard"]),
            "Built-in mood names mismatch.");

        var settings = new WeatherSettings();
        Assert(settings.AllMoods.Count == 4, "Default AllMoods must contain only the 4 built-ins.");

        // Reject blank and built-in collisions
        Assert(!settings.SaveMood(new WeatherMood { Name = "   " }), "Blank mood name must be rejected.");
        Assert(!settings.SaveMood(new WeatherMood { Name = "QUIET SNOW", Effect = "Storm" }), "Built-in mood name collision must be rejected.");

        // Fill to MaxMoods (20)
        for (var i = 1; i <= WeatherSettings.MaxMoods; i++)
        {
            var saved = settings.SaveMood(new WeatherMood { Name = $"Mood {i}", Effect = "Leaves", SoundVolume = 0.2 });
            Assert(saved, $"Expected Mood {i} to save.");
        }
        Assert(settings.Moods.Count == WeatherSettings.MaxMoods, "Mood count must reach MaxMoods.");
        Assert(settings.AllMoods.Count == 4 + WeatherSettings.MaxMoods, "AllMoods must combine built-ins and user moods.");

        // Reject 21st distinct mood
        Assert(!settings.SaveMood(new WeatherMood { Name = "Mood 21" }), "21st mood must be rejected at cap.");

        // Allow replacing existing mood (case-insensitive) at cap
        Assert(settings.SaveMood(new WeatherMood { Name = "mood 1", Effect = "Petals", Preset = "Light", WeatherOpacity = 0.8 }),
            "Replacing an existing mood must succeed even at MaxMoods.");
        Assert(settings.Moods.First(m => string.Equals(m.Name, "Mood 1", StringComparison.OrdinalIgnoreCase)).Effect == "Petals",
            "Replaced mood should store updated Effect.");

        // RemoveMood
        Assert(settings.RemoveMood("MOOD 1"), "RemoveMood should remove existing user mood case-insensitively.");
        Assert(!settings.RemoveMood("MOOD 1"), "RemoveMood should return false for missing mood.");
        Assert(!settings.RemoveMood("Blizzard"), "RemoveMood must not remove built-in moods.");

        // ApplyMood never unmutes when SoundEnabled == false, and updates weather properties
        settings.SoundEnabled = false;
        settings.ApplyMood(new WeatherMood
        {
            Name = "Test",
            Effect = "Storm",
            Preset = "Blizzard",
            WindX = 0.5f,
            WindY = 0f,
            WeatherOpacity = 0.9,
            SoundEnabled = true,
            SoundVolume = 0.75
        });
        Assert(settings.Effect == "Storm" && settings.Preset == "Blizzard" && settings.Snowfall == Snowfall.Flurry,
            "ApplyMood must update Effect, Preset, and Snowfall.");
        Assert(Math.Abs(settings.WindX - 0.5f) < 1e-4f && Math.Abs(settings.WeatherOpacity - 0.9) < 1e-6,
            "ApplyMood must update Wind and WeatherOpacity.");
        Assert(!settings.SoundEnabled, "ApplyMood must NEVER unmute sound when user turned it off.");
        Assert(Math.Abs(settings.SoundVolume - 0.75) < 1e-6, "ApplyMood must update SoundVolume.");

        // ApplyMood mutes if mood.SoundEnabled == false
        settings.SoundEnabled = true;
        settings.ApplyMood(new WeatherMood { Name = "Silent", SoundEnabled = false });
        Assert(!settings.SoundEnabled, "ApplyMood may mute sound when mood.SoundEnabled is false.");

        // Old settings.json without Moods loads cleanly
        WithTempDir(dir =>
        {
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"Effect\":\"Mist\",\"Preset\":\"Light\"}", Encoding.UTF8);
            var legacy = WeatherSettings.Load(dir);
            Assert(legacy.Effect == "Mist" && legacy.Moods.Count == 0 && legacy.DisabledDisplays.Count == 0 && !legacy.PauseHotkeyEnabled,
                "Legacy settings.json without new fields must load cleanly with defaults.");

            legacy.SaveMood(legacy.CaptureMood("Evening mist"));
            legacy.Save(dir);
            var reloaded = WeatherSettings.Load(dir);
            Assert(reloaded.Moods.Count == 1 && reloaded.Moods[0].Name == "Evening mist" && reloaded.Moods[0].Effect == "Mist",
                "Saved user moods must round-trip across Save/Load.");
        });
    }

    private static void TestL9DisabledDisplays()
    {
        var raw = new List<string> { "  DISPLAY-A  ", "display-a", "", "   ", "bad\nid", "UNPLUGGED-MONITOR-99" };
        for (var i = 0; i < 25; i++) raw.Add($"HWID-{i}");
        var settings = new WeatherSettings { DisabledDisplays = raw };
        settings.Normalize();

        Assert(settings.DisabledDisplays.Count == WeatherSettings.MaxDisabledDisplays,
            $"DisabledDisplays must cap at {WeatherSettings.MaxDisabledDisplays} (got {settings.DisabledDisplays.Count}).");
        Assert(settings.DisabledDisplays[0] == "DISPLAY-A", "DisabledDisplays must trim entries.");
        Assert(settings.DisabledDisplays.Contains("UNPLUGGED-MONITOR-99"), "Unknown/unplugged display IDs must be preserved.");
        Assert(settings.DisabledDisplays.Distinct(StringComparer.OrdinalIgnoreCase).Count() == settings.DisabledDisplays.Count,
            "DisabledDisplays must deduplicate case-insensitively.");

        WithTempDir(dir =>
        {
            settings.Save(dir);
            var reloaded = WeatherSettings.Load(dir);
            Assert(reloaded.DisabledDisplays.SequenceEqual(settings.DisabledDisplays),
                "DisabledDisplays must round-trip across Save/Load without dropping unplugged IDs.");
        });
    }

    private static void TestL10PauseHotkeyDefault()
    {
        var defaults = new WeatherSettings();
        Assert(!defaults.PauseHotkeyEnabled, "PauseHotkeyEnabled must default to false.");

        WithTempDir(dir =>
        {
            defaults.PauseHotkeyEnabled = true;
            defaults.Save(dir);
            var reloaded = WeatherSettings.Load(dir);
            Assert(reloaded.PauseHotkeyEnabled, "PauseHotkeyEnabled=true must persist.");
            reloaded.PauseHotkeyEnabled = false;
            reloaded.Save(dir);
            Assert(!WeatherSettings.Load(dir).PauseHotkeyEnabled, "PauseHotkeyEnabled=false must persist.");
        });
    }
}
