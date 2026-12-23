using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;
using Path = System.IO.Path;

internal static class LookPlanChecks
{
    public static void Run()
    {
        Check("WelcomeWindow has 4 pages matching Guide order and distinct Over apps icon", TestWelcomeAndGuide);
        Check("WelcomeWindow preview renders all steps in both Light and Dark themes", TestWelcomePreviewThemes);
        Check("WeatherPanel toy labels are >= 11.5 in both full and compact modes", TestToyLabelSizes);
        Check("SceneEditor light joint labels are >= 11", TestSceneEditorJointLabelSize);
        Check("WeatherPanel hosts moods, WindPad, PlacedToysPanel and preserves 16 radios / 1 slider", TestWeatherPanelControlsAndMoods);
        Check("FrostsillWindow displays version label 0.1.0 preview", TestFrostsillWindowVersionLabel);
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

    private static void TestWelcomeAndGuide()
    {
        var pages = WelcomeWindow.Pages;
        Assert(pages.Length == 4, $"Expected 4 WelcomeWindow pages, got {pages.Length}.");
        var last = pages[3];
        Assert(last.Title.Contains("Over apps", StringComparison.OrdinalIgnoreCase) &&
               last.Title.Contains("toys", StringComparison.OrdinalIgnoreCase),
            $"Page 4 title should mention Over apps and toys, got '{last.Title}'.");
        Assert(last.Detail.Contains("pass", StringComparison.OrdinalIgnoreCase) &&
               last.Detail.Contains("Ctrl+Alt", StringComparison.OrdinalIgnoreCase),
            $"Page 4 detail should explain click pass-through and Ctrl+Alt, got '{last.Detail}'.");

        WithTempDir(folder =>
        {
            var app = EnsureAppLoaded();
            ApplyTheme(app, dark: false, highContrast: false);
            var screen = new DesktopScreen("D1", "Display 1", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHost(screen);
            var service = new DecorationService(folder);
            var window = FrostsillWindow.Create(host, service, folder, () => { });
            try
            {
                FrostsillWindow.SelectSection(window, "Guide");
                var root = (FrameworkElement)window.Content;
                LayoutElement(root, 960, 700);

                var groups = Descendants<GroupBox>(root).ToArray();
                var snowControls = groups.Single(g => Equals(g.Header, "Snow controls"));
                var snowHeadings = Descendants<TextBlock>((DependencyObject)snowControls.Content)
                    .Where(t => t.FontWeight == FontWeights.SemiBold)
                    .Select(t => t.Text)
                    .ToArray();
                for (int i = 0; i < pages.Length; i++)
                {
                    Assert(i < snowHeadings.Length && snowHeadings[i] == pages[i].Title,
                        $"Guide 'Snow controls' row {i} should match WelcomeWindow.Pages[{i}].Title ('{pages[i].Title}').");
                }

                var weatherAndToys = groups.Single(g => Equals(g.Header, "Weather and toys"));
                var rows = Descendants<Grid>(weatherAndToys)
                    .Where(g => g.ColumnDefinitions.Count == 2 && Descendants<System.Windows.Shapes.Path>(g).Any())
                    .Select(g => (
                        Heading: Descendants<TextBlock>(g).First().Text,
                        Geo: Descendants<System.Windows.Shapes.Path>(g).First().Data.ToString()))
                    .ToArray();

                var snowmanRow = rows.Single(r => r.Heading == "Build a snowman");
                Assert(rows.Any(r => r.Heading == "Throw snowballs"), "The guide must explain snowballs.");
                var overAppsRow = rows.Single(r => r.Heading == "Work under the weather");
                Assert(!string.Equals(snowmanRow.Geo, overAppsRow.Geo, StringComparison.Ordinal),
                    "'Work under the weather' must use a distinct icon from 'Build a snowman'.");
                Assert(rows.Select(r => r.Geo).Distinct(StringComparer.Ordinal).Count() == rows.Length,
                    "All rows in 'Weather and toys' should have distinct icons.");
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void TestWelcomePreviewThemes()
    {
        var app = EnsureAppLoaded();
        var window = WelcomeWindow.Create();
        try
        {
            var root = (FrameworkElement)window.Content;
            var next = Descendants<Button>(root).Single(b => Equals(b.Content, "Continue"));

            byte[] RenderCurrent(bool dark)
            {
                ApplyTheme(app, dark, highContrast: false);
                LayoutElement(root, 726, 362);
                var preview = Descendants<FrameworkElement>(root)
                    .First(e => e.GetType().Name == "Preview");
                preview.InvalidateVisual();
                LayoutElement(root, 726, 362);
                var bitmap = new RenderTargetBitmap(308, 204, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(preview);
                var pixels = new byte[308 * 204 * 4];
                bitmap.CopyPixels(pixels, 308 * 4, 0);
                return pixels;
            }

            byte[] darkLast = [];
            byte[] lightLast = [];
            for (int step = 0; step < WelcomeWindow.Pages.Length; step++)
            {
                var darkPixels = RenderCurrent(dark: true);
                var lightPixels = RenderCurrent(dark: false);
                Assert(darkPixels.Any(b => b != 0), $"Dark preview on step {step} rendered blank.");
                Assert(lightPixels.Any(b => b != 0), $"Light preview on step {step} rendered blank.");
                Assert(!darkPixels.SequenceEqual(lightPixels), $"Preview on step {step} must adapt between dark and light themes.");

                if (step == WelcomeWindow.Pages.Length - 1)
                {
                    darkLast = darkPixels;
                    lightLast = lightPixels;
                    Assert(Equals(next.Content, "Let it snow"), "Final WelcomeWindow button should say 'Let it snow'.");
                }
                else
                {
                    next.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
            }
            Assert(darkLast.Length > 0 && lightLast.Length > 0, "Step 4 preview did not render.");
        }
        finally
        {
            window.Close();
        }
    }

    private static void TestToyLabelSizes()
    {
        WithTempDir(folder =>
        {
            var app = EnsureAppLoaded();
            ApplyTheme(app, dark: true, highContrast: false);
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHost(screen);
            var toys = new ToyEngine(new ToyStore(Path.Combine(folder, "toys.json")));
            var settings = new WeatherSettings();

            foreach (var compact in new[] { false, true })
            {
                var panel = new WeatherPanel(settings, host, toys, settings.NotifyChanged, () => { }, compact);
                LayoutElement(panel, compact ? 390 : 720, compact ? 700 : 1200);
                var tiles = Descendants<Button>(panel)
                    .Where(b => AutomationProperties.GetName(b).StartsWith("Place ", StringComparison.Ordinal))
                    .ToArray();
                Assert(tiles.Length == 19, $"Expected 19 toy tiles (compact={compact}), got {tiles.Length}.");
                foreach (var tile in tiles)
                {
                    var label = Descendants<TextBlock>(tile).Single();
                    Assert(label.FontSize >= 11.5,
                        $"Toy label '{label.Text}' (compact={compact}) FontSize must be >= 11.5 (got {label.FontSize}).");
                }
            }
        });
    }

    private static void TestSceneEditorJointLabelSize()
    {
        WithTempDir(folder =>
        {
            var app = EnsureAppLoaded();
            ApplyTheme(app, dark: false, highContrast: false);
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHost(screen);
            var service = new DecorationService(folder);
            service.Attach(host);
            var editor = new SceneEditor(service, host, service.Catalog);
            LayoutElement(editor, 1010, 660);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(SceneEditor).GetMethod("AddLights", flags)!.Invoke(editor, null);
            LayoutElement(editor, 1010, 660);

            var handles = Descendants<Grid>(editor)
                .Where(g => AutomationProperties.GetName(g).StartsWith("Light joint ", StringComparison.Ordinal))
                .ToArray();
            Assert(handles.Length >= 2, $"Expected light joint handles in SceneEditor, got {handles.Length}.");
            foreach (var handle in handles)
            {
                var label = Descendants<TextBlock>(handle).Single();
                Assert(label.FontSize >= 11.0,
                    $"Light joint label '{label.Text}' FontSize must be >= 11 (got {label.FontSize}).");
            }
        });
    }

    private static void TestWeatherPanelControlsAndMoods()
    {
        WithTempDir(folder =>
        {
            var app = EnsureAppLoaded();
            ApplyTheme(app, dark: true, highContrast: false);
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHost(screen);
            var toys = new ToyEngine(new ToyStore(Path.Combine(folder, "toys.json")));
            using var sound = new SoundEngine { Enabled = false };
            var settings = new WeatherSettings();
            var service = new DecorationService(folder);
            var main = FrostsillWindow.Create(host, service, folder, () => { }, settings, toys, sound,
                settings.NotifyChanged, "Frostsill.exe", "Weather", () => { });
            try
            {
                var root = (FrameworkElement)main.Content;
                LayoutElement(root, 960, 720);
                var panel = Descendants<WeatherPanel>(root).Single();
                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

                // Invariants
                var radios = Descendants<RadioButton>(panel).ToArray();
                Assert(radios.Length == 16, $"Expected exactly 16 RadioButtons, got {radios.Length}.");
                Assert(Descendants<Slider>(panel).Count() == 1, "Expected exactly 1 Slider.");

                // Hosted controls
                var windPad = Descendants<WindPad>(panel).Single();
                Assert(windPad.Focusable, "Embedded WindPad must be focusable.");
                Assert(AutomationProperties.GetName(windPad).Contains("arrow keys", StringComparison.OrdinalIgnoreCase),
                    "Embedded WindPad AutomationProperties.Name must mention arrow keys.");
                Assert(Descendants<PlacedToysPanel>(panel).Count() == 1,
                    "Non-compact WeatherPanel must host exactly one PlacedToysPanel.");

                // Built-in mood buttons
                foreach (var mood in settings.AllMoods)
                {
                    Assert(Descendants<Button>(panel).Any(b => AutomationProperties.GetName(b) == mood.Name),
                        $"Missing button for mood '{mood.Name}'.");
                }

                // Apply a built-in mood
                var nonSnowMood = WeatherSettings.BuiltInMoods.First(m => m.Effect != settings.Effect || m.Preset != settings.Preset);
                Click(Descendants<Button>(panel).Single(b => AutomationProperties.GetName(b) == nonSnowMood.Name));
                Assert(settings.Effect == nonSnowMood.Effect && settings.Preset == nonSnowMood.Preset,
                    $"Clicking mood '{nonSnowMood.Name}' did not apply it.");

                // Save validation & user mood lifecycle
                var nameBox = Descendants<TextBox>(panel).Single(t => AutomationProperties.GetName(t) == "New mood name");
                var saveButton = Descendants<Button>(panel).Single(b => AutomationProperties.GetName(b) == "Save current as mood");

                nameBox.Text = "   ";
                Click(saveButton);
                Assert(Descendants<TextBlock>(panel).Any(t => t.Text == "Name required" && t.Visibility == Visibility.Visible),
                    "Saving empty mood name should display 'Name required'.");

                nameBox.Text = WeatherSettings.BuiltInMoods[0].Name;
                Click(saveButton);
                Assert(Descendants<TextBlock>(panel).Any(t => t.Text == "Built-in name" && t.Visibility == Visibility.Visible),
                    "Saving a built-in mood name should display 'Built-in name'.");

                nameBox.Text = "Evening test";
                Click(saveButton);
                LayoutElement(root, 960, 720);
                Assert(settings.Moods.Any(m => m.Name == "Evening test"), "User mood was not saved.");
                Assert(Descendants<Button>(panel).Any(b => AutomationProperties.GetName(b) == "Evening test"),
                    "Saved user mood button did not appear.");

                var removeBtn = Descendants<Button>(panel).Single(b => AutomationProperties.GetName(b) == "Remove mood Evening test");
                Click(removeBtn);
                LayoutElement(root, 960, 720);
                Assert(!settings.Moods.Any(m => m.Name == "Evening test"), "User mood was not removed.");

                // Full mood list hint
                for (int i = 0; i < WeatherSettings.MaxMoods; i++)
                    settings.SaveMood(settings.CaptureMood($"Mood {i + 1}"));
                settings.NotifyChanged();
                nameBox.Text = "One too many";
                Click(saveButton);
                Assert(Descendants<TextBlock>(panel).Any(t => t.Text == "Mood list full" && t.Visibility == Visibility.Visible),
                    "Saving beyond MaxMoods should display 'Mood list full'.");

                // Wind reset button
                settings.SetWind(new Vector2(0.5f, 0.25f));
                settings.NotifyChanged();
                windPad.SyncWind(settings.Wind);
                var resetWind = Descendants<Button>(panel).Single(b => AutomationProperties.GetName(b) == "Clear wind");
                Click(resetWind);
                Assert(settings.Wind.LengthSquared() < 1e-6f, "Clear wind button did not reset wind to zero.");

                panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
            }
            finally
            {
                main.Close();
            }
        });
    }

    private static void TestFrostsillWindowVersionLabel()
    {
        WithTempDir(folder =>
        {
            var app = EnsureAppLoaded();
            ApplyTheme(app, dark: true, highContrast: false);
            var screen = new DesktopScreen("D1", "Primary", 0, 0, 1280, 800, 1f);
            var host = CreateMinimalHost(screen);
            var service = new DecorationService(folder);
            var window = FrostsillWindow.Create(host, service, folder, () => { });
            try
            {
                var root = (FrameworkElement)window.Content;
                LayoutElement(root, 960, 700);
                Assert(Descendants<TextBlock>(root).Any(t => t.Text == "0.1.0 preview"),
                    "FrostsillWindow must display '0.1.0 preview'.");
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void Click(ButtonBase button) =>
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static IEnumerable<T> Descendants<T>(DependencyObject item)
    {
        if (item is T value) yield return value;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(item); i++)
            foreach (var child in Descendants<T>(VisualTreeHelper.GetChild(item, i)))
                yield return child;
    }

    private static void LayoutElement(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    private static Application EnsureAppLoaded()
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
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var palette = AppTheme.PaletteFor(dark, highContrast);
        var styles = app.Resources["ThemedControlStyles"] as ResourceDictionary;
        typeof(AppTheme).GetField("application", flags)!.SetValue(null, app);
        typeof(AppTheme).GetField("themedStyles", flags)!.SetValue(null, styles);
        typeof(AppTheme).GetProperty("Current", flags)!.SetValue(null, palette);
        typeof(AppTheme).GetProperty("SystemMenuCurrent", flags)!.SetValue(null, palette);
        typeof(AppTheme).GetMethod("SyncThemedControlStyles", flags)!.Invoke(null, [app.Resources, !highContrast]);
        typeof(AppTheme).GetMethod("WritePalette", flags)!.Invoke(null, [app.Resources, palette]);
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

    private static void WithTempDir(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("frostsill-look-").FullName;
        try { test(folder); }
        finally
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
