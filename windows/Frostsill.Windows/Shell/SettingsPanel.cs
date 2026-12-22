using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Desktop;

namespace Frostsill.Windows.Shell;

internal sealed class SettingsPanel : ScrollViewer
{
    private readonly WeatherSettings settings;
    private readonly DesktopHost desktop;
    private readonly SoundEngine sound;
    private readonly Action onChanged;
    private readonly string executablePath;
    private readonly Func<bool, (bool Success, string? Message)>? setPauseHotkey;

    private readonly WrapPanel appChips = new() { Margin = new Thickness(0, 10, 0, 0) };
    private readonly ComboBox runningApps = new() { MinWidth = 175, MaxWidth = 220, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBox manualApp = new() { Width = 170, Margin = new Thickness(0, 0, 8, 0) };
    private readonly StackPanel displaysList = new() { Margin = new Thickness(0, 0, 0, 4) };
    private readonly TextBlock statusNote = Interface.Detail("");
    private string displaysSignature = string.Empty;

    public SettingsPanel(
        WeatherSettings settings,
        DesktopHost desktop,
        SoundEngine sound,
        Action onChanged,
        string executablePath,
        Func<bool, (bool Success, string? Message)>? setPauseHotkey = null)
    {
        this.settings = settings;
        this.desktop = desktop;
        this.sound = sound;
        this.onChanged = onChanged;
        this.executablePath = executablePath;
        this.setPauseHotkey = setPauseHotkey;

        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var page = new StackPanel { Margin = new Thickness(28, 22, 28, 24) };

        var title = Interface.Text("Settings", 26, true);
        title.Margin = new Thickness(0, 0, 0, 4);
        page.Children.Add(title);
        var subtitle = Interface.Detail("Control layering, power, sound, companions, and excluded apps.");
        subtitle.Margin = new Thickness(0, 0, 0, 16);
        page.Children.Add(subtitle);

        // 1. Display & Layering
        var displayBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        var syncing = false;
        var overApps = ToggleRow("Show weather and toys over apps", settings.OverApps, v => settings.OverApps = v);
        var play = ToggleRow("Play with toys over apps", settings.PlayOverApps, v => settings.PlayOverApps = v);
        var behind = ToggleRow("Keep Frostsill behind windows", settings.BehindWindows, v => settings.BehindWindows = v);
        displayBody.Children.Add(overApps);
        var opacityRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var opacity = new Slider { Minimum = 0.15, Maximum = 1, Width = 175, SmallChange = 0.05, LargeChange = 0.1, TickFrequency = 0.05, IsSnapToTickEnabled = true };
        AutomationProperties.SetName(opacity, "Weather opacity");
        var percent = Interface.Detail("");
        opacityRow.Children.Add(new TextBlock { Text = "Weather opacity", Margin = new Thickness(0, 0, 12, 0) });
        opacityRow.Children.Add(opacity);
        opacityRow.Children.Add(percent);
        opacity.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            settings.WeatherOpacity = opacity.Value;
            onChanged();
        };
        displayBody.Children.Add(opacityRow);
        displayBody.Children.Add(play);
        var playHint = Interface.Detail("Hold Ctrl+Alt to play briefly. Only the toys catch clicks while you play.");
        playHint.Margin = new Thickness(0, 0, 0, 12);
        displayBody.Children.Add(playHint);
        displayBody.Children.Add(behind);
        displayBody.Children.Add(ToggleRow("Window piles in front", settings.PilesInFront, v => settings.PilesInFront = v));
        displayBody.Children.Add(ToggleRow("Show effects over full-screen apps", settings.FullscreenSnow, v => settings.FullscreenSnow = v));
        displayBody.Children.Add(ToggleRow("Collect snow on taskbar", settings.TaskbarSnow, v => settings.TaskbarSnow = v));
        displayBody.Children.Add(ToggleRow("Limit animation to 60 fps on battery", settings.SavePowerOnBattery, v => settings.SavePowerOnBattery = v));
        var frames = new WrapPanel { Margin = new Thickness(0, 3, 0, 6) };
        frames.Children.Add(new TextBlock { Text = "Frame limit (fps)", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) });
        var frameLimit = new ComboBox { ItemsSource = new[] { 30, 60, 120 }, SelectedItem = settings.FrameRateLimit, Width = 95 };
        AutomationProperties.SetName(frameLimit, "Frame limit in frames per second");
        frameLimit.SelectionChanged += (_, _) =>
        {
            if (frameLimit.SelectedItem is not int value) return;
            settings.FrameRateLimit = value;
            onChanged();
        };
        frames.Children.Add(frameLimit);
        displayBody.Children.Add(frames);
        displayBody.Children.Add(Interface.Detail("Lower limits reduce rendering work. Windows reduced motion caps effects at 15 fps."));
        page.Children.Add(Card("Display & Layering", displayBody));

        // 1b. Displays (per-display switches; new displays default ON)
        var displaysBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        displaysBody.Children.Add(displaysList);
        var displaysHint = Interface.Detail("New displays are enabled by default. Turning a display off hides Frostsill on that screen and reduces drawing work.");
        displaysHint.FontSize = 12.5;
        displaysHint.Margin = new Thickness(0, 4, 0, 2);
        displaysBody.Children.Add(displaysHint);
        page.Children.Add(Card("Displays", displaysBody));

        // 2. Interactions & Companions
        var interactBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        interactBody.Children.Add(ToggleRow("Shake pointer for snow globe", settings.PointerShakeGlobe, v => settings.PointerShakeGlobe = v));

        var coatRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 10), VerticalAlignment = VerticalAlignment.Center };
        coatRow.Children.Add(new TextBlock { Text = "Walrus coat", FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) });
        var coatCombo = new ComboBox { ItemsSource = WeatherSettings.ValidWalrusCoats, SelectedItem = settings.WalrusCoat, Width = 130 };
        AutomationProperties.SetName(coatCombo, "Walrus coat");
        coatCombo.SelectionChanged += (_, _) =>
        {
            if (coatCombo.SelectedItem is string coat)
            {
                settings.WalrusCoat = coat;
                onChanged();
            }
        };
        coatRow.Children.Add(coatCombo);
        interactBody.Children.Add(coatRow);

        var loginCheck = new CheckBox
        {
            Content = "Launch Frostsill at Windows sign-in",
            Margin = new Thickness(0, 2, 0, 4)
        };
        var loginOtherCopyRow = new WrapPanel
        {
            Margin = new Thickness(24, 0, 0, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        var loginWarningText = Interface.Detail("");
        loginWarningText.FontSize = 12.5;
        loginWarningText.Margin = new Thickness(0, 0, 10, 0);
        loginWarningText.VerticalAlignment = VerticalAlignment.Center;
        Button useThisCopyBtn = null!;
        useThisCopyBtn = Interface.Button("Use this copy", (_, _) =>
        {
            try
            {
                LaunchAtLogin.SetLaunchAtLogin(true, this.executablePath);
                statusNote.Text = "Frostsill will launch this copy when you sign in.";
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or ArgumentException or System.Security.SecurityException)
            {
                statusNote.Text = "Could not update Windows sign-in startup setting.";
            }
            RefreshLoginState();
        });
        useThisCopyBtn.Margin = new Thickness(0);
        useThisCopyBtn.MinHeight = 26;
        useThisCopyBtn.Padding = new Thickness(10, 3, 10, 3);
        loginOtherCopyRow.Children.Add(loginWarningText);
        loginOtherCopyRow.Children.Add(useThisCopyBtn);

        void RefreshLoginState()
        {
            var loginState = LaunchAtLogin.GetState(this.executablePath);
            loginCheck.IsChecked = loginState.Status == LaunchAtLoginStatus.ThisCopy;
            if (loginState.Status == LaunchAtLoginStatus.OtherCopy)
            {
                loginWarningText.Text = $"Starts a different copy: {loginState.RegisteredPath}";
                useThisCopyBtn.Visibility = Visibility.Visible;
                loginOtherCopyRow.Visibility = Visibility.Visible;
            }
            else if (loginState.Status == LaunchAtLoginStatus.MissingFile)
            {
                loginWarningText.Text = $"Saved startup file is missing: {loginState.RegisteredPath}";
                useThisCopyBtn.Visibility = Visibility.Collapsed;
                loginOtherCopyRow.Visibility = Visibility.Visible;
            }
            else
            {
                loginWarningText.Text = string.Empty;
                useThisCopyBtn.Visibility = Visibility.Collapsed;
                loginOtherCopyRow.Visibility = Visibility.Collapsed;
            }
        }

        // Only write the HKCU Run key when the user explicitly clicks the checkbox.
        loginCheck.Click += (_, _) =>
        {
            var desired = loginCheck.IsChecked == true;
            try
            {
                LaunchAtLogin.SetLaunchAtLogin(desired, this.executablePath);
                statusNote.Text = desired ? "Frostsill will launch when you sign in." : "Launch at sign-in turned off.";
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException or ArgumentException or System.Security.SecurityException)
            {
                statusNote.Text = "Could not update Windows sign-in startup setting.";
            }
            RefreshLoginState();
        };
        RefreshLoginState();
        interactBody.Children.Add(loginCheck);
        interactBody.Children.Add(loginOtherCopyRow);

        var pauseHotkeyCheck = new CheckBox
        {
            Content = "Pause shortcut (Ctrl+Alt+Shift+S)",
            IsChecked = settings.PauseHotkeyEnabled,
            Margin = new Thickness(0, 4, 0, 4),
            ToolTip = "Toggle pause or resume from any app using Ctrl+Alt+Shift+S."
        };
        AutomationProperties.SetName(pauseHotkeyCheck, "Pause shortcut Ctrl+Alt+Shift+S");
        var pauseHotkeyNote = Interface.Detail("");
        pauseHotkeyNote.FontSize = 12.5;
        pauseHotkeyNote.Margin = new Thickness(24, 0, 0, 4);
        pauseHotkeyNote.Visibility = Visibility.Collapsed;
        pauseHotkeyCheck.Click += (_, _) =>
        {
            var desired = pauseHotkeyCheck.IsChecked == true;
            settings.PauseHotkeyError = null;
            if (this.setPauseHotkey is not null)
            {
                var (success, message) = this.setPauseHotkey(desired);
                settings.PauseHotkeyEnabled = desired && success;
                settings.PauseHotkeyError = success ? null : message;
            }
            else
            {
                settings.PauseHotkeyEnabled = desired;
            }
            onChanged();
            pauseHotkeyCheck.IsChecked = settings.PauseHotkeyEnabled;
            pauseHotkeyNote.Text = settings.PauseHotkeyError ?? string.Empty;
            pauseHotkeyNote.Visibility = string.IsNullOrEmpty(pauseHotkeyNote.Text) ? Visibility.Collapsed : Visibility.Visible;
        };
        interactBody.Children.Add(pauseHotkeyCheck);
        interactBody.Children.Add(pauseHotkeyNote);
        page.Children.Add(Card("Interactions & Companions", interactBody));

        // 3. Sound
        var soundBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        var soundRow = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        var volLabel = new TextBlock { Text = "Volume", FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        var volPct = new TextBlock { Text = $"{Math.Round(settings.SoundVolume * 100)}%", FontSize = 12.5, MinWidth = 40, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 14, 0) };
        volPct.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        var volSlider = new Slider { Minimum = 0, Maximum = 1, Value = Math.Clamp(settings.SoundVolume, 0, 1), Width = 180, VerticalAlignment = VerticalAlignment.Center, IsEnabled = settings.SoundEnabled };
        AutomationProperties.SetName(volSlider, "Sound volume");

        volSlider.SmallChange = 0.05;
        volSlider.LargeChange = 0.1;
        volSlider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            settings.SoundVolume = volSlider.Value;
            sound.Volume = volSlider.Value;
            volPct.Text = $"{Math.Round(volSlider.Value * 100)}%";
            onChanged();
        };
        var chimeBtn = Interface.Button("Test chime", (_, _) => sound.Play(SoundEffect.Chime));
        chimeBtn.Margin = new Thickness(0);
        ToolTipService.SetShowOnDisabled(chimeBtn, true);

        var enableSound = ToggleRow("Enable sound effects & ambience", settings.SoundEnabled, v =>
        {
            settings.SoundEnabled = v;
            sound.Enabled = v;
            volSlider.IsEnabled = v;
        });
        var checkUpdates = ToggleRow("Check for beta updates", settings.CheckForUpdates, v => settings.CheckForUpdates = v);
        void RefreshControls()
        {
            syncing = true;
            try
            {
                overApps.IsChecked = settings.OverApps;
                play.IsChecked = settings.OverApps && settings.PlayOverApps;
                behind.Visibility = settings.OverApps ? Visibility.Collapsed : Visibility.Visible;
                opacityRow.Visibility = play.Visibility = playHint.Visibility = settings.OverApps ? Visibility.Visible : Visibility.Collapsed;
                opacity.Value = settings.WeatherOpacity;
                percent.Text = $"   {Math.Round(opacity.Value * 100)}%";
                enableSound.IsChecked = volSlider.IsEnabled = settings.SoundEnabled;
                volSlider.Value = settings.SoundVolume;
                volPct.Text = $"{Math.Round(volSlider.Value * 100)}%";
                var chimeEnabled = settings.SoundEnabled && volSlider.Value > 0.0001;
                chimeBtn.IsEnabled = chimeEnabled;
                chimeBtn.ToolTip = chimeEnabled
                    ? "Play a preview chime at the current volume"
                    : !settings.SoundEnabled
                        ? "Enable sound effects to test the chime"
                        : "Raise volume above 0% to test the chime";
                checkUpdates.IsChecked = settings.CheckForUpdates;
                pauseHotkeyCheck.IsChecked = settings.PauseHotkeyEnabled;
                pauseHotkeyNote.Text = settings.PauseHotkeyError ?? string.Empty;
                pauseHotkeyNote.Visibility = string.IsNullOrEmpty(pauseHotkeyNote.Text) ? Visibility.Collapsed : Visibility.Visible;
                RefreshLoginState();
                RebuildDisplayToggles();
            }
            finally { syncing = false; }
        }
        Loaded += (_, _) => { settings.Changed += RefreshControls; RefreshControls(); };
        Unloaded += (_, _) => settings.Changed -= RefreshControls;
        RefreshControls();
        soundBody.Children.Add(enableSound);
        soundRow.Children.Add(volLabel);
        soundRow.Children.Add(volSlider);
        soundRow.Children.Add(volPct);
        soundRow.Children.Add(chimeBtn);
        soundBody.Children.Add(soundRow);
        page.Children.Add(Card("Sound", soundBody));

        // 4. Apps Without Snow
        var appsBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        var appsHint = Interface.Detail("Excluded windows stay clear of weather, toys and snow piles.");
        appsHint.FontSize = 12.5;
        appsHint.Margin = new Thickness(0, 0, 0, 10);
        appsBody.Children.Add(appsHint);

        var pickerRow = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
        AutomationProperties.SetName(runningApps, "Running apps");
        runningApps.DropDownOpened += (_, _) => RefreshRunningApps();
        pickerRow.Children.Add(runningApps);
        pickerRow.Children.Add(Interface.Button("Exclude", (_, _) =>
        {
            if (runningApps.SelectedItem is string proc) AddExcluded(proc);
        }));
        AutomationProperties.SetName(manualApp, "Process name to exclude");
        manualApp.ToolTip = "Enter a process name such as notepad or code";
        manualApp.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                AddExcluded(manualApp.Text);
                e.Handled = true;
            }
        };
        pickerRow.Children.Add(manualApp);
        var addBtn = Interface.Button("Add", (_, _) => AddExcluded(manualApp.Text));
        addBtn.Margin = new Thickness(0);
        pickerRow.Children.Add(addBtn);
        appsBody.Children.Add(pickerRow);
        appsBody.Children.Add(appChips);
        page.Children.Add(Card("Apps Without Snow", appsBody));

        // 5. Updates
        var updatesBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        updatesBody.Children.Add(checkUpdates);
        var updatesHint = Interface.Detail("When enabled, setup and portable copies contact Frostsill's update page every 6 hours to check for a newer version. Off by default for privacy; packaged MSIX installs check via Windows App Installer.");
        updatesHint.FontSize = 12.5;
        updatesHint.Margin = new Thickness(0, 0, 0, 4);
        updatesBody.Children.Add(updatesHint);
        if (PackageUpdater.Configured) page.Children.Add(Card("Updates", updatesBody));

        // 6. Logs & Troubleshooting
        var logsBody = new StackPanel { Margin = new Thickness(12, 10, 12, 8) };
        var logsHint = Interface.Detail("Crash reports and error details are stored locally in Frostsill's logs folder.");
        logsHint.FontSize = 12.5;
        logsHint.Margin = new Thickness(0, 0, 0, 8);
        logsBody.Children.Add(logsHint);
        var openLogsBtn = Interface.Button("Open logs folder", (_, _) =>
        {
            if (CrashLog.OpenLogsFolder(out var error))
                statusNote.Text = string.Empty;
            else
                statusNote.Text = error ?? "Could not open the logs folder.";
        });
        openLogsBtn.HorizontalAlignment = HorizontalAlignment.Left;
        openLogsBtn.Margin = new Thickness(0);
        logsBody.Children.Add(openLogsBtn);
        page.Children.Add(Card("Logs & Troubleshooting", logsBody));

        statusNote.FontSize = 12.5;
        statusNote.Margin = new Thickness(2, 4, 0, 0);
        page.Children.Add(statusNote);

        Content = page;
        RefreshRunningApps();
        RebuildAppChips();
    }

    private CheckBox ToggleRow(string text, bool initial, Action<bool> apply)
    {
        var box = new CheckBox
        {
            Content = text,
            IsChecked = initial,
            Margin = new Thickness(0, 0, 0, 9)
        };
        box.Click += (_, _) =>
        {
            apply(box.IsChecked == true);
            onChanged();
        };
        return box;
    }

    private static GroupBox Card(string header, FrameworkElement body) => new()
    {
        Header = header,
        Content = body,
        Margin = new Thickness(0, 0, 0, 14)
    };

    private void RefreshRunningApps()
    {
        var previous = runningApps.SelectedItem as string;
        var names = desktop.GetRunningAppProcessNames();
        runningApps.ItemsSource = names;
        runningApps.SelectedItem = names.Contains(previous) ? previous : names.FirstOrDefault();
    }

    private void RebuildDisplayToggles()
    {
        var screens = desktop.Screens;
        var items = new List<(string Label, string HardwareId, bool Enabled)>(screens.Count);
        foreach (var screen in screens)
        {
            var rawHwId = desktop.HardwareIdFor(screen);
            var hwId = string.IsNullOrWhiteSpace(rawHwId) ? screen.Id : rawHwId;
            var name = string.IsNullOrWhiteSpace(screen.Name) ? screen.Id : screen.Name;
            var label = $"{name} ({screen.Width}×{screen.Height})";
            var enabled = !settings.DisabledDisplays.Any(id => string.Equals(id, hwId, StringComparison.OrdinalIgnoreCase));
            items.Add((label, hwId, enabled));
        }

        var signature = string.Join("|", items.Select(i => $"{i.HardwareId}:{i.Label}"));
        if (signature == displaysSignature && displaysList.Children.Count == items.Count && items.Count > 0)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (displaysList.Children[i] is CheckBox existing)
                    existing.IsChecked = items[i].Enabled;
            }
            return;
        }

        displaysSignature = signature;
        displaysList.Children.Clear();
        if (items.Count == 0)
        {
            var empty = Interface.Detail("No displays detected.");
            empty.FontSize = 12.5;
            empty.Margin = new Thickness(0, 0, 0, 4);
            displaysList.Children.Add(empty);
            return;
        }

        foreach (var (label, hwId, enabled) in items)
        {
            var capturedId = hwId;
            var box = new CheckBox
            {
                Content = label,
                IsChecked = enabled,
                Margin = new Thickness(0, 0, 0, 8)
            };
            AutomationProperties.SetName(box, $"Show Frostsill on {label}");
            box.Click += (_, _) =>
            {
                if (box.IsChecked == true)
                {
                    settings.DisabledDisplays.RemoveAll(id => string.Equals(id, capturedId, StringComparison.OrdinalIgnoreCase));
                }
                else if (!settings.DisabledDisplays.Any(id => string.Equals(id, capturedId, StringComparison.OrdinalIgnoreCase)))
                {
                    if (settings.DisabledDisplays.Count >= WeatherSettings.MaxDisabledDisplays)
                    {
                        box.IsChecked = true;
                        statusNote.Text = $"You can disable up to {WeatherSettings.MaxDisabledDisplays} displays.";
                        return;
                    }
                    settings.DisabledDisplays.Add(capturedId);
                }
                onChanged();
            };
            displaysList.Children.Add(box);
        }
    }

    private void AddExcluded(string? raw)
    {
        var normalized = WeatherSettings.NormalizeProcessName(raw);
        if (normalized.Length == 0)
        {
            statusNote.Text = "Enter a valid app process name (for example, notepad).";
            return;
        }
        if (settings.SnowlessApps.Any(item => string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            statusNote.Text = $"{normalized} is already excluded.";
            return;
        }
        if (settings.SnowlessApps.Count >= WeatherSettings.MaxSnowlessApps)
        {
            statusNote.Text = $"You can exclude up to {WeatherSettings.MaxSnowlessApps} apps.";
            return;
        }
        settings.SnowlessApps.Add(normalized);
        manualApp.Text = string.Empty;
        statusNote.Text = $"Excluded {normalized}.";
        onChanged();
        RebuildAppChips();
    }

    private void RemoveExcluded(string name)
    {
        settings.SnowlessApps.RemoveAll(item => string.Equals(item, name, StringComparison.OrdinalIgnoreCase));
        statusNote.Text = $"Removed {name} from exclusions.";
        onChanged();
        RebuildAppChips();
    }

    private void RebuildAppChips()
    {
        appChips.Children.Clear();
        if (settings.SnowlessApps.Count == 0)
        {
            var empty = new TextBlock { Text = "No excluded apps yet.", FontSize = 12 };
            empty.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
            appChips.Children.Add(empty);
            return;
        }
        foreach (var app in settings.SnowlessApps.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var captured = app;
            var chip = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 4, 6, 4),
                Margin = new Thickness(0, 0, 8, 8)
            };
            chip.SetResourceReference(Border.BackgroundProperty, AppTheme.SurfaceSubtleKey);
            chip.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);

            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new TextBlock { Text = app, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            var remove = new Button
            {
                Content = "×",
                FontSize = 13,
                Padding = new Thickness(4, 0, 4, 0),
                MinWidth = 20,
                MinHeight = 20,
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                ToolTip = $"Remove {app}",
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(remove, $"Remove {app} from exclusions");
            remove.Click += (_, _) => RemoveExcluded(captured);
            row.Children.Add(remove);
            chip.Child = row;
            appChips.Children.Add(chip);
        }
    }
}
