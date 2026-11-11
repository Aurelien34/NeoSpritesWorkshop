using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>
/// Sprite rendering scenarios with expectations written from the hardware behaviour (position, flips, zooms,
/// sticky chains, wrap-around, auto-animation, limits, priority), independently of the MAME port.
/// </summary>
public class LspcRendererSpriteTests
{
    /// <summary>Tile columns drawn for each horizontal zoom value, decoded by hand from MAME's <c>zoom_x_tables</c>.</summary>
    private static readonly int[][] ZoomColumns =
    [
        [8],
        [4, 8],
        [4, 8, 12],
        [2, 4, 8, 12],
        [2, 4, 8, 12, 14],
        [2, 4, 6, 8, 12, 14],
        [2, 4, 6, 8, 10, 12, 14],
        [0, 2, 4, 6, 8, 10, 12, 14],
        [0, 2, 4, 6, 8, 9, 10, 12, 14],
        [0, 2, 3, 4, 6, 8, 9, 10, 12, 14],
        [0, 2, 3, 4, 6, 8, 9, 10, 12, 14, 15],
        [0, 2, 3, 4, 6, 7, 8, 9, 10, 12, 14, 15],
        [0, 2, 3, 4, 6, 7, 8, 9, 10, 12, 13, 14, 15],
        [0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 12, 13, 14, 15],
        [0, 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
        [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15],
    ];

    private static readonly byte[] Opaque = RenderKit.RandomTilePixels(40, seed: 11);
    private static readonly byte[] Holes = RenderKit.RandomTilePixels(40, seed: 12, opaque: false);

    [Fact]
    public void EmptyState_ShowsOnlyTheBackdrop()
    {
        var state = RenderKit.NewState();

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        new ExpectedFrame().AssertMatches(frame);
        Assert.Equal(RenderKit.BackdropArgb(), frame.Image[0, 0]);
        Assert.Equal(0xFF000000u, frame.Image[0, 0] & 0xFF000000u);
    }

    [Fact]
    public void SimpleSprite_DrawsItsTilesAtItsPosition_WithTransparency()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 20, y: 30, size: 2);
        RenderKit.SetTile(state, 1, 0, tile: 3, palette: 5);
        RenderKit.SetTile(state, 1, 1, tile: 4, palette: 6);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Holes));

        var expected = new ExpectedFrame();
        for (var dy = 0; dy < 32; dy++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                var t = dy / 16;
                expected.Sprite(20 + dx, 30 + dy, 5 + t, RenderKit.TilePixel(Holes, 3 + t, dx, dy % 16), sprite: 1, tile: t);
            }
        }

        expected.AssertMatches(frame);
        Assert.InRange(expected.DrawnPixels, 300, 480); // some pixels are transparent, most are not
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Flips_MirrorTheTile(bool flipH, bool flipV)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 2, x: 100, y: 60, size: 1);
        RenderKit.SetTile(state, 2, 0, tile: 7, palette: 33, flipH, flipV);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var expected = new ExpectedFrame();
        for (var dy = 0; dy < 16; dy++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                var color = RenderKit.TilePixel(Opaque, 7, flipH ? 15 - dx : dx, flipV ? 15 - dy : dy);
                expected.Sprite(100 + dx, 60 + dy, 33, color, sprite: 2, tile: 0);
            }
        }

        expected.AssertMatches(frame);
    }

    [Theory]
    [MemberData(nameof(AllHorizontalZooms))]
    public void HorizontalZoom_KeepsTheColumnsOfTheSkipTable(int zoomH, bool flipH)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 50, y: 20, size: 1, zoomH: zoomH);
        RenderKit.SetTile(state, 1, 0, tile: 9, palette: 2, flipH);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        // zoomH + 1 pixels wide, packed to the left; with a horizontal flip the same columns are taken from the right.
        var columns = ZoomColumns[zoomH];
        Assert.Equal(zoomH + 1, columns.Length);
        Assert.True(LspcRenderer.GetZoomColumns(zoomH).SequenceEqual(columns.Select(c => (byte)c).ToArray()));
        var expected = new ExpectedFrame();
        for (var dy = 0; dy < 16; dy++)
        {
            for (var k = 0; k < columns.Length; k++)
            {
                var column = flipH ? 15 - columns[k] : columns[k];
                expected.Sprite(50 + k, 20 + dy, 2, RenderKit.TilePixel(Opaque, 9, column, dy), sprite: 1, tile: 0);
            }
        }

        expected.AssertMatches(frame);
    }

    public static TheoryData<int, bool> AllHorizontalZooms()
    {
        var data = new TheoryData<int, bool>();
        for (var zoom = 0; zoom < 16; zoom++)
        {
            data.Add(zoom, false);
            data.Add(zoom, true);
        }

        return data;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(254)]
    [InlineData(255)]
    public void VerticalZoom_ShowsTheLinesOfTheL0Table_ThenRepeatsTheLastLine(int zoomV)
    {
        // 16 tiles high: a 256 line window, i.e. exactly the first half of the L0 addressing (no mirroring).
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 8, y: 0, size: 16, zoomV: zoomV);
        for (var t = 0; t < 32; t++)
        {
            RenderKit.SetTile(state, 1, t, tile: 1 + t, palette: 16 + t);
        }

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque), RenderOptions.Default with { Area = RenderArea.FullPlane });

        // The zoom keeps zoomV + 1 lines out of 256; the lines of the window below them show the last line of
        // tile 15 (L0 entry $FF). The window itself keeps its 256 lines.
        var kept = RenderKit.ZoomLines(zoomV);
        Assert.Equal(zoomV + 1, kept.Length);
        if (zoomV == 0)
        {
            Assert.Equal([0x88], kept);
        }
        else if (zoomV == 1)
        {
            Assert.Equal([0x08, 0x88], kept);
        }
        else if (zoomV == 255)
        {
            Assert.Equal(Enumerable.Range(0, 256), kept);
        }

        var expected = new ExpectedFrame(512, 512);
        for (var n = 0; n < 256; n++)
        {
            var source = n < kept.Length ? kept[n] : 0xFF;
            for (var dx = 0; dx < 16; dx++)
            {
                var t = source >> 4;
                expected.Sprite(8 + dx, n, 16 + t, RenderKit.TilePixel(Opaque, 1 + t, dx, source & 15), sprite: 1, tile: t);
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void VerticalFlip_AppliesToTheLineChosenByTheZoom()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 4, zoomV: 127);
        for (var t = 0; t < 32; t++)
        {
            RenderKit.SetTile(state, 1, t, tile: 1 + t, palette: 16 + t, flipV: true);
        }

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var kept = RenderKit.ZoomLines(127);
        var expected = new ExpectedFrame();
        for (var n = 0; n < 64; n++)
        {
            var source = kept[n];
            for (var dx = 0; dx < 16; dx++)
            {
                var t = source >> 4;
                expected.Sprite(dx, n, 16 + t, RenderKit.TilePixel(Opaque, 1 + t, dx, 15 - (source & 15)), sprite: 1, tile: t);
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void Size32_FullZoom_ShowsThe32TilesOver512Lines()
    {
        var state = TallSprite(size: 32, zoomV: 255, y: 40);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque), RenderOptions.Default with { Area = RenderArea.FullPlane });

        var expected = new ExpectedFrame(512, 512);
        for (var line = 0; line < 512; line++)
        {
            PlotLine(expected, y: (40 + line) & 511, tile: line >> 4, row: line & 15);
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void Size32_Shrunk_MirrorsTheSecondHalf_AndPadsTheMiddle()
    {
        var state = TallSprite(size: 32, zoomV: 127, y: 0);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque), RenderOptions.Default with { Area = RenderArea.FullPlane });

        // First half: 128 shrunk lines (tiles 0-15), then the last line of tile 15 down to the middle.
        // Second half, mirrored: the first line of tile 16 from the middle, then 128 shrunk lines (tiles 16-31)
        // that end exactly at the bottom of the 512 line window.
        var kept = RenderKit.ZoomLines(127);
        var expected = new ExpectedFrame(512, 512);
        for (var line = 0; line < 512; line++)
        {
            int tile, row;
            if (line < 128)
            {
                (tile, row) = (kept[line] >> 4, kept[line] & 15);
            }
            else if (line < 256)
            {
                (tile, row) = (15, 15);
            }
            else if (line < 384)
            {
                (tile, row) = (16, 0);
            }
            else
            {
                var source = kept[511 - line];
                (tile, row) = (31 - (source >> 4), 15 - (source & 15));
            }

            PlotLine(expected, line, tile, row);
        }

        expected.AssertMatches(frame);
    }

    [Theory]
    [InlineData(33, 127)]
    [InlineData(33, 63)]
    [InlineData(40, 31)]
    [InlineData(63, 127)]
    public void Size33AndMore_RepeatsTheShrunkSpriteOverTheWholeHeight(int size, int zoomV)
    {
        var state = TallSprite(size, zoomV, y: 0);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque), RenderOptions.Default with { Area = RenderArea.FullPlane });

        // The 32 tiles shrunk to 2 × (zoomV + 1) lines (first half top-down, second half mirrored), repeated.
        var kept = RenderKit.ZoomLines(zoomV);
        var period = 2 * (zoomV + 1);
        var expected = new ExpectedFrame(512, 512);
        for (var line = 0; line < 512; line++)
        {
            var p = line % period;
            int tile, row;
            if (p <= zoomV)
            {
                (tile, row) = (kept[p] >> 4, kept[p] & 15);
            }
            else
            {
                var source = kept[period - 1 - p];
                (tile, row) = (31 - (source >> 4), 15 - (source & 15));
            }

            PlotLine(expected, line, tile, row);
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void Size33_FullZoom_IsTheSameAsSize32()
    {
        var tiles = RenderKit.SpriteTiles(Opaque);
        var options = RenderOptions.Default with { Area = RenderArea.FullPlane };

        var size32 = RenderKit.Render(TallSprite(32, 255, y: 77), tiles, options);
        var size33 = RenderKit.Render(TallSprite(33, 255, y: 77), tiles, options);

        Assert.Equal(size32.Image.Pixels, size33.Image.Pixels);
    }

    [Theory]
    [InlineData(255)]
    [InlineData(127)]
    public void StickyChain_PlacesColumnsSideBySide_AndInheritsYSizeAndVerticalZoom(int zoomV)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 10, x: 40, y: 50, size: 2, zoomH: 15, zoomV: zoomV);
        // The Y, size, X and vertical zoom fields of sticky sprites are ignored by the hardware.
        RenderKit.SetSprite(state, 11, x: 300, y: 0, size: 7, zoomH: 7, zoomV: 3, sticky: true);
        RenderKit.SetSprite(state, 12, x: 5, y: 200, size: 0, zoomH: 0, zoomV: 200, sticky: true);
        for (var sprite = 10; sprite <= 12; sprite++)
        {
            for (var t = 0; t < 8; t++)
            {
                RenderKit.SetTile(state, sprite, t, tile: (sprite * 2) + t, palette: (sprite * 8) + t);
            }
        }

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        // Widths 16, 8 and 1: the columns start at X = 40, 56 and 64.
        var kept = RenderKit.ZoomLines(zoomV);
        var expected = new ExpectedFrame();
        int[] starts = [40, 56, 64];
        int[] zooms = [15, 7, 0];
        for (var c = 0; c < 3; c++)
        {
            var sprite = 10 + c;
            var columns = ZoomColumns[zooms[c]];
            for (var line = 0; line < 32; line++)
            {
                var source = kept[line];
                var t = source >> 4;
                for (var k = 0; k < columns.Length; k++)
                {
                    var color = RenderKit.TilePixel(Opaque, (sprite * 2) + t, columns[k], source & 15);
                    expected.Sprite(starts[c] + k, 50 + line, (sprite * 8) + t, color, sprite, t);
                }
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void X_WrapsAroundAt512_AndTheRightBorderClips()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 505, y: 10, size: 1);   // 7 pixels off screen on the left, 9 visible
        RenderKit.SetSprite(state, 2, x: 312, y: 40, size: 1);   // 8 pixels visible, 8 beyond the right border
        RenderKit.SetSprite(state, 3, x: 320, y: 70, size: 1);   // off screen
        RenderKit.SetSprite(state, 4, x: 496, y: 100, size: 1);  // off screen: 496 + 15 = 511
        RenderKit.SetSprite(state, 5, x: 497, y: 130, size: 1);  // 1 pixel visible at X = 0
        RenderKit.SetSprite(state, 6, x: 500, y: 160, size: 1);  // head: 4 visible pixels...
        RenderKit.SetSprite(state, 7, x: 0, y: 0, size: 0, sticky: true); // ...and its sticky column wraps to X = 4
        for (var sprite = 1; sprite <= 7; sprite++)
        {
            RenderKit.SetTile(state, sprite, 0, tile: sprite, palette: sprite);
        }

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var expected = new ExpectedFrame();
        (int Sprite, int X, int Y)[] placed = [(1, 505, 10), (2, 312, 40), (3, 320, 70), (4, 496, 100), (5, 497, 130), (6, 500, 160), (7, 516, 160)];
        foreach (var (sprite, x, y) in placed)
        {
            for (var dy = 0; dy < 16; dy++)
            {
                for (var dx = 0; dx < 16; dx++)
                {
                    expected.Sprite((x + dx) & 511, y + dy, sprite, RenderKit.TilePixel(Opaque, sprite, dx, dy), sprite, tile: 0);
                }
            }
        }

        expected.AssertMatches(frame);
        Assert.Equal(1, frame.GetOwnerSprite(8, 10));
        Assert.Equal(FrameBuffer.NoSprite, frame.GetOwnerSprite(9, 10));
        Assert.Equal(5, frame.GetOwnerSprite(0, 130));
        Assert.Equal(7, frame.GetOwnerSprite(4, 160));
    }

    [Theory]
    [InlineData(-8)]
    [InlineData(-15)]
    [InlineData(500)] // same as -12: Y wraps at 512
    [InlineData(216)] // cut by the bottom border
    [InlineData(0)]
    public void Y_ClipsAtTheTopAndBottom_AndWraps(int y)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 30, y: y, size: 2);
        RenderKit.SetTile(state, 1, 0, tile: 5, palette: 1);
        RenderKit.SetTile(state, 1, 1, tile: 6, palette: 2);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var top = y >= 496 ? y - 512 : y;
        var expected = new ExpectedFrame();
        for (var line = 0; line < 32; line++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                var t = line / 16;
                expected.Sprite(30 + dx, top + line, 1 + t, RenderKit.TilePixel(Opaque, 5 + t, dx, line % 16), sprite: 1, tile: t);
            }
        }

        expected.AssertMatches(frame);
    }

    [Theory]
    [InlineData(AutoAnim.None, 5, false, 9)]
    [InlineData(AutoAnim.TwoBit, 0, false, 8)]
    [InlineData(AutoAnim.TwoBit, 6, false, 10)]   // (9 & ~3) | (6 & 3)
    [InlineData(AutoAnim.TwoBit, 7, false, 11)]
    [InlineData(AutoAnim.ThreeBit, 0, false, 8)]
    [InlineData(AutoAnim.ThreeBit, 5, false, 13)] // (9 & ~7) | 5
    [InlineData(AutoAnim.ThreeBit, 15, false, 15)] // only the low 3 bits of the counter
    [InlineData(AutoAnim.ThreeBit, 5, true, 9)]   // auto-animation disabled by the register
    [InlineData(AutoAnim.TwoBit, 6, true, 9)]
    public void AutoAnimation_ReplacesTheLowBitsOfTheTileNumber(AutoAnim anim, int counter, bool disabled, int shownTile)
    {
        var state = RenderKit.NewState();
        state.Registers.AutoAnimCounter = counter;
        state.Registers.AutoAnimDisabled = disabled;
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 1);
        RenderKit.SetTile(state, 1, 0, tile: 9, palette: 1, anim: anim);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        AssertShowsTile(frame, shownTile);
    }

    [Fact]
    public void AutoAnimation_ThreeBitFlagWinsOverTwoBitFlag()
    {
        var state = RenderKit.NewState();
        state.Registers.AutoAnimCounter = 6;
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 1);
        // Both flags set: raw attribute word, palette 1, tile 9.
        state.SetTile(1, 0, SpriteTileEntry.FromRaw(9, 0x010C));

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        AssertShowsTile(frame, 14); // (9 & ~7) | 6
    }

    [Fact]
    public void AutoAnimFrameOverride_ReplacesTheCounterOfTheState()
    {
        var state = RenderKit.NewState();
        state.Registers.AutoAnimCounter = 1;
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 1);
        RenderKit.SetTile(state, 1, 0, tile: 8, palette: 1, anim: AutoAnim.ThreeBit);
        var tiles = RenderKit.SpriteTiles(Opaque);

        AssertShowsTile(RenderKit.Render(state, tiles), 9);
        AssertShowsTile(RenderKit.Render(state, tiles, RenderOptions.Default with { AutoAnimFrameOverride = 6 }), 14);
        AssertShowsTile(RenderKit.Render(state, tiles, RenderOptions.Default with { AutoAnimFrameOverride = 0 }), 8);

        state.Registers.AutoAnimDisabled = true;
        AssertShowsTile(RenderKit.Render(state, tiles, RenderOptions.Default with { AutoAnimFrameOverride = 6 }), 8);
    }

    [Fact]
    public void HigherSpriteIndex_IsDrawnOnTop_AndTransparentPixelsShowTheSpriteBelow()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 3, x: 50, y: 50, size: 1);
        RenderKit.SetTile(state, 3, 0, tile: 3, palette: 1);
        RenderKit.SetSprite(state, 7, x: 58, y: 54, size: 1);
        RenderKit.SetTile(state, 7, 0, tile: 4, palette: 2);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Holes));

        var expected = new ExpectedFrame();
        PlotTile(expected, Holes, x: 50, y: 50, tile: 3, palette: 1, sprite: 3);
        PlotTile(expected, Holes, x: 58, y: 54, tile: 4, palette: 2, sprite: 7);
        expected.AssertMatches(frame);
    }

    [Fact]
    public void LineLimit_OnlyTheFirst96SpritesOfAScanlineAreDrawn()
    {
        var state = RenderKit.NewState();
        for (var sprite = 1; sprite <= 100; sprite++)
        {
            // 3 pixels wide (columns 4, 8, 12), side by side.
            RenderKit.SetSprite(state, sprite, x: (sprite - 1) * 3, y: 100, size: 1, zoomH: 2);
            RenderKit.SetTile(state, sprite, 0, tile: 1 + (sprite % 30), palette: sprite);
        }

        // Sprite 101 is alone on its lines: it is not affected.
        RenderKit.SetSprite(state, 101, x: 200, y: 10, size: 1);
        RenderKit.SetTile(state, 101, 0, tile: 5, palette: 101);
        var tiles = RenderKit.SpriteTiles(Opaque);

        var limited = RenderKit.Render(state, tiles);
        var unlimited = RenderKit.Render(state, tiles, RenderOptions.Default with { EnforceSpriteLimits = false });

        foreach (var (frame, last) in new[] { (limited, 96), (unlimited, 100) })
        {
            var expected = new ExpectedFrame();
            for (var sprite = 1; sprite <= last; sprite++)
            {
                for (var dy = 0; dy < 16; dy++)
                {
                    for (var k = 0; k < 3; k++)
                    {
                        var color = RenderKit.TilePixel(Opaque, 1 + (sprite % 30), ZoomColumns[2][k], dy);
                        expected.Sprite(((sprite - 1) * 3) + k, 100 + dy, sprite, color, sprite, tile: 0);
                    }
                }
            }

            PlotTile(expected, Opaque, x: 200, y: 10, tile: 5, palette: 101, sprite: 101);
            expected.AssertMatches(frame);
        }
    }

    [Fact]
    public void FrameLimit_SpritesAfter380AreNotScanned()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 380, x: 10, y: 10, size: 1);
        RenderKit.SetTile(state, 380, 0, tile: 5, palette: 1);
        RenderKit.SetSprite(state, 381, x: 40, y: 10, size: 1);
        RenderKit.SetTile(state, 381, 0, tile: 6, palette: 2);
        RenderKit.SetSprite(state, 447, x: 70, y: 10, size: 1);
        RenderKit.SetTile(state, 447, 0, tile: 7, palette: 3);
        var tiles = RenderKit.SpriteTiles(Opaque);

        var limited = new ExpectedFrame();
        PlotTile(limited, Opaque, x: 10, y: 10, tile: 5, palette: 1, sprite: 380);
        limited.AssertMatches(RenderKit.Render(state, tiles));

        var unlimited = new ExpectedFrame();
        PlotTile(unlimited, Opaque, x: 10, y: 10, tile: 5, palette: 1, sprite: 380);
        PlotTile(unlimited, Opaque, x: 40, y: 10, tile: 6, palette: 2, sprite: 381);
        PlotTile(unlimited, Opaque, x: 70, y: 10, tile: 7, palette: 3, sprite: 447);
        unlimited.AssertMatches(RenderKit.Render(state, tiles, RenderOptions.Default with { EnforceSpriteLimits = false }));
    }

    [Fact]
    public void TileNumber_IsMaskedLikeMame_AndTilesBeyondTheRomAreTransparent()
    {
        // 300 tiles: MAME rounds the address mask up to 512 tiles.
        var pixels = RenderKit.RandomTilePixels(300, seed: 5);
        var tiles = RenderKit.SpriteTiles(pixels);
        Assert.Equal(511, tiles.AddressMask);
        var state = RenderKit.NewState();
        int[] codes = [5, 0x205, 0x40005, 299, 300, 400, 511];
        for (var i = 0; i < codes.Length; i++)
        {
            RenderKit.SetSprite(state, 1 + i, x: i * 20, y: 0, size: 1);
            RenderKit.SetTile(state, 1 + i, 0, tile: codes[i], palette: 1 + i);
        }

        var frame = RenderKit.Render(state, tiles);

        var expected = new ExpectedFrame();
        PlotTile(expected, pixels, x: 0, y: 0, tile: 5, palette: 1, sprite: 1);
        PlotTile(expected, pixels, x: 20, y: 0, tile: 5, palette: 2, sprite: 2);
        PlotTile(expected, pixels, x: 40, y: 0, tile: 5, palette: 3, sprite: 3);
        PlotTile(expected, pixels, x: 60, y: 0, tile: 299, palette: 4, sprite: 4);
        expected.AssertMatches(frame);
    }

    [Fact]
    public void PaletteBank_SelectsThePensAndTheBackdrop()
    {
        var state = RenderKit.NewState();
        state.PaletteBank = 1;
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 1);
        RenderKit.SetTile(state, 1, 0, tile: 3, palette: 200);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var expected = new ExpectedFrame(bank: 1);
        PlotTile(expected, Opaque, x: 0, y: 0, tile: 3, palette: 200, sprite: 1);
        expected.AssertMatches(frame);
        Assert.Equal(RenderKit.BackdropArgb(bank: 1), frame.Image[100, 100]);
        Assert.NotEqual(RenderKit.BackdropArgb(bank: 0), frame.Image[100, 100]);
    }

    [Fact]
    public void ScreenShadow_UsesTheShadowPens()
    {
        var state = RenderKit.NewState();
        state.Registers.ScreenShadow = true;
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 1);
        RenderKit.SetTile(state, 1, 0, tile: 3, palette: 7);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var pen = (7 * 16) + RenderKit.TilePixel(Opaque, 3, 0, 0);
        Assert.Equal(new NeoColor(RenderKit.PenWord(0, pen)).ToArgb32Shadow(), frame.Image[0, 0]);
        Assert.Equal(new NeoColor(RenderKit.PenWord(0, 0xFFF)).ToArgb32Shadow(), frame.Image[100, 100]);
        Assert.NotEqual(RenderKit.BackdropArgb(), frame.Image[100, 100]);
    }

    [Fact]
    public void Sprite0_IsDrawnAgainAfterTheOthers_SoItIsOnTop()
    {
        // MAME (and the hardware) fill the rest of the scanline list with sprite #0: it is drawn above every sprite.
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 0, x: 50, y: 50, size: 1);
        RenderKit.SetTile(state, 0, 0, tile: 3, palette: 1);
        RenderKit.SetSprite(state, 5, x: 58, y: 54, size: 1);
        RenderKit.SetTile(state, 5, 0, tile: 4, palette: 2);

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var expected = new ExpectedFrame();
        PlotTile(expected, Opaque, x: 58, y: 54, tile: 4, palette: 2, sprite: 5);
        PlotTile(expected, Opaque, x: 50, y: 50, tile: 3, palette: 1, sprite: 0);
        expected.AssertMatches(frame);
    }

    [Fact]
    public void Sprite0_StaysBelow_WhenTheScanlineListIsFull()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 0, x: 50, y: 50, size: 1);
        RenderKit.SetTile(state, 0, 0, tile: 3, palette: 1);
        RenderKit.SetSprite(state, 1, x: 58, y: 50, size: 1);
        RenderKit.SetTile(state, 1, 0, tile: 4, palette: 2);
        for (var sprite = 2; sprite <= 95; sprite++)
        {
            RenderKit.SetSprite(state, sprite, x: 100 + (sprite * 2), y: 50, size: 1, zoomH: 0);
            RenderKit.SetTile(state, sprite, 0, tile: 5, palette: sprite);
        }

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        // 96 sprites (0-95) on the lines 50-65: no room for the extra sprite #0 entry.
        var expected = new ExpectedFrame();
        PlotTile(expected, Opaque, x: 50, y: 50, tile: 3, palette: 1, sprite: 0);
        PlotTile(expected, Opaque, x: 58, y: 50, tile: 4, palette: 2, sprite: 1);
        for (var sprite = 2; sprite <= 95; sprite++)
        {
            for (var dy = 0; dy < 16; dy++)
            {
                expected.Sprite(100 + (sprite * 2), 50 + dy, sprite, RenderKit.TilePixel(Opaque, 5, 8, dy), sprite, tile: 0);
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void Sprite0_WithSize0_IsDrawnOnEveryScanline()
    {
        // MAME quirk: the extra sprite #0 entry is not filtered by parse_sprites, and sprite_on_scanline accepts
        // 0 rows: an "unused" sprite #0 shows its 32 tiles over the whole height.
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 0, x: 10, y: 0, size: 0);
        for (var t = 0; t < 32; t++)
        {
            RenderKit.SetTile(state, 0, t, tile: 1 + t, palette: 16 + t);
        }

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var expected = new ExpectedFrame();
        for (var line = 0; line < 224; line++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                var t = line >> 4;
                expected.Sprite(10 + dx, line, 16 + t, RenderKit.TilePixel(Opaque, 1 + t, dx, line & 15), sprite: 0, tile: t);
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void Sprite0_Sticky_IsChainedToTheLastSpriteOfTheScanline()
    {
        // MAME quirk: the extra sprite #0 entry goes through the chaining code of draw_sprites.
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 5, x: 30, y: 40, size: 1);
        RenderKit.SetTile(state, 5, 0, tile: 4, palette: 2);
        RenderKit.SetSprite(state, 0, x: 0, y: 0, size: 0, sticky: true);
        RenderKit.SetTile(state, 0, 0, tile: 3, palette: 1); // the other tiles of sprite 0 are the transparent tile 0

        var frame = RenderKit.Render(state, RenderKit.SpriteTiles(Opaque));

        var expected = new ExpectedFrame();
        PlotTile(expected, Opaque, x: 30, y: 40, tile: 4, palette: 2, sprite: 5);
        PlotTile(expected, Opaque, x: 46, y: 40, tile: 3, palette: 1, sprite: 0);
        expected.AssertMatches(frame);
    }

    private static VideoState TallSprite(int size, int zoomV, int y)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 100, y: y, size: size, zoomV: zoomV);
        for (var t = 0; t < 32; t++)
        {
            RenderKit.SetTile(state, 1, t, tile: 1 + t, palette: 16 + t);
        }

        return state;
    }

    /// <summary>One line of the sprite made by <see cref="TallSprite"/>.</summary>
    private static void PlotLine(ExpectedFrame expected, int y, int tile, int row)
    {
        for (var dx = 0; dx < 16; dx++)
        {
            expected.Sprite(100 + dx, y, 16 + tile, RenderKit.TilePixel(Opaque, 1 + tile, dx, row), sprite: 1, tile: tile);
        }
    }

    private static void PlotTile(ExpectedFrame expected, byte[] pixels, int x, int y, int tile, int palette, int sprite)
    {
        for (var dy = 0; dy < 16; dy++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                expected.Sprite(x + dx, y + dy, palette, RenderKit.TilePixel(pixels, tile, dx, dy), sprite, tile: 0);
            }
        }
    }

    private static void AssertShowsTile(FrameBuffer frame, int tile)
    {
        var expected = new ExpectedFrame();
        PlotTile(expected, Opaque, x: 0, y: 0, tile: tile, palette: 1, sprite: 1);
        expected.AssertMatches(frame);
    }
}
