namespace LauncherWindows.Core.Model;

/// <summary>Everything persisted between sessions (serialized to state.json).</summary>
public sealed class UserState
{
    /// <summary>Bump when the persisted shape changes, and add a migration step in the store.</summary>
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public Catalog Catalog { get; set; } = new();

    public LayoutState Layout { get; set; } = new();

    public AppSettings Settings { get; set; } = new();

    /// <summary>Repairs out-of-range or missing values (hand-edited or older files).</summary>
    public void Normalize()
    {
        Catalog ??= new Catalog();
        Catalog.Shortcuts ??= [];
        Catalog.Categories ??= [];
        Catalog.Dock ??= [];
        Layout ??= new LayoutState();
        Layout.EdgePosition = double.IsFinite(Layout.EdgePosition) ? Math.Clamp(Layout.EdgePosition, 0, 1) : 0.5;
        Settings ??= new AppSettings();
        Settings.Normalize();

        var shortcutIds = Catalog.Shortcuts.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var categoryIds = Catalog.Categories.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var shortcut in Catalog.Shortcuts)
        {
            if (shortcut.CategoryId is not null && !categoryIds.Contains(shortcut.CategoryId))
            {
                shortcut.CategoryId = null;
            }
        }

        Catalog.Dock.RemoveAll(slot => slot.Kind switch
        {
            DockSlotKind.Shortcut => !shortcutIds.Contains(slot.RefId),
            DockSlotKind.Category => !categoryIds.Contains(slot.RefId),
            _ => false,
        });
    }
}

public sealed class LayoutState
{
    public DockMode Mode { get; set; } = DockMode.Bottom;

    /// <summary>Top-left of the dock in island mode, in physical screen pixels.</summary>
    public int IslandX { get; set; }

    public int IslandY { get; set; }

    public bool HasIslandPosition { get; set; }

    /// <summary>
    /// Where a docked bar sits along its edge: 0 = left/top end, 1 = right/bottom end, 0.5 = centred.
    /// </summary>
    public double EdgePosition { get; set; } = 0.5;

    /// <summary>A point on the monitor the dock was last on (physical pixels), used to pick the monitor at restore.</summary>
    public int AnchorX { get; set; }

    public int AnchorY { get; set; }

    public bool HasAnchor { get; set; }
}

public sealed class AppSettings
{
    public const int IconSizeMin = 32;
    public const int IconSizeMax = 64;
    public const int IconSizeDefault = 40;
    public const int ScaleMin = 75;
    public const int ScaleMax = 150;
    public const int ScaleDefault = 100;
    public const int TransparencyMin = 0;
    public const int TransparencyMax = 100;

    /// <summary>The system's own glass look; lower is more opaque, higher more see-through.</summary>
    public const int TransparencyDefault = 50;
    public const int BlurMin = 0;
    public const int BlurMax = 30;

    public static readonly IReadOnlyList<string> SupportedLanguages = ["en-US", "fr-FR"];

    public string Language { get; set; } = DefaultLanguage();

    public bool AlwaysOnTop { get; set; } = true;

    public bool HideDesktopIcons { get; set; }

    public bool StartWithWindows { get; set; }

    /// <summary>Show the shortcut name as soon as the pointer is over it (no tooltip delay).</summary>
    public bool InstantTooltips { get; set; } = true;

    /// <summary>Keep the launcher in step with the desktop: new desktop items are added automatically.</summary>
    public bool SyncDesktop { get; set; } = true;

    public BackdropKind Backdrop { get; set; } = BackdropKind.Acrylic;

    /// <summary>Glass transparency, 0 (opaque) to 100 (clear); <see cref="TransparencyDefault"/> is the system look.</summary>
    public int Transparency { get; set; } = TransparencyDefault;

    /// <summary>Blur of the desktop behind "clear glass", in DIPs (0 = sharp).</summary>
    public int Blur { get; set; }

    public StripLayout StripLayout { get; set; } = StripLayout.Icons;

    public StripAnimation StripAnimation { get; set; } = StripAnimation.Spring;

    /// <summary>Base icon size in DIPs, before <see cref="ScalePercent"/>.</summary>
    public int IconSize { get; set; } = IconSizeDefault;

    public int ScalePercent { get; set; } = ScaleDefault;

    public bool FirstRunCompleted { get; set; }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public void Normalize()
    {
        IconSize = Math.Clamp(IconSize, IconSizeMin, IconSizeMax);
        ScalePercent = Math.Clamp(ScalePercent, ScaleMin, ScaleMax);
        Transparency = Math.Clamp(Transparency, TransparencyMin, TransparencyMax);
        Blur = Math.Clamp(Blur, BlurMin, BlurMax);
        if (!SupportedLanguages.Contains(Language, StringComparer.OrdinalIgnoreCase))
        {
            Language = DefaultLanguage();
        }
    }

    public static string DefaultLanguage() =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fr" ? "fr-FR" : "en-US";
}
