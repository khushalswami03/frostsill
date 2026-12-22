using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;

namespace Frostsill.Windows.Wallpapers;

internal sealed class WallpaperPanel : ScrollViewer
{
    internal const int PreviewWidth = 320;
    internal const int PreviewHeight = 200;
    private static readonly Dictionary<(string Id, int Width, int Height), ImageSource> PreviewCache = new();

    private readonly WallpaperLibrary library;
    private readonly DesktopHost desktop;
    private readonly ComboBox displays = new() { MinWidth = 142, MaxWidth = 180, Margin = new Thickness(0, 0, 8, 8) };
    private readonly StackPanel sections = new();
    private readonly TextBlock status = Interface.Detail("");
    private readonly Button apply;
    private readonly Button import;
    private readonly Button restore;
    private readonly List<WallpaperTile> tiles = [];
    private Wallpaper? selected;
    private bool working;
    private int reloadVersion;

    public WallpaperPanel(WallpaperLibrary library, DesktopHost desktop)
    {
        this.library = library;
        this.desktop = desktop;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        var page = new StackPanel { Margin = new Thickness(28, 22, 28, 24) };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        import = Interface.Button("Import…", async (_, _) => await Import());
        import.Margin = new Thickness(0);
        DockPanel.SetDock(import, Dock.Right);
        header.Children.Add(import);
        var title = Interface.Text("Wallpapers", 26, true);
        title.Margin = new Thickness(0, 0, 12, 0);
        header.Children.Add(title);
        page.Children.Add(header);

        var subtitle = Interface.Detail("Choose a display and a picture. Double-click a picture to apply it.");
        subtitle.Margin = new Thickness(0, 0, 0, 12);
        page.Children.Add(subtitle);

        var bar = new WrapPanel();
        AutomationProperties.SetName(displays, "Display for wallpaper and restore");
        displays.DropDownOpened += (_, _) => RefreshDisplays();
        bar.Children.Add(displays);
        apply = Interface.Button("Set wallpaper", (_, _) => ApplySelected(), primary: true);
        apply.Margin = new Thickness(0, 0, 8, 8);
        bar.Children.Add(apply);
        restore = Interface.Button("Restore previous", (_, _) => RestorePrevious());
        restore.Margin = new Thickness(0, 0, 0, 8);
        restore.ToolTip = "Restore the original wallpaper for the selected display or all displays.";
        bar.Children.Add(restore);
        page.Children.Add(bar);
        displays.SelectionChanged += (_, _) =>
        {
            RefreshInUse();
            RefreshButtons();
        };

        status.Margin = new Thickness(0, 0, 0, 8);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);

        page.Children.Add(status);
        page.Children.Add(sections);
        Content = page;

        RefreshDisplays();
        Loaded += async (_, _) =>
        {
            if (tiles.Count > 0 || working) return;
            working = true;
            RefreshButtons();
            try { await Reload(); }
            finally
            {
                working = false;
                RefreshButtons();
            }
        };
        RefreshButtons();
    }

    private sealed record DisplayChoice(string Name, DesktopScreen? Screen)
    {
        public override string ToString() => Name;
    }

    private void RefreshDisplays()
    {
        var initial = displays.ItemsSource is null;
        var previous = displays.SelectedItem as DisplayChoice;
        var choices = new List<DisplayChoice> { new("All displays", null) };
        choices.AddRange(desktop.Screens.Select(screen => new DisplayChoice(screen.Name, screen)));
        displays.ItemsSource = choices;
        displays.SelectedItem = initial ? choices[0] : previous is null ? null
            : choices.FirstOrDefault(choice => choice.Screen?.Id == previous.Screen?.Id);
        if (previous is not null && displays.SelectedItem is null)
            status.Text = "The selected display disconnected. Choose another display.";
    }

    private DisplayChoice? CurrentTarget()
    {
        if (displays.SelectedItem is DisplayChoice choice &&
            (choice.Screen is not { } screen || desktop.Screens.Contains(screen)))
            return choice;

        displays.SelectedIndex = -1;
        status.Text = "The display selection is unavailable. Choose a display and try again.";
        return null;
    }

    private async Task Reload()
    {
        var previous = selected;
        int version = ++reloadVersion;
        sections.Children.Clear();
        tiles.Clear();
        try
        {
            var all = library.List();
            var proceduralItems = all.Where(w => w.Procedural).ToArray();
            var fileWallpapers = all.Where(w => !w.Procedural).ToArray();
            var photos = fileWallpapers.Where(w => w.BuiltIn).ToArray();
            var imported = fileWallpapers.Where(w => !w.BuiltIn).ToArray();

            var uncachedProcedural = new List<(WallpaperTile Tile, TextBlock Heading, WrapPanel Wrap)>();
            if (proceduralItems.Length > 0)
            {
                var entries = proceduralItems.Select(wallpaper =>
                {
                    ImageSource? cached = TryGetCachedPreview(wallpaper);
                    string? subtitle = wallpaper.ProceduralId is { } pid ? ProceduralWallpapers.Find(pid)?.Subtitle : null;
                    return (Wallpaper: wallpaper, Image: cached, Subtitle: subtitle);
                }).ToArray();

                var (heading, wrap, added) = AddSection("Procedural scenes", entries);
                foreach (var tile in added)
                {
                    if (!tile.HasImage)
                        uncachedProcedural.Add((tile, heading, wrap));
                }
            }

            var fileTiles = new Dictionary<Wallpaper, (WallpaperTile Tile, TextBlock Heading, WrapPanel Wrap)>();
            if (photos.Length > 0)
            {
                var (heading, wrap, added) = AddSection("Winter pictures",
                    photos.Select(w => (w, (ImageSource?)null, (string?)null)).ToArray());
                foreach (var tile in added)
                    fileTiles[tile.Wallpaper] = (tile, heading, wrap);
            }
            if (imported.Length > 0)
            {
                var (heading, wrap, added) = AddSection("Your images",
                    imported.Select(w => (w, (ImageSource?)null, (string?)null)).ToArray());
                foreach (var tile in added)
                    fileTiles[tile.Wallpaper] = (tile, heading, wrap);
            }

            var initial = tiles.FirstOrDefault(tile => tile.Wallpaper == previous) ?? tiles.FirstOrDefault();
            SelectTile(initial);
            RefreshInUse();
            RefreshButtons();

            // Decode disk photos off-thread while procedural previews render one at a time on idle.
            var fileTask = Task.Run(() => fileWallpapers.Select(wallpaper =>
            {
                ImageSource? image = null;
                try { image = library.Preview(wallpaper); }
                catch (Exception error) when (WallpaperLibrary.IsImageError(error)) { }
                return (Wallpaper: wallpaper, Image: image);
            }).ToArray());
            bool filesApplied = false;

            foreach (var (tile, heading, wrap) in uncachedProcedural)
            {
                if (!filesApplied && fileTask.IsCompleted)
                {
                    ApplyFilePreviews(await fileTask, fileTiles, previous);
                    filesApplied = true;
                }

                await YieldToUiAsync(Dispatcher);
                if (version != reloadVersion) return;

                ImageSource? image = null;
                try { image = LoadOrCacheProceduralPreview(tile.Wallpaper, library.Preview); }
                catch (Exception error) when (WallpaperLibrary.IsImageError(error)) { }

                if (image is not null)
                {
                    tile.SetImage(image);
                }
                else
                {
                    RemoveFailedTile(tile, heading, wrap, previous);
                }
            }

            if (!filesApplied)
            {
                var results = await fileTask;
                if (version != reloadVersion) return;
                ApplyFilePreviews(results, fileTiles, previous);
            }
        }
        catch (Exception error) when (WallpaperLibrary.IsImageError(error))
        {
            status.Text = "The wallpaper library couldn’t be opened.";
        }
        RefreshInUse();
        RefreshButtons();
    }

    private void ApplyFilePreviews(
        (Wallpaper Wallpaper, ImageSource? Image)[] results,
        Dictionary<Wallpaper, (WallpaperTile Tile, TextBlock Heading, WrapPanel Wrap)> fileTiles,
        Wallpaper? previous)
    {
        foreach (var (wallpaper, image) in results)
        {
            if (!fileTiles.TryGetValue(wallpaper, out var entry)) continue;
            if (image is not null)
                entry.Tile.SetImage(image);
            else
                RemoveFailedTile(entry.Tile, entry.Heading, entry.Wrap, previous);
        }
    }

    private void RemoveFailedTile(WallpaperTile tile, TextBlock heading, WrapPanel wrap, Wallpaper? previous)
    {
        wrap.Children.Remove(tile);
        tiles.Remove(tile);
        if (wrap.Children.Count == 0)
        {
            sections.Children.Remove(heading);
            sections.Children.Remove(wrap);
        }
        if (selected == tile.Wallpaper)
            SelectTile(tiles.FirstOrDefault(t => t.Wallpaper == previous) ?? tiles.FirstOrDefault());
    }

    private static ImageSource? TryGetCachedPreview(Wallpaper wallpaper)
    {
        if (wallpaper.ProceduralId is not { } id) return null;
        lock (PreviewCache)
        {
            return PreviewCache.TryGetValue((id, PreviewWidth, PreviewHeight), out var cached) ? cached : null;
        }
    }

    internal static ImageSource? LoadOrCacheProceduralPreview(Wallpaper wallpaper, Func<Wallpaper, ImageSource?> render)
    {
        if (wallpaper.ProceduralId is not { } id) return render(wallpaper);
        var key = (id, PreviewWidth, PreviewHeight);
        lock (PreviewCache)
        {
            if (PreviewCache.TryGetValue(key, out var cached))
                return cached;
        }
        ImageSource? rendered = render(wallpaper);
        if (rendered is null) return null;
        if (rendered.CanFreeze && !rendered.IsFrozen) rendered.Freeze();
        lock (PreviewCache)
        {
            if (PreviewCache.TryGetValue(key, out var existing))
                return existing;
            PreviewCache[key] = rendered;
            return rendered;
        }
    }

    internal static void ClearPreviewCache()
    {
        lock (PreviewCache)
            PreviewCache.Clear();
    }

    private static Task YieldToUiAsync(Dispatcher dispatcher)
    {
        if (SynchronizationContext.Current is DispatcherSynchronizationContext &&
            !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
        {
            var tcs = new TaskCompletionSource();
            dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => tcs.TrySetResult()));
            return tcs.Task;
        }

        if (SynchronizationContext.Current is { } context)
        {
            var tcs = new TaskCompletionSource();
            context.Post(_ => tcs.TrySetResult(), null);
            return tcs.Task;
        }

        return Task.CompletedTask;
    }

    private (TextBlock Heading, WrapPanel Wrap, List<WallpaperTile> Added) AddSection(
        string heading, (Wallpaper Wallpaper, ImageSource? Image, string? Subtitle)[] items)
    {
        var label = Interface.Text(heading, 13, true);
        label.Margin = new Thickness(0, sections.Children.Count == 0 ? 2 : 18, 0, 10);
        label.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        sections.Children.Add(label);

        var wrap = new WrapPanel { Margin = new Thickness(0, 0, -9, 0) };
        var added = new List<WallpaperTile>(items.Length);
        foreach (var (wallpaper, image, subtitle) in items)
        {
            var tile = new WallpaperTile(wallpaper, image, subtitle);
            tile.Selected += () => SelectTile(tile);
            tile.Activated += () =>
            {
                SelectTile(tile);
                ApplySelected();
            };
            tiles.Add(tile);
            added.Add(tile);
            wrap.Children.Add(tile);
        }
        sections.Children.Add(wrap);
        return (label, wrap, added);
    }

    private void SelectTile(WallpaperTile? target)
    {
        selected = target?.Wallpaper;
        foreach (var tile in tiles)
            tile.SetSelected(ReferenceEquals(tile, target));
        RefreshButtons();
    }

    private async Task Import()
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Images|*.jpg;*.jpeg;*.png;*.heic;*.heif;*.tiff;*.tif;*.webp;*.bmp"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        working = true;
        RefreshButtons();
        status.Text = "Importing images…";
        try
        {
            var paths = dialog.FileNames;
            var (added, skipped) = await Task.Run(() => library.Import(paths));
            status.Text = skipped == 0 ? $"Imported {added}." : $"Imported {added}. Skipped {skipped} unsupported images or files over the library limits.";
            await Reload();
        }
        catch (Exception error) when (WallpaperLibrary.IsImageError(error))
        {
            status.Text = "The images couldn’t be imported.";
        }
        finally
        {
            working = false;
            RefreshButtons();
        }
    }

    private void ApplySelected()
    {
        if (working || selected is null || CurrentTarget() is not { } target) return;
        try
        {
            library.Apply(selected, target.Screen, target.Screen is null ? desktop.Screens : null);
            status.Text = $"Applied {selected.Title} to {target.Screen?.Name ?? "all displays"}.";
        }
        catch (Exception error) when (WallpaperLibrary.IsImageError(error))
        {
            status.Text = "Windows couldn’t set this wallpaper. Check the selected display and image.";
        }
        RefreshInUse();
        RefreshButtons();
    }

    private void RestorePrevious()
    {
        if (working || CurrentTarget() is not { } target) return;
        try
        {
            var result = library.RestorePreviousForScreen(target.Screen);
            var messages = new List<string>();
            if (result.Restored > 0)
            {
                messages.Add(target.Screen is { } display
                    ? $"Restored the previous wallpaper on {display.Name}."
                    : result.Restored == 1 ? "Restored the previous wallpaper."
                    : $"Restored wallpapers on {result.Restored} displays.");
            }
            if (result.Disconnected > 0)
                messages.Add("Some displays are unavailable. Reconnect them and try again.");
            if (result.Missing > 0)
                messages.Add("Some original pictures are missing. Check their file locations.");
            if (result.Failed > 0)
                messages.Add("Windows couldn’t restore some pictures. Their backups are still saved.");
            status.Text = messages.Count > 0 ? string.Join(" ", messages)
                : $"No previous wallpaper is saved for {target.Screen?.Name ?? "these displays"}.";
        }
        catch (Exception error) when (WallpaperLibrary.IsImageError(error))
        {
            status.Text = "Frostsill couldn’t finish restoring the wallpaper. Check the display and backup folder.";
        }
        RefreshInUse();
        RefreshButtons();
    }

    private void RefreshInUse()
    {
        if (tiles.Count == 0) return;
        if (displays.SelectedItem is not DisplayChoice choice)
        {
            foreach (var tile in tiles) tile.SetInUse(false);
            return;
        }
        // Generated scenes have one file per display size, so "All displays" must be compared display by display.
        DesktopScreen?[] targets = choice.Screen is null && desktop.Screens.Count > 0
            ? desktop.Screens.Select(screen => (DesktopScreen?)screen).ToArray()
            : [choice.Screen];
        var current = targets.Select(screen => (screen, DesktopWallpaper.GetCurrentWallpapers(screen))).ToArray();
        foreach (var tile in tiles)
            tile.SetInUse(library.IsInUse(tile.Wallpaper, current));
    }

    private void RefreshButtons()
    {
        var hasTarget = displays.SelectedItem is DisplayChoice;
        apply.IsEnabled = !working && hasTarget && selected is not null;
        import.IsEnabled = !working;
        restore.IsEnabled = !working && hasTarget && library.CanRestorePrevious;
    }

    internal sealed class WallpaperTile : StackPanel
    {
        private readonly Border outline;
        private readonly Rectangle artwork;
        private readonly Grid badge;
        private readonly Border inUseBadge;
        private readonly TextBlock caption;
        private bool isSelected;
        private bool isHovered;

        public Wallpaper Wallpaper { get; }
        public bool HasImage => artwork.Fill is ImageBrush;
        public bool IsInUse { get; private set; }
        public event Action? Selected;
        public event Action? Activated;

        public WallpaperTile(Wallpaper wallpaper, ImageSource? image, string? subtitle)
        {
            Wallpaper = wallpaper;
            Width = 204;
            Margin = new Thickness(0, 0, 9, 14);
            Cursor = Cursors.Hand;
            Focusable = true;
            AutomationProperties.SetName(this, wallpaper.Title);

            var artGrid = new Grid { Width = 200, Height = 125 };
            // Rectangle + ImageBrush produces true rounded-corner clipping in WPF.
            artwork = new Rectangle { RadiusX = 8, RadiusY = 8 };
            if (image is not null)
                artwork.Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
            else
                artwork.SetResourceReference(Shape.FillProperty, AppTheme.SurfaceSubtleKey);
            artGrid.Children.Add(artwork);

            outline = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Child = artGrid,
                Padding = new Thickness(1)
            };
            outline.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);

            var inUseLabel = new TextBlock
            {
                Text = "In use",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            };
            inUseLabel.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextPrimaryKey);
            inUseBadge = new Border
            {
                CornerRadius = new CornerRadius(99),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 2, 7, 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8, 8, 0, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Child = inUseLabel
            };
            inUseBadge.SetResourceReference(Border.BackgroundProperty, AppTheme.CardKey);
            inUseBadge.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderStrongKey);
            artGrid.Children.Add(inUseBadge);

            var checkEllipse = new Ellipse { Width = 22, Height = 22 };
            checkEllipse.SetResourceReference(Shape.FillProperty, AppTheme.AccentKey);
            var checkIcon = Interface.Icon(Interface.CheckPath, AppTheme.AccentForegroundKey, 12, 2.2);
            badge = new Grid
            {
                Width = 22,
                Height = 22,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 8, 0),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            badge.Children.Add(checkEllipse);
            badge.Children.Add(checkIcon);
            artGrid.Children.Add(badge);

            Children.Add(outline);

            caption = new TextBlock
            {
                Text = wallpaper.Title,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 6, 2, 0)
            };
            Children.Add(caption);

            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var sub = new TextBlock
                {
                    Text = subtitle,
                    FontSize = 11,
                    LineHeight = 14.5,
                    MinHeight = 29,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 2, 2, 0)
                };
                sub.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
                Children.Add(sub);
            }

            MouseEnter += (_, _) => { isHovered = true; UpdateChrome(); };
            MouseLeave += (_, _) => { isHovered = false; UpdateChrome(); };
            MouseLeftButtonDown += (_, e) =>
            {
                Focus();
                if (e.ClickCount >= 2) Activated?.Invoke();
                else Selected?.Invoke();
                e.Handled = true;
            };
            KeyDown += (_, e) =>
            {
                if (e.Key is Key.Space or Key.Enter)
                {
                    if (e.Key == Key.Enter) Activated?.Invoke();
                    else Selected?.Invoke();
                    e.Handled = true;
                }
            };
            UpdateChrome();
        }

        public void SetImage(ImageSource image)
        {
            artwork.Fill = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }

        public void SetInUse(bool inUse)
        {
            IsInUse = inUse;
            inUseBadge.Visibility = inUse ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(this, inUse ? $"{Wallpaper.Title}, in use" : Wallpaper.Title);
        }

        public void SetSelected(bool selected)
        {
            isSelected = selected;
            UpdateChrome();
        }

        private void UpdateChrome()
        {
            outline.BorderThickness = new Thickness(isSelected ? 2 : 1);
            outline.Padding = new Thickness(isSelected ? 0 : 1);
            outline.SetResourceReference(Border.BorderBrushProperty,
                isSelected ? AppTheme.AccentKey : isHovered ? AppTheme.BorderStrongKey : AppTheme.BorderKey);
            badge.Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
            caption.FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }
}
