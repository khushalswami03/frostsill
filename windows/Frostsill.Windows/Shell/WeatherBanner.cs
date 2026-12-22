using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Frostsill.Core;
using Frostsill.Windows.Desktop;
using Vector2 = System.Numerics.Vector2;

namespace Frostsill.Windows.Shell;

internal sealed class WeatherBanner : FrameworkElement
{
    private static readonly Lazy<ImageBrush> Blue = new(() => Artwork("frozen-river"));
    private static readonly Lazy<ImageBrush> Gold = new(() => Artwork("sunrise-hills"));
    private static readonly Brush Shade = Interface.FreezeGradient(
        Color.FromArgb(210, 7, 21, 44), Color.FromArgb(12, 7, 21, 44), 0);
    private static readonly Brush Dim = Interface.FreezeBrush(Color.FromArgb(80, 10, 22, 38));
    private readonly DispatcherTimer clock = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly WeatherEngine weather = new();
    private WeatherEffect mode;
    private WeatherPreset intensity;
    private Vector2 wind;
    private bool running;
    private Window? owner;
    private RectangleGeometry? clip;
    private double elapsed;

    public WeatherBanner()
    {
        IsHitTestVisible = false;
        clock.Tick += (_, _) =>
        {
            if (!SystemParameters.ClientAreaAnimation) { clock.Stop(); return; }
            Step();
            InvalidateVisual();
            if (mode == WeatherEffect.Clear && weather.Particles.Count == 0) clock.Stop();
        };
        Loaded += (_, _) =>
        {
            owner = Window.GetWindow(this);
            if (owner != null) owner.StateChanged += VisibilityChanged;
            UpdateClock();
        };
        IsVisibleChanged += (_, _) => UpdateClock();
        Unloaded += (_, _) =>
        {
            clock.Stop();
            if (owner != null) owner.StateChanged -= VisibilityChanged;
            owner = null;
        };
        SizeChanged += (_, _) => { clip = null; Seed(); };
    }

    internal void SetWeather(WeatherEffect effect, WeatherPreset preset, Vector2 direction, bool enabled)
    {
        if (effect == mode && preset == intensity && wind == direction && enabled == running) return;
        var reset = effect != mode || preset != intensity || enabled != running;
        mode = effect;
        intensity = preset;
        wind = direction;
        running = enabled;
        if (reset) Seed();
        UpdateClock();
    }

    internal void Shake()
    {
        if (!running || !SystemParameters.ClientAreaAnimation) return;
        weather.TriggerSnowGlobe((float)ActualWidth, (float)ActualHeight);
        UpdateClock();
    }

    private void VisibilityChanged(object? sender, EventArgs args) => UpdateClock();
    private void UpdateClock()
    {
        clock.IsEnabled = running && IsLoaded && IsVisible && owner?.WindowState != WindowState.Minimized &&
            SystemParameters.ClientAreaAnimation && (mode != WeatherEffect.Clear || weather.Particles.Count > 0);
    }

    private void Seed()
    {
        weather.Clear();
        if (running && ActualWidth > 0 && ActualHeight > 0 && mode != WeatherEffect.Clear)
            for (int i = 0; i < 34; i++) Step();
        InvalidateVisual();
    }

    private void Step()
    {
        elapsed += 0.05;
        weather.Step(0.05f, (float)ActualWidth, (float)ActualHeight, wind, Array.Empty<Body>(),
            null, false, mode, intensity, false, false);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize);
        if (bounds.Width < 2 || bounds.Height < 2) return;
        clip ??= new RectangleGeometry(bounds, 13, 13);
        dc.PushClip(clip);
        var warm = mode is WeatherEffect.Petals or WeatherEffect.Leaves or WeatherEffect.Clear;
        dc.DrawRectangle(warm ? Gold.Value : Blue.Value, null, bounds);
        if (!running || mode is WeatherEffect.Storm or WeatherEffect.Meteors or WeatherEffect.Fireflies)
            dc.DrawRectangle(Dim, null, bounds);
        if (running)
            WeatherRenderer.RenderWeather(dc, weather, bounds.Width, bounds.Height, elapsed, !SystemParameters.ClientAreaAnimation);
        dc.DrawRectangle(Shade, null, bounds);
        dc.Pop();
    }

    private static ImageBrush Artwork(string name)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.UriSource = new Uri($"pack://application:,,,/Frostsill;component/Assets/{name}.jpg");
        image.DecodePixelWidth = 1280;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.EndInit();
        image.Freeze();
        // Keep the ridgeline and foreground pines in the crop on wide windows.
        var brush = new ImageBrush(image)
        {
            Stretch = Stretch.UniformToFill, ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = new Rect(0, 0.22, 1, 0.78)
        };
        brush.Freeze();
        return brush;
    }
}
