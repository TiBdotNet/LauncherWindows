using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;

namespace LauncherWindows.App.Chrome;

/// <summary>Root panel that can change the mouse cursor (ProtectedCursor is only settable from a subclass).</summary>
internal sealed partial class ChromeHost : Grid
{
    private InputSystemCursorShape? _shape;

    public void SetCursor(InputSystemCursorShape? shape)
    {
        if (_shape == shape)
        {
            return;
        }

        _shape = shape;
        ProtectedCursor = shape is { } s ? InputSystemCursor.Create(s) : null;
    }
}

/// <summary>
/// Base for every launcher window: no system title bar or frame, glass backdrop, rounded corners and the
/// shared border. Content goes into <see cref="Frame"/>.
/// </summary>
internal class GlassWindow : Window
{
    private readonly OverlappedPresenter _presenter;
    private Microsoft.UI.Xaml.Media.SolidColorBrush? _tint;

    public GlassWindow(BackdropKind backdrop, bool showInSwitchers)
    {
        Host = new ChromeHost { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        Frame = new Border
        {
            CornerRadius = (CornerRadius)Application.Current.Resources["GlassCornerRadius"],
            BorderThickness = (Thickness)Application.Current.Resources["GlassBorderThickness"],
            BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["GlassBorderBrush"],
            Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["GlassTintBrush"],
        };
        Host.Children.Add(Frame);
        Content = Host;

        _presenter = OverlappedPresenter.Create();
        _presenter.IsResizable = false;
        _presenter.IsMaximizable = false;
        _presenter.IsMinimizable = false;
        _presenter.SetBorderAndTitleBar(false, false);
        AppWindow.SetPresenter(_presenter);
        AppWindow.IsShownInSwitchers = showInSwitchers;
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));

        Hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Win32.MakeFrameless(Hwnd);
        Win32.ApplyRoundedCorners(Hwnd);
        SetBackdrop(backdrop);

        ApplyTintLayer(null, EventArgs.Empty);
        GlassAppearance.Changed += ApplyTintLayer;
        Closed += (_, _) => GlassAppearance.Changed -= ApplyTintLayer;
    }

    /// <summary>The frame's own light tint fades out as the glass is made more transparent.</summary>
    private void ApplyTintLayer(object? sender, EventArgs e)
    {
        // A private copy of the shared tint brush, so only this window's layer is touched.
        if (Frame.Background is Microsoft.UI.Xaml.Media.SolidColorBrush tint)
        {
            if (!ReferenceEquals(tint, _tint))
            {
                _tint = new Microsoft.UI.Xaml.Media.SolidColorBrush(tint.Color);
                Frame.Background = _tint;
            }

            _tint.Opacity = GlassAppearance.TintLayerOpacity;
        }
    }

    public nint Hwnd { get; }

    protected ChromeHost Host { get; }

    protected Border Frame { get; }

    /// <summary>Physical pixels per DIP for the monitor the window is on.</summary>
    public double RasterScale => Math.Max(1, Win32.GetDpiForWindow(Hwnd)) / 96.0;

    public bool IsTopmost
    {
        get => _presenter.IsAlwaysOnTop;
        set => _presenter.IsAlwaysOnTop = value;
    }

    public RectI ScreenBounds => new(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);

    public void SetBackdrop(BackdropKind kind)
    {
        if ((SystemBackdrop is GlassBackdrop current && current.Kind == kind) || (SystemBackdrop is ClearBackdrop && kind == BackdropKind.Clear))
        {
            return;
        }

        SystemBackdrop = kind == BackdropKind.Clear ? new ClearBackdrop(Hwnd) : new GlassBackdrop(kind);
    }

    public void MoveAndResize(RectI rect) => AppWindow.MoveAndResize(new RectInt32(rect.X, rect.Y, rect.Width, rect.Height));

    /// <summary>Centres a window of the given DIP size on a work area.</summary>
    public void CenterOn(RectI workArea, SizeD sizeDip)
    {
        var size = sizeDip.ToPixels(RasterScale);
        var rect = new RectI(
            workArea.X + ((workArea.Width - size.Width) / 2),
            workArea.Y + ((workArea.Height - size.Height) / 2),
            size.Width,
            size.Height);
        MoveAndResize(DockLayoutEngine.Clamp(rect, workArea));
    }

    public void BringToFront()
    {
        Activate();
        Win32.SetForegroundWindow(Hwnd);
    }

    /// <summary>Lets the user move the window by dragging <paramref name="handle"/>.</summary>
    public void EnableDragMove(UIElement handle)
    {
        PointI start = default;
        PointI origin = default;
        PointerDrag.Attach(
            handle,
            canStart: _ => true,
            started: cursor =>
            {
                start = cursor;
                origin = new PointI(AppWindow.Position.X, AppWindow.Position.Y);
            },
            moved: cursor => AppWindow.Move(new PointInt32(origin.X + cursor.X - start.X, origin.Y + cursor.Y - start.Y)),
            completed: () => { });
    }

    public static RectI WorkAreaAt(PointI point)
    {
        var area = DisplayArea.GetFromPoint(new PointInt32(point.X, point.Y), DisplayAreaFallback.Nearest).WorkArea;
        return new RectI(area.X, area.Y, area.Width, area.Height);
    }
}

/// <summary>Pointer-capture based drag gesture that reports absolute screen cursor positions (physical pixels).</summary>
internal static class PointerDrag
{
    public static void Attach(UIElement element, Func<PointerRoutedEventArgs, bool> canStart, Action<PointI> started, Action<PointI> moved, Action completed)
    {
        var active = false;
        element.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(element).Properties.IsLeftButtonPressed || !canStart(e))
            {
                return;
            }

            active = element.CapturePointer(e.Pointer);
            if (active)
            {
                started(Win32.CursorPosition());
                e.Handled = true;
            }
        };
        element.PointerMoved += (_, e) =>
        {
            if (active)
            {
                moved(Win32.CursorPosition());
                e.Handled = true;
            }
        };

        void End(PointerRoutedEventArgs e)
        {
            if (!active)
            {
                return;
            }

            active = false;
            element.ReleasePointerCapture(e.Pointer);
            completed();
        }

        element.PointerReleased += (_, e) => End(e);
        element.PointerCaptureLost += (_, _) =>
        {
            if (active)
            {
                active = false;
                completed();
            }
        };
    }
}
