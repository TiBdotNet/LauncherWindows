using System.Runtime.InteropServices.WindowsRuntime;
using LauncherWindows.Core.Abstractions;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace LauncherWindows.App.Services;

/// <summary>
/// Icons are extracted off the UI thread at the exact pixel size needed (icon DIPs × launcher scale × DPI),
/// so resizing the dock reloads crisp bitmaps instead of stretching small ones.
/// </summary>
public sealed class IconCache(IIconProvider provider)
{
    private const int MaxEntries = 512;
    private readonly Dictionary<string, ImageSource> _cache = new(StringComparer.Ordinal);

    public async void SetIcon(Image image, ShortcutEntry entry, double sizeDip, double rasterScale, Action? loaded = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        var sizePx = Math.Max(16, (int)Math.Round(sizeDip * rasterScale));
        var key = $"{entry.TargetPath}|{entry.IconPath}|{entry.IconIndex}|{sizePx}";
        image.Tag = key;
        if (_cache.TryGetValue(key, out var cached))
        {
            image.Source = cached;
            loaded?.Invoke();
            return;
        }

        IconBitmap? bitmap;
        try
        {
            bitmap = await Task.Run(() => provider.GetIcon(entry, sizePx));
        }
        catch (Exception ex)
        {
            AppServices.Log.LogError("Icon extraction", ex);
            return;
        }

        if (bitmap is null)
        {
            return;
        }

        var source = ToImageSource(bitmap);
        if (_cache.Count >= MaxEntries)
        {
            _cache.Clear();
        }

        _cache[key] = source;

        // The control may have been recycled for another entry/size while we were extracting.
        if (Equals(image.Tag, key))
        {
            image.Source = source;
            loaded?.Invoke();
        }
    }

    private static WriteableBitmap ToImageSource(IconBitmap bitmap)
    {
        var writeable = new WriteableBitmap(bitmap.Width, bitmap.Height);
        using (var stream = writeable.PixelBuffer.AsStream())
        {
            stream.Write(bitmap.Pixels, 0, bitmap.Pixels.Length);
        }

        writeable.Invalidate();
        return writeable;
    }
}
