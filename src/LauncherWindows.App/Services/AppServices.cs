using LauncherWindows.Core.Abstractions;
using LauncherWindows.Infrastructure.Diagnostics;
using LauncherWindows.Infrastructure.Persistence;
using LauncherWindows.Infrastructure.Shell;

namespace LauncherWindows.App.Services;

/// <summary>Composition root: wires infrastructure adapters to the core ports.</summary>
public sealed class AppServices
{
    /// <summary>Data folder; LAUNCHERWINDOWS_DATA_DIR overrides it (development, tests, portable use).</summary>
    public static string DataDirectory { get; } =
        Environment.GetEnvironmentVariable("LAUNCHERWINDOWS_DATA_DIR") is { Length: > 0 } custom ? custom : JsonStateStore.DefaultDirectory;

    public static IDiagnosticsLog Log { get; } = new FileDiagnosticsLog(Path.Combine(DataDirectory, "logs"));

    public required IStateStore Store { get; init; }

    public required IShortcutDescriber Describer { get; init; }

    public required IDesktopShortcutSource DesktopSource { get; init; }

    public required IShellLauncher Launcher { get; init; }

    public required IRecycleBin RecycleBin { get; init; }

    public required IStartupRegistration Startup { get; init; }

    public required IDesktopIcons DesktopIcons { get; init; }

    public required IIconProvider Icons { get; init; }

    public static AppServices CreateDefault() => new()
    {
        Store = new JsonStateStore(Path.Combine(DataDirectory, "state.json"), Log),
        Describer = new ShortcutDescriber(Log),
        DesktopSource = new DesktopShortcutSource(),
        Launcher = new ShellLauncher(Log),
        RecycleBin = new RecycleBinService(Log),
        Startup = new StartupFolderRegistration("LauncherWindows", Environment.ProcessPath ?? "LauncherWindows.exe"),
        DesktopIcons = new DesktopIconsService(),
        Icons = new ShellIconProvider(Log),
    };
}
