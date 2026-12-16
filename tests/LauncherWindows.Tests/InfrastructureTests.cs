using System.Xml.Linq;
using LauncherWindows.Core.Model;
using LauncherWindows.Infrastructure.Persistence;
using LauncherWindows.Infrastructure.Shell;
using Xunit;

namespace LauncherWindows.Tests;

public sealed class InfrastructureTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lw-tests-" + Guid.NewGuid().ToString("N"));

    public InfrastructureTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void StateStore_RoundTrips()
    {
        var store = new JsonStateStore(Path.Combine(_dir, "state.json"));
        var state = new UserState();
        state.Layout.Mode = DockMode.Left;
        state.Settings.ScalePercent = 125;
        state.Settings.Backdrop = BackdropKind.Mica;
        state.Catalog.Shortcuts.Add(new ShortcutEntry { Id = "a", Title = "A", TargetPath = @"C:\a.exe" });
        state.Catalog.Dock.Add(DockSlot.ForShortcut("a"));
        store.Save(state);

        var loaded = store.Load();
        Assert.Equal(DockMode.Left, loaded.Layout.Mode);
        Assert.Equal(125, loaded.Settings.ScalePercent);
        Assert.Equal(BackdropKind.Mica, loaded.Settings.Backdrop);
        Assert.Single(loaded.Catalog.Dock);
        Assert.Equal(UserState.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Contains("\"schemaVersion\": 1", File.ReadAllText(store.Location), StringComparison.Ordinal);
    }

    [Fact]
    public void StateStore_MissingFile_ReturnsDefaults()
    {
        var state = new JsonStateStore(Path.Combine(_dir, "none.json")).Load();
        Assert.False(state.Settings.FirstRunCompleted);
        Assert.Equal(DockMode.Bottom, state.Layout.Mode);
    }

    [Fact]
    public void StateStore_CorruptFile_IsBackedUpAndDefaultsReturned()
    {
        var path = Path.Combine(_dir, "state.json");
        File.WriteAllText(path, "{ not json");
        var state = new JsonStateStore(path).Load();
        Assert.NotNull(state);
        Assert.Single(Directory.GetFiles(_dir, "state.json.corrupt-*"));
    }

    [Fact]
    public void StateStore_Version0File_IsMigrated()
    {
        var path = Path.Combine(_dir, "state.json");
        File.WriteAllText(path, """{ "layout": { "mode": "top" }, "settings": { "iconSize": 48 } }""");
        var state = new JsonStateStore(path).Load();
        Assert.Equal(DockMode.Top, state.Layout.Mode);
        Assert.Equal(48, state.Settings.IconSize);
        Assert.Equal(UserState.CurrentSchemaVersion, state.SchemaVersion);
    }

    [Fact]
    public void StateStore_PrototypeItemsFormat_IsMigratedToCatalog()
    {
        var path = Path.Combine(_dir, "state.json");
        File.WriteAllText(path, """
            {
              "schemaVersion": 1,
              "items": [
                { "type": "recycleBin", "id": "bin", "title": "Recycle Bin" },
                { "type": "category", "id": "cat", "title": "Apps", "children": [
                  { "type": "shortcut", "id": "s1", "title": "Explorer", "targetPath": "C:\\WINDOWS\\explorer.exe", "workingDirectory": "C:\\WINDOWS", "iconPath": "C:\\WINDOWS\\explorer.exe" }
                ] },
                { "type": "separator", "id": "sep" },
                { "type": "shortcut", "id": "s2", "title": "Tool", "targetPath": "C:\\Tools\\tool.exe", "arguments": "-x" },
                { "type": "settings", "id": "gear" }
              ],
              "layout": { "mode": "Island", "monitorId": "1", "islandX": -1209, "islandY": 464, "iconSize": 64, "itemCount": 5 },
              "settings": { "alwaysOnTop": false, "backdrop": "Mica", "firstRunCompleted": true, "iconSize": 64, "scalePercent": 90, "uiLanguage": "fr-FR" }
            }
            """);

        var state = new JsonStateStore(path).Load();

        Assert.Equal(["Apps"], state.Catalog.Categories.Select(c => c.Name));
        Assert.Equal("cat", state.Catalog.Shortcuts.Single(s => s.Id == "s1").CategoryId);
        Assert.Equal(string.Empty, state.Catalog.Shortcuts.Single(s => s.Id == "s1").IconPath);
        Assert.Equal("-x", state.Catalog.Shortcuts.Single(s => s.Id == "s2").Arguments);
        Assert.Equal([DockSlotKind.Category, DockSlotKind.Separator, DockSlotKind.Shortcut], state.Catalog.Dock.Select(d => d.Kind));
        Assert.Equal(DockMode.Island, state.Layout.Mode);
        Assert.Equal(-1209, state.Layout.IslandX);
        Assert.False(state.Settings.AlwaysOnTop);
        Assert.Equal(BackdropKind.Mica, state.Settings.Backdrop);
        Assert.Equal(90, state.Settings.ScalePercent);
        Assert.Equal("fr-FR", state.Settings.Language);
        Assert.True(state.Settings.FirstRunCompleted);
    }

    [Fact]
    public void Describer_Folder_And_File_And_Url()
    {
        var describer = new ShortcutDescriber();
        var folder = describer.Describe(_dir)!;
        Assert.True(folder.IsDirectory);

        var file = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(file, "x");
        var described = describer.Describe(file)!;
        Assert.Equal("notes", described.Title);
        Assert.Equal(file, described.TargetPath);

        var url = Path.Combine(_dir, "Site.url");
        File.WriteAllText(url, "[InternetShortcut]\r\nURL=https://example.com/\r\n");
        var internet = describer.Describe(url)!;
        Assert.Equal("https://example.com/", internet.Url);
        Assert.Equal("Site", internet.Title);

        Assert.Null(describer.Describe(Path.Combine(_dir, "missing.exe")));
    }

    [Fact]
    public void Describer_ResolvesLnkTarget_ThroughSameDescriptorAsImport()
    {
        var target = Path.Combine(_dir, "tool.exe");
        File.WriteAllText(target, "not really an exe");
        var lnk = Path.Combine(_dir, "My Tool.lnk");
        new StartupFolderRegistrationForTest(lnk, target).Create();

        var d = new ShortcutDescriber().Describe(lnk)!;
        Assert.Equal("My Tool", d.Title);
        Assert.Equal(target, d.TargetPath, ignoreCase: true);
        Assert.Equal(lnk, d.SourcePath);
    }

    [Fact]
    public void Resources_EnglishAndFrench_HaveSameKeys()
    {
        static HashSet<string> Keys(string file) =>
            XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Strings", file))
                .Root!.Elements("data").Select(e => (string)e.Attribute("name")!).ToHashSet();

        var en = Keys("Resources.resx");
        var fr = Keys("Resources.fr-FR.resx");
        Assert.NotEmpty(en);
        Assert.Empty(en.Except(fr));
        Assert.Empty(fr.Except(en));
        foreach (var kind in Enum.GetNames<BuiltInCategory>())
        {
            Assert.Contains("Category_" + kind, en);
        }
    }

    [Fact]
    public void ApplyAlpha_OpaqueWhenNoAlpha_PremultipliesOtherwise()
    {
        var noAlpha = new byte[] { 10, 20, 30, 0 };
        ShellIconProvider.ApplyAlpha(noAlpha, premultiply: true);
        Assert.Equal(255, noAlpha[3]);

        var straight = new byte[] { 200, 100, 50, 128, 0, 0, 0, 0 };
        ShellIconProvider.ApplyAlpha(straight, premultiply: true);
        Assert.Equal(new byte[] { 100, 50, 25, 128 }, straight[..4]);
    }

    /// <summary>Writes a real .lnk using the same shell COM API as the startup registration.</summary>
    private sealed class StartupFolderRegistrationForTest(string linkPath, string target)
    {
        public void Create()
        {
            var (link, file) = Infrastructure.Native.ShellLinks.Create();
            link.SetPath(target);
            file.Save(linkPath, true);
        }
    }
}
