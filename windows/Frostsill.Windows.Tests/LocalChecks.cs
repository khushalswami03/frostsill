using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Collections.Concurrent;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;
using Frostsill.Windows.Wallpapers;

internal static partial class Program
{
    private static void LocalChecks()
    {
        Run("Weather, tray, tools and toys use themed, accessible controls", () => WithFiles(CheckWeatherUi));
        Run("Two display editor drafts keep their undo stacks and do not redirect after disconnect", () => WithFiles(CheckDrafts));
        Run("Frame limits persist and respect battery and motion limits", () => WithFiles(CheckLimits));
        Run("Empty and invalid snow caps skip geometry", () =>
        {
            Assert(!DesktopHost.HasVisibleSnow([0f, -1, float.NaN, float.PositiveInfinity, 0.025f]), "Invisible values drew snow");
            Assert(DesktopHost.HasVisibleSnow([0f, 0.026f, 0f]), "Tiny visible snow should still draw");
        });
        Run("Silent audio and fullscreen suppression track loop state without starting playback", CheckAudio);
        Run("Monitor-specific wallpaper restore keeps unrelated backups", () => WithFiles(CheckWallpaper));
        Run("Unavailable wallpaper backups survive for retry", () => WithFiles(CheckRestoreFailure));
        Run("Scene undo is per-display, includes light joints and survives failed writes", () => WithFiles(CheckScenes));
        Run("Undo history is bounded, independent and drops obsolete redos", CheckHistory);
    }

    private static void WithFiles(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("frostsill-check-").FullName;
        try { test(folder); }
        finally { TryDeleteDirectory(folder); }
    }

    private static void CheckLimits(string folder)
    {
        var defaults = new WeatherSettings();
        Assert(defaults.FrameRateLimit == 120, "Preserve existing default");
        defaults.FrameRateLimit = 30;
        defaults.Save(folder);
        var value = WeatherSettings.Load(folder);
        Assert(value.FrameRateLimit == 30, "Frame cap was lost");
        var options = new DesktopOptions(true, Snowfall.Steady, Vector2.Zero, SnowTool.Glove, FrameRateLimit: 30);
        AssertClose(DesktopHost.FrameInterval(false, false, options), 1d / 30, 1e-9, "30 fps cap");
        AssertClose(DesktopHost.FrameInterval(false, true, options), 1d / 30, 1e-9, "Battery may not increase the frame rate");
        AssertClose(DesktopHost.FrameInterval(true, false, options), 1d / 15, 1e-9, "Reduced motion takes priority");
        AssertClose(DesktopHost.FrameInterval(false, true, options with { FrameRateLimit = 120 }), 1d / 60, 1e-9, "Battery takes priority");
        value.FrameRateLimit = -10;
        value.Normalize();
        Assert(value.FrameRateLimit == 120, "Invalid frame rate was accepted");
    }

    private static void CheckAudio()
    {
        using var sound = new SoundEngine { Enabled = false };
        var screen = new DesktopScreen("D1", "Primary", 0, 0, 1920, 1080, 1);
        var host = CreateMinimalHeadlessHost(screen);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(DesktopHost).GetField("_sound", flags)!.SetValue(host, sound);
        typeof(DesktopHost).GetField("_currentOptions", flags)!.SetValue(host,
            new DesktopOptions(true, Snowfall.Steady, Vector2.Zero, SnowTool.Glove, WeatherEffect.Rain));
        var update = typeof(DesktopHost).GetMethod("UpdateAmbientLoops", flags)!;
        var requested = (bool[])typeof(SoundEngine).GetField("loopRequested", flags)!.GetValue(sound)!;
        foreach (var visible in new[] { true, false, true, true, false })
        {
            update.Invoke(host, [visible, true]);
            Assert(requested[(int)AmbientSoundLoop.Rain] == visible && requested[(int)AmbientSoundLoop.Motor] == visible, "Loop visibility mismatch");
        }
        sound.Play(SoundEffect.Chime);
        Assert(typeof(SoundEngine).GetField("mixerThread", flags)!.GetValue(sound) is null, "Muted engine started the mixer");
        var pcm = (short[][])typeof(SoundEngine).GetField("loopPcm", flags)!.GetValue(sound)!;
        Assert(pcm.All(buffer => buffer is null), "Muted loops synthesized PCM");
    }

    private static void CheckWallpaper(string folder)
    {
        var file = Path.Combine(folder, "previous-wallpaper.json");
        DesktopWallpaper.SaveBackupIfNeeded("A", _ => "a.jpg", file);
        DesktopWallpaper.SaveBackupIfNeeded("B", _ => "b.jpg", file);
        var restored = new List<string?>();
        var result = DesktopWallpaper.RestoreAvailable("b", (id, _) => restored.Add(id), file, _ => true);
        Assert(result.Restored == 1 && restored.SequenceEqual(["B"]), "Restore escaped target monitor");
        var pending = DesktopWallpaper.LoadBackupFile(file)!;
        Assert(pending.Monitors.Count == 1 && pending.Monitors["A"] == "a.jpg", "Other monitor backup lost");
    }

    private static void CheckRestoreFailure(string folder)
    {
        var file = Path.Combine(folder, "previous-wallpaper.json");
        foreach (var key in new[] { "A", "B", "C", "D" }) DesktopWallpaper.SaveBackupIfNeeded(key, _ => key, file);
        var result = DesktopWallpaper.RestoreAvailable(null, (id, _) =>
        {
            if (id == "C") throw new IOException("simulated failure");
            Assert(id == "A", "Unexpected restore");
        }, file, name => name != "B", new HashSet<string> { "A", "B", "C" });
        Assert(result == new WallpaperRestoreResult(1, 1, 1, 1), "Wrong partial result");
        Assert(DesktopWallpaper.LoadBackupFile(file)!.Monitors.Keys.Order().SequenceEqual(["B", "C", "D"]), "Lost a backup");
        Assert(DesktopWallpaper.RestoreAvailable(null, (_, _) => { }, file, _ => true).Restored == 3, "Retry failed");
        Assert(!File.Exists(file), "Empty backup not retired");
    }

    private static void CheckScenes(string folder)
    {
        var service = new DecorationService(folder);
        var screen = new DesktopScreen("A", "Main", 0, 0, 1280, 800, 1);
        var scene = service.Catalog.CreatePreset(DecorationPreset.AlpineVillage, screen, []);
        var second = service.Catalog.CreatePreset(DecorationPreset.WinterMarket, screen, []);
        service.Save("A", scene);
        service.Save("B", second);
        var original = service.Scene("A");
        service.Clear("A");
        using (File.Open(Path.Combine(folder, "scenes.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            bool failed = false;
            try { service.Undo("A"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; }
            Assert(failed && service.CanUndo("A") && service.Scene("A").Props.Count == 0, "Failed undo changed history");
        }
        Assert(service.Undo("A") && SceneHistory.Same(original, service.Scene("A")), "Props or lights lost");
        Assert(SceneHistory.Same(second, service.Scene("B")), "Other scene changed");
        Assert(service.Redo("A") && service.Scene("A").Lights.Count == 0, "Redo failed");
        Assert(service.Undo("A"), "Second undo failed");
        service.Save("A", second);
        Assert(!service.CanRedo("A"), "Invalid redo available");
        var reloaded = new DecorationService(folder).Scene("A");
        Assert(reloaded.Props.Count == second.Props.Count && reloaded.Lights.Count == 1, "Restored scene did not persist");
    }

    private static void CheckHistory()
    {
        var stack = new SceneHistory();
        for (int i = 0; i < 24; i++) stack.Record(new DecorationScene([new PlacedDecoration(Guid.NewGuid(), "Snowman", i)], []));
        for (int i = 23; i >= 4; i--)
        {
            Assert(stack.Peek(false)?.Props[0].X == i, "Wrong snapshot order");
            stack.Move(false, DecorationScene.Empty);
        }
        Assert(!stack.CanUndo && stack.CanRedo, "Snapshot history is unbounded");
        stack.Record(DecorationScene.Empty);
        Assert(!stack.CanRedo, "Stale redo");
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject item)
    {
        if (item is T value) yield return value;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(item, i))) yield return child;
    }

    private static void CheckDrafts(string folder)
    {
        var first = new DesktopScreen("A", "Left", 0, 0, 1280, 800, 1);
        var second = first with { Id = "B", Name = "Right", Left = 1280 };
        var host = CreateMinimalHeadlessHost(first);
        var other = CreateMinimalHeadlessHost(second);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var field = typeof(DesktopHost).GetField("_displays", flags)!;
        var displays = (System.Collections.IDictionary)field.GetValue(host)!;
        displays.Add("B", ((System.Collections.IDictionary)field.GetValue(other)!)["B"]);
        var service = new DecorationService(folder);
        service.Attach(host);
        var editor = new SceneEditor(service, host, service.Catalog);
        LayoutElement(editor, 1010, 660);
        void Invoke(string name, params object[] args) => typeof(SceneEditor).GetMethod(name, flags)!.Invoke(editor, args);
        Invoke("AddLights");
        Assert(editor.HasUnsavedChanges && service.Scene("A").Lights.Count == 0, "Draft was not isolated");
        editor.SelectScreen("B");
        Invoke("LoadPreset", DecorationPreset.WinterMarket, "Market");
        editor.SelectScreen("A");
        Invoke("MoveDraft", false);
        Assert(editor.HasUnsavedChanges, "Draft on the second monitor was lost");
        Invoke("MoveDraft", true);
        Invoke("SaveScene");
        Assert(service.Scene("A").Lights.Count == 1 && service.Scene("A").Props.Count == 0, "Wrong draft applied");
        editor.SelectScreen("B");
        displays.Remove("B");
        Invoke("SaveScene");
        Assert(service.Scene("A").Props.Count == 0 && service.Scene("B").Props.Count == 0, "Offline selection redirected");
        Assert(editor.HasUnsavedChanges, "Draft lost after monitor removal");
    }

    // Run gallery continuations on the STA without starting the WPF application,
    // desktop overlays, audio devices or updater in the test process.
    private sealed class GalleryContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> queue = new();
        public override void Post(SendOrPostCallback callback, object? state) => queue.Add((callback, state));

        internal void Load(WallpaperPanel library)
        {
            var previous = Current;
            SetSynchronizationContext(this);
            try
            {
                var task = (System.Threading.Tasks.Task)typeof(WallpaperPanel)
                    .GetMethod("Reload", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(library, null)!;
                while (!task.IsCompleted)
                {
                    if (!queue.TryTake(out var next, 15000)) throw new TimeoutException("Gallery timeout");
                    next.Callback(next.State);
                }
                task.GetAwaiter().GetResult();
            }
            finally { SetSynchronizationContext(previous); queue.Dispose(); }
        }
    }

    private static void CheckWeatherUi(string folder)
    {
        var app = EnsureFrostsillAppLoaded();
        ApplyTestTheme(app, true, false);
        var screen = new DesktopScreen("D1", "Display 1", 0, 0, 1280, 800, 1);
        var host = CreateMinimalHeadlessHost(screen);
        var toys = new ToyEngine(new ToyStore(Path.Combine(folder, "toys.json")));
        using var sound = new SoundEngine { Enabled = false };
        var settings = new WeatherSettings();
        var service = new DecorationService(folder);
        var main = FrostsillWindow.Create(host, service, folder, () => { }, settings, toys, sound,
            settings.NotifyChanged, "Frostsill.exe", "Weather", () => { });
        var grid = (Grid)main.Content;
        grid.Background = AppTheme.Current.WindowBackground;
        grid.SetValue(TextBlock.ForegroundProperty, AppTheme.Current.TextPrimary);
        void Snapshot(FrameworkElement element, string name, int width, int height)
        {
            LayoutElement(element, width, height);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            if (Environment.GetEnvironmentVariable("FROSTSILL_TEST_IMAGES") == "1")
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(Path.GetTempPath(), name + ".png"));
                png.Save(output);
            }
        }
        Snapshot(grid, "weather", 960, 700);
        var panel = Descendants<WeatherPanel>(grid).Single();
        panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var choices = Descendants<RadioButton>(panel).ToArray();
        Assert(choices.Length == 16 && choices.All(c => c.Focusable && AutomationProperties.GetName(c).Length > 0), "Missing keyboard choices");
        Assert(choices.Count(c => c.IsChecked == true) == 3, "Each group needs a selection");
        void Click(ButtonBase item) => item.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        foreach (var mode in Enum.GetValues<WeatherEffect>())
        {
            Click(choices.Single(c => AutomationProperties.GetName(c) == mode.ToString()));
            Assert(settings.Effect == mode.ToString(), "Effect choice did not reach settings");
            Assert(choices.Count(c => c.IsChecked == true) == 3, "Selection state lost");
            LayoutElement(grid, 960, 700);
        }
        Click(choices.Single(c => AutomationProperties.GetName(c) == "Snowball"));
        Assert(settings.Tool == SnowTool.Snowball && choices.Count(c => c.IsChecked == true) == 3, "Snowball tool did not reach settings");
        var buttons = Descendants<Button>(panel).ToArray();
        var tiles = buttons.Where(b => AutomationProperties.GetName(b).StartsWith("Place ")).ToArray();
        Assert(tiles.Length == 19, "Missing toy buttons");
        Click(tiles[1]);
        Click(tiles[2]);
        Assert(toys.Count == 2 && toys.GetPlacedToys().All(t => t.ScreenId == "D1"), "Toy placed on the wrong screen");
        var first = toys.GetPlacedToys()[0].Id;
        Click(buttons.Single(b => AutomationProperties.GetName(b) == "Remove last toy"));
        Assert(toys.GetPlacedToys().Single().Id == first, "Wrong toy removed");
        Click(buttons.Single(b => Equals(b.Content, "Pause")));
        Assert(!settings.Enabled && buttons.Any(b => Equals(b.Content, "Resume")), "Pause did not update");
        settings.Enabled = true;
        settings.Effect = "Petals";
        panel.Refresh();
        ApplyTestTheme(app, false, false);
        grid.Background = AppTheme.Current.WindowBackground;
        grid.SetValue(TextBlock.ForegroundProperty, AppTheme.Current.TextPrimary);
        Snapshot(grid, "weather-small", 720, 480);
        LayoutElement(grid, 720, 480);
        foreach (var tool in Descendants<RadioButton>(panel).Where(c => AutomationProperties.GetName(c) is "Glove" or "Shovel" or "Snowball"))
            Assert(tool.ActualWidth >= 90, $"{AutomationProperties.GetName(tool)} is too narrow for its label ({tool.ActualWidth:F0}).");
        Snapshot(grid, "weather-tall", 720, 900);
        var tray = new TrayPopover(settings, host, toys, settings.NotifyChanged, () => { }, _ => { }, () => { });
        var card = (FrameworkElement)tray.Content;
        Snapshot(card, "tray", 420, 624);
        Snapshot(card, "tray-short", 374, 424);
        var scroll = Descendants<ScrollViewer>(card).First();
        Assert(scroll.ScrollableHeight > 0, "Short menu cannot scroll");
        Assert(Descendants<Button>(card).Any(b => Equals(b.Content, "Open Frostsill") && b.ActualHeight > 0), "Missing main link");
        var trayPanel = Descendants<WeatherPanel>(card).Single();
        trayPanel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        Descendants<Slider>(trayPanel).Single().Value = 0.65;
        Assert(Descendants<Slider>(panel).Single().Value == 0.65, "Main and tray volumes differ");
        trayPanel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        tray.Close();
        foreach (string section in new[] { "Decorations", "Wallpapers", "Settings", "Guide" })
        {
            FrostsillWindow.SelectSection(main, section);
            LayoutElement(grid, 730, 496);
            if (section == "Wallpapers")
            {
                var library = Descendants<WallpaperPanel>(grid).Single();
                new GalleryContext().Load(library);
                Assert(!AppTheme.Current.IsDark, "Gallery changed the active theme");
                LayoutElement(grid, 730, 496);
                Assert(Descendants<System.Windows.Shapes.Rectangle>(library).Count(r => r.Fill is ImageBrush) >= 12,
                    "Expected two originals and ten procedural scenes");
            }
            Snapshot(grid, section, 730, 496);
        }
        main.Close();
    }
}
