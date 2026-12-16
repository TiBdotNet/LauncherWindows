namespace LauncherWindows.Core.Model;

/// <summary>Where the dock lives: free-floating island or attached to an edge of the work area.</summary>
public enum DockMode
{
    Island,
    Top,
    Bottom,
    Left,
    Right,
}

public enum DockOrientation
{
    Horizontal,
    Vertical,
}

public enum BackdropKind
{
    Acrylic,
    Mica,

    /// <summary>See-through tint with no blur: the desktop shows through sharply.</summary>
    Clear,
}

/// <summary>How an opened category lays out its shortcuts.</summary>
public enum StripLayout
{
    /// <summary>Icons only, in rows along the dock.</summary>
    Icons,

    /// <summary>Larger tiles with the name under the icon.</summary>
    Tiles,

    /// <summary>A list: icon and name on one line, in columns.</summary>
    List,
}

/// <summary>How an opened category's shortcuts appear.</summary>
public enum StripAnimation
{
    /// <summary>They spring out of the category button.</summary>
    Spring,

    /// <summary>They slide in from the dock one after another.</summary>
    Cascade,

    /// <summary>The whole band grows out of the category button.</summary>
    Zoom,

    /// <summary>They pop in a wave spreading from the category button.</summary>
    Wave,

    /// <summary>A soft fade.</summary>
    Fade,

    None,
}

/// <summary>Kind of a user-managed slot on the dock (fixed items such as the recycle bin are not slots).</summary>
public enum DockSlotKind
{
    Shortcut,
    Category,
    Separator,
}

/// <summary>Categories created by the automatic classifier. <see cref="None"/> means user-created.</summary>
public enum BuiltInCategory
{
    None,
    Folders,
    Games,
    Internet,
    Media,
    Development,
    Office,
    Applications,
}

public static class DockModeExtensions
{
    public static DockOrientation Orientation(this DockMode mode) =>
        mode is DockMode.Left or DockMode.Right ? DockOrientation.Vertical : DockOrientation.Horizontal;

    public static bool IsDocked(this DockMode mode) => mode != DockMode.Island;
}
