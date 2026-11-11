using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Rom.Decoding;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>Render options (area, layers, filter, highlight) and the contract of the renderer (no allocation, no side effect).</summary>
public class LspcRendererOptionsTests
{
    private static readonly byte[] Opaque = RenderKit.RandomTilePixels(40, seed: 31);
    private static readonly SpriteTileSet Tiles = RenderKit.SpriteTiles(Opaque);
    private static readonly byte[] FixPixels = RenderKit.RandomFixPixels(64, seed: 32);
    private static readonly FixTileSet Fix = FixTileSet.FromRom(TileEncoders.EncodeFix(FixPixels));

    [Fact]
    public void AreaSizes()
    {
        Assert.Equal((320, 224), LspcRenderer.GetAreaSize(RenderArea.Visible));
        Assert.Equal((512, 512), LspcRenderer.GetAreaSize(RenderArea.FullPlane));
        Assert.Equal(320, FrameBuffer.Create().Width);
        Assert.Equal(224, FrameBuffer.Create().Height);
        Assert.Equal(512, FrameBuffer.Create(RenderArea.FullPlane).Height);
        Assert.Throws<ArgumentOutOfRangeException>(() => new FrameBuffer(513, 10));
    }

    [Fact]
    public void Defaults_ReproduceTheHardwarePicture()
    {
        var options = RenderOptions.Default;

        Assert.Equal(RenderArea.Visible, options.Area);
        Assert.Equal(RenderLayers.All, options.Layers);
        Assert.True(options.EnforceSpriteLimits);
        Assert.Null(options.AutoAnimFrameOverride);
        Assert.Null(options.SpriteFilter);
        Assert.Null(options.HighlightSprites);
        Assert.Equal(FixBankType.Standard, options.FixBankType);
    }

    [Fact]
    public void Layers_CanBeDrawnSeparately()
    {
        var state = SceneWithSpriteAndFix();

        var all = Render(state);
        var none = Render(state, RenderOptions.Default with { Layers = RenderLayers.None });
        var backdrop = Render(state, RenderOptions.Default with { Layers = RenderLayers.Backdrop });
        var sprites = Render(state, RenderOptions.Default with { Layers = RenderLayers.Sprites });
        var fix = Render(state, RenderOptions.Default with { Layers = RenderLayers.Fix });

        Assert.All(none.Image.Pixels, p => Assert.Equal(0u, p));
        Assert.All(backdrop.Image.Pixels, p => Assert.Equal(RenderKit.BackdropArgb(), p));
        Assert.All(backdrop.OwnerSprite, o => Assert.Equal(FrameBuffer.NoSprite, o));

        var spritePixels = 0;
        var fixPixels = 0;
        for (var i = 0; i < all.Image.Pixels.Length; i++)
        {
            // Without the backdrop, what is not drawn is fully transparent; what is drawn is opaque.
            if (all.OwnerSprite[i] != FrameBuffer.NoSprite)
            {
                spritePixels++;
                Assert.Equal(0xFF000000u, sprites.Image.Pixels[i] & 0xFF000000u);
                Assert.Equal(all.OwnerSprite[i], sprites.OwnerSprite[i]);
                if (!all.FixMask[i])
                {
                    Assert.Equal(all.Image.Pixels[i], sprites.Image.Pixels[i]);
                }
            }
            else
            {
                Assert.Equal(0u, sprites.Image.Pixels[i]);
            }

            Assert.False(sprites.FixMask[i]);
            Assert.Equal(FrameBuffer.NoSprite, fix.OwnerSprite[i]);
            if (all.FixMask[i])
            {
                fixPixels++;
                Assert.True(fix.FixMask[i]);
                Assert.Equal(all.Image.Pixels[i], fix.Image.Pixels[i]);
            }
            else
            {
                Assert.Equal(0u, fix.Image.Pixels[i]);
            }
        }

        Assert.Equal(256, spritePixels);
        Assert.Equal(64, fixPixels);
    }

    [Fact]
    public void SpriteFilter_DrawsOnlyTheSelectedSprites_AtTheirPlaceInTheChain()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 10, x: 40, y: 50, size: 1);
        RenderKit.SetSprite(state, 11, x: 0, y: 0, size: 0, zoomH: 7, sticky: true);
        RenderKit.SetSprite(state, 12, x: 0, y: 0, size: 0, sticky: true);
        RenderKit.SetSprite(state, 20, x: 60, y: 55, size: 1); // covers a part of sprite 12
        foreach (var sprite in (int[])[10, 11, 12, 20])
        {
            RenderKit.SetTile(state, sprite, 0, tile: sprite, palette: sprite);
        }

        var frame = Render(state, RenderOptions.Default with { SpriteFilter = new SpriteSet { 12 } });

        // Sprite 12 stays at 40 + 16 + 8 = 64 although sprites 10 and 11 are not drawn, and nothing covers it.
        var expected = new ExpectedFrame();
        for (var dy = 0; dy < 16; dy++)
        {
            for (var dx = 0; dx < 16; dx++)
            {
                expected.Sprite(64 + dx, 50 + dy, 12, RenderKit.TilePixel(Opaque, 12, dx, dy), sprite: 12, tile: 0);
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void SpriteFilter_Empty_DrawsNoSprite()
    {
        var state = SceneWithSpriteAndFix();

        var frame = Render(state, RenderOptions.Default with { SpriteFilter = new SpriteSet(), Layers = RenderLayers.Backdrop | RenderLayers.Sprites });

        new ExpectedFrame().AssertMatches(frame);
    }

    [Fact]
    public void SpriteFilter_DoesNotLiftTheLineLimit()
    {
        var state = RenderKit.NewState();
        for (var sprite = 1; sprite <= 100; sprite++)
        {
            RenderKit.SetSprite(state, sprite, x: (sprite - 1) * 3, y: 100, size: 1, zoomH: 2);
            RenderKit.SetTile(state, sprite, 0, tile: 5, palette: sprite);
        }

        var filter = new SpriteSet { 96, 97 };
        var limited = Render(state, RenderOptions.Default with { SpriteFilter = filter });
        var unlimited = Render(state, RenderOptions.Default with { SpriteFilter = filter, EnforceSpriteLimits = false });

        Assert.Equal(96, limited.GetOwnerSprite(95 * 3, 100));
        Assert.Equal(FrameBuffer.NoSprite, limited.GetOwnerSprite(96 * 3, 100));
        Assert.Equal(96, unlimited.GetOwnerSprite(95 * 3, 100));
        Assert.Equal(97, unlimited.GetOwnerSprite(96 * 3, 100));
        Assert.Equal(FrameBuffer.NoSprite, unlimited.GetOwnerSprite(94 * 3, 100));
    }

    [Theory]
    [InlineData(0x80FF0000u)]
    [InlineData(0xFF00FF00u)]
    [InlineData(0x000000FFu)]
    [InlineData(0x40123456u)]
    public void HighlightSprites_TintsOnlyTheirPixels(uint tint)
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 3, x: 50, y: 50, size: 1);
        RenderKit.SetTile(state, 3, 0, tile: 3, palette: 1);
        RenderKit.SetSprite(state, 7, x: 58, y: 54, size: 1);
        RenderKit.SetTile(state, 7, 0, tile: 4, palette: 2);

        var plain = Render(state);
        var highlighted = Render(state, RenderOptions.Default with { HighlightSprites = new SpriteSet { 7 }, HighlightColor = tint });

        Assert.Equal(plain.OwnerSprite, highlighted.OwnerSprite);
        var tinted = 0;
        for (var i = 0; i < plain.Image.Pixels.Length; i++)
        {
            if (plain.OwnerSprite[i] == 7)
            {
                tinted++;
                Assert.Equal(Blend(plain.Image.Pixels[i], tint), highlighted.Image.Pixels[i]);
            }
            else
            {
                Assert.Equal(plain.Image.Pixels[i], highlighted.Image.Pixels[i]);
            }
        }

        Assert.Equal(256, tinted);
    }

    [Fact]
    public void HighlightSprites_Empty_ChangesNothing()
    {
        var state = SceneWithSpriteAndFix();

        var plain = Render(state);
        var highlighted = Render(state, RenderOptions.Default with { HighlightSprites = new SpriteSet() });

        Assert.Equal(plain.Image.Pixels, highlighted.Image.Pixels);
    }

    [Fact]
    public void FullPlane_ShowsWhatIsOffScreen_AndWrapsOnBothAxes()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 1, x: 400, y: 300, size: 1);
        RenderKit.SetSprite(state, 2, x: 505, y: 500, size: 1);
        RenderKit.SetSprite(state, 3, x: 100, y: -8, size: 1);
        for (var sprite = 1; sprite <= 3; sprite++)
        {
            RenderKit.SetTile(state, sprite, 0, tile: sprite, palette: sprite);
        }

        var frame = Render(state, RenderOptions.Default with { Area = RenderArea.FullPlane });

        var expected = new ExpectedFrame(512, 512);
        (int Sprite, int X, int Y)[] placed = [(1, 400, 300), (2, 505, 500), (3, 100, 504)];
        foreach (var (sprite, x, y) in placed)
        {
            for (var dy = 0; dy < 16; dy++)
            {
                for (var dx = 0; dx < 16; dx++)
                {
                    expected.Sprite((x + dx) & 511, (y + dy) & 511, sprite, RenderKit.TilePixel(Opaque, sprite, dx, dy), sprite, tile: 0);
                }
            }
        }

        expected.AssertMatches(frame);
    }

    [Fact]
    public void EmptySpriteTileSet_DrawsNoSprite()
    {
        var state = SceneWithSpriteAndFix();
        var frame = FrameBuffer.Create();

        new LspcRenderer().Render(state, SpriteTileSet.Empty, Fix, Fix, RenderKit.Zoom, RenderOptions.Default with { Layers = RenderLayers.Backdrop | RenderLayers.Sprites }, frame);

        new ExpectedFrame().AssertMatches(frame);
    }

    [Fact]
    public void Render_ChecksItsArguments()
    {
        var state = RenderKit.NewState();
        var renderer = new LspcRenderer();
        var frame = FrameBuffer.Create();
        var options = RenderOptions.Default;

        Assert.Throws<ArgumentNullException>(() => renderer.Render(null!, Tiles, Fix, Fix, RenderKit.Zoom, options, frame));
        Assert.Throws<ArgumentNullException>(() => renderer.Render(state, null!, Fix, Fix, RenderKit.Zoom, options, frame));
        Assert.Throws<ArgumentNullException>(() => renderer.Render(state, Tiles, null!, Fix, RenderKit.Zoom, options, frame));
        Assert.Throws<ArgumentNullException>(() => renderer.Render(state, Tiles, Fix, null!, RenderKit.Zoom, options, frame));
        Assert.Throws<ArgumentNullException>(() => renderer.Render(state, Tiles, Fix, Fix, null!, options, frame));
        Assert.Throws<ArgumentNullException>(() => renderer.Render(state, Tiles, Fix, Fix, RenderKit.Zoom, null!, frame));
        Assert.Throws<ArgumentNullException>(() => renderer.Render(state, Tiles, Fix, Fix, RenderKit.Zoom, options, null!));
        Assert.Throws<ArgumentException>(() => renderer.Render(state, Tiles, Fix, Fix, RenderKit.Zoom, options, new FrameBuffer(512, 512)));
        Assert.Throws<ArgumentException>(() => renderer.Render(state, Tiles, Fix, Fix, RenderKit.Zoom, options with { Area = RenderArea.FullPlane }, frame));
    }

    [Fact]
    public void Render_ClearsTheTarget_AndDoesNotModifyTheState()
    {
        var scene = RandomScene.Create(seed: 41, hiddenRatio: 0.7);
        var before = scene.State.Clone();
        var renderer = new LspcRenderer();
        var frame = FrameBuffer.Create();

        renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, RenderOptions.Default, frame);
        var first = frame.Image.Clone();
        var firstOwners = (ushort[])frame.OwnerSprite.Clone();

        // Same target, same renderer: the result does not depend on what was there before.
        frame.Image.Clear(0xFFABCDEF);
        Array.Fill(frame.OwnerSprite, (ushort)7);
        Array.Fill(frame.FixMask, true);
        renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, RenderOptions.Default, frame);

        Assert.Equal(first.Pixels, frame.Image.Pixels);
        Assert.Equal(firstOwners, frame.OwnerSprite);
        Assert.Equal(before.Vram, scene.State.Vram);
        Assert.Equal(before.PaletteRam, scene.State.PaletteRam);
        Assert.Equal(before.Registers, scene.State.Registers);
    }

    [Fact]
    public void Renderer_CanBeReusedWithOtherOptionsAndSizes()
    {
        var scene = RandomScene.Create(seed: 42, hiddenRatio: 0.7);
        var renderer = new LspcRenderer();
        var plane = RenderOptions.Default with { Area = RenderArea.FullPlane, EnforceSpriteLimits = false };

        var visibleFirst = scene.Render(renderer: renderer);
        var planeReused = scene.Render(plane, renderer);
        var visibleAgain = scene.Render(renderer: renderer);

        Assert.Equal(visibleFirst.Image.Pixels, visibleAgain.Image.Pixels);
        Assert.Equal(scene.Render(plane).Image.Pixels, planeReused.Image.Pixels);
    }

    [Fact]
    public void Render_AllocatesNothing_AfterTheFirstCall()
    {
        var scene = RandomScene.Create(seed: 43, hiddenRatio: 0.7);
        var renderer = new LspcRenderer();
        var frame = FrameBuffer.Create();
        var plain = RenderOptions.Default;
        var decorated = RenderOptions.Default with
        {
            HighlightSprites = SpriteSet.FromRange(10, 50),
            SpriteFilter = SpriteSet.FromRange(0, 300),
            AutoAnimFrameOverride = 3,
            EnforceSpriteLimits = false,
        };

        for (var i = 0; i < 3; i++)
        {
            renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, plain, frame);
            renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, decorated, frame);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10; i++)
        {
            renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, plain, frame);
            renderer.Render(scene.State, scene.Sprites, scene.GameFix, scene.BiosFix, scene.Zoom, decorated, frame);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
    }

    private static VideoState SceneWithSpriteAndFix()
    {
        var state = RenderKit.NewState();
        RenderKit.SetSprite(state, 4, x: 76, y: 60, size: 1);
        RenderKit.SetTile(state, 4, 0, tile: 3, palette: 20);
        state.SetFixCell(10, 10, new FixCell(tile: 11, palette: 3));
        return state;
    }

    private static FrameBuffer Render(VideoState state, RenderOptions? options = null)
    {
        options ??= RenderOptions.Default;
        var frame = FrameBuffer.Create(options.Area);
        new LspcRenderer().Render(state, Tiles, Fix, Fix, RenderKit.Zoom, options, frame);
        return frame;
    }

    /// <summary>Documented tint formula: linear blend of each channel, the tint alpha being the strength.</summary>
    private static uint Blend(uint argb, uint tint)
    {
        var strength = (int)(tint >> 24);
        uint Channel(int shift)
        {
            var color = (int)((argb >> shift) & 0xFF);
            var target = (int)((tint >> shift) & 0xFF);
            return (uint)(((color * (255 - strength)) + (target * strength) + 127) / 255);
        }

        return (argb & 0xFF000000) | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }
}
