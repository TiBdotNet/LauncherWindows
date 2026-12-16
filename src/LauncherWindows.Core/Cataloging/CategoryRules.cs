using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Cataloging;

/// <summary>
/// Central business rules used to classify a shortcut into a built-in category.
/// Order matters: the first matching rule wins.
/// </summary>
public static class CategoryRules
{
    private static readonly string[] GameMarkers =
    [
        "steam://", "com.epicgames.launcher://", "uplay://", "origin://", "battlenet://", "goggalaxy://",
        "\\steam\\", "\\steamapps\\", "\\epic games\\", "\\riot games\\", "\\battle.net\\", "\\gog galaxy\\",
        "\\ubisoft\\", "\\ea games\\", "\\electronic arts\\", "\\rockstar games\\", "\\xboxgames\\", "\\games\\",
        "steam.exe", "epicgameslauncher", "riotclient", "minecraft", "leagueclient",
    ];

    private static readonly string[] InternetMarkers =
    [
        "chrome.exe", "firefox.exe", "msedge.exe", "opera.exe", "brave.exe", "vivaldi.exe", "iexplore.exe", "arc.exe",
        "thunderbird.exe", "outlook.exe", "discord", "slack", "teams", "zoom", "telegram", "whatsapp", "signal",
        "filezilla", "qbittorrent", "utorrent", "skype",
    ];

    private static readonly string[] MediaMarkers =
    [
        "vlc.exe", "spotify", "mpc-hc", "mpc-be", "potplayer", "itunes", "foobar2000", "audacity", "obs64", "obs.exe",
        "photoshop", "lightroom", "premiere", "gimp", "krita", "inkscape", "blender", "davinci", "resolve.exe",
        "paint.net", "handbrake", "kodi", "plex", "musicbee", "irfanview", "figma",
    ];

    private static readonly string[] DevelopmentMarkers =
    [
        "code.exe", "devenv.exe", "rider", "idea64", "pycharm", "webstorm", "clion", "goland", "datagrip", "phpstorm",
        "android studio", "studio64", "git-bash", "gitkraken", "sourcetree", "github desktop", "githubdesktop",
        "postman", "insomnia", "docker", "wt.exe", "windowsterminal", "powershell", "pwsh", "cmd.exe", "notepad++",
        "sublime_text", "cursor.exe", "unity hub", "unity.exe", "unrealeditor", "dbeaver", "ssms", "wsl",
        "\\jetbrains\\", "\\microsoft visual studio\\",
    ];

    private static readonly string[] OfficeMarkers =
    [
        "winword", "excel.exe", "powerpnt", "onenote", "msaccess", "mspub", "visio", "soffice", "libreoffice",
        "acrord32", "acrobat", "foxit", "sumatrapdf", "notion", "obsidian", "evernote", "wps", "calc.exe",
    ];

    private static readonly string[] DocumentExtensions =
    [
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".txt", ".rtf", ".md", ".csv",
    ];

    private static readonly string[] MediaExtensions =
    [
        ".mp3", ".mp4", ".mkv", ".avi", ".flac", ".wav", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".mov",
    ];

    public static BuiltInCategory Classify(ShortcutDescriptor d)
    {
        ArgumentNullException.ThrowIfNull(d);

        if (d.IsDirectory)
        {
            return BuiltInCategory.Folders;
        }

        var haystack = string.Join(
            '\n',
            d.Url ?? string.Empty,
            d.ResolvedTarget ?? string.Empty,
            d.TargetPath,
            d.Arguments,
            d.Title,
            d.IconPath).ToLowerInvariant();

        if (ContainsAny(haystack, GameMarkers))
        {
            return BuiltInCategory.Games;
        }

        if (ContainsAny(haystack, DevelopmentMarkers))
        {
            return BuiltInCategory.Development;
        }

        if (ContainsAny(haystack, OfficeMarkers))
        {
            return BuiltInCategory.Office;
        }

        if (ContainsAny(haystack, MediaMarkers))
        {
            return BuiltInCategory.Media;
        }

        if (ContainsAny(haystack, InternetMarkers)
            || (d.Url is { } url && (url.StartsWith("http", StringComparison.OrdinalIgnoreCase) || url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))))
        {
            return BuiltInCategory.Internet;
        }

        var extension = Path.GetExtension(d.ResolvedTarget ?? d.TargetPath).ToLowerInvariant();
        if (DocumentExtensions.Contains(extension))
        {
            return BuiltInCategory.Office;
        }

        if (MediaExtensions.Contains(extension))
        {
            return BuiltInCategory.Media;
        }

        return BuiltInCategory.Applications;
    }

    private static bool ContainsAny(string haystack, string[] markers)
    {
        foreach (var marker in markers)
        {
            if (haystack.Contains(marker, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
