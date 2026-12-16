using LauncherWindows.App.ViewModels;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LauncherWindows.App.Views;

/// <summary>
/// "Organize categories": categories on the left, shortcuts on the right. Everything is done with
/// context menus and by dragging shortcuts onto a category.
/// </summary>
internal sealed class CatalogWindow : AuxiliaryWindow
{
    private const double RowIconSize = 24;

    private readonly CatalogView _view = new();
    private List<string> _draggedIds = [];
    private (CatalogFilterKind Kind, string? Id) _selection = (CatalogFilterKind.All, null);
    private bool _refreshing;

    public CatalogWindow(AppController app)
        : base(app, new SizeD(780, 560))
    {
        Body.Content = _view;
        _view.CategoryList.SelectionChanged += (_, _) =>
        {
            if (!_refreshing && _view.CategoryList.SelectedItem is ListViewItem { Tag: CategoryRow row })
            {
                _selection = (row.Kind, row.CategoryId);
                RenderShortcuts(row);
            }
        };
        _view.ShortcutList.DragItemsStarting += (_, e) =>
        {
            _draggedIds = e.Items.OfType<ListViewItem>().Select(i => ((ShortcutRow)i.Tag).Entry.Id).ToList();
            e.Data.SetText(string.Join('\n', _draggedIds));
            e.Data.RequestedOperation = DataPackageOperation.Move;
        };
        _view.ShortcutList.DragItemsCompleted += (_, _) => _draggedIds = [];
        _view.NewCategoryButton.Click += async (_, _) => await NewCategoryAsync();
        _view.CategoryList.ContextFlyout = BackgroundMenu();
    }

    public override void ApplyStrings()
    {
        var loc = App.Loc;
        SetHeader(loc["Catalog_Title"]);
        _view.HelpText.Text = loc["Catalog_Help"];
        _view.CategoriesHeader.Text = loc["Catalog_Categories"];
        _view.ShortcutsHeader.Text = loc["Catalog_Shortcuts"];
        _view.EmptyText.Text = loc["Catalog_EmptyList"];
        DockVisuals.SetLabel(_view.NewCategoryButton, loc["Menu_NewCategory"]);
        Refresh();
    }

    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var rows = CatalogViewModel.Categories(App.Catalog, App.Loc);
            _view.CategoryList.Items.Clear();
            ListViewItem? selected = null;
            foreach (var row in rows)
            {
                var item = CategoryItem(row);
                _view.CategoryList.Items.Add(item);
                if (row.Kind == _selection.Kind && row.CategoryId == _selection.Id)
                {
                    selected = item;
                }
            }

            selected ??= (ListViewItem)_view.CategoryList.Items[0];
            _view.CategoryList.SelectedItem = selected;
            var selectedRow = (CategoryRow)selected.Tag;
            _selection = (selectedRow.Kind, selectedRow.CategoryId);
            RenderShortcuts(selectedRow);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private ListViewItem CategoryItem(CategoryRow row)
    {
        var loc = App.Loc;
        var glyph = row.Kind switch
        {
            CatalogFilterKind.All => "\uE71D",
            CatalogFilterKind.Uncategorized => "\uE8A9",
            _ => DockVisuals.FolderGlyph,
        };
        var content = new Grid { ColumnSpacing = 10 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16 });
        var name = new TextBlock { Text = row.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(name, 1);
        content.Children.Add(name);
        if (row.IsPinned)
        {
            var pin = new FontIcon { Glyph = DockVisuals.PinGlyph, FontSize = 12, Opacity = 0.8 };
            DockVisuals.SetLabel(pin, loc["Catalog_OnDock"]);
            Grid.SetColumn(pin, 2);
            content.Children.Add(pin);
        }

        var count = new TextBlock { Text = row.Count.ToString(App.Loc.Culture), Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(count, 3);
        content.Children.Add(count);

        var item = new ListViewItem { Content = content, Tag = row, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var accessibleName = row.IsPinned ? $"{row.Name}, {row.Count}, {loc["Catalog_OnDock"]}" : $"{row.Name}, {row.Count}";
        AutomationProperties.SetName(item, accessibleName);

        if (row.Kind != CatalogFilterKind.All)
        {
            item.AllowDrop = true;
            item.DragOver += (_, e) =>
            {
                if (_draggedIds.Count > 0)
                {
                    e.AcceptedOperation = DataPackageOperation.Move;
                    e.DragUIOverride.Caption = loc.Format("Catalog_MoveTo", row.Name);
                }
            };
            item.Drop += (_, _) =>
            {
                var ids = _draggedIds;
                _draggedIds = [];
                foreach (var id in ids)
                {
                    App.Catalog.MoveShortcut(id, row.CategoryId);
                }

                App.OnCatalogChanged();
            };
        }

        if (row.Kind == CatalogFilterKind.Category)
        {
            item.ContextFlyout = CategoryMenu(row);
        }

        return item;
    }

    private void RenderShortcuts(CategoryRow filter)
    {
        var rows = CatalogViewModel.Shortcuts(App.Catalog, App.Loc, filter);
        _view.ShortcutList.Items.Clear();
        foreach (var row in rows)
        {
            _view.ShortcutList.Items.Add(ShortcutItem(row));
        }

        _view.EmptyText.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private ListViewItem ShortcutItem(ShortcutRow row)
    {
        var loc = App.Loc;
        var content = new Grid { ColumnSpacing = 12, Padding = new Thickness(0, 4, 0, 4) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        content.Children.Add(DockVisuals.Icon(row.Entry, RowIconSize, RasterScale, App.IconCache));

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = row.Entry.Title, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock
        {
            Text = row.CategoryName ?? loc["Catalog_Uncategorized"],
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            Opacity = 0.6,
        });
        Grid.SetColumn(text, 1);
        content.Children.Add(text);

        var status = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Opacity = row.IsPinned ? 0.9 : 0.5 };
        if (row.IsPinned)
        {
            status.Children.Add(new FontIcon { Glyph = DockVisuals.PinGlyph, FontSize = 12 });
        }

        status.Children.Add(new TextBlock
        {
            Text = row.IsPinned ? loc["Catalog_OnDock"] : loc["Catalog_CatalogOnly"],
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        });
        Grid.SetColumn(status, 2);
        content.Children.Add(status);

        var item = new ListViewItem { Content = content, Tag = row, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(item, $"{row.Entry.Title}, {(row.IsPinned ? loc["Catalog_OnDock"] : loc["Catalog_CatalogOnly"])}");
        item.ContextFlyout = ShortcutMenu(row);
        item.DoubleTapped += (_, _) => App.Launch(row.Entry);
        return item;
    }

    // ---- Context menus ----

    private MenuFlyout BackgroundMenu()
    {
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            menu.Items.Add(DockVisuals.MenuItem(App.Loc["Menu_NewCategory"], () => _ = NewCategoryAsync(), "\uE710"));
        };
        return menu;
    }

    private MenuFlyout CategoryMenu(CategoryRow row)
    {
        var loc = App.Loc;
        var menu = new MenuFlyout();
        menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Rename"], () => _ = RenameAsync(row), "\uE8AC"));
        menu.Items.Add(row.IsPinned
            ? DockVisuals.MenuItem(loc["Menu_RemoveFromDock"], () => App.Unpin(DockSlotKind.Category, row.CategoryId!), "\uE77A")
            : DockVisuals.MenuItem(loc["Menu_PinToDock"], () => App.Pin(DockSlotKind.Category, row.CategoryId!), DockVisuals.PinGlyph));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Dissolve"], () => App.DissolveCategory(row.CategoryId!), "\uE8C6"));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(DockVisuals.MenuItem(loc["Menu_NewCategory"], () => _ = NewCategoryAsync(), "\uE710"));
        return menu;
    }

    private MenuFlyout ShortcutMenu(ShortcutRow row)
    {
        var loc = App.Loc;
        var menu = new MenuFlyout();
        menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Open"], () => App.Launch(row.Entry), "\uE8A7"));
        menu.Items.Add(DockVisuals.MenuItem(loc["Menu_OpenLocation"], () => App.Services.Launcher.OpenContainingFolder(row.Entry), "\uE838"));
        menu.Items.Add(new MenuFlyoutSeparator());

        var moveTo = new MenuFlyoutSubItem { Text = loc["Menu_MoveTo"], Icon = new FontIcon { Glyph = "\uE8DE" } };
        var none = new RadioMenuFlyoutItem { Text = loc["Menu_NoCategory"], GroupName = "move", IsChecked = row.Entry.CategoryId is null };
        none.Click += (_, _) => MoveSelectedOr(row, null);
        moveTo.Items.Add(none);
        moveTo.Items.Add(new MenuFlyoutSeparator());
        foreach (var category in App.Catalog.Catalog.Categories.OrderBy(c => loc.CategoryName(c), StringComparer.CurrentCultureIgnoreCase))
        {
            var target = new RadioMenuFlyoutItem { Text = loc.CategoryName(category), GroupName = "move", IsChecked = row.Entry.CategoryId == category.Id };
            target.Click += (_, _) => MoveSelectedOr(row, category.Id);
            moveTo.Items.Add(target);
        }

        menu.Items.Add(moveTo);
        menu.Items.Add(row.IsPinned
            ? DockVisuals.MenuItem(loc["Menu_RemoveFromDock"], () => App.Unpin(DockSlotKind.Shortcut, row.Entry.Id), "\uE77A")
            : DockVisuals.MenuItem(loc["Menu_PinToDock"], () => App.Pin(DockSlotKind.Shortcut, row.Entry.Id), DockVisuals.PinGlyph));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(DockVisuals.MenuItem(loc["Menu_RemoveFromLauncher"], () => App.RemoveShortcut(row.Entry.Id), "\uE74D"));
        return menu;
    }

    /// <summary>"Move to" applies to the whole selection when the clicked row is part of it.</summary>
    private void MoveSelectedOr(ShortcutRow clicked, string? categoryId)
    {
        var selected = _view.ShortcutList.SelectedItems.OfType<ListViewItem>().Select(i => (ShortcutRow)i.Tag).ToList();
        var targets = selected.Any(r => r.Entry.Id == clicked.Entry.Id) ? selected : [clicked];
        foreach (var row in targets)
        {
            App.Catalog.MoveShortcut(row.Entry.Id, categoryId);
        }

        App.OnCatalogChanged();
    }

    // ---- Dialogs ----

    private async Task NewCategoryAsync()
    {
        var name = await PromptAsync(App.Loc["Catalog_NewTitle"], App.Loc["Catalog_DefaultNewName"]);
        if (name is not null)
        {
            var category = App.CreateCategory(name);
            _selection = (CatalogFilterKind.Category, category.Id);
            Refresh();
        }
    }

    private async Task RenameAsync(CategoryRow row)
    {
        var name = await PromptAsync(App.Loc["Catalog_RenameTitle"], row.Name);
        if (name is not null && row.CategoryId is not null)
        {
            App.RenameCategory(row.CategoryId, name);
        }
    }

    private async Task<string?> PromptAsync(string title, string initial)
    {
        var loc = App.Loc;
        var box = new TextBox { Text = initial, PlaceholderText = loc["Catalog_NamePlaceholder"], SelectionStart = 0, SelectionLength = initial.Length };
        AutomationProperties.SetName(box, loc["Catalog_NamePlaceholder"]);
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = title,
            Content = box,
            PrimaryButtonText = loc["Common_OK"],
            CloseButtonText = loc["Settings_Cancel"],
            DefaultButton = ContentDialogButton.Primary,
        };
        box.Loaded += (_, _) => box.Focus(FocusState.Programmatic);
        var result = await dialog.ShowAsync();
        var text = box.Text.Trim();
        return result == ContentDialogResult.Primary && text.Length > 0 ? text : null;
    }
}
