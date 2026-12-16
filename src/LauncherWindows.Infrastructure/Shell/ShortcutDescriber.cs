using System.Runtime.InteropServices;
using System.Text;
using LauncherWindows.Core.Abstractions;
using LauncherWindows.Core.Model;
using LauncherWindows.Infrastructure.Native;

namespace LauncherWindows.Infrastructure.Shell;

/// <summary>
/// Single place that turns a path into a <see cref="ShortcutDescriptor"/>: resolves .lnk targets,
/// reads .url files, detects folders. Used by desktop import, drag-and-drop and onboarding.
/// </summary>
public sealed class ShortcutDescriber(IDiagnosticsLog? log = null) : IShortcutDescriber
{
    private const int MaxPath = 1024;

    public ShortcutDescriptor? Describe(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        path = path.Trim().Trim('"');
        try
        {
            if (Directory.Exists(path))
            {
                return new ShortcutDescriptor
                {
                    Title = DisplayName(path),
                    TargetPath = Path.GetFullPath(path),
                    IsDirectory = true,
                };
            }

            if (!File.Exists(path))
            {
                return null;
            }

            return Path.GetExtension(path).ToUpperInvariant() switch
            {
                ".LNK" => DescribeLink(path),
                ".URL" => DescribeInternetShortcut(path),
                _ => new ShortcutDescriptor { Title = DisplayName(path), TargetPath = Path.GetFullPath(path) },
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException or ArgumentException)
        {
            log?.LogError($"Describe '{path}'", ex);
            return null;
        }
    }

    private static string DisplayName(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
        return string.IsNullOrEmpty(name) ? path : name;
    }

    private ShortcutDescriptor DescribeLink(string lnkPath)
    {
        var (target, args, workDir, iconPath, iconIndex) = ReadLink(lnkPath);
        var targetIsDirectory = target.Length > 0 && Directory.Exists(target);
        var targetExists = target.Length > 0 && (targetIsDirectory || File.Exists(target));

        // Advertised (MSI/Store) shortcuts have no usable file target: launching the .lnk itself is the
        // only reliable way, and the shell still gives us the right icon for it.
        if (!targetExists)
        {
            return new ShortcutDescriptor
            {
                Title = DisplayName(lnkPath),
                TargetPath = Path.GetFullPath(lnkPath),
                IconPath = ExistingIconPath(iconPath),
                IconIndex = iconIndex,
                SourcePath = lnkPath,
                ResolvedTarget = target.Length > 0 ? target : null,
            };
        }

        return new ShortcutDescriptor
        {
            Title = DisplayName(lnkPath),
            TargetPath = target,
            Arguments = args,
            WorkingDirectory = workDir,
            IconPath = ExistingIconPath(iconPath),
            IconIndex = iconIndex,
            SourcePath = lnkPath,
            IsDirectory = targetIsDirectory,
            ResolvedTarget = target,
        };
    }

    private static string ExistingIconPath(string iconPath)
    {
        if (string.IsNullOrWhiteSpace(iconPath))
        {
            return string.Empty;
        }

        var expanded = Environment.ExpandEnvironmentVariables(iconPath);
        return File.Exists(expanded) ? expanded : string.Empty;
    }

    internal static (string Target, string Args, string WorkDir, string IconPath, int IconIndex) ReadLink(string lnkPath)
    {
        var (link, file) = ShellLinks.Create();
        try
        {
            file.Load(lnkPath, 0);
            var sb = new StringBuilder(MaxPath);
            link.GetPath(sb, sb.Capacity, 0, 0);
            var target = Environment.ExpandEnvironmentVariables(sb.ToString());
            sb.Clear();
            link.GetArguments(sb, sb.Capacity);
            var args = sb.ToString();
            sb.Clear();
            link.GetWorkingDirectory(sb, sb.Capacity);
            var workDir = Environment.ExpandEnvironmentVariables(sb.ToString());
            sb.Clear();
            link.GetIconLocation(sb, sb.Capacity, out var iconIndex);
            return (target, args, workDir, sb.ToString(), iconIndex);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static ShortcutDescriptor DescribeInternetShortcut(string urlFile)
    {
        string? url = null;
        var iconFile = string.Empty;
        var iconIndex = 0;
        foreach (var raw in File.ReadLines(urlFile))
        {
            var line = raw.Trim();
            if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))
            {
                url = line[4..].Trim();
            }
            else if (line.StartsWith("IconFile=", StringComparison.OrdinalIgnoreCase))
            {
                iconFile = line[9..].Trim();
            }
            else if (line.StartsWith("IconIndex=", StringComparison.OrdinalIgnoreCase))
            {
                _ = int.TryParse(line[10..].Trim(), out iconIndex);
            }
        }

        return new ShortcutDescriptor
        {
            Title = DisplayName(urlFile),
            TargetPath = Path.GetFullPath(urlFile),
            Url = url,
            IconPath = ExistingIconPath(iconFile),
            IconIndex = iconIndex,
            SourcePath = urlFile,
        };
    }
}
