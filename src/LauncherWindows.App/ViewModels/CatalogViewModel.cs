using LauncherWindows.App.Services;
using LauncherWindows.Core.Cataloging;
using LauncherWindows.Core.Model;

namespace LauncherWindows.App.ViewModels;

/// <summary>Which shortcuts the organizer lists on the right.</summary>
public enum CatalogFilterKind
{
    All,
    Uncategorized,
    Category,
}

public sealed record CategoryRow(CatalogFilterKind Kind, string? CategoryId, string Name, int Count, bool IsPinned, bool IsBuiltIn);

public sealed record ShortcutRow(ShortcutEntry Entry, bool IsPinned, string? CategoryName);

/// <summary>Display data for the "Organize categories" window.</summary>
public static class CatalogViewModel
{
    public static IReadOnlyList<CategoryRow> Categories(CatalogService catalog, Localizer loc)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(loc);
        var rows = new List<CategoryRow>
        {
            new(CatalogFilterKind.All, null, loc["Catalog_AllShortcuts"], catalog.Catalog.Shortcuts.Count, false, true),
            new(CatalogFilterKind.Uncategorized, null, loc["Catalog_Uncategorized"], catalog.ShortcutsIn(null).Count, false, true),
        };
        rows.AddRange(catalog.Catalog.Categories
            .Select(c => new CategoryRow(
                CatalogFilterKind.Category,
                c.Id,
                loc.CategoryName(c),
                catalog.ShortcutsIn(c.Id).Count,
                catalog.IsPinned(DockSlotKind.Category, c.Id),
                false))
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase));
        return rows;
    }

    public static IReadOnlyList<ShortcutRow> Shortcuts(CatalogService catalog, Localizer loc, CategoryRow? filter)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(loc);
        IEnumerable<ShortcutEntry> source = filter?.Kind switch
        {
            CatalogFilterKind.Uncategorized => catalog.ShortcutsIn(null),
            CatalogFilterKind.Category => catalog.ShortcutsIn(filter.CategoryId),
            _ => catalog.Catalog.Shortcuts,
        };

        return source
            .OrderBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new ShortcutRow(
                s,
                catalog.IsPinned(DockSlotKind.Shortcut, s.Id),
                s.CategoryId is { } id && catalog.FindCategory(id) is { } c ? loc.CategoryName(c) : null))
            .ToList();
    }
}
