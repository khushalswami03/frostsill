using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Frostsill.Windows.Shell;

internal static class WelcomeWindow
{
    public static readonly (string Title, string Detail)[] Pages =
    [
        ("Snow on your desktop",
            "Snow settles on open windows and the bottom taskbar. Move a window to carry or push the snow around."),
        ("Sweep snow and set the wind",
            "Sweep a pile with your pointer. Choose Shovel for a wider sweep. Drag the arrow on the wind dial in Weather (or open Wind from the tray) to set direction and strength."),
        ("Frostsill in the system tray",
            "Click the snowflake near the clock to open the controls. If it’s hidden, look under the up arrow. Choose Open Frostsill for weather, toys, wallpapers and decorations."),
        ("Over apps and toys",
            "Weather and toys can float over your open apps while clicks pass right through. Hold Ctrl+Alt anytime to catch, drag or toss toys, or to roll snow into a ball and throw it.")
    ];

    public static Window Create()
    {
        var window = Interface.Window("Welcome to Frostsill", 726, 362);
        window.ResizeMode = ResizeMode.NoResize;
        var dock = new DockPanel();
        var footer = new DockPanel { Margin = new Thickness(24, 13, 22, 14) };
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);
        var separator = new Separator { Margin = new Thickness(0) };
        DockPanel.SetDock(separator, Dock.Bottom);
        dock.Children.Add(separator);

        var grid = new Grid { Margin = new Thickness(24, 22, 26, 22) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(308) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        dock.Children.Add(grid);
        var preview = new Preview { Height = 204 };
        grid.Children.Add(preview);
        var copy = new StackPanel { Margin = new Thickness(26, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(copy, 1);
        grid.Children.Add(copy);

        var title = Interface.Text("", 24, true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        copy.Children.Add(title);
        var detail = Interface.Detail("");
        detail.LineHeight = 21;
        copy.Children.Add(detail);

        var skip = Interface.Button("Skip", (_, _) => window.Close());
        DockPanel.SetDock(skip, Dock.Left);
        footer.Children.Add(skip);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);

        var dots = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var dotIcons = new FrameworkElement[Pages.Length];
        for (int i = 0; i < Pages.Length; i++)
        {
            var flake = Interface.Icon(Interface.SnowflakePath, AppTheme.TextSecondaryKey, 10, 1.8);
            flake.Margin = new Thickness(4, 0, 4, 0);
            dotIcons[i] = flake;
            dots.Children.Add(flake);
        }
        footer.Children.Add(dots);

        int step = 0;
        var back = Interface.Button("Back");
        var next = Interface.Button("Continue", primary: true);
        back.Click += (_, _) => Show(--step);
        next.Click += (_, _) =>
        {
            if (step == Pages.Length - 1) window.Close();
            else Show(++step);
        };
        next.IsDefault = true;
        actions.Children.Add(back);
        actions.Children.Add(next);
        window.KeyDown += (_, eventArgs) => { if (eventArgs.Key == Key.Escape) window.Close(); };
        window.Content = dock;
        Show(0);
        return window;

        void Show(int index)
        {
            (title.Text, detail.Text) = Pages[index];
            preview.Step = index;
            preview.InvalidateVisual();
            AutomationProperties.SetName(dots, $"Step {index + 1} of {Pages.Length}");
            for (int i = 0; i < dotIcons.Length; i++)
            {
                var active = i == index;
                dotIcons[i].Width = active ? 13 : 9;
                dotIcons[i].Height = active ? 13 : 9;
                dotIcons[i].Opacity = active ? 1.0 : 0.4;
                if (dotIcons[i] is Viewbox { Child: System.Windows.Shapes.Path shape })
                    shape.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,
                        active ? AppTheme.AccentKey : AppTheme.TextSecondaryKey);
            }
            back.Visibility = index == 0 ? Visibility.Hidden : Visibility.Visible;
            next.Content = index == Pages.Length - 1 ? "Let it snow" : "Continue";
        }
    }

    private sealed class Preview : FrameworkElement
    {
        private sealed record PreviewVisuals(
            Brush Sky,
            Brush SkyRim,
            Pen SkyRimPen,
            Brush DistantRidge,
            Brush NearRidge,
            Brush CelestialGlow,
            Brush CelestialBody,
            Geometry? MoonCrescent,
            Brush SoftFlake,
            Brush DimFlake,
            Brush WindowShadow,
            Brush WindowBody,
            Brush WindowBar,
            Pen WindowBorderPen,
            Pen CaptionGlyphPen,
            Brush StartPaneBrush,
            Brush TrayMutedBrush,
            Brush SkeletonLine,
            Brush SnowFill,
            Pen SnowRimPen,
            Pen SnowShadowPen,
            Brush TaskbarFill,
            Pen TaskbarPen,
            Brush AppPill,
            Brush TrayAccent,
            Brush TrayInk,
            Brush FlyoutBody,
            Pen FlyoutPen,
            Brush CardSurface,
            Brush DialFace,
            Brush DialDots,
            Brush DialTipGlow,
            Brush WhiteText,
            Brush MutedText,
            Pen DialRingPen,
            Pen ArrowGlowPen,
            Pen ArrowPen,
            Pen TinyFlakePen,
            Brush CursorFill,
            Pen CursorStroke,
            Pen PassThroughPen,
            Brush BadgeFill,
            Pen BadgeBorderPen,
            Brush BadgeText,
            Brush ToyTreeBrush,
            Brush ToyTrunkBrush,
            Brush ToyBallBrush);

        private static readonly PreviewVisuals DarkVisuals = CreateDarkVisuals();
        private static readonly PreviewVisuals LightVisuals = CreateLightVisuals();
        private static readonly Typeface UiFont = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface RegularFont = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private static readonly Geometry SnowflakeGeo = FreezeGeometry(Interface.SnowflakePath);

        public Preview()
        {
            Loaded += (_, _) =>
            {
                AppTheme.ThemeChanged += OnThemeChanged;
                InvalidateVisual();
            };
            Unloaded += (_, _) => AppTheme.ThemeChanged -= OnThemeChanged;
        }

        private void OnThemeChanged(object? sender, EventArgs e) => InvalidateVisual();

        public int Step { get; set; }

        protected override void OnRender(DrawingContext dc)
        {
            var width = ActualWidth;
            var height = ActualHeight;
            if (width < 20 || height < 20) return;

            var visuals = AppTheme.Current.IsDark ? DarkVisuals : LightVisuals;
            var clip = new RectangleGeometry(new Rect(0, 0, width, height), 12, 12);
            dc.PushClip(clip);
            dc.DrawRectangle(visuals.Sky, null, new Rect(0, 0, width, height));
            DrawAtmosphere(dc, width, height, visuals);

            switch (Step)
            {
                case 0:
                    DrawDesktopStep(dc, width, height, visuals);
                    break;
                case 1:
                    DrawWindStep(dc, width, height, visuals);
                    break;
                case 2:
                    DrawTrayStep(dc, width, height, visuals);
                    break;
                default:
                    DrawOverAppsStep(dc, width, height, visuals);
                    break;
            }

            dc.Pop();
            dc.DrawRoundedRectangle(null, visuals.SkyRimPen, new Rect(0.5, 0.5, width - 1, height - 1), 12, 12);
        }

        private static void DrawAtmosphere(DrawingContext dc, double width, double height, PreviewVisuals v)
        {
            var celestialCenter = new Point(width - 42, 34);
            dc.DrawEllipse(v.CelestialGlow, null, celestialCenter, 22, 22);
            if (v.MoonCrescent is not null)
            {
                dc.PushTransform(new TranslateTransform(celestialCenter.X, celestialCenter.Y));
                dc.DrawGeometry(v.CelestialBody, null, v.MoonCrescent);
                dc.Pop();
            }
            else
            {
                dc.DrawEllipse(v.CelestialBody, null, celestialCenter, 10, 10);
            }

            for (int i = 0; i < 26; i++)
            {
                var x = 14 + (i * 73 + 17) % Math.Max(1, (int)(width - 28));
                var y = 10 + (i * 41 + i * i * 11) % Math.Max(1, (int)(height - 40));
                var large = i % 5 == 0;
                var r = large ? 3.8 : 2.1;
                dc.DrawEllipse(large ? v.SoftFlake : v.DimFlake, null, new Point(x, y), r, r);
            }

            var far = new StreamGeometry();
            using (var ctx = far.Open())
            {
                ctx.BeginFigure(new Point(0, height), true, true);
                ctx.LineTo(new Point(0, height * 0.72), false, false);
                ctx.BezierTo(new Point(width * 0.25, height * 0.58), new Point(width * 0.52, height * 0.80), new Point(width * 0.78, height * 0.62), false, false);
                ctx.BezierTo(new Point(width * 0.89, height * 0.56), new Point(width * 0.96, height * 0.66), new Point(width, height * 0.63), false, false);
                ctx.LineTo(new Point(width, height), false, false);
            }
            far.Freeze();
            dc.DrawGeometry(v.DistantRidge, null, far);

            var near = new StreamGeometry();
            using (var ctx = near.Open())
            {
                ctx.BeginFigure(new Point(0, height), true, true);
                ctx.LineTo(new Point(0, height * 0.82), false, false);
                ctx.BezierTo(new Point(width * 0.30, height * 0.71), new Point(width * 0.66, height * 0.89), new Point(width, height * 0.75), false, false);
                ctx.LineTo(new Point(width, height), false, false);
            }
            near.Freeze();
            dc.DrawGeometry(v.NearRidge, null, near);
        }

        private void DrawDesktopStep(DrawingContext dc, double width, double height, PreviewVisuals v)
        {
            DrawMockWindow(dc, new Rect(26, 48, 162, 98), snowHeight: 11, v);
            DrawMockWindow(dc, new Rect(122, 82, 156, 86), snowHeight: 10, v);

            DrawWindowsTaskbar(dc, width, height, 26, highlightTray: false, v);
            DrawSnowCap(dc, 6, height - 25, width * 0.25, 6, v);
            DrawSnowCap(dc, width * 0.68, height - 25, width * 0.24, 6, v);
        }

        private void DrawWindStep(DrawingContext dc, double width, double height, PreviewVisuals v)
        {
            var cardRect = new Rect((width - 156) / 2, 16, 156, height - 32);
            dc.DrawRoundedRectangle(v.WindowShadow, null, new Rect(cardRect.X + 4, cardRect.Y + 6, cardRect.Width, cardRect.Height), 12, 12);
            dc.DrawRoundedRectangle(v.CardSurface, v.FlyoutPen, cardRect, 12, 12);

            var title = Format("Wind", 11, v.WhiteText, UiFont);
            dc.DrawText(title, new Point(cardRect.X + (cardRect.Width - title.Width) / 2, cardRect.Y + 11));

            var center = new Point(cardRect.X + cardRect.Width / 2, cardRect.Y + cardRect.Height / 2 + 1);
            const double dialR = 52;
            dc.DrawEllipse(v.DialFace, v.WindowBorderPen, center, dialR, dialR);
            dc.DrawEllipse(null, v.DialRingPen, center, dialR * 0.62, dialR * 0.62);
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
                if (x * x + y * y is > 0 and < 7)
                    dc.DrawEllipse(v.DialDots, null, new Point(center.X + x * 16, center.Y + y * 16), 1.4, 1.4);

            var shaft = new Vector(29, -24);
            dc.DrawEllipse(v.DialTipGlow, null, center + shaft, 12, 12);
            WindPad.DrawArrow(dc, center, shaft, v.ArrowGlowPen);
            WindPad.DrawArrow(dc, center, shaft, v.ArrowPen);
            dc.DrawEllipse(v.TrayAccent, null, center, 4.5, 4.5);
            dc.DrawEllipse(v.CardSurface, null, center, 1.8, 1.8);

            var reading = Format("Brisk wind · 68% NE", 10, v.MutedText, RegularFont);
            dc.DrawText(reading, new Point(cardRect.X + (cardRect.Width - reading.Width) / 2, cardRect.Bottom - 23));
        }

        private void DrawTrayStep(DrawingContext dc, double width, double height, PreviewVisuals v)
        {
            DrawMockWindow(dc, new Rect(22, 46, 152, 92), snowHeight: 10, v);

            var menuRect = new Rect(width - 156, 30, 134, 132);
            dc.DrawRoundedRectangle(v.WindowShadow, null, new Rect(menuRect.X + 4, menuRect.Y + 6, menuRect.Width, menuRect.Height), 10, 10);
            dc.DrawRoundedRectangle(v.FlyoutBody, v.FlyoutPen, menuRect, 10, 10);

            var bannerRect = new Rect(menuRect.X + 8, menuRect.Y + 8, menuRect.Width - 16, 38);
            dc.PushClip(new RectangleGeometry(bannerRect, 6, 6));
            dc.DrawRectangle(v.Sky, null, bannerRect);
            dc.DrawEllipse(v.SoftFlake, null, new Point(bannerRect.X + 22, bannerRect.Y + 12), 2.4, 2.4);
            dc.DrawEllipse(v.SoftFlake, null, new Point(bannerRect.X + 68, bannerRect.Y + 16), 2.0, 2.0);
            dc.DrawEllipse(v.DimFlake, null, new Point(bannerRect.X + 94, bannerRect.Y + 10), 1.8, 1.8);
            DrawSnowCap(dc, bannerRect.X, bannerRect.Bottom - 2, bannerRect.Width, 9, v);
            dc.Pop();

            for (int i = 0; i < 4; i++)
            {
                var y = menuRect.Y + 58 + i * 17;
                dc.DrawEllipse(i == 0 ? v.TrayAccent : v.SkeletonLine, null, new Point(menuRect.X + 18, y + 3), 3.5, 3.5);
                var lineW = i switch { 0 => 66, 1 => 54, 2 => 72, _ => 46 };
                dc.DrawRoundedRectangle(i == 0 ? v.WhiteText : v.SkeletonLine, null, new Rect(menuRect.X + 28, y + 1, lineW, 4), 2, 2);
            }

            DrawWindowsTaskbar(dc, width, height, 28, highlightTray: true, v);
        }

        private void DrawOverAppsStep(DrawingContext dc, double width, double height, PreviewVisuals v)
        {
            // Active app window underneath
            var appRect = new Rect(24, 34, width - 48, height - 80);
            DrawMockWindow(dc, appRect, snowHeight: 8, v);

            // Drifting snow passing right over the app window
            dc.DrawEllipse(v.SoftFlake, null, new Point(appRect.X + 52, appRect.Y + 42), 3.2, 3.2);
            dc.DrawEllipse(v.SoftFlake, null, new Point(appRect.X + 118, appRect.Y + 62), 2.5, 2.5);
            dc.DrawEllipse(v.DimFlake, null, new Point(appRect.X + 182, appRect.Y + 38), 2.2, 2.2);
            dc.DrawEllipse(v.SoftFlake, null, new Point(appRect.X + 216, appRect.Y + 78), 2.9, 2.9);

            // Click-through dashed ring + pointer over the app window text
            var clickPoint = new Point(appRect.X + 86, appRect.Y + 62);
            dc.DrawEllipse(null, v.PassThroughPen, clickPoint, 11, 11);
            var arrow = new StreamGeometry();
            using (var ctx = arrow.Open())
            {
                ctx.BeginFigure(clickPoint, true, true);
                ctx.LineTo(new Point(clickPoint.X, clickPoint.Y + 15), true, false);
                ctx.LineTo(new Point(clickPoint.X + 4, clickPoint.Y + 11.5), true, false);
                ctx.LineTo(new Point(clickPoint.X + 9, clickPoint.Y + 13.5), true, false);
                ctx.LineTo(new Point(clickPoint.X + 10.5, clickPoint.Y + 11.5), true, false);
                ctx.LineTo(new Point(clickPoint.X + 5.5, clickPoint.Y + 9.5), true, false);
                ctx.LineTo(new Point(clickPoint.X + 10.5, clickPoint.Y + 8.5), true, false);
            }
            arrow.Freeze();
            dc.DrawGeometry(v.CursorFill, v.CursorStroke, arrow);

            // Small pine toy and snowball perched above the taskbar
            var baseLine = height - 28;
            var treeX = width - 66;
            dc.DrawRectangle(v.ToyTrunkBrush, null, new Rect(treeX - 3, baseLine - 8, 6, 8));
            var treeGeo = new StreamGeometry();
            using (var ctx = treeGeo.Open())
            {
                ctx.BeginFigure(new Point(treeX, baseLine - 46), true, true);
                ctx.LineTo(new Point(treeX - 13, baseLine - 27), true, false);
                ctx.LineTo(new Point(treeX - 6, baseLine - 27), true, false);
                ctx.LineTo(new Point(treeX - 18, baseLine - 8), true, false);
                ctx.LineTo(new Point(treeX + 18, baseLine - 8), true, false);
                ctx.LineTo(new Point(treeX + 6, baseLine - 27), true, false);
                ctx.LineTo(new Point(treeX + 13, baseLine - 27), true, false);
            }
            treeGeo.Freeze();
            dc.DrawGeometry(v.ToyTreeBrush, v.SnowRimPen, treeGeo);

            var ballCenter = new Point(treeX - 34, baseLine - 9);
            dc.DrawEllipse(v.ToyBallBrush, v.WindowBorderPen, ballCenter, 9, 9);

            // Ctrl+Alt play keycap badge floating above the toys
            var badgeText = Format("Ctrl+Alt · Play", 10, v.BadgeText, UiFont);
            var badgeRect = new Rect(appRect.Left + 14, appRect.Bottom - 30, badgeText.Width + 18, 22);
            dc.DrawRoundedRectangle(v.BadgeFill, v.BadgeBorderPen, badgeRect, 11, 11);
            dc.DrawText(badgeText, new Point(badgeRect.X + 9, badgeRect.Y + (badgeRect.Height - badgeText.Height) / 2));

            DrawWindowsTaskbar(dc, width, height, 28, highlightTray: false, v);
        }

        private void DrawWindowsTaskbar(DrawingContext dc, double width, double height, double barHeight, bool highlightTray, PreviewVisuals v)
        {
            var tbRect = new Rect(0, height - barHeight, width, barHeight);
            dc.DrawRectangle(v.TaskbarFill, null, tbRect);
            dc.DrawLine(v.TaskbarPen, new Point(0, tbRect.Top), new Point(width, tbRect.Top));

            var midY = tbRect.Top + barHeight / 2;
            var clusterLeft = highlightTray ? width / 2 - 58 : width / 2 - 48;
            const double pane = 4.2;
            const double paneGap = 1.4;
            var startTop = midY - pane - paneGap / 2;
            dc.DrawRectangle(v.StartPaneBrush, null, new Rect(clusterLeft, startTop, pane, pane));
            dc.DrawRectangle(v.StartPaneBrush, null, new Rect(clusterLeft + pane + paneGap, startTop, pane, pane));
            dc.DrawRectangle(v.StartPaneBrush, null, new Rect(clusterLeft, startTop + pane + paneGap, pane, pane));
            dc.DrawRectangle(v.StartPaneBrush, null, new Rect(clusterLeft + pane + paneGap, startTop + pane + paneGap, pane, pane));

            var searchX = clusterLeft + 15;
            dc.DrawRoundedRectangle(v.SkeletonLine, null, new Rect(searchX, midY - 5, 28, 10), 5, 5);

            var appsX = searchX + 34;
            for (int i = 0; i < 3; i++)
            {
                var x = appsX + i * 15;
                dc.DrawRoundedRectangle(v.AppPill, null, new Rect(x, midY - 5, 10, 10), 2.5, 2.5);
                if (i == 0)
                    dc.DrawRoundedRectangle(v.StartPaneBrush, null, new Rect(x + 2.5, tbRect.Bottom - 3.5, 5, 1.8), 0.9, 0.9);
            }

            var clock = Format("9:41", 9.5, v.WhiteText, RegularFont);
            var clockX = width - clock.Width - 10;
            dc.DrawText(clock, new Point(clockX, midY - clock.Height / 2));

            if (highlightTray)
            {
                var badgeRect = new Rect(clockX - 28, tbRect.Top + (barHeight - 20) / 2, 22, 20);
                dc.DrawRoundedRectangle(v.TrayAccent, null, badgeRect, 5, 5);
                dc.PushTransform(new TranslateTransform(badgeRect.X + 5, badgeRect.Y + 4));
                dc.PushTransform(new ScaleTransform(0.5, 0.5));
                dc.DrawGeometry(null, v.TinyFlakePen, SnowflakeGeo);
                dc.Pop();
                dc.Pop();
            }
            else
            {
                dc.DrawEllipse(v.TrayMutedBrush, null, new Point(clockX - 10, midY), 1.6, 1.6);
                dc.DrawEllipse(v.TrayMutedBrush, null, new Point(clockX - 18, midY), 1.6, 1.6);
            }
        }

        private static void DrawMockWindow(DrawingContext dc, Rect rect, double snowHeight, PreviewVisuals v)
        {
            dc.DrawRoundedRectangle(v.WindowShadow, null, new Rect(rect.X + 4, rect.Y + 6, rect.Width, rect.Height), 8, 8);
            dc.DrawRoundedRectangle(v.WindowBody, v.WindowBorderPen, rect, 8, 8);
            var bar = new Rect(rect.X + 1, rect.Y + 1, rect.Width - 2, 19);
            dc.PushClip(new RectangleGeometry(rect, 8, 8));
            dc.DrawRectangle(v.WindowBar, null, bar);
            dc.Pop();

            var glyphY = rect.Top + 10.5;
            dc.DrawLine(v.CaptionGlyphPen, new Point(rect.Right - 42, glyphY), new Point(rect.Right - 35.5, glyphY));
            dc.DrawRectangle(null, v.CaptionGlyphPen, new Rect(rect.Right - 29, rect.Top + 7.5, 6.2, 6.0));
            dc.DrawLine(v.CaptionGlyphPen, new Point(rect.Right - 15.5, rect.Top + 7.5), new Point(rect.Right - 9.5, rect.Top + 13.5));
            dc.DrawLine(v.CaptionGlyphPen, new Point(rect.Right - 9.5, rect.Top + 7.5), new Point(rect.Right - 15.5, rect.Top + 13.5));

            double[] widths = [0.64, 0.80, 0.48, 0.72];
            for (int i = 0; i < widths.Length; i++)
            {
                var y = rect.Top + 31 + i * 13;
                if (y + 5 > rect.Bottom - 8) break;
                dc.DrawRoundedRectangle(v.SkeletonLine, null, new Rect(rect.Left + 12, y, (rect.Width - 24) * widths[i], 4.5), 2, 2);
            }

            DrawSnowCap(dc, rect.Left + 2, rect.Top + 1, rect.Width - 4, snowHeight, v);
        }

        private static void DrawSnowCap(DrawingContext dc, double left, double baseY, double width, double height, PreviewVisuals v)
        {
            var body = new StreamGeometry();
            using (var ctx = body.Open())
            {
                ctx.BeginFigure(new Point(left, baseY), true, true);
                ctx.BezierTo(
                    new Point(left + width * 0.06, baseY - height * 0.88),
                    new Point(left + width * 0.18, baseY - height * 0.42),
                    new Point(left + width * 0.28, baseY - height * 0.86), false, false);
                ctx.BezierTo(
                    new Point(left + width * 0.42, baseY - height * 1.18),
                    new Point(left + width * 0.56, baseY - height * 0.45),
                    new Point(left + width * 0.72, baseY - height * 0.92), false, false);
                ctx.BezierTo(
                    new Point(left + width * 0.86, baseY - height * 1.10),
                    new Point(left + width * 0.95, baseY - height * 0.65),
                    new Point(left + width, baseY), false, false);
            }
            body.Freeze();
            dc.DrawLine(v.SnowShadowPen, new Point(left + 2, baseY + 1), new Point(left + width - 2, baseY + 1));
            dc.DrawGeometry(v.SnowFill, null, body);

            var crest = new StreamGeometry();
            using (var ctx = crest.Open())
            {
                ctx.BeginFigure(new Point(left + width * 0.04, baseY - height * 0.46), false, false);
                ctx.BezierTo(
                    new Point(left + width * 0.12, baseY - height * 0.75),
                    new Point(left + width * 0.20, baseY - height * 0.50),
                    new Point(left + width * 0.28, baseY - height * 0.82), true, false);
                ctx.BezierTo(
                    new Point(left + width * 0.42, baseY - height * 1.12),
                    new Point(left + width * 0.56, baseY - height * 0.48),
                    new Point(left + width * 0.72, baseY - height * 0.88), true, false);
            }
            crest.Freeze();
            dc.DrawGeometry(null, v.SnowRimPen, crest);
        }

        private FormattedText Format(string text, double size, Brush brush, Typeface typeface) =>
            new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, size, brush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);

        private static PreviewVisuals CreateDarkVisuals()
        {
            var skyRim = Interface.FreezeBrush(Color.FromArgb(62, 200, 224, 248));
            var windowBorder = Interface.FreezeBrush(Color.FromArgb(95, 190, 214, 242));
            var trayAccent = Interface.FreezeBrush(Color.FromRgb(108, 180, 245));
            var trayInk = Interface.FreezeBrush(Color.FromRgb(15, 23, 32));
            return new PreviewVisuals(
                Sky: Interface.FreezeGradient(Color.FromRgb(12, 26, 48), Color.FromRgb(56, 88, 122), 88),
                SkyRim: skyRim,
                SkyRimPen: Interface.FreezePen(skyRim, 1),
                DistantRidge: Interface.FreezeBrush(Color.FromArgb(120, 22, 42, 68)),
                NearRidge: Interface.FreezeBrush(Color.FromArgb(165, 16, 30, 50)),
                CelestialGlow: Interface.FreezeRadial(Color.FromArgb(80, 214, 232, 255), Color.FromArgb(0, 214, 232, 255), 0.5),
                CelestialBody: Interface.FreezeBrush(Color.FromRgb(235, 242, 252)),
                MoonCrescent: Interface.CreateCrescentGeometry(9, 4, -2.5),
                SoftFlake: Interface.FreezeRadial(Color.FromArgb(245, 255, 255, 255), Color.FromArgb(0, 220, 238, 255), 0.5),
                DimFlake: Interface.FreezeRadial(Color.FromArgb(145, 235, 244, 255), Color.FromArgb(0, 210, 228, 250), 0.5),
                WindowShadow: Interface.FreezeBrush(Color.FromArgb(95, 4, 10, 20)),
                WindowBody: Interface.FreezeBrush(Color.FromRgb(30, 37, 48)),
                WindowBar: Interface.FreezeBrush(Color.FromRgb(40, 49, 62)),
                WindowBorderPen: Interface.FreezePen(windowBorder, 1),
                CaptionGlyphPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(190, 220, 232, 248)), 1.0, roundCaps: true),
                StartPaneBrush: trayAccent,
                TrayMutedBrush: Interface.FreezeBrush(Color.FromArgb(165, 196, 214, 238)),
                SkeletonLine: Interface.FreezeBrush(Color.FromArgb(52, 214, 228, 248)),
                SnowFill: CreateSnowGradient(),
                SnowRimPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(235, 255, 255, 255)), 1.1, roundCaps: true),
                SnowShadowPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(65, 8, 18, 34)), 2.2, roundCaps: true),
                TaskbarFill: Interface.FreezeBrush(Color.FromArgb(230, 16, 22, 32)),
                TaskbarPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(60, 180, 205, 235)), 1),
                AppPill: Interface.FreezeBrush(Color.FromArgb(135, 130, 160, 196)),
                TrayAccent: trayAccent,
                TrayInk: trayInk,
                FlyoutBody: Interface.FreezeBrush(Color.FromRgb(35, 41, 50)),
                FlyoutPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(110, 190, 214, 240)), 1),
                CardSurface: Interface.FreezeBrush(Color.FromRgb(33, 41, 52)),
                DialFace: Interface.FreezeRadial(Color.FromRgb(50, 62, 78), Color.FromRgb(27, 34, 44), 0.6),
                DialDots: Interface.FreezeBrush(Color.FromArgb(110, 164, 188, 216)),
                DialTipGlow: Interface.FreezeRadial(Color.FromArgb(115, 108, 180, 245), Color.FromArgb(0, 108, 180, 245), 0.5),
                WhiteText: Interface.FreezeBrush(Color.FromRgb(236, 242, 250)),
                MutedText: Interface.FreezeBrush(Color.FromArgb(190, 198, 214, 234)),
                DialRingPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(62, 165, 195, 228)), 1, dashes: [3, 3]),
                ArrowGlowPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(68, 108, 180, 245)), 8, roundCaps: true),
                ArrowPen: Interface.FreezePen(trayAccent, 3.6, roundCaps: true),
                TinyFlakePen: Interface.FreezePen(trayInk, 1.2, roundCaps: true),
                CursorFill: Interface.FreezeBrush(Color.FromRgb(245, 249, 255)),
                CursorStroke: Interface.FreezePen(Interface.FreezeBrush(Color.FromRgb(15, 23, 32)), 1.0, roundCaps: true),
                PassThroughPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(170, 108, 180, 245)), 1.4, dashes: [2.5, 2.5]),
                BadgeFill: Interface.FreezeBrush(Color.FromArgb(228, 22, 34, 52)),
                BadgeBorderPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(180, 108, 180, 245)), 1.0),
                BadgeText: Interface.FreezeBrush(Color.FromRgb(232, 242, 255)),
                ToyTreeBrush: Interface.FreezeBrush(Color.FromRgb(56, 128, 96)),
                ToyTrunkBrush: Interface.FreezeBrush(Color.FromRgb(112, 74, 48)),
                ToyBallBrush: CreateSnowGradient());
        }

        private static PreviewVisuals CreateLightVisuals()
        {
            var skyRim = Interface.FreezeBrush(Color.FromArgb(110, 160, 188, 220));
            var windowBorder = Interface.FreezeBrush(Color.FromArgb(145, 162, 184, 208));
            var trayAccent = Interface.FreezeBrush(Color.FromRgb(29, 105, 179));
            var trayInk = Interface.FreezeBrush(Color.FromRgb(255, 255, 255));
            return new PreviewVisuals(
                Sky: Interface.FreezeGradient(Color.FromRgb(142, 188, 232), Color.FromRgb(218, 234, 249), 88),
                SkyRim: skyRim,
                SkyRimPen: Interface.FreezePen(skyRim, 1),
                DistantRidge: Interface.FreezeBrush(Color.FromArgb(150, 178, 204, 230)),
                NearRidge: Interface.FreezeBrush(Color.FromArgb(215, 226, 238, 250)),
                CelestialGlow: Interface.FreezeRadial(Color.FromArgb(140, 255, 248, 224), Color.FromArgb(0, 255, 248, 224), 0.5),
                CelestialBody: Interface.FreezeBrush(Color.FromRgb(255, 244, 204)),
                MoonCrescent: null,
                SoftFlake: Interface.FreezeRadial(Color.FromArgb(245, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 0.5),
                DimFlake: Interface.FreezeRadial(Color.FromArgb(170, 255, 255, 255), Color.FromArgb(0, 240, 248, 255), 0.5),
                WindowShadow: Interface.FreezeBrush(Color.FromArgb(38, 24, 48, 80)),
                WindowBody: Interface.FreezeBrush(Color.FromRgb(252, 253, 255)),
                WindowBar: Interface.FreezeBrush(Color.FromRgb(234, 241, 249)),
                WindowBorderPen: Interface.FreezePen(windowBorder, 1),
                CaptionGlyphPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromRgb(78, 96, 118)), 1.0, roundCaps: true),
                StartPaneBrush: trayAccent,
                TrayMutedBrush: Interface.FreezeBrush(Color.FromArgb(180, 90, 112, 138)),
                SkeletonLine: Interface.FreezeBrush(Color.FromArgb(100, 132, 158, 188)),
                SnowFill: CreateSnowGradient(),
                SnowRimPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(255, 255, 255, 255)), 1.2, roundCaps: true),
                SnowShadowPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(55, 64, 96, 132)), 2.0, roundCaps: true),
                TaskbarFill: Interface.FreezeBrush(Color.FromArgb(236, 232, 240, 249)),
                TaskbarPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(140, 168, 190, 214)), 1),
                AppPill: Interface.FreezeBrush(Color.FromArgb(175, 110, 142, 178)),
                TrayAccent: trayAccent,
                TrayInk: trayInk,
                FlyoutBody: Interface.FreezeBrush(Color.FromRgb(250, 252, 255)),
                FlyoutPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(165, 168, 190, 214)), 1),
                CardSurface: Interface.FreezeBrush(Color.FromRgb(250, 252, 255)),
                DialFace: Interface.FreezeRadial(Color.FromRgb(255, 255, 255), Color.FromRgb(226, 236, 246), 0.6),
                DialDots: Interface.FreezeBrush(Color.FromArgb(130, 112, 136, 166)),
                DialTipGlow: Interface.FreezeRadial(Color.FromArgb(75, 29, 105, 179), Color.FromArgb(0, 29, 105, 179), 0.5),
                WhiteText: Interface.FreezeBrush(Color.FromRgb(24, 41, 63)),
                MutedText: Interface.FreezeBrush(Color.FromRgb(75, 91, 112)),
                DialRingPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(80, 72, 104, 142)), 1, dashes: [3, 3]),
                ArrowGlowPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(50, 29, 105, 179)), 8, roundCaps: true),
                ArrowPen: Interface.FreezePen(trayAccent, 3.6, roundCaps: true),
                TinyFlakePen: Interface.FreezePen(trayInk, 1.2, roundCaps: true),
                CursorFill: Interface.FreezeBrush(Color.FromRgb(255, 255, 255)),
                CursorStroke: Interface.FreezePen(Interface.FreezeBrush(Color.FromRgb(24, 41, 63)), 1.1, roundCaps: true),
                PassThroughPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(185, 29, 105, 179)), 1.4, dashes: [2.5, 2.5]),
                BadgeFill: Interface.FreezeBrush(Color.FromArgb(240, 233, 243, 253)),
                BadgeBorderPen: Interface.FreezePen(Interface.FreezeBrush(Color.FromArgb(200, 29, 105, 179)), 1.0),
                BadgeText: Interface.FreezeBrush(Color.FromRgb(18, 62, 112)),
                ToyTreeBrush: Interface.FreezeBrush(Color.FromRgb(48, 122, 86)),
                ToyTrunkBrush: Interface.FreezeBrush(Color.FromRgb(126, 84, 54)),
                ToyBallBrush: CreateSnowGradient());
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
                    new(Color.FromRgb(236, 244, 252), 0.58),
                    new(Color.FromRgb(194, 214, 235), 1)
                }
            };
            brush.Freeze();
            return brush;
        }

        private static Geometry FreezeGeometry(string data)
        {
            var geometry = Geometry.Parse(data);
            geometry.Freeze();
            return geometry;
        }
    }
}
