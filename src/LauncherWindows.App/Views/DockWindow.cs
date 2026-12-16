using System.Numerics;
using LauncherWindows.App.Chrome;
using LauncherWindows.App.Services;
using LauncherWindows.App.ViewModels;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;

namespace LauncherWindows.App.Views;

/// <summary>
/// The dock: a frameless glass bar, moved with its handle (snapping to work-area edges) and resized from
/// its edges (which changes the launcher scale). Its size always derives from content and scale.
/// </summary>
internal sealed class DockWindow : GlassWindow
{
    private const int SnapThresholdDip = 24;
    private const int SnapHysteresisDip = 40;

    /// <summary>While sliding a docked bar along its edge, it locks to the centre within this distance.</summary>
    private const int CenterSnapDip = 16;

    private readonly AppController _app;
    private readonly StackPanel _panel = new();
    private readonly ChromeHandle _handle;
    private readonly Dictionary<string, Button> _categoryButtons = new(StringComparer.Ordinal);
    private readonly DispatcherQueueTimer _recycleTimer;

    private DockMetrics _metrics = DockMetrics.From(AppSettings.IconSizeDefault, AppSettings.ScaleDefault);
    private IReadOnlyList<DockItemViewModel> _items = [];
    private DockOrientation _builtOrientation = DockOrientation.Horizontal;
    private FontIcon? _binIcon;
    private Ellipse? _binBadge;
    private Button? _binButton;
    private long? _binCount;
    private bool _placed;
    private bool _auxiliaryWindowOpen;

    private ResizeEdges _resizeEdges;
    private bool _resizing;
    private int _resizeStartScale;
    private SizeI _resizeStartSize;
    private PointI _resizeStartCursor;

    // Reordering dock items by dragging them along the bar. The drag is followed by polling the cursor and
    // the mouse button: the item's Button captures the pointer on press, so its pointer events are unreliable.
    private const double ReorderThresholdDip = 6;
    private readonly List<(FrameworkElement Element, int Slot, double Start, double Length)> _reorderLayout = [];
    private readonly DispatcherQueueTimer _reorderTimer;
    private FrameworkElement? _reorderItem;
    private int _reorderFrom = -1;
    private PointI _reorderStartCursor;
    private double _reorderDelta;
    private bool _reordering;
    private bool _suppressClick;
    private readonly Dictionary<string, FanTile> _fans = new(StringComparer.Ordinal);

    /// <summary>Accent bar showing where an item dragged from a category band would land.</summary>
    private readonly Rectangle _dropMarker = new()
    {
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Visibility = Visibility.Collapsed,
        RadiusX = 1.5,
        RadiusY = 1.5,
    };

    public DockWindow(AppController app)
        : base(app.State.Settings.Backdrop, showInSwitchers: false)
    {
        _app = app;
        Title = "LauncherWindows";
        Frame.Child = _panel;
        _handle = CreateHandle();
        _panel.Children.Add(_handle);

        Host.AllowDrop = true;
        Host.DragOver += OnDragOver;
        Host.Drop += OnDrop;
        Host.PointerMoved += OnHostPointerMoved;
        Host.PointerExited += (_, _) => { if (!_resizing) { Host.SetCursor(null); } };
        Host.PointerPressed += OnHostPointerPressed;
        Host.PointerReleased += OnHostPointerReleased;
        Host.PointerCaptureLost += (_, _) => EndResize();
        Host.ContextFlyout = BuildDockMenu();
        Host.Children.Add(_dropMarker);

        _reorderTimer = DispatcherQueue.CreateTimer();
        _reorderTimer.Interval = TimeSpan.FromMilliseconds(15);
        _reorderTimer.Tick += (_, _) => OnReorderTick();

        _recycleTimer = DispatcherQueue.CreateTimer();
        _recycleTimer.Interval = TimeSpan.FromSeconds(3);
        _recycleTimer.Tick += (_, _) => RefreshRecycleBin();
        _recycleTimer.Start();

        Closed += (_, _) =>
        {
            _recycleTimer.Stop();
            _reorderTimer.Stop();
        };
    }

    private LayoutState Layout => _app.State.Layout;

    private AppSettings Settings => _app.State.Settings;

    public DockMode Mode => Layout.Mode;

    public DockMetrics Metrics => _metrics;

    /// <summary>Rebuilds every item (catalog, language, size or orientation changed) and re-places the window.</summary>
    public void Rebuild()
    {
        BuildContent();
        Place(null);
    }

    public void ApplyChrome()
    {
        SetBackdrop(Settings.Backdrop);
        UpdateTopmost();
    }

    /// <summary>The dock yields "always on top" while Settings or Organize is open so it never covers them.</summary>
    public void SetAuxiliaryWindowOpen(bool open)
    {
        _auxiliaryWindowOpen = open;
        UpdateTopmost();
    }

    public void UpdateTopmost() => IsTopmost = Settings.AlwaysOnTop && !_auxiliaryWindowOpen;

    public void SetCategoryOpen(string? categoryId)
    {
        foreach (var (id, button) in _categoryButtons)
        {
            button.Background = id == categoryId
                ? DockVisuals.ResourceBrush("DockTileBrush")
                : new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }

        foreach (var (id, fan) in _fans)
        {
            fan.SetOpen(id == categoryId);
        }
    }

    public Button? CategoryButton(string categoryId) => _categoryButtons.GetValueOrDefault(categoryId);

    /// <summary>Monitor work area the dock currently belongs to.</summary>
    public RectI CurrentWorkArea()
    {
        if (_placed)
        {
            return WorkAreaAt(ScreenBounds.Center);
        }

        return WorkAreaAt(Layout.HasAnchor ? new PointI(Layout.AnchorX, Layout.AnchorY) : new PointI(0, 0));
    }

    private void BuildContent()
    {
        _metrics = DockMetrics.From(Settings.IconSize, Settings.ScalePercent);
        _items = DockViewModel.Build(_app.Catalog, _app.Loc);
        _builtOrientation = Mode.Orientation();
        var horizontal = _builtOrientation == DockOrientation.Horizontal;
        var scale = RasterScale;

        Frame.Padding = new Thickness(_metrics.Padding);
        _panel.Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
        _panel.Spacing = _metrics.Spacing;
        _categoryButtons.Clear();
        _fans.Clear();
        _binButton = null;

        // The handle is kept (only resized) so a drag that switches orientation keeps its pointer capture.
        UpdateHandle(horizontal);
        while (_panel.Children.Count > 1)
        {
            _panel.Children.RemoveAt(_panel.Children.Count - 1);
        }

        _reorderTimer.Stop();
        _reorderItem = null;
        _reordering = false;
        foreach (var vm in _items)
        {
            var element = BuildItem(vm, scale);
            if (vm.Item.SlotIndex >= 0)
            {
                AttachReorder(element, vm.Item.SlotIndex);
            }

            _panel.Children.Add(element);
        }

        RefreshRecycleBin(force: true);
    }

    private ChromeHandle CreateHandle()
    {
        var handle = new ChromeHandle { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
        handle.Children.Add(new FontIcon
        {
            Opacity = 0.6,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        handle.ContextFlyout = BuildDockMenu();
        PointerDrag.Attach(handle, _ => true, _ => { }, OnHandleDragged, OnHandleDragCompleted);
        return handle;
    }

    private void UpdateHandle(bool horizontal)
    {
        _handle.Width = horizontal ? _metrics.HandleLength : _metrics.ButtonSize;
        _handle.Height = horizontal ? _metrics.ButtonSize : _metrics.HandleLength;
        var glyph = (FontIcon)_handle.Children[0];
        glyph.Glyph = horizontal ? "\uE784" : "\uE76F";
        glyph.FontSize = Math.Max(10, _metrics.HandleLength * 0.9);
        DockVisuals.SetLabel(_handle, _app.Loc["Dock_HandleTooltip"]);
    }

    private FrameworkElement BuildItem(DockItemViewModel vm, double scale)
    {
        var loc = _app.Loc;
        switch (vm.Item.Kind)
        {
            case DockItemKind.Shortcut:
            {
                var entry = vm.Shortcut!;
                var button = DockVisuals.ShortcutButton(_metrics, entry, scale, _app.IconCache);
                button.Click += (_, _) =>
                {
                    if (!_suppressClick)
                    {
                        Motion.Bounce((FrameworkElement)button.Content);
                        _app.Launch(entry);
                    }
                };
                button.ContextFlyout = Menu(
                    DockVisuals.MenuItem(loc["Menu_Open"], () => _app.Launch(entry), "\uE8A7"),
                    DockVisuals.MenuItem(loc["Menu_OpenLocation"], () => _app.Services.Launcher.OpenContainingFolder(entry), "\uE838"),
                    new MenuFlyoutSeparator(),
                    DockVisuals.MenuItem(loc["Menu_AddSeparator"], () => _app.AddSeparatorAfter(vm.Item.SlotIndex), "\uE7A3"),
                    DockVisuals.MenuItem(loc["Menu_RemoveFromDock"], () => _app.Unpin(DockSlotKind.Shortcut, entry.Id), "\uE77A"));
                return button;
            }

            case DockItemKind.Category:
            {
                var category = vm.Category!;
                var button = DockVisuals.CategoryButton(_metrics, vm.Title, vm.Preview, scale, _app.IconCache, out var fan);
                if (fan is not null)
                {
                    _fans[category.Id] = fan;
                }

                button.Click += (_, _) =>
                {
                    if (!_suppressClick)
                    {
                        Motion.Bounce((FrameworkElement)button.Content);
                        _app.ToggleCategory(category.Id);
                    }
                };
                button.ContextFlyout = Menu(
                    DockVisuals.MenuItem(loc["Menu_ShowCategory"], () => _app.ToggleCategory(category.Id), "\uE8A7"),
                    DockVisuals.MenuItem(loc["Menu_Organize"], _app.ToggleCatalog, "\uE8FD"),
                    new MenuFlyoutSeparator(),
                    DockVisuals.MenuItem(loc["Menu_AddSeparator"], () => _app.AddSeparatorAfter(vm.Item.SlotIndex), "\uE7A3"),
                    DockVisuals.MenuItem(loc["Menu_RemoveFromDock"], () => _app.Unpin(DockSlotKind.Category, category.Id), "\uE77A"));
                _categoryButtons[category.Id] = button;
                return button;
            }

            case DockItemKind.Separator:
            {
                var separator = DockVisuals.Separator(_metrics, _builtOrientation);
                if (vm.Item.SlotIndex >= 0)
                {
                    // Wrap so the thin line still has a usable right-click target.
                    var hit = new Grid { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent), Children = { separator } };
                    hit.ContextFlyout = Menu(DockVisuals.MenuItem(loc["Menu_RemoveSeparator"], () => _app.Unpin(DockSlotKind.Separator, vm.Item.RefId), "\uE77A"));
                    return hit;
                }

                return separator;
            }

            case DockItemKind.RecycleBin:
            {
                _binIcon = DockVisuals.Glyph(DockVisuals.RecycleBinGlyph, _metrics.GlyphSize);
                var badgeSize = Math.Max(6, Math.Round(_metrics.IconSize * 0.2));
                _binBadge = new Ellipse
                {
                    Width = badgeSize,
                    Height = badgeSize,
                    Fill = DockVisuals.ResourceBrush("AccentFillColorDefaultBrush"),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Visibility = Visibility.Collapsed,
                };
                var content = new Grid { Width = _metrics.IconSize, Height = _metrics.IconSize, Children = { _binIcon, _binBadge } };
                var button = DockVisuals.Button(_metrics, vm.Title, content);
                button.Click += (_, _) => _app.Services.RecycleBin.Open();
                var emptyItem = DockVisuals.MenuItem(loc["Menu_EmptyRecycleBin"], EmptyRecycleBin, "\uE894");
                var menu = Menu(
                    DockVisuals.MenuItem(loc["Menu_Open"], _app.Services.RecycleBin.Open, "\uE8A7"),
                    emptyItem);
                menu.Opening += (_, _) => emptyItem.IsEnabled = _binCount is not 0;
                button.ContextFlyout = menu;
                _binButton = button;
                return button;
            }

            default:
            {
                var button = DockVisuals.Button(_metrics, vm.Title, DockVisuals.Glyph(DockVisuals.GearGlyph, _metrics.GlyphSize));
                button.Click += (_, _) => _app.ToggleSettings();
                button.ContextFlyout = BuildDockMenu();
                return button;
            }
        }
    }

    private static MenuFlyout Menu(params MenuFlyoutItemBase[] items)
    {
        var menu = new MenuFlyout();
        foreach (var item in items)
        {
            menu.Items.Add(item);
        }

        return menu;
    }

    private MenuFlyout BuildDockMenu()
    {
        // Built lazily so labels always follow the current language.
        var menu = new MenuFlyout();
        menu.Opening += (_, _) =>
        {
            var loc = _app.Loc;
            menu.Items.Clear();
            var position = new MenuFlyoutSubItem { Text = loc["Menu_Position"], Icon = new FontIcon { Glyph = "\uE8A0" } };
            foreach (var (mode, key) in new[]
                     {
                         (DockMode.Bottom, "Menu_PositionBottom"), (DockMode.Top, "Menu_PositionTop"),
                         (DockMode.Left, "Menu_PositionLeft"), (DockMode.Right, "Menu_PositionRight"),
                         (DockMode.Island, "Menu_PositionIsland"),
                     })
            {
                var item = new RadioMenuFlyoutItem { Text = loc[key], GroupName = "dock-mode", IsChecked = Mode == mode };
                item.Click += (_, _) => SetMode(mode);
                position.Items.Add(item);
            }

            menu.Items.Add(position);
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Settings"], _app.ToggleSettings, DockVisuals.GearGlyph));
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Organize"], _app.ToggleCatalog, "\uE8FD"));
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_ImportDesktop"], () => _ = _app.ImportDesktopAsync(), "\uE896"));
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(DockVisuals.MenuItem(loc["Menu_Exit"], _app.Exit, "\uE7E8"));
        };
        return menu;
    }

    private void SetMode(DockMode mode)
    {
        var work = CurrentWorkArea();
        Layout.Mode = mode;
        BuildContent();
        Place(work);
        _app.SaveState();
    }

    /// <summary>Sizes the window from its content and positions it for the current mode.</summary>
    private void Place(RectI? workArea)
    {
        var work = workArea ?? CurrentWorkArea();
        var size = _metrics.Measure(_items.Select(i => i.Item.VisualKind).ToList(), _builtOrientation, includeHandle: true)
            .ToPixels(RasterScale);
        PointI? island = Layout.HasIslandPosition ? new PointI(Layout.IslandX, Layout.IslandY) : null;
        var rect = DockLayoutEngine.Place(Mode, size, work, island, Layout.EdgePosition);
        MoveAndResize(rect);
        _placed = true;
        RememberAnchor(rect);
    }

    private void RememberAnchor(RectI rect)
    {
        Layout.AnchorX = rect.Center.X;
        Layout.AnchorY = rect.Center.Y;
        Layout.HasAnchor = true;
        if (Mode == DockMode.Island)
        {
            Layout.IslandX = rect.X;
            Layout.IslandY = rect.Y;
            Layout.HasIslandPosition = true;
        }
    }

    private void OnHandleDragged(PointI cursor)
    {
        _app.HideCategoryStrip();
        var work = WorkAreaAt(cursor);
        var scale = RasterScale;
        var proposed = ProposedRectUnderCursor(cursor, scale);

        // The handle sits this far from the edge once docked; snap a little before the cursor gets there.
        var (hx, hy) = _metrics.HandleCenter(_builtOrientation);
        var handleCross = (_builtOrientation == DockOrientation.Horizontal ? hy : hx) + DockLayoutEngine.EdgeMargin;
        var enter = (int)Math.Round((handleCross + SnapThresholdDip) * scale);
        var leave = enter + (int)Math.Round(SnapHysteresisDip * scale);
        var mode = DockLayoutEngine.ResolveSnap(Mode, cursor, work, enter, leave);

        if (mode != Mode)
        {
            Layout.Mode = mode;
            if (mode.Orientation() != _builtOrientation)
            {
                BuildContent();
                proposed = ProposedRectUnderCursor(cursor, scale);
            }
        }

        var size = _metrics.Measure(_items.Select(i => i.Item.VisualKind).ToList(), _builtOrientation, includeHandle: true).ToPixels(scale);
        proposed = proposed with { Width = size.Width, Height = size.Height };
        RectI rect;
        if (mode.IsDocked())
        {
            // Slide along the edge with the cursor (handle under it), snapping back to the centre near it.
            var start = mode.Orientation() == DockOrientation.Horizontal ? proposed.X : proposed.Y;
            var centerSnap = (int)Math.Round(CenterSnapDip * scale);
            Layout.EdgePosition = DockLayoutEngine.EdgePositionFor(mode, size, work, start, centerSnap);
            rect = DockLayoutEngine.Place(mode, size, work, null, Layout.EdgePosition);
        }
        else
        {
            rect = DockLayoutEngine.Clamp(proposed, work);
        }

        MoveAndResize(rect);
        RememberAnchor(rect);
    }

    /// <summary>Where the dock would be if its handle stayed exactly under the cursor.</summary>
    private RectI ProposedRectUnderCursor(PointI cursor, double scale)
    {
        var (hx, hy) = _metrics.HandleCenter(_builtOrientation);
        var size = _metrics.Measure(_items.Select(i => i.Item.VisualKind).ToList(), _builtOrientation, includeHandle: true).ToPixels(scale);
        return new RectI(cursor.X - (int)(hx * scale), cursor.Y - (int)(hy * scale), size.Width, size.Height);
    }

    private void OnHandleDragCompleted()
    {
        RememberAnchor(ScreenBounds);
        _app.SaveState();
    }

    // ---- Resize from the glass edges (no system frame) ----

    private void OnHostPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_resizing)
        {
            var cursor = Win32.CursorPosition();
            var delta = new PointI(cursor.X - _resizeStartCursor.X, cursor.Y - _resizeStartCursor.Y);
            var newScale = DockLayoutEngine.ScaleFromResize(_resizeStartScale, _resizeStartSize, delta, _resizeEdges);
            if (newScale != Settings.ScalePercent)
            {
                Settings.ScalePercent = newScale;
                var anchorIsland = ScreenBounds;
                BuildContent();
                if (Mode == DockMode.Island)
                {
                    // Keep the edge opposite to the one being dragged where it is.
                    var size = _metrics.Measure(_items.Select(i => i.Item.VisualKind).ToList(), _builtOrientation, includeHandle: true).ToPixels(RasterScale);
                    var x = _resizeEdges.HasFlag(ResizeEdges.Left) ? anchorIsland.Right - size.Width : anchorIsland.X;
                    var y = _resizeEdges.HasFlag(ResizeEdges.Top) ? anchorIsland.Bottom - size.Height : anchorIsland.Y;
                    Layout.IslandX = x;
                    Layout.IslandY = y;
                    Layout.HasIslandPosition = true;
                }

                Place(WorkAreaAt(anchorIsland.Center));
            }

            e.Handled = true;
            return;
        }

        Host.SetCursor(CursorFor(HitTestEdges(e)));
    }

    private ResizeEdges HitTestEdges(PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(Host).Position;
        return DockLayoutEngine.HitTestResize(p.X, p.Y, Host.ActualWidth, Host.ActualHeight, _metrics.ResizeBand);
    }

    private void OnHostPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var edges = HitTestEdges(e);
        if (edges == ResizeEdges.None || !e.GetCurrentPoint(Host).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (Host.CapturePointer(e.Pointer))
        {
            _app.HideCategoryStrip();
            _resizing = true;
            _resizeEdges = edges;
            _resizeStartScale = Settings.ScalePercent;
            _resizeStartSize = ScreenBounds.Size;
            _resizeStartCursor = Win32.CursorPosition();
            e.Handled = true;
        }
    }

    private void OnHostPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_resizing)
        {
            Host.ReleasePointerCapture(e.Pointer);
            EndResize();
        }
    }

    private void EndResize()
    {
        if (!_resizing)
        {
            return;
        }

        _resizing = false;
        Host.SetCursor(null);
        _app.OnDockScaleChanged();
    }

    private static InputSystemCursorShape? CursorFor(ResizeEdges edges) => edges switch
    {
        ResizeEdges.Left or ResizeEdges.Right => InputSystemCursorShape.SizeWestEast,
        ResizeEdges.Top or ResizeEdges.Bottom => InputSystemCursorShape.SizeNorthSouth,
        ResizeEdges.Left | ResizeEdges.Top or ResizeEdges.Right | ResizeEdges.Bottom => InputSystemCursorShape.SizeNorthwestSoutheast,
        ResizeEdges.Right | ResizeEdges.Top or ResizeEdges.Left | ResizeEdges.Bottom => InputSystemCursorShape.SizeNortheastSouthwest,
        _ => null,
    };

    // ---- Recycle bin state ----

    private async void RefreshRecycleBin(bool force = false)
    {
        if (_binButton is null)
        {
            return;
        }

        var count = await Task.Run(_app.Services.RecycleBin.ItemCount);
        if (!force && count == _binCount)
        {
            return;
        }

        _binCount = count;
        var full = count is > 0;
        if (_binBadge is not null)
        {
            _binBadge.Visibility = full ? Visibility.Visible : Visibility.Collapsed;
        }

        if (_binButton is not null)
        {
            var label = count switch
            {
                > 0 => _app.Loc.Format("Dock_RecycleBinItems", count),
                0 => _app.Loc["Dock_RecycleBinEmpty"],
                _ => _app.Loc["Dock_RecycleBin"],
            };
            DockVisuals.SetLabel(_binButton, label);
        }
    }

    private void EmptyRecycleBin()
    {
        _app.Services.RecycleBin.Empty(Hwnd);
        RefreshRecycleBin(force: true);
    }

    // ---- Reordering dock items ----

    private void AttachReorder(FrameworkElement element, int slotIndex)
    {
        void Track()
        {
            if (_resizing || _reordering || ReferenceEquals(_reorderItem, element) || !Win32.IsPrimaryButtonDown())
            {
                return;
            }

            _reorderItem = element;
            _reorderFrom = slotIndex;
            _reorderStartCursor = Win32.CursorPosition();
            _reorderTimer.Start();
        }

        element.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => Track()), true);

        // Belt and braces for buttons: pressing one always flips IsPressed, whatever happens to the routed event.
        if (element is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase button)
        {
            button.RegisterPropertyChangedCallback(Microsoft.UI.Xaml.Controls.Primitives.ButtonBase.IsPressedProperty, (_, _) =>
            {
                if (button.IsPressed)
                {
                    Track();
                }
            });
        }
    }

    private bool Horizontal => _builtOrientation == DockOrientation.Horizontal;

    private void OnReorderTick()
    {
        if (_reorderItem is null)
        {
            _reorderTimer.Stop();
            return;
        }

        if (!Win32.IsPrimaryButtonDown())
        {
            _reorderTimer.Stop();
            if (_reordering)
            {
                Drop();
            }
            else
            {
                _reorderItem = null; // A plain click: the Button handles it.
            }

            return;
        }

        var cursor = Win32.CursorPosition();
        var dx = (cursor.X - _reorderStartCursor.X) / RasterScale;
        var dy = (cursor.Y - _reorderStartCursor.Y) / RasterScale;
        if (!_reordering)
        {
            if (Math.Sqrt((dx * dx) + (dy * dy)) < ReorderThresholdDip || !BeginReorder())
            {
                return;
            }
        }

        var self = _reorderLayout.Find(l => ReferenceEquals(l.Element, _reorderItem));
        var first = _reorderLayout[0];
        var last = _reorderLayout[^1];
        _reorderDelta = Math.Clamp(Horizontal ? dx : dy, first.Start - self.Start, last.Start + last.Length - self.Start - self.Length);
        _reorderItem.Translation = Along(_reorderDelta);

        // Neighbours slide aside to open a gap where the item would land.
        var origin = _reorderLayout.IndexOf(self);
        var insert = InsertPosition(self.Start + (self.Length / 2) + _reorderDelta);
        var shift = self.Length + _metrics.Spacing;
        for (var j = 0; j < _reorderLayout.Count; j++)
        {
            if (j == origin)
            {
                continue;
            }

            var k = j < origin ? j : j - 1;
            var offset = j < origin && k >= insert ? shift : j > origin && k < insert ? -shift : 0;
            _reorderLayout[j].Element.Translation = Along(offset);
        }
    }

    private Vector3 Along(double offset) => Horizontal ? new Vector3((float)offset, 0, 0) : new Vector3(0, (float)offset, 0);

    private bool BeginReorder()
    {
        _reorderLayout.Clear();
        var offset = 0.0;
        for (var i = 0; i < _panel.Children.Count; i++)
        {
            var child = (FrameworkElement)_panel.Children[i];
            var length = Horizontal ? child.ActualWidth : child.ActualHeight;
            if (i > 0 && _items[i - 1].Item.SlotIndex >= 0)
            {
                _reorderLayout.Add((child, _items[i - 1].Item.SlotIndex, offset, length));
            }

            offset += length + _metrics.Spacing;
        }

        if (_reorderLayout.Count < 2 || _reorderItem is null)
        {
            _reorderLayout.Clear();
            _reorderItem = null;
            _reorderTimer.Stop();
            return false;
        }

        _reordering = true;
        _suppressClick = true;
        AppServices.Log.LogInfo($"Dock reorder: drag started on slot {_reorderFrom}");
        _app.HideCategoryStrip();

        // Take the pointer from the button: it un-presses and will not fire Click on release.
        _reorderItem.ReleasePointerCaptures();
        Canvas.SetZIndex(_reorderItem, 1);
        _reorderItem.Opacity = 0.85;
        _reorderItem.Scale = new Vector3(1.08f, 1.08f, 1);
        _reorderItem.CenterPoint = new Vector3((float)_reorderItem.ActualWidth / 2, (float)_reorderItem.ActualHeight / 2, 0);
        foreach (var (element, _, _, _) in _reorderLayout)
        {
            element.TranslationTransition = ReferenceEquals(element, _reorderItem) || !Motion.Enabled
                ? null
                : new Vector3Transition { Duration = TimeSpan.FromMilliseconds(160) };
        }

        return true;
    }

    /// <summary>Position, among the other user items, where an item centred at <paramref name="center"/> would be inserted.</summary>
    private int InsertPosition(double center) =>
        _reorderLayout.Count(l => !ReferenceEquals(l.Element, _reorderItem) && l.Start + (l.Length / 2) < center);

    private void Drop()
    {
        var self = _reorderLayout.Find(l => ReferenceEquals(l.Element, _reorderItem));
        var others = _reorderLayout.Where(l => !ReferenceEquals(l.Element, _reorderItem)).ToList();
        var insert = InsertPosition(self.Start + (self.Length / 2) + _reorderDelta);
        int Reduced(int slot) => slot > _reorderFrom ? slot - 1 : slot; // Index once the item is taken out.
        var to = insert < others.Count ? Reduced(others[insert].Slot) : Reduced(others[^1].Slot) + 1;
        var from = _reorderFrom;
        AppServices.Log.LogInfo($"Dock reorder: slot {from} dropped at {to}");

        _reordering = false;
        _reorderItem = null;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => _suppressClick = false);
        if (to != from)
        {
            _reorderLayout.Clear();
            _app.MoveSlot(from, to); // Rebuilds the dock in the new order.
        }
        else
        {
            ResetReorderVisuals();
        }
    }

    private void ResetReorderVisuals()
    {
        foreach (var (element, _, _, _) in _reorderLayout)
        {
            element.TranslationTransition = Motion.Enabled ? new Vector3Transition { Duration = TimeSpan.FromMilliseconds(160) } : null;
            element.Translation = Vector3.Zero;
            element.Scale = Vector3.One;
            element.Opacity = 1;
            Canvas.SetZIndex(element, 0);
        }

        _reorderLayout.Clear();
    }

    // ---- Items dragged in from a category band ----

    /// <summary>
    /// Where an item dropped at <paramref name="cursor"/> (screen pixels) would go: false when the cursor is not
    /// over the dock; otherwise the slot index to insert at (null: after the last user item).
    /// </summary>
    public bool TryGetDropSlot(PointI cursor, out int? slot)
    {
        slot = null;
        var bounds = ScreenBounds;
        var margin = (int)Math.Round(12 * RasterScale); // A little leeway around the bar.
        if (cursor.X < bounds.X - margin || cursor.X > bounds.Right + margin || cursor.Y < bounds.Y - margin || cursor.Y > bounds.Bottom + margin)
        {
            return false;
        }

        (slot, _) = Insertion(CursorToPanel(cursor));
        return true;
    }

    /// <summary>Shows the landing marker for an item dragged at <paramref name="cursor"/>, or hides it (null or off the dock).</summary>
    public void ShowDropMarker(PointI? cursor)
    {
        if (cursor is not { } c || !TryGetDropSlot(c, out _))
        {
            _dropMarker.Visibility = Visibility.Collapsed;
            return;
        }

        var (_, along) = Insertion(CursorToPanel(c));
        var origin = _panel.TransformToVisual(Host).TransformPoint(new Windows.Foundation.Point(0, 0));
        const double thickness = 3;
        _dropMarker.Fill = DockVisuals.ResourceBrush("AccentFillColorDefaultBrush");
        _dropMarker.Width = Horizontal ? thickness : _metrics.ButtonSize;
        _dropMarker.Height = Horizontal ? _metrics.ButtonSize : thickness;
        _dropMarker.Margin = Horizontal
            ? new Thickness(origin.X + along - (thickness / 2), origin.Y, 0, 0)
            : new Thickness(origin.X, origin.Y + along - (thickness / 2), 0, 0);
        _dropMarker.Visibility = Visibility.Visible;
    }

    private Windows.Foundation.Point CursorToPanel(PointI cursor)
    {
        var bounds = ScreenBounds;
        var origin = _panel.TransformToVisual(Host).TransformPoint(new Windows.Foundation.Point(0, 0));
        return new Windows.Foundation.Point(((cursor.X - bounds.X) / RasterScale) - origin.X, ((cursor.Y - bounds.Y) / RasterScale) - origin.Y);
    }

    /// <summary>Insertion slot for a point on the panel, and the gap's position along the bar (between two items).</summary>
    private (int? Slot, double Along) Insertion(Windows.Foundation.Point position)
    {
        var along = Horizontal ? position.X : position.Y;
        var offset = 0.0;
        double? userEnd = null;
        for (var i = 0; i < _panel.Children.Count; i++)
        {
            var child = (FrameworkElement)_panel.Children[i];
            var length = Horizontal ? child.ActualWidth : child.ActualHeight;
            var isUser = i > 0 && _items[i - 1].Item.SlotIndex >= 0;
            if (i > 0 && !isUser && userEnd is null)
            {
                userEnd = offset - (_metrics.Spacing / 2);
            }

            if (isUser && along < offset + (length / 2))
            {
                return (_items[i - 1].Item.SlotIndex, offset - (_metrics.Spacing / 2));
            }

            offset += length + _metrics.Spacing;
        }

        return (null, userEnd ?? offset);
    }

    // ---- Drag and drop of files / shortcuts ----

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Link;
            e.DragUIOverride.Caption = _app.Loc["Dock_DropCaption"];
            e.DragUIOverride.IsGlyphVisible = false;
        }
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var deferral = e.GetDeferral();
        try
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var insertIndex = InsertIndexAt(e.GetPosition(_panel));
            await _app.AddDroppedAsync(items.Select(i => i.Path).Where(p => !string.IsNullOrEmpty(p)).ToList(), categoryId: null, insertIndex);
        }
        finally
        {
            deferral.Complete();
        }
    }

    /// <summary>Dock slot index matching a drop position, so dropped items land where the user released them.</summary>
    private int? InsertIndexAt(Windows.Foundation.Point position)
    {
        var horizontal = _builtOrientation == DockOrientation.Horizontal;
        var along = horizontal ? position.X : position.Y;
        var offset = 0.0;
        for (var i = 0; i < _panel.Children.Count; i++)
        {
            var child = (FrameworkElement)_panel.Children[i];
            var length = horizontal ? child.ActualWidth : child.ActualHeight;
            if (along < offset + (length / 2) && i > 0)
            {
                var vm = _items[i - 1];
                return vm.Item.SlotIndex >= 0 ? vm.Item.SlotIndex : null;
            }

            offset += length + _metrics.Spacing;
        }

        return null;
    }
}

/// <summary>Drag handle: a border that shows the "move" cursor.</summary>
internal sealed partial class ChromeHandle : Grid
{
    public ChromeHandle()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeAll);
    }
}
