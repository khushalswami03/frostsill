using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Frostsill.Windows.Shell;

internal sealed record ThemePalette(
    bool IsDark,
    bool IsHighContrast,
    SolidColorBrush WindowBackground,
    SolidColorBrush SidebarBackground,
    SolidColorBrush Card,
    SolidColorBrush SurfaceSubtle,
    SolidColorBrush ControlBackground,
    SolidColorBrush ControlHover,
    SolidColorBrush ControlPressed,
    SolidColorBrush ControlDisabledBackground,
    SolidColorBrush ControlDisabledText,
    SolidColorBrush Border,
    SolidColorBrush BorderStrong,
    SolidColorBrush TextPrimary,
    SolidColorBrush TextSecondary,
    SolidColorBrush Accent,
    SolidColorBrush AccentHover,
    SolidColorBrush AccentPressed,
    SolidColorBrush AccentBorder,
    SolidColorBrush AccentForeground,
    SolidColorBrush LinkText,
    SolidColorBrush SelectionBackground,
    SolidColorBrush SelectionBorder,
    SolidColorBrush SelectionText,
    SolidColorBrush CheckMark,
    SolidColorBrush MenuBackground,
    SolidColorBrush MenuHover,
    SolidColorBrush MenuBorder,
    SolidColorBrush MenuSeparator,
    SolidColorBrush MenuText,
    SolidColorBrush MenuTextMuted,
    SolidColorBrush ScrollThumb,
    SolidColorBrush ScrollThumbHover,
    SolidColorBrush SliderTrack,
    SolidColorBrush WindPadBackground,
    SolidColorBrush WindPadDot,
    SolidColorBrush WindPadBorder,
    SolidColorBrush WindPadAccent,
    SolidColorBrush FocusRing,
    Pen WindPadBorderPen,
    Pen WindPadAccentPen,
    Pen FocusRingPen);

internal static class AppTheme
{
    public const string WindowBackgroundKey = "Theme.WindowBackground";
    public const string SidebarBackgroundKey = "Theme.SidebarBackground";
    public const string CardKey = "Theme.Card";
    public const string SurfaceSubtleKey = "Theme.SurfaceSubtle";
    public const string ControlBackgroundKey = "Theme.ControlBackground";
    public const string ControlHoverKey = "Theme.ControlHover";
    public const string ControlPressedKey = "Theme.ControlPressed";
    public const string ControlDisabledBackgroundKey = "Theme.ControlDisabledBackground";
    public const string ControlDisabledTextKey = "Theme.ControlDisabledText";
    public const string BorderKey = "Theme.Border";
    public const string BorderStrongKey = "Theme.BorderStrong";
    public const string TextPrimaryKey = "Theme.TextPrimary";
    public const string TextSecondaryKey = "Theme.TextSecondary";
    public const string AccentKey = "Theme.Accent";
    public const string AccentHoverKey = "Theme.AccentHover";
    public const string AccentPressedKey = "Theme.AccentPressed";
    public const string AccentBorderKey = "Theme.AccentBorder";
    public const string AccentForegroundKey = "Theme.AccentForeground";
    public const string LinkBrushKey = "Theme.LinkText";
    public const string SelectionBackgroundKey = "Theme.SelectionBackground";
    public const string SelectionBorderKey = "Theme.SelectionBorder";
    public const string SelectionTextKey = "Theme.SelectionText";
    public const string CheckMarkKey = "Theme.CheckMark";
    public const string MenuBackgroundKey = "Theme.MenuBackground";
    public const string MenuHoverKey = "Theme.MenuHover";
    public const string MenuBorderKey = "Theme.MenuBorder";
    public const string MenuSeparatorKey = "Theme.MenuSeparator";
    public const string MenuTextKey = "Theme.MenuText";
    public const string MenuTextMutedKey = "Theme.MenuTextMuted";
    public const string ScrollThumbKey = "Theme.ScrollThumb";
    public const string ScrollThumbHoverKey = "Theme.ScrollThumbHover";
    public const string SliderTrackKey = "Theme.SliderTrack";
    public const string FocusRingKey = "Theme.FocusRing";
    public const string PrimaryButtonStyleKey = "Theme.PrimaryButtonStyle";
    private const string ThemedControlStylesKey = "ThemedControlStyles";

    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";
    private const string SystemUsesLightThemeValue = "SystemUsesLightTheme";
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmCaptionColor = 35;
    private const int DwmTextColor = 36;
    private const int DwmColorDefault = unchecked((int)0xFFFFFFFF);

    public static readonly ThemePalette LightPalette = CreateLightPalette();
    public static readonly ThemePalette DarkPalette = CreateDarkPalette();

    private static readonly List<WeakReference<Window>> TrackedWindows = [];
    private static readonly List<WeakReference<Window>> TrackedPopovers = [];
    private static readonly List<WeakReference<ContextMenu>> TrackedMenus = [];
    private static Application? application;
    private static ResourceDictionary? themedStyles;
    private static bool initialized;

    public static event EventHandler? ThemeChanged;

    public static ThemePalette Current { get; private set; } = LightPalette;
    public static ThemePalette SystemMenuCurrent { get; private set; } = LightPalette;
    public static bool IsAppsDark => Current.IsDark;
    public static bool IsSystemDark => SystemMenuCurrent.IsDark;

    internal static bool ResolveDarkMode(int? registryValue, bool highContrast) =>
        !highContrast && registryValue == 0;

    internal static ThemePalette PaletteFor(bool dark, bool highContrast)
    {
        if (highContrast) return CreateHighContrastPalette();
        return dark ? DarkPalette : LightPalette;
    }

    internal static int ToColorRef(Color color) => color.R | (color.G << 8) | (color.B << 16);

    internal static bool ResolveHighContrastIsDark(Color windowColor) =>
        0.2126 * windowColor.R + 0.7152 * windowColor.G + 0.0722 * windowColor.B < 128.0;

    internal static WindowStartupLocation StartupLocationFor(Window? owner) =>
        owner is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;

    internal static double ContrastRatio(Color first, Color second)
    {
        var l1 = RelativeLuminance(first);
        var l2 = RelativeLuminance(second);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color color) =>
        0.2126 * LinearChannel(color.R) +
        0.7152 * LinearChannel(color.G) +
        0.0722 * LinearChannel(color.B);

    private static double LinearChannel(byte channel)
    {
        var s = channel / 255.0;
        return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    public static void Initialize(Application app)
    {
        application = app;
        themedStyles = app.Resources[ThemedControlStylesKey] as ResourceDictionary;
        if (!initialized)
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            initialized = true;
        }
        ApplySystemTheme();
    }

    public static void Shutdown()
    {
        if (initialized)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            initialized = false;
        }
        TrackedWindows.Clear();
        TrackedPopovers.Clear();
        TrackedMenus.Clear();
        application = null;
        themedStyles = null;
    }

    public static void AttachWindow(Window window)
    {
        window.SetResourceReference(Control.BackgroundProperty, WindowBackgroundKey);
        window.SetResourceReference(Control.ForegroundProperty, TextPrimaryKey);
        window.SourceInitialized += OnWindowSourceInitialized;
        window.Closed += OnWindowClosed;
        TrackedWindows.Add(new WeakReference<Window>(window));
        ApplyTitleBarIfCreated(window, Current.IsDark);
    }

    public static void AttachPopover(Window popover)
    {
        popover.Closed += OnPopoverClosed;
        TrackedPopovers.Add(new WeakReference<Window>(popover));
        WritePalette(popover.Resources, SystemMenuCurrent);
    }

    public static void AttachContextMenu(ContextMenu menu)
    {
        TrackedMenus.Add(new WeakReference<ContextMenu>(menu));
        ApplyMenuResources(menu, SystemMenuCurrent);
    }

    public static void ApplySystemTheme()
    {
        var highContrast = SystemParameters.HighContrast;
        var appsDark = ResolveDarkMode(ReadPersonalizeDword(AppsUseLightThemeValue), highContrast);
        var systemDark = ResolveDarkMode(ReadPersonalizeDword(SystemUsesLightThemeValue), highContrast);

        Current = PaletteFor(appsDark, highContrast);
        SystemMenuCurrent = PaletteFor(systemDark, highContrast);

        if (application is { } app)
        {
            SyncThemedControlStyles(app.Resources, !highContrast);
            WritePalette(app.Resources, Current);
        }

        RefreshTrackedWindows(Current.IsDark);
        RefreshTrackedPopovers(SystemMenuCurrent);
        RefreshTrackedMenus(SystemMenuCurrent);
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    private static void SyncThemedControlStyles(ResourceDictionary resources, bool enable)
    {
        if (themedStyles is null) return;
        var present = resources.MergedDictionaries.Contains(themedStyles);
        if (enable && !present)
            resources.MergedDictionaries.Add(themedStyles);
        else if (!enable && present)
            resources.MergedDictionaries.Remove(themedStyles);
    }

    private static void WritePalette(ResourceDictionary resources, ThemePalette palette)
    {
        resources[WindowBackgroundKey] = palette.WindowBackground;
        resources[SidebarBackgroundKey] = palette.SidebarBackground;
        resources[CardKey] = palette.Card;
        resources[SurfaceSubtleKey] = palette.SurfaceSubtle;
        resources[ControlBackgroundKey] = palette.ControlBackground;
        resources[ControlHoverKey] = palette.ControlHover;
        resources[ControlPressedKey] = palette.ControlPressed;
        resources[ControlDisabledBackgroundKey] = palette.ControlDisabledBackground;
        resources[ControlDisabledTextKey] = palette.ControlDisabledText;
        resources[BorderKey] = palette.Border;
        resources[BorderStrongKey] = palette.BorderStrong;
        resources[TextPrimaryKey] = palette.TextPrimary;
        resources[TextSecondaryKey] = palette.TextSecondary;
        resources[AccentKey] = palette.Accent;
        resources[AccentHoverKey] = palette.AccentHover;
        resources[AccentPressedKey] = palette.AccentPressed;
        resources[AccentBorderKey] = palette.AccentBorder;
        resources[AccentForegroundKey] = palette.AccentForeground;
        resources[LinkBrushKey] = palette.LinkText;
        resources[SelectionBackgroundKey] = palette.SelectionBackground;
        resources[SelectionBorderKey] = palette.SelectionBorder;
        resources[SelectionTextKey] = palette.SelectionText;
        resources[CheckMarkKey] = palette.CheckMark;
        resources[MenuBackgroundKey] = palette.MenuBackground;
        resources[MenuHoverKey] = palette.MenuHover;
        resources[MenuBorderKey] = palette.MenuBorder;
        resources[MenuSeparatorKey] = palette.MenuSeparator;
        resources[MenuTextKey] = palette.MenuText;
        resources[MenuTextMutedKey] = palette.MenuTextMuted;
        resources[ScrollThumbKey] = palette.ScrollThumb;
        resources[ScrollThumbHoverKey] = palette.ScrollThumbHover;
        resources[SliderTrackKey] = palette.SliderTrack;
        resources[FocusRingKey] = palette.FocusRing;
    }

    private static void ApplyMenuResources(ContextMenu menu, ThemePalette palette)
    {
        menu.Resources[MenuBackgroundKey] = palette.MenuBackground;
        menu.Resources[MenuHoverKey] = palette.MenuHover;
        menu.Resources[MenuBorderKey] = palette.MenuBorder;
        menu.Resources[MenuSeparatorKey] = palette.MenuSeparator;
        menu.Resources[MenuTextKey] = palette.MenuText;
        menu.Resources[MenuTextMutedKey] = palette.MenuTextMuted;
        menu.Resources[ControlDisabledTextKey] = palette.ControlDisabledText;
        menu.Resources[LinkBrushKey] = palette.LinkText;
        menu.Resources[ScrollThumbKey] = palette.ScrollThumb;
        menu.Resources[ScrollThumbHoverKey] = palette.ScrollThumbHover;
    }

    private static void RefreshTrackedWindows(bool dark)
    {
        for (var i = TrackedWindows.Count - 1; i >= 0; i--)
        {
            if (TrackedWindows[i].TryGetTarget(out var window))
                ApplyTitleBarIfCreated(window, dark);
            else
                TrackedWindows.RemoveAt(i);
        }
    }

    private static void RefreshTrackedPopovers(ThemePalette palette)
    {
        for (var i = TrackedPopovers.Count - 1; i >= 0; i--)
        {
            if (TrackedPopovers[i].TryGetTarget(out var popover))
                WritePalette(popover.Resources, palette);
            else
                TrackedPopovers.RemoveAt(i);
        }
    }

    private static void RefreshTrackedMenus(ThemePalette palette)
    {
        for (var i = TrackedMenus.Count - 1; i >= 0; i--)
        {
            if (TrackedMenus[i].TryGetTarget(out var menu))
                ApplyMenuResources(menu, palette);
            else
                TrackedMenus.RemoveAt(i);
        }
    }

    private static void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is Window window)
            ApplyTitleBarIfCreated(window, Current.IsDark);
    }

    private static void OnPopoverClosed(object? sender, EventArgs e)
    {
        if (sender is not Window popover) return;
        popover.Closed -= OnPopoverClosed;
        for (var i = TrackedPopovers.Count - 1; i >= 0; i--)
        {
            if (!TrackedPopovers[i].TryGetTarget(out var target) || ReferenceEquals(target, popover))
                TrackedPopovers.RemoveAt(i);
        }
    }

    private static void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is not Window window) return;
        window.SourceInitialized -= OnWindowSourceInitialized;
        window.Closed -= OnWindowClosed;
        for (var i = TrackedWindows.Count - 1; i >= 0; i--)
        {
            if (!TrackedWindows[i].TryGetTarget(out var target) || ReferenceEquals(target, window))
                TrackedWindows.RemoveAt(i);
        }
    }

    private static void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or
            UserPreferenceCategory.Accessibility or UserPreferenceCategory.VisualStyle))
            return;

        if (application?.Dispatcher is not { } dispatcher ||
            dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            return;

        if (dispatcher.CheckAccess())
            ApplySystemTheme();
        else
            _ = dispatcher.BeginInvoke(ApplySystemTheme);
    }

    private static int? ReadPersonalizeDword(string valueName)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, writable: false);
            return key?.GetValue(valueName) is int value ? value : null;
        }
        catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static void ApplyTitleBarIfCreated(Window window, bool dark)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var enabled = dark ? 1 : 0;
        if (DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref enabled, sizeof(int)) != 0)
            _ = DwmSetWindowAttribute(handle, DwmUseImmersiveDarkModeBefore20H1, ref enabled, sizeof(int));

        var palette = Current;
        var captionColor = palette.IsHighContrast ? DwmColorDefault : ToColorRef(palette.WindowBackground.Color);
        var textColor = palette.IsHighContrast ? DwmColorDefault : ToColorRef(palette.TextPrimary.Color);
        _ = DwmSetWindowAttribute(handle, DwmCaptionColor, ref captionColor, sizeof(int));
        _ = DwmSetWindowAttribute(handle, DwmTextColor, ref textColor, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private static SolidColorBrush FreezeBrush(byte r, byte g, byte b) =>
        FreezeBrush(Color.FromRgb(r, g, b));

    private static SolidColorBrush FreezeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FreezePen(Brush brush, double thickness, bool roundCaps = false)
    {
        var pen = new Pen(brush, thickness);
        if (roundCaps)
        {
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
        }
        pen.Freeze();
        return pen;
    }

    private static ThemePalette CreateLightPalette()
    {
        var windBorder = FreezeBrush(196, 205, 217);
        var windAccent = FreezeBrush(29, 105, 179);
        var focusRing = FreezeBrush(29, 105, 179);
        return new ThemePalette(
            IsDark: false,
            IsHighContrast: false,
            WindowBackground: FreezeBrush(244, 247, 251),
            SidebarBackground: FreezeBrush(233, 240, 248),
            Card: FreezeBrush(255, 255, 255),
            SurfaceSubtle: FreezeBrush(249, 249, 249),
            ControlBackground: FreezeBrush(251, 251, 251),
            ControlHover: FreezeBrush(238, 240, 243),
            ControlPressed: FreezeBrush(226, 229, 234),
            ControlDisabledBackground: FreezeBrush(240, 240, 240),
            ControlDisabledText: FreezeBrush(138, 138, 138),
            Border: FreezeBrush(211, 222, 234),
            BorderStrong: FreezeBrush(180, 180, 180),
            TextPrimary: FreezeBrush(24, 41, 63),
            TextSecondary: FreezeBrush(75, 91, 112),
            Accent: FreezeBrush(29, 105, 179),
            AccentHover: FreezeBrush(24, 90, 155),
            AccentPressed: FreezeBrush(19, 74, 128),
            AccentBorder: FreezeBrush(22, 82, 140),
            AccentForeground: FreezeBrush(255, 255, 255),
            LinkText: FreezeBrush(15, 93, 168),
            SelectionBackground: FreezeBrush(220, 235, 250),
            SelectionBorder: FreezeBrush(29, 105, 179),
            SelectionText: FreezeBrush(26, 26, 26),
            CheckMark: FreezeBrush(255, 255, 255),
            MenuBackground: FreezeBrush(249, 249, 249),
            MenuHover: FreezeBrush(234, 234, 234),
            MenuBorder: FreezeBrush(207, 207, 207),
            MenuSeparator: FreezeBrush(220, 220, 220),
            MenuText: FreezeBrush(26, 26, 26),
            MenuTextMuted: FreezeBrush(89, 89, 89),
            ScrollThumb: FreezeBrush(189, 189, 189),
            ScrollThumbHover: FreezeBrush(145, 145, 145),
            SliderTrack: FreezeBrush(200, 200, 200),
            WindPadBackground: FreezeBrush(255, 255, 255),
            WindPadDot: FreezeBrush(168, 179, 194),
            WindPadBorder: windBorder,
            WindPadAccent: windAccent,
            FocusRing: focusRing,
            WindPadBorderPen: FreezePen(windBorder, 1),
            WindPadAccentPen: FreezePen(windAccent, 4, roundCaps: true),
            FocusRingPen: FreezePen(focusRing, 1.5));
    }

    private static ThemePalette CreateDarkPalette()
    {
        var windBorder = FreezeBrush(68, 76, 87);
        var windAccent = FreezeBrush(108, 180, 245);
        var focusRing = FreezeBrush(108, 180, 245);
        return new ThemePalette(
            IsDark: true,
            IsHighContrast: false,
            WindowBackground: FreezeBrush(20, 28, 41),
            SidebarBackground: FreezeBrush(15, 22, 34),
            Card: FreezeBrush(29, 41, 58),
            SurfaceSubtle: FreezeBrush(25, 35, 50),
            ControlBackground: FreezeBrush(31, 43, 60),
            ControlHover: FreezeBrush(42, 59, 80),
            ControlPressed: FreezeBrush(26, 38, 52),
            ControlDisabledBackground: FreezeBrush(37, 37, 37),
            ControlDisabledText: FreezeBrush(122, 122, 122),
            Border: FreezeBrush(52, 68, 89),
            BorderStrong: FreezeBrush(84, 84, 84),
            TextPrimary: FreezeBrush(242, 242, 242),
            TextSecondary: FreezeBrush(184, 184, 184),
            Accent: FreezeBrush(108, 180, 245),
            AccentHover: FreezeBrush(130, 194, 250),
            AccentPressed: FreezeBrush(87, 164, 234),
            AccentBorder: FreezeBrush(90, 166, 236),
            AccentForeground: FreezeBrush(15, 23, 32),
            LinkText: FreezeBrush(120, 189, 248),
            SelectionBackground: FreezeBrush(31, 58, 86),
            SelectionBorder: FreezeBrush(108, 180, 245),
            SelectionText: FreezeBrush(242, 242, 242),
            CheckMark: FreezeBrush(15, 23, 32),
            MenuBackground: FreezeBrush(44, 44, 44),
            MenuHover: FreezeBrush(58, 58, 58),
            MenuBorder: FreezeBrush(70, 70, 70),
            MenuSeparator: FreezeBrush(62, 62, 62),
            MenuText: FreezeBrush(242, 242, 242),
            MenuTextMuted: FreezeBrush(184, 184, 184),
            ScrollThumb: FreezeBrush(92, 92, 92),
            ScrollThumbHover: FreezeBrush(124, 124, 124),
            SliderTrack: FreezeBrush(78, 78, 78),
            WindPadBackground: FreezeBrush(43, 43, 43),
            WindPadDot: FreezeBrush(91, 107, 128),
            WindPadBorder: windBorder,
            WindPadAccent: windAccent,
            FocusRing: focusRing,
            WindPadBorderPen: FreezePen(windBorder, 1),
            WindPadAccentPen: FreezePen(windAccent, 4, roundCaps: true),
            FocusRingPen: FreezePen(focusRing, 1.5));
    }

    private static ThemePalette CreateHighContrastPalette()
    {
        var windBorder = FreezeBrush(SystemColors.ControlDarkColor);
        var windAccent = FreezeBrush(SystemColors.HighlightColor);
        var focusRing = FreezeBrush(SystemColors.HighlightColor);
        return new ThemePalette(
            IsDark: ResolveHighContrastIsDark(SystemColors.WindowColor),
            IsHighContrast: true,
            WindowBackground: FreezeBrush(SystemColors.WindowColor),
            SidebarBackground: FreezeBrush(SystemColors.ControlColor),
            Card: FreezeBrush(SystemColors.WindowColor),
            SurfaceSubtle: FreezeBrush(SystemColors.WindowColor),
            ControlBackground: FreezeBrush(SystemColors.ControlColor),
            ControlHover: FreezeBrush(SystemColors.HighlightColor),
            ControlPressed: FreezeBrush(SystemColors.HighlightColor),
            ControlDisabledBackground: FreezeBrush(SystemColors.ControlColor),
            ControlDisabledText: FreezeBrush(SystemColors.GrayTextColor),
            Border: FreezeBrush(SystemColors.WindowTextColor),
            BorderStrong: FreezeBrush(SystemColors.WindowTextColor),
            TextPrimary: FreezeBrush(SystemColors.WindowTextColor),
            TextSecondary: FreezeBrush(SystemColors.WindowTextColor),
            Accent: FreezeBrush(SystemColors.HighlightColor),
            AccentHover: FreezeBrush(SystemColors.HighlightColor),
            AccentPressed: FreezeBrush(SystemColors.HighlightColor),
            AccentBorder: FreezeBrush(SystemColors.HighlightTextColor),
            AccentForeground: FreezeBrush(SystemColors.HighlightTextColor),
            LinkText: FreezeBrush(SystemColors.HotTrackColor),
            SelectionBackground: FreezeBrush(SystemColors.HighlightColor),
            SelectionBorder: FreezeBrush(SystemColors.HighlightTextColor),
            SelectionText: FreezeBrush(SystemColors.HighlightTextColor),
            CheckMark: FreezeBrush(SystemColors.HighlightTextColor),
            MenuBackground: FreezeBrush(SystemColors.MenuColor),
            MenuHover: FreezeBrush(SystemColors.HighlightColor),
            MenuBorder: FreezeBrush(SystemColors.WindowTextColor),
            MenuSeparator: FreezeBrush(SystemColors.GrayTextColor),
            MenuText: FreezeBrush(SystemColors.MenuTextColor),
            MenuTextMuted: FreezeBrush(SystemColors.GrayTextColor),
            ScrollThumb: FreezeBrush(SystemColors.ControlDarkColor),
            ScrollThumbHover: FreezeBrush(SystemColors.HighlightColor),
            SliderTrack: FreezeBrush(SystemColors.ControlDarkColor),
            WindPadBackground: FreezeBrush(SystemColors.ControlColor),
            WindPadDot: FreezeBrush(SystemColors.ControlDarkColor),
            WindPadBorder: windBorder,
            WindPadAccent: windAccent,
            FocusRing: focusRing,
            WindPadBorderPen: FreezePen(windBorder, 1),
            WindPadAccentPen: FreezePen(windAccent, 4, roundCaps: true),
            FocusRingPen: FreezePen(focusRing, 1.5));
    }
}
