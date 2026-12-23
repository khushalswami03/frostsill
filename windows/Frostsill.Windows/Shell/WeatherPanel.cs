using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;
using Tray = System.Windows.Forms;
using Vector2 = System.Numerics.Vector2;

namespace Frostsill.Windows.Shell;

/// <summary>One set of controls for the quick menu and the full Weather page.</summary>
internal sealed class WeatherPanel : StackPanel
{
    private readonly WeatherSettings settings;
    private readonly DesktopHost desktop;
    private readonly ToyEngine toys;
    private readonly bool compact;
    private readonly WeatherBanner banner = new();
    private readonly TextBlock headline = new() { Foreground = Brushes.White, FontWeight = FontWeights.SemiBold };
    private readonly TextBlock status = new() { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap };
    private readonly Button pause, globe, plough, remove, putAway, mute;
    private readonly Slider volume = new() { Minimum = 0, Maximum = 1, SmallChange = 0.05, LargeChange = 0.1 };
    private readonly TextBlock percent = new() { MinWidth = 39, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock count = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<WeatherEffect, RadioButton> effects = [];
    private readonly Dictionary<WeatherPreset, RadioButton> presets = [];
    private readonly Dictionary<SnowTool, RadioButton> tools = [];
    private readonly UniformGrid shelf;
    private readonly List<ToyIconElement> icons = [];
    private readonly ComboBox displays = new() { DisplayMemberPath = nameof(DesktopScreen.Name), MinWidth = 106, MaxWidth = 165 };
    private readonly CheckBox overApps = new() { Content = "Over apps", ToolTip = "Show weather and toys above your apps. Adjust opacity in Settings." };
    private readonly CheckBox play = new() { Content = "Play with toys", ToolTip = "Catch, drag and flick toys. Leave off to click through, or hold Ctrl+Alt to play briefly." };
    private readonly Action onChanged;
    private readonly WrapPanel? moodRow;
    private readonly TextBox? moodNameInput;
    private readonly TextBlock? moodHint;
    private readonly List<(WeatherMood Mood, Button Button)> moodButtons = [];
    private string lastMoodSignature = string.Empty;
    private readonly WindPad? windPad;
    private readonly TextBlock? windReading;
    private readonly Button? windReset;
    private bool syncing;

    internal WeatherPanel(WeatherSettings settings, DesktopHost desktop, ToyEngine toys,
        Action onChanged, Action openWind, bool compact)
    {
        this.settings = settings;
        this.desktop = desktop;
        this.toys = toys;
        this.onChanged = onChanged;
        this.compact = compact;
        Margin = compact ? new Thickness(1) : new Thickness(26, 22, 26, 14);
        UseLayoutRounding = true;
        var hero = new Grid { Height = compact ? 88 : 122 };
        hero.Children.Add(banner);
        var overlay = new DockPanel { Margin = new Thickness(compact ? 15 : 22, 0, compact ? 14 : 22, 0) };
        pause = ActionButton("Pause", () => { settings.Enabled = !settings.Enabled; onChanged(); });
        pause.Width = compact ? 78 : 92;
        pause.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(pause, Dock.Right);
        overlay.Children.Add(pause);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        headline.FontSize = compact ? 21 : 30;
        AutomationProperties.SetHeadingLevel(headline, AutomationHeadingLevel.Level1);
        copy.Children.Add(headline);
        status.FontSize = compact ? 12 : 13.5;
        status.Margin = new Thickness(0, 3, 0, 0);
        copy.Children.Add(status);
        overlay.Children.Add(copy);
        hero.Children.Add(overlay);
        Children.Add(hero);

        if (!compact)
        {
            Children.Add(Heading("Moods"));
            moodRow = new WrapPanel { Margin = new Thickness(0, 0, -6, 2) };
            Children.Add(moodRow);

            var saveMoodRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 2), VerticalAlignment = VerticalAlignment.Center };
            moodNameInput = new TextBox
            {
                MinWidth = 152,
                MaxWidth = 220,
                Height = 30,
                MaxLength = 40,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 6, 4),
                ToolTip = "Name for saving current weather, intensity, wind, opacity and sound"
            };
            AutomationProperties.SetName(moodNameInput, "New mood name");
            moodNameInput.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                SaveCurrentMood();
                e.Handled = true;
            };
            saveMoodRow.Children.Add(moodNameInput);

            var saveMood = ActionButton("Save mood", SaveCurrentMood);
            saveMood.Height = 30;
            saveMood.Padding = new Thickness(11, 0, 11, 0);
            saveMood.Margin = new Thickness(0, 0, 8, 4);
            saveMood.ToolTip = "Save current weather, intensity, wind, opacity and sound as a mood";
            AutomationProperties.SetName(saveMood, "Save current as mood");
            saveMoodRow.Children.Add(saveMood);

            moodHint = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 4),
                Visibility = Visibility.Collapsed
            };
            moodHint.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
            AutomationProperties.SetLiveSetting(moodHint, AutomationLiveSetting.Polite);
            saveMoodRow.Children.Add(moodHint);
            Children.Add(saveMoodRow);
        }

        var mode = new DockPanel();
        foreach (var toggle in new[] { play, overApps })
        {
            toggle.VerticalAlignment = VerticalAlignment.Center;
            toggle.Margin = new Thickness(compact ? 10 : 18, 4, 2, 0);
            toggle.FontSize = compact ? 12 : 13.5;
            DockPanel.SetDock(toggle, Dock.Right);
            mode.Children.Add(toggle);
        }
        overApps.Click += (_, _) => { settings.OverApps = overApps.IsChecked == true; onChanged(); };
        play.Click += (_, _) => { settings.PlayOverApps = play.IsChecked == true; onChanged(); };
        mode.Children.Add(Heading("Weather"));
        Children.Add(mode);
        var weather = Row(5);
        foreach (var effect in Enum.GetValues<WeatherEffect>())
        {
            var label = effect.ToString();
            var choice = Choice(label, () => { settings.Effect = label; onChanged(); });
            var body = new StackPanel();
            var glyph = Interface.Icon(Symbol(effect), AppTheme.AccentKey, compact ? 16 : 20, 1.7);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.Margin = new Thickness(0, 0, 0, compact ? 2 : 4);
            body.Children.Add(glyph);
            body.Children.Add(new TextBlock { Text = label, TextAlignment = TextAlignment.Center });
            choice.Content = body;
            choice.Height = compact ? 46 : 58;
            choice.ToolTip = effect == WeatherEffect.Clear ? "Stop precipitation and gradually melt settled snow" : label;
            effects.Add(effect, choice);
            weather.Children.Add(choice);
        }
        Children.Add(weather);

        var intensity = Row(3);
        foreach (var preset in Enum.GetValues<WeatherPreset>())
        {
            var choice = Choice(preset.ToString(), () =>
            {
                settings.Preset = preset.ToString();
                settings.Snowfall = WeatherEngine.ToSnowfall(preset);
                onChanged();
            });
            AutomationProperties.SetHelpText(choice, "Weather intensity");
            presets.Add(preset, choice);
            intensity.Children.Add(choice);
        }
        Children.Add(intensity);

        var toolRow = Row(compact ? 4 : 7);
        // Seven buttons in a narrow window would cut off their labels.
        if (!compact) SizeChanged += (_, e) => toolRow.Columns = e.NewSize.Width < 600 ? 4 : 7;
        foreach (var tool in Enum.GetValues<SnowTool>())
        {
            var choice = Choice(tool.ToString(), () => { settings.Tool = tool; onChanged(); });
            choice.ToolTip = tool switch
            {
                SnowTool.Glove => "Sweep snow with the pointer",
                SnowTool.Shovel => "Sweep a wider path",
                _ => "Press on the snow and drag to roll a ball, then let go while moving to throw it"
            };
            AutomationProperties.SetHelpText(choice, (string)choice.ToolTip);
            tools.Add(tool, choice);
            toolRow.Children.Add(choice);
        }
        void AddTool(Button button, string description)
        {
            button.Margin = Gap;
            button.ToolTip = description;
            AutomationProperties.SetHelpText(button, description);
            toolRow.Children.Add(button);
        }
        AddTool(ActionButton("Wind", openWind), "Set wind direction and strength");
        globe = ActionButton("Shake", () => { desktop.TriggerSnowGlobe(); banner.Shake(); });
        AddTool(globe, "Shake the snow globe");
        plough = ActionButton("Plough", desktop.TriggerPlough);
        AddTool(plough, "Send a snow plough along the taskbar");
        var sweep = ActionButton("Sweep", desktop.Clear);
        AddTool(sweep, "Clear settled snow and particles immediately");
        if (!compact)
            SizeChanged += (_, _) =>
            {
                globe.Content = ActualWidth >= 535 ? "Shake globe" : "Shake";
                sweep.Content = ActualWidth >= 535 ? "Clear snow" : "Sweep";
            };
        Children.Add(Heading("Desktop tools"));
        Children.Add(toolRow);

        if (!compact)
        {
            var windCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 10, 16, 10),
                Margin = new Thickness(0, 4, 0, 4)
            };
            windCard.SetResourceReference(Border.BackgroundProperty, AppTheme.CardKey);
            windCard.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);

            var windLayout = new Grid();
            windLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            windLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            windPad = new WindPad(
                settings.Wind,
                value =>
                {
                    settings.SetWind(value);
                    UpdateWindLive(value);
                },
                onChanged)
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            windLayout.Children.Add(windPad);

            var windCopy = new StackPanel
            {
                Margin = new Thickness(18, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var windHeading = Interface.Text("Wind", 15, true);
            windHeading.Margin = new Thickness(0, 0, 0, 4);
            AutomationProperties.SetHeadingLevel(windHeading, AutomationHeadingLevel.Level3);
            windCopy.Children.Add(windHeading);

            windReading = new TextBlock
            {
                FontSize = 14,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6)
            };
            windReading.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextPrimaryKey);
            AutomationProperties.SetLiveSetting(windReading, AutomationLiveSetting.Polite);
            windCopy.Children.Add(windReading);

            var windHelp = Interface.Detail("Drag the dial or use arrow keys to steer precipitation. Press Home to calm the wind.");
            windHelp.FontSize = 12.5;
            windHelp.Margin = new Thickness(0, 0, 0, 12);
            windCopy.Children.Add(windHelp);

            windReset = ActionButton("Reset calm", () =>
            {
                settings.SetWind(Vector2.Zero);
                windPad?.SyncWind(Vector2.Zero);
                UpdateWindLive(Vector2.Zero);
                onChanged();
            });
            windReset.Height = 30;
            windReset.Padding = new Thickness(11, 0, 11, 0);
            windReset.HorizontalAlignment = HorizontalAlignment.Left;
            windReset.ToolTip = "Set wind back to calm";
            AutomationProperties.SetName(windReset, "Clear wind");
            windCopy.Children.Add(windReset);

            Grid.SetColumn(windCopy, 1);
            windLayout.Children.Add(windCopy);
            windCard.Child = windLayout;
            Children.Add(windCard);
        }

        var toyHeader = new DockPanel { Margin = new Thickness(0, compact ? 6 : 10, 0, 7) };
        putAway = ActionButton("Put all away", toys.PutAllAway);
        remove = ActionButton("Remove last", () =>
        {
            var placed = toys.GetPlacedToys();
            if (placed.Count > 0) toys.Remove(placed[^1].Id);
        });
        remove.ToolTip = "Put the most recently placed toy away";
        AutomationProperties.SetName(remove, "Remove last toy");
        foreach (var button in new[] { putAway, remove })
        {
            button.Height = compact ? 26 : 29;
            button.Padding = new Thickness(compact ? 6 : 10, 1, compact ? 6 : 10, 1);
            button.Margin = new Thickness(5, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            toyHeader.Children.Add(button);
        }
        var labelToys = Heading("Toys");
        labelToys.Margin = new Thickness(0, 0, 9, 0);
        labelToys.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(labelToys, Dock.Left);
        toyHeader.Children.Add(labelToys);
        count.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        count.FontSize = compact ? 11.5 : 13;
        AutomationProperties.SetLiveSetting(count, AutomationLiveSetting.Polite);
        toyHeader.Children.Add(count);
        Children.Add(toyHeader);

        displays.Margin = new Thickness(0, 0, 0, 8);
        displays.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(displays, "Place toys on display");
        displays.DropDownOpened += (_, _) => RefreshDisplays();
        displays.DropDownClosed += (_, _) => RefreshToys();
        Children.Add(displays);
        shelf = Row(compact ? 4 : 6);
        foreach (var entry in ToyEngine.Catalog)
        {
            var tile = ActionButton("", () => Place(entry));
            tile.ToolTip = $"{entry.Name} — {entry.Summary}";
            tile.Height = compact ? 58 : 72;
            tile.Margin = Gap;
            tile.Padding = new Thickness(2, 0, 2, 0);
            AutomationProperties.SetName(tile, $"Place {entry.Name}");
            AutomationProperties.SetHelpText(tile, entry.Summary);
            var body = new StackPanel();
            var icon = new ToyIconElement(entry.Kind, WalrusCoatStyle.Slate)
            {
                Width = compact ? 28 : 38, Height = compact ? 25 : 34, HorizontalAlignment = HorizontalAlignment.Center
            };
            icons.Add(icon);
            body.Children.Add(icon);
            var caption = entry.Kind switch
            {
                ToyKind.Chimes => "Chimes",
                ToyKind.Stove => "Kettle",
                ToyKind.AuroraJar => "Aurora",
                ToyKind.CurlingStone => "Stone",
                ToyKind.YarnBall => "Yarn",
                ToyKind.PaperCrane => "Crane",
                ToyKind.SnowOwl => "Owl",
                _ => entry.Kind.ToString()
            };
            body.Children.Add(new TextBlock
            {
                Text = caption, FontSize = 11.5, TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, compact ? 2 : 3, 0, 0)
            });
            tile.Content = body;
            shelf.Children.Add(tile);
        }
        Children.Add(shelf);
        if (!compact)
        {
            var placedToys = new PlacedToysPanel(toys)
            {
                Margin = new Thickness(0, 6, 0, 2)
            };
            Children.Add(placedToys);
        }
        var audio = new DockPanel { Margin = new Thickness(0, compact ? 5 : 10, 0, 0) };
        mute = ActionButton("", () =>
        {
            if (settings.SoundEnabled && settings.SoundVolume <= 0)
                settings.SoundVolume = 0.45;
            else
                settings.SoundEnabled = !settings.SoundEnabled;
            onChanged();
        });
        mute.Width = 35;
        mute.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(mute, Dock.Left);
        audio.Children.Add(mute);
        DockPanel.SetDock(percent, Dock.Right);
        audio.Children.Add(percent);
        volume.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(volume, "Sound volume");
        volume.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            settings.SoundVolume = volume.Value;
            onChanged();
        };
        audio.Children.Add(volume);
        Children.Add(audio);

        Loaded += (_, _) =>
        {
            settings.Changed += Refresh;
            toys.Changed += RefreshToys;
            RefreshDisplays();
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            settings.Changed -= Refresh;
            toys.Changed -= RefreshToys;
        };
        RefreshDisplays();
        Refresh();
    }

    private void RefreshDisplays()
    {
        var screens = desktop.Screens;
        var selected = displays.SelectedItem is DesktopScreen last ? last.Id : Tray.Screen.FromPoint(Tray.Control.MousePosition).DeviceName;
        var match = screens.FirstOrDefault(s => string.Equals(s.Id, selected, StringComparison.OrdinalIgnoreCase));
        if (displays.ItemsSource is not IReadOnlyList<DesktopScreen> previous || !screens.SequenceEqual(previous))
            displays.ItemsSource = screens;
        if (match.Id is not null) displays.SelectedItem = match;
        else if (screens.Count > 0) displays.SelectedIndex = 0;
        displays.Visibility = screens.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Place(ToyCatalogEntry entry)
    {
        if (displays.SelectedItem is DesktopScreen selected)
        {
            var screen = desktop.Screens.FirstOrDefault(s => s.Id == selected.Id);
            if (screen.Id is not null && toys.Spawn(entry.Kind, screen) != Guid.Empty)
            {
                // Spawn already queues the sound appropriate to this toy.
                RefreshToys();
                return;
            }
        }
        RefreshDisplays();
        count.Text = toys.Count >= ToyStore.MaxToys ? "Shelf full" : "Check display";
    }

    private void RefreshToys()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(RefreshToys); return; }
        var total = toys.Count;
        count.Text = total == 0 ? "Pick a toy" : total >= ToyStore.MaxToys ? "Shelf full" : $"{total} placed";
        putAway.IsEnabled = remove.IsEnabled = total > 0;
        shelf.IsEnabled = total < ToyStore.MaxToys;
    }

    internal void Refresh()
    {
        syncing = true;
        try
        {
            var effect = Enum.TryParse<WeatherEffect>(settings.Effect, out var e) && effects.ContainsKey(e) ? e : WeatherEffect.Snow;
            var preset = Enum.TryParse<WeatherPreset>(settings.Preset, out var p) && presets.ContainsKey(p) ? p : WeatherPreset.Steady;
            effects[effect].IsChecked = true;
            presets[preset].IsChecked = true;
            if (tools.TryGetValue(settings.Tool, out var tool)) tool.IsChecked = true;
            foreach (var (key, item) in presets)
            {
                item.IsEnabled = effect != WeatherEffect.Clear;
                item.Content = WeatherSettings.IntensityLabel(key);
                AutomationProperties.SetName(item, item.Content.ToString());
            }
            overApps.IsChecked = settings.OverApps;
            play.IsEnabled = settings.OverApps;
            play.IsChecked = settings.OverApps && settings.PlayOverApps;
            pause.Content = settings.Enabled ? "Pause" : "Resume";
            globe.IsEnabled = plough.IsEnabled = settings.Enabled;
            var title = effect == WeatherEffect.Clear ? "Clear skies" : effect.ToString();
            headline.Text = settings.Enabled ? title : $"{title} paused";
            var wind = settings.Wind.Length() < 0.03f ? "Calm wind" : WindPad.DescribeWind(settings.Wind, effect);
            status.Text = effect == WeatherEffect.Clear ? wind : $"{presets[preset].Content}  ·  {wind}";
            banner.SetWeather(effect, preset, settings.Wind, settings.Enabled);
            if (windReading is not null)
                windReading.Text = WindPad.DescribeWind(settings.Wind, effect);
            if (windReset is not null)
                windReset.IsEnabled = settings.Wind.Length() >= 0.01f;
            windPad?.SyncWind(settings.Wind);
            RefreshMoods();
            var enabled = settings.SoundEnabled;
            var zeroVolume = enabled && settings.SoundVolume <= 0;
            var muted = !enabled || zeroVolume;
            if (mute.Tag is not bool previous || previous != muted)
            {
                mute.Content = Interface.Icon(muted ? Interface.SpeakerMutedPath : Interface.SpeakerPath, AppTheme.TextPrimaryKey);
                mute.Tag = muted;
            }
            var muteTooltip = !enabled
                ? "Enable sound"
                : zeroVolume
                    ? "Volume is 0% — click to restore sound"
                    : "Mute sound";
            mute.ToolTip = muteTooltip;
            AutomationProperties.SetName(mute, muteTooltip);
            volume.Value = settings.SoundVolume;
            volume.IsEnabled = enabled;
            percent.Text = enabled ? $"{Math.Round(volume.Value * 100)}%" : "Off";
            foreach (var icon in icons) icon.SetCoat(settings.WalrusCoat == "Cinnamon" ? WalrusCoatStyle.Cinnamon : WalrusCoatStyle.Slate);
            RefreshToys();
        }
        finally { syncing = false; }
    }

    private void UpdateWindLive(Vector2 value)
    {
        var effect = Enum.TryParse<WeatherEffect>(settings.Effect, out var e) && effects.ContainsKey(e) ? e : WeatherEffect.Snow;
        var preset = Enum.TryParse<WeatherPreset>(settings.Preset, out var p) && presets.ContainsKey(p) ? p : WeatherPreset.Steady;
        var description = value.Length() < 0.03f ? "Calm wind" : WindPad.DescribeWind(value, effect);
        status.Text = effect == WeatherEffect.Clear ? description : $"{presets[preset].Content}  ·  {description}";
        banner.SetWeather(effect, preset, value, settings.Enabled);
        if (windReading is not null)
            windReading.Text = WindPad.DescribeWind(value, effect);
        if (windReset is not null)
            windReset.IsEnabled = value.Length() >= 0.01f;
    }

    private static bool IsBuiltInMood(WeatherMood mood) =>
        WeatherSettings.BuiltInMoods.Any(b => string.Equals(b.Name, mood.Name, StringComparison.OrdinalIgnoreCase));

    private void SaveCurrentMood()
    {
        if (moodNameInput is null) return;
        var name = moodNameInput.Text.Trim();
        if (name.Length == 0)
        {
            ShowMoodHint("Name required");
            return;
        }
        if (WeatherSettings.BuiltInMoods.Any(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            ShowMoodHint("Built-in name");
            return;
        }
        var exists = settings.Moods.Any(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
        if (!settings.SaveMood(settings.CaptureMood(name)))
        {
            ShowMoodHint(!exists && settings.Moods.Count >= WeatherSettings.MaxMoods
                ? "Mood list full"
                : "Could not save mood");
            return;
        }
        moodNameInput.Text = string.Empty;
        ShowMoodHint(string.Empty);
        RefreshMoods();
        onChanged();
    }

    private void ShowMoodHint(string text)
    {
        if (moodHint is null) return;
        moodHint.Text = text;
        moodHint.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RefreshMoods()
    {
        if (moodRow is null) return;
        var all = settings.AllMoods;
        var signature = string.Join("\u001f", all.Select(m =>
            $"{m.Name}|{m.Effect}|{m.Preset}|{m.WindX:F3}|{m.WindY:F3}|{m.WeatherOpacity:F3}|{m.SoundEnabled}|{m.SoundVolume:F3}|{IsBuiltInMood(m)}"));
        if (!string.Equals(signature, lastMoodSignature, StringComparison.Ordinal))
        {
            lastMoodSignature = signature;
            moodRow.Children.Clear();
            moodButtons.Clear();
            foreach (var mood in all)
            {
                var builtIn = IsBuiltInMood(mood);
                var apply = ActionButton(mood.Name, () =>
                {
                    settings.ApplyMood(mood);
                    ShowMoodHint(string.Empty);
                    onChanged();
                });
                apply.Height = 30;
                apply.Padding = new Thickness(11, 0, 11, 0);
                apply.ToolTip = $"{mood.Name} — {mood.Effect}, {WeatherSettings.IntensityLabel(Enum.TryParse<WeatherPreset>(mood.Preset, out var mp) ? mp : WeatherPreset.Steady)}";
                AutomationProperties.SetName(apply, mood.Name);
                moodButtons.Add((mood, apply));

                if (builtIn)
                {
                    apply.Margin = new Thickness(0, 0, 6, 6);
                    moodRow.Children.Add(apply);
                }
                else
                {
                    var menu = new ContextMenu();
                    AppTheme.AttachContextMenu(menu);
                    var removeItem = new MenuItem { Header = $"Remove \"{mood.Name}\"" };
                    removeItem.Click += (_, _) =>
                    {
                        if (settings.RemoveMood(mood.Name))
                        {
                            ShowMoodHint(string.Empty);
                            RefreshMoods();
                            onChanged();
                        }
                    };
                    menu.Items.Add(removeItem);
                    apply.ContextMenu = menu;
                    apply.Margin = new Thickness(0);

                    var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 6) };
                    pair.Children.Add(apply);

                    var delete = ActionButton("×", () =>
                    {
                        if (settings.RemoveMood(mood.Name))
                        {
                            ShowMoodHint(string.Empty);
                            RefreshMoods();
                            onChanged();
                        }
                    });
                    delete.Width = 26;
                    delete.Height = 30;
                    delete.Padding = new Thickness(0);
                    delete.Margin = new Thickness(2, 0, 0, 0);
                    delete.ToolTip = $"Remove mood \"{mood.Name}\"";
                    AutomationProperties.SetName(delete, $"Remove mood {mood.Name}");
                    pair.Children.Add(delete);

                    moodRow.Children.Add(pair);
                }
            }
        }

        foreach (var (mood, button) in moodButtons)
        {
            var active =
                string.Equals(settings.Effect, mood.Effect, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(settings.Preset, mood.Preset, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(settings.WindX - mood.WindX) < 0.02f &&
                Math.Abs(settings.WindY - mood.WindY) < 0.02f &&
                Math.Abs(settings.WeatherOpacity - mood.WeatherOpacity) < 0.02;
            if (active)
            {
                button.SetResourceReference(Control.BorderBrushProperty, AppTheme.AccentKey);
                button.BorderThickness = new Thickness(1.5);
                button.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                button.ClearValue(Control.BorderBrushProperty);
                button.ClearValue(Control.BorderThicknessProperty);
                button.ClearValue(Control.FontWeightProperty);
            }
        }
    }

    private Thickness Gap => new(0, 0, compact ? 5 : 7, compact ? 5 : 7);
    private UniformGrid Row(int columns) => new() { Columns = columns, Margin = new Thickness(0, 0, -Gap.Right, 0) };
    private TextBlock Heading(string text)
    {
        var label = Interface.Text(text, compact ? 13 : 16, true);
        label.Margin = new Thickness(0, compact ? 8 : 11, 0, compact ? 6 : 8);
        AutomationProperties.SetHeadingLevel(label, AutomationHeadingLevel.Level2);
        return label;
    }

    private Button ActionButton(string text, Action click)
    {
        var button = new Button
        {
            Content = text, Padding = new Thickness(2, 0, 2, 0), FontSize = compact ? 11.5 : 12.5,
            Height = compact ? 30 : 34, Cursor = Cursors.Hand
        };
        button.Click += (_, _) => click();
        return button;
    }

    private RadioButton Choice(string text, Action click)
    {
        var radio = new RadioButton
        {
            Content = text, Margin = Gap, FontSize = compact ? 11.5 : 12.5, Height = compact ? 30 : 34
        };
        AutomationProperties.SetName(radio, text);
        radio.SetResourceReference(StyleProperty, "Theme.WeatherChoice");
        radio.Click += (_, _) => { if (!syncing) click(); };
        return radio;
    }

    private static string Symbol(WeatherEffect effect) => effect switch
    {
        WeatherEffect.Snow => Interface.SnowflakePath,
        WeatherEffect.Rain => "M5 12 C1 11 2 5 7 6 C9 0 17 1 18 7 C23 6 24 12 20 13 H6 M8 16 L6 20 M13 16 L11 22 M18 16 L16 20",
        WeatherEffect.Storm => "M14 2 L4 14 H11 L9 22 L20 9 H13 Z",
        WeatherEffect.Leaves => "M4 17 C2 6 13 7 20 3 C21 16 14 23 4 17 Z M3 21 L15 10",
        WeatherEffect.Petals => "M10 9 C1 2 20 -1 14 9 C23 1 25 18 15 13 C26 20 9 26 12 15 C5 27 -2 12 9 13 C-2 15 3 1 10 9 Z M12 10 A2 2 0 1 0 12.1 10",
        WeatherEffect.Fireflies => Interface.SparklePath + " M18 3 V7 M16 5 H20 M5 16 V20 M3 18 H7",
        WeatherEffect.Meteors => "M12 5 L4 13 A5 5 0 1 0 11 20 L21 10 M9 15 L20 3 M14 17 L21 10",
        WeatherEffect.Mist => "M5 6 H18 M2 10 H15 M18 10 H22 M5 14 H20 M3 18 H13 M16 18 H19",
        WeatherEffect.Cloud => "M6 18 C0 18 0 9 6 9 C7 2 17 2 18 10 C24 10 24 18 18 18 Z",
        _ => "M17 12 A5 5 0 1 1 16.99 11.9 M12 2 V4 M12 20 V22 M2 12 H4 M20 12 H22 M5 5 L6.5 6.5 M17.5 17.5 L19 19 M5 19 L6.5 17.5 M17.5 6.5 L19 5"
    };

    private sealed class ToyIconElement : FrameworkElement
    {
        private readonly ToyKind kind;
        private WalrusCoatStyle coat;

        public ToyIconElement(ToyKind kind, WalrusCoatStyle coat)
        {
            this.kind = kind;
            this.coat = coat;
        }

        public void SetCoat(WalrusCoatStyle value)
        {
            if (coat == value) return;
            coat = value;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth < 4 || ActualHeight < 4) return;
            ToyRenderer.DrawToyIcon(dc, kind, new Rect(0, 0, ActualWidth, ActualHeight), coat);
        }
    }

}
