using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>
/// The production renderer must give, pixel for pixel, the picture of the literal port of MAME 0.276
/// (<see cref="MameReference"/>) on random video states.
/// </summary>
public class MameEquivalenceTests
{
    public static TheoryData<int, double> Scenes()
    {
        var data = new TheoryData<int, double>();
        for (var seed = 1; seed <= 40; seed++)
        {
            // Sparse scenes (few sprites per line), dense scenes (the 96 sprites per line limit applies) and
            // scenes in between.
            data.Add(seed, 0.1);
            data.Add(1000 + seed, 0.7);
            data.Add(2000 + seed, 0.93);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Scenes))]
    public void RandomScene_MatchesMame(int seed, double hiddenRatio)
    {
        var scene = RandomScene.Create(seed, hiddenRatio);

        var expected = scene.RenderReference();
        var actual = scene.Render();

        AssertSameImage(expected, actual.Image.Pixels, LspcRenderer.VisibleWidth);
    }

    [Theory]
    [InlineData(1, MameReference.FIX_BANKTYPE_GAROU, FixBankType.Garou)]
    [InlineData(2, MameReference.FIX_BANKTYPE_GAROU, FixBankType.Garou)]
    [InlineData(3, MameReference.FIX_BANKTYPE_KOF2000, FixBankType.Kof2000)]
    [InlineData(4, MameReference.FIX_BANKTYPE_KOF2000, FixBankType.Kof2000)]
    [InlineData(5, MameReference.FIX_BANKTYPE_STD, FixBankType.Standard)]
    public void BankedFixLayer_MatchesMame(int seed, int mameBankType, FixBankType bankType)
    {
        // 16384 tiles = 512 KiB S-ROM: larger than 128 KiB, so MAME applies the bank switching.
        var scene = RandomScene.Create(seed, hiddenRatio: 0.9, gameFixTiles: 16384);
        scene.State.Registers.FixedLayerSource = FixSource.Game;
        if (bankType == FixBankType.Garou)
        {
            // Bank markers of Garou / Metal Slug 3: $7500+k = $0200 and $7580+k = $FFxx select bank xx & 3.
            var random = new Random(seed);
            for (var k = 0; k < 64; k += 2)
            {
                if (random.Next(3) == 0)
                {
                    scene.State.Vram[0x7500 + k] = 0x0200;
                    scene.State.Vram[0x7580 + k] = (ushort)(0xFF00 | random.Next(256));
                }
            }
        }

        var expected = scene.RenderReference(mameBankType);
        var actual = scene.Render(RenderOptions.Default with { FixBankType = bankType });

        AssertSameImage(expected, actual.Image.Pixels, LspcRenderer.VisibleWidth);
    }

    [Fact]
    public void BankType_IsIgnored_ForBiosSourceAndSmallRoms()
    {
        // MAME: banked = m_fixed_layer_source && addr_mask > 0x1ffff.
        var big = RandomScene.Create(7, hiddenRatio: 0.9, gameFixTiles: 16384);
        big.State.Registers.FixedLayerSource = FixSource.Bios;
        AssertSameImage(
            big.RenderReference(MameReference.FIX_BANKTYPE_GAROU),
            big.Render(RenderOptions.Default with { FixBankType = FixBankType.Garou }).Image.Pixels,
            LspcRenderer.VisibleWidth);

        var small = RandomScene.Create(8, hiddenRatio: 0.9, gameFixTiles: 4096);
        small.State.Registers.FixedLayerSource = FixSource.Game;
        AssertSameImage(
            small.RenderReference(MameReference.FIX_BANKTYPE_KOF2000),
            small.Render(RenderOptions.Default with { FixBankType = FixBankType.Kof2000 }).Image.Pixels,
            LspcRenderer.VisibleWidth);
    }

    [Theory]
    [InlineData(11, 0.1)]
    [InlineData(12, 0.7)]
    [InlineData(13, 0.93)]
    public void FullPlane_ContainsTheVisibleArea(int seed, double hiddenRatio)
    {
        var scene = RandomScene.Create(seed, hiddenRatio);

        var visible = scene.Render();
        var plane = scene.Render(RenderOptions.Default with { Area = RenderArea.FullPlane });

        Assert.Equal(LspcRenderer.PlaneSize, plane.Width);
        Assert.Equal(LspcRenderer.PlaneSize, plane.Height);
        for (var y = 0; y < visible.Height; y++)
        {
            for (var x = 0; x < visible.Width; x++)
            {
                var v = (y * visible.Width) + x;
                var p = (y * plane.Width) + x;
                if (visible.Image.Pixels[v] != plane.Image.Pixels[p]
                    || visible.OwnerSprite[v] != plane.OwnerSprite[p]
                    || visible.OwnerTile[v] != plane.OwnerTile[p]
                    || visible.FixMask[v] != plane.FixMask[p])
                {
                    Assert.Fail($"Seed {seed}: the full plane differs from the visible area at ({x}, {y}).");
                }
            }
        }
    }

    [Theory]
    [InlineData(21, 0.1)]
    [InlineData(22, 0.7)]
    [InlineData(23, 0.93)]
    public void OwnerSprite_IsTheSpriteThatDrewThePixel(int seed, double hiddenRatio)
    {
        var scene = RandomScene.Create(seed, hiddenRatio);
        var sprites = RenderOptions.Default with { Layers = RenderLayers.Backdrop | RenderLayers.Sprites };
        var full = scene.Render(sprites);

        // Every sprite, drawn alone, must show its own pixels exactly where the complete picture says it is on top.
        var renderer = new LspcRenderer();
        var owned = 0;
        var seen = new SpriteSet();
        foreach (var owner in full.OwnerSprite)
        {
            if (owner != FrameBuffer.NoSprite)
            {
                seen.Add(owner);
            }
        }

        Assert.False(seen.IsEmpty);
        foreach (var sprite in seen)
        {
            var alone = scene.Render(sprites with { SpriteFilter = new SpriteSet { sprite } }, renderer);
            for (var i = 0; i < full.OwnerSprite.Length; i++)
            {
                if (full.OwnerSprite[i] == sprite)
                {
                    owned++;
                    if (alone.OwnerSprite[i] != sprite
                        || alone.Image.Pixels[i] != full.Image.Pixels[i]
                        || alone.OwnerTile[i] != full.OwnerTile[i])
                    {
                        Assert.Fail($"Seed {seed}: pixel {i % full.Width},{i / full.Width} is attributed to sprite {sprite} but that sprite alone draws something else.");
                    }
                }
            }
        }

        // And a pixel without owner shows the backdrop.
        var backdrop = scene.State.Registers.ScreenShadow
            ? scene.State.Backdrop.ToArgb32Shadow()
            : scene.State.Backdrop.ToArgb32();
        for (var i = 0; i < full.OwnerSprite.Length; i++)
        {
            if (full.OwnerSprite[i] == FrameBuffer.NoSprite)
            {
                Assert.Equal(backdrop, full.Image.Pixels[i]);
                Assert.Equal(FrameBuffer.NoTile, full.OwnerTile[i]);
            }
        }

        Assert.True(owned > 0);
    }

    internal static void AssertSameImage(ReadOnlySpan<uint> expected, ReadOnlySpan<uint> actual, int width)
    {
        Assert.Equal(expected.Length, actual.Length);
        var differences = 0;
        var first = -1;
        for (var i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                differences++;
                if (first < 0)
                {
                    first = i;
                }
            }
        }

        if (differences != 0)
        {
            Assert.Fail($"{differences} pixels differ from the MAME reference; first at ({first % width}, {first / width}): " +
                $"expected {expected[first]:X8}, got {actual[first]:X8}.");
        }
    }
}
