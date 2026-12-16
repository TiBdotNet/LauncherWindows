using LauncherWindows.Core.Model;

namespace LauncherWindows.Core.Layout;

/// <summary>What occupies space along the dock's main axis.</summary>
public enum DockVisualKind
{
    Button,
    Separator,
}

/// <summary>
/// All dock dimensions in DIPs, derived from the base icon size and the launcher scale.
/// The view renders with exactly these numbers so that <see cref="Measure"/> matches the visual tree.
/// </summary>
public sealed record DockMetrics
{
    /// <summary>Minimum touch target, in DIPs.</summary>
    public const double MinButtonSize = 32;

    public const double BorderThickness = 1;

    public required double Scale { get; init; }

    public required double IconSize { get; init; }

    public required double ButtonSize { get; init; }

    public required double Spacing { get; init; }

    public required double Padding { get; init; }

    /// <summary>Length of the drag handle along the main axis.</summary>
    public required double HandleLength { get; init; }

    public required double SeparatorThickness { get; init; }

    /// <summary>Extra margin on each side of a separator, along the main axis.</summary>
    public required double SeparatorGap { get; init; }

    public required double GlyphSize { get; init; }

    public required double CornerRadius { get; init; }

    /// <summary>Thickness of the invisible resize band at the window edge.</summary>
    public required double ResizeBand { get; init; }

    public static DockMetrics From(int baseIconSize, int scalePercent)
    {
        var s = Math.Clamp(scalePercent, AppSettings.ScaleMin, AppSettings.ScaleMax) / 100.0;
        var icon = Math.Round(Math.Clamp(baseIconSize, AppSettings.IconSizeMin, AppSettings.IconSizeMax) * s);
        var button = Math.Max(MinButtonSize, Math.Round(icon + (12 * s)));
        return new DockMetrics
        {
            Scale = s,
            IconSize = icon,
            ButtonSize = button,
            Spacing = Math.Round(4 * s),
            Padding = Math.Round(6 * s),
            HandleLength = Math.Round(14 * s),
            SeparatorThickness = 1,
            SeparatorGap = Math.Round(4 * s),
            GlyphSize = Math.Round(icon * 0.55),
            CornerRadius = Math.Round(6 * s),
            ResizeBand = 6,
        };
    }

    public double SeparatorLength => SeparatorThickness + (2 * SeparatorGap);

    /// <summary>
    /// Window size (DIPs) for a dock or strip with the given items.
    /// Layout: border, padding, [handle], items separated by <see cref="Spacing"/>, padding, border.
    /// </summary>
    public SizeD Measure(IReadOnlyList<DockVisualKind> items, DockOrientation orientation, bool includeHandle)
    {
        ArgumentNullException.ThrowIfNull(items);
        var count = items.Count + (includeHandle ? 1 : 0);
        var main = includeHandle ? HandleLength : 0;
        foreach (var item in items)
        {
            main += item == DockVisualKind.Separator ? SeparatorLength : ButtonSize;
        }

        main += Spacing * Math.Max(0, count - 1);
        var chrome = 2 * (Padding + BorderThickness);
        main += chrome;
        var cross = ButtonSize + chrome;
        return orientation == DockOrientation.Horizontal ? new SizeD(main, cross) : new SizeD(cross, main);
    }

    /// <summary>Number of buttons that fit on one line of a strip whose main axis may not exceed <paramref name="maxMainDip"/>.</summary>
    public int ButtonsPerLine(double maxMainDip)
    {
        var available = maxMainDip - (2 * (Padding + BorderThickness)) + Spacing;
        return Math.Max(1, (int)Math.Floor(available / (ButtonSize + Spacing)));
    }

    /// <summary>
    /// Size (DIPs) of a category strip laid out as a grid of buttons: <paramref name="perLine"/> buttons along
    /// the main axis, as many lines as needed across.
    /// </summary>
    public SizeD MeasureGrid(int count, int perLine, DockOrientation orientation)
    {
        count = Math.Max(1, count);
        perLine = Math.Clamp(perLine, 1, count);
        var lines = (int)Math.Ceiling(count / (double)perLine);
        var chrome = 2 * (Padding + BorderThickness);
        var main = (perLine * ButtonSize) + ((perLine - 1) * Spacing) + chrome;
        var cross = (lines * ButtonSize) + ((lines - 1) * Spacing) + chrome;
        return orientation == DockOrientation.Horizontal ? new SizeD(main, cross) : new SizeD(cross, main);
    }

    /// <summary>Offset (DIPs) of the handle centre from the window's top-left, along both axes.</summary>
    public (double X, double Y) HandleCenter(DockOrientation orientation)
    {
        var alongMain = BorderThickness + Padding + (HandleLength / 2);
        var alongCross = BorderThickness + Padding + (ButtonSize / 2);
        return orientation == DockOrientation.Horizontal ? (alongMain, alongCross) : (alongCross, alongMain);
    }

    /// <summary>
    /// Plans an opened category's grid. Icons and tiles fill lines along the dock (rows for a horizontal dock,
    /// columns for a vertical one); a list always fills columns top to bottom. The band never exceeds
    /// <paramref name="maxWidthDip"/> × <paramref name="maxHeightDip"/> unless a single cell is already larger.
    /// </summary>
    public StripGrid PlanStrip(StripLayout layout, int count, DockOrientation orientation, double maxWidthDip, double maxHeightDip)
    {
        count = Math.Max(1, count);
        var (cellWidth, cellHeight) = layout switch
        {
            StripLayout.Tiles => (Math.Round(ButtonSize * 1.9), ButtonSize + Math.Round(30 * Scale)),
            StripLayout.List => (Math.Round(220 * Scale), ButtonSize),
            _ => (ButtonSize, ButtonSize),
        };

        var chrome = 2 * (Padding + BorderThickness);
        int Fit(double max, double cell) => Math.Max(1, (int)Math.Floor((max - chrome + Spacing) / (cell + Spacing)));

        if (layout == StripLayout.List || orientation == DockOrientation.Vertical)
        {
            var rows = Math.Min(count, Fit(maxHeightDip, cellHeight));
            return new StripGrid((int)Math.Ceiling(count / (double)rows), rows, cellWidth, cellHeight, ColumnMajor: true);
        }

        var columns = Math.Min(count, Fit(maxWidthDip, cellWidth));
        return new StripGrid(columns, (int)Math.Ceiling(count / (double)columns), cellWidth, cellHeight, ColumnMajor: false);
    }

    /// <summary>Window size (DIPs) of a planned category band, chrome included.</summary>
    public SizeD MeasureStrip(StripGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var chrome = 2 * (Padding + BorderThickness);
        return new SizeD(
            (grid.Columns * grid.CellWidth) + ((grid.Columns - 1) * Spacing) + chrome,
            (grid.Rows * grid.CellHeight) + ((grid.Rows - 1) * Spacing) + chrome);
    }
}

/// <summary>An opened category's grid: cell size, and whether items fill columns first.</summary>
public sealed record StripGrid(int Columns, int Rows, double CellWidth, double CellHeight, bool ColumnMajor)
{
    public (int Column, int Row) CellOf(int index) =>
        ColumnMajor ? (index / Rows, index % Rows) : (index % Columns, index / Columns);
}
