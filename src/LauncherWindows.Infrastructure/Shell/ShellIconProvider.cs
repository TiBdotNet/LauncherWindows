using System.Runtime.InteropServices;
using LauncherWindows.Core.Abstractions;
using LauncherWindows.Core.Model;
using LauncherWindows.Infrastructure.Native;

namespace LauncherWindows.Infrastructure.Shell;

/// <summary>
/// Extracts icons at the exact pixel size requested (so they stay sharp when the dock is resized):
/// an explicit icon resource when the shortcut declares one, otherwise the shell image of the target.
/// </summary>
public sealed class ShellIconProvider(IDiagnosticsLog? log = null) : IIconProvider
{
    public IconBitmap? GetIcon(ShortcutEntry entry, int sizePx)
    {
        ArgumentNullException.ThrowIfNull(entry);
        sizePx = Math.Clamp(sizePx, 16, 256);
        try
        {
            if (!string.IsNullOrEmpty(entry.IconPath) && File.Exists(entry.IconPath))
            {
                var fromResource = FromIconResource(entry.IconPath, entry.IconIndex, sizePx);
                if (fromResource is not null)
                {
                    return fromResource;
                }
            }

            // Entries without a stored icon (e.g. migrated from the prototype) that point at a .url/.lnk:
            // the shell draws a blank page for internet shortcuts, so read the icon the file declares.
            if (DeclaredIcon(entry.TargetPath) is { } declared)
            {
                var fromDeclared = FromIconResource(declared.Path, declared.Index, sizePx);
                if (fromDeclared is not null)
                {
                    return fromDeclared;
                }
            }

            return FromShellItem(entry.TargetPath, sizePx);
        }
        catch (FileNotFoundException)
        {
            return null; // Target gone (uninstalled app): the view shows a generic glyph.
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or InvalidCastException or IOException or UnauthorizedAccessException)
        {
            log?.LogError($"Icon '{entry.TargetPath}'", ex);
            return null;
        }
    }

    /// <summary>Icon location written inside a .url (IconFile/IconIndex) or .lnk file, when it exists on disk.</summary>
    internal static (string Path, int Index)? DeclaredIcon(string target)
    {
        if (string.IsNullOrEmpty(target) || !File.Exists(target))
        {
            return null;
        }

        string iconPath;
        var iconIndex = 0;
        switch (Path.GetExtension(target).ToUpperInvariant())
        {
            case ".URL":
                iconPath = string.Empty;
                foreach (var raw in File.ReadLines(target))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
                    {
                        iconPath = line[9..].Trim();
                    }
                    else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
                    {
                        _ = int.TryParse(line[10..].Trim(), out iconIndex);
                    }
                }

                break;
            case ".LNK":
                (_, _, _, iconPath, iconIndex) = ShortcutDescriber.ReadLink(target);
                break;
            default:
                return null;
        }

        if (string.IsNullOrWhiteSpace(iconPath))
        {
            return null;
        }

        iconPath = Environment.ExpandEnvironmentVariables(iconPath);
        return File.Exists(iconPath) ? (iconPath, iconIndex) : null;
    }

    public static IconBitmap? FromShellItem(string path, int sizePx)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        NativeMethods.SHCreateItemFromParsingName(path, 0, typeof(IShellItemImageFactory).GUID, out var factory);
        try
        {
            var hr = factory.GetImage(new SIZE { cx = sizePx, cy = sizePx }, SIIGBF.IconOnly | SIIGBF.BiggerSizeOk, out var hbitmap);
            if (hr != 0 || hbitmap == 0)
            {
                return null;
            }

            try
            {
                // Shell image-factory bitmaps are already premultiplied BGRA.
                return ReadBitmap(hbitmap, premultiply: false);
            }
            finally
            {
                NativeMethods.DeleteObject(hbitmap);
            }
        }
        finally
        {
            Marshal.FinalReleaseComObject(factory);
        }
    }

    private static IconBitmap? FromIconResource(string file, int index, int sizePx)
    {
        var icons = new nint[1];
        var count = NativeMethods.PrivateExtractIconsW(file, index, sizePx, sizePx, icons, null, 1, 0);
        if (count == 0 || count == uint.MaxValue || icons[0] == 0)
        {
            return null;
        }

        try
        {
            if (!NativeMethods.GetIconInfo(icons[0], out var info))
            {
                return null;
            }

            try
            {
                return info.hbmColor == 0 ? null : ReadBitmap(info.hbmColor, premultiply: true);
            }
            finally
            {
                if (info.hbmColor != 0)
                {
                    NativeMethods.DeleteObject(info.hbmColor);
                }

                if (info.hbmMask != 0)
                {
                    NativeMethods.DeleteObject(info.hbmMask);
                }
            }
        }
        finally
        {
            NativeMethods.DestroyIcon(icons[0]);
        }
    }

    private static IconBitmap? ReadBitmap(nint hbitmap, bool premultiply)
    {
        if (NativeMethods.GetObjectW(hbitmap, Marshal.SizeOf<BITMAP>(), out var bmp) == 0 || bmp.bmWidth <= 0 || bmp.bmHeight <= 0)
        {
            return null;
        }

        var width = bmp.bmWidth;
        var height = Math.Abs(bmp.bmHeight);
        var header = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = width,
            biHeight = -height, // top-down
            biPlanes = 1,
            biBitCount = 32,
        };
        var pixels = new byte[width * height * 4];
        var hdc = NativeMethods.GetDC(0);
        try
        {
            if (NativeMethods.GetDIBits(hdc, hbitmap, 0, (uint)height, pixels, ref header, 0) == 0)
            {
                return null;
            }
        }
        finally
        {
            _ = NativeMethods.ReleaseDC(0, hdc);
        }

        ApplyAlpha(pixels, premultiply);
        return new IconBitmap(width, height, pixels);
    }

    /// <summary>Icons without an alpha channel (old 24-bit) get opaque alpha; straight alpha gets premultiplied.</summary>
    internal static void ApplyAlpha(byte[] pixels, bool premultiply)
    {
        var hasAlpha = false;
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 0)
            {
                hasAlpha = true;
                break;
            }
        }

        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (!hasAlpha)
            {
                pixels[i + 3] = 255;
                continue;
            }

            if (premultiply)
            {
                var a = pixels[i + 3];
                pixels[i] = (byte)(pixels[i] * a / 255);
                pixels[i + 1] = (byte)(pixels[i + 1] * a / 255);
                pixels[i + 2] = (byte)(pixels[i + 2] * a / 255);
            }
        }
    }
}
