using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Shell;

namespace Frostsill.Windows.Decorations;

// Monitor IDs come from the active host. A disconnected display must never redirect edits to another.
internal sealed class SceneDisplayPicker : ComboBox
{
    private sealed record Option(string Id, string Name);
    private readonly DesktopHost host;
    internal DesktopScreen? SelectedScreen
    {
        get
        {
            if (SelectedValue is string id)
                foreach (var screen in host.Screens)
                    if (screen.Id == id) return screen;
            return null;
        }
    }

    internal SceneDisplayPicker(DesktopHost host)
    {
        this.host = host;
        Width = 190;
        SetResourceReference(StyleProperty, typeof(ComboBox));
        VerticalAlignment = VerticalAlignment.Center;
        DisplayMemberPath = nameof(Option.Name);
        SelectedValuePath = nameof(Option.Id);
        AutomationProperties.SetName(this, "Display for decorations");
        Refresh();
        if (Items.Count > 0) SelectedIndex = 0;
        DropDownOpened += (_, _) => Refresh();
    }

    internal void Refresh(string? id = null)
    {
        id ??= SelectedValue as string;
        var options = host.Screens.Select(s => new Option(s.Id, s.Name)).ToList();
        if (ItemsSource is not List<Option> current || !options.SequenceEqual(current))
            ItemsSource = options;
        SelectedValue = id;
    }
}

/// <summary>Desktop personalization page exposed inside the main Frostsill window.</summary>
public sealed class ScenePanel : UserControl
{
    private readonly DecorationService decorations;
    private readonly DesktopHost desktop;
    private readonly SceneDisplayPicker displays;
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 18, FontSize = 12.5 };
    private readonly List<PresetCard> presetCards = [];
    private readonly Button undo;
    private readonly Button redo;
    private readonly Button clear;
    private readonly Button customize;

    public ScenePanel(DecorationService decorations, DesktopHost desktop)
    {
        this.decorations = decorations;
        this.desktop = desktop;
        decorations.Attach(desktop);
        Margin = new Thickness(24, 20, 24, 16);
        message.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);

        var root = new DockPanel();

        var headerBlock = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        displays = new SceneDisplayPicker(desktop);
        DockPanel.SetDock(displays, Dock.Right);
        header.Children.Add(displays);

        var title = Text("Decorations", 26, true);
        title.Margin = new Thickness(0);
        header.Children.Add(title);
        headerBlock.Children.Add(header);

        var subtitle = Text("Pick a scene for this display, then customize the props and lights.", 13.5, muted: true);
        subtitle.Margin = new Thickness(0, 0, 0, 12);
        headerBlock.Children.Add(subtitle);
        DockPanel.SetDock(headerBlock, Dock.Top);
        root.Children.Add(headerBlock);

        var footerBlock = new StackPanel();
        footerBlock.Children.Add(new Separator { Margin = new Thickness(0, 6, 0, 12) });
        var buttons = new WrapPanel { Margin = new Thickness(0, 0, 0, 7) };
        customize = Button("Customize Scene…", (_, _) =>
        {
            if (RequireScreen() is { } screen) decorations.OpenEditor(desktop, screen.Id);
        }, primary: true);
        clear = Button("Clear Scene", (_, _) => ClearScene());
        undo = Button("Undo", (_, _) => MoveHistory(false));
        redo = Button("Redo", (_, _) => MoveHistory(true));
        undo.ToolTip = "Undo the last applied change on this display (Ctrl+Z)";
        redo.ToolTip = "Redo the last change on this display (Ctrl+Y)";
        buttons.Children.Add(customize);
        buttons.Children.Add(clear);
        buttons.Children.Add(undo);
        buttons.Children.Add(redo);
        footerBlock.Children.Add(buttons);
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        footerBlock.Children.Add(message);
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
            {
                MoveHistory(e.Key == Key.Y);
                e.Handled = true;
            }
        };
        DockPanel.SetDock(footerBlock, Dock.Bottom);
        root.Children.Add(footerBlock);

        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -12, 0), VerticalAlignment = VerticalAlignment.Top };
        foreach (var (id, name, description) in DecorationPresets.All)
        {
            var card = new PresetCard(id, name, description, decorations.Catalog);
            card.Selected += () => ApplyPreset(id, name);
            presetCards.Add(card);
            grid.Children.Add(card);
        }

        root.Children.Add(new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
        displays.SelectionChanged += (_, _) => RefreshSelection();
        Loaded += (_, _) =>
        {
            displays.Refresh();
            decorations.Changed += OnDecorationsChanged;
            RefreshSelection();
        };
        Unloaded += (_, _) => decorations.Changed -= OnDecorationsChanged;
        RefreshSelection();
    }

    private void OnDecorationsChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.CheckAccess()) RefreshSelection();
        else _ = Dispatcher.BeginInvoke(RefreshSelection);
    }

    private DesktopScreen? RequireScreen()
    {
        if (displays.SelectedScreen is { } screen) return screen;
        displays.Refresh();
        RefreshSelection();
        return null;
    }

    private void ClearScene()
    {
        if (RequireScreen() is not { } screen) return;
        var current = decorations.Scene(screen.Id);
        if (current.Props.Count + current.Lights.Count == 0) return;
        var prompt = $"Clear all decorations on {screen.Name}? You can undo this right away if you change your mind.";
        var owner = Window.GetWindow(this);
        var result = owner is { IsVisible: true }
            ? MessageBox.Show(owner, prompt, "Clear Scene", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            : MessageBox.Show(prompt, "Clear Scene", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (result != MessageBoxResult.Yes) return;
        ApplyPreset(DecorationPreset.None, "Just snow");
    }

    private void ApplyPreset(DecorationPreset id, string name)
    {
        if (RequireScreen() is not { } screen) return;
        try
        {
            if (id == DecorationPreset.None) decorations.Clear(screen.Id);
            else decorations.SelectPreset(screen.Id, id, screen);
            message.Text = id == DecorationPreset.None ? "Scene cleared." : $"{name} applied.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            message.Text = "Couldn’t save the scene. Your previous scene is intact.";
        }
    }

    internal void MoveHistory(bool forward)
    {
        if (RequireScreen() is not { } screen) return;
        try
        {
            if (forward ? decorations.Redo(screen.Id) : decorations.Undo(screen.Id))
                message.Text = forward ? "Change reapplied." : "Previous scene restored.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            message.Text = "Couldn’t save the change. Your scene and history are intact.";
        }
    }

    private void RefreshSelection()
    {
        var selected = displays.SelectedScreen;
        customize.IsEnabled = selected.HasValue;
        clear.IsEnabled = false;
        undo.IsEnabled = selected.HasValue && decorations.CanUndo(selected.Value.Id);
        redo.IsEnabled = selected.HasValue && decorations.CanRedo(selected.Value.Id);
        DecorationPreset? active = null;
        if (selected is { } screen)
        {
            var scene = decorations.Scene(screen.Id);
            var props = scene.Props.Count;
            var lights = scene.Lights.Count;
            clear.IsEnabled = props + lights > 0;
            if (!clear.IsEnabled)
            {
                active = DecorationPreset.None;
                message.Text = "No decorations on this display.";
            }
            else
            {
                message.Text = $"{props} prop{(props == 1 ? "" : "s")} · {lights} light string{(lights == 1 ? "" : "s")}";
                foreach (var (id, _, _) in DecorationPresets.All)
                {
                    if (id == DecorationPreset.None || lights != 1 || scene.Lights[0].Id != DecorationCatalog.PresetLightId(id))
                        continue;
                    if (scene.Props.Select(p => p.AssetId).SequenceEqual(decorations.Catalog.ForPreset(id).Select(p => p.Id)))
                        active = id;
                }
            }
        }
        else message.Text = "Select a connected display to edit its scene.";
        foreach (var card in presetCards)
        {
            card.IsEnabled = selected.HasValue;
            card.SetActive(card.Preset == active);
        }
    }

    private static TextBlock Text(string text, double size = 14, bool bold = false, bool muted = false)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 8, 6)
        };
        if (muted)
            block.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        return block;
    }

    private static Button Button(string title, RoutedEventHandler action, bool primary = false)
    {
        var button = new Button { Content = title, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 9, 0) };
        if (primary)
            button.SetResourceReference(FrameworkElement.StyleProperty, AppTheme.PrimaryButtonStyleKey);
        button.Click += action;
        return button;
    }


    private sealed class PresetCard : Border
    {
        private readonly Grid checkBadge;
        private readonly Ellipse emptyRing;
        private bool isActive;
        private bool isHovered;

        public DecorationPreset Preset { get; }
        public event Action? Selected;

        public PresetCard(DecorationPreset preset, string name, string description, DecorationCatalog catalog)
        {
            Preset = preset;
            CornerRadius = new CornerRadius(10);
            BorderThickness = new Thickness(1);
            Margin = new Thickness(0, 0, 12, 10);
            Cursor = Cursors.Hand;
            Focusable = true;
            this.SetResourceReference(BackgroundProperty, AppTheme.CardKey);
            this.SetResourceReference(BorderBrushProperty, AppTheme.BorderKey);
            AutomationProperties.SetName(this, $"{name}. {description}");

            var stack = new StackPanel();
            var artHost = new Grid { Height = 82 };
            artHost.Children.Add(new PresetCardArt(preset, catalog));
            stack.Children.Add(artHost);

            var footer = new DockPanel { Margin = new Thickness(11, 7, 9, 8) };
            var indicator = new Grid { Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            emptyRing = new Ellipse { Width = 18, Height = 18, StrokeThickness = 1.5 };
            emptyRing.SetResourceReference(Shape.StrokeProperty, AppTheme.BorderStrongKey);
            indicator.Children.Add(emptyRing);

            checkBadge = new Grid { Width = 20, Height = 20, Visibility = Visibility.Collapsed };
            var fill = new Ellipse { Width = 20, Height = 20 };
            fill.SetResourceReference(Shape.FillProperty, AppTheme.AccentKey);
            checkBadge.Children.Add(fill);
            checkBadge.Children.Add(Interface.Icon(Interface.CheckPath, AppTheme.AccentForegroundKey, 11, 2.2));
            indicator.Children.Add(checkBadge);

            DockPanel.SetDock(indicator, Dock.Right);
            footer.Children.Add(indicator);

            var copy = new StackPanel();
            copy.Children.Add(new TextBlock { Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) });
            var desc = new TextBlock { Text = description, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
            desc.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
            copy.Children.Add(desc);
            footer.Children.Add(copy);
            stack.Children.Add(footer);
            Child = stack;

            MouseEnter += (_, _) => { isHovered = true; UpdateChrome(); };
            MouseLeave += (_, _) => { isHovered = false; UpdateChrome(); };
            GotKeyboardFocus += (_, _) => UpdateChrome();
            LostKeyboardFocus += (_, _) => UpdateChrome();
            MouseLeftButtonDown += (_, e) =>
            {
                Focus();
                if (e.ClickCount == 1) CaptureMouse();
                e.Handled = true;
            };
            MouseLeftButtonUp += (_, e) =>
            {
                if (!IsMouseCaptured) return;
                ReleaseMouseCapture();
                if (IsMouseOver) Selected?.Invoke();
                e.Handled = true;
            };
            KeyDown += (_, e) =>
            {
                if (!e.IsRepeat && e.Key is Key.Enter or Key.Space)
                {
                    Selected?.Invoke();
                    e.Handled = true;
                }
            };
            UpdateChrome();
        }

        public void SetActive(bool active)
        {
            isActive = active;
            UpdateChrome();
        }

        private void UpdateChrome()
        {
            BorderThickness = new Thickness(isActive ? 2 : 1);
            Padding = new Thickness(isActive ? 0 : 1);
            this.SetResourceReference(BorderBrushProperty,
                isActive || IsKeyboardFocused ? AppTheme.AccentKey : isHovered ? AppTheme.BorderStrongKey : AppTheme.BorderKey);
            checkBadge.Visibility = isActive ? Visibility.Visible : Visibility.Collapsed;
            emptyRing.Visibility = isActive ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private sealed class PresetCardArt : FrameworkElement
    {
        private readonly DecorationPreset preset;
        private readonly DecorationCatalog catalog;

        public PresetCardArt(DecorationPreset preset, DecorationCatalog catalog)
        {
            this.preset = preset;
            this.catalog = catalog;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 20 || height < 20) return;

            var clip = SceneVisuals.TopRoundedRect(width, height, 8);
            dc.PushClip(clip);

            var sky = preset switch
            {
                DecorationPreset.ChristmasTree => SceneVisuals.FirSkyBrush,
                DecorationPreset.NewYork => SceneVisuals.NewYorkSkyBrush,
                DecorationPreset.AlpineVillage => SceneVisuals.AlpineSkyBrush,
                DecorationPreset.WinterMarket => SceneVisuals.MarketSkyBrush,
                _ => SceneVisuals.NightSkyBrush
            };
            dc.DrawRectangle(sky, null, new Rect(0, 0, width, height));

            // Subtle twinkling stars
            for (int i = 0; i < 18; i++)
            {
                var x = 10 + (i * 57 + (int)preset * 19) % Math.Max(1, (int)(width - 20));
                var y = 8 + (i * 31 + i * i * 7) % Math.Max(1, (int)(height - 34));
                var r = i % 5 == 0 ? 1.15 : 0.7;
                dc.DrawEllipse(SceneVisuals.StarBrush, null, new Point(x, y), r, r);
            }

            if (preset is DecorationPreset.NewYork or DecorationPreset.AlpineVillage or DecorationPreset.None)
            {
                var moon = new Point(width - 32, 24);
                dc.DrawEllipse(SceneVisuals.MoonGlowBrush, null, moon, 16, 16);
                dc.PushTransform(new TranslateTransform(moon.X, moon.Y));
                dc.DrawGeometry(SceneVisuals.MoonBodyBrush, null, SceneVisuals.MoonCrescent);
                dc.Pop();
            }

            // Miniature draped glowing string lights for themed presets
            if (preset != DecorationPreset.None)
            {
                var palette = preset switch
                {
                    DecorationPreset.NewYork => LightPalette.WarmWhite,
                    DecorationPreset.AlpineVillage => LightPalette.Frost,
                    DecorationPreset.WinterMarket => LightPalette.Peppermint,
                    _ => LightPalette.Classic
                };
                SceneVisuals.DrawMiniLightSwags(dc, width, palette, swags: 2, sag: 18);
            }

            // Shaded rolling snowbank
            SceneVisuals.DrawSnowbank(dc, width, height, 15);

            var pieces = catalog.ForPreset(preset);
            if (pieces.Count == 0)
            {
                // Just snow: soft radial flakes and centered snowflake emblem
                for (int i = 0; i < 12; i++)
                {
                    var fx = 18 + (i * 63 + 11) % Math.Max(1, (int)(width - 36));
                    var fy = 12 + (i * 29 + 7) % Math.Max(1, (int)(height - 28));
                    var fr = i % 3 == 0 ? 3.8 : 2.3;
                    dc.DrawEllipse(SceneVisuals.SoftFlakeBrush, null, new Point(fx, fy), fr, fr);
                }
                dc.PushTransform(new TranslateTransform(width / 2 - 15, height / 2 - 20));
                dc.PushTransform(new ScaleTransform(1.25, 1.25));
                dc.DrawGeometry(null, SceneVisuals.SnowflakeEmblemPen, SceneVisuals.SnowflakeGeometry);
                dc.Pop();
                dc.Pop();
            }
            else
            {
                const double gap = 10;
                var totalW = pieces.Sum(piece => (double)piece.Width) + Math.Max(0, pieces.Count - 1) * gap;
                var maxH = pieces.Max(piece => (double)piece.Height);
                var scale = Math.Clamp(Math.Min((width - 42) / Math.Max(1, totalW), (height - 28) / Math.Max(1, maxH)), 0.7, 1.5);
                var scaledTotalW = pieces.Sum(piece => Math.Round(piece.Width * scale)) + Math.Max(0, pieces.Count - 1) * gap;
                var cursorX = Math.Round((width - scaledTotalW) / 2);
                var baseLine = height - 12;
                foreach (var piece in pieces)
                {
                    var drawW = Math.Round(piece.Width * scale);
                    var drawH = Math.Round(piece.Height * scale);
                    var top = baseLine - drawH;
                    var cx = cursorX + drawW / 2;
                    if (SceneVisuals.GlowColorFor(piece.Id) is { } glow)
                        dc.DrawEllipse(glow, null, new Point(cx, top + drawH * 0.42), drawW * 0.95, drawH * 0.72);
                    dc.DrawEllipse(SceneVisuals.ContactShadowBrush, null, new Point(cx, baseLine + 1), drawW * 0.56, 3.8);
                    dc.DrawImage(catalog.Image(piece.Id), new Rect(cursorX, top, drawW, drawH));
                    cursorX += drawW + gap;
                }
            }

            dc.Pop();
        }
    }
}

internal sealed class SceneEditorWindow : Window
{
    internal void SelectScreen(string id) => ((SceneEditor)Content).SelectScreen(id);

    public SceneEditorWindow(DecorationService service, DesktopHost host, DecorationCatalog catalog)
    {
        Title = "Frostsill Scene Editor";
        var work = SystemParameters.WorkArea;
        Width = Math.Min(1180, work.Width);
        Height = Math.Min(780, work.Height);
        MinWidth = Math.Min(880, Width);
        MinHeight = Math.Min(620, Height);
        FontSize = 14;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Frostsill.ico"));
        WindowStartupLocation = AppTheme.StartupLocationFor(Owner);
        AppTheme.AttachWindow(this);
        var editor = new SceneEditor(service, host, catalog);
        Content = editor;
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
            {
                editor.MoveDraft(e.Key == Key.Y);
                e.Handled = true;
            }
        };
        Closing += (_, e) =>
        {
            if (!editor.HasUnsavedChanges || Application.Current?.Dispatcher.HasShutdownStarted == true) return;
            e.Cancel = MessageBox.Show(this,
                "Discard unapplied edits on all displays? Applied scenes will stay on your desktop.",
                "Close the scene editor", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
                != MessageBoxResult.Yes;
        };
    }
}

internal sealed class SceneEditor : UserControl
{
    private readonly DecorationService service;
    private readonly DecorationCatalog catalog;
    private readonly SceneDisplayPicker displays;
    private readonly Button undo;
    private readonly Button redo;
    private readonly Button save;
    private readonly Dictionary<string, Draft> drafts = new(StringComparer.Ordinal);
    private Draft draft = new(DecorationScene.Empty);
    private IInputElement? lastCapture;
    private bool saving;

    private sealed class Draft(DecorationScene saved)
    {
        internal DecorationScene Saved = saved;
        internal DecorationScene Current = saved;
        internal readonly SceneHistory History = new();
        internal bool Dirty => !SceneHistory.Same(Current, Saved);
    }
    private readonly TextBlock resolutionBadge = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
    private readonly Canvas canvas = new() { ClipToBounds = true, AllowDrop = true, Background = SceneVisuals.CanvasBezelBrush };
    private readonly Border boardFrame = new() { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), ClipToBounds = true };
    private readonly Border dropHighlightBorder;
    private readonly Grid inspector = new();
    private readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 14, 0) };
    private Image? dragGhost;
    private Rectangle? snapRailLine;
    // Edits use copy-on-write lists. Group a continuous pointer or slider drag into one undo step.
    private DecorationScene scene
    {
        get => draft.Current;
        set
        {
            if (Screen is null || SceneHistory.Same(draft.Current, value)) return;
            var capture = Mouse.Captured;
            if (capture is null || !ReferenceEquals(lastCapture, capture))
                draft.History.Record(draft.Current);
            lastCapture = capture;
            draft.Current = value;
            UpdateHistoryButtons();
            status.Text = draft.Dirty ? "Preview only. Apply Scene to save your changes." : "Preview matches the saved scene.";
        }
    }
    private Guid? selectedProp;
    private Guid? selectedLight;
    private int selectedAnchor;
    private bool draggingSelection;
    private bool isDragOver;
    private Point? libraryPointerStart;
    private string? suppressClickForAsset;
    private double propGrabOffsetX;
    private double canvasScale = 1;

    private DesktopScreen? Screen => displays.SelectedScreen;

    internal void SelectScreen(string id) => displays.Refresh(id);

    public SceneEditor(DecorationService service, DesktopHost host, DecorationCatalog catalog)
    {
        this.service = service;
        this.catalog = catalog;
        displays = new SceneDisplayPicker(host);
        AutomationProperties.SetName(displays, "Display for scene editor");
        RenderOptions.SetBitmapScalingMode(canvas, BitmapScalingMode.NearestNeighbor);

        var root = new DockPanel();

        // Band 1: Header with title, subtitle, properly spaced icon toggle, and display picker
        var headerWrap = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(20, 14, 20, 12) };
        var rightControls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var iconAnchors = new CheckBox
        {
            Content = "Snap lights to desktop icons",
            IsChecked = service.IncludeDesktopIcons,
            ToolTip = "Reads icon names and visible bounds through Windows Accessibility, only after you enable this option.",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 20, 0)
        };
        iconAnchors.Checked += (_, _) => ToggleIconAnchors(iconAnchors, true);
        iconAnchors.Unchecked += (_, _) => ToggleIconAnchors(iconAnchors, false);
        rightControls.Children.Add(iconAnchors);
        rightControls.Children.Add(displays);
        DockPanel.SetDock(rightControls, Dock.Right);
        header.Children.Add(rightControls);

        var titleStack = new StackPanel { Margin = new Thickness(0, 0, 24, 0) };
        var heading = new TextBlock { Text = "Desktop Layout", FontSize = 21, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) };
        titleStack.Children.Add(heading);
        var subtitle = new TextBlock { Text = "Drag props onto the preview and snap lights to window edges.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
        subtitle.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        titleStack.Children.Add(subtitle);
        header.Children.Add(titleStack);
        headerWrap.Children.Add(header);
        headerWrap.Children.Add(new Separator { Margin = new Thickness(0) });
        DockPanel.SetDock(headerWrap, Dock.Top);
        root.Children.Add(headerWrap);

        // Draft controls apply only to the selected display.
        var footerWrap = new StackPanel();
        footerWrap.Children.Add(new Separator { Margin = new Thickness(0) });
        var footer = new DockPanel { Margin = new Thickness(20, 12, 20, 14) };
        var footerButtons = new StackPanel { Orientation = Orientation.Horizontal };
        undo = ActionButton("Undo", () => MoveDraft(false));
        redo = ActionButton("Redo", () => MoveDraft(true));
        undo.ToolTip = "Undo this display’s preview edit (Ctrl+Z)";
        redo.ToolTip = "Redo this display’s preview edit (Ctrl+Y)";
        footerButtons.Children.Add(undo);
        footerButtons.Children.Add(redo);
        var cancel = new Button { Content = "Close", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 10, 0) };
        cancel.Click += (_, _) => Window.GetWindow(this)?.Close();
        footerButtons.Children.Add(cancel);
        save = new Button { Content = "Apply Scene", Padding = new Thickness(16, 7, 16, 7) };
        save.SetResourceReference(FrameworkElement.StyleProperty, AppTheme.PrimaryButtonStyleKey);
        save.Click += (_, _) => SaveScene();
        footerButtons.Children.Add(save);
        DockPanel.SetDock(footerButtons, Dock.Right);
        footer.Children.Add(footerButtons);
        status.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        status.Text = "Drag a card onto the desktop preview. Drag a prop off the screen to remove it.";
        footer.Children.Add(status);
        footerWrap.Children.Add(footer);
        DockPanel.SetDock(footerWrap, Dock.Bottom);
        root.Children.Add(footerWrap);

        // Band 2: Left recessed Decoration Library + fluid Preview + bottom Horizontal Inspector
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(246) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var libraryPane = new Border { Child = BuildLibrary() };
        libraryPane.SetResourceReference(Border.BackgroundProperty, AppTheme.SidebarBackgroundKey);
        body.Children.Add(libraryPane);

        var verticalDivider = new Border { Width = 1 };
        verticalDivider.SetResourceReference(Border.BackgroundProperty, AppTheme.BorderKey);
        Grid.SetColumn(verticalDivider, 1);
        body.Children.Add(verticalDivider);

        var workspace = new DockPanel();
        var inspectorWrap = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(18, 12, 18, 12), MinHeight = 82, Child = inspector };
        inspectorWrap.SetResourceReference(Border.BackgroundProperty, AppTheme.SurfaceSubtleKey);
        inspectorWrap.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);
        DockPanel.SetDock(inspectorWrap, Dock.Bottom);
        workspace.Children.Add(inspectorWrap);

        // Framed monitor preview chrome
        var previewChrome = new DockPanel();
        var chromeBar = new Border { CornerRadius = new CornerRadius(9, 9, 0, 0), Padding = new Thickness(12, 7, 12, 7), BorderThickness = new Thickness(0, 0, 0, 1) };
        chromeBar.SetResourceReference(Border.BackgroundProperty, AppTheme.CardKey);
        chromeBar.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);
        var chromeRow = new DockPanel();
        resolutionBadge.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        DockPanel.SetDock(resolutionBadge, Dock.Right);
        chromeRow.Children.Add(resolutionBadge);
        var chromeTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 0, 7, 0) };
        dot.SetResourceReference(Shape.FillProperty, AppTheme.AccentKey);
        chromeTitle.Children.Add(dot);
        var previewLabel = new TextBlock { Text = "Desktop Preview", FontSize = 12, FontWeight = FontWeights.Medium };
        chromeTitle.Children.Add(previewLabel);
        chromeRow.Children.Add(chromeTitle);
        chromeBar.Child = chromeRow;
        DockPanel.SetDock(chromeBar, Dock.Top);
        previewChrome.Children.Add(chromeBar);

        dropHighlightBorder = new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, IsHitTestVisible = false };
        var canvasHost = new Grid();
        canvasHost.Children.Add(canvas);
        canvasHost.Children.Add(dropHighlightBorder);
        previewChrome.Children.Add(canvasHost);

        boardFrame.Child = previewChrome;
        boardFrame.Margin = new Thickness(16);
        boardFrame.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderStrongKey);
        workspace.Children.Add(boardFrame);

        Grid.SetColumn(workspace, 2);
        body.Children.Add(workspace);
        root.Children.Add(body);

        canvas.DragEnter += UpdateDragGhost;
        canvas.DragOver += UpdateDragGhost;
        canvas.DragLeave += (_, _) => { isDragOver = false; RemoveDragGhost(); };
        canvas.Drop += DropOnCanvas;
        canvas.SizeChanged += (_, _) => { FitCanvas(); DrawScene(); };
        canvas.PreviewMouseMove += MoveSelected;
        canvas.MouseLeftButtonUp += ReleaseSelection;
        canvas.LostMouseCapture += (_, _) => draggingSelection = false;
        canvas.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource == canvas || ReferenceEquals(e.OriginalSource, canvas.Children.OfType<Border>().FirstOrDefault()))
            {
                selectedProp = null;
                selectedLight = null;
                DrawScene();
                UpdateInspector();
            }
        };

        Content = root;
        displays.SelectionChanged += (_, _) => LoadScene();
        AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler((_, _) => lastCapture = null), true);

        Loaded += (_, _) => service.Changed += OnSceneApplied;
        Unloaded += (_, _) => service.Changed -= OnSceneApplied;
        LoadScene();
    }

    private ScrollViewer BuildLibrary()
    {
        var stack = new StackPanel { Margin = new Thickness(12, 14, 12, 14) };
        var label = new TextBlock { Text = "Decoration Library", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 0, 0, 10) };
        label.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        stack.Children.Add(label);

        var grid = new UniformGrid { Columns = 2 };

        // Card 0: visual String Lights card
        var lightsCard = MakeLibraryCard("String Lights", "Frostsill.StringLights", new StringLightsCardArt(), () => AddLights(), isLights: true);
        grid.Children.Add(lightsCard);

        foreach (var piece in catalog.Pieces)
        {
            var friendly = string.IsNullOrWhiteSpace(piece.Name) ? piece.Id : piece.Name;
            var art = new PropSwatchArt(piece, catalog.Image(piece.Id));
            var card = MakeLibraryCard(friendly, piece.Id, art, () =>
            {
                if (Screen is { } screen)
                    AddProp(piece.Id, new Point(DipWidth(screen) / 2, DipHeight(screen)), DecorationSupport.DesktopEdge);
            }, isLights: false);
            grid.Children.Add(card);
        }

        stack.Children.Add(grid);
        return new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private Border MakeLibraryCard(string title, string dragId, FrameworkElement swatch, Action onClick, bool isLights)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(3, 0, 3, 7),
            Cursor = Cursors.Hand,
            ToolTip = isLights ? "Click to drape string lights across the desktop" : "Click to add or drag onto the desktop preview",
            Tag = dragId
        };
        card.SetResourceReference(Border.BackgroundProperty, AppTheme.CardKey);
        card.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderKey);

        var layout = new StackPanel();
        swatch.Height = 68;
        layout.Children.Add(swatch);
        var caption = new TextBlock
        {
            Text = title,
            FontSize = 11,
            FontWeight = FontWeights.Medium,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(4, 6, 4, 7),
            MinHeight = 30,
            VerticalAlignment = VerticalAlignment.Center
        };
        layout.Children.Add(caption);
        card.Child = layout;

        card.Focusable = true;
        AutomationProperties.SetName(card, $"Add {title}");
        void Highlight() => card.SetResourceReference(Border.BorderBrushProperty,
            card.IsKeyboardFocused ? AppTheme.FocusRingKey : card.IsMouseOver ? AppTheme.AccentKey : AppTheme.BorderKey);
        card.MouseEnter += (_, _) => Highlight();
        card.MouseLeave += (_, _) => Highlight();
        card.GotKeyboardFocus += (_, _) => Highlight();
        card.LostKeyboardFocus += (_, _) => Highlight();
        card.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            if (!e.IsRepeat) onClick();
            e.Handled = true;
        };
        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            card.Focus();
            suppressClickForAsset = null;
            libraryPointerStart = e.GetPosition(null);
        };
        card.PreviewMouseLeftButtonUp += (_, _) =>
        {
            var wasStart = libraryPointerStart is not null;
            libraryPointerStart = null;
            if (!wasStart) return;
            if (suppressClickForAsset == dragId)
            {
                suppressClickForAsset = null;
                return;
            }
            onClick();
        };
        if (!isLights)
            card.PreviewMouseMove += BeginLibraryDrag;
        return card;
    }

    private void BeginLibraryDrag(object sender, MouseEventArgs e)
    {
        if (sender is not Border { Tag: string id } card || e.LeftButton != MouseButtonState.Pressed ||
            libraryPointerStart is not { } start) return;
        if (scene.Props.Count >= DecorationScene.MaxProps)
        {
            status.Text = "A scene can hold up to 16 decorations.";
            libraryPointerStart = null;
            return;
        }
        var current = e.GetPosition(null);
        if (Math.Abs(current.X - start.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        libraryPointerStart = null;
        var data = new DataObject("Frostsill.DecorationAsset", id);
        DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
    }

    private void DropOnCanvas(object sender, DragEventArgs e)
    {
        isDragOver = false;
        RemoveDragGhost();
        if (e.Data.GetData("Frostsill.DecorationAsset") is not string id || Screen is not { } screen || catalog.Find(id) is not { })
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        if (!CanvasPointToDesktop(e.GetPosition(canvas), screen, out var point))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        AddProp(id, point);
        suppressClickForAsset = id;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void UpdateDragGhost(object sender, DragEventArgs e)
    {
        if (e.Data.GetData("Frostsill.DecorationAsset") is not string id || catalog.Find(id) is not { } piece ||
            scene.Props.Count >= DecorationScene.MaxProps)
        {
            isDragOver = false;
            RemoveDragGhost();
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            if (scene.Props.Count >= DecorationScene.MaxProps) status.Text = "A scene can hold up to 16 decorations.";
            return;
        }
        if (Screen is not { } screen || !CanvasPointToDesktop(e.GetPosition(canvas), screen, out var point))
        {
            isDragOver = false;
            RemoveDragGhost();
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }
        isDragOver = true;
        dropHighlightBorder.SetResourceReference(Border.BorderBrushProperty, AppTheme.AccentKey);
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;

        if (dragGhost is null)
        {
            dragGhost = new Image { Source = catalog.Image(id), Opacity = 0.72, IsHitTestVisible = false };
            RenderOptions.SetBitmapScalingMode(dragGhost, BitmapScalingMode.NearestNeighbor);
            canvas.Children.Add(dragGhost);
        }
        if (snapRailLine is null)
        {
            snapRailLine = new Rectangle { Height = 2.5, RadiusX = 1.25, RadiusY = 1.25, Fill = SceneVisuals.SnapRailBrush, IsHitTestVisible = false };
            Panel.SetZIndex(snapRailLine, 35);
            canvas.Children.Add(snapRailLine);
        }
        var bodies = HostBodies();
        var support = DecorationPlacement.SupportAt(point, screen, bodies);
        var placement = new PlacedDecoration(Guid.Empty, id, point.X / Math.Max(1, DipWidth(screen)), Support: support);
        var frame = DecorationPlacement.Frame(placement, piece, screen, bodies);
        var origin = CanvasOrigin(screen);
        dragGhost.Width = frame.Width * canvasScale;
        dragGhost.Height = frame.Height * canvasScale;
        Canvas.SetLeft(dragGhost, origin.X + frame.Left * canvasScale);
        Canvas.SetTop(dragGhost, origin.Y + frame.Top * canvasScale);

        snapRailLine.Width = Math.Max(28, frame.Width * canvasScale + 12);
        Canvas.SetLeft(snapRailLine, origin.X + frame.CenterX * canvasScale - snapRailLine.Width / 2);
        Canvas.SetTop(snapRailLine, origin.Y + (frame.Top + frame.Height) * canvasScale - 1);
    }

    private bool CanvasPointToDesktop(Point point, DesktopScreen screen, out Point desktopPoint)
    {
        var origin = CanvasOrigin(screen);
        var x = (point.X - origin.X) / Math.Max(0.001, canvasScale);
        var y = (point.Y - origin.Y) / Math.Max(0.001, canvasScale);
        var width = DipWidth(screen);
        var height = DipHeight(screen);
        desktopPoint = new Point(Math.Clamp(x, 0, width), Math.Clamp(y, 0, height));
        return x >= 0 && x <= width && y >= 0 && y <= height;
    }

    private Point CanvasOrigin(DesktopScreen screen) => new(
        Math.Max(12, (canvas.ActualWidth - DipWidth(screen) * canvasScale) / 2),
        Math.Max(12, (canvas.ActualHeight - DipHeight(screen) * canvasScale) / 2));

    private void RemoveDragGhost()
    {
        if (!isDragOver)
            dropHighlightBorder.BorderBrush = Brushes.Transparent;
        if (dragGhost is not null)
        {
            canvas.Children.Remove(dragGhost);
            dragGhost = null;
        }
        if (snapRailLine is not null)
        {
            canvas.Children.Remove(snapRailLine);
            snapRailLine = null;
        }
    }

    private void UpdateHistoryButtons()
    {
        var available = Screen.HasValue;
        undo.IsEnabled = available && draft.History.CanUndo;
        redo.IsEnabled = available && draft.History.CanRedo;
        save.IsEnabled = available && draft.Dirty;
    }

    internal void MoveDraft(bool forward)
    {
        if (Screen is null || Mouse.Captured is not null || draft.History.Peek(forward) is not { } target) return;
        draft.History.Move(forward, draft.Current);
        draft.Current = target;
        selectedProp = null;
        selectedLight = null;
        DrawScene();
        UpdateInspector();
        UpdateHistoryButtons();
        status.Text = draft.Dirty ? "Preview changed. Apply Scene to save it." : "Preview matches the saved scene.";
    }

    private void OnSceneApplied(object? sender, EventArgs e)
    {
        if (saving || Screen is not { } screen) return;
        if (SceneHistory.Same(service.Scene(screen.Id), draft.Saved)) return;
        if (draft.Dirty) status.Text = "The desktop changed. Applying this preview will replace the current scene.";
        else LoadScene();
    }

    internal bool HasUnsavedChanges => drafts.Values.Any(item => item.Dirty);

    private void LoadScene()
    {
        lastCapture = null;
        selectedProp = null;
        selectedLight = null;
        if (Screen is not { } screen)
        {
            status.Text = "Select a connected display to edit its scene.";
            resolutionBadge.Text = "";
            canvas.Children.Clear();
            inspector.Children.Clear();
            UpdateHistoryButtons();
            return;
        }

        var saved = service.Scene(screen.Id);
        if (!drafts.TryGetValue(screen.Id, out var existing) ||
            (!existing.Dirty && !SceneHistory.Same(existing.Saved, saved)))
            existing = drafts[screen.Id] = new Draft(saved);
        draft = existing;
        status.Text = !SceneHistory.Same(draft.Saved, saved)
            ? "The desktop changed. Applying this preview will replace the current scene."
            : draft.Dirty ? "Unsaved preview. Apply Scene to save it."
            : "Drag a card onto the preview. Drag a prop off the screen to remove it.";
        resolutionBadge.Text = $"{(int)Math.Round(DipWidth(screen))} × {(int)Math.Round(DipHeight(screen))}";
        FitCanvas();
        DrawScene();
        UpdateInspector();
        UpdateHistoryButtons();
    }

    private void LoadPreset(DecorationPreset preset, string name)
    {
        if (Screen is not { } screen) return;
        scene = catalog.CreatePreset(preset, screen, HostBodies());
        selectedProp = null;
        selectedLight = null;
        status.Text = $"Loaded {name} preset. Click Apply Scene to save it.";
        DrawScene();
        UpdateInspector();
    }

    private void SaveScene()
    {
        if (Screen is not { } screen)
        {
            displays.Refresh();
            status.Text = "Display disconnected. Your draft is still in this editor.";
            UpdateHistoryButtons();
            return;
        }
        if (!draft.Dirty) return;
        try
        {
            saving = true;
            service.Save(screen.Id, scene);
            draft.Current = draft.Saved = service.Scene(screen.Id);
            UpdateHistoryButtons();
            status.Text = $"Scene applied to {screen.Name}.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            status.Text = "Couldn’t apply the scene. Your draft is still in this editor.";
        }
        finally { saving = false; }
    }

    private void ToggleIconAnchors(CheckBox checkbox, bool enabled)
    {
        if (service.IncludeDesktopIcons == enabled) return;
        try
        {
            service.SetDesktopIconAnchors(enabled);
            status.Text = enabled ? "Shortcut edges are available as light anchors." : "Shortcut anchors are hidden.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            checkbox.IsChecked = service.IncludeDesktopIcons;
            status.Text = "The setting could not be saved. Check the Frostsill folder under AppData.";
        }
        DrawScene();
    }

    private void AddProp(string id, Point point, DecorationSupport? supportOverride = null)
    {
        if (scene.Props.Count >= DecorationScene.MaxProps) { status.Text = "A scene can hold up to 16 decorations."; return; }
        if (Screen is not { } screen || catalog.Find(id) is not { } piece) return;
        var bodies = HostBodies();
        var support = supportOverride ?? DecorationPlacement.SupportAt(point, screen, bodies);
        var item = new PlacedDecoration(Guid.NewGuid(), id, DecorationPlacement.NormalizeCenter(point.X, support, piece, 1, screen, bodies),
            Pushes: piece.PushesByDefault, Support: support);
        scene = scene with { Props = [.. scene.Props, item] };
        selectedProp = item.Id;
        selectedLight = null;
        DrawScene();
        UpdateInspector();
    }

    private void AddLights()
    {
        if (scene.Lights.Count >= DecorationScene.MaxLights) { status.Text = "A scene can hold up to 6 strings of lights."; return; }
        if (Screen is not { } screen) return;
        var width = DipWidth(screen);
        var height = DipHeight(screen);
        var center = width * .5;
        var radius = Math.Min(width * .28, 300);
        var candidates = new[] { new Point(center - radius, 4), new Point(center, Math.Min(120, height * .25)), new Point(center + radius, 4) };
        var anchors = candidates.Select(point => DecorationService.SnapAnchor(point, screen, HostBodies())).ToList();
        var lights = new HangingLight(Guid.NewGuid(), anchors);
        scene = scene with { Lights = [.. scene.Lights, lights] };
        selectedLight = lights.Id;
        selectedProp = null;
        selectedAnchor = 1;
        DrawScene();
        UpdateInspector();
    }

    private void FitCanvas()
    {
        if (Screen is not { } screen || canvas.ActualWidth <= 0 || canvas.ActualHeight <= 0) return;
        canvasScale = Math.Max(0.1, Math.Min((canvas.ActualWidth - 28) / DipWidth(screen), (canvas.ActualHeight - 28) / DipHeight(screen)));
    }

    private void DrawScene()
    {
        if (canvas.ActualWidth < 10 || Screen is not { } screen) return;
        FitCanvas();
        RemoveDragGhost();
        canvas.Children.Clear();
        var width = DipWidth(screen);
        var height = DipHeight(screen);
        var origin = CanvasOrigin(screen);
        var originX = origin.X;
        var originY = origin.Y;
        var boardW = width * canvasScale;
        var boardH = height * canvasScale;

        // Desktop wallpaper viewport
        var backdrop = new Rectangle
        {
            Width = boardW,
            Height = boardH,
            RadiusX = 6,
            RadiusY = 6,
            Fill = SceneVisuals.DesktopWallpaperBrush,
            Stroke = SceneVisuals.PreviewBorderBrush,
            StrokeThickness = 1,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(backdrop, originX);
        Canvas.SetTop(backdrop, originY);
        canvas.Children.Add(backdrop);

        // Mock desktop windows, taskbar, and icon anchors
        foreach (var body in HostBodies())
        {
            var bw = Math.Max(2, body.Size.X * canvasScale);
            var bh = Math.Max(2, body.Size.Y * canvasScale);
            var bx = originX + body.Left * canvasScale;
            var by = originY + body.Top * canvasScale;

            if (body.Id < 0)
            {
                var outline = new Border
                {
                    Width = bw,
                    Height = bh,
                    BorderBrush = SceneVisuals.ShortcutOutlineBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Background = Brushes.Transparent,
                    IsHitTestVisible = false,
                    ToolTip = "Desktop shortcut edge. The name and icon image stay inside Explorer."
                };
                AutomationProperties.SetName(outline, "Desktop shortcut anchor");
                Canvas.SetLeft(outline, bx);
                Canvas.SetTop(outline, by);
                canvas.Children.Add(outline);
                continue;
            }

            if (body.Kind == Frostsill.Core.BodyKind.Taskbar)
            {
                var bar = new MockTaskbarVisual { Width = bw, Height = bh, IsHitTestVisible = false };
                AutomationProperties.SetName(bar, "Taskbar");
                Canvas.SetLeft(bar, bx);
                Canvas.SetTop(bar, by);
                canvas.Children.Add(bar);
                continue;
            }

            var win = new MockWindowVisual(Math.Max(2, body.CornerRadius * canvasScale))
            {
                Width = bw,
                Height = bh,
                IsHitTestVisible = false
            };
            AutomationProperties.SetName(win, "Desktop window");
            Canvas.SetLeft(win, bx);
            Canvas.SetTop(win, by);
            canvas.Children.Add(win);
        }

        // Hanging lights & grounded props
        foreach (var light in scene.Lights) DrawLight(light, screen, originX, originY);
        foreach (var prop in scene.Props) DrawProp(prop, screen, originX, originY);
    }

    private void DrawProp(PlacedDecoration prop, DesktopScreen screen, double originX, double originY)
    {
        var piece = catalog.Find(prop.AssetId);
        if (piece is null) return;
        var frame = DecorationPlacement.Frame(prop, piece, screen, HostBodies());
        var drawW = Math.Max(8, frame.Width * canvasScale);
        var drawH = Math.Max(8, frame.Height * canvasScale);
        var left = originX + frame.Left * canvasScale;
        var top = originY + frame.Top * canvasScale;
        var cx = left + drawW / 2;

        // Ambient emissive glow behind luminous props
        if (SceneVisuals.GlowColorFor(prop.AssetId) is { } glowBrush)
        {
            var glow = new Ellipse
            {
                Width = drawW * 2.1,
                Height = drawH * 1.65,
                Fill = glowBrush,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(glow, cx - glow.Width / 2);
            Canvas.SetTop(glow, top + drawH * 0.42 - glow.Height / 2);
            canvas.Children.Add(glow);
        }

        // Soft elliptical grounding contact shadow
        var shadow = new Ellipse
        {
            Width = drawW * 1.18,
            Height = Math.Max(5, 8 * canvasScale),
            Fill = SceneVisuals.ContactShadowBrush,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(shadow, cx - shadow.Width / 2);
        Canvas.SetTop(shadow, top + drawH - shadow.Height * 0.55);
        canvas.Children.Add(shadow);

        var friendly = string.IsNullOrWhiteSpace(piece.Name) ? prop.AssetId : piece.Name;
        var image = new Image
        {
            Source = catalog.Image(prop.AssetId),
            Width = drawW,
            Height = drawH,
            Stretch = Stretch.Fill,
            SnapsToDevicePixels = true,
            Tag = prop.Id,
            ToolTip = prop.AssetId,
            Cursor = Cursors.SizeAll
        };
        AutomationProperties.SetName(image, $"{friendly} decoration");
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        image.MouseLeftButtonDown += (_, e) =>
        {
            selectedProp = prop.Id;
            selectedLight = null;
            var point = CanvasPointToDesktop(e.GetPosition(canvas), screen, out var desktopPoint) ? desktopPoint : new Point(frame.CenterX, frame.Top);
            propGrabOffsetX = point.X - frame.CenterX;
            draggingSelection = canvas.CaptureMouse();
            DrawScene();
            UpdateInspector();
            e.Handled = true;
        };
        Canvas.SetLeft(image, left);
        Canvas.SetTop(image, top);
        Panel.SetZIndex(image, 10);
        canvas.Children.Add(image);

        if (selectedProp == prop.Id)
        {
            var ring = new Border
            {
                Width = drawW + 8,
                Height = drawH + 8,
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(2),
                Background = SceneVisuals.SelectionTintBrush,
                IsHitTestVisible = false
            };
            ring.SetResourceReference(Border.BorderBrushProperty, AppTheme.AccentKey);
            Canvas.SetLeft(ring, left - 4);
            Canvas.SetTop(ring, top - 4);
            Panel.SetZIndex(ring, 11);
            canvas.Children.Add(ring);
        }
    }

    private void DrawLight(HangingLight light, DesktopScreen screen, double originX, double originY)
    {
        var positions = LightPolyline(light, screen)
            .Select(point => new Point(originX + point.X * canvasScale, originY + point.Y * canvasScale))
            .ToArray();
        if (positions.Length >= 2)
        {
            var strand = new LightStrandVisual(positions, light.Palette, canvasScale, selectedLight == light.Id)
            {
                Width = canvas.ActualWidth,
                Height = canvas.ActualHeight,
                IsHitTestVisible = false
            };
            AutomationProperties.SetName(strand, "String lights");
            Panel.SetZIndex(strand, 15);
            canvas.Children.Add(strand);
        }

        var boardW = DipWidth(screen) * canvasScale;
        var boardH = DipHeight(screen) * canvasScale;
        var minLeft = Math.Clamp(originX + 8, 2, Math.Max(2, canvas.ActualWidth - 22));
        var maxLeft = Math.Clamp(originX + boardW - 28, minLeft, Math.Max(minLeft, canvas.ActualWidth - 22));
        var minTop = Math.Clamp(originY + 20, 2, Math.Max(2, canvas.ActualHeight - 22));
        var maxTop = Math.Clamp(originY + boardH - 24, minTop, Math.Max(minTop, canvas.ActualHeight - 22));

        var bodies = HostBodies();
        for (var i = 0; i < light.Anchors.Count; i++)
        {
            var anchorIndex = i;
            var point = DecorationService.ResolveAnchor(light.Anchors[anchorIndex], screen, bodies);
            var isSelected = selectedLight == light.Id && selectedAnchor == anchorIndex;
            var handle = new Grid
            {
                Width = 20,
                Height = 20,
                Cursor = Cursors.Hand,
                ToolTip = $"Light joint {i + 1}"
            };
            AutomationProperties.SetName(handle, $"Light joint {i + 1}");
            var circle = new Ellipse
            {
                Stroke = Brushes.White,
                StrokeThickness = 1.6
            };
            if (isSelected)
                circle.SetResourceReference(Shape.FillProperty, AppTheme.AccentKey);
            else
                circle.Fill = SceneVisuals.HandleFillBrush;
            handle.Children.Add(circle);
            var num = new TextBlock
            {
                Text = (i + 1).ToString(),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = isSelected ? Brushes.White : SceneVisuals.HandleTextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            if (isSelected)
                num.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.AccentForegroundKey);
            handle.Children.Add(num);

            handle.MouseLeftButtonDown += (_, e) =>
            {
                selectedLight = light.Id;
                selectedProp = null;
                selectedAnchor = anchorIndex;
                draggingSelection = canvas.CaptureMouse();
                DrawScene();
                UpdateInspector();
                e.Handled = true;
            };
            var anchorX = originX + point.X * canvasScale;
            var anchorY = originY + point.Y * canvasScale;
            var badgeLeft = Math.Clamp(anchorX - 10, minLeft, maxLeft);
            var badgeTop = Math.Clamp(anchorY - 10, minTop, maxTop);
            var badgeCenterX = badgeLeft + 10;
            var badgeCenterY = badgeTop + 10;
            if ((new Point(anchorX, anchorY) - new Point(badgeCenterX, badgeCenterY)).Length > 11)
            {
                var tether = new Line
                {
                    X1 = anchorX,
                    Y1 = anchorY,
                    X2 = badgeCenterX,
                    Y2 = badgeCenterY,
                    Stroke = SceneVisuals.TetherBrush,
                    StrokeThickness = 1,
                    IsHitTestVisible = false
                };
                Panel.SetZIndex(tether, 24);
                canvas.Children.Add(tether);
            }
            Canvas.SetLeft(handle, badgeLeft);
            Canvas.SetTop(handle, badgeTop);
            Panel.SetZIndex(handle, 25);
            canvas.Children.Add(handle);
        }
    }

    private void MoveSelected(object sender, MouseEventArgs e)
    {
        if (!draggingSelection || Screen is not { } screen ||
            (selectedProp is null && selectedLight is null)) return;
        if (!CanvasPointToDesktop(e.GetPosition(canvas), screen, out var point)) return;
        var width = DipWidth(screen);
        if (selectedProp is { } propId)
        {
            var oldProp = scene.Props.FirstOrDefault(item => item.Id == propId);
            if (oldProp is null || catalog.Find(oldProp.AssetId) is not { } piece) return;
            var targetPoint = new Point(Math.Clamp(point.X - propGrabOffsetX, 0, width), point.Y);
            var bodies = HostBodies();
            var support = DecorationPlacement.SupportAt(targetPoint, screen, bodies);
            var updatedProp = oldProp with
            {
                Support = support,
                X = DecorationPlacement.NormalizeCenter(Math.Clamp(targetPoint.X, 0, width), support, piece,
                    oldProp.Scale, screen, bodies)
            };
            scene = scene with { Props = scene.Props.Select(item => item.Id == propId ? updatedProp : item).ToList() };
            DrawScene();
            e.Handled = true;
        }
        else if (selectedLight is { } lightId)
        {
            var lights = scene.Lights.Select(item =>
            {
                if (item.Id != lightId || selectedAnchor >= item.Anchors.Count) return item;
                var anchors = item.Anchors.ToList();
                anchors[selectedAnchor] = DecorationService.SnapAnchor(point, screen, HostBodies());
                return item with { Anchors = anchors };
            }).ToList();
            scene = scene with { Lights = lights };
            DrawScene();
            UpdateInspector();
            e.Handled = true;
        }
    }

    private void ReleaseSelection(object sender, MouseButtonEventArgs e)
    {
        var wasDragging = draggingSelection;
        draggingSelection = false;
        try
        {
            if (!wasDragging || selectedProp is not { } propId || Screen is not { } screen) return;
            var origin = CanvasOrigin(screen);
            var raw = e.GetPosition(canvas);
            var x = (raw.X - origin.X) / Math.Max(0.001, canvasScale);
            var y = (raw.Y - origin.Y) / Math.Max(0.001, canvasScale);
            if (x < -12 || x > DipWidth(screen) + 12 || y < -12 || y > DipHeight(screen) + 12)
            {
                RemoveProp(propId);
                status.Text = "Decoration removed from the preview. Undo to restore it.";
            }
        }
        finally { canvas.ReleaseMouseCapture(); }
    }

    private void UpdateInspector()
    {
        inspector.Children.Clear();
        if (selectedProp is { } propId && scene.Props.FirstOrDefault(item => item.Id == propId) is { } prop)
        {
            var piece = catalog.Find(prop.AssetId);
            var friendly = piece is null || string.IsNullOrWhiteSpace(piece.Name) ? prop.AssetId : piece.Name;

            var row = new DockPanel();
            var remove = ActionButton("Remove", () => RemoveProp(propId));
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);

            var controls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            controls.Children.Add(new TextBlock { Text = friendly, FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) });

            controls.Children.Add(MutedLabel("Size"));
            var pct = new TextBlock { Text = $"{Math.Round(prop.Scale * 100)}%", FontSize = 12, MinWidth = 38, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 16, 0) };
            pct.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
            var scale = new Slider { Minimum = .65, Maximum = 1.6, Value = prop.Scale, Width = 140, VerticalAlignment = VerticalAlignment.Center, TickFrequency = .05, IsSnapToTickEnabled = false };
            AutomationProperties.SetName(scale, $"{friendly} size");
            scale.ValueChanged += (_, _) =>
            {
                pct.Text = $"{Math.Round(scale.Value * 100)}%";
                UpdateProp(propId, item => item with { Scale = scale.Value });
            };
            controls.Children.Add(scale);
            controls.Children.Add(pct);

            var push = new CheckBox { Content = "Push with cursor", IsChecked = prop.Pushes, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            AutomationProperties.SetName(push, "Push with cursor");
            push.Checked += (_, _) => UpdateProp(propId, item => item with { Pushes = true });
            push.Unchecked += (_, _) => UpdateProp(propId, item => item with { Pushes = false });
            controls.Children.Add(push);

            controls.Children.Add(MutedLabel("Surface"));
            var support = new ComboBox { ItemsSource = Enum.GetValues<DecorationSupport>(), SelectedItem = prop.Support, Width = 132, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(support, $"{friendly} surface");
            support.SelectionChanged += (_, _) => { if (support.SelectedItem is DecorationSupport selected) UpdateProp(propId, item => item with { Support = selected }); };
            controls.Children.Add(support);

            row.Children.Add(controls);
            inspector.Children.Add(row);
        }
        else if (selectedLight is { } lightId && scene.Lights.FirstOrDefault(item => item.Id == lightId) is { } light)
        {
            var stack = new StackPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            btns.Children.Add(ActionButton("Add Joint", () => AddAnchor(lightId), enabled: light.Anchors.Count < DecorationScene.MaxAnchors));
            btns.Children.Add(ActionButton("Remove Joint", () => RemoveAnchor(lightId), enabled: light.Anchors.Count > 2));
            btns.Children.Add(ActionButton("Remove Lights", () => RemoveLight(lightId)));
            DockPanel.SetDock(btns, Dock.Right);
            top.Children.Add(btns);

            var controls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            controls.Children.Add(new TextBlock { Text = "String Lights", FontSize = 14.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) });
            controls.Children.Add(MutedLabel("Palette"));
            var palette = new ComboBox { ItemsSource = Enum.GetValues<LightPalette>(), SelectedItem = light.Palette, Width = 132, Margin = new Thickness(0, 0, 16, 0) };
            AutomationProperties.SetName(palette, "Light string palette");
            palette.SelectionChanged += (_, _) =>
            {
                if (palette.SelectedItem is LightPalette selected)
                    scene = scene with { Lights = scene.Lights.Select(item => item.Id == lightId ? item with { Palette = selected } : item).ToList() };
                DrawScene();
            };
            controls.Children.Add(palette);

            controls.Children.Add(MutedLabel("Slack"));
            var slack = new Slider { Minimum = .04, Maximum = .65, Value = light.Slack, Width = 120, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(slack, "Light string slack");
            slack.ValueChanged += (_, _) =>
            {
                scene = scene with { Lights = scene.Lights.Select(item => item.Id == lightId ? item with { Slack = slack.Value } : item).ToList() };
                DrawScene();
            };
            controls.Children.Add(slack);
            top.Children.Add(controls);
            stack.Children.Add(top);

            var note = new TextBlock { Text = DescribeJoint(light), FontSize = 12 };
            note.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
            stack.Children.Add(note);
            inspector.Children.Add(stack);
        }
        else
        {
            var stack = new StackPanel();
            var hint = new TextBlock { Text = "Select a prop or numbered light joint to edit its properties.", FontSize = 13, Margin = new Thickness(0, 0, 0, 8) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
            stack.Children.Add(hint);
            var presets = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            presets.Children.Add(MutedLabel("Load preset:"));
            foreach (var (id, name, _) in DecorationPresets.All.Where(item => item.Id != DecorationPreset.None))
            {
                var capturedId = id;
                var capturedName = name;
                presets.Children.Add(ActionButton(name, () => LoadPreset(capturedId, capturedName)));
            }
            stack.Children.Add(presets);
            inspector.Children.Add(stack);
        }
    }

    private string DescribeJoint(HangingLight light)
    {
        if (selectedAnchor < 0 || selectedAnchor >= light.Anchors.Count)
            return "Drag a numbered joint handle to move or snap it to a window edge.";
        var anchor = light.Anchors[selectedAnchor];
        var target = anchor.BodyId switch
        {
            < 0 => "Desktop shortcut anchor",
            > 0 => anchor.Edge is { } e ? $"Window {e.ToString().ToLowerInvariant()} edge" : "Window edge",
            _ => anchor.Edge is { } d ? $"Desktop {d.ToString().ToLowerInvariant()} edge" : "Free point"
        };
        return $"Joint {selectedAnchor + 1} of {light.Anchors.Count} · {target}";
    }

    private void AddAnchor(Guid lightId)
    {
        if (Screen is not { } screen) return;
        var light = scene.Lights.FirstOrDefault(item => item.Id == lightId);
        if (light is null || light.Anchors.Count >= DecorationScene.MaxAnchors) { status.Text = "Each string can have at most six joints."; return; }
        var before = light.Anchors[Math.Clamp(selectedAnchor, 0, light.Anchors.Count - 1)];
        var point = DecorationService.ResolveAnchor(before, screen, HostBodies());
        var next = DecorationService.SnapAnchor(new Point(point.X + 45, point.Y + 25), screen, HostBodies());
        scene = scene with { Lights = scene.Lights.Select(item => item.Id == lightId ? item with { Anchors = [.. item.Anchors, next] } : item).ToList() };
        selectedAnchor = light.Anchors.Count;
        DrawScene();
        UpdateInspector();
    }

    private void RemoveAnchor(Guid lightId)
    {
        var light = scene.Lights.FirstOrDefault(item => item.Id == lightId);
        if (light is null || light.Anchors.Count <= 2) return;
        var idx = Math.Clamp(selectedAnchor, 0, light.Anchors.Count - 1);
        var anchors = light.Anchors.ToList();
        anchors.RemoveAt(idx);
        scene = scene with { Lights = scene.Lights.Select(item => item.Id == lightId ? item with { Anchors = anchors } : item).ToList() };
        selectedAnchor = Math.Min(idx, anchors.Count - 1);
        DrawScene();
        UpdateInspector();
    }

    private void RemoveProp(Guid id)
    {
        scene = scene with { Props = scene.Props.Where(item => item.Id != id).ToList() };
        selectedProp = null;
        DrawScene();
        UpdateInspector();
    }

    private void RemoveLight(Guid id)
    {
        scene = scene with { Lights = scene.Lights.Where(item => item.Id != id).ToList() };
        selectedLight = null;
        DrawScene();
        UpdateInspector();
    }

    private void UpdateProp(Guid id, Func<PlacedDecoration, PlacedDecoration> update)
    {
        if (Screen is not { } screen) return;
        var bodies = HostBodies();
        scene = scene with
        {
            Props = scene.Props.Select(item =>
            {
                if (item.Id != id) return item;
                var updated = update(item);
                if (catalog.Find(updated.AssetId) is { } piece)
                    updated = updated with { X = DecorationPlacement.Frame(updated, piece, screen, bodies).CenterX / Math.Max(1, DipWidth(screen)) };
                return updated;
            }).ToList()
        };
        DrawScene();
    }

    private IReadOnlyList<Frostsill.Core.Body> HostBodies()
    {
        if (Screen is not { } screen) return [];
        var bodies = service.GetAnchorBodies(screen, allowRefresh: true);
        var owner = Window.GetWindow(this);
        var editorHandle = owner is null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;
        return editorHandle == IntPtr.Zero ? bodies : bodies.Where(body => body.Id != editorHandle.ToInt64()).ToArray();
    }

    private IReadOnlyList<Point> LightPolyline(HangingLight light, DesktopScreen screen)
    {
        var result = new List<Point>();
        var bodies = HostBodies();
        var anchors = light.Anchors.Select(anchor => DecorationService.ResolveAnchor(anchor, screen, bodies)).ToArray();
        for (var i = 0; i + 1 < anchors.Length; i++)
        {
            var start = anchors[i];
            var end = anchors[i + 1];
            var count = Math.Clamp((int)((end - start).Length / 10) + 1, 8, 44);
            var sag = (end - start).Length * light.Slack * .65;
            for (var j = i == 0 ? 0 : 1; j < count; j++)
            {
                var t = (double)j / (count - 1);
                result.Add(new Point(start.X + (end.X - start.X) * t, start.Y + (end.Y - start.Y) * t + 4 * t * (1 - t) * sag));
            }
        }
        return result;
    }

    private static double DipWidth(DesktopScreen screen) => DecorationService.DipWidth(screen);
    private static double DipHeight(DesktopScreen screen) => DecorationService.DipHeight(screen);

    private static TextBlock MutedLabel(string text)
    {
        var block = new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        block.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        return block;
    }

    private static Button ActionButton(string text, Action action, bool enabled = true)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 7, 0), IsEnabled = enabled, FontSize = 12.5 };
        button.Click += (_, _) => action();
        return button;
    }


    private sealed class PropSwatchArt : FrameworkElement
    {
        private readonly DecorationPiece piece;
        private readonly BitmapSource image;

        public PropSwatchArt(DecorationPiece piece, BitmapSource image)
        {
            this.piece = piece;
            this.image = image;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 10 || height < 10) return;

            dc.PushClip(SceneVisuals.TopRoundedRect(width, height, 7));
            dc.DrawRectangle(SceneVisuals.SwatchSkyBrush, null, new Rect(0, 0, width, height));

            var scale = Math.Clamp(Math.Min((width - 20) / Math.Max(1.0, piece.Width), (height - 16) / Math.Max(1.0, piece.Height)), 0.7, 2.2);
            var drawW = Math.Round(piece.Width * scale);
            var drawH = Math.Round(piece.Height * scale);
            var x = Math.Round((width - drawW) / 2);
            var y = Math.Round(height - 8 - drawH);

            if (SceneVisuals.GlowColorFor(piece.Id) is { } glow)
                dc.DrawEllipse(glow, null, new Point(width / 2, y + drawH * 0.42), drawW * 0.9, drawH * 0.72);
            dc.DrawEllipse(SceneVisuals.ContactShadowBrush, null, new Point(width / 2, y + drawH + 1), drawW * 0.52, 3.2);
            dc.DrawImage(image, new Rect(x, y, drawW, drawH));
            dc.Pop();
        }
    }

    private sealed class StringLightsCardArt : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 10 || height < 10) return;

            dc.PushClip(SceneVisuals.TopRoundedRect(width, height, 7));
            dc.DrawRectangle(SceneVisuals.SwatchSkyBrush, null, new Rect(0, 0, width, height));
            SceneVisuals.DrawMiniLightSwags(dc, width, LightPalette.Classic, swags: 1, sag: height * 0.62, topY: 12);
            dc.Pop();
        }
    }

    private sealed class MockWindowVisual : FrameworkElement
    {
        private readonly double radius;

        public MockWindowVisual(double radius)
        {
            this.radius = radius;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 10 || height < 10) return;

            dc.DrawRoundedRectangle(SceneVisuals.WindowShadowBrush, null, new Rect(3, 5, width, height), radius, radius);
            dc.DrawRoundedRectangle(SceneVisuals.WindowBodyBrush, SceneVisuals.WindowBorderPen, new Rect(0, 0, width, height), radius, radius);
            if (height > 26)
            {
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), radius, radius));
                dc.DrawRectangle(SceneVisuals.WindowTitleBarBrush, null, new Rect(0, 0, width, 20));
                dc.Pop();
                if (width > 64)
                {
                    dc.DrawEllipse(SceneVisuals.BarDotMuted, null, new Point(width - 28, 10), 2.3, 2.3);
                    dc.DrawEllipse(SceneVisuals.BarDotMuted, null, new Point(width - 19, 10), 2.3, 2.3);
                    dc.DrawEllipse(SceneVisuals.BarDotClose, null, new Point(width - 10, 10), 2.3, 2.3);
                }
                double[] bars = [0.62, 0.78, 0.46];
                for (int i = 0; i < bars.Length; i++)
                {
                    var y = 32 + i * 14;
                    if (y + 5 > height - 10) break;
                    dc.DrawRoundedRectangle(SceneVisuals.SkeletonBarBrush, null, new Rect(14, y, Math.Max(12, (width - 28) * bars[i]), 4.5), 2, 2);
                }
            }
            if (width > 40)
                SceneVisuals.DrawSnowbankCap(dc, 3, 1, width - 6, Math.Min(7, height * 0.08));
        }
    }

    private sealed class MockTaskbarVisual : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 10 || height < 4) return;
            dc.DrawRectangle(SceneVisuals.TaskbarFillBrush, null, new Rect(0, 0, width, height));
            dc.DrawLine(SceneVisuals.TaskbarTopPen, new Point(0, 0.5), new Point(width, 0.5));
            var pill = Math.Clamp(height * 0.42, 4, 11);
            var y = (height - pill) / 2;
            for (int i = 0; i < 5; i++)
                dc.DrawRoundedRectangle(SceneVisuals.TaskbarPillBrush, null, new Rect(width / 2 - 2.5 * (pill + 6) + i * (pill + 6) + 3, y, pill, pill), 2, 2);
        }
    }

    private sealed class LightStrandVisual : FrameworkElement
    {
        private readonly Point[] points;
        private readonly LightPalette palette;
        private readonly double scale;
        private readonly bool isSelected;

        public LightStrandVisual(Point[] points, LightPalette palette, double scale, bool isSelected)
        {
            this.points = points;
            this.palette = palette;
            this.scale = scale;
            this.isSelected = isSelected;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (points.Length < 2) return;
            var wire = new StreamGeometry();
            using (var ctx = wire.Open())
            {
                ctx.BeginFigure(points[0], false, false);
                for (int i = 1; i < points.Length - 1; i++)
                {
                    var mid = new Point((points[i].X + points[i + 1].X) / 2, (points[i].Y + points[i + 1].Y) / 2);
                    ctx.QuadraticBezierTo(points[i], mid, true, false);
                }
                ctx.LineTo(points[^1], true, false);
            }
            wire.Freeze();

            if (isSelected)
                dc.DrawGeometry(null, SceneVisuals.SelectedCordHaloPen, wire);
            dc.DrawGeometry(null, SceneVisuals.CordOuterPen, wire);
            dc.DrawGeometry(null, SceneVisuals.CordHighlightPen, wire);

            var brushes = SceneVisuals.BulbsFor(palette);
            var step = Math.Max(2, (int)Math.Round(3.0));
            var bulbIndex = 0;
            for (int i = 1; i < points.Length - 1; i += step)
            {
                var p = points[i];
                var b = brushes[bulbIndex % brushes.Length];
                var bulbW = Math.Clamp(3.6 * Math.Max(0.75, scale), 2.8, 5.2);
                var bulbH = bulbW * 1.48;
                var center = new Point(p.X, p.Y + 3.0 + bulbH * 0.42);
                dc.DrawLine(SceneVisuals.SocketStemPen, p, new Point(p.X, p.Y + 2.8));
                dc.DrawEllipse(b.OuterHalo, null, center, bulbW * 3.1, bulbW * 3.1);
                dc.DrawEllipse(b.InnerHalo, null, center, bulbW * 1.45, bulbW * 1.45);
                dc.DrawEllipse(b.Body, null, center, bulbW * 0.56, bulbH * 0.52);
                dc.DrawEllipse(SceneVisuals.GlintBrush, null, new Point(center.X - bulbW * 0.16, center.Y - bulbH * 0.16), bulbW * 0.17, bulbH * 0.15);
                bulbIndex++;
            }
        }
    }
}

internal static class SceneVisuals
{
    public static readonly Brush NightSkyBrush = CreateThreeStopSky(Color.FromRgb(12, 26, 48), Color.FromRgb(36, 68, 102), Color.FromRgb(74, 108, 138));
    public static readonly Brush FirSkyBrush = CreateThreeStopSky(Color.FromRgb(14, 34, 48), Color.FromRgb(34, 72, 92), Color.FromRgb(76, 114, 134));
    public static readonly Brush NewYorkSkyBrush = CreateThreeStopSky(Color.FromRgb(22, 24, 52), Color.FromRgb(56, 58, 98), Color.FromRgb(116, 104, 132));
    public static readonly Brush AlpineSkyBrush = CreateThreeStopSky(Color.FromRgb(14, 30, 56), Color.FromRgb(42, 82, 122), Color.FromRgb(102, 142, 174));
    public static readonly Brush MarketSkyBrush = CreateThreeStopSky(Color.FromRgb(32, 22, 42), Color.FromRgb(76, 52, 74), Color.FromRgb(136, 92, 96));
    public static readonly Brush SwatchSkyBrush = Interface.FreezeGradient(Color.FromRgb(26, 46, 74), Color.FromRgb(58, 90, 124), 90);
    public static readonly Brush CanvasBezelBrush = Interface.FreezeBrush(Color.FromRgb(13, 22, 36));
    public static readonly Brush DesktopWallpaperBrush = LoadWallpaperBrush();
    public static readonly Brush PreviewBorderBrush = Interface.FreezeBrush(Color.FromArgb(115, 190, 214, 242));
    public static readonly Brush ShortcutOutlineBrush = Interface.FreezeBrush(Color.FromArgb(170, 148, 206, 255));
    public static readonly Brush WindowShadowBrush = Interface.FreezeBrush(Color.FromArgb(100, 4, 10, 20));
    public static readonly Brush WindowBodyBrush = Interface.FreezeBrush(Color.FromArgb(246, 24, 30, 40));
    public static readonly Brush WindowTitleBarBrush = Interface.FreezeBrush(Color.FromArgb(252, 34, 42, 54));
    public static readonly Brush WindowBorderBrush = Interface.FreezeBrush(Color.FromArgb(90, 200, 220, 244));
    public static readonly Brush BarDotMuted = Interface.FreezeBrush(Color.FromArgb(110, 180, 198, 220));
    public static readonly Brush BarDotClose = Interface.FreezeBrush(Color.FromRgb(218, 96, 98));
    public static readonly Brush SkeletonBarBrush = Interface.FreezeBrush(Color.FromArgb(46, 220, 234, 250));
    public static readonly Brush TaskbarFillBrush = Interface.FreezeBrush(Color.FromArgb(232, 16, 22, 32));
    public static readonly Brush TaskbarPillBrush = Interface.FreezeBrush(Color.FromArgb(130, 142, 168, 200));
    public static readonly Brush HandleFillBrush = Interface.FreezeBrush(Color.FromRgb(38, 62, 89));
    public static readonly Brush HandleTextBrush = Interface.FreezeBrush(Color.FromRgb(240, 246, 252));
    public static readonly Brush TetherBrush = Interface.FreezeBrush(Color.FromArgb(145, 224, 240, 255));
    public static readonly Brush SelectionTintBrush = Interface.FreezeBrush(Color.FromArgb(28, 108, 180, 245));
    public static readonly Brush SnapRailBrush = Interface.FreezeBrush(Color.FromRgb(135, 214, 255));
    public static readonly Brush StarBrush = Interface.FreezeBrush(Color.FromArgb(170, 255, 255, 255));
    public static readonly Brush MoonGlowBrush = Interface.FreezeRadial(Color.FromArgb(80, 220, 236, 255), Color.FromArgb(0, 220, 236, 255), 0.5);
    public static readonly Brush MoonBodyBrush = Interface.FreezeBrush(Color.FromRgb(236, 243, 252));
    public static readonly Geometry MoonCrescent = Interface.CreateCrescentGeometry(7, 3, -1.8);
    public static readonly Brush SoftFlakeBrush = Interface.FreezeRadial(Color.FromArgb(245, 255, 255, 255), Color.FromArgb(0, 224, 240, 255), 0.5);
    public static readonly Brush ContactShadowBrush = Interface.FreezeRadial(Color.FromArgb(125, 4, 12, 24), Color.FromArgb(0, 4, 12, 24), 0.5);
    public static readonly Brush SnowFillBrush = CreateSnowGradient();
    public static readonly Brush SnowRimBrush = Interface.FreezeBrush(Color.FromArgb(230, 255, 255, 255));
    public static readonly Brush GlintBrush = Interface.FreezeBrush(Color.FromArgb(215, 255, 255, 255));
    public static readonly Pen WindowBorderPen = Interface.FreezePen(WindowBorderBrush, 1);
    public static readonly Pen TaskbarTopPen = Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(72, 185, 210, 240)), 1);
    public static readonly Pen SnowRimPen = Interface.FreezePen(SnowRimBrush, 1.0, roundCaps: true);
    public static readonly Pen SnowflakeEmblemPen = Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(228, 255, 255, 255)), 1.6, roundCaps: true);
    public static readonly Pen CordOuterPen = Interface.FreezePen(Interface.FreezeBrush(Color.FromRgb(24, 40, 34)), 2.4, roundCaps: true);
    public static readonly Pen CordHighlightPen = Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(165, 106, 134, 123)), 0.85, roundCaps: true);
    public static readonly Pen SelectedCordHaloPen = Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(95, 108, 180, 245)), 6.0, roundCaps: true);
    public static readonly Pen SocketStemPen = Interface.FreezePen(Interface.FreezeBrush(Color.FromRgb(45, 66, 58)), 1.8, roundCaps: true);
    public static readonly Geometry SnowflakeGeometry = FreezeGeo(Interface.SnowflakePath);

    private static readonly RadialGradientBrush WarmGlow = Interface.FreezeRadial(Color.FromArgb(88, 255, 206, 120), Color.FromArgb(0, 255, 206, 120), 0.5);
    private static readonly RadialGradientBrush GoldGlow = Interface.FreezeRadial(Color.FromArgb(72, 255, 224, 140), Color.FromArgb(0, 255, 224, 140), 0.5);
    private static readonly RadialGradientBrush CozyGlow = Interface.FreezeRadial(Color.FromArgb(76, 255, 186, 104), Color.FromArgb(0, 255, 186, 104), 0.5);

    private static readonly Dictionary<LightPalette, BulbBrushSet[]> Palettes = new()
    {
        [LightPalette.Classic] = BuildBulbs([Color.FromRgb(255, 89, 105), Color.FromRgb(255, 215, 120), Color.FromRgb(103, 227, 172), Color.FromRgb(104, 183, 255), Color.FromRgb(222, 149, 255)]),
        [LightPalette.WarmWhite] = BuildBulbs([Color.FromRgb(255, 236, 196), Color.FromRgb(255, 216, 138), Color.FromRgb(255, 245, 224)]),
        [LightPalette.Peppermint] = BuildBulbs([Color.FromRgb(255, 84, 106), Color.FromRgb(255, 244, 222), Color.FromRgb(255, 134, 142)]),
        [LightPalette.Frost] = BuildBulbs([Color.FromRgb(128, 202, 255), Color.FromRgb(218, 246, 255), Color.FromRgb(158, 178, 255), Color.FromRgb(240, 248, 255)])
    };

    public readonly record struct BulbBrushSet(RadialGradientBrush OuterHalo, RadialGradientBrush InnerHalo, RadialGradientBrush Body);

    public static BulbBrushSet[] BulbsFor(LightPalette palette) =>
        Palettes.TryGetValue(palette, out var set) ? set : Palettes[LightPalette.Classic];

    public static RadialGradientBrush? GlowColorFor(string assetId) => assetId switch
    {
        "Corner streetlamp" or "Candle lantern" => WarmGlow,
        "Decorated fir" => GoldGlow,
        "Cocoa stall" or "Alpine chalet" or "Holiday brownstone" => CozyGlow,
        _ => null
    };

    public static Geometry TopRoundedRect(double width, double height, double radius)
    {
        var r = Math.Min(radius, Math.Min(width / 2, height / 2));
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, height), true, true);
            ctx.LineTo(new Point(0, r), false, false);
            ctx.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(width - r, 0), false, false);
            ctx.ArcTo(new Point(width, r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            ctx.LineTo(new Point(width, height), false, false);
        }
        geo.Freeze();
        return geo;
    }

    public static void DrawMiniLightSwags(DrawingContext dc, double width, LightPalette palette, int swags, double sag, double topY = 2)
    {
        var brushes = BulbsFor(palette);
        var span = width / swags;
        var idx = 0;
        for (int s = 0; s < swags; s++)
        {
            var p0 = new Point(s * span, topY);
            var p2 = new Point((s + 1) * span, topY);
            var p1 = new Point((p0.X + p2.X) / 2, topY + sag);
            var cord = new StreamGeometry();
            using (var ctx = cord.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.QuadraticBezierTo(p1, p2, true, false);
            }
            cord.Freeze();
            dc.DrawGeometry(null, CordOuterPen, cord);
            dc.DrawGeometry(null, CordHighlightPen, cord);
            var count = swags == 1 ? 6 : 4;
            for (int step = 1; step <= count; step++)
            {
                var t = (double)step / (count + 1);
                var u = 1 - t;
                var bx = u * u * p0.X + 2 * u * t * p1.X + t * t * p2.X;
                var by = u * u * p0.Y + 2 * u * t * p1.Y + t * t * p2.Y;
                var b = brushes[idx % brushes.Length];
                var center = new Point(bx, by + 4.4);
                dc.DrawLine(SocketStemPen, new Point(bx, by), new Point(bx, by + 2.4));
                dc.DrawEllipse(b.OuterHalo, null, center, 10, 10);
                dc.DrawEllipse(b.InnerHalo, null, center, 4.8, 4.8);
                dc.DrawEllipse(b.Body, null, center, 2.0, 2.8);
                dc.DrawEllipse(GlintBrush, null, new Point(center.X - 0.6, center.Y - 0.8), 0.55, 0.7);
                idx++;
            }
        }
    }

    public static void DrawSnowbank(DrawingContext dc, double width, double height, double peak)
    {
        var bank = new StreamGeometry();
        using (var ctx = bank.Open())
        {
            ctx.BeginFigure(new Point(0, height), true, true);
            ctx.LineTo(new Point(0, height - peak * 0.72), false, false);
            ctx.BezierTo(new Point(width * 0.18, height - peak * 1.15), new Point(width * 0.34, height - peak * 0.62), new Point(width * 0.52, height - peak * 0.96), false, false);
            ctx.BezierTo(new Point(width * 0.72, height - peak * 1.24), new Point(width * 0.88, height - peak * 0.68), new Point(width, height - peak * 0.88), false, false);
            ctx.LineTo(new Point(width, height), false, false);
        }
        bank.Freeze();
        dc.DrawGeometry(SnowFillBrush, null, bank);

        var crest = new StreamGeometry();
        using (var ctx = crest.Open())
        {
            ctx.BeginFigure(new Point(0, height - peak * 0.72), false, false);
            ctx.BezierTo(new Point(width * 0.18, height - peak * 1.15), new Point(width * 0.34, height - peak * 0.62), new Point(width * 0.52, height - peak * 0.96), true, false);
            ctx.BezierTo(new Point(width * 0.72, height - peak * 1.24), new Point(width * 0.88, height - peak * 0.68), new Point(width, height - peak * 0.88), true, false);
        }
        crest.Freeze();
        dc.DrawGeometry(null, SnowRimPen, crest);
    }

    public static void DrawSnowbankCap(DrawingContext dc, double left, double baseY, double width, double capH)
    {
        var cap = new StreamGeometry();
        using (var ctx = cap.Open())
        {
            ctx.BeginFigure(new Point(left, baseY), true, true);
            ctx.BezierTo(new Point(left + width * 0.08, baseY - capH * 0.92), new Point(left + width * 0.24, baseY - capH * 0.45), new Point(left + width * 0.36, baseY - capH * 0.98), false, false);
            ctx.BezierTo(new Point(left + width * 0.52, baseY - capH * 1.22), new Point(left + width * 0.74, baseY - capH * 0.42), new Point(left + width, baseY), false, false);
        }
        cap.Freeze();
        dc.DrawGeometry(SnowFillBrush, null, cap);
    }

    private static BulbBrushSet[] BuildBulbs(Color[] colors) =>
        colors.Select(color =>
        {
            var outer = Interface.FreezeRadial(Color.FromArgb(95, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 0.5);
            var inner = Interface.FreezeRadial(Color.FromArgb(165, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 0.5);
            var core = Color.FromRgb(
                (byte)Math.Min(255, color.R + (255 - color.R) * 0.68),
                (byte)Math.Min(255, color.G + (255 - color.G) * 0.68),
                (byte)Math.Min(255, color.B + (255 - color.B) * 0.68));
            var body = Interface.FreezeRadial(core, color, 0.58);
            return new BulbBrushSet(outer, inner, body);
        }).ToArray();

    private static Brush LoadWallpaperBrush()
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri("pack://application:,,,/Frostsill;component/Assets/frozen-river.jpg", UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            var brush = new ImageBrush(bitmap) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            return brush;
        }
        catch (Exception)
        {
            return NightSkyBrush;
        }
    }

    private static LinearGradientBrush CreateThreeStopSky(Color top, Color mid, Color bottom)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops = new GradientStopCollection
            {
                new(top, 0),
                new(mid, 0.58),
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
                new(Color.FromRgb(228, 240, 252), 0.58),
                new(Color.FromRgb(186, 208, 232), 1)
            }
        };
        brush.Freeze();
        return brush;
    }

    private static Geometry FreezeGeo(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }
}
