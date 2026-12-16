using LauncherWindows.Core.Layout;
using LauncherWindows.Core.Model;
using Xunit;

namespace LauncherWindows.Tests;

public class LayoutTests
{
    private static readonly RectI WorkArea = new(0, 0, 1920, 1040);

    [Theory]
    [InlineData(DockMode.Bottom, 860, 1040 - 8 - 60)]
    [InlineData(DockMode.Top, 860, 8)]
    public void Place_DockedHorizontal_CentersOnEdge(DockMode mode, int expectedX, int expectedY)
    {
        var rect = DockLayoutEngine.Place(mode, new SizeI(200, 60), WorkArea, null);
        Assert.Equal(new RectI(expectedX, expectedY, 200, 60), rect);
    }

    [Fact]
    public void Place_Right_CentersVertically()
    {
        var rect = DockLayoutEngine.Place(DockMode.Right, new SizeI(60, 400), WorkArea, null);
        Assert.Equal(new RectI(1920 - 8 - 60, 320, 60, 400), rect);
    }

    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(1.0, 1720)]
    [InlineData(0.25, 430)]
    public void Place_Bottom_FollowsEdgePosition(double position, int expectedX)
    {
        var rect = DockLayoutEngine.Place(DockMode.Bottom, new SizeI(200, 60), WorkArea, null, position);
        Assert.Equal(new RectI(expectedX, 1040 - 8 - 60, 200, 60), rect);
    }

    [Fact]
    public void Place_Left_FollowsEdgePositionVertically()
    {
        var rect = DockLayoutEngine.Place(DockMode.Left, new SizeI(60, 400), WorkArea, null, 1.0);
        Assert.Equal(new RectI(8, 640, 60, 400), rect);
    }

    [Fact]
    public void EdgePositionFor_IsInverseOfPlace_AndSnapsToCentre()
    {
        var size = new SizeI(200, 60);
        Assert.Equal(0.0, DockLayoutEngine.EdgePositionFor(DockMode.Bottom, size, WorkArea, -50, 16));
        Assert.Equal(1.0, DockLayoutEngine.EdgePositionFor(DockMode.Top, size, WorkArea, 5000, 16));
        Assert.Equal(0.5, DockLayoutEngine.EdgePositionFor(DockMode.Bottom, size, WorkArea, 860 + 10, 16));

        var position = DockLayoutEngine.EdgePositionFor(DockMode.Bottom, size, WorkArea, 300, 16);
        Assert.Equal(300, DockLayoutEngine.Place(DockMode.Bottom, size, WorkArea, null, position).X);

        var vertical = DockLayoutEngine.EdgePositionFor(DockMode.Right, new SizeI(60, 400), WorkArea, 100, 16);
        Assert.Equal(100, DockLayoutEngine.Place(DockMode.Right, new SizeI(60, 400), WorkArea, null, vertical).Y);
    }

    [Fact]
    public void Place_Island_KeepsPositionButClampsToWorkArea()
    {
        var inside = DockLayoutEngine.Place(DockMode.Island, new SizeI(200, 60), WorkArea, new PointI(500, 300));
        Assert.Equal(new RectI(500, 300, 200, 60), inside);

        var outside = DockLayoutEngine.Place(DockMode.Island, new SizeI(200, 60), WorkArea, new PointI(1900, 2000));
        Assert.Equal(new RectI(1720, 980, 200, 60), outside);
    }

    [Fact]
    public void Place_UsesSecondMonitorWorkArea()
    {
        var second = new RectI(1920, -200, 2560, 1400);
        var rect = DockLayoutEngine.Place(DockMode.Left, new SizeI(60, 400), second, null);
        Assert.Equal(1928, rect.X);
        Assert.InRange(rect.Y, second.Y, second.Bottom - rect.Height);
    }

    [Fact]
    public void Clamp_KeepsRectInside()
    {
        Assert.Equal(new RectI(0, 0, 100, 50), DockLayoutEngine.Clamp(new RectI(-30, -10, 100, 50), WorkArea));
        Assert.Equal(new RectI(1820, 990, 100, 50), DockLayoutEngine.Clamp(new RectI(1900, 1000, 100, 50), WorkArea));
    }

    [Fact]
    public void Snap_CursorNearEdge_Docks()
    {
        Assert.Equal(DockMode.Bottom, DockLayoutEngine.ResolveSnap(DockMode.Island, new PointI(900, 1040 - 30), WorkArea, 60, 100));
        Assert.Equal(DockMode.Left, DockLayoutEngine.ResolveSnap(DockMode.Island, new PointI(20, 500), WorkArea, 60, 100));
    }

    [Fact]
    public void Snap_CursorFarFromEdges_StaysIsland()
    {
        Assert.Equal(DockMode.Island, DockLayoutEngine.ResolveSnap(DockMode.Island, new PointI(900, 500), WorkArea, 60, 100));
    }

    [Fact]
    public void Snap_Hysteresis_DockedBarStaysUntilCursorPassesLeaveDistance()
    {
        var slightlyAway = new PointI(900, 1040 - 80); // Beyond "enter" (60) but within "leave" (100).
        Assert.Equal(DockMode.Bottom, DockLayoutEngine.ResolveSnap(DockMode.Bottom, slightlyAway, WorkArea, 60, 100));
        Assert.Equal(DockMode.Island, DockLayoutEngine.ResolveSnap(DockMode.Island, slightlyAway, WorkArea, 60, 100));
        Assert.Equal(DockMode.Island, DockLayoutEngine.ResolveSnap(DockMode.Bottom, new PointI(900, 1040 - 150), WorkArea, 60, 100));
    }

    [Fact]
    public void Snap_InCorner_KeepsCurrentEdge_InsteadOfFlipping()
    {
        // Near the bottom-left corner both edges are in reach: whichever the bar is on, it stays there,
        // and repeating the decision gives the same answer (no back-and-forth while the cursor rests).
        var corner = new PointI(30, 1040 - 30);
        var mode = DockLayoutEngine.ResolveSnap(DockMode.Island, corner, WorkArea, 60, 100);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(mode, DockLayoutEngine.ResolveSnap(mode, corner, WorkArea, 60, 100));
        }

        Assert.Equal(DockMode.Left, DockLayoutEngine.ResolveSnap(DockMode.Left, corner, WorkArea, 60, 100));
        Assert.Equal(DockMode.Bottom, DockLayoutEngine.ResolveSnap(DockMode.Bottom, corner, WorkArea, 60, 100));
    }

    [Fact]
    public void Metrics_ScaleWithSettings_AndRespectMinimumTouchTarget()
    {
        var small = DockMetrics.From(32, 75);
        var large = DockMetrics.From(64, 150);
        Assert.Equal(24, small.IconSize);
        Assert.True(small.ButtonSize >= DockMetrics.MinButtonSize);
        Assert.Equal(96, large.IconSize);
        Assert.True(large.ButtonSize > small.ButtonSize);
        Assert.True(large.Spacing > small.Spacing);
    }

    [Fact]
    public void Metrics_OutOfRangeSettings_AreClamped()
    {
        Assert.Equal(DockMetrics.From(64, 150), DockMetrics.From(500, 900));
        Assert.Equal(DockMetrics.From(32, 75), DockMetrics.From(1, 1));
    }

    [Fact]
    public void Measure_MatchesItemLayout()
    {
        var m = DockMetrics.From(40, 100);
        var items = new[] { DockVisualKind.Button, DockVisualKind.Button, DockVisualKind.Separator, DockVisualKind.Button };
        var size = m.Measure(items, DockOrientation.Horizontal, includeHandle: true);

        var chrome = 2 * (m.Padding + DockMetrics.BorderThickness);
        var expectedMain = chrome + m.HandleLength + (3 * m.ButtonSize) + m.SeparatorLength + (4 * m.Spacing);
        Assert.Equal(expectedMain, size.Width, 3);
        Assert.Equal(m.ButtonSize + chrome, size.Height, 3);

        var vertical = m.Measure(items, DockOrientation.Vertical, includeHandle: true);
        Assert.Equal(size.Width, vertical.Height, 3);
        Assert.Equal(size.Height, vertical.Width, 3);
    }

    [Fact]
    public void ToPixels_RoundsUpWithRasterizationScale()
    {
        Assert.Equal(new SizeI(150, 75), new SizeD(100, 50).ToPixels(1.5));
        Assert.Equal(new SizeI(126, 51), new SizeD(100.4, 40.1).ToPixels(1.25));
    }

    [Fact]
    public void MeasureGrid_WrapsIntoLines()
    {
        var m = DockMetrics.From(40, 100);
        var oneLine = m.MeasureGrid(3, 10, DockOrientation.Horizontal);
        var twoLines = m.MeasureGrid(12, 10, DockOrientation.Horizontal);
        Assert.Equal(oneLine.Height + m.ButtonSize + m.Spacing, twoLines.Height, 3);
        Assert.True(m.ButtonsPerLine(500) >= 1);
        Assert.Equal(1, m.ButtonsPerLine(10));
    }

    [Theory]
    [InlineData(DockMode.Bottom)]
    [InlineData(DockMode.Island)]
    public void PlaceStrip_AboveHorizontalDock(DockMode mode)
    {
        var dock = new RectI(800, 960, 300, 60);
        var strip = DockLayoutEngine.PlaceStrip(dock, new SizeI(200, 60), mode, new PointI(950, 990), WorkArea, 8);
        Assert.Equal(dock.Y - 8 - 60, strip.Y);
        Assert.Equal(850, strip.X);
    }

    [Fact]
    public void PlaceStrip_BesideVerticalDocks_AndBelowTopDock()
    {
        var left = new RectI(8, 300, 60, 400);
        Assert.Equal(left.Right + 8, DockLayoutEngine.PlaceStrip(left, new SizeI(60, 200), DockMode.Left, new PointI(38, 500), WorkArea, 8).X);

        var right = new RectI(1852, 300, 60, 400);
        Assert.Equal(right.X - 8 - 60, DockLayoutEngine.PlaceStrip(right, new SizeI(60, 200), DockMode.Right, new PointI(1882, 500), WorkArea, 8).X);

        var top = new RectI(800, 8, 300, 60);
        Assert.Equal(top.Bottom + 8, DockLayoutEngine.PlaceStrip(top, new SizeI(200, 60), DockMode.Top, new PointI(950, 38), WorkArea, 8).Y);
    }

    [Fact]
    public void PlaceStrip_IslandNearTop_FlipsBelow()
    {
        var dock = new RectI(800, 20, 300, 60);
        var strip = DockLayoutEngine.PlaceStrip(dock, new SizeI(200, 60), DockMode.Island, new PointI(950, 50), WorkArea, 8);
        Assert.Equal(dock.Bottom + 8, strip.Y);
    }

    [Fact]
    public void ScaleFromResize_FollowsDraggedEdge_AndClamps()
    {
        var start = new SizeI(400, 60);
        Assert.Equal(125, DockLayoutEngine.ScaleFromResize(100, start, new PointI(100, 0), ResizeEdges.Right));
        Assert.Equal(125, DockLayoutEngine.ScaleFromResize(100, start, new PointI(-100, 0), ResizeEdges.Left));
        Assert.Equal(150, DockLayoutEngine.ScaleFromResize(100, start, new PointI(0, -60), ResizeEdges.Top));
        Assert.Equal(AppSettings.ScaleMin, DockLayoutEngine.ScaleFromResize(100, start, new PointI(-390, 0), ResizeEdges.Right));
        Assert.Equal(100, DockLayoutEngine.ScaleFromResize(100, start, new PointI(50, 50), ResizeEdges.None));
    }

    [Fact]
    public void HitTestResize_DetectsEdgesAndCorners()
    {
        Assert.Equal(ResizeEdges.Left | ResizeEdges.Top, DockLayoutEngine.HitTestResize(1, 1, 300, 60, 6));
        Assert.Equal(ResizeEdges.Right, DockLayoutEngine.HitTestResize(298, 30, 300, 60, 6));
        Assert.Equal(ResizeEdges.None, DockLayoutEngine.HitTestResize(150, 30, 300, 60, 6));
    }

    [Fact]
    public void PlanStrip_IconsFillRowsAlongHorizontalDock()
    {
        var m = DockMetrics.From(40, 100);
        var plan = m.PlanStrip(StripLayout.Icons, 12, DockOrientation.Horizontal, 1000, 800);
        Assert.False(plan.ColumnMajor);
        Assert.Equal(1, plan.Rows);
        Assert.Equal(12, plan.Columns);
        Assert.Equal((11, 0), plan.CellOf(11));
    }

    [Fact]
    public void PlanStrip_ListFillsColumnsAndStaysWithinMaxHeight()
    {
        var m = DockMetrics.From(40, 100);
        var plan = m.PlanStrip(StripLayout.List, 30, DockOrientation.Horizontal, 1600, 500);
        Assert.True(plan.ColumnMajor);
        Assert.True(m.MeasureStrip(plan).Height <= 500);
        Assert.True(plan.Columns * plan.Rows >= 30);
        Assert.Equal((1, 0), plan.CellOf(plan.Rows));
        Assert.True(plan.CellWidth > m.ButtonSize);
    }

    [Fact]
    public void PlanStrip_TilesAreTallerThanIconsAndWrap()
    {
        var m = DockMetrics.From(40, 100);
        var icons = m.PlanStrip(StripLayout.Icons, 20, DockOrientation.Horizontal, 600, 800);
        var tiles = m.PlanStrip(StripLayout.Tiles, 20, DockOrientation.Horizontal, 600, 800);
        Assert.True(tiles.CellHeight > icons.CellHeight);
        Assert.True(tiles.Rows > icons.Rows);
        Assert.True(m.MeasureStrip(tiles).Width <= 600);
    }
}
