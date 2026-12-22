using Vector2 = System.Numerics.Vector2;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Frostsill.Core;

namespace Frostsill.Windows.Shell;

internal sealed class WindPad : FrameworkElement
{
    private const double Radius = 88;
    private static readonly DialVisuals LightDial = CreateDialVisuals(dark: false);
    private static readonly DialVisuals DarkDial = CreateDialVisuals(dark: true);

    private readonly Action<Vector2> change;
    private readonly Action commit;
    private readonly DispatcherTimer animation;
    private Vector2 current;
    private Vector shown;
    private Vector velocity;
    private Vector target;
    private bool dirty;

    public event Action<Vector2>? WindChanged;

    public WindPad(Vector2 wind, Action<Vector2> change, Action commit)
    {
        this.change = change;
        this.commit = commit;
        current = wind;
        shown = new Vector(wind.X, wind.Y);
        Width = Height = 208;
        Focusable = true;
        Cursor = Cursors.Cross;
        AutomationProperties.SetName(this, "Wind direction and strength. Use arrow keys to adjust, Home to clear.");
        animation = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        animation.Tick += (_, _) => Animate();
        Loaded += (_, _) =>
        {
            AppTheme.ThemeChanged += OnThemeChanged;
            InvalidateVisual();
        };
        Unloaded += (_, _) =>
        {
            AppTheme.ThemeChanged -= OnThemeChanged;
            animation.Stop();
            CommitIfDirty();
        };
    }

    internal static string DescribeWind(Vector2 wind, WeatherEffect effect = WeatherEffect.Snow)
    {
        var speed = Math.Clamp(wind.Length(), 0f, 1f);
        var pct = (int)Math.Round(speed * 100);
        if (speed < 0.03f) return "Calm";
        var label = speed switch
        {
            < 0.30f => "Light breeze",
            < 0.60f => "Steady breeze",
            < 0.85f => "Brisk wind",
            _ => effect switch
            {
                WeatherEffect.Snow => "Snow squall",
                WeatherEffect.Rain or WeatherEffect.Storm => "Gale",
                _ => "Strong gust"
            }
        };
        var degrees = (Math.Atan2(wind.Y, wind.X) * 180.0 / Math.PI + 450.0) % 360.0;
        var direction = degrees switch
        {
            >= 337.5 or < 22.5 => "N",
            < 67.5 => "NE",
            < 112.5 => "E",
            < 157.5 => "SE",
            < 202.5 => "S",
            < 247.5 => "SW",
            < 292.5 => "W",
            _ => "NW"
        };
        return $"{label} · {pct}% {direction}";
    }

    private void OnThemeChanged(object? sender, EventArgs e) => InvalidateVisual();

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        Drag(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Drag(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        Drag(e.GetPosition(this));
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => CommitIfDirty();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var delta = e.Key switch
        {
            Key.Left => new Vector2(-0.08f, 0),
            Key.Right => new Vector2(0.08f, 0),
            Key.Up => new Vector2(0, -0.08f),
            Key.Down => new Vector2(0, 0.08f),
            _ => Vector2.Zero
        };
        if (delta == Vector2.Zero && e.Key != Key.Home) return;
        var value = e.Key == Key.Home ? Vector2.Zero : current + delta;
        Update(value, new Vector(value.X, value.Y));
        CommitIfDirty();
        e.Handled = true;
    }

    public void SyncWind(Vector2 value)
    {
        if (!float.IsFinite(value.LengthSquared())) value = Vector2.Zero;
        if (value.LengthSquared() > 1) value = Vector2.Normalize(value);
        if (IsMouseCaptured) return;
        if (Vector2.DistanceSquared(current, value) < 1e-6f) return;
        current = value;
        target = new Vector(value.X, value.Y);
        if (SystemParameters.ClientAreaAnimation && IsLoaded)
        {
            animation.Start();
        }
        else
        {
            shown = target;
            velocity = default;
            InvalidateVisual();
        }
    }

    private void CommitIfDirty()
    {
        if (!dirty) return;
        dirty = false;
        commit();
    }

    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    private void Drag(Point point)
    {
        var delta = (point - Center) / Radius;
        Update(new Vector2((float)delta.X, (float)delta.Y), delta);
    }

    private void Update(Vector2 value, Vector visual)
    {
        current = value.LengthSquared() <= 1 ? value : Vector2.Normalize(value);
        dirty = true;
        target = IsMouseCaptured && visual.Length > 1
            ? visual / visual.Length * (1 + Math.Min(0.07, (visual.Length - 1) * 0.11))
            : new Vector(current.X, current.Y);
        change(current);
        WindChanged?.Invoke(current);
        if (SystemParameters.ClientAreaAnimation)
        {
            animation.Start();
        }
        else
        {
            shown = target;
            InvalidateVisual();
        }
    }

    private void Animate()
    {
        if (!IsMouseCaptured) target = new Vector(current.X, current.Y);
        velocity = (velocity + (target - shown) * 0.26) * 0.66;
        shown += velocity;
        if ((target - shown).LengthSquared < 0.000025 && velocity.LengthSquared < 0.000025)
        {
            shown = target;
            animation.Stop();
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var palette = AppTheme.Current;
        var center = Center;

        if (palette.IsHighContrast)
        {
            dc.DrawEllipse(palette.WindPadBackground, palette.WindPadBorderPen, center, Radius, Radius);
            if (IsKeyboardFocused)
                dc.DrawEllipse(null, palette.FocusRingPen, center, Radius + 4, Radius + 4);
            dc.DrawEllipse(null, palette.WindPadBorderPen, center, Radius * 0.66, Radius * 0.66);
            dc.DrawEllipse(null, palette.WindPadBorderPen, center, Radius * 0.33, Radius * 0.33);
            for (int y = -3; y <= 3; y++)
            for (int x = -3; x <= 3; x++)
                if (x * x + y * y <= 11)
                    dc.DrawEllipse(palette.WindPadDot, null, center + new Vector(x * 23, y * 23), 1.6, 1.6);
            dc.DrawEllipse(palette.WindPadAccent, null, center, 5, 5);
            DrawArrow(dc, center, shown * (Radius - 8), palette.WindPadAccentPen);
            return;
        }

        var dial = palette.IsDark ? DarkDial : LightDial;
        dc.DrawEllipse(dial.OuterHalo, null, center, Radius + 6, Radius + 6);
        dc.DrawEllipse(dial.Face, palette.WindPadBorderPen, center, Radius, Radius);
        dc.DrawEllipse(null, dial.RingPen, center, Radius * 0.66, Radius * 0.66);
        dc.DrawEllipse(null, dial.RingPen, center, Radius * 0.33, Radius * 0.33);

        // Cardinal compass ticks around the rim
        for (int i = 0; i < 8; i++)
        {
            var angle = i * Math.PI / 4.0;
            var outer = Radius - 2;
            var inner = i % 2 == 0 ? Radius - 10 : Radius - 6;
            var dx = Math.Cos(angle);
            var dy = Math.Sin(angle);
            dc.DrawLine(i % 2 == 0 ? dial.CardinalTickPen : dial.MinorTickPen,
                new Point(center.X + dx * inner, center.Y + dy * inner),
                new Point(center.X + dx * outer, center.Y + dy * outer));
        }

        for (int y = -3; y <= 3; y++)
        for (int x = -3; x <= 3; x++)
            if (x * x + y * y is > 0 and <= 11)
                dc.DrawEllipse(dial.DotBrush, null, center + new Vector(x * 22, y * 22), 1.5, 1.5);

        if (IsKeyboardFocused)
            dc.DrawEllipse(null, palette.FocusRingPen, center, Radius + 4, Radius + 4);

        var shaft = shown * (Radius - 9);
        if (shaft.Length >= 4)
        {
            var tip = center + shaft;
            dc.DrawEllipse(dial.TipGlow, null, tip, 14, 14);
            DrawArrow(dc, center, shaft, dial.ArrowGlowPen);
            DrawArrow(dc, center, shaft, palette.WindPadAccentPen);
        }

        dc.DrawEllipse(palette.WindPadAccent, null, center, 6, 6);
        dc.DrawEllipse(palette.WindPadBackground, null, center, 2.4, 2.4);
    }

    internal static void DrawArrow(DrawingContext dc, Point center, Vector shaft, Pen pen)
    {
        if (shaft.Length < 4) return;
        if (!pen.IsFrozen)
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
        var direction = shaft / shaft.Length;
        var perpendicular = new Vector(-direction.Y, direction.X);
        var tip = center + shaft;
        var head = Math.Min(13, shaft.Length * 0.42);
        dc.DrawLine(pen, center, tip);
        dc.DrawLine(pen, tip, tip - direction * head + perpendicular * (head * 0.59));
        dc.DrawLine(pen, tip, tip - direction * head - perpendicular * (head * 0.59));
    }

    private sealed record DialVisuals(
        RadialGradientBrush Face,
        RadialGradientBrush OuterHalo,
        RadialGradientBrush TipGlow,
        SolidColorBrush DotBrush,
        Pen RingPen,
        Pen CardinalTickPen,
        Pen MinorTickPen,
        Pen ArrowGlowPen);

    private static DialVisuals CreateDialVisuals(bool dark)
    {
        var face = Interface.FreezeRadial(
            dark ? Color.FromRgb(49, 59, 74) : Color.FromRgb(255, 255, 255),
            dark ? Color.FromRgb(31, 37, 46) : Color.FromRgb(233, 240, 248),
            0.62);
        var halo = Interface.FreezeRadial(
            dark ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(24, 24, 52, 86),
            Color.FromArgb(0, 0, 0, 0),
            0.5);
        var tipGlow = Interface.FreezeRadial(
            dark ? Color.FromArgb(100, 108, 180, 245) : Color.FromArgb(65, 29, 105, 179),
            dark ? Color.FromArgb(0, 108, 180, 245) : Color.FromArgb(0, 29, 105, 179),
            0.5);
        var dots = Interface.FreezeBrush(dark ? Color.FromArgb(105, 154, 178, 206) : Color.FromArgb(120, 128, 150, 176));
        var ring = Interface.FreezePen(
            Interface.FreezeBrush(dark ? Color.FromArgb(52, 165, 195, 228) : Color.FromArgb(52, 50, 90, 134)),
            1,
            dashes: [3, 3]);
        var cardinal = Interface.FreezePen(
            Interface.FreezeBrush(dark ? Color.FromArgb(135, 180, 205, 232) : Color.FromArgb(145, 76, 108, 144)),
            1.4,
            roundCaps: true);
        var minor = Interface.FreezePen(
            Interface.FreezeBrush(dark ? Color.FromArgb(75, 160, 184, 212) : Color.FromArgb(85, 108, 134, 164)),
            1,
            roundCaps: true);
        var arrowGlow = Interface.FreezePen(
            Interface.FreezeBrush(dark ? Color.FromArgb(64, 108, 180, 245) : Color.FromArgb(46, 29, 105, 179)),
            8,
            roundCaps: true);
        return new DialVisuals(face, halo, tipGlow, dots, ring, cardinal, minor, arrowGlow);
    }
}
