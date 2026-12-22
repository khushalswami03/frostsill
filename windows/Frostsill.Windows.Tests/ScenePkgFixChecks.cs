using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Frostsill.Core;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Wallpapers;

internal static class ScenePkgFixChecks
{
    public static void Run()
    {
        WithTempDirectory(TestDesktopWallpaperAtomicBackupInDataDirectory);
        Console.WriteLine("PASS DesktopWallpaper writes atomic backup in custom dataDirectory without leftover temp files");

        WithTempDirectory(TestDecorationServicePreservesCorruptScenesBackup);
        Console.WriteLine("PASS DecorationService preserves corrupt scenes.json as scenes.json.bak");

        TestExplorerIconGeometryIntersectsScreen();
        Console.WriteLine("PASS ExplorerIconGeometry.IntersectsScreen detects icons straddling monitor edges");

        TestDecorationServiceIconPollTimeout();
        Console.WriteLine("PASS DecorationService.PollWithTimeout bounds stalled icon polling");

        WithTempDirectory(TestScenePanelAndEditorAutomationNames);
        Console.WriteLine("PASS ScenePanel and SceneEditor expose UIA names and offset top light-joint badges");
    }

    private static void TestDesktopWallpaperAtomicBackupInDataDirectory(string folder)
    {
        var customDir = Path.Combine(folder, "custom-data");
        var expectedPath = Path.Combine(Path.GetFullPath(customDir), "previous-wallpaper.json");
        Assert(string.Equals(DesktopWallpaper.BackupPathFor(customDir), expectedPath, StringComparison.OrdinalIgnoreCase),
            "BackupPathFor must target previous-wallpaper.json inside the supplied dataDirectory.");

        var library = new WallpaperLibrary(customDir);
        Assert(string.Equals(library.BackupPath, expectedPath, StringComparison.OrdinalIgnoreCase),
            "WallpaperLibrary.BackupPath must match DesktopWallpaper.BackupPathFor.");
        Assert(!DesktopWallpaper.CanRestorePreviousFor(customDir),
            "Empty dataDirectory must not report a restorable backup.");

        Assert(DesktopWallpaper.SaveBackupIfNeeded("MON-A", _ => @"C:\Wallpapers\winter.jpg", library.BackupPath),
            "Initial wallpaper backup should be saved.");
        Assert(DesktopWallpaper.CanRestorePreviousFor(customDir),
            "Saved backup must be reported by CanRestorePreviousFor.");

        // Overwrite via SaveBackupFile atomically and verify no leftover .tmp files remain.
        var backup = DesktopWallpaper.LoadBackupFile(library.BackupPath)!;
        backup.Monitors["MON-B"] = @"C:\Wallpapers\aurora.jpg";
        DesktopWallpaper.SaveBackupFile(library.BackupPath, backup);

        var reloaded = DesktopWallpaper.LoadBackupFile(library.BackupPath);
        Assert(reloaded is not null &&
               reloaded.Monitors["MON-A"] == @"C:\Wallpapers\winter.jpg" &&
               reloaded.Monitors["MON-B"] == @"C:\Wallpapers\aurora.jpg",
            "Atomic wallpaper backup overwrite must preserve all monitor entries.");
        Assert(Directory.GetFiles(customDir, "*.tmp").Length == 0,
            "Atomic wallpaper backup must not leave leftover .tmp files.");
    }

    private static void TestDecorationServicePreservesCorruptScenesBackup(string folder)
    {
        var scenesPath = Path.Combine(folder, "scenes.json");
        var backupPath = scenesPath + ".bak";
        var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);

        // 1. Malformed JSON must fall back to empty and preserve scenes.json.bak.
        const string brokenJson = "{ not valid json";
        File.WriteAllText(scenesPath, brokenJson);
        var service = new DecorationService(folder);
        var scene = service.Scene(screen.Id);
        Assert(scene.Props.Count == 0 && scene.Lights.Count == 0, "Corrupt scenes.json must fall back to empty scene.");
        Assert(File.Exists(backupPath) && File.ReadAllText(backupPath) == brokenJson,
            "Corrupt scenes.json must be preserved verbatim as scenes.json.bak.");

        // 2. Unsupported schema version must also be preserved.
        File.Delete(backupPath);
        const string badVersion = "{\"version\":99,\"scenes\":{}}";
        File.WriteAllText(scenesPath, badVersion);
        var badVersionService = new DecorationService(folder);
        var badVersionScene = badVersionService.Scene(screen.Id);
        Assert(badVersionScene.Props.Count == 0 && badVersionScene.Lights.Count == 0,
            "Invalid schema version must fall back to empty scene.");
        Assert(File.Exists(backupPath) && File.ReadAllText(backupPath) == badVersion,
            "Invalid schema scenes.json must be preserved as scenes.json.bak.");

        // 3. Truncated 1-byte file must also be preserved.
        File.Delete(backupPath);
        File.WriteAllText(scenesPath, "{");
        var shortService = new DecorationService(folder);
        Assert(shortService.Scene(screen.Id).Props.Count == 0, "Truncated scenes.json must fall back to empty scene.");
        Assert(File.Exists(backupPath) && File.ReadAllText(backupPath) == "{",
            "Truncated scenes.json must be preserved as scenes.json.bak.");

        // 4. Subsequent valid save must leave scenes.json.bak intact.
        var preset = shortService.Catalog.CreatePreset(DecorationPreset.ChristmasTree, screen, []);
        shortService.Save(screen.Id, preset);
        Assert(File.Exists(backupPath) && File.ReadAllText(backupPath) == "{",
            "Valid save must not erase previously preserved scenes.json.bak.");
        Assert(new DecorationService(folder).Scene(screen.Id).Props.Count == preset.Props.Count,
            "Valid save after corruption must persist and reload cleanly.");
    }

    private static void TestExplorerIconGeometryIntersectsScreen()
    {
        var leftMonitor = new DesktopScreen("L", "Left", 0, 0, 1920, 1080, 1f);
        var rightMonitor = new DesktopScreen("R", "Right", 1920, 0, 1920, 1080, 1f);

        // Straddling the seam between left and right monitors.
        var seamIcon = new Rect(1900, 100, 64, 64);
        Assert(ExplorerIconGeometry.IntersectsScreen(seamIcon, leftMonitor),
            "Seam-straddling icon must intersect left monitor.");
        Assert(ExplorerIconGeometry.IntersectsScreen(seamIcon, rightMonitor),
            "Seam-straddling icon must intersect right monitor.");

        // Straddling the far-left edge (negative Left, positive overlap).
        var negativeEdgeIcon = new Rect(-20, 50, 64, 64);
        Assert(ExplorerIconGeometry.IntersectsScreen(negativeEdgeIcon, leftMonitor),
            "Icon straddling negative left edge must still match left monitor.");
        Assert(!ExplorerIconGeometry.IntersectsScreen(negativeEdgeIcon, rightMonitor),
            "Far-left icon must not match right monitor.");

        // Fully outside / invalid inputs.
        Assert(!ExplorerIconGeometry.IntersectsScreen(new Rect(-200, 50, 64, 64), leftMonitor),
            "Off-screen icon must not match monitor.");
        Assert(!ExplorerIconGeometry.IntersectsScreen(Rect.Empty, leftMonitor),
            "Empty rect must not match monitor.");
    }

    private static void TestDecorationServiceIconPollTimeout()
    {
        using var gate = new ManualResetEventSlim(false);
        try
        {
            var result = DecorationService.PollWithTimeout(
                () =>
                {
                    gate.Wait(TimeSpan.FromSeconds(5));
                    return new Dictionary<string, IReadOnlyList<Body>>(StringComparer.OrdinalIgnoreCase);
                },
                TimeSpan.FromMilliseconds(80)).GetAwaiter().GetResult();
            Assert(result is null, "Stalled reader must return null when timeout elapses.");
        }
        finally
        {
            gate.Set();
        }
    }

    private static void TestScenePanelAndEditorAutomationNames(string folder)
    {
        var app = EnsureFrostsillAppLoaded();
        ApplyTheme(app, dark: true, highContrast: false);

        var screen = new DesktopScreen("D1", "Display 1", 0, 0, 1280, 800, 1f);
        var host = CreateMinimalHeadlessHost(screen);
        var service = new DecorationService(folder);
        service.Attach(host);

        var panel = new ScenePanel(service, host);
        LayoutElement(panel, 760, 540);
        var panelDisplays = Descendants<ComboBox>(panel).ToArray();
        Assert(panelDisplays.Length >= 1 &&
               panelDisplays.All(combo => !string.IsNullOrWhiteSpace(AutomationProperties.GetName(combo))),
            "ScenePanel display picker must expose a non-empty AutomationProperties.Name.");

        var editor = new SceneEditor(service, host, service.Catalog);
        LayoutElement(editor, 1080, 700);
        var editorFlags = BindingFlags.NonPublic | BindingFlags.Instance;
        var editorDisplays = Descendants<ComboBox>(editor).OfType<SceneDisplayPicker>().Single();
        Assert(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(editorDisplays)),
            "SceneEditor display picker must expose a non-empty AutomationProperties.Name.");

        // Add and select a prop to inspect prop inspector controls and canvas item UIA name.
        var firstAssetId = service.Catalog.Pieces[0].Id;
        typeof(SceneEditor).GetMethod("AddProp", editorFlags)!
            .Invoke(editor, [firstAssetId, new Point(400, 800), DecorationSupport.DesktopEdge]);
        LayoutElement(editor, 1080, 700);

        var propSliders = Descendants<Slider>(editor).ToArray();
        var propInspectorCombos = Descendants<ComboBox>(editor).Where(c => c is not SceneDisplayPicker).ToArray();
        Assert(propSliders.Length == 1 && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(propSliders[0])),
            "Prop scale slider must expose AutomationProperties.Name.");
        Assert(propInspectorCombos.Length == 1 && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(propInspectorCombos[0])),
            "Prop surface combo box must expose AutomationProperties.Name.");

        var canvas = (Canvas)typeof(SceneEditor).GetField("canvas", editorFlags)!.GetValue(editor)!;
        var propImage = Descendants<Image>(canvas).FirstOrDefault(img => img.Tag is Guid);
        Assert(propImage is not null && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(propImage)),
            "Canvas prop image must expose AutomationProperties.Name.");

        // Add and select a light strand anchored at top edge to inspect light controls and badge offsets.
        typeof(SceneEditor).GetMethod("AddLights", editorFlags)!.Invoke(editor, null);
        LayoutElement(editor, 1080, 700);

        var lightSliders = Descendants<Slider>(editor).ToArray();
        var lightCombos = Descendants<ComboBox>(editor).Where(c => c is not SceneDisplayPicker).ToArray();
        Assert(lightSliders.Length == 1 && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(lightSliders[0])),
            "Light slack slider must expose AutomationProperties.Name.");
        Assert(lightCombos.Length == 1 && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(lightCombos[0])),
            "Light palette combo box must expose AutomationProperties.Name.");

        var handles = canvas.Children.OfType<Grid>()
            .Where(g => g.ToolTip is string tip && tip.StartsWith("Light joint ", StringComparison.Ordinal))
            .ToArray();
        Assert(handles.Length >= 2, "Expected light joint handles on canvas.");
        var origin = (Point)typeof(SceneEditor).GetMethod("CanvasOrigin", editorFlags)!.Invoke(editor, [screen])!;
        foreach (var handle in handles)
        {
            Assert(!string.IsNullOrWhiteSpace(AutomationProperties.GetName(handle)),
                "Light joint handle must expose AutomationProperties.Name.");
            Assert(Canvas.GetTop(handle) >= origin.Y + 20.0 - 0.5,
                $"Light joint badge should stay below top preview bar (top={Canvas.GetTop(handle):F1}, originY={origin.Y:F1}).");
        }
    }

    private static Application EnsureFrostsillAppLoaded()
    {
        if (Application.Current is { } existing && existing.Resources.Contains("ThemedControlStyles"))
            return existing;
        var frostsillAssembly = typeof(Frostsill.Windows.App).Assembly;
        typeof(Application).GetField("_resourceAssembly", BindingFlags.Static | BindingFlags.NonPublic)?.SetValue(null, frostsillAssembly);
        var app = Application.Current ?? new Frostsill.Windows.App();
        if (app is Frostsill.Windows.App frostsillApp && !app.Resources.Contains("ThemedControlStyles"))
            frostsillApp.InitializeComponent();
        return app;
    }

    private static void ApplyTheme(Application app, bool dark, bool highContrast)
    {
        var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var palette = AppTheme.PaletteFor(dark, highContrast);
        var styles = app.Resources["ThemedControlStyles"] as ResourceDictionary;
        typeof(AppTheme).GetField("application", flags)!.SetValue(null, app);
        typeof(AppTheme).GetField("themedStyles", flags)!.SetValue(null, styles);
        typeof(AppTheme).GetProperty("Current", flags)!.SetValue(null, palette);
        typeof(AppTheme).GetProperty("SystemMenuCurrent", flags)!.SetValue(null, palette);
        typeof(AppTheme).GetMethod("SyncThemedControlStyles", flags)!.Invoke(null, [app.Resources, !highContrast]);
        typeof(AppTheme).GetMethod("WritePalette", flags)!.Invoke(null, [app.Resources, palette]);
    }

    private static DesktopHost CreateMinimalHeadlessHost(DesktopScreen screen)
    {
        var flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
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

    private static void LayoutElement(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject item)
    {
        if (item is T value) yield return value;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(item, i))) yield return child;
    }

    private static void WithTempDirectory(Action<string> action)
    {
        var dir = Directory.CreateTempSubdirectory("frostsill-scenepkg-").FullName;
        try { action(dir); }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
