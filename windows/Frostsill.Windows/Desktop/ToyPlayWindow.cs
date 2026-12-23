using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Frostsill.Windows.Shell;
using Frostsill.Windows.Toys;

namespace Frostsill.Windows.Desktop;

public sealed partial class DesktopHost
{
    internal readonly record struct PlayToyVisual(
        Guid Id,
        double X,
        double Y,
        double Width,
        double Height,
        float Scale);

    internal readonly record struct PlayLayerSignature(
        int AreaVersion,
        Rect AreaBounds,
        Guid? HighlightId,
        int ToyHash,
        int ToyCount);

    internal static PlayLayerSignature ComputePlaySignature(
        IReadOnlyList<PlayToyVisual> toys,
        Guid? highlightId,
        int areaVersion,
        Rect areaBounds)
    {
        var hash = new HashCode();
        for (var i = 0; i < toys.Count; i++)
        {
            var t = toys[i];
            hash.Add(t.Id);
            hash.Add(t.X);
            hash.Add(t.Y);
            hash.Add(t.Width);
            hash.Add(t.Height);
            hash.Add(t.Scale);
        }
        return new PlayLayerSignature(areaVersion, areaBounds, highlightId, hash.ToHashCode(), toys.Count);
    }

    internal static PlayLayerSignature ComputePlaySignature(
        IReadOnlyList<RuntimeToy> toys,
        Guid? highlightId,
        int areaVersion,
        Rect areaBounds)
    {
        var hash = new HashCode();
        for (var i = 0; i < toys.Count; i++)
        {
            var t = toys[i];
            var box = t.HitBounds;
            hash.Add(t.Id);
            hash.Add(box.X);
            hash.Add(box.Y);
            hash.Add(box.Width);
            hash.Add(box.Height);
            hash.Add(t.Scale);
        }
        return new PlayLayerSignature(areaVersion, areaBounds, highlightId, hash.ToHashCode(), toys.Count);
    }

    internal static bool NeedsPlayRepaint(PlayLayerSignature? previous, PlayLayerSignature current) =>
        previous is null || previous.Value != current;

    // Weather always uses a click-through HWND. Only an explicit play request creates
    // this second, non-activating layer. Windows skips zero-alpha pixels on layered windows.
    private sealed class ToyPlayWindow : Window
    {
        private static readonly Brush TargetFill = MakeTargetBrush();
        private static readonly Pen HoverPen = MakeHoverPen();
        private readonly DesktopHost host;
        private readonly DesktopScreen screen;
        private readonly ToyEngine toys;
        private readonly List<RuntimeToy> items = [];
        private Geometry? area;
        private PlayLayerSignature? lastSignature;
        private ContextMenu? activeMenu;
        private Guid? held;
        private DesktopScreen activeScreen;
        private Vector2 start;
        private bool moved;
        private long sampled;
        private Guid? hover;
        private Vector2? handful;
        private const double HandfulRadius = 44;
        internal IntPtr Handle { get; private set; }
        internal bool Dragging => held.HasValue;
        /// <summary>The button went down on snow, so the desktop is rolling a ball under the pointer.</summary>
        internal bool GrabbingSnow { get; private set; }

        internal ToyPlayWindow(DesktopHost host, DesktopScreen screen, ToyEngine toys)
        {
            this.host = host;
            this.screen = screen;
            this.activeScreen = screen;
            this.toys = toys;
            Title = "Frostsill toy controls";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            ShowActivated = false;
            ShowInTaskbar = false;
            Focusable = false;
            Topmost = true;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            Left = screen.Left / screen.Scale;
            Top = screen.Top / screen.Scale;
            Width = screen.Width / screen.Scale;
            Height = screen.Height / screen.Scale;
            SourceInitialized += (_, _) =>
            {
                Handle = new WindowInteropHelper(this).Handle;
                var style = Win32.GetWindowLongPtr(Handle, Win32.GwlExStyle).ToInt64();
                style |= Win32.WsExToolWindow | Win32.WsExNoActivate | Win32.WsExLayered;
                Win32.SetWindowLongPtr(Handle, Win32.GwlExStyle, new IntPtr(style));
                HwndSource.FromHwnd(Handle)?.AddHook(KeepFocus);
            };
            LostMouseCapture += (_, _) => CancelInteraction();
        }

        private static IntPtr KeepFocus(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != 0x0021) return IntPtr.Zero; // WM_MOUSEACTIVATE
            handled = true;
            return new IntPtr(3); // MA_NOACTIVATE
        }

        private static Brush MakeTargetBrush()
        {
            var brush = new SolidColorBrush(Color.FromArgb(2, 196, 230, 255));
            brush.Freeze();
            return brush;
        }

        private static Pen MakeHoverPen()
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(192, 108, 206, 255)), 1.5);
            pen.Freeze();
            return pen;
        }

        internal void Refresh(Geometry allowed, int areaVersion, Vector2? pointer, Vector2? snow)
        {
            if (held.HasValue) Sample(pointer);
            toys.SnapshotScreen(screen, items);
            if (items.Count == 0 && !held.HasValue && snow is null && !GrabbingSnow) { Suspend(); return; }
            var reachChanged = handful != snow;
            handful = snow;
            area = allowed;
            hover = held ?? (pointer is { } pt ? toys.HitTest(screen, pt) : null);
            var justShown = false;
            if (!IsVisible)
            {
                Show();
                Win32.SetWindowPos(Handle, Win32.HwndTopmost, screen.Left, screen.Top, screen.Width, screen.Height,
                    Win32.SwpNoActivate | Win32.SwpShowWindow);
                justShown = true;
            }
            var signature = ComputePlaySignature(items, hover, areaVersion, allowed.Bounds);
            if (justShown || reachChanged || NeedsPlayRepaint(lastSignature, signature))
            {
                lastSignature = signature;
                InvalidateVisual();
            }
        }

        internal void Suspend()
        {
            if (activeMenu is not null)
            {
                activeMenu.IsOpen = false;
                activeMenu = null;
            }
            CancelInteraction();
            lastSignature = null;
            handful = null;
            if (IsVisible) Hide();
        }

        internal void LetGoOfSnow()
        {
            if (GrabbingSnow) CancelInteraction();
        }

        private void CancelInteraction()
        {
            var id = held;
            held = null;
            GrabbingSnow = false;
            activeScreen = screen;
            if (id.HasValue) toys.EndDrag(id.Value);
            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (area is null || (items.Count == 0 && handful is null)) return;
            dc.PushClip(area);
            if (handful is { } spot)
                dc.DrawEllipse(TargetFill, null, new Point(spot.X, spot.Y), HandfulRadius, HandfulRadius);
            foreach (var item in items)
            {
                var box = item.HitBounds;
                if (!double.IsFinite(box.X + box.Y + box.Width + box.Height) || box.IsEmpty) continue;
                dc.DrawRoundedRectangle(TargetFill, item.Id == hover ? HoverPen : null, box, 9, 9);
            }
            dc.Pop();
        }

        private static Vector2 Position(Point point) => new((float)point.X, (float)point.Y);

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (Press(e.GetPosition(this))) e.Handled = true;
        }

        /// <summary>Picks up the toy, or the snow, at this spot.</summary>
        internal bool Press(Point point)
        {
            if (held.HasValue || GrabbingSnow || area?.FillContains(point) != true) return false;
            if (!toys.BeginDrag(screen, Position(point), out var id))
            {
                if (handful is not { } spot || Vector2.Distance(spot, Position(point)) > HandfulRadius) return false;
                GrabbingSnow = true;
                if (!CaptureMouse()) CancelInteraction();
                return true;
            }
            held = id;
            activeScreen = screen;
            start = Position(point);
            moved = false;
            sampled = Stopwatch.GetTimestamp();
            if (!CaptureMouse()) CancelInteraction();
            return true;
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            if (held.HasValue) return;
            var point = e.GetPosition(this);
            if (area?.FillContains(point) != true) return;
            if (toys.HitTest(screen, Position(point)) is null) return;
            e.Handled = true;
        }

        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            if (held.HasValue) return;
            var point = e.GetPosition(this);
            if (area?.FillContains(point) != true) return;
            var hit = toys.HitTest(screen, Position(point));
            if (hit is not { } toyId) return;

            var match = items.Find(t => t.Id == toyId);
            if (match is null)
            {
                toys.SnapshotScreen(screen, items);
                match = items.Find(t => t.Id == toyId);
            }
            if (match is null) return;

            OpenToyMenu(toyId, match.Kind, match.Scale);
            e.Handled = true;
        }

        private void OpenToyMenu(Guid toyId, ToyKind kind, float currentScale)
        {
            if (activeMenu is not null)
            {
                activeMenu.IsOpen = false;
                activeMenu = null;
            }
            var friendlyName = ToyCatalog.Get(kind).Name;
            var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
            AppTheme.AttachContextMenu(menu);

            var closest = ToyCatalog.ClosestScalePreset(currentScale);
            menu.Items.Add(ScaleMenuItem("Small", ToyCatalog.SmallScale, closest == ToyCatalog.SmallScale, toyId, friendlyName));
            menu.Items.Add(ScaleMenuItem("Medium", ToyCatalog.MediumScale, closest == ToyCatalog.MediumScale, toyId, friendlyName));
            menu.Items.Add(ScaleMenuItem("Large", ToyCatalog.LargeScale, closest == ToyCatalog.LargeScale, toyId, friendlyName));
            menu.Items.Add(new Separator());

            if (kind == ToyKind.Snowball)
            {
                menu.Items.Add(ShapeMenuItem("Shape into a snowman", ToyKind.Snowman, toyId));
                menu.Items.Add(ShapeMenuItem("Shape into a snow owl", ToyKind.SnowOwl, toyId));
                menu.Items.Add(new Separator());
            }

            var remove = new MenuItem { Header = "Remove" };
            AutomationProperties.SetName(remove, $"Remove {friendlyName}");
            remove.Click += (_, _) => toys.Remove(toyId);
            menu.Items.Add(remove);

            menu.Opened += (_, _) =>
            {
                if (PresentationSource.FromVisual(menu) is HwndSource source)
                    Win32.SetForegroundWindow(source.Handle);
                menu.Focus();
            };
            menu.Closed += (_, _) =>
            {
                if (ReferenceEquals(activeMenu, menu)) activeMenu = null;
            };
            activeMenu = menu;
            menu.IsOpen = true;
        }

        private MenuItem ShapeMenuItem(string label, ToyKind figure, Guid toyId)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => toys.ShapeSnowball(toyId, figure);
            return item;
        }

        private MenuItem ScaleMenuItem(string label, float presetScale, bool isChecked, Guid toyId, string friendlyName)
        {
            var item = new MenuItem { Header = label, IsChecked = isChecked };
            AutomationProperties.SetName(item, $"{label} size for {friendlyName}");
            item.Click += (_, _) => toys.SetScale(toyId, presetScale);
            return item;
        }

        private void Sample(Vector2? fallbackPoint)
        {
            if (held is not { } id) return;
            var now = Stopwatch.GetTimestamp();
            var dt = (float)Stopwatch.GetElapsedTime(sampled, now).TotalSeconds;
            sampled = now;

            if (Win32.GetCursorPos(out var globalCursor) &&
                host.TryResolveDragTarget(globalCursor, out var targetScreen, out var targetPoint))
            {
                var crossed = !string.Equals(targetScreen.Id, activeScreen.Id, StringComparison.OrdinalIgnoreCase);
                if (crossed || Vector2.DistanceSquared(start, targetPoint) >= 9) moved = true;
                if (moved)
                {
                    if (!toys.DragTo(id, targetScreen, targetPoint, dt))
                    {
                        CancelInteraction();
                        return;
                    }
                    activeScreen = targetScreen;
                }
                return;
            }

            if (!host.IsScreenEligible(activeScreen))
            {
                if (host.TryGetAnyEligibleScreen(out var remainingScreen))
                {
                    var scale = Math.Max(0.5f, float.IsFinite(remainingScreen.Scale) ? remainingScreen.Scale : 1f);
                    var center = new Vector2(remainingScreen.Width / scale * 0.5f, remainingScreen.Height / scale * 0.5f);
                    toys.DragTo(id, remainingScreen, center, dt);
                }
                CancelInteraction();
                return;
            }

            if (fallbackPoint is { } pt)
            {
                if (Vector2.DistanceSquared(start, pt) >= 9) moved = true;
                if (moved && !toys.DragTo(id, screen, pt, dt)) CancelInteraction();
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (GrabbingSnow)
            {
                // The desktop sees the button come up and lets go of the ball.
                CancelInteraction();
                e.Handled = true;
                return;
            }
            if (held is not { } id) return;
            var clickScreen = activeScreen;
            var clickPoint = Position(e.GetPosition(this));
            Sample(clickPoint);
            if (Win32.GetCursorPos(out var globalCursor) &&
                host.TryResolveDragTarget(globalCursor, out var resolvedScreen, out var resolvedPoint))
            {
                clickScreen = resolvedScreen;
                clickPoint = resolvedPoint;
            }
            held = null;
            activeScreen = screen;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (toys.EndDrag(id, reducedMotion: !SystemParameters.ClientAreaAnimation) && !moved)
                toys.Click(clickScreen, clickPoint);
            e.Handled = true;
        }
    }
}
