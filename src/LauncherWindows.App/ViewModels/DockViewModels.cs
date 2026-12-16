using LauncherWindows.App.Services;
using LauncherWindows.Core.Cataloging;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;

namespace LauncherWindows.App.ViewModels;

/// <summary>Display data for one dock item; the view only turns this into controls.</summary>
public sealed record DockItemViewModel(
    DockItem Item,
    string Title,
    ShortcutEntry? Shortcut,
    Category? Category,
    IReadOnlyList<ShortcutEntry> Preview);

public static class DockViewModel
{
    public const int CategoryPreviewCount = 3;

    public static IReadOnlyList<DockItemViewModel> Build(CatalogService catalog, Localizer loc)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(loc);
        var result = new List<DockItemViewModel>();
        foreach (var item in DockComposer.Compose(catalog.Catalog))
        {
            switch (item.Kind)
            {
                case DockItemKind.Shortcut when catalog.FindShortcut(item.RefId) is { } shortcut:
                    result.Add(new DockItemViewModel(item, shortcut.Title, shortcut, null, []));
                    break;
                case DockItemKind.Category when catalog.FindCategory(item.RefId) is { } category:
                    var members = catalog.ShortcutsIn(category.Id);
                    var title = loc.Format("Dock_CategoryTooltip", loc.CategoryName(category), members.Count);
                    result.Add(new DockItemViewModel(item, title, null, category, members.Take(CategoryPreviewCount).ToList()));
                    break;
                case DockItemKind.Separator:
                    result.Add(new DockItemViewModel(item, loc["Dock_Separator"], null, null, []));
                    break;
                case DockItemKind.RecycleBin:
                    result.Add(new DockItemViewModel(item, loc["Dock_RecycleBin"], null, null, []));
                    break;
                case DockItemKind.Settings:
                    result.Add(new DockItemViewModel(item, loc["Dock_Settings"], null, null, []));
                    break;
            }
        }

        return result;
    }
}
