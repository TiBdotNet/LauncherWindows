using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Abstractions;

/// <summary>Loads and saves <see cref="UserState"/>.</summary>
public interface IStateStore
{
    string Location { get; }

    UserState Load();

    void Save(UserState state);
}

/// <summary>Builds a <see cref="ShortcutDescriptor"/> from a file, folder, .lnk or .url path.</summary>
public interface IShortcutDescriber
{
    ShortcutDescriptor? Describe(string path);
}

/// <summary>Enumerates the items on the user's (and public) desktop.</summary>
public interface IDesktopShortcutSource
{
    IReadOnlyList<string> EnumerateDesktopItems();

    /// <summary>Calls <paramref name="changed"/> (on a background thread) when items appear on or are renamed on the desktop.</summary>
    IDisposable Watch(Action changed);
}

public interface IShellLauncher
{
    bool Launch(ShortcutEntry entry);

    bool OpenContainingFolder(ShortcutEntry entry);
}

public interface IRecycleBin
{
    /// <summary>Number of items, or null if the shell could not answer.</summary>
    long? ItemCount();

    void Open();

    /// <summary>Empties the bin (the shell shows its own confirmation).</summary>
    void Empty(nint ownerWindow);
}

public interface IStartupRegistration
{
    bool IsEnabled { get; }

    void SetEnabled(bool enabled);
}

public interface IDesktopIcons
{
    void SetVisible(bool visible);
}

/// <summary>Premultiplied BGRA8 pixels, top-down.</summary>
public sealed record IconBitmap(int Width, int Height, byte[] Pixels);

public interface IIconProvider
{
    IconBitmap? GetIcon(ShortcutEntry entry, int sizePx);
}

public interface IDiagnosticsLog
{
    void LogError(string context, Exception exception);

    void LogInfo(string message);
}
