using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using LauncherWindows.Core.Abstractions;
using LauncherWindows.Core.Model;
using LauncherWindows.Infrastructure.Native;

namespace LauncherWindows.Infrastructure.Shell;

public sealed class DesktopShortcutSource : IDesktopShortcutSource
{
    private static IEnumerable<string> Folders() =>
        new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
        }.Where(f => !string.IsNullOrEmpty(f) && Directory.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase);

    public IDisposable Watch(Action changed)
    {
        ArgumentNullException.ThrowIfNull(changed);
        var watchers = new List<FileSystemWatcher>();
        foreach (var folder in Folders())
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
            };
            watcher.Created += (_, _) => changed();
            watcher.Renamed += (_, _) => changed();
            watcher.Changed += (_, _) => changed(); // A .lnk is often created empty, then written.
            watcher.EnableRaisingEvents = true;
            watchers.Add(watcher);
        }

        return new WatcherSet(watchers);
    }

    private sealed class WatcherSet(List<FileSystemWatcher> watchers) : IDisposable
    {
        public void Dispose() => watchers.ForEach(w => w.Dispose());
    }

    public IReadOnlyList<string> EnumerateDesktopItems()
    {
        var items = new List<string>();
        foreach (var folder in Folders())
        {
            var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
            items.AddRange(Directory.EnumerateFileSystemEntries(folder, "*", options)
                .Where(p => !Path.GetFileName(p).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)));
        }

        return items;
    }
}

public sealed class ShellLauncher(IDiagnosticsLog? log = null) : IShellLauncher
{
    public bool Launch(ShortcutEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = entry.IsDirectory ? "explorer.exe" : entry.TargetPath,
                Arguments = entry.IsDirectory ? Quote(entry.TargetPath) : entry.Arguments,
                UseShellExecute = true,
            };
            if (!entry.IsDirectory && Directory.Exists(entry.WorkingDirectory))
            {
                info.WorkingDirectory = entry.WorkingDirectory;
            }
            else if (!entry.IsDirectory && Path.GetDirectoryName(entry.TargetPath) is { } dir && Directory.Exists(dir))
            {
                info.WorkingDirectory = dir;
            }

            using var _ = Process.Start(info);
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            log?.LogError($"Launch '{entry.TargetPath}'", ex);
            return false;
        }
    }

    public bool OpenContainingFolder(ShortcutEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var path = entry.SourcePath ?? entry.TargetPath;
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", "/select," + Quote(path)) { UseShellExecute = true });
            return true;
        }
        catch (Win32Exception ex)
        {
            log?.LogError("Open containing folder", ex);
            return false;
        }
    }

    private static string Quote(string path) => "\"" + path.Trim('"') + "\"";
}

public sealed class RecycleBinService(IDiagnosticsLog? log = null) : IRecycleBin
{
    public long? ItemCount()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return NativeMethods.SHQueryRecycleBinW(null, ref info) == 0 ? info.i64NumItems : null;
    }

    public void Open()
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            log?.LogError("Open recycle bin", ex);
        }
    }

    public void Empty(nint ownerWindow)
    {
        // Shows the standard shell confirmation; a cancel or an already-empty bin returns a non-zero HRESULT.
        var hr = NativeMethods.SHEmptyRecycleBinW(ownerWindow, null, 0);
        if (hr != 0)
        {
            log?.LogInfo($"SHEmptyRecycleBin returned 0x{hr:X8}");
        }
    }
}

/// <summary>"Start with Windows" via a shortcut in the user's Start Menu Startup folder (no registry, easy to inspect).</summary>
public sealed class StartupFolderRegistration(string appName, string executablePath) : IStartupRegistration
{
    private string LinkPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), appName + ".lnk");

    public bool IsEnabled => File.Exists(LinkPath);

    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            if (File.Exists(LinkPath))
            {
                File.Delete(LinkPath);
            }

            return;
        }

        var (link, file) = ShellLinks.Create();
        try
        {
            link.SetPath(executablePath);
            link.SetWorkingDirectory(Path.GetDirectoryName(executablePath) ?? string.Empty);
            link.SetDescription(appName);
            file.Save(LinkPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }
}

/// <summary>
/// Shows/hides desktop icons by sending the shell's own "Show desktop icons" command to the desktop
/// view, which also persists Explorer's HideIcons setting.
/// </summary>
public sealed class DesktopIconsService : IDesktopIcons
{
    public void SetVisible(bool visible)
    {
        var defView = FindDesktopView();
        if (defView == 0)
        {
            return;
        }

        var listView = NativeMethods.FindWindowExW(defView, 0, "SysListView32", "FolderView");
        var currentlyVisible = listView != 0 && NativeMethods.IsWindowVisible(listView);
        if (currentlyVisible != visible)
        {
            NativeMethods.SendMessageW(defView, NativeMethods.WM_COMMAND, NativeMethods.ToggleDesktopIconsCommand, 0);
        }
    }

    private static nint FindDesktopView()
    {
        var progman = NativeMethods.FindWindowW("Progman", null);
        var defView = NativeMethods.FindWindowExW(progman, 0, "SHELLDLL_DefView", null);
        if (defView != 0)
        {
            return defView;
        }

        // With a wallpaper slideshow the view is re-parented under a WorkerW window.
        nint found = 0;
        NativeMethods.EnumWindows(
            (hwnd, _) =>
            {
                var view = NativeMethods.FindWindowExW(hwnd, 0, "SHELLDLL_DefView", null);
                if (view != 0)
                {
                    found = view;
                    return false;
                }

                return true;
            },
            0);
        return found;
    }
}
