using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Layout;

public enum DockItemKind
{
    Shortcut,
    Category,
    Separator,
    RecycleBin,
    Settings,
}

/// <summary>One visual item of the dock, in display order.</summary>
public sealed record DockItem(DockItemKind Kind, string RefId, int SlotIndex)
{
    public DockVisualKind VisualKind => Kind == DockItemKind.Separator ? DockVisualKind.Separator : DockVisualKind.Button;
}

/// <summary>Turns the user's dock slots into the full list of visual items (fixed items appended).</summary>
public static class DockComposer
{
    public static IReadOnlyList<DockItem> Compose(Model.Catalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        var items = new List<DockItem>(catalog.Dock.Count + 3);
        for (var i = 0; i < catalog.Dock.Count; i++)
        {
            var slot = catalog.Dock[i];
            var kind = slot.Kind switch
            {
                DockSlotKind.Shortcut => DockItemKind.Shortcut,
                DockSlotKind.Category => DockItemKind.Category,
                _ => DockItemKind.Separator,
            };

            // Never render two separators in a row or a leading separator.
            if (kind == DockItemKind.Separator && (items.Count == 0 || items[^1].Kind == DockItemKind.Separator))
            {
                continue;
            }

            items.Add(new DockItem(kind, slot.RefId, i));
        }

        if (items.Count > 0 && items[^1].Kind != DockItemKind.Separator)
        {
            items.Add(new DockItem(DockItemKind.Separator, "fixed-separator", -1));
        }

        items.Add(new DockItem(DockItemKind.RecycleBin, "recycle-bin", -1));
        items.Add(new DockItem(DockItemKind.Settings, "settings", -1));
        return items;
    }

    public static IReadOnlyList<DockVisualKind> VisualKinds(IEnumerable<DockItem> items) =>
        items.Select(i => i.VisualKind).ToList();
}
