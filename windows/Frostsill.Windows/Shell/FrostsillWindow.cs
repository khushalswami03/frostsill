using System.Globalization;
using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using Frostsill.Windows.Audio;
using Frostsill.Windows.Decorations;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;
using Frostsill.Windows.Wallpapers;

namespace Frostsill.Windows.Shell;

internal static class FrostsillWindow
{
    internal const string VersionLabel = "0.1.0 preview";
    internal const string SnowballPath = "M 14,6 A 7,7 0 1 0 14.01,6 Z M 2,9 L 5,9 M 1,13 L 4.5,13 M 2,17 L 5,17";
    internal const string SnowmanPath = "M 12,3 A 4,4 0 1 0 12.01,3 Z M 12,11 A 5.2,5.2 0 1 0 12.01,11 Z M 7,14 L 3,11.5 M 17,14 L 21,11.5";
    internal const string PawPath = "M12 12 C8 12 5 16 6 19 C7 22 10 20 12 20 C14 20 17 22 18 19 C19 16 16 12 12 12 Z M4 9 A2 2.4 0 1 0 4.01 9 Z M9 4 A2 2.6 0 1 0 9.01 4 Z M15 4 A2 2.6 0 1 0 15.01 4 Z M20 9 A2 2.4 0 1 0 20.01 9 Z";
    internal const string OverAppsPath = "M 3,8.5 L 12,3.5 L 21,8.5 L 12,13.5 Z M 3,13 L 12,18 L 21,13 M 3,17.5 L 12,22 L 21,17.5";

    public static Window Create(DesktopHost desktop, DecorationService decorations, string dataDirectory,
        Action replayWalkthrough) =>
        Create(desktop, decorations, dataDirectory, replayWalkthrough, null, null, null, null, null, null);

    public static Window Create(
        DesktopHost desktop,
        DecorationService decorations,
        string dataDirectory,
        Action replayWalkthrough,
        WeatherSettings? settings,
        ToyEngine? toys,
        SoundEngine? sound,
        Action? onSettingsChanged,
        string? executablePath = null,
        string? initialSection = null,
        Action? openWind = null, Action? quit = null)
    {
        var area = SystemParameters.WorkArea;
        var window = Interface.Window("Frostsill", Math.Min(978, area.Width), Math.Min(740, area.Height));
        window.MinWidth = Math.Min(740, area.Width);
        window.MinHeight = Math.Min(510, area.Height);
        window.UseLayoutRounding = true;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(222) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        var sidebar = new DockPanel { LastChildFill = true };
        sidebar.SetResourceReference(Panel.BackgroundProperty, AppTheme.SidebarBackgroundKey);
        var sidebarBorder = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = sidebar
        };
        sidebarBorder.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);

        var globe = new SnowGlobeBanner(decorations, desktop)
        {
            Height = 132,
            Margin = new Thickness(12, 14, 12, 12)
        };
        DockPanel.SetDock(globe, Dock.Top);
        sidebar.Children.Add(globe);

        var version = new TextBlock
        {
            Text = VersionLabel,
            FontSize = 11.5,
            Margin = new Thickness(16, 8, 12, 14)
        };
        version.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        DockPanel.SetDock(version, Dock.Bottom);
        sidebar.Children.Add(version);
        if (quit is not null)
        {
            var exit = Interface.Button("Quit Frostsill", (_, _) => quit());
            exit.Margin = new Thickness(12, 6, 12, 2);
            exit.ToolTip = "Stop effects and close Frostsill. Closing this window keeps Frostsill in the tray.";
            DockPanel.SetDock(exit, Dock.Bottom);
            sidebar.Children.Add(exit);
        }

        var menu = new ListBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 0, 10, 0)
        };
        var items = new List<(string Icon, string Title)>
        {
            (Interface.PhotoPath, "Wallpapers"),
            (Interface.TreePath, "Decorations")
        };
        var hasSettings = settings is not null && sound is not null && onSettingsChanged is not null;
        var hasWeather = hasSettings && toys is not null && openWind is not null;
        if (hasWeather) items.Insert(0, (Interface.SnowflakePath, "Weather"));
        if (hasSettings)
            items.Add((Interface.SettingsPath, "Settings"));
        items.Add((Interface.BookPath, "Guide"));

        foreach (var (iconData, title) in items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var icon = Interface.Icon(iconData, AppTheme.TextPrimaryKey, 15, 1.65);
            icon.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text = title, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
            var item = new ListBoxItem { Content = row, Padding = new Thickness(10, 10, 8, 10), Tag = title };
            AutomationProperties.SetName(item, title);
            menu.Items.Add(item);
        }
        sidebar.Children.Add(menu);
        grid.Children.Add(sidebarBorder);

        var detail = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        Grid.SetColumn(detail, 1);
        grid.Children.Add(detail);
        window.PreviewKeyDown += (_, e) =>
        {
            if (detail.Content is ScenePanel scene && !scene.IsKeyboardFocusWithin &&
                Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
            {
                scene.MoveHistory(e.Key == Key.Y);
                e.Handled = true;
            }
        };
        var pages = new FrameworkElement?[items.Count];
        var exePath = executablePath ?? Environment.ProcessPath ?? string.Empty;
        menu.SelectionChanged += (_, _) =>
        {
            var index = menu.SelectedIndex;
            if (index < 0 || index >= items.Count) return;
            var section = items[index].Title;
            detail.Content = pages[index] ??= section switch
            {
                "Weather" => new ScrollViewer
                {
                    Content = new WeatherPanel(settings!, desktop, toys!, onSettingsChanged!, openWind!, compact: false),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                },
                "Wallpapers" => new WallpaperPanel(new WallpaperLibrary(dataDirectory), desktop),
                "Decorations" => new ScenePanel(decorations, desktop),
                "Settings" => new SettingsPanel(settings!, desktop, sound!, onSettingsChanged!, exePath),
                _ => Guide(replayWalkthrough)
            };
        };

        void SelectByName(string section)
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Title, section, StringComparison.OrdinalIgnoreCase))
                {
                    menu.SelectedIndex = i;
                    return;
                }
            }
        }

        window.Tag = (Action<string>)SelectByName;
        SelectByName(initialSection ?? (hasWeather ? "Weather" : "Decorations"));
        if (menu.SelectedIndex < 0) menu.SelectedIndex = 0;
        window.Content = grid;
        return window;
    }

    internal static void SelectSection(Window window, string section)
    {
        if (window.Tag is Action<string> select)
            select(section);
    }

    private static ScrollViewer Guide(Action replay)
    {
        var content = new StackPanel { Margin = new Thickness(28, 24, 28, 24) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var walkthrough = Interface.Button("Replay Walkthrough", (_, _) => replay());
        walkthrough.Margin = new Thickness(0);
        DockPanel.SetDock(walkthrough, Dock.Right);
        header.Children.Add(walkthrough);
        var title = Interface.Text("Guide", 26, true);
        title.Margin = new Thickness(0);
        header.Children.Add(title);
        content.Children.Add(header);

        content.Children.Add(Group("Snow controls",
        [
            (Interface.SnowflakePath, WelcomeWindow.Pages[0].Title, WelcomeWindow.Pages[0].Detail),
            (Interface.WindPath, WelcomeWindow.Pages[1].Title, WelcomeWindow.Pages[1].Detail),
            (Interface.TrayPath, WelcomeWindow.Pages[2].Title, WelcomeWindow.Pages[2].Detail),
            (OverAppsPath, WelcomeWindow.Pages[3].Title, WelcomeWindow.Pages[3].Detail)
        ]));
        content.Children.Add(Group("Weather and toys",
        [
            (Interface.SparklePath, "Change the weather", "Pick an effect and intensity in Weather. Clear skies gradually melt snow. Snow settles above the taskbar and on smaller windows. When it is as deep as the snow machine is tall, the machine clears it. Clear snow (Sweep in the tray) removes it immediately. Pause freezes the desktop effects."),
            (SnowballPath, "Throw snowballs", "Choose Snowball in Weather, press on the snow above the taskbar and drag to roll a ball. Let go while moving to throw it, or stop first to put it down and throw it later. While Snowball is chosen, snow in front of an app catches your clicks, so switch back to Glove when you are done. Holding Ctrl+Alt does the same with any tool."),
            (SnowmanPath, "Build a snowman", "Put one snowball on another to make a small snowman. Put more on him and he grows. Click him to change his outfit. Right-click a snowball to shape it into a snowman or a snow owl."),
            (OverAppsPath, "Work under the weather", "Over apps keeps weather and toys visible as you work. Click through to type or scroll. Hold Ctrl+Alt to play with toys without leaving your app. Adjust opacity and app exclusions in Settings. Pause hides the overlay."),
            (PawPath, "Keep an animal", "Place a dog, cat, penguin, duck or sheep. They wander along the snow, notice your pointer and nap. Hold Ctrl+Alt and click one to hear it. Dogs and cats chase the yarn ball. A second animal of the same kind gets a different coat."),
            (Interface.TreePath, "Play with toys", "Pick a toy, then hold Ctrl+Alt or switch on Play with toys. Click or drag the toy without leaving your app. Release a fast drag to toss the yarn ball, curling stone or an animal. Roll the yarn into the icicle chimes, or knock one curling stone into another."),
            (Interface.SettingsPath, "Reduce resource use", "Set a lower frame limit in Settings. Battery saver caps animation at 60 fps, and Windows reduced motion takes priority.")
        ]));
        content.Children.Add(Group("Make it yours",
        [
            (Interface.PhotoPath, "Set a wallpaper", "Choose a winter scene or import a picture and apply it to one display or all of them."),
            (Interface.TreePath, "Decorate the desktop", "Choose a postcard preset or open the Scene Editor to arrange props and hang glowing lights. Enable Push with Cursor to slide decorations. Use Ctrl+Z and Ctrl+Y to undo or redo changes on the selected display.")
        ]));
        return new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static GroupBox Group(string title, (string Icon, string Title, string Detail)[] rows)
    {
        var body = new StackPanel { Margin = new Thickness(12, 12, 12, 4) };
        foreach (var (iconData, heading, detail) in rows)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var badge = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                VerticalAlignment = VerticalAlignment.Top,
                Child = Interface.Icon(iconData, AppTheme.AccentKey, 15, 1.7)
            };
            badge.SetResourceReference(Border.BackgroundProperty, AppTheme.SurfaceSubtleKey);
            badge.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);
            badge.BorderThickness = new Thickness(1);
            row.Children.Add(badge);

            var copy = new StackPanel { Margin = new Thickness(4, 0, 0, 0) };
            var headingText = Interface.Text(heading, 14, true);
            headingText.Margin = new Thickness(0, 0, 0, 3);
            copy.Children.Add(headingText);
            var detailText = Interface.Detail(detail);
            detailText.FontSize = 13.5;
            detailText.Margin = new Thickness(0);
            copy.Children.Add(detailText);
            Grid.SetColumn(copy, 1);
            row.Children.Add(copy);
            body.Children.Add(row);
        }
        return new GroupBox { Header = title, Content = body, Margin = new Thickness(0, 0, 0, 16) };
    }

    private sealed class SnowGlobeBanner : FrameworkElement
    {
        private static readonly Brush NightSky = CreateSkyGradient(
            Color.FromRgb(11, 28, 56), Color.FromRgb(42, 82, 118), Color.FromRgb(96, 134, 162));
        private static readonly Brush DawnSky = CreateSkyGradient(
            Color.FromRgb(43, 58, 103), Color.FromRgb(138, 127, 168), Color.FromRgb(218, 174, 162));
        private static readonly Brush DaySky = CreateSkyGradient(
            Color.FromRgb(64, 108, 152), Color.FromRgb(116, 154, 186), Color.FromRgb(176, 200, 218));
        private static readonly Brush DuskSky = CreateSkyGradient(
            Color.FromRgb(30, 28, 56), Color.FromRgb(84, 72, 106), Color.FromRgb(176, 122, 130));
        private static readonly Brush DriftFill = CreateSnowGradient();
        private static readonly Brush DriftRim = Interface.FreezeBrush(Color.FromArgb(230, 255, 255, 255));
        private static readonly Brush GlassRim = Interface.FreezeBrush(Color.FromArgb(62, 255, 255, 255));
        private static readonly Brush StarBrush = Interface.FreezeBrush(Color.FromArgb(155, 255, 255, 255));
        private static readonly Brush MoonGlow = Interface.FreezeRadial(
            Color.FromArgb(72, 214, 232, 255), Color.FromArgb(0, 214, 232, 255), 0.5);
        private static readonly Brush MoonBody = Interface.FreezeBrush(Color.FromRgb(236, 244, 252));
        private static readonly Geometry MoonCrescent = Interface.CreateCrescentGeometry(7.5, 3.2, -2);
        private static readonly Brush FlakeBright = Interface.FreezeRadial(
            Color.FromArgb(245, 255, 255, 255), Color.FromArgb(0, 224, 240, 255), 0.5);
        private static readonly Brush FlakeSoft = Interface.FreezeRadial(
            Color.FromArgb(165, 235, 246, 255), Color.FromArgb(0, 210, 230, 252), 0.5);
        private static readonly Brush TitleShadow = Interface.FreezeBrush(Color.FromArgb(120, 6, 14, 28));
        private static readonly Brush TitleBrush = Interface.FreezeBrush(Color.FromRgb(255, 255, 255));
        private static readonly Brush SubtitleBrush = Interface.FreezeBrush(Color.FromArgb(220, 236, 244, 255));
        private static readonly Brush PropShadow = Interface.FreezeRadial(
            Color.FromArgb(95, 16, 36, 62), Color.FromArgb(0, 16, 36, 62), 0.5);
        private static readonly Pen GlassRimPen = Interface.FreezePen(GlassRim, 1);
        private static readonly Pen DriftRimPen = Interface.FreezePen(DriftRim, 1.0, roundCaps: true);
        private static readonly Pen CordPen = Interface.FreezePen(
            Interface.FreezeBrush(Color.FromArgb(215, 18, 38, 34)), 1.2, roundCaps: true);
        private static readonly Color[] BulbBaseColors =
        [
            Color.FromRgb(255, 118, 126),
            Color.FromRgb(255, 216, 126),
            Color.FromRgb(126, 222, 198),
            Color.FromRgb(132, 196, 255)
        ];
        private static readonly double[] TwinkleAlphas = [0.58, 0.74, 0.88, 1.0];
        private static readonly Brush[][] BulbCoreTiers = BuildBulbCoreTiers();
        private static readonly RadialGradientBrush[][] BulbHaloTiers = BuildBulbHaloTiers();
        private static readonly Typeface TitleType = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface SubType = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal);

        private readonly DecorationService decorations;
        private readonly DesktopHost desktop;
        private readonly DispatcherTimer timer;
        private readonly DateTime started = DateTime.UtcNow;
        private double phase;
        private double cachedWidth = -1;
        private double cachedHeight = -1;
        private RectangleGeometry? cachedClip;
        private Geometry? cachedDrift;
        private Geometry? cachedRim;
        private Geometry[] cachedCords = [];
        private IReadOnlyList<DecorationPiece> activePieces = [];
        private string statusLine = "Winter desktop";
        private Window? owner;
        private (double Dpi, string Status, FormattedText Heading, FormattedText Shadow, FormattedText Sub, FormattedText SubShadow)? textCache;

        public SnowGlobeBanner(DecorationService decorations, DesktopHost desktop)
        {
            this.decorations = decorations;
            this.desktop = desktop;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
            timer.Tick += (_, _) =>
            {
                phase = (DateTime.UtcNow - started).TotalSeconds;
                InvalidateVisual();
            };
            Loaded += (_, _) =>
            {
                decorations.Changed += OnDecorationsChanged;
                RefreshScene();
                owner = Window.GetWindow(this);
                if (owner is not null) owner.StateChanged += UpdateTimer;
                UpdateTimer(null, EventArgs.Empty);
            };
            Unloaded += (_, _) =>
            {
                if (owner is not null) owner.StateChanged -= UpdateTimer;
                owner = null;
                decorations.Changed -= OnDecorationsChanged;
                timer.Stop();
            };
            RefreshScene();
        }

        private void UpdateTimer(object? sender, EventArgs args)
        {
            timer.IsEnabled = SystemParameters.ClientAreaAnimation && owner?.WindowState != WindowState.Minimized;
        }

        private void OnDecorationsChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.CheckAccess()) RefreshScene();
            else _ = Dispatcher.BeginInvoke(RefreshScene);
        }

        private void RefreshScene()
        {
            var ids = new List<string>();
            var propCount = 0;
            var screens = desktop.Screens;
            if (screens.Count > 0)
            {
                var scene = decorations.Scene(screens[0].Id);
                propCount = scene.Props.Count;
                foreach (var prop in scene.Props)
                    if (!ids.Contains(prop.AssetId)) ids.Add(prop.AssetId);
            }
            var pieces = ids.Take(3)
                .Select(id => decorations.Catalog.Find(id))
                .Where(piece => piece is not null)
                .Cast<DecorationPiece>()
                .ToList();
            if (pieces.Count == 0 && decorations.Catalog.Find("Snowman") is { } snowman)
                pieces.Add(snowman);
            activePieces = pieces;
            statusLine = propCount > 0 ? $"{propCount} prop{(propCount == 1 ? "" : "s")} placed" : "Winter desktop";
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 40 || height < 40) return;

            EnsureSizeCaches(width, height);

            var hour = DateTime.Now.Hour;
            var isNight = hour is < 6 or >= 19;
            var sky = hour switch
            {
                >= 6 and < 9 => DawnSky,
                >= 9 and < 16 => DaySky,
                >= 16 and < 19 => DuskSky,
                _ => NightSky
            };

            dc.PushClip(cachedClip);
            dc.DrawRectangle(sky, null, new Rect(0, 0, width, height));

            if (isNight)
            {
                for (int i = 0; i < 16; i++)
                {
                    var x = (i * 41 + 13) % Math.Max(1, (int)width);
                    var y = 10 + (i * 29 + 7) % Math.Max(1, (int)(height * 0.56));
                    var r = i % 5 == 0 ? 1.0 : 0.65;
                    dc.DrawEllipse(StarBrush, null, new Point(x, y), r, r);
                }
                var moon = new Point(width - 28, 30);
                dc.DrawEllipse(MoonGlow, null, moon, 16, 16);
                dc.PushTransform(new TranslateTransform(moon.X, moon.Y));
                dc.DrawGeometry(MoonBody, null, MoonCrescent);
                dc.Pop();
            }

            // Drifting soft radial snowflakes
            for (int i = 0; i < 24; i++)
            {
                var seedX = Hash(i, 1);
                var seedY = Hash(i, 2);
                var depth = 0.4 + 0.6 * Hash(i, 3);
                var sway = Math.Sin(phase * (0.7 + depth) + seedX * 6.28) * 4;
                var x = PositiveMod(seedX * (width + 10) + phase * (4 + 8 * depth) + sway, width + 10) - 5;
                var y = PositiveMod(seedY * (height + 10) + phase * (10 + 16 * depth), height + 10) - 5;
                var r = 1.6 + 2.4 * depth;
                dc.DrawEllipse(depth > 0.72 ? FlakeBright : FlakeSoft, null, new Point(x, y), r, r);
            }

            // Festive mini string lights draped along the top edge (pre-frozen twinkle tiers, zero PushOpacity)
            const int swags = 3;
            var span = width / swags;
            var bulbIndex = 0;
            var animate = SystemParameters.ClientAreaAnimation;
            for (int s = 0; s < swags; s++)
            {
                dc.DrawGeometry(null, CordPen, cachedCords[s]);
                var p0x = s * span;
                var p2x = (s + 1) * span;
                var p1x = (p0x + p2x) / 2;
                for (int step = 1; step <= 3; step++)
                {
                    var t = step / 4.0;
                    var u = 1 - t;
                    var bx = u * u * p0x + 2 * u * t * p1x + t * t * p2x;
                    var by = u * u * 2 + 2 * u * t * 20 + t * t * 2;
                    var colorIndex = bulbIndex % BulbBaseColors.Length;
                    var tier = animate
                        ? Math.Clamp((int)Math.Floor((0.5 + 0.5 * Math.Sin(phase * 2.1 + bulbIndex * 1.8)) * TwinkleAlphas.Length), 0, TwinkleAlphas.Length - 1)
                        : TwinkleAlphas.Length - 1;
                    var center = new Point(bx, by + 2.5);
                    dc.DrawEllipse(BulbHaloTiers[tier][colorIndex], null, center, 7.5, 7.5);
                    dc.DrawEllipse(BulbCoreTiers[tier][colorIndex], null, center, 1.9, 2.5);
                    bulbIndex++;
                }
            }

            // Rolling shaded snowdrift drawn before props so smaller decorations stand clearly on top
            dc.DrawGeometry(DriftFill, null, cachedDrift);
            dc.DrawGeometry(null, DriftRimPen, cachedRim);

            if (activePieces.Count > 0)
            {
                var tallest = activePieces.Max(piece => piece.Height);
                var scale = tallest > 44 ? 44.0 / tallest : tallest <= 28 ? 1.5 : 1.0;
                var cursorX = width - 12;
                var baseLine = height - 14;
                for (int i = activePieces.Count - 1; i >= 0; i--)
                {
                    var piece = activePieces[i];
                    var drawW = Math.Round(piece.Width * scale);
                    var drawH = Math.Round(piece.Height * scale);
                    cursorX -= drawW;
                    var top = baseLine - drawH;
                    if (cursorX < width * 0.40) break;
                    dc.DrawEllipse(PropShadow, null, new Point(cursorX + drawW / 2, baseLine + 1), drawW * 0.56, 3.2);
                    dc.DrawImage(decorations.Catalog.Image(piece.Id), new Rect(cursorX, top, drawW, drawH));
                    cursorX -= 5;
                }
            }

            // Title & status overlay with crisp subtle shadow
            var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (textCache is not { } text || text.Dpi != dpi || text.Status != statusLine)
            {
                FormattedText Line(string line, Typeface font, double size, Brush brush) =>
                    new(line, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, font, size, brush, dpi);
                text = (dpi, statusLine, Line("Frostsill", TitleType, 18, TitleBrush), Line("Frostsill", TitleType, 18, TitleShadow),
                    Line(statusLine, SubType, 11.5, SubtitleBrush), Line(statusLine, SubType, 11.5, TitleShadow));
                textCache = text;
            }
            dc.DrawText(text.Shadow, new Point(14, 24));
            dc.DrawText(text.Heading, new Point(13, 23));
            dc.DrawText(text.SubShadow, new Point(14, 46));
            dc.DrawText(text.Sub, new Point(13, 45));

            dc.Pop();
            dc.DrawRoundedRectangle(null, GlassRimPen, new Rect(0.5, 0.5, width - 1, height - 1), 12, 12);
        }

        private void EnsureSizeCaches(double width, double height)
        {
            if (Math.Abs(width - cachedWidth) < 0.1 && Math.Abs(height - cachedHeight) < 0.1 && cachedClip is not null)
                return;
            cachedWidth = width;
            cachedHeight = height;

            var clip = new RectangleGeometry(new Rect(0, 0, width, height), 12, 12);
            clip.Freeze();
            cachedClip = clip;

            var drift = new StreamGeometry();
            using (var ctx = drift.Open())
            {
                ctx.BeginFigure(new Point(0, height), true, true);
                ctx.LineTo(new Point(0, height - 15), false, false);
                ctx.BezierTo(new Point(width * 0.16, height - 25), new Point(width * 0.30, height - 12), new Point(width * 0.48, height - 20), false, false);
                ctx.BezierTo(new Point(width * 0.68, height - 28), new Point(width * 0.84, height - 14), new Point(width, height - 19), false, false);
                ctx.LineTo(new Point(width, height), false, false);
            }
            drift.Freeze();
            cachedDrift = drift;

            var rim = new StreamGeometry();
            using (var ctx = rim.Open())
            {
                ctx.BeginFigure(new Point(0, height - 15), false, false);
                ctx.BezierTo(new Point(width * 0.16, height - 25), new Point(width * 0.30, height - 12), new Point(width * 0.48, height - 20), true, false);
                ctx.BezierTo(new Point(width * 0.68, height - 28), new Point(width * 0.84, height - 14), new Point(width, height - 19), true, false);
            }
            rim.Freeze();
            cachedRim = rim;

            const int swags = 3;
            var span = width / swags;
            cachedCords = new Geometry[swags];
            for (int s = 0; s < swags; s++)
            {
                var p0 = new Point(s * span, 2);
                var p2 = new Point((s + 1) * span, 2);
                var p1 = new Point((p0.X + p2.X) / 2, 20);
                var cord = new StreamGeometry();
                using (var ctx = cord.Open())
                {
                    ctx.BeginFigure(p0, false, false);
                    ctx.QuadraticBezierTo(p1, p2, true, false);
                }
                cord.Freeze();
                cachedCords[s] = cord;
            }
        }

        private static Brush[][] BuildBulbCoreTiers()
        {
            var tiers = new Brush[TwinkleAlphas.Length][];
            for (int t = 0; t < TwinkleAlphas.Length; t++)
            {
                var alpha = (byte)Math.Round(255 * TwinkleAlphas[t]);
                tiers[t] = BulbBaseColors
                    .Select(c => (Brush)Interface.FreezeBrush(Color.FromArgb(alpha, c.R, c.G, c.B)))
                    .ToArray();
            }
            return tiers;
        }

        private static RadialGradientBrush[][] BuildBulbHaloTiers()
        {
            var tiers = new RadialGradientBrush[TwinkleAlphas.Length][];
            for (int t = 0; t < TwinkleAlphas.Length; t++)
            {
                var alpha = (byte)Math.Round(135 * TwinkleAlphas[t]);
                tiers[t] = BulbBaseColors
                    .Select(c => Interface.FreezeRadial(Color.FromArgb(alpha, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 0.5))
                    .ToArray();
            }
            return tiers;
        }

        private static double Hash(int index, int salt)
        {
            var raw = Math.Sin(index * 12.9898 + salt * 78.233) * 43758.5453;
            return raw - Math.Floor(raw);
        }

        private static double PositiveMod(double value, double modulus)
        {
            var result = value % modulus;
            return result < 0 ? result + modulus : result;
        }

        private static LinearGradientBrush CreateSkyGradient(Color top, Color middle, Color bottom)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new(top, 0),
                    new(middle, 0.56),
                    new(bottom, 1)
                }
            };
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush CreateSnowGradient()
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection
                {
                    new(Color.FromRgb(255, 255, 255), 0),
                    new(Color.FromRgb(226, 238, 250), 0.55),
                    new(Color.FromRgb(186, 208, 232), 1)
                }
            };
            brush.Freeze();
            return brush;
        }
    }
}
