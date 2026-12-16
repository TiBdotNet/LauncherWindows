using LauncherWindows.App.Chrome;
using LauncherWindows.App.Services;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LauncherWindows.App.Views;

/// <summary>
/// The fold-out band listing a category's shortcuts, shown above/below/beside the dock depending on its
/// orientation. It closes when it loses focus or when its category is clicked again.
/// </summary>
internal sealed class CategoryStripWindow : GlassWindow
{
    private const double MaxFraction = 0.8;

    private readonly AppController _app;
    private readonly Grid _grid = new();
    private DateTime _hiddenAt = DateTime.MinValue;
    private string? _hiddenCategoryId;
    private StripGrid? _plan;

    // Dragging a shortcut out of the band onto the dock. Followed by polling the cursor and the mouse button,
    // like the dock's own reordering (a Button keeps the pointer captured while pressed).
    private const double DragThresholdDip = 6;
    private readonly DispatcherQueueTimer _dragTimer;
    private DragGhostWindow? _ghost;
    private (Button Button, ShortcutEntry Entry)? _dragSource;
    private PointI _dragStart;
    private bool _dragging;
    private bool _suppressClick;

    public CategoryStripWindow(AppController app)
        : base(app.State.Settings.Backdrop, showInSwitchers: false)
    {
        _app = app;
        Title = "LauncherWindows";
        _dragTimer = DispatcherQueue.CreateTimer();
        _dragTimer.Interval = TimeSpan.FromMilliseconds(15);
        _dragTimer.Tick += (_, _) => OnDragTick();
        Closed += (_, _) =>
        {
            _dragTimer.Stop();
            _ghost?.Close();
        };
        Frame.Child = _grid;
        IsTopmost = true;

        Host.AllowDrop = true;
        Host.DragOver += (_, e) =>
        {
            if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                e.AcceptedOperation = DataPackageOperation.Link;
                e.DragUIOverride.Caption = _app.Loc["Strip_DropCaption"];
            }
        };
        Host.Drop += OnDrop;

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && IsShown)
            {
                Hide();
            }
        };
    }

    public string? CategoryId { get; private set; }

    public bool IsShown => AppWindow.IsVisible;

    /// <summary>
    /// True if the strip for this category was closed a moment ago by the click that is now asking to
    /// toggle it (focus moves to the dock before the click lands), so the click must not reopen it.
    /// </summary>
    public bool WasJustClosed(string categoryId) =>
        _hiddenCategoryId == categoryId && (DateTime.UtcNow - _hiddenAt).TotalMilliseconds < 300;

    public void Hide()
    {
        if (!IsShown)
        {
            return;
        }

        EndDrag();
        _hiddenAt = DateTime.UtcNow;
        _hiddenCategoryId = CategoryId;
        CategoryId = null;
        AppWindow.Hide();
        _app.Dock?.SetCategoryOpen(null);
    }

    public void ShowFor(Category category, DockWindow dock, FrameworkElement anchor)
    {
        var opening = !IsShown || CategoryId != category.Id;
        CategoryId = category.Id;
        SetBackdrop(_app.State.Settings.Backdrop);
        Render(dock);

        var dockBounds = dock.ScreenBounds;
        var dockScale = dock.RasterScale;
        var center = anchor.TransformToVisual(null).TransformPoint(new Windows.Foundation.Point(anchor.ActualWidth / 2, anchor.ActualHeight / 2));
        var anchorPoint = new PointI(dockBounds.X + (int)(center.X * dockScale), dockBounds.Y + (int)(center.Y * dockScale));
        var work = WorkAreaAt(dockBounds.Center);

        var size = dock.Metrics.MeasureStrip(_plan!).ToPixels(dockScale);
        var rect = DockLayoutEngine.PlaceStrip(dockBounds, size, dock.Mode, anchorPoint, work, (int)Math.Round(8 * dockScale));
        MoveAndResize(rect);
        if (opening && Content is UIElement root)
        {
            // Lay out now so each shortcut's place is known, then play the chosen opening from the category button.
            root.UpdateLayout();
            var origin = new Windows.Foundation.Point((anchorPoint.X - rect.X) / dockScale, (anchorPoint.Y - rect.Y) / dockScale);
            Motion.Open(_app.State.Settings.StripAnimation, _grid, _grid.Children.OfType<FrameworkElement>().ToList(), origin, root);
        }

        AppWindow.Show(true);
        BringToFront();
        dock.SetCategoryOpen(category.Id);
    }

    /// <summary>Re-renders in place (catalog changed while open).</summary>
    public void Refresh()
    {
        if (IsShown && CategoryId is not null && _app.Dock is { } dock && _app.Catalog.FindCategory(CategoryId) is { } category
            && dock.CategoryButton(category.Id) is { } anchor)
        {
            ShowFor(category, dock, anchor);
        }
        else if (IsShown)
        {
            Hide();
        }
    }

    private void Render(DockWindow dock)
    {
        var m = dock.Metrics;
        var work = WorkAreaAt(dock.ScreenBounds.Center);
        var members = _app.Catalog.ShortcutsIn(CategoryId);
        var layout = members.Count == 0 ? StripLayout.Icons : _app.State.Settings.StripLayout;
        var plan = m.PlanStrip(layout, members.Count, dock.Mode.Orientation(), work.Width * MaxFraction / dock.RasterScale, work.Height * MaxFraction / dock.RasterScale);
        _plan = plan;

        Frame.Padding = new Thickness(m.Padding);
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.RowSpacing = m.Spacing;
        _grid.ColumnSpacing = m.Spacing;
        for (var c = 0; c < plan.Columns; c++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(plan.CellWidth) });
        }

        for (var r = 0; r < plan.Rows; r++)
        {
            _grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(plan.CellHeight) });
        }

        if (members.Count == 0)
        {
            var info = DockVisuals.Button(m, _app.Loc["Strip_Empty"], DockVisuals.Glyph(DockVisuals.InfoGlyph, m.GlyphSize));
            info.Click += (_, _) => _app.ToggleCatalog();
            _grid.Children.Add(info);
            return;
        }

        var scale = dock.RasterScale;
        for (var i = 0; i < members.Count; i++)
        {
            var entry = members[i];
            var button = layout == StripLayout.Icons
                ? DockVisuals.ShortcutButton(m, entry, scale, _app.IconCache)
                : DockVisuals.LabeledShortcutButton(m, entry, plan.CellWidth, plan.CellHeight, stacked: layout == StripLayout.Tiles, scale, _app.IconCache);
            AttachDragOut(button, entry);
            button.Click += (_, _) =>
            {
                if (_suppressClick)
                {
                    return;
                }

                Hide();
                _app.Launch(entry);
            };
            button.ContextFlyout = BuildMenu(entry);
            var (column, row) = plan.CellOf(i);
            Grid.SetColumn(button, column);
            Grid.SetRow(button, row);
            _grid.Children.Add(button);
        }
    }

    // ---- Drag a shortcut onto the dock ----

    private void AttachDragOut(Button button, ShortcutEntry entry)
    {
        void Track()
        {
            if (_dragging || !Win32.IsPrimaryButtonDown())
            {
                return;
            }

            _dragSource = (button, entry);
            _dragStart = Win32.CursorPosition();
            _dragTimer.Start();
        }

        button.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => Track()), true);
        button.RegisterPropertyChangedCallback(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase.IsPressedProperty, (_, _) =>
        {
            if (button.IsPressed && _dragSource is null)
            {
                Track();
            }
        });
    }

    private void OnDragTick()
    {
        if (_dragSource is not { } source || _app.Dock is not { } dock)
        {
            EndDrag();
            return;
        }

        var cursor = Win32.CursorPosition();
        if (!Win32.IsPrimaryButtonDown())
        {
            if (_dragging && dock.TryGetDropSlot(cursor, out var slot))
            {
                var entryId = source.Entry.Id;
                EndDrag();
                Hide();
                _app.PinShortcutAt(entryId, slot);
            }
            else
            {
                EndDrag();
            }

            return;
        }

        if (!_dragging)
        {
            var dx = (cursor.X - _dragStart.X) / RasterScale;
            var dy = (cursor.Y - _dragStart.Y) / RasterScale;
            if (Math.Sqrt((dx * dx) + (dy * dy)) < DragThresholdDip)
            {
                return;
            }

            _dragging = true;
            _suppressClick = true;
            source.Button.ReleasePointerCaptures(); // Un-press: no Click when the mouse is released.
            source.Button.Opacity = 0.4;
            _ghost ??= new DragGhostWindow(_app.State.Settings.Backdrop);
            _ghost.ShowFor(source.Entry, dock.Metrics, dock.RasterScale, _app.IconCache, cursor);
            AppServices.Log.LogInfo("Category band: drag to dock started");
        }

        _ghost?.MoveTo(cursor);
        dock.ShowDropMarker(cursor);
    }

    private void EndDrag()
    {
        _dragTimer.Stop();
        if (_dragSource is { } source)
        {
            source.Button.Opacity = 1;
        }

        _dragSource = null;
        if (_dragging)
        {
            _dragging = false;
            _ghost?.HideGhost();
            _app.Dock?.ShowDropMarker(null);
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => _suppressClick = false);
        }
    }

    private MenuFlyout BuildMenu(ShortcutEntry entry)
    {
        var loc = _app.Loc;
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Open"], () => { Hide(); _app.Launch(entry); }, "\uE8A7"));
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_OpenLocation"], () => _app.Services.Launcher.OpenContainingFolder(entry), "\uE838"));
            menu.Items.Add(new MenuFlyoutSeparator());
            var pinned = _app.Catalog.IsPinned(DockSlotKind.Shortcut, entry.Id);
            menu.Items.Add(pinned
                ? DockVisuals.MenuItem(loc["Menu_RemoveFromDock"], () => _app.Unpin(DockSlotKind.Shortcut, entry.Id), "\uE77A")
                : DockVisuals.MenuItem(loc["Menu_PinToDock"], () => _app.Pin(DockSlotKind.Shortcut, entry.Id), DockVisuals.PinGlyph));
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_RemoveFromCategory"], () => _app.MoveShortcut(entry.Id, null), "\uE8C6"));
        };
        return menu;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (CategoryId is null || !e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            await _app.AddDroppedAsync(items.Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)).ToList(), CategoryId, null);
        }
        finally
        {
            deferral.Complete();
        }
    }
}
