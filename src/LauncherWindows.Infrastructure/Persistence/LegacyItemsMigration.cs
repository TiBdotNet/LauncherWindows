using System.Text.Json;
using LauncherWindows.Core.Model;

namespace LauncherWindows.Infrastructure.Persistence;

/// <summary>
/// Converts the state written by the first prototype (a tree of dock "items" with nested category
/// children, and a "uiLanguage" setting) into the current catalog model, so existing users keep their dock.
/// </summary>
internal static class LegacyItemsMigration
{
    public static bool IsLegacy(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
        && !root.TryGetProperty("catalog", out _);

    public static UserState Convert(JsonElement root)
    {
        var state = new UserState();
        var catalog = state.Catalog;

        foreach (var item in root.GetProperty("items").EnumerateArray())
        {
            switch (Text(item, "type")?.ToUpperInvariant())
            {
                case "SHORTCUT":
                    var shortcut = ToShortcut(item, categoryId: null);
                    catalog.Shortcuts.Add(shortcut);
                    catalog.Dock.Add(DockSlot.ForShortcut(shortcut.Id));
                    break;
                case "CATEGORY":
                    var category = new Category { Id = Text(item, "id") ?? Ids.New(), Name = Text(item, "title") ?? string.Empty };
                    catalog.Categories.Add(category);
                    catalog.Dock.Add(DockSlot.ForCategory(category.Id));
                    if (item.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
                    {
                        catalog.Shortcuts.AddRange(children.EnumerateArray()
                            .Where(c => string.Equals(Text(c, "type"), "shortcut", StringComparison.OrdinalIgnoreCase))
                            .Select(c => ToShortcut(c, category.Id)));
                    }

                    break;
                case "SEPARATOR":
                    catalog.Dock.Add(DockSlot.NewSeparator());
                    break;
                default:
                    // Recycle bin and settings are fixed dock items now.
                    break;
            }
        }

        if (root.TryGetProperty("layout", out var layout) && layout.ValueKind == JsonValueKind.Object)
        {
            if (Enum.TryParse<DockMode>(Text(layout, "mode"), ignoreCase: true, out var mode))
            {
                state.Layout.Mode = mode;
            }

            if (Int(layout, "islandX") is int x && Int(layout, "islandY") is int y)
            {
                state.Layout.IslandX = x;
                state.Layout.IslandY = y;
                state.Layout.HasIslandPosition = true;
                state.Layout.AnchorX = x;
                state.Layout.AnchorY = y;
                state.Layout.HasAnchor = true;
            }
        }

        if (root.TryGetProperty("settings", out var settings) && settings.ValueKind == JsonValueKind.Object)
        {
            var s = state.Settings;
            s.AlwaysOnTop = Bool(settings, "alwaysOnTop") ?? s.AlwaysOnTop;
            s.HideDesktopIcons = Bool(settings, "hideDesktopIcons") ?? s.HideDesktopIcons;
            s.StartWithWindows = Bool(settings, "startWithWindows") ?? s.StartWithWindows;
            s.FirstRunCompleted = Bool(settings, "firstRunCompleted") ?? s.FirstRunCompleted;
            s.IconSize = Int(settings, "iconSize") ?? s.IconSize;
            s.ScalePercent = Int(settings, "scalePercent") ?? s.ScalePercent;
            s.Language = Text(settings, "uiLanguage") ?? Text(settings, "language") ?? s.Language;
            if (Enum.TryParse<BackdropKind>(Text(settings, "backdrop"), ignoreCase: true, out var backdrop))
            {
                s.Backdrop = backdrop;
            }
        }

        state.Normalize();
        return state;
    }

    private static ShortcutEntry ToShortcut(JsonElement item, string? categoryId)
    {
        var target = Text(item, "targetPath") ?? string.Empty;
        return new ShortcutEntry
        {
            Id = Text(item, "id") ?? Ids.New(),
            Title = Text(item, "title") ?? Path.GetFileNameWithoutExtension(target),
            TargetPath = target,
            Arguments = Text(item, "arguments") ?? string.Empty,
            WorkingDirectory = Text(item, "workingDirectory") ?? string.Empty,
            // The prototype stored the target itself as icon path; only keep real icon resources.
            IconPath = Text(item, "iconPath") is { } icon && !string.Equals(icon, target, StringComparison.OrdinalIgnoreCase) ? icon : string.Empty,
            IsDirectory = Directory.Exists(target),
            CategoryId = categoryId,
        };
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static bool? Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}
