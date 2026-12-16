using LauncherWindows.Core.Model;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace LauncherWindows.App.Chrome;

/// <summary>
/// Acrylic or Mica backdrop that stays "active" even when the window is not focused: a dock is almost
/// never the foreground window, and the stock backdrops would fall back to a flat colour.
/// </summary>
internal sealed class GlassBackdrop(BackdropKind kind) : SystemBackdrop
{
    private ISystemBackdropControllerWithTargets? _controller;
    private SystemBackdropConfiguration? _configuration;
    private Action? _applyTransparency;

    public BackdropKind Kind { get; } = kind;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        _configuration = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = ThemeOf(xamlRoot),
        };

        if (Kind == BackdropKind.Mica && MicaController.IsSupported())
        {
            var mica = new MicaController { Kind = MicaKind.BaseAlt };
            mica.AddSystemBackdropTarget(connectedTarget);
            mica.SetSystemBackdropConfiguration(_configuration);
            _controller = mica;
            float tint = mica.TintOpacity, luminosity = mica.LuminosityOpacity;
            _applyTransparency = () =>
            {
                mica.TintOpacity = GlassAppearance.Apply(tint);
                mica.LuminosityOpacity = GlassAppearance.Apply(luminosity);
            };
        }
        else if (DesktopAcrylicController.IsSupported())
        {
            var acrylic = new DesktopAcrylicController { Kind = DesktopAcrylicKind.Thin };
            acrylic.AddSystemBackdropTarget(connectedTarget);
            acrylic.SetSystemBackdropConfiguration(_configuration);
            _controller = acrylic;
            float tint = acrylic.TintOpacity, luminosity = acrylic.LuminosityOpacity;
            _applyTransparency = () =>
            {
                acrylic.TintOpacity = GlassAppearance.Apply(tint);
                acrylic.LuminosityOpacity = GlassAppearance.Apply(luminosity);
            };
        }

        // The system defaults were read above; scale them by the user's transparency, now and on every change.
        _applyTransparency?.Invoke();
        GlassAppearance.Changed += OnTransparencyChanged;

        if (xamlRoot.Content is FrameworkElement root)
        {
            root.ActualThemeChanged += OnThemeChanged;
        }
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        GlassAppearance.Changed -= OnTransparencyChanged;
        _applyTransparency = null;
        if (_controller is not null)
        {
            _controller.RemoveSystemBackdropTarget(disconnectedTarget);
            _controller.Dispose();
            _controller = null;
        }
    }

    private void OnTransparencyChanged(object? sender, EventArgs e) => _applyTransparency?.Invoke();

    private void OnThemeChanged(FrameworkElement sender, object args)
    {
        if (_configuration is not null)
        {
            _configuration.Theme = sender.ActualTheme == ElementTheme.Light ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark;
        }
    }

    private static SystemBackdropTheme ThemeOf(XamlRoot root) =>
        root.Content is FrameworkElement { ActualTheme: ElementTheme.Light } ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark;
}
