using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Tests.Rom.Decoding;

public class SpriteTileSetTests
{
    /// <summary>
    /// Literal port of MAME 0.276 <c>neosprite_regular_device::draw_pixel</c> (reads the raw region directly),
    /// an implementation independent from the optimized decoder that <see cref="SpriteTileSet"/> follows.
    /// </summary>
    private static int MameRegularPixel(byte[] region, int tile, int x, int y)
    {
        var romaddr = (tile << 8) | (y << 4) | x;
        var src = ((romaddr & ~0xff) >> 1) | (((romaddr & 0x8) ^ 0x8) << 3) | ((romaddr & 0xf0) >> 2);
        var bit = romaddr & 0x7;
        return (((region[src + 3] >> bit) & 1) << 3)
            | (((region[src + 1] >> bit) & 1) << 2)
            | (((region[src + 2] >> bit) & 1) << 1)
            | ((region[src] >> bit) & 1);
    }

    private static byte[] Gradient(int tileCount)
    {
        var tiles = new byte[tileCount * 256];
        for (var t = 0; t < tileCount; t++)
        {
            for (var y = 0; y < 16; y++)
            {
                for (var x = 0; x < 16; x++)
                {
                    tiles[(t * 256) + (y * 16) + x] = (byte)((x + y + t) & 0x0F);
                }
            }
        }

        return tiles;
    }

    [Fact]
    public void HandBuiltTile_RoundTripsThroughCRomPair()
    {
        var tiles = Gradient(3);
        var (odd, even) = TileEncoders.EncodeSpritePair(tiles);

        var set = SpriteTileSet.FromCRomPair(odd, even);

        Assert.Equal(3, set.TileCount);
        for (var t = 0; t < 3; t++)
        {
            Assert.Equal(tiles.AsSpan(t * 256, 256), set.GetTilePixels(t));
        }
    }

    [Fact]
    public void RandomTiles_RoundTripThroughMameRegion()
    {
        var tiles = TileEncoders.RandomIndices(64 * 256, seed: 1);
        var region = TileEncoders.InterleaveLoad16Byte(TileEncoders.EncodeSpritePair(tiles));

        var set = SpriteTileSet.FromMameRegion(region);

        Assert.Equal(64, set.TileCount);
        Assert.Equal(tiles, set.Pixels);
    }

    [Fact]
    public void SinglePixel_IsReadFromTheMameRegionLayout()
    {
        // Pixel (0,0) = 15: left half (bytes 0x40-0x7F), line 0, bit 0 of b0..b3.
        var region = new byte[128];
        region[0x40] = region[0x41] = region[0x42] = region[0x43] = 0x01;
        // Pixel (15,15) = 0b0101 = bit 7 of b0 (plane 0) and b1 (plane 2): right half, line 15.
        region[0x3C] = 0x80;
        region[0x3D] = 0x80;

        var pixels = SpriteTileSet.FromMameRegion(region).GetTilePixels(0);

        Assert.Equal(15, pixels[0]);
        Assert.Equal(0b0101, pixels[255]);
        Assert.Equal(2, pixels.ToArray().Count(p => p != 0));
    }

    [Fact]
    public void MameRegion_MatchesMameRegularDrawPixel()
    {
        var region = TileEncoders.RandomIndices(16 * 128, seed: 2);
        for (var i = 0; i < region.Length; i++)
        {
            region[i] = (byte)(region[i] * 17 ^ i);
        }

        var set = SpriteTileSet.FromMameRegion(region);

        for (var t = 0; t < 16; t++)
        {
            var pixels = set.GetTilePixels(t);
            for (var y = 0; y < 16; y++)
            {
                for (var x = 0; x < 16; x++)
                {
                    Assert.Equal(MameRegularPixel(region, t, x, y), pixels[(y * 16) + x]);
                }
            }
        }
    }

    [Fact]
    public void CRomPairAndMameRegion_AreEquivalent()
    {
        var odd = TileEncoders.RandomIndices(40 * 64, seed: 3);
        var even = TileEncoders.RandomIndices(40 * 64, seed: 4);
        for (var i = 0; i < odd.Length; i++)
        {
            odd[i] = (byte)(odd[i] * 31 + i);
            even[i] = (byte)(even[i] * 13 ^ (i >> 3));
        }

        var fromPair = SpriteTileSet.FromCRomPair(odd, even);
        var fromRegion = SpriteTileSet.FromMameRegion(TileEncoders.InterleaveLoad16Byte((odd, even)));

        Assert.Equal(fromRegion.TileCount, fromPair.TileCount);
        Assert.Equal(fromRegion.AddressMask, fromPair.AddressMask);
        Assert.Equal(fromRegion.Pixels, fromPair.Pixels);
    }

    [Fact]
    public void SeveralPairs_AreLoadedOneAfterTheOther()
    {
        var first = TileEncoders.EncodeSpritePair(TileEncoders.RandomIndices(8 * 256, seed: 5));
        var second = TileEncoders.EncodeSpritePair(TileEncoders.RandomIndices(4 * 256, seed: 6));

        var fromPairs = SpriteTileSet.FromCRomPairs([first, second]);
        var fromRegion = SpriteTileSet.FromMameRegion(TileEncoders.InterleaveLoad16Byte(first, second));

        Assert.Equal(12, fromPairs.TileCount);
        Assert.Equal(15, fromPairs.AddressMask);
        Assert.Equal(fromRegion.Pixels, fromPairs.Pixels);
    }

    [Fact]
    public void LargeInput_ParallelDecodeMatchesReference()
    {
        // 3 blocks of 4096 tiles + a partial one: exercises the parallel path.
        const int tileCount = (4096 * 3) + 100;
        var region = TileEncoders.RandomIndices(tileCount * 128, seed: 7);
        for (var i = 0; i < region.Length; i++)
        {
            region[i] = (byte)((region[i] << 4) | (region[(i * 7) % region.Length] & 0x0F));
        }

        var set = SpriteTileSet.FromMameRegion(region);
        var (odd, even) = SplitLoad16Byte(region);
        var fromPair = SpriteTileSet.FromCRomPair(odd, even);

        Assert.Equal(tileCount, set.TileCount);
        Assert.Equal(set.Pixels, fromPair.Pixels);
        foreach (var t in new[] { 0, 1, 4095, 4096, 8191, 8192, 12287, 12288, tileCount - 1 })
        {
            var pixels = set.GetTilePixels(t);
            for (var i = 0; i < 256; i++)
            {
                Assert.Equal(MameRegularPixel(region, t, i & 15, i >> 4), pixels[i]);
            }
        }
    }

    [Fact]
    public void TileNumbers_AreMaskedLikeMame()
    {
        // 5 tiles: the mask rounds up to 8 tiles; tiles 5-7 are transparent, 8+ wrap around.
        var tiles = Gradient(5);
        var (odd, even) = TileEncoders.EncodeSpritePair(tiles);
        var set = SpriteTileSet.FromCRomPair(odd, even);

        Assert.Equal(5, set.TileCount);
        Assert.Equal(7, set.AddressMask);
        Assert.Equal(set.GetTilePixels(1), set.GetTilePixels(9));
        Assert.Equal(set.GetTilePixels(4), set.GetTilePixels(0xFFFFC));
        Assert.True(set.GetTilePixels(1).IndexOfAnyExcept((byte)0) >= 0);
        foreach (var t in new[] { 5, 6, 7, 13, 0xFFFFF })
        {
            Assert.Equal(256, set.GetTilePixels(t).Length);
            Assert.Equal(-1, set.GetTilePixels(t).IndexOfAnyExcept((byte)0));
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(64, 0)]
    [InlineData(128, 0)]
    [InlineData(129, 1)]
    [InlineData(256, 1)]
    [InlineData(0x500000, 0xFFFF)]   // 5 MiB (pbobblen): rounded up to 8 MiB
    [InlineData(0x1000000, 0x1FFFF)] // 16 MiB
    [InlineData(0x3000000, 0x7FFFF)] // 48 MiB (lastbld2)
    public void AddressMask_FollowsMameGetRegionMask(int regionLength, int expectedMask)
    {
        // MAME: byte mask = highest bit of (len * 2 - 1) and all bits below; tile mask = byte mask >> 8.
        Assert.Equal(expectedMask, MameTileMask(regionLength));
        if (regionLength <= 0x10000)
        {
            Assert.Equal(expectedMask, SpriteTileSet.FromMameRegion(new byte[regionLength]).AddressMask);
        }
    }

    [Fact]
    public void PartialLastTile_IsPaddedWithZeros()
    {
        var tiles = Gradient(2);
        var region = TileEncoders.InterleaveLoad16Byte(TileEncoders.EncodeSpritePair(tiles));
        var truncated = region.AsSpan(0, 128 + 64).ToArray(); // second tile: right half only

        var set = SpriteTileSet.FromMameRegion(truncated);

        Assert.Equal(2, set.TileCount);
        Assert.Equal(tiles.AsSpan(0, 256), set.GetTilePixels(0));
        var second = set.GetTilePixels(1);
        for (var y = 0; y < 16; y++)
        {
            Assert.Equal(-1, second.Slice(y * 16, 8).IndexOfAnyExcept((byte)0));
            Assert.Equal(tiles.AsSpan(256 + (y * 16) + 8, 8), second.Slice((y * 16) + 8, 8));
        }
    }

    [Fact]
    public void GetTileRow_ReturnsOneRow()
    {
        var tiles = Gradient(2);
        var (odd, even) = TileEncoders.EncodeSpritePair(tiles);
        var set = SpriteTileSet.FromCRomPair(odd, even);

        Assert.Equal(tiles.AsSpan(256 + (5 * 16), 16), set.GetTileRow(1, 5));
        Assert.Equal(set.GetTileRow(1, 5), set.GetTileRow(3, 21)); // tile and row masked
        Assert.Equal(16, set.GetTileRow(2, 0).Length);
    }

    [Fact]
    public void EmptyInput_GivesAnEmptySet()
    {
        var set = SpriteTileSet.FromMameRegion([]);

        Assert.Equal(0, set.TileCount);
        Assert.Equal(256, set.GetTilePixels(123).Length);
        Assert.Equal(0, SpriteTileSet.Empty.TileCount);
        Assert.Equal(-1, SpriteTileSet.Empty.GetTileRow(0, 0).IndexOfAnyExcept((byte)0));
    }

    [Fact]
    public void InvalidPairs_AreRejected()
    {
        Assert.Throws<ArgumentException>(() => SpriteTileSet.FromCRomPair(new byte[64], new byte[128]));
        Assert.Throws<ArgumentException>(() => SpriteTileSet.FromCRomPairs([(new byte[100], new byte[100]), (new byte[64], new byte[64])]));
        Assert.Throws<ArgumentException>(() => SpriteTileSet.FromCRomPairs([(new byte[64], null!)]));
    }

    private static int MameTileMask(int len)
    {
        if (len == 0)
        {
            return 0;
        }

        var mask = 0xFFFFFFFFu;
        for (var bit = 0x80000000u; bit != 0; bit >>= 1)
        {
            if ((((uint)len * 2) - 1 & bit) != 0)
            {
                break;
            }

            mask >>= 1;
        }

        return (int)(mask >> 8);
    }

    private static (byte[] Odd, byte[] Even) SplitLoad16Byte(byte[] region)
    {
        var odd = new byte[region.Length / 2];
        var even = new byte[region.Length / 2];
        for (var i = 0; i < odd.Length; i++)
        {
            odd[i] = region[2 * i];
            even[i] = region[(2 * i) + 1];
        }

        return (odd, even);
    }
}
