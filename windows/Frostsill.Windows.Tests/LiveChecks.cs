using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;

// Standalone opt-in STA run. Only Frostsill's own visuals are rasterized, in memory.
// No desktop capture, synthetic mouse/keyboard events, or user settings.
internal static class LiveChecks
{
    private sealed record Check(string Description, Func<bool> Ready);

    public static int Run()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var folder = Directory.CreateTempSubdirectory("frostsill-live-");
        try
        {
            using var sequence = Scenario(app, Path.Combine(folder.FullName, "toys.json")).GetEnumerator();
            var timer = new DispatcherTimer(DispatcherPriority.Normal, app.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(70)
            };
            var clock = Stopwatch.StartNew();
            var stepStart = TimeSpan.Zero;
            Check? pending = null;
            bool finished = false;

            void Finish(Exception? failure)
            {
                if (finished) return;
                finished = true;
                timer.Stop();
                try { sequence.Dispose(); }
                catch (Exception e) { failure ??= e; }
                if (failure != null) Console.Error.WriteLine($"FAIL live check '{pending?.Description}' {failure}");
                app.Shutdown(failure is null ? 0 : 1);
            }

            app.DispatcherUnhandledException += (_, e) =>
            {
                e.Handled = true;
                app.Dispatcher.BeginInvoke(() => Finish(e.Exception));
            };
            timer.Tick += (_, _) =>
            {
                try
                {
                    if (clock.Elapsed > TimeSpan.FromSeconds(36) ||
                        clock.Elapsed - stepStart > TimeSpan.FromSeconds(4))
                        throw new TimeoutException("No matching desktop frame before the deadline.");
                    if (pending != null)
                    {
                        if (!pending.Ready()) return;
                        Console.WriteLine($"PASS {pending.Description}");
                    }
                    if (!sequence.MoveNext()) { Finish(null); return; }
                    pending = sequence.Current;
                    stepStart = clock.Elapsed;
                }
                catch (Exception e) { Finish(e); }
            };
            app.Startup += (_, _) => timer.Start();
            return app.Run();
        }
        finally { folder.Delete(recursive: true); }
    }

    private static IEnumerable<Check> Scenario(Application app, string toyPath)
    {
        var options = new DesktopOptions(true, Snowfall.Steady, new Vector2(0.1f, 0), SnowTool.Glove,
            Effect: WeatherEffect.Clear, Preset: WeatherPreset.Heavy, FullscreenSnow: true,
            PointerShakeGlobe: false, FrameRateLimit: 30, OverApps: true, WeatherOpacity: 0.65);
        var toys = new ToyEngine(new ToyStore(toyPath));
        using var host = new DesktopHost(() => options, toys, sound: null);
        var screen = host.Screens.OrderBy(s => Math.Abs(s.Left) + Math.Abs(s.Top)).First();
        var layers = app.Windows.Cast<Window>().ToArray();
        var overlay = layers.Single(w => IsOn(w, screen));
        var view = (FrameworkElement)overlay.Content;
        var display = new Rect(0, 0, screen.Width / screen.Scale, screen.Height / screen.Scale);
        var frames = 0;
        bool reducedMotion = false;
        SnowTool activeTool = default;
        Vector2 wind = default;
        host.Frame += context =>
        {
            if (context.Screen.Id == screen.Id)
            {
                frames++;
                reducedMotion = context.ReducedMotion;
                activeTool = context.Tool;
                wind = context.Wind;
            }
        };
        Window? PlayLayer() => app.Windows.Cast<Window>().SingleOrDefault(w => w.IsVisible && !layers.Contains(w));
        bool Rendered() => frames >= 3 && overlay.IsVisible && view.ActualWidth > 0;
        yield return new("Live weather has one nonactivating, click-through topmost window per display",
            () => Rendered() && layers.Length == host.Screens.Count && layers.All(w => CorrectStyles(w, true)));
        yield return new("Clear mode paints no weather on the live screen",
            () => PeakAlpha(view, display) == 0 && PlayLayer() is null);

        if (reducedMotion)
            Console.WriteLine("SKIP Windows reduced motion suppresses automatic ambient particles");
        else
        {
            foreach (var effect in Enum.GetValues<WeatherEffect>())
            {
                if (effect == WeatherEffect.Clear) continue;
                options = options with { Effect = effect };
                host.Clear();
                frames = 0;
                yield return new($"Live {effect} renders visible pixels after the effect switch",
                    () => Rendered() && PeakAlpha(view, display) > 0);
            }
        }

        options = options with { Effect = WeatherEffect.Clear };
        frames = 0;
        yield return new("Switching from ambient weather to Clear removes the previous effect",
            () => Rendered() && PeakAlpha(view, display) == 0);
        options = options with { WeatherOpacity = 0.25 };
        host.TriggerSnowGlobe();
        frames = 0;
        yield return new("Snow globe draws at the selected low weather opacity",
            () => Rendered() && PeakAlpha(view, display) is > 0 and <= 70);
        options = options with { WeatherOpacity = 0.95 };
        frames = 0;
        yield return new("Changing opacity brightens the active snow globe",
            () => Rendered() && PeakAlpha(view, display) > 90);
        host.Clear();
        host.TriggerPlough();
        frames = 0;
        yield return new("Snow plough enters the visible desktop",
            () => Rendered() && PeakAlpha(view, display) > 0);
        host.Clear();
        frames = 0;
        yield return new("Clear removes the active plough and its trail",
            () => Rendered() && PeakAlpha(view, display) == 0);

        // The host reads its options on each live frame. Use a stationary toy in the
        // middle of the work area so the taskbar and monitor edges do not affect it.
        var origin = new Vector2((float)display.Width * 0.36f, (float)display.Height * 0.52f);
        var id = toys.SpawnSnowOwlAt(screen, origin);
        var snapshots = new List<RuntimeToy>();
        Rect ToyBox()
        {
            toys.SnapshotScreen(screen, snapshots);
            return snapshots.Single(t => t.Id == id).HitBounds;
        }
        static Vector2 Center(Rect box) => new((float)(box.X + box.Width / 2), (float)(box.Y + box.Height / 2));
        static Rect Sample(Vector2 point) => new(point.X - 4, point.Y - 4, 8, 8);
        var original = Center(ToyBox());
        options = options with { WeatherOpacity = 0.2 };
        frames = 0;
        yield return new("Over-app toy remains visible at full opacity with play disabled",
            () => Rendered() && PlayLayer() is null && PeakAlpha(view, ToyBox()) > 190);

        var overWindow = host.GetBodies(screen).Any(b => b.Kind is BodyKind.Window or BodyKind.Cover && b.Contains(original));
        options = options with { OverApps = false, BehindWindows = true };
        frames = 0;
        yield return new("Desktop mode lowers the weather window and keeps controls hidden",
            () => Rendered() && !overlay.Topmost && PlayLayer() is null);
        if (overWindow && host.GetBodies(screen).Any(b => b.Kind is BodyKind.Window or BodyKind.Cover && b.Contains(original)))
            yield return new("Desktop mode clips the toy behind an open window",
                () => PeakAlpha(view, Sample(original)) == 0);

        options = options with { OverApps = true, BehindWindows = false, PlayOverApps = true };
        frames = 0;
        yield return new("Play mode shows a nonactivating input layer only on the display with toys",
            () => Rendered() && CorrectStyles(overlay, true) && PlayLayer() is { } w &&
                IsOn(w, screen) && CorrectStyles(w, false) && PeakAlpha(view, Sample(original)) > 0);
        var destination = original + new Vector2((float)display.Width * 0.28f, 0);
        yield return new("Play layer has a target on the toy and zero alpha away from it",
            () => PlayLayer() is { } w && PeakAlpha(w, Sample(original)) > 0 && PeakAlpha(w, Sample(destination)) == 0);

        if (!toys.BeginDrag(screen, original, out var active) || active != id ||
            !toys.DragTo(id, screen, destination) || !toys.EndDrag(id))
            throw new InvalidOperationException("Could not reposition the test toy.");
        var moved = Center(ToyBox());
        frames = 0;
        yield return new("Moving the toy moves the live input target and clears its previous position",
            () => Rendered() && PlayLayer() is { } w && PeakAlpha(w, Sample(original)) == 0 &&
                PeakAlpha(w, Sample(moved)) > 0 && PeakAlpha(view, Sample(moved)) > 0);

        options = options with { PlayOverApps = false };
        frames = 0;
        yield return new("Disabling play removes the input layer while leaving the toy visible",
            () => Rendered() && PlayLayer() is null && PeakAlpha(view, Sample(moved)) > 0);
        options = options with { PlayOverApps = true };
        yield return new("Re-enabling play restores the toy target",
            () => PlayLayer() is { } w && PeakAlpha(w, Sample(moved)) > 0);

        options = options with { Enabled = false };
        bool Hidden() => app.Windows.Cast<Window>().All(w => !w.IsVisible);
        yield return new("Pause hides every weather and play window", Hidden);
        var pausedFrames = frames;
        var paused = Stopwatch.StartNew();
        yield return new("Paused overlays remain idle through a wake poll",
            () => paused.ElapsedMilliseconds > 500 && Hidden() && frames == pausedFrames);
        options = options with { Enabled = true, Tool = SnowTool.Shovel, Wind = new Vector2(-0.35f, 0.2f) };
        frames = 0;
        yield return new("Resume restores drawing and play with the updated tool and wind",
            () => Rendered() && activeTool == options.Tool && wind == options.Wind &&
                PlayLayer() is { } w && PeakAlpha(w, Sample(moved)) > 0 && PeakAlpha(view, Sample(moved)) > 0);
        if (!toys.Remove(id)) throw new InvalidOperationException("Could not remove the test toy.");
        frames = 0;
        yield return new("Removing the last toy clears the weather canvas and input target",
            () => Rendered() && PlayLayer() is null && PeakAlpha(view, display) == 0);

        if (!reducedMotion)
        {
            // Pretend to hold Ctrl+Alt over the taskbar snow, roll a ball along it and let go on the move.
            var ground = host.GetBodies(screen).Where(b => b.Kind == BodyKind.Taskbar && b.Top > display.Height * 0.65)
                .Select(b => b.Top).DefaultIfEmpty((float)display.Height).Min() - 3;
            var hand = new Vector2((float)display.Width * 0.25f, ground);
            var pace = 0f;
            var button = false;
            var held = true;
            host.HandOverride = () =>
            {
                hand.X += pace;
                if (pace > 0) hand.Y -= pace * 0.12f;
                return new(screen.Left + (int)(hand.X * screen.Scale), screen.Top + (int)(hand.Y * screen.Scale), button, held, held);
            };
            options = options with { Effect = WeatherEffect.Snow, Tool = SnowTool.Glove, PlayOverApps = false, Wind = Vector2.Zero };
            frames = 0;
            yield return new("Holding Ctrl+Alt makes the snow under the pointer solid enough to grab",
                () => frames >= 12 && PlayLayer() is { } w && CorrectStyles(w, false) && PeakAlpha(w, Sample(hand)) > 0 &&
                    PeakAlpha(w, Sample(hand - new Vector2(0, 200))) == 0);
            var press = PlayLayer()!.GetType().GetMethod("Press", BindingFlags.Instance | BindingFlags.NonPublic)!;
            if (press.Invoke(PlayLayer(), [new Point(hand.X, hand.Y)]) is not true)
                throw new InvalidOperationException("The snow could not be picked up.");
            button = true;
            pace = 26f;
            frames = 0;
            yield return new("Rolling along the snow keeps hold of the ball", () => frames >= 16 && PlayLayer() is not null && toys.Count == 0);
            button = held = false;
            frames = 0;
            var flew = false;
            yield return new("Letting go on the move throws the snowball",
                () =>
                {
                    toys.SnapshotScreen(screen, snapshots);
                    return flew |= snapshots.Any(t => t.Kind == ToyKind.Snowball && t.InFlight);
                });
            yield return new("The thrown snowball bursts and nothing keeps catching clicks", () => toys.Count == 0 && PlayLayer() is null);

            // The Snowball tool needs no keys. Press on the very top of deep snow, where the ball used to fail.
            pace = 0;
            hand = new Vector2((float)display.Width * 0.25f, ground - 60);
            options = options with { Tool = SnowTool.Snowball };
            frames = 0;
            yield return new("The Snowball tool leaves the app above the snow alone", () => frames >= 6 && PlayLayer() is null);
            var bank = Simulation(host, screen);
            for (var i = 0; i < 400 && bank.DepthAt(null, hand.X) < 55; i++)
                for (var x = 0f; x <= display.Width; x += 60) bank.AddGroundSnow(x, 120, 300);
            var top = ground + 3 - bank.DepthAt(null, hand.X);
            if (bank.DepthAt(null, hand.X) < 45) throw new InvalidOperationException($"The bank is only {bank.DepthAt(null, hand.X):F0} deep.");
            hand.Y = top + 1;
            frames = 0;
            yield return new("The Snowball tool makes the top of deep snow catch a press without any keys",
                () => frames >= 4 && PlayLayer() is { } w && PeakAlpha(w, Sample(hand)) > 0);
            if (press.Invoke(PlayLayer(), [new Point(hand.X, hand.Y)]) is not true)
                throw new InvalidOperationException("The deep snow could not be picked up.");
            button = true;
            pace = 22f;
            frames = 0;
            yield return new("A ball rolls out of deep snow", () => frames >= 16 && PlayLayer() is not null);
            button = false;
            flew = false;
            yield return new("The ball from deep snow is thrown",
                () =>
                {
                    toys.SnapshotScreen(screen, snapshots);
                    return flew |= snapshots.Any(t => t.Kind == ToyKind.Snowball && t.InFlight);
                });
            host.HandOverride = null;
        }
        host.Dispose();
        yield return new("Disposing the desktop host closes every test window", () => app.Windows.Count == 0);
    }

    private static SnowSimulation Simulation(DesktopHost host, DesktopScreen screen)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var displays = (System.Collections.IDictionary)typeof(DesktopHost).GetField("_displays", any)!.GetValue(host)!;
        var runtime = displays[screen.Id]!;
        return (SnowSimulation)runtime.GetType().GetProperty("Simulation", any)!.GetValue(runtime)!;
    }

    // Repaint only the retained WPF drawing commands of our own overlay. Use a
    // thumbnail for an entire display and native DIP resolution for small samples.
    private static int PeakAlpha(Visual visual, Rect area)
    {
        var drawing = VisualTreeHelper.GetDrawing(visual);
        if (drawing is null) return 0;
        var scale = Math.Min(1, 800 / Math.Max(area.Width, area.Height));
        int width = (int)Math.Ceiling(area.Width * scale), height = (int)Math.Ceiling(area.Height * scale);
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var sample = new DrawingVisual();
        using (var dc = sample.RenderOpen())
        {
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, -area.X * scale, -area.Y * scale));
            dc.DrawDrawing(drawing);
            dc.Pop();
        }
        image.Render(sample);
        var pixels = new byte[width * height * 4];
        image.CopyPixels(pixels, width * 4, 0);
        int peak = 0;
        for (int i = 3; i < pixels.Length; i += 4) peak = Math.Max(peak, pixels[i]);
        return peak;
    }

    private static bool IsOn(Window w, DesktopScreen screen)
    {
        if (!w.IsVisible) return false;
        var origin = w.PointToScreen(new Point());
        return Math.Abs(origin.X - screen.Left) <= 2 && Math.Abs(origin.Y - screen.Top) <= 2;
    }

    private static bool CorrectStyles(Window window, bool passThrough)
    {
        const int topmost = 0x8, transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x08000000;
        const int required = topmost | toolWindow | layered | noActivate;
        var style = GetWindowLongW(new WindowInteropHelper(window).Handle, -20);
        return window.IsVisible && !window.IsActive && (style & required) == required &&
            ((style & transparent) != 0) == passThrough;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(IntPtr hwnd, int index);
}
