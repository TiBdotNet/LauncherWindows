namespace LauncherWindows.Core.Model;

/// <summary>A launchable entry known to the launcher.</summary>
public sealed class ShortcutEntry
{
    public string Id { get; set; } = Ids.New();

    public string Title { get; set; } = string.Empty;

    /// <summary>File, folder or shortcut file passed to the shell.</summary>
    public string TargetPath { get; set; } = string.Empty;

    public string Arguments { get; set; } = string.Empty;

    public string WorkingDirectory { get; set; } = string.Empty;

    /// <summary>Explicit icon resource (e.g. from a .lnk); empty means "use the target's shell icon".</summary>
    public string IconPath { get; set; } = string.Empty;

    public int IconIndex { get; set; }

    /// <summary>The .lnk/.url file this entry was created from, if any.</summary>
    public string? SourcePath { get; set; }

    /// <summary>URL for internet shortcuts (.url files).</summary>
    public string? Url { get; set; }

    public bool IsDirectory { get; set; }

    public string? CategoryId { get; set; }
}

public sealed class Category
{
    public string Id { get; set; } = Ids.New();

    /// <summary>User-provided name. Empty for built-in categories that were never renamed (display name is localized).</summary>
    public string Name { get; set; } = string.Empty;

    public BuiltInCategory BuiltIn { get; set; }
}

public sealed class DockSlot
{
    public DockSlotKind Kind { get; set; }

    /// <summary>Shortcut id, category id, or a unique id for separators.</summary>
    public string RefId { get; set; } = string.Empty;

    public static DockSlot ForShortcut(string id) => new() { Kind = DockSlotKind.Shortcut, RefId = id };

    public static DockSlot ForCategory(string id) => new() { Kind = DockSlotKind.Category, RefId = id };

    public static DockSlot NewSeparator() => new() { Kind = DockSlotKind.Separator, RefId = Ids.New() };
}

public sealed class Catalog
{
    public List<ShortcutEntry> Shortcuts { get; set; } = [];

    public List<Category> Categories { get; set; } = [];

    /// <summary>Ordered user slots shown on the dock.</summary>
    public List<DockSlot> Dock { get; set; } = [];

    /// <summary>
    /// Desktop files whose shortcut the user removed from the launcher (normalized paths): the automatic
    /// desktop sync skips them so a removal sticks. An explicit import brings them back.
    /// </summary>
    public List<string> DismissedSources { get; set; } = [];
}

public static class Ids
{
    public static string New() => Guid.NewGuid().ToString("N");
}
