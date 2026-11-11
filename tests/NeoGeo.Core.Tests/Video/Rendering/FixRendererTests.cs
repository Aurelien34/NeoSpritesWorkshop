using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Rom.Decoding;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>Fix layer scenarios: placement, palettes, transparency, tile source, priority over the sprites.</summary>
public class FixRendererTests
{
    private static readonly byte[] GamePixels = RenderKit.RandomFixPixels(64, seed: 21, opaque: false);
    private static readonly byte[] BiosPixels = RenderKit.RandomFixPixels(64, seed: 22, opaque: false);
    private static readonly FixTileSet Game = FixTileSet.FromRom(TileEncoders.EncodeFix(GamePixels));
    private static readonly FixTileSet Bios = FixTileSet.FromRom(TileEncoders.EncodeFix(BiosPixels));
    private static readonly byte[] SpritePixels = RenderKit.RandomTilePixels(8, seed: 23);

    [Fact]
    public void Cells_AreDrawnOnAn8PixelGrid_TwoRowsAboveTheScreen()
    {
        var state = RenderKit.NewState();
        state.SetFixCell(0, 2, new FixCell(tile: 5, palette: 1));    // top-left of the screen
        state.SetFixCell(39, 29, new FixCell(tile: 6, palette: 15)); // bottom-right of the screen
        state.SetFixCell(3, 5, new FixCell(tile: 7, palette: 9));

        var frame = Render(state);

        var expected = new ExpectedFrame();
        PlotCell(expected, GamePixels, x: 0, y: 0, tile: 5, palette: 1);
        PlotCell(expected, GamePixels, x: 312, y: 216, tile: 6, palette: 15);
        PlotCell(expected, GamePixels, x: 24, y: 24, tile: 7, palette: 9);
        expected.AssertMatches(frame);
        Assert.True(expected.DrawnPixels > 100);
    }

    [Fact]
    public void Rows0To1And30To31_AreOffScreen_AndAppearInTheFullPlane()
    {
        var state = RenderKit.NewState();
        state.SetFixCell(4, 0, new FixCell(tile: 5, palette: 1));
        state.SetFixCell(5, 1, new FixCell(tile: 6, palette: 2));
        state.SetFixCell(6, 30, new FixCell(tile: 7, palette: 3));
        state.SetFixCell(7, 31, new FixCell(tile: 8, palette: 4));
        state.SetFixCell(39, 16, new FixCell(tile: 9, palette: 5));

        var visible = new ExpectedFrame();
        PlotCell(visible, GamePixels, x: 312, y: 112, tile: 9, palette: 5);
        visible.AssertMatches(Render(state));

        // The plane wraps: scanlines 0-15 (rows 0-1) are plane rows 496-511.
        var plane = new ExpectedFrame(512, 512);
        PlotCell(plane, GamePixels, x: 32, y: 496, tile: 5, palette: 1);
        PlotCell(plane, GamePixels, x: 40, y: 504, tile: 6, palette: 2);
        PlotCell(plane, GamePixels, x: 48, y: 224, tile: 7, palette: 3);
        PlotCell(plane, GamePixels, x: 56, y: 232, tile: 8, palette: 4);
        PlotCell(plane, GamePixels, x: 312, y: 112, tile: 9, palette: 5);
        plane.AssertMatches(Render(state, RenderOptions.Default with { Area = RenderArea.FullPlane }));
    }

    [Theory]
    [InlineData(FixSource.Game)]
    [InlineData(FixSource.Bios)]
    public void Source_SelectsTheGameOrTheBiosTiles(FixSource source)
    {
        var state = RenderKit.NewState();
        state.Registers.FixedLayerSource = source;
        state.SetFixCell(10, 10, new FixCell(tile: 11, palette: 3));

        var frame = Render(state);

        var expected = new ExpectedFrame();
        PlotCell(expected, source == FixSource.Game ? GamePixels : BiosPixels, x: 80, y: 64, tile: 11, palette: 3);
        expected.AssertMatches(frame);
    }

    [Fact]
    public void TileNumber_IsMaskedByTheRomSize()
    {
        // 64 tiles: MAME masks the byte offset with (rom size - 1), i.e. the tile number with 63.
        Assert.Equal(63, Game.AddressMask);
        var state = RenderKit.NewState();
        state.SetFixCell(1, 2, new FixCell(tile: 0x045, palette: 1));
        state.SetFixCell(2, 2, new FixCell(tile: 0xFC6, palette: 2));

        var frame = Render(state);

        var expected = new ExpectedFrame();
        PlotCell(expected, GamePixels, x: 8, y: 0, tile: 5, palette: 1);
        PlotCell(expected, GamePixels, x: 16, y: 0, tile: 6, palette: 2);
        expected.AssertMatches(frame);
    }

    [Fact]
    public void Fix_IsAboveTheSprites_AndKeepsTheSpriteOwner()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 4, x: 76, y: 60, size: 1);
        RenderKit.SetTile(state, 4, 0, tile: 3, palette: 20);
        state.SetFixCell(10, 10, new FixCell(tile: 11, palette: 3)); // pixels 80-87, 64-71: inside the sprite

        var frame = Render(state);

        var expected = new ExpectedFrame();
        for (var dy = 0; dy < 16; dy++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                expected.Sprite(76 + dx, 60 + dy, 20, RenderKit.TilePixel(SpritePixels, 3, dx, dy), sprite: 4, tile: 0);
            }
        }

        PlotCell(expected, GamePixels, x: 80, y: 64, tile: 11, palette: 3);
        expected.AssertMatches(frame);

        // A transparent fix pixel shows the sprite; an opaque one hides it but the sprite is still the owner.
        var opaque = FirstPixel(GamePixels, 11, transparent: false);
        var transparent = FirstPixel(GamePixels, 11, transparent: true);
        Assert.True(frame.IsFix(80 + opaque.X, 64 + opaque.Y));
        Assert.Equal(4, frame.GetOwnerSprite(80 + opaque.X, 64 + opaque.Y));
        Assert.Equal(0, frame.GetOwnerTile(80 + opaque.X, 64 + opaque.Y));
        Assert.False(frame.IsFix(80 + transparent.X, 64 + transparent.Y));
        Assert.Equal(
            RenderKit.PenArgb((20 * 16) + RenderKit.TilePixel(SpritePixels, 3, 4 + transparent.X, 4 + transparent.Y)),
            frame.Image[80 + transparent.X, 64 + transparent.Y]);
    }

    [Fact]
    public void StandaloneRenderer_DrawsOverTheExistingContent()
    {
        var state = RenderKit.NewState();
        state.SetFixCell(10, 10, new FixCell(tile: 11, palette: 3));
        var frame = FrameBuffer.Create();
        frame.Image.Clear(0xFF123456);
        frame.OwnerSprite[0] = 42;

        new FixRenderer().Render(state, Game, Bios, frame);

        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var inCell = x is >= 80 and < 88 && y is >= 64 and < 72;
                var color = inCell ? GamePixels[(11 * 64) + ((y - 64) * 8) + (x - 80)] : 0;
                Assert.Equal(color != 0 ? RenderKit.PenArgb((3 * 16) + color) : 0xFF123456, frame.Image[x, y]);
                Assert.Equal(color != 0, frame.IsFix(x, y));
            }
        }

        Assert.Equal(42, frame.OwnerSprite[0]);
    }

    [Fact]
    public void StandaloneRenderer_ChecksTheTargetSize()
    {
        var state = RenderKit.NewState();
        var renderer = new FixRenderer();

        Assert.Throws<ArgumentException>(() => renderer.Render(state, Game, Bios, new FrameBuffer(512, 512)));
        Assert.Throws<ArgumentException>(() => renderer.Render(state, Game, Bios, FrameBuffer.Create(), RenderArea.FullPlane));
        renderer.Render(state, Game, Bios, new FrameBuffer(512, 512), RenderArea.FullPlane);
    }

    [Fact]
    public void EmptyTileSet_DrawsNothing()
    {
        var state = RenderKit.NewState();
        state.SetFixCell(10, 10, new FixCell(tile: 11, palette: 3));
        var frame = FrameBuffer.Create();

        new LspcRenderer().Render(state, RenderKit.SpriteTiles(SpritePixels), FixTileSet.Empty, Bios, RenderKit.Zoom, RenderOptions.Default, frame);

        new ExpectedFrame().AssertMatches(frame);
    }

    private static FrameBuffer Render(VideoState state, RenderOptions? options = null)
    {
        options ??= RenderOptions.Default;
        var frame = FrameBuffer.Create(options.Area);
        new LspcRenderer().Render(state, RenderKit.SpriteTiles(SpritePixels), Game, Bios, RenderKit.Zoom, options, frame);
        return frame;
    }

    private static void PlotCell(ExpectedFrame expected, byte[] pixels, int x, int y, int tile, int palette)
    {
        for (var dy = 0; dy < 8; dy++)
        {
            for (var dx = 0; dx < 8; dx++)
            {
                expected.Fix(x + dx, y + dy, palette, pixels[(tile * 64) + (dy * 8) + dx]);
            }
        }
    }

    private static (int X, int Y) FirstPixel(byte[] pixels, int tile, bool transparent)
    {
        for (var i = 0; i < 64; i++)
        {
            if ((pixels[(tile * 64) + i] == 0) == transparent)
            {
                return (i % 8, i / 8);
            }
        }

        throw new InvalidOperationException("The test tile has no such pixel.");
    }
}
