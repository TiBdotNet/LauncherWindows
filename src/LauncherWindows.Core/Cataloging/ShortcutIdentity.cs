using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Cataloging;

/// <summary>Deduplication key: two entries with the same key launch the same thing.</summary>
public static class ShortcutIdentity
{
    public static string KeyOf(ShortcutDescriptor d) => Key(d.Url, d.TargetPath, d.Arguments);

    public static string KeyOf(ShortcutEntry e) => Key(e.Url, e.TargetPath, e.Arguments);

    private static string Key(string? url, string target, string? arguments)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            return "url:" + url.Trim().TrimEnd('/').ToUpperInvariant();
        }

        return "path:" + NormalizePath(target) + "|" + (arguments ?? string.Empty).Trim().ToUpperInvariant();
    }

    internal static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var p = path.Trim().Trim('"').Replace('/', '\\');
        try
        {
            if (Path.IsPathFullyQualified(p))
            {
                p = Path.GetFullPath(p);
            }
        }
        catch (ArgumentException)
        {
            // Keep the raw value: odd but harmless for a comparison key.
        }

        return p.TrimEnd('\\').ToUpperInvariant();
    }
}
