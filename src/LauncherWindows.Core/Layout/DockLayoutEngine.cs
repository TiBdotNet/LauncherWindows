using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Layout;

/// <summary>Which window edges a resize gesture moves.</summary>
[Flags]
public enum ResizeEdges
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
}

/// <summary>Pure placement math for the dock and its category strip (all values in physical pixels).</summary>
public static class DockLayoutEngine
{
    /// <summary>Gap between a docked bar and the work-area edge.</summary>
    public const int EdgeMargin = 8;

    /// <summary>
    /// Places the dock for the given mode on a monitor work area. Docked modes centre the bar on the edge;
    /// island mode keeps the requested position, clamped inside the work area.
    /// </summary>
    public static RectI Place(DockMode mode, SizeI size, RectI workArea, PointI? islandPosition, int margin = EdgeMargin)
    {
        var centeredX = workArea.X + ((workArea.Width - size.Width) / 2);
        var centeredY = workArea.Y + ((workArea.Height - size.Height) / 2);
        var rect = mode switch
        {
            DockMode.Top => new RectI(centeredX, workArea.Y + margin, size.Width, size.Height),
            DockMode.Bottom => new RectI(centeredX, workArea.Bottom - margin - size.Height, size.Width, size.Height),
            DockMode.Left => new RectI(workArea.X + margin, centeredY, size.Width, size.Height),
            DockMode.Right => new RectI(workArea.Right - margin - size.Width, centeredY, size.Width, size.Height),
            _ => islandPosition is { } p
                ? RectI.From(p, size)
                : new RectI(centeredX, workArea.Bottom - (margin * 6) - size.Height, size.Width, size.Height),
        };
        return Clamp(rect, workArea);
    }

    /// <summary>Keeps a rectangle inside the work area (if it is larger, its top-left edge wins).</summary>
    public static RectI Clamp(RectI rect, RectI workArea)
    {
        var x = Math.Max(workArea.X, Math.Min(rect.X, workArea.Right - rect.Width));
        var y = Math.Max(workArea.Y, Math.Min(rect.Y, workArea.Bottom - rect.Height));
        return rect with { X = x, Y = y };
    }

    /// <summary>
    /// Decides the dock mode while dragging, from the cursor alone: unlike the bar's rectangle, the cursor
    /// does not move when the bar turns between horizontal and vertical, so a decision cannot undo itself
    /// on the next move. A docked bar stays on its edge until the cursor is more than <paramref name="leave"/>
    /// from it; otherwise the bar docks to the nearest edge the cursor is within <paramref name="enter"/> of
    /// (keep <paramref name="leave"/> &gt; <paramref name="enter"/>).
    /// </summary>
    public static DockMode ResolveSnap(DockMode current, PointI cursor, RectI workArea, int enter, int leave)
    {
        int Distance(DockMode edge) => Math.Max(0, edge switch
        {
            DockMode.Top => cursor.Y - workArea.Y,
            DockMode.Bottom => workArea.Bottom - cursor.Y,
            DockMode.Left => cursor.X - workArea.X,
            DockMode.Right => workArea.Right - cursor.X,
            _ => int.MaxValue,
        });

        if (current.IsDocked() && Distance(current) <= leave)
        {
            return current;
        }

        var best = DockMode.Island;
        var bestDistance = int.MaxValue;
        foreach (var edge in (ReadOnlySpan<DockMode>)[DockMode.Bottom, DockMode.Top, DockMode.Left, DockMode.Right])
        {
            var d = Distance(edge);
            if (d < bestDistance)
            {
                best = edge;
                bestDistance = d;
            }
        }

        return bestDistance <= enter ? best : DockMode.Island;
    }

    /// <summary>
    /// Places the category strip next to the dock: above a bottom/island dock, below a top dock,
    /// beside a vertical dock. It is centred on <paramref name="anchor"/> (the category button) and clamped.
    /// </summary>
    public static RectI PlaceStrip(RectI dock, SizeI strip, DockMode mode, PointI anchor, RectI workArea, int gap)
    {
        var rect = mode switch
        {
            DockMode.Top => new RectI(anchor.X - (strip.Width / 2), dock.Bottom + gap, strip.Width, strip.Height),
            DockMode.Left => new RectI(dock.Right + gap, anchor.Y - (strip.Height / 2), strip.Width, strip.Height),
            DockMode.Right => new RectI(dock.X - gap - strip.Width, anchor.Y - (strip.Height / 2), strip.Width, strip.Height),
            _ => new RectI(anchor.X - (strip.Width / 2), dock.Y - gap - strip.Height, strip.Width, strip.Height),
        };

        // An island dock near the top of the screen has no room above: flip below.
        if (mode == DockMode.Island && rect.Y < workArea.Y)
        {
            rect = rect with { Y = dock.Bottom + gap };
        }

        return Clamp(rect, workArea);
    }

    /// <summary>
    /// Converts a resize drag on the dock chrome into a new launcher scale. The dock's size is always
    /// derived from its content, so resizing means scaling: the dimension being dragged drives the ratio.
    /// </summary>
    public static int ScaleFromResize(int startScale, SizeI startSize, PointI delta, ResizeEdges edges)
    {
        if (edges == ResizeEdges.None || startSize.Width <= 0 || startSize.Height <= 0)
        {
            return Math.Clamp(startScale, AppSettings.ScaleMin, AppSettings.ScaleMax);
        }

        var ratio = 1.0;
        if (edges.HasFlag(ResizeEdges.Left) || edges.HasFlag(ResizeEdges.Right))
        {
            var dw = edges.HasFlag(ResizeEdges.Left) ? -delta.X : delta.X;
            ratio = (startSize.Width + dw) / (double)startSize.Width;
        }

        if (edges.HasFlag(ResizeEdges.Top) || edges.HasFlag(ResizeEdges.Bottom))
        {
            var dh = edges.HasFlag(ResizeEdges.Top) ? -delta.Y : delta.Y;
            var vertical = (startSize.Height + dh) / (double)startSize.Height;
            ratio = Math.Abs(vertical - 1) > Math.Abs(ratio - 1) ? vertical : ratio;
        }

        var scale = (int)Math.Round(startScale * ratio / 5.0) * 5;
        return Math.Clamp(scale, AppSettings.ScaleMin, AppSettings.ScaleMax);
    }

    /// <summary>Hit-test of the invisible resize band (DIPs relative to the window).</summary>
    public static ResizeEdges HitTestResize(double x, double y, double width, double height, double band)
    {
        var edges = ResizeEdges.None;
        if (x < band)
        {
            edges |= ResizeEdges.Left;
        }
        else if (x > width - band)
        {
            edges |= ResizeEdges.Right;
        }

        if (y < band)
        {
            edges |= ResizeEdges.Top;
        }
        else if (y > height - band)
        {
            edges |= ResizeEdges.Bottom;
        }

        return edges;
    }
}
