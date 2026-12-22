using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Frostsill.Core;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;
using Tray = System.Windows.Forms;

namespace Frostsill.Windows;

public partial class App : Application
{
    private readonly string dataDirectory = DataDirectory();
    private readonly PackageUpdater updater = new();
    private Mutex? instance;
    private EventWaitHandle? openSignal;
    private RegisteredWaitHandle? signalWait;
    private DispatcherTimer? updateTimer;
    private WeatherSettings settings = new();
    private DesktopOptions desktopOptions;
    private readonly DispatcherTimer saveDelay = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private ToyEngine? toys;
    private SoundEngine? sound;
    private DesktopHost? desktop;
    private DecorationService? decorations;
    private Tray.NotifyIcon? icon;
    private System.Drawing.Icon? trayArt;
    private TrayPopover? popover;
    private Window? main;
    private Window? wind;
    private Window? welcome;
    private Window? crashNotice;
    private HwndSource? hotkeySource;
    private bool pauseHotkeyRegistered;
    private bool exiting;

    private const int PauseHotkeyId = 0x534E;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_S = 0x53;
    private const int WM_HOTKEY = 0x0312;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(false, @"Local\Frostsill.Windows", out var first);
        openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Frostsill.Windows.Open");
        if (!first)
        {
            try { openSignal.Set(); }
            catch (Exception) { }
            openSignal.Dispose();
            openSignal = null;
            instance.Dispose();
            instance = null;
            Shutdown();
            return;
        }

        CrashLog.Initialize(dataDirectory);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        AppTheme.Initialize(this);
        settings = WeatherSettings.Load(dataDirectory);
        toys = new ToyEngine(new ToyStore(Path.Combine(dataDirectory, "toys.json")));
        sound = new SoundEngine { Enabled = settings.SoundEnabled, Volume = settings.SoundVolume };
        saveDelay.Tick += (_, _) => Save();
        desktopOptions = BuildDesktopOptions();
        // Wind changes continuously during a drag. Other settings change only on user input.
        desktop = new DesktopHost(() => desktopOptions with { Wind = settings.Wind }, toys, sound);
        desktop.RenderError += CrashLog.Log;
        decorations = new DecorationService(dataDirectory);
        decorations.Attach(desktop);
        desktop.Frame += decorations.Render;
        CreateTray();
        SyncPauseHotkey(out _);
        if (CrashLog.ConsumeCrashFlag())
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ShowCrashNotice);
        signalWait = ThreadPool.RegisterWaitForSingleObject(openSignal, (_, _) =>
        {
            if (exiting || Dispatcher.HasShutdownStarted) return;
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (!exiting) OpenFrostsill();
            });
        }, null, Timeout.Infinite, false);

        if (Portable)
        {
            OpenFrostsill();
            return;
        }
        if (!settings.SawWalkthrough)
        {
            settings.SawWalkthrough = true;
            Save();
            OpenWelcome();
        }

        updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(6) };
        updateTimer.Tick += async (_, _) =>
        {
            if (!updater.UsesBetaInstaller || settings.CheckForUpdates)
                await updater.Check();
        };
        updateTimer.Start();
        if (!updater.UsesBetaInstaller || settings.CheckForUpdates)
            _ = updater.Check();
    }

    private void CreateTray()
    {
        using var stream = GetResourceStream(new Uri("pack://application:,,,/Assets/Frostsill.ico")).Stream;
        trayArt = new System.Drawing.Icon(stream, 32, 32);
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        AppTheme.AttachContextMenu(menu);
        var openPopover = Item("Open Controls…", TogglePopover);
        var open = Item("Open Frostsill…", OpenFrostsill);
        var openSettings = Item("Settings…", () => OpenFrostsill("Settings"));
        var pause = Item("Pause effects", () => { settings.Enabled = !settings.Enabled; OnSettingsChanged(); });
        var globeItem = Item("Shake Snow Globe", () => desktop?.TriggerSnowGlobe());
        var ploughItem = Item("Start Snow Plough", () => desktop?.TriggerPlough());
        var putAwayToys = Item("Put All Toys Away", () => toys?.PutAllAway());
        var clear = Item("Clear Settled Snow", () => desktop?.Clear());
        var tools = new MenuItem { Header = "Cursor Tool" };
        var toolOptions = Enum.GetValues<SnowTool>().Select(tool =>
            Item(tool.ToString(), () => { settings.Tool = tool; OnSettingsChanged(); })).ToArray();
        foreach (var item in toolOptions) tools.Items.Add(item);
        var weather = new MenuItem { Header = "Weather" };
        var effects = Enum.GetValues<WeatherEffect>().Select(effect =>
            Item(effect.ToString(), () => { settings.Effect = effect.ToString(); OnSettingsChanged(); })).ToArray();
        foreach (var item in effects) weather.Items.Add(item);
        var intensity = new MenuItem { Header = "Intensity" };
        var presets = Enum.GetValues<WeatherPreset>();
        var levels = presets.Select(preset => Item(preset.ToString(), () =>
        {
            settings.Preset = preset.ToString();
            settings.Snowfall = WeatherEngine.ToSnowfall(preset);
            OnSettingsChanged();
        })).ToArray();
        foreach (var level in levels) intensity.Items.Add(level);
        var moods = new MenuItem { Header = "Moods" };
        moods.SubmenuOpened += (_, _) => RebuildMoodMenu(moods);
        RebuildMoodMenu(moods);
        var overApps = Item("Over apps", () => { settings.OverApps = !settings.OverApps; OnSettingsChanged(); });
        var play = Item("Play with toys over apps", () => { settings.PlayOverApps = !settings.PlayOverApps; OnSettingsChanged(); });
        var mute = Item("Mute sound", () => { settings.SoundEnabled = !settings.SoundEnabled; OnSettingsChanged(); });
        var update = new MenuItem
        {
            Header = "Update",
            Visibility = Visibility.Collapsed
        };
        update.SetResourceReference(Control.ForegroundProperty, AppTheme.LinkBrushKey);
        update.Click += async (_, _) =>
        {
            if (updater.UsesBetaInstaller)
            {
                if (PackageUpdater.BetaDownload is { } page) OpenUrl(page.AbsoluteUri);
                return;
            }
            if (!await updater.Install())
                icon?.ShowBalloonTip(4000, "Frostsill Update", "The update couldn’t be installed. Please try again later.", Tray.ToolTipIcon.Warning);
        };
        var windItem = Item("Wind…", () => Dispatcher.BeginInvoke(DispatcherPriority.Background, OpenWind));
        foreach (var item in new Control[] { openPopover, open, openSettings, new Separator(), pause, overApps, play, globeItem, ploughItem,
                     clear, putAwayToys, tools, weather, intensity, moods, windItem, mute, new Separator(), update, Item("Quit Frostsill", () => Shutdown()) })
            menu.Items.Add(item);
        menu.Opened += (_, _) =>
        {
            // The tray can open the menu while Frostsill has no active window.
            if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
            menu.Focus();
        };
        icon = new Tray.NotifyIcon { Icon = trayArt, Text = "Frostsill controls", Visible = true };
        UpdateTrayText();
        icon.MouseClick += (_, args) =>
        {
            if (args.Button == Tray.MouseButtons.Left)
            {
                if (menu.IsOpen) { menu.IsOpen = false; return; }
                TogglePopover();
                return;
            }
            if (args.Button != Tray.MouseButtons.Right || menu.IsOpen) return;
            popover?.Close();
            pause.Header = settings.Enabled ? "Pause effects" : "Resume effects";
            putAwayToys.IsEnabled = toys is { Count: > 0 };
            foreach (var item in toolOptions) item.IsChecked = Equals(item.Header, settings.Tool.ToString());
            globeItem.IsEnabled = ploughItem.IsEnabled = settings.Enabled;
            overApps.IsChecked = settings.OverApps;
            play.IsEnabled = settings.OverApps;
            play.IsChecked = settings.OverApps && settings.PlayOverApps;
            mute.Header = settings.SoundEnabled ? "Mute sound" : "Enable sound";
            foreach (var item in effects) item.IsChecked = Equals(item.Header, settings.Effect);
            intensity.IsEnabled = settings.Effect != "Clear";
            for (var i = 0; i < levels.Length; i++)
            {
                levels[i].Header = WeatherSettings.IntensityLabel(presets[i]);
                levels[i].IsChecked = settings.Preset == presets[i].ToString();
            }
            RebuildMoodMenu(moods);
            update.Visibility = updater.Available ? Visibility.Visible : Visibility.Collapsed;
            update.IsEnabled = !updater.Installing;
            menu.IsOpen = true;
        };
    }

    private static MenuItem Item(string text, Action action)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => action();
        return item;
    }

    private void RebuildMoodMenu(MenuItem moodsMenu)
    {
        moodsMenu.Items.Clear();
        foreach (var mood in settings.AllMoods)
        {
            var captured = mood;
            moodsMenu.Items.Add(Item(mood.Name, () =>
            {
                settings.ApplyMood(captured);
                OnSettingsChanged();
            }));
        }
    }

    private DesktopOptions BuildDesktopOptions()
    {
        var effect = Enum.TryParse<WeatherEffect>(settings.Effect, true, out var parsedEffect)
            ? parsedEffect : WeatherEffect.Snow;
        var preset = Enum.TryParse<WeatherPreset>(settings.Preset, true, out var parsedPreset)
            ? parsedPreset : WeatherPreset.Steady;
        var coat = Enum.TryParse<WalrusCoatStyle>(settings.WalrusCoat, true, out var parsedCoat)
            ? parsedCoat : WalrusCoatStyle.Slate;
        return new DesktopOptions(
            settings.Enabled,
            settings.Snowfall,
            settings.Wind,
            settings.Tool,
            effect,
            preset,
            settings.BehindWindows && !settings.OverApps,
            settings.PilesInFront,
            settings.FullscreenSnow,
            settings.PointerShakeGlobe,
            settings.SavePowerOnBattery,
            settings.TaskbarSnow,
            coat,
            settings.SnowlessApps?.ToArray(),
            settings.FrameRateLimit,
            settings.OverApps, settings.PlayOverApps, settings.WeatherOpacity,
            settings.DisabledDisplays?.ToArray());
    }

    private void UpdateTrayText()
    {
        if (icon is not null)
            icon.Text = $"Frostsill · {settings.Effect}" + (settings.Enabled ? "" : " · Paused") +
                (settings.SoundEnabled && settings.SoundVolume > 0 ? "" : " · Muted");
    }

    private void OnSettingsChanged()
    {
        if (sound is not null)
        {
            sound.Enabled = settings.SoundEnabled;
            sound.Volume = settings.SoundVolume;
        }
        if (settings.PauseHotkeyEnabled != pauseHotkeyRegistered)
            SyncPauseHotkey(out _);
        desktopOptions = BuildDesktopOptions();
        UpdateTrayText();
        settings.NotifyChanged();
        saveDelay.Stop();
        if (!exiting) saveDelay.Start();
    }

    private HwndSource EnsureHotkeySource()
    {
        if (hotkeySource is not null) return hotkeySource;
        var parameters = new HwndSourceParameters("FrostsillHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0,
            ParentWindow = new IntPtr(-3) // HWND_MESSAGE
        };
        hotkeySource = new HwndSource(parameters);
        hotkeySource.AddHook(HotkeyWndProc);
        return hotkeySource;
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == PauseHotkeyId && !exiting)
        {
            settings.Enabled = !settings.Enabled;
            OnSettingsChanged();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private bool SyncPauseHotkey(out string? errorMessage)
    {
        if (settings.PauseHotkeyEnabled)
        {
            if (pauseHotkeyRegistered)
            {
                errorMessage = null;
                return true;
            }
            var source = EnsureHotkeySource();
            if (RegisterHotKey(source.Handle, PauseHotkeyId, MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT, VK_S))
            {
                pauseHotkeyRegistered = true;
                settings.PauseHotkeyError = null;
                errorMessage = null;
                return true;
            }
            settings.PauseHotkeyEnabled = false;
            errorMessage = "Ctrl+Alt+Shift+S is already used by another app";
            settings.PauseHotkeyError = errorMessage;
            Save();
            return false;
        }
        if (pauseHotkeyRegistered)
        {
            UnregisterPauseHotkey();
            settings.PauseHotkeyError = null;
        }
        errorMessage = null;
        return true;
    }

    private void UnregisterPauseHotkey()
    {
        if (pauseHotkeyRegistered && hotkeySource is not null)
            UnregisterHotKey(hotkeySource.Handle, PauseHotkeyId);
        pauseHotkeyRegistered = false;
    }

    private void ShowCrashNotice()
    {
        if (exiting || crashNotice is not null) return;
        var window = Interface.Window("Frostsill", 390, 150);
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;
        window.Topmost = true;
        window.ShowActivated = false;

        var stack = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
        var heading = Interface.Text("Frostsill closed unexpectedly last time", 15, true);
        heading.Margin = new Thickness(0, 0, 0, 6);
        stack.Children.Add(heading);
        var message = Interface.Detail("A crash report was saved to Frostsill's local logs folder.");
        message.FontSize = 13;
        message.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(message);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var openLogs = Interface.Button("Open logs folder", (_, _) =>
        {
            CrashLog.OpenLogsFolder(out _);
            window.Close();
        }, primary: true);
        var dismiss = Interface.Button("Dismiss", (_, _) => window.Close());
        dismiss.Margin = new Thickness(0);
        actions.Children.Add(openLogs);
        actions.Children.Add(dismiss);
        stack.Children.Add(actions);

        window.Content = stack;
        window.Loaded += (_, _) =>
        {
            var workArea = SystemParameters.WorkArea;
            window.Left = Math.Max(workArea.Left + 12, workArea.Right - window.ActualWidth - 16);
            window.Top = Math.Max(workArea.Top + 12, workArea.Bottom - window.ActualHeight - 16);
        };
        window.Closed += (_, _) => crashNotice = null;
        crashNotice = window;
        window.Show();
    }

    private void TogglePopover()
    {
        if (popover is { IsVisible: true })
        {
            popover.Close();
            return;
        }
        if (lastPopoverClosedUtc != DateTime.MinValue &&
            (DateTime.UtcNow - lastPopoverClosedUtc).TotalMilliseconds < 220)
            return;
        if (desktop is null || toys is null || sound is null) return;
        popover = new TrayPopover(
            settings,
            desktop,
            toys,
            OnSettingsChanged,
            OpenWind,
            OpenFrostsill,
            () => Shutdown());
        popover.Closed += (_, _) =>
        {
            lastPopoverClosedUtc = DateTime.UtcNow;
            popover = null;
        };
        popover.Show();
        popover.PositionNearTray();
        popover.Activate();
    }

    private DateTime lastPopoverClosedUtc = DateTime.MinValue;

    private void OpenFrostsill() => OpenFrostsill("Weather");

    private void OpenFrostsill(string section)
    {
        if (main is null && desktop is not null && decorations is not null && sound is not null)
        {
            main = FrostsillWindow.Create(
                desktop,
                decorations,
                dataDirectory,
                OpenWelcome,
                settings,
                toys,
                sound,
                OnSettingsChanged,
                Environment.ProcessPath,
                section,
                OpenWind, () => Shutdown());
            main.Closed += (_, _) => main = null;
        }
        else if (main is not null)
        {
            FrostsillWindow.SelectSection(main, section);
        }
        Present(main);
    }

    private void OpenWelcome()
    {
        if (welcome is null)
        {
            welcome = WelcomeWindow.Create();
            if (main?.IsVisible == true)
            {
                welcome.Owner = main;
                welcome.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            welcome.Closed += (_, _) => welcome = null;
        }
        Present(welcome);
    }

    private void OpenWind()
    {
        if (wind is not null) { Present(wind); return; }
        var window = Interface.Window("Wind", 288, 332);
        window.ShowInTaskbar = false;
        window.ResizeMode = ResizeMode.NoResize;
        var stack = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var activeEffect = Enum.TryParse<WeatherEffect>(settings.Effect, true, out var parsedEffect)
            ? parsedEffect : WeatherEffect.Snow;
        var reading = new TextBlock
        {
            Text = WindPad.DescribeWind(settings.Wind, activeEffect),
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        };
        reading.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        DockPanel.SetDock(reading, Dock.Right);
        header.Children.Add(reading);
        var heading = Interface.Text("Wind", 15, true);
        heading.Margin = new Thickness(0);
        header.Children.Add(heading);
        stack.Children.Add(header);

        var pad = new WindPad(settings.Wind, settings.SetWind, OnSettingsChanged)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 8)
        };
        pad.WindChanged += value =>
        {
            var effect = Enum.TryParse<WeatherEffect>(settings.Effect, true, out var e) ? e : WeatherEffect.Snow;
            reading.Text = WindPad.DescribeWind(value, effect);
        };
        stack.Children.Add(pad);

        var caption = Interface.Detail("Drag or use arrow keys. Home clears.");
        caption.FontSize = 12;
        caption.Margin = new Thickness(0);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(caption);
        window.Content = stack;
        var cursor = Tray.Control.MousePosition;
        window.SourceInitialized += (_, _) =>
        {
            var source = PresentationSource.FromVisual(window);
            if (source?.CompositionTarget is not { } target) return;
            var bounds = Tray.Screen.FromPoint(cursor).WorkingArea;
            var transform = target.TransformFromDevice;
            var position = transform.Transform(new Point(cursor.X, cursor.Y));
            var topLeft = transform.Transform(new Point(bounds.Left, bounds.Top));
            var bottomRight = transform.Transform(new Point(bounds.Right, bounds.Bottom));
            window.Left = Math.Clamp(position.X - window.Width / 2, topLeft.X, Math.Max(topLeft.X, bottomRight.X - window.Width));
            window.Top = Math.Clamp(position.Y - window.Height - 8, topLeft.Y, Math.Max(topLeft.Y, bottomRight.Y - window.Height));
        };
        window.KeyDown += (_, args) => { if (args.Key == Key.Escape) window.Close(); };
        window.Deactivated += (_, _) => { if (window.IsVisible) window.Close(); };
        window.Closed += (_, _) => wind = null;
        wind = window;
        Present(window);
        pad.Focus();
    }

    private static void Present(Window? window)
    {
        if (window is null) return;
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    // Published copies keep their DLLs in App, so look beside the exe itself.
    private static string ExeFolder => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

    private static bool Portable => File.Exists(Path.Combine(ExeFolder, "Frostsill.portable"));

    private static string DataDirectory()
    {
        if (Portable) return Path.Combine(ExeFolder, "FrostsillData");
        // Explorer needs an actual on-disk path when it applies a wallpaper from outside our package.
        try { return Path.Combine(global::Windows.Storage.ApplicationData.Current.LocalFolder.Path, "Frostsill"); }
        catch (Exception error) when (error is InvalidOperationException or COMException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Frostsill");
        }
    }

    private void Save()
    {
        saveDelay.Stop();
        settings.Save(dataDirectory);
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        CrashLog.LogCrash("DispatcherUnhandledException", e.Exception);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception error)
            CrashLog.LogCrash(e.IsTerminating ? "AppDomain.UnhandledException (fatal)" : "AppDomain.UnhandledException", error);
        else
            CrashLog.LogCrash("AppDomain.UnhandledException", new Exception(e.ExceptionObject?.ToString() ?? "Unknown exception object"));
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        // Frostsill keeps running after this, so log it without raising the "closed unexpectedly" notice.
        CrashLog.Log("TaskScheduler.UnobservedTaskException", e.Exception);
        e.SetObserved();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    protected override void OnExit(ExitEventArgs e)
    {
        if (saveDelay.IsEnabled || wind is not null) Save();
        exiting = true;
        UnregisterPauseHotkey();
        if (hotkeySource is not null)
        {
            hotkeySource.RemoveHook(HotkeyWndProc);
            hotkeySource.Dispose();
            hotkeySource = null;
        }
        updateTimer?.Stop();
        crashNotice?.Close();
        popover?.Close();
        main?.Close();
        wind?.Close();
        welcome?.Close();
        foreach (Window remaining in Windows.Cast<Window>().ToArray())
        {
            try { remaining.Close(); }
            catch (InvalidOperationException) { }
        }
        if (signalWait is { } wait)
        {
            using var unregistered = new ManualResetEvent(false);
            if (wait.Unregister(unregistered))
                unregistered.WaitOne(TimeSpan.FromSeconds(1));
            signalWait = null;
        }
        if (desktop is not null) desktop.RenderError -= CrashLog.Log;
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        AppTheme.Shutdown();
        desktop?.Dispose();
        sound?.Dispose();
        openSignal?.Dispose();
        icon?.Dispose();
        trayArt?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
