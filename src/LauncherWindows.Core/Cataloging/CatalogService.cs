using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Cataloging;

public enum AddResult
{
    Added,
    AlreadyPresent,
}

/// <summary>
/// All mutations of the catalog (shortcuts, categories, dock slots) go through here so that
/// import, drag-and-drop, onboarding and the organizer window share the same rules.
/// </summary>
public sealed class CatalogService(Model.Catalog catalog)
{
    public Model.Catalog Catalog { get; } = catalog ?? throw new ArgumentNullException(nameof(catalog));

    public ShortcutEntry? FindShortcut(string id) => Catalog.Shortcuts.Find(s => s.Id == id);

    public Category? FindCategory(string id) => Catalog.Categories.Find(c => c.Id == id);

    public ShortcutEntry? FindDuplicate(ShortcutDescriptor descriptor)
    {
        var key = ShortcutIdentity.KeyOf(descriptor);
        var source = ShortcutIdentity.NormalizePath(descriptor.SourcePath ?? string.Empty);
        return Catalog.Shortcuts.Find(s => ShortcutIdentity.KeyOf(s) == key || (source.Length > 0 && IsFromSource(s, source)));
    }

    /// <summary>
    /// Same desktop file: entries migrated from the prototype kept the .url/.lnk as target but lost the URL,
    /// so their identity key differs from a fresh description of the same file.
    /// </summary>
    private static bool IsFromSource(ShortcutEntry entry, string normalizedSource) =>
        ShortcutIdentity.NormalizePath(entry.SourcePath ?? string.Empty) == normalizedSource
        || ShortcutIdentity.NormalizePath(entry.TargetPath) == normalizedSource;

    public IReadOnlyList<ShortcutEntry> ShortcutsIn(string? categoryId) =>
        Catalog.Shortcuts.Where(s => s.CategoryId == categoryId).ToList();

    public bool IsPinned(DockSlotKind kind, string refId) =>
        Catalog.Dock.Exists(s => s.Kind == kind && s.RefId == refId);

    /// <summary>Adds the shortcut unless an equivalent one exists; returns the entry either way.</summary>
    public ShortcutEntry AddOrGet(ShortcutDescriptor descriptor, out AddResult result)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var existing = FindDuplicate(descriptor);
        if (existing is not null)
        {
            result = AddResult.AlreadyPresent;
            return existing;
        }

        var entry = descriptor.ToEntry();
        Catalog.Shortcuts.Add(entry);
        result = AddResult.Added;
        return entry;
    }

    /// <summary>
    /// Drag-and-drop onto the dock: add (deduplicated) and make sure it is visible on the dock.
    /// </summary>
    public AddResult DropOnDock(ShortcutDescriptor descriptor, int? insertIndex = null)
    {
        var entry = AddOrGet(descriptor, out var result);
        if (!IsPinned(DockSlotKind.Shortcut, entry.Id))
        {
            Pin(DockSlotKind.Shortcut, entry.Id, insertIndex);
        }

        return result;
    }

    /// <summary>
    /// Desktop import: new shortcuts are classified into built-in categories (created on demand and
    /// pinned to the dock as one slot each) instead of being piled onto the dock.
    /// </summary>
    public int MergeImport(IEnumerable<ShortcutDescriptor> descriptors) => Merge(descriptors, respectDismissed: false);

    /// <summary>Automatic desktop sync: like <see cref="MergeImport"/> but skips files the user removed from the launcher.</summary>
    public int SyncDesktop(IEnumerable<ShortcutDescriptor> descriptors) => Merge(descriptors, respectDismissed: true);

    private int Merge(IEnumerable<ShortcutDescriptor> descriptors, bool respectDismissed)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        var added = 0;
        foreach (var descriptor in descriptors)
        {
            var marks = DismissMarks(descriptor.SourcePath, descriptor.TargetPath, ShortcutIdentity.KeyOf(descriptor));
            if (marks.Any(Catalog.DismissedSources.Contains))
            {
                if (respectDismissed)
                {
                    continue;
                }

                Catalog.DismissedSources.RemoveAll(marks.Contains);
            }

            var entry = AddOrGet(descriptor, out var result);
            if (result == AddResult.AlreadyPresent)
            {
                continue;
            }

            added++;
            var category = GetOrCreateBuiltIn(CategoryRules.Classify(descriptor));
            entry.CategoryId = category.Id;
            if (!IsPinned(DockSlotKind.Category, category.Id))
            {
                Pin(DockSlotKind.Category, category.Id);
            }
        }

        return added;
    }

    public Category GetOrCreateBuiltIn(BuiltInCategory kind)
    {
        var category = Catalog.Categories.Find(c => c.BuiltIn == kind && kind != BuiltInCategory.None);
        if (category is null)
        {
            category = new Category { BuiltIn = kind };
            Catalog.Categories.Add(category);
        }

        return category;
    }

    public Category CreateCategory(string name, bool pin = true)
    {
        var category = new Category { Name = name.Trim() };
        Catalog.Categories.Add(category);
        if (pin)
        {
            Pin(DockSlotKind.Category, category.Id);
        }

        return category;
    }

    public void RenameCategory(string categoryId, string name)
    {
        var category = FindCategory(categoryId) ?? throw new KeyNotFoundException(categoryId);
        if (!string.IsNullOrWhiteSpace(name))
        {
            category.Name = name.Trim();
        }
    }

    /// <summary>
    /// Ungroups a category: its shortcuts become uncategorized. If the category was on the dock,
    /// its shortcuts take its place so nothing disappears from view.
    /// </summary>
    public void DissolveCategory(string categoryId)
    {
        var category = FindCategory(categoryId) ?? throw new KeyNotFoundException(categoryId);
        var members = ShortcutsIn(categoryId);
        var slotIndex = Catalog.Dock.FindIndex(s => s.Kind == DockSlotKind.Category && s.RefId == categoryId);
        if (slotIndex >= 0)
        {
            Catalog.Dock.RemoveAt(slotIndex);
            foreach (var member in members.Where(m => !IsPinned(DockSlotKind.Shortcut, m.Id)).Reverse())
            {
                Catalog.Dock.Insert(slotIndex, DockSlot.ForShortcut(member.Id));
            }
        }

        foreach (var member in members)
        {
            member.CategoryId = null;
        }

        Catalog.Categories.Remove(category);
    }

    public void MoveShortcut(string shortcutId, string? categoryId)
    {
        var shortcut = FindShortcut(shortcutId) ?? throw new KeyNotFoundException(shortcutId);
        if (categoryId is not null && FindCategory(categoryId) is null)
        {
            throw new KeyNotFoundException(categoryId);
        }

        shortcut.CategoryId = categoryId;
    }

    public void Pin(DockSlotKind kind, string refId, int? index = null)
    {
        if (kind != DockSlotKind.Separator && IsPinned(kind, refId))
        {
            return;
        }

        var slot = kind == DockSlotKind.Separator ? DockSlot.NewSeparator() : new DockSlot { Kind = kind, RefId = refId };
        if (index is int i && i >= 0 && i <= Catalog.Dock.Count)
        {
            Catalog.Dock.Insert(i, slot);
        }
        else
        {
            Catalog.Dock.Add(slot);
        }
    }

    /// <summary>
    /// Puts the item on the dock at <paramref name="index"/> (null: at the end of the user slots). An item that is
    /// already on the dock moves there instead of being added twice.
    /// </summary>
    public void PinOrMove(DockSlotKind kind, string refId, int? index)
    {
        var existing = Catalog.Dock.FindIndex(s => s.Kind == kind && s.RefId == refId);
        if (existing < 0)
        {
            Pin(kind, refId, index);
            return;
        }

        var target = index ?? Catalog.Dock.Count;
        MoveSlot(existing, target > existing ? target - 1 : target);
    }

    public void Unpin(DockSlotKind kind, string refId) =>
        Catalog.Dock.RemoveAll(s => s.Kind == kind && s.RefId == refId);

    public void MoveSlot(int from, int to)
    {
        if (from < 0 || from >= Catalog.Dock.Count)
        {
            return;
        }

        var slot = Catalog.Dock[from];
        Catalog.Dock.RemoveAt(from);
        Catalog.Dock.Insert(Math.Clamp(to, 0, Catalog.Dock.Count), slot);
    }

    /// <summary>Removes the shortcut from the launcher entirely (catalog and dock).</summary>
    public void RemoveShortcut(string shortcutId)
    {
        if (FindShortcut(shortcutId) is { } entry)
        {
            // Remember where it came from (file and identity) so the desktop sync does not bring it back.
            foreach (var mark in DismissMarks(entry.SourcePath, entry.TargetPath, ShortcutIdentity.KeyOf(entry)))
            {
                if (!Catalog.DismissedSources.Contains(mark))
                {
                    Catalog.DismissedSources.Add(mark);
                }
            }
        }

        Unpin(DockSlotKind.Shortcut, shortcutId);
        Catalog.Shortcuts.RemoveAll(s => s.Id == shortcutId);
    }

    /// <summary>A removal is remembered by source file and by identity key (prototype entries have no source file).</summary>
    private static List<string> DismissMarks(string? sourcePath, string targetPath, string identityKey)
    {
        var marks = new List<string> { identityKey };
        var source = ShortcutIdentity.NormalizePath(sourcePath ?? targetPath);
        if (source.Length > 0)
        {
            marks.Add("file:" + source);
        }

        return marks;
    }
}
