using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Frostsill.Windows.Desktop;
using Frostsill.Windows.Toys;
using Tray = System.Windows.Forms;

namespace Frostsill.Windows.Shell;

internal sealed class TrayPopover : Window
{
    private readonly System.Drawing.Point anchor = Tray.Control.MousePosition;
    private bool closing;

    public TrayPopover(WeatherSettings settings, DesktopHost desktop, ToyEngine toys,
        Action onChanged, Action openWind, Action<string> openSection, Action quit)
    {
        Title = "Frostsill Controls";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        FontSize = 13;
        UseLayoutRounding = true;
        AppTheme.AttachPopover(this);
        SetResourceReference(ForegroundProperty, AppTheme.TextPrimaryKey);

        void Navigate(Action action)
        {
            Close();
            Dispatcher.BeginInvoke(action);
        }

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var controls = new WeatherPanel(settings, desktop, toys, onChanged, () => Navigate(openWind), compact: true);
        var scrollViewer = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = controls, Focusable = false, Padding = new Thickness(1)
        };
        Grid.SetRow(scrollViewer, 0);
        KeyboardNavigation.SetTabIndex(scrollViewer, 0);
        KeyboardNavigation.SetTabNavigation(scrollViewer, KeyboardNavigationMode.Local);
        layout.Children.Add(scrollViewer);

        var footer = new Grid { Margin = new Thickness(0, 11, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition());
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.7, GridUnitType.Star) });
        void AddLink(string label, string tooltip, int col, Action click)
        {
            var button = Interface.Button(label, (_, _) => click(), col == 0);
            button.Margin = new Thickness(col == 0 ? 0 : 6, 0, 0, 0);
            button.Padding = new Thickness(3, 4, 3, 4);
            button.ToolTip = tooltip;
            Grid.SetColumn(button, col);
            footer.Children.Add(button);
        }
        AddLink("Open Frostsill", "Open the full Frostsill window", 0, () => Navigate(() => openSection("Weather")));
        AddLink("Settings", "Open Frostsill settings", 1, () => Navigate(() => openSection("Settings")));
        AddLink("Quit", "Exit Frostsill", 2, quit);
        Grid.SetRow(footer, 1);
        KeyboardNavigation.SetTabIndex(footer, 1);
        KeyboardNavigation.SetTabNavigation(footer, KeyboardNavigationMode.Local);
        layout.Children.Add(footer);
        var card = new Border
        {
            CornerRadius = new CornerRadius(15), BorderThickness = new Thickness(1),
            Padding = new Thickness(13), Margin = new Thickness(4), Child = layout
        };
        card.SetResourceReference(Border.BackgroundProperty, AppTheme.WindowBackgroundKey);
        card.SetResourceReference(Border.BorderBrushProperty, AppTheme.BorderStrongKey);
        Content = card;

        SourceInitialized += (_, _) => PositionNearTray();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PositionNearTray);
        Closing += (_, _) => closing = true;
        KeyDown += (_, e) => { if (e.Key == Key.Escape && !closing) Close(); };
        Deactivated += (_, _) => { if (!closing && IsVisible) Close(); };
    }

    public void PositionNearTray()
    {
        if (closing || PresentationSource.FromVisual(this)?.CompositionTarget is not { } target) return;
        var area = Tray.Screen.FromPoint(anchor).WorkingArea;
        var transform = target.TransformFromDevice;
        var bottomRight = transform.Transform(new Point(area.Right, area.Bottom));
        var topLeft = transform.Transform(new Point(area.Left, area.Top));
        MaxWidth = Math.Max(1, bottomRight.X - topLeft.X - 16);
        MaxHeight = Math.Max(1, bottomRight.Y - topLeft.Y - 16);
        UpdateLayout();
        var width = ActualWidth > 0 ? ActualWidth : Math.Min(MaxWidth, Width);
        var height = ActualHeight > 0 ? ActualHeight : MaxHeight;
        Left = Math.Max(topLeft.X, bottomRight.X - width - 8);
        Top = Math.Max(topLeft.Y, bottomRight.Y - height - 8);
    }
}
