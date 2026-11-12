using Avalonia.Input;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services;

namespace NeoSpritesWorkshop.App.Tests.Controls;

public class CanvasSnapperTests
{
    private static readonly PixelRect Moving = new(10, 20, 16, 8);

    [Fact]
    public void NoSnappingKeepsTheDelta()
    {
        var r = CanvasSnapper.Snap(Moving, 3, -5, CanvasSnapSettings.None, [new PixelRect(30, 0, 8, 8)]);
        Assert.Equal(new CanvasSnapResult(3, -5, null, null), r);
        Assert.False(CanvasSnapSettings.None.IsEnabled);
    }

    [Theory]
    [InlineData(8, 0, 0, -2, 4)]    // (10, 20) → (8, 24)
    [InlineData(8, 1, 1, -2, 4)]    // (11, 21) → (8, 24)
    [InlineData(8, 2, 3, 6, 4)]     // (12, 23) → halfway rounds up: (16, 24)
    [InlineData(16, 0, 0, 6, -4)]   // (10, 20) → (16, 16)
    [InlineData(16, -3, 5, -10, 12)] // (7, 25) → (0, 32)
    public void GridSnapsTheTopLeftCorner(int grid, int dx, int dy, int expectedDx, int expectedDy)
    {
        var r = CanvasSnapper.Snap(Moving, dx, dy, new CanvasSnapSettings(grid, SnapToEdges: false), null);
        Assert.Equal(expectedDx, r.Dx);
        Assert.Equal(expectedDy, r.Dy);
        Assert.Null(r.GuideX);
        Assert.Null(r.GuideY);
    }

    [Theory]
    [InlineData(0, 8, 0)]
    [InlineData(3, 8, 0)]
    [InlineData(4, 8, 8)]
    [InlineData(-4, 8, 0)]
    [InlineData(-5, 8, -8)]
    [InlineData(-12, 8, -8)]
    [InlineData(-13, 8, -16)]
    [InlineData(5, 0, 5)]
    public void RoundToGridHandlesNegativesAndHalfway(int value, int grid, int expected) =>
        Assert.Equal(expected, CanvasSnapper.RoundToGrid(value, grid));

    [Fact]
    public void EdgesWithinTheThresholdAttractBothSides()
    {
        var settings = new CanvasSnapSettings(0, SnapToEdges: true, Threshold: 4);

        // Left edge 10+5 = 15 near the right edge 18 of a target (distance 3): x → 18.
        var r = CanvasSnapper.Snap(Moving, 5, 0, settings, [new PixelRect(0, 100, 18, 8)]);
        Assert.Equal(8, r.Dx);
        Assert.Equal(18, r.GuideX);

        // Right edge 10+16+2 = 28 near the left edge 30 of a target: right edge → 30.
        r = CanvasSnapper.Snap(Moving, 2, 0, settings, [new PixelRect(30, 100, 8, 8)]);
        Assert.Equal(4, r.Dx);
        Assert.Equal(30, r.GuideX);

        // Vertical axis independently: bottom 20+8+1 = 29 → top 32 of a target.
        r = CanvasSnapper.Snap(Moving, 0, 1, settings, [new PixelRect(200, 32, 8, 8)]);
        Assert.Equal(4, r.Dy);
        Assert.Equal(32, r.GuideY);
        Assert.Null(r.GuideX);
        Assert.Equal(0, r.Dx);
    }

    [Fact]
    public void ThresholdIsInclusiveAndTheNearestEdgeWins()
    {
        var settings = new CanvasSnapSettings(0, SnapToEdges: true, Threshold: 4);
        PixelRect[] targets = [new PixelRect(40, 0, 4, 4), new PixelRect(13, 0, 4, 4)];

        // Left edge at 10: target edges 13 (distance 3) and 17; 40/44 too far.
        var r = CanvasSnapper.Snap(Moving, 0, 0, settings, targets);
        Assert.Equal(3, r.Dx);
        Assert.Equal(13, r.GuideX);

        // Exactly at the threshold (left edge 9, edge 13): snaps; one more: free.
        Assert.Equal(13 - 10, CanvasSnapper.Snap(Moving, -1, 0, settings, [new PixelRect(13, 0, 4, 4)]).Dx);
        var free = CanvasSnapper.Snap(Moving, -2, 0, settings, [new PixelRect(13, 0, 4, 4)]);
        Assert.Equal(-2, free.Dx);
        Assert.Null(free.GuideX);
    }

    [Fact]
    public void EdgesWinOverTheGridWhichAppliesOtherwise()
    {
        var settings = new CanvasSnapSettings(8, SnapToEdges: true, Threshold: 2);
        PixelRect[] targets = [new PixelRect(37, 0, 4, 4)];

        // Left edge 10+25 = 35, edge 37 within 2: x = 37 (off grid).
        var r = CanvasSnapper.Snap(Moving, 25, 0, settings, targets);
        Assert.Equal(27, r.Dx);
        Assert.Equal(37, r.GuideX);

        // Left edge 30: no edge within 2 (right edge 46 vs 37/41 too) → grid 32.
        r = CanvasSnapper.Snap(Moving, 20, 0, settings, targets);
        Assert.Equal(22, r.Dx);
        Assert.Null(r.GuideX);

        // Edges disabled: grid only.
        r = CanvasSnapper.Snap(Moving, 25, 0, settings with { SnapToEdges = false }, targets);
        Assert.Equal(22, r.Dx);
    }

    [Theory]
    [InlineData(KeyModifiers.None, CanvasSelectionMode.Replace)]
    [InlineData(KeyModifiers.Shift, CanvasSelectionMode.Add)]
    [InlineData(KeyModifiers.Alt, CanvasSelectionMode.Replace)]
    public void SelectionModeFollowsTheModifiers(KeyModifiers modifiers, CanvasSelectionMode expected) =>
        Assert.Equal(expected, CanvasSelection.GetMode(modifiers));

    [Fact]
    public void CommandTogglesAndWinsOverShift()
    {
        Assert.Equal(CanvasSelectionMode.Toggle, CanvasSelection.GetMode(Shortcuts.Command));
        Assert.Equal(CanvasSelectionMode.Toggle, CanvasSelection.GetMode(Shortcuts.Command | KeyModifiers.Shift));
    }
}
