using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>Rendering of a single sticky chain into a fitted picture.</summary>
public class ObjectRendererTests
{
    private static readonly byte[] Holes = RenderKit.RandomTilePixels(40, seed: 51, opaque: false);
    private static readonly SpriteTileSet Tiles = RenderKit.SpriteTiles(Holes);

    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void Measure_FindsTheChainFromAnyOfItsSprites(int sprite)
    {
        var state = ChainScene();

        var bounds = ObjectRenderer.Measure(state, sprite);

        Assert.Equal(new SpriteChainBounds(FirstSprite: 10, SpriteCount: 3, X: 40, Y: 50, Width: 16 + 8 + 1, Height: 32), bounds);
        Assert.False(bounds.IsEmpty);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 16)]
    [InlineData(31, 496)]
    [InlineData(32, 512)]
    [InlineData(33, 512)]
    [InlineData(63, 512)]
    public void Measure_HeightIsTheDisplayWindow(int size, int height)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 5, x: 300, y: -10, size: size, zoomH: 4, zoomV: 17);

        var bounds = ObjectRenderer.Measure(state, 5);

        Assert.Equal(new SpriteChainBounds(5, 1, 300, -10, 5, height), bounds);
        Assert.Equal(size == 0, bounds.IsEmpty);
    }

    [Fact]
    public void Measure_SingleSprites_StickySprite0_AndLongChains()
    {
        var state = RenderKit.NewState();
        // Sprite 0 with the sticky bit has no head: it is never displayed on its own.
        RenderKit.SetSprite(state, 0, x: 0, y: 0, size: 5, sticky: true);
        RenderKit.SetSprite(state, 1, x: 0, y: 0, size: 5, sticky: true);
        RenderKit.SetSprite(state, 2, x: 7, y: 9, size: 3);
        for (var sprite = 100; sprite < 140; sprite++)
        {
            RenderKit.SetSprite(state, sprite, x: 20, y: 30, size: 2, sticky: sprite != 100);
        }

        Assert.Equal(new SpriteChainBounds(0, 2, 0, 0, 32, 0), ObjectRenderer.Measure(state, 1));
        Assert.Equal(new SpriteChainBounds(2, 1, 7, 9, 16, 48), ObjectRenderer.Measure(state, 2));
        // 40 sprites of 16 pixels = 640: the chain covers the whole plane width.
        Assert.Equal(new SpriteChainBounds(100, 40, 20, 30, 512, 32), ObjectRenderer.Measure(state, 139));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectRenderer.Measure(state, 448));
        Assert.Throws<ArgumentOutOfRangeException>(() => ObjectRenderer.Measure(state, -1));
    }

    [Fact]
    public void Render_DrawsTheChainAlone_OnATransparentBackground()
    {
        var state = ChainScene();
        // Another sprite over the chain and a fix cell: they must not appear.
        RenderKit.SetSprite(state, 20, x: 44, y: 54, size: 1);
        RenderKit.SetTile(state, 20, 0, tile: 9, palette: 77);
        state.SetFixCell(6, 9, new FixCell(tile: 1, palette: 1));

        var picture = new ObjectRenderer().Render(state, 11, Tiles, RenderKit.Zoom);

        Assert.Equal(25, picture.Width);
        Assert.Equal(32, picture.Height);
        int[][] columns = [[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15], [0, 2, 4, 6, 8, 10, 12, 14], [8]];
        int[] starts = [0, 16, 24];
        var expected = new PixelBuffer(25, 32);
        for (var c = 0; c < 3; c++)
        {
            var sprite = 10 + c;
            for (var line = 0; line < 32; line++)
            {
                for (var k = 0; k < columns[c].Length; k++)
                {
                    var t = line / 16;
                    var color = RenderKit.TilePixel(Holes, (sprite * 2) + t, columns[c][k], line % 16);
                    expected[starts[c] + k, line] = color == 0 ? 0 : RenderKit.PenArgb((((sprite * 8) + t) * 16) + color);
                }
            }
        }

        Assert.Equal(expected.Pixels, picture.Pixels);
        Assert.Contains(0u, picture.Pixels);
    }

    [Fact]
    public void RenderFrame_GivesTheOwners()
    {
        var state = ChainScene();

        var frame = new ObjectRenderer().RenderFrame(state, 10, Tiles, RenderKit.Zoom);

        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var owner = frame.GetOwnerSprite(x, y);
                if (owner != FrameBuffer.NoSprite)
                {
                    Assert.Equal(x < 16 ? 10 : x < 24 ? 11 : 12, owner);
                    Assert.Equal(y / 16, frame.GetOwnerTile(x, y));
                }
                else
                {
                    Assert.Equal(0u, frame.Image[x, y]);
                }
            }
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Render_IsTheChainCutOutOfTheFullPlane(int seed)
    {
        // Random scene: for a few chains, the object picture must be what the complete renderer draws for these
        // sprites alone, at the position of the chain (wrapping around the plane).
        var scene = RandomScene.Create(seed, hiddenRatio: 0.5);
        var objects = new ObjectRenderer();
        var renderer = new LspcRenderer();
        var plane = FrameBuffer.Create(RenderArea.FullPlane);
        var checkedChains = 0;
        for (var sprite = 1; sprite < 448 && checkedChains < 12; sprite += 17)
        {
            var bounds = ObjectRenderer.Measure(scene.State, sprite);
            if (bounds.IsEmpty)
            {
                Assert.True(objects.Render(scene.State, sprite, scene.Sprites, scene.Zoom).Pixels.Length == 0);
                continue;
            }

            checkedChains++;
            var options = new RenderOptions
            {
                Area = RenderArea.FullPlane,
                Layers = RenderLayers.Sprites,
                EnforceSpriteLimits = false,
                SpriteFilter = SpriteSet.FromRange(bounds.FirstSprite, bounds.SpriteCount),
            };
            renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, options, plane);

            var picture = objects.Render(scene.State, sprite, scene.Sprites, scene.Zoom);

            Assert.Equal(bounds.Width, picture.Width);
            Assert.Equal(bounds.Height, picture.Height);
            for (var y = 0; y < picture.Height; y++)
            {
                for (var x = 0; x < picture.Width; x++)
                {
                    var expected = plane.Image[(bounds.X + x) & 511, (bounds.Y + y) & 511];
                    if (expected != picture[x, y])
                    {
                        Assert.Fail($"Seed {seed}, chain {bounds}: pixel ({x}, {y}) is {picture[x, y]:X8}, expected {expected:X8}.");
                    }
                }
            }
        }

        Assert.True(checkedChains >= 5);
    }

    [Fact]
    public void Render_IgnoresTheHardwareLimits()
    {
        var state = RenderKit.NewState();
        for (var sprite = 1; sprite <= 120; sprite++)
        {
            RenderKit.SetSprite(state, sprite, x: sprite, y: 100, size: 1);
            RenderKit.SetTile(state, sprite, 0, tile: 5, palette: sprite);
        }

        RenderKit.SetSprite(state, 400, x: 10, y: 10, size: 1);
        RenderKit.SetTile(state, 400, 0, tile: 6, palette: 3);
        var objects = new ObjectRenderer();

        // Sprite 110 is beyond the 96 sprites of its scanlines, sprite 400 beyond the 381 scanned sprites.
        foreach (var (sprite, tile, palette) in new[] { (110, 5, 110), (400, 6, 3) })
        {
            var picture = objects.Render(state, sprite, Tiles, RenderKit.Zoom);

            Assert.Equal(16, picture.Width);
            Assert.Equal(16, picture.Height);
            for (var y = 0; y < 16; y++)
            {
                for (var x = 0; x < 16; x++)
                {
                    var color = RenderKit.TilePixel(Holes, tile, x, y);
                    Assert.Equal(color == 0 ? 0 : RenderKit.PenArgb((palette * 16) + color), picture[x, y]);
                }
            }
        }
    }

    [Fact]
    public void Render_Size0_GivesAnEmptyPicture()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 5, x: 10, y: 10, size: 0);

        var picture = new ObjectRenderer().Render(state, 5, Tiles, RenderKit.Zoom);

        Assert.Equal(16, picture.Width);
        Assert.Equal(0, picture.Height);
    }

    [Fact]
    public void Render_AutoAnimFrame_OverridesTheCounter()
    {
        var state = RenderKit.NewState();
        state.Registers.AutoAnimCounter = 1;
        RenderKit.SetSprite(state, 5, x: 10, y: 10, size: 1);
        RenderKit.SetTile(state, 5, 0, tile: 8, palette: 1, anim: AutoAnim.ThreeBit);
        var objects = new ObjectRenderer();

        var fromState = objects.Render(state, 5, Tiles, RenderKit.Zoom);
        var frame6 = objects.Render(state, 5, Tiles, RenderKit.Zoom, autoAnimFrame: 6);

        Assert.Equal(TilePicture(9, palette: 1), fromState.Pixels);
        Assert.Equal(TilePicture(14, palette: 1), frame6.Pixels);
    }

    private static uint[] TilePicture(int tile, int palette)
    {
        var pixels = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            var color = Holes[(tile * 256) + i];
            pixels[i] = color == 0 ? 0 : RenderKit.PenArgb((palette * 16) + color);
        }

        return pixels;
    }

    /// <summary>A chain of three sprites (10, 11, 12) of widths 16, 8 and 1, two tiles high, at (40, 50).</summary>
    private static VideoState ChainScene()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 10, x: 40, y: 50, size: 2, zoomH: 15);
        RenderKit.SetSprite(state, 11, x: 300, y: 0, size: 7, zoomH: 7, zoomV: 3, sticky: true);
        RenderKit.SetSprite(state, 12, x: 5, y: 200, size: 0, zoomH: 0, zoomV: 200, sticky: true);
        for (var sprite = 10; sprite <= 12; sprite++)
        {
            for (var t = 0; t < 8; t++)
            {
                RenderKit.SetTile(state, sprite, t, tile: (sprite * 2) + t, palette: (sprite * 8) + t);
            }
        }

        return state;
    }
}
