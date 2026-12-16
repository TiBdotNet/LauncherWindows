using CatalogModel = LauncherWindows.Core.Model.Catalog;
using LauncherWindows.Core.Cataloging;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Xunit;

namespace LauncherWindows.Tests;

public class CatalogTests
{
    private static ShortcutDescriptor Exe(string path, string args = "") =>
        new() { Title = Path.GetFileNameWithoutExtension(path), TargetPath = path, Arguments = args };

    [Fact]
    public void AddOrGet_DeduplicatesByNormalizedPathAndArguments()
    {
        var service = new CatalogService(new CatalogModel());
        var first = service.AddOrGet(Exe(@"C:\Apps\Tool.exe"), out var r1);
        var second = service.AddOrGet(Exe(@"c:/apps/TOOL.EXE"), out var r2);
        var third = service.AddOrGet(Exe(@"C:\Apps\Tool.exe", "--other"), out var r3);

        Assert.Equal(AddResult.Added, r1);
        Assert.Equal(AddResult.AlreadyPresent, r2);
        Assert.Same(first, second);
        Assert.Equal(AddResult.Added, r3);
        Assert.Equal(2, service.Catalog.Shortcuts.Count);
    }

    [Fact]
    public void AddOrGet_DeduplicatesInternetShortcutsByUrl()
    {
        var service = new CatalogService(new CatalogModel());
        service.AddOrGet(new ShortcutDescriptor { Title = "a", TargetPath = @"C:\Desk\a.url", Url = "https://example.com/" }, out _);
        service.AddOrGet(new ShortcutDescriptor { Title = "b", TargetPath = @"C:\Other\b.url", Url = "HTTPS://EXAMPLE.COM" }, out var result);
        Assert.Equal(AddResult.AlreadyPresent, result);
    }

    [Fact]
    public void DropOnDock_PinsOnce_AndInsertsAtIndex()
    {
        var service = new CatalogService(new CatalogModel());
        service.DropOnDock(Exe(@"C:\a.exe"));
        service.DropOnDock(Exe(@"C:\b.exe"));
        var again = service.DropOnDock(Exe(@"C:\A.EXE"));
        service.DropOnDock(Exe(@"C:\c.exe"), insertIndex: 0);

        Assert.Equal(AddResult.AlreadyPresent, again);
        Assert.Equal(3, service.Catalog.Dock.Count);
        Assert.Equal("c", service.FindShortcut(service.Catalog.Dock[0].RefId)!.Title);
    }

    [Fact]
    public void DropOnDock_ExistingCatalogOnlyShortcut_GetsPinned()
    {
        var service = new CatalogService(new CatalogModel());
        var entry = service.AddOrGet(Exe(@"C:\a.exe"), out _);
        Assert.False(service.IsPinned(DockSlotKind.Shortcut, entry.Id));
        service.DropOnDock(Exe(@"C:\a.exe"));
        Assert.True(service.IsPinned(DockSlotKind.Shortcut, entry.Id));
    }

    [Fact]
    public void MergeImport_ClassifiesIntoBuiltInCategories_PinnedOncePerCategory()
    {
        var service = new CatalogService(new CatalogModel());
        var added = service.MergeImport(
        [
            Exe(@"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            Exe(@"C:\Program Files\Mozilla Firefox\firefox.exe"),
            Exe(@"C:\Program Files (x86)\Steam\steam.exe"),
            new ShortcutDescriptor { Title = "Docs", TargetPath = @"C:\Users\me\Documents", IsDirectory = true },
        ]);

        Assert.Equal(4, added);
        Assert.Equal(3, service.Catalog.Categories.Count);
        Assert.Equal(3, service.Catalog.Dock.Count);
        Assert.All(service.Catalog.Dock, slot => Assert.Equal(DockSlotKind.Category, slot.Kind));
        var internet = service.Catalog.Categories.Single(c => c.BuiltIn == BuiltInCategory.Internet);
        Assert.Equal(2, service.ShortcutsIn(internet.Id).Count);
    }

    [Fact]
    public void MergeImport_Twice_AddsNothingNew()
    {
        var service = new CatalogService(new CatalogModel());
        var items = new[] { Exe(@"C:\x\code.exe"), Exe(@"C:\x\vlc.exe") };
        Assert.Equal(2, service.MergeImport(items));
        Assert.Equal(0, service.MergeImport(items));
        Assert.Equal(2, service.Catalog.Shortcuts.Count);
    }

    [Fact]
    public void MergeImport_KeepsUserCategoryOfExistingShortcut()
    {
        var service = new CatalogService(new CatalogModel());
        var mine = service.CreateCategory("Mine");
        var entry = service.AddOrGet(Exe(@"C:\x\code.exe"), out _);
        service.MoveShortcut(entry.Id, mine.Id);

        service.MergeImport([Exe(@"C:\x\code.exe")]);
        Assert.Equal(mine.Id, entry.CategoryId);
    }

    [Fact]
    public void Dissolve_MovesMembersOutAndPutsThemOnDockInPlace()
    {
        var service = new CatalogService(new CatalogModel());
        var before = service.AddOrGet(Exe(@"C:\before.exe"), out _);
        service.Pin(DockSlotKind.Shortcut, before.Id);
        var category = service.CreateCategory("Group");
        var a = service.AddOrGet(Exe(@"C:\a.exe"), out _);
        var b = service.AddOrGet(Exe(@"C:\b.exe"), out _);
        service.MoveShortcut(a.Id, category.Id);
        service.MoveShortcut(b.Id, category.Id);

        service.DissolveCategory(category.Id);

        Assert.Empty(service.Catalog.Categories);
        Assert.Null(a.CategoryId);
        Assert.Equal([before.Id, a.Id, b.Id], service.Catalog.Dock.Select(s => s.RefId));
    }

    [Fact]
    public void RenameCategory_IgnoresBlankNames()
    {
        var service = new CatalogService(new CatalogModel());
        var category = service.CreateCategory("Old");
        service.RenameCategory(category.Id, "  New  ");
        service.RenameCategory(category.Id, "   ");
        Assert.Equal("New", category.Name);
    }

    [Fact]
    public void RemoveShortcut_RemovesFromCatalogAndDock()
    {
        var service = new CatalogService(new CatalogModel());
        service.DropOnDock(Exe(@"C:\a.exe"));
        var id = service.Catalog.Shortcuts[0].Id;
        service.RemoveShortcut(id);
        Assert.Empty(service.Catalog.Shortcuts);
        Assert.Empty(service.Catalog.Dock);
    }

    [Fact]
    public void Separators_CanBeAddedAndRemoved()
    {
        var service = new CatalogService(new CatalogModel());
        service.DropOnDock(Exe(@"C:\a.exe"));
        service.Pin(DockSlotKind.Separator, string.Empty);
        service.Pin(DockSlotKind.Separator, string.Empty);
        var separators = service.Catalog.Dock.Where(s => s.Kind == DockSlotKind.Separator).ToList();
        Assert.Equal(2, separators.Count);
        Assert.NotEqual(separators[0].RefId, separators[1].RefId);
        service.Unpin(DockSlotKind.Separator, separators[0].RefId);
        Assert.Equal(2, service.Catalog.Dock.Count);
    }

    [Fact]
    public void Composer_AppendsFixedItems_AndCollapsesSeparators()
    {
        var catalog = new CatalogModel();
        var service = new CatalogService(catalog);
        service.Pin(DockSlotKind.Separator, string.Empty);
        service.DropOnDock(Exe(@"C:\a.exe"));
        service.Pin(DockSlotKind.Separator, string.Empty);
        service.Pin(DockSlotKind.Separator, string.Empty);

        var kinds = DockComposer.Compose(catalog).Select(i => i.Kind).ToList();
        Assert.Equal([DockItemKind.Shortcut, DockItemKind.Separator, DockItemKind.RecycleBin, DockItemKind.Settings], kinds);
    }

    [Fact]
    public void Composer_EmptyDock_HasOnlyFixedItems()
    {
        var kinds = DockComposer.Compose(new CatalogModel()).Select(i => i.Kind).ToList();
        Assert.Equal([DockItemKind.RecycleBin, DockItemKind.Settings], kinds);
    }

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\steamapps\common\Game\game.exe", null, BuiltInCategory.Games)]
    [InlineData(@"C:\Users\me\Desktop\Game.url", "steam://rungameid/123", BuiltInCategory.Games)]
    [InlineData(@"C:\Program Files\Microsoft VS Code\Code.exe", null, BuiltInCategory.Development)]
    [InlineData(@"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE", null, BuiltInCategory.Office)]
    [InlineData(@"C:\Program Files\VideoLAN\VLC\vlc.exe", null, BuiltInCategory.Media)]
    [InlineData(@"C:\Users\me\Desktop\Site.url", "https://example.com", BuiltInCategory.Internet)]
    [InlineData(@"C:\Users\me\report.pdf", null, BuiltInCategory.Office)]
    [InlineData(@"C:\Tools\something.exe", null, BuiltInCategory.Applications)]
    public void CategoryRules_Classify(string target, string? url, BuiltInCategory expected)
    {
        var d = new ShortcutDescriptor { Title = Path.GetFileNameWithoutExtension(target), TargetPath = target, Url = url };
        Assert.Equal(expected, CategoryRules.Classify(d));
    }

    [Fact]
    public void CategoryRules_Directory_IsFolders()
    {
        var d = new ShortcutDescriptor { Title = "x", TargetPath = @"C:\x", IsDirectory = true };
        Assert.Equal(BuiltInCategory.Folders, CategoryRules.Classify(d));
    }

    [Fact]
    public void Normalize_DropsDanglingReferencesAndClampsSettings()
    {
        var state = new UserState();
        state.Catalog.Shortcuts.Add(new ShortcutEntry { Id = "s1", CategoryId = "missing" });
        state.Catalog.Dock.Add(DockSlot.ForShortcut("s1"));
        state.Catalog.Dock.Add(DockSlot.ForShortcut("gone"));
        state.Catalog.Dock.Add(DockSlot.ForCategory("gone"));
        state.Settings.IconSize = 999;
        state.Settings.ScalePercent = 10;
        state.Settings.Language = "xx-XX";

        state.Normalize();

        Assert.Null(state.Catalog.Shortcuts[0].CategoryId);
        Assert.Single(state.Catalog.Dock);
        Assert.Equal(AppSettings.IconSizeMax, state.Settings.IconSize);
        Assert.Equal(AppSettings.ScaleMin, state.Settings.ScalePercent);
        Assert.Contains(state.Settings.Language, AppSettings.SupportedLanguages);
    }

    private static ShortcutDescriptor Link(string lnk, string target) =>
        new() { Title = Path.GetFileNameWithoutExtension(lnk), TargetPath = target, SourcePath = lnk };

    [Fact]
    public void SyncDesktop_AddsNewItems_AndFilesWithoutShortcut()
    {
        var service = new CatalogService(new CatalogModel());
        var added = service.SyncDesktop(
        [
            Link(@"C:\Users\me\Desktop\VSCodePerso.lnk", @"C:\x\powershell.exe") with { Arguments = "code --profile Default" },
            Link(@"C:\Users\me\Desktop\VSCodePro.lnk", @"C:\x\powershell.exe") with { Arguments = "code --profile Pro" },
            Exe(@"C:\Users\me\Desktop\Stargate.mkv.xspf"),
        ]);

        Assert.Equal(3, added);
        Assert.Equal(0, service.SyncDesktop([Exe(@"C:\Users\me\Desktop\Stargate.mkv.xspf")]));
    }

    [Fact]
    public void SyncDesktop_DoesNotBringBackRemovedShortcut_ButExplicitImportDoes()
    {
        var service = new CatalogService(new CatalogModel());
        var link = Link(@"C:\Users\me\Desktop\Tool.lnk", @"C:\x\tool.exe");
        service.SyncDesktop([link]);
        service.RemoveShortcut(service.Catalog.Shortcuts.Single().Id);

        Assert.Equal(0, service.SyncDesktop([link]));
        Assert.Equal(1, service.MergeImport([link]));
        Assert.Empty(service.Catalog.DismissedSources);
    }

    [Fact]
    public void SyncDesktop_RemovedPrototypeEntryWithoutSource_StaysRemoved()
    {
        var service = new CatalogService(new CatalogModel());
        var legacy = service.AddOrGet(Exe(@"C:\x\tool.exe"), out _); // Migrated entries have no SourcePath.
        service.RemoveShortcut(legacy.Id);

        Assert.Equal(0, service.SyncDesktop([Link(@"C:\Users\me\Desktop\Tool.lnk", @"C:\x\tool.exe")]));
    }

    [Fact]
    public void SyncDesktop_InternetShortcutMigratedWithoutUrl_IsNotDuplicated()
    {
        var service = new CatalogService(new CatalogModel());
        var url = @"C:\Users\me\Desktop\Game.url";
        service.AddOrGet(Exe(url), out _); // Prototype kept the .url as target and no URL.

        var fresh = new ShortcutDescriptor { Title = "Game", TargetPath = url, SourcePath = url, Url = "steam://rungameid/1" };
        Assert.Equal(0, service.SyncDesktop([fresh]));
        Assert.Single(service.Catalog.Shortcuts);
    }

    [Fact]
    public void PinOrMove_InsertsNewItemAtIndex_AndMovesExistingOne()
    {
        var service = new CatalogService(new CatalogModel());
        var a = service.AddOrGet(Exe(@"C:\a.exe"), out _);
        var b = service.AddOrGet(Exe(@"C:\b.exe"), out _);
        var c = service.AddOrGet(Exe(@"C:\c.exe"), out _);
        service.Pin(DockSlotKind.Shortcut, a.Id);
        service.Pin(DockSlotKind.Shortcut, b.Id);

        service.PinOrMove(DockSlotKind.Shortcut, c.Id, 1);
        Assert.Equal([a.Id, c.Id, b.Id], service.Catalog.Dock.Select(s => s.RefId));

        service.PinOrMove(DockSlotKind.Shortcut, a.Id, null);
        Assert.Equal([c.Id, b.Id, a.Id], service.Catalog.Dock.Select(s => s.RefId));

        service.PinOrMove(DockSlotKind.Shortcut, a.Id, 0);
        Assert.Equal([a.Id, c.Id, b.Id], service.Catalog.Dock.Select(s => s.RefId));
        Assert.Equal(3, service.Catalog.Dock.Count);
    }
}
