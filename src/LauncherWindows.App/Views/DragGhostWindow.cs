using LauncherWindows.App.Chrome;
using LauncherWindows.App.Services;
using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace LauncherWindows.App.Views;

/// <summary>
/// Small glass tile showing the shortcut being dragged out of a category band. It follows the cursor and
/// is never activated, so the band keeps focus (and stays open) during the drag.
/// </summary>
internal sealed class DragGhostWindow : GlassWindow
{
    private int _sizePx;

    public DragGhostWindow(BackdropKind backdrop)
        : base(backdrop, showInSwitchers: false)
    {
        Title = "LauncherWindows";
        IsTopmost = true;
    }

    public void ShowFor(ShortcutEntry entry, DockMetrics m, double rasterScale, IconCache icons, PointI cursor)
    {
        var icon = DockVisuals.Icon(entry, m.IconSize, rasterScale, icons);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        Frame.Child = icon;
        Frame.Opacity = 0.9;
        _sizePx = (int)Math.Round((m.ButtonSize + 2) * rasterScale);
        AppWindow.Resize(new SizeInt32(_sizePx, _sizePx));
        MoveTo(cursor);
        AppWindow.Show(false); // false: do not activate, or the band would close on losing focus.
    }

    /// <summary>Keeps the tile just below-right of the cursor, so it never hides what is under the pointer.</summary>
    public void MoveTo(PointI cursor)
    {
        var offset = (int)Math.Round(_sizePx * 0.25);
        AppWindow.Move(new PointInt32(cursor.X + offset, cursor.Y + offset));
    }

    public void HideGhost()
    {
        AppWindow.Hide();
        Frame.Child = null;
    }
}
