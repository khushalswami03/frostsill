using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Frostsill.Windows.Shell;

internal static class Interface
{
    public const string SnowflakePath = "M 12,2 L 12,22 M 3.34,7 L 20.66,17 M 20.66,7 L 3.34,17 M 9.5,4.5 L 12,7 L 14.5,4.5 M 9.5,19.5 L 12,17 L 14.5,19.5 M 4.8,10.3 L 7.6,9.5 L 6.8,6.7 M 19.2,13.7 L 16.4,14.5 L 17.2,17.3 M 6.8,17.3 L 7.6,14.5 L 4.8,13.7 M 17.2,6.7 L 16.4,9.5 L 19.2,10.3";
    public const string PhotoPath = "M 3,6 C 3,4.9 3.9,4 5,4 L 19,4 C 20.1,4 21,4.9 21,6 L 21,18 C 21,19.1 20.1,20 19,20 L 5,20 C 3.9,20 3,19.1 3,18 Z M 3.5,16.5 L 8.5,11.5 L 13,16 L 16,13 L 20.5,17.5 M 9,8.5 A 1.5,1.5 0 1 0 9,8.51";
    public const string TreePath = "M 12,2.5 L 6.5,10 L 9.2,10 L 5,16.5 L 19,16.5 L 14.8,10 L 17.5,10 Z M 12,16.5 L 12,21.5 M 8.5,21.5 L 15.5,21.5";
    public const string BookPath = "M 4,5.5 C 6.5,4 9.5,4 12,5.8 C 14.5,4 17.5,4 20,5.5 L 20,18.5 C 17.5,17 14.5,17 12,18.8 C 9.5,17 6.5,17 4,18.5 Z M 12,5.8 L 12,18.8";
    public const string WindPath = "M 3,9 L 15,9 C 17,9 18,7.6 18,6.2 C 18,4.8 16.9,4 15.6,4 C 14.3,4 13.5,4.8 13.4,5.7 M 3,13 L 18.5,13 C 20.2,13 21.2,14.2 21.2,15.6 C 21.2,17 20.1,18 18.8,18 C 17.6,18 16.8,17.2 16.7,16.2 M 3,17 L 11.5,17";
    public const string TrayPath = "M 3,16 L 21,16 M 3,6 C 3,4.9 3.9,4 5,4 L 19,4 C 20.1,4 21,4.9 21,6 L 21,18 C 21,19.1 20.1,20 19,20 L 5,20 C 3.9,20 3,19.1 3,18 Z M 14,18 L 15.5,18 M 17.5,18 L 19,18";
    public const string CheckPath = "M 2,6.5 L 5.2,9.8 L 11,3";
    public const string SparklePath = "M 12,2 L 13.8,8.5 L 20,10.5 L 13.8,12.5 L 12,19 L 10.2,12.5 L 4,10.5 L 10.2,8.5 Z";
    public const string SettingsPath = "M 12,8.5 A 3.5,3.5 0 1 0 12,15.5 A 3.5,3.5 0 1 0 12,8.5 Z M 19.4,13.5 L 21,12 L 19.4,10.5 L 18.6,8.2 L 19.5,6 L 17.5,4.2 L 15.3,5.2 L 13.2,4.4 L 12,2.5 L 10.8,4.4 L 8.7,5.2 L 6.5,4.2 L 4.5,6 L 5.4,8.2 L 4.6,10.5 L 3,12 L 4.6,13.5 L 5.4,15.8 L 4.5,18 L 6.5,19.8 L 8.7,18.8 L 10.8,19.6 L 12,21.5 L 13.2,19.6 L 15.3,18.8 L 17.5,19.8 L 19.5,18 L 18.6,15.8 Z";
    public const string SpeakerPath = "M 4,9.5 L 8,9.5 L 13,5.5 L 13,18.5 L 8,14.5 L 4,14.5 Z M 16.5,9 C 17.8,10.2 17.8,13.8 16.5,15 M 19,6.5 C 21.5,9.2 21.5,14.8 19,17.5";
    public const string SpeakerMutedPath = "M 4,9.5 L 8,9.5 L 13,5.5 L 13,18.5 L 8,14.5 L 4,14.5 Z M 16.5,9.5 L 21,14.5 M 21,9.5 L 16.5,14.5";

    public static TextBlock Text(string text, double size = 14, bool heading = false) => new()
    {
        Text = text,
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        FontWeight = heading ? FontWeights.SemiBold : FontWeights.Normal,
        Margin = new Thickness(0, 0, 0, heading ? 9 : 6)
    };

    public static TextBlock Detail(string text)
    {
        var block = new TextBlock
        {
            Text = text,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        block.SetResourceReference(TextBlock.ForegroundProperty, AppTheme.TextSecondaryKey);
        return block;
    }

    public static FrameworkElement Icon(string pathData, string foregroundKey, double size = 16, double strokeThickness = 1.65)
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(pathData),
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 24,
            Height = 24
        };
        path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, foregroundKey);
        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = path,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    public static FrameworkElement Icon(string pathData, Brush stroke, double size = 16, double strokeThickness = 1.65)
    {
        var path = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(pathData),
            Stroke = stroke,
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 24,
            Height = 24
        };
        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = path,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    public static Button Button(string text, RoutedEventHandler? action = null, bool primary = false)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(13, 6, 13, 6),
            MinHeight = 31,
            Margin = new Thickness(0, 0, 8, 0)
        };
        if (primary)
            button.SetResourceReference(FrameworkElement.StyleProperty, AppTheme.PrimaryButtonStyleKey);
        if (action is not null) button.Click += action;
        return button;
    }

    public static Window Window(string title, double width, double height)
    {
        var window = new Window
        {
            Title = title,
            Width = width,
            Height = height,
            FontSize = 14,
            Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/Frostsill.ico")),
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        AppTheme.AttachWindow(window);
        return window;
    }

    internal static SolidColorBrush FreezeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    internal static LinearGradientBrush FreezeGradient(Color start, Color end, double angle)
    {
        var brush = new LinearGradientBrush(start, end, angle);
        brush.Freeze();
        return brush;
    }

    internal static RadialGradientBrush FreezeRadial(Color center, Color edge, double radius = 0.5)
    {
        var brush = new RadialGradientBrush
        {
            RadiusX = radius,
            RadiusY = radius,
            GradientStops = new GradientStopCollection
            {
                new(center, 0),
                new(edge, 1)
            }
        };
        brush.Freeze();
        return brush;
    }

    internal static Pen FreezePen(Brush brush, double thickness, bool roundCaps = false, DoubleCollection? dashes = null)
    {
        var pen = new Pen(brush, thickness);
        if (roundCaps)
        {
            pen.StartLineCap = PenLineCap.Round;
            pen.EndLineCap = PenLineCap.Round;
            pen.LineJoin = PenLineJoin.Round;
        }
        if (dashes is not null)
        {
            var dashStyle = new DashStyle(dashes, 0);
            dashStyle.Freeze();
            pen.DashStyle = dashStyle;
        }
        pen.Freeze();
        return pen;
    }

    internal static Geometry CreateCrescentGeometry(double radius, double offsetX, double offsetY)
    {
        var outer = new EllipseGeometry(new Point(0, 0), radius, radius);
        var cut = new EllipseGeometry(new Point(offsetX, offsetY), radius * 0.91, radius * 0.91);
        var crescent = new CombinedGeometry(GeometryCombineMode.Exclude, outer, cut);
        crescent.Freeze();
        return crescent;
    }
}
