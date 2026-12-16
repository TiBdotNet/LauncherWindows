using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace LauncherWindows.App.Chrome;

#pragma warning disable SYSLIB1054

/// <summary>
/// "Clear glass": the window is composed with per-pixel alpha (DWM "blur behind" with an empty blur region,
/// which enables alpha but blurs nothing). Its backdrop is the desktop behind the window, blurred by an
/// adjustable Gaussian (<see cref="GlassAppearance.Blur"/>, 0 = sharp) under a tint whose opacity follows
/// <see cref="GlassAppearance.Transparency"/>. Both change live, as animatable effect properties.
/// </summary>
internal sealed class ClearBackdrop(nint hwnd) : SystemBackdrop
{
    private static Windows.UI.Composition.Compositor? _systemCompositor;
    private static object? _dispatcherController;
    private Windows.UI.Composition.CompositionBrush? _brush;
    private bool _light;

    protected override void OnTargetConnected(Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        SetAlphaComposition(enable: true);

        _light = xamlRoot.Content is FrameworkElement { ActualTheme: ElementTheme.Light };
        try
        {
            _brush = CreateBrush(SystemCompositor());
            connectedTarget.SystemBackdrop = _brush;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or DllNotFoundException or EntryPointNotFoundException)
        {
            // No tint: the window still shows its own light frame tint over the sharp desktop.
            Services.AppServices.Log.LogError("Clear backdrop", ex);
        }

        GlassAppearance.Changed += OnChanged;
        if (xamlRoot.Content is FrameworkElement root)
        {
            root.ActualThemeChanged += OnThemeChanged;
        }
    }

    protected override void OnTargetDisconnected(Microsoft.UI.Composition.ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        GlassAppearance.Changed -= OnChanged;
        if (_brush is not null)
        {
            disconnectedTarget.SystemBackdrop = null;
        }

        _brush?.Dispose();
        _brush = null;
        SetAlphaComposition(enable: false);
    }

    /// <summary>
    /// The window's backdrop slot takes a brush from the system (Windows.UI) compositor, which needs a
    /// Windows.System dispatcher queue on this thread; WinUI only creates its own kind, so make one if missing.
    /// </summary>
    private static Windows.UI.Composition.Compositor SystemCompositor()
    {
        if (_systemCompositor is not null)
        {
            return _systemCompositor;
        }

        if (Windows.System.DispatcherQueue.GetForCurrentThread() is null)
        {
            var options = new DispatcherQueueOptions { dwSize = Marshal.SizeOf<DispatcherQueueOptions>(), threadType = 2, apartmentType = 2 };
            if (CreateDispatcherQueueController(options, out var controller) == 0)
            {
                _dispatcherController = controller; // Kept alive for the thread's lifetime.
            }
        }

        _systemCompositor = new Windows.UI.Composition.Compositor();
        return _systemCompositor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType; // DQTYPE_THREAD_CURRENT
        public int apartmentType; // DQTAT_COM_STA
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, [MarshalAs(UnmanagedType.IUnknown)] out object controller);

    /// <summary>Desktop behind the window → Gaussian blur → tint on top. Falls back to a plain tint if effects are unavailable.</summary>
    private Windows.UI.Composition.CompositionBrush CreateBrush(Windows.UI.Composition.Compositor compositor)
    {
        try
        {
            var blur = new Microsoft.Graphics.Canvas.Effects.GaussianBlurEffect
            {
                Name = "Blur",
                BlurAmount = BlurAmount(),
                BorderMode = Microsoft.Graphics.Canvas.Effects.EffectBorderMode.Hard,
                Optimization = Microsoft.Graphics.Canvas.Effects.EffectOptimization.Balanced,
                Source = new Windows.UI.Composition.CompositionEffectSourceParameter("Backdrop"),
            };
            var tint = new Microsoft.Graphics.Canvas.Effects.ColorSourceEffect { Name = "Tint", Color = TintColor() };
            var graph = new Microsoft.Graphics.Canvas.Effects.CompositeEffect { Mode = Microsoft.Graphics.Canvas.CanvasComposite.SourceOver };
            // The host backdrop already comes blurred by Windows, so it is faded in rather than always shown:
            // at 0 it is invisible and the window's per-pixel alpha lets the sharp desktop through.
            var fade = new Microsoft.Graphics.Canvas.Effects.OpacityEffect { Name = "Fade", Opacity = FadeOpacity(), Source = blur };
            graph.Sources.Add(fade);
            graph.Sources.Add(tint);

            var factory = compositor.CreateEffectFactory(graph, (string[])["Blur.BlurAmount", "Fade.Opacity", "Tint.Color"]);
            var brush = factory.CreateBrush();
            brush.SetSourceParameter("Backdrop", compositor.CreateHostBackdropBrush());
            return brush;
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException or NotSupportedException)
        {
            Services.AppServices.Log.LogError("Clear backdrop blur", ex);
            return compositor.CreateColorBrush(TintColor());
        }
    }

    /// <summary>Blur setting 0–10 fades the blurred layer in over the sharp desktop; above 10 it blurs further.</summary>
    private static float FadeOpacity() => Math.Min(1f, GlassAppearance.Blur / 10f);

    private static float BlurAmount() => GlassAppearance.Blur;

    private void OnChanged(object? sender, EventArgs e)
    {
        switch (_brush)
        {
            case Windows.UI.Composition.CompositionEffectBrush effect:
                effect.Properties.InsertScalar("Blur.BlurAmount", BlurAmount());
                effect.Properties.InsertScalar("Fade.Opacity", FadeOpacity());
                effect.Properties.InsertColor("Tint.Color", TintColor());
                break;
            case Windows.UI.Composition.CompositionColorBrush color:
                color.Color = TintColor();
                break;
        }
    }

    private void OnThemeChanged(FrameworkElement sender, object args)
    {
        _light = sender.ActualTheme == ElementTheme.Light;
        OnChanged(null, EventArgs.Empty);
    }

    /// <summary>0 % transparency: solid; 100 %: nothing but the icons and the border.</summary>
    private Color TintColor()
    {
        var alpha = (byte)Math.Round(255 * (100 - GlassAppearance.Transparency) / 100.0);
        return _light ? Color.FromArgb(alpha, 0xF3, 0xF3, 0xF3) : Color.FromArgb(alpha, 0x1C, 0x1C, 0x22);
    }

    private void SetAlphaComposition(bool enable)
    {
        var region = enable ? CreateRectRgn(-2, -2, -1, -1) : 0;
        try
        {
            var blur = new DWM_BLURBEHIND
            {
                dwFlags = DWM_BB_ENABLE | (enable ? DWM_BB_BLURREGION : 0),
                fEnable = enable,
                hRgnBlur = region,
            };
            _ = DwmEnableBlurBehindWindow(hwnd, ref blur);
        }
        finally
        {
            if (region != 0)
            {
                DeleteObject(region);
            }
        }
    }

    private const uint DWM_BB_ENABLE = 0x1;
    private const uint DWM_BB_BLURREGION = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private struct DWM_BLURBEHIND
    {
        public uint dwFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fEnable;
        public nint hRgnBlur;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fTransitionOnMaximized;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmEnableBlurBehindWindow(nint hwnd, ref DWM_BLURBEHIND blurBehind);

    [DllImport("gdi32.dll")]
    private static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);
}
