using LauncherWindows.Core.Model;

namespace LauncherWindows.App.Chrome;

/// <summary>
/// Live glass transparency shared by every launcher window. Changing <see cref="Transparency"/> restyles
/// all open windows at once (the settings slider previews through it before saving).
/// </summary>
internal static class GlassAppearance
{
    private static int _transparency = AppSettings.TransparencyDefault;
    private static int _blur;

    public static event EventHandler? Changed;

    /// <summary>0 = opaque, <see cref="AppSettings.TransparencyDefault"/> = the system look, 100 = clear.</summary>
    public static int Transparency
    {
        get => _transparency;
        set
        {
            value = Math.Clamp(value, AppSettings.TransparencyMin, AppSettings.TransparencyMax);
            if (value == _transparency)
            {
                return;
            }

            _transparency = value;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>Blur of the desktop behind clear glass, in DIPs (0 = sharp).</summary>
    public static int Blur
    {
        get => _blur;
        set
        {
            value = Math.Clamp(value, AppSettings.BlurMin, AppSettings.BlurMax);
            if (value == _blur)
            {
                return;
            }

            _blur = value;
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Scales an opacity whose system value is <paramref name="systemValue"/>: unchanged at the default,
    /// rising to 1 (solid) at 0 % transparency and falling to 0 (clear) at 100 %.
    /// </summary>
    public static float Apply(float systemValue)
    {
        var mid = AppSettings.TransparencyDefault;
        if (_transparency <= mid)
        {
            return systemValue + ((1 - systemValue) * (mid - _transparency) / mid);
        }

        return systemValue * (AppSettings.TransparencyMax - _transparency) / (AppSettings.TransparencyMax - mid);
    }

    /// <summary>Opacity for the windows' own tint layer: full up to the default, fading out above it.</summary>
    public static double TintLayerOpacity =>
        _transparency <= AppSettings.TransparencyDefault
            ? 1
            : (AppSettings.TransparencyMax - _transparency) / (double)(AppSettings.TransparencyMax - AppSettings.TransparencyDefault);
}
