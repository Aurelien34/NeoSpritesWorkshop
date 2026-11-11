using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Tests.Rom.Decoding;

public class FixTileSetTests
{
    [Fact]
    public void HandBuiltTiles_RoundTrip()
    {
        var tiles = new byte[2 * 64];
        for (var i = 0; i < tiles.Length; i++)
        {
            tiles[i] = (byte)((i * 5 + (i >> 6)) & 0x0F);
        }

        var set = FixTileSet.FromRom(TileEncoders.EncodeFix(tiles));

        Assert.Equal(2, set.TileCount);
        Assert.Equal(1, set.AddressMask);
        Assert.Equal(tiles.AsSpan(0, 64), set.GetTilePixels(0));
        Assert.Equal(tiles.AsSpan(64, 64), set.GetTilePixels(1));
        Assert.Equal(tiles, set.Pixels);
    }

    [Fact]
    public void RandomTiles_RoundTrip()
    {
        var tiles = TileEncoders.RandomIndices(4096 * 64, seed: 11);

        var set = FixTileSet.FromRom(TileEncoders.EncodeFix(tiles));

        Assert.Equal(4096, set.TileCount);
        Assert.Equal(0xFFF, set.AddressMask);
        Assert.Equal(tiles, set.Pixels);
    }

    [Fact]
    public void Bytes_FollowMameColumnPairOffsets()
    {
        // MAME draw_fixed_layer: column pairs 0-1, 2-3, 4-5, 6-7 at 0x10, 0x18, 0x00, 0x08 (+ row); low nibble = left pixel.
        var rom = new byte[32];
        rom[0x10] = 0x21; // row 0, x0 = 1, x1 = 2
        rom[0x18 + 3] = 0x43; // row 3, x2 = 3, x3 = 4
        rom[0x00 + 7] = 0xF0; // row 7, x4 = 0, x5 = 15
        rom[0x08 + 1] = 0x0E; // row 1, x6 = 14, x7 = 0

        var pixels = FixTileSet.FromRom(rom).GetTilePixels(0);

        Assert.Equal(1, pixels[0]);
        Assert.Equal(2, pixels[1]);
        Assert.Equal(3, pixels[(3 * 8) + 2]);
        Assert.Equal(4, pixels[(3 * 8) + 3]);
        Assert.Equal(0, pixels[(7 * 8) + 4]);
        Assert.Equal(15, pixels[(7 * 8) + 5]);
        Assert.Equal(14, pixels[(1 * 8) + 6]);
        Assert.Equal(0, pixels[(1 * 8) + 7]);
        Assert.Equal(6, pixels.ToArray().Count(p => p != 0));
    }

    [Fact]
    public void TileNumbers_AreMaskedLikeMame()
    {
        var tiles = TileEncoders.RandomIndices(4 * 64, seed: 12);
        var set = FixTileSet.FromRom(TileEncoders.EncodeFix(tiles));

        Assert.Equal(3, set.AddressMask);
        Assert.Equal(set.GetTilePixels(1), set.GetTilePixels(5));
        Assert.Equal(set.GetTilePixels(3), set.GetTilePixels(0x1FFF)); // banked tile numbers above 0xFFF wrap too
        Assert.Equal(set.GetTileRow(2, 3), set.GetTilePixels(2).Slice(24, 8));
        Assert.Equal(set.GetTileRow(2, 3), set.GetTileRow(6, 11));
    }

    [Fact]
    public void NonPowerOfTwoRom_MasksWithLengthMinusOne()
    {
        // 6 tiles (192 bytes): MAME masks the byte offset with 191, i.e. tile & 5.
        var tiles = TileEncoders.RandomIndices(6 * 64, seed: 13);
        var set = FixTileSet.FromRom(TileEncoders.EncodeFix(tiles));

        Assert.Equal(6, set.TileCount);
        Assert.Equal(5, set.AddressMask);
        Assert.Equal(set.GetTilePixels(4), set.GetTilePixels(6)); // 6 & 5 = 4
        Assert.Equal(set.GetTilePixels(1), set.GetTilePixels(3)); // 3 & 5 = 1
    }

    [Fact]
    public void PartialLastTile_IsPaddedAndEmptyRomIsTransparent()
    {
        var rom = new byte[48];
        rom[32 + 0x00] = 0x05; // tile 1, row 0, x4 (columns 0-3 of tile 1 are missing)

        var set = FixTileSet.FromRom(rom);

        Assert.Equal(2, set.TileCount);
        Assert.Equal(5, set.GetTilePixels(1)[4]);
        Assert.Equal(1, set.GetTilePixels(1).ToArray().Count(p => p != 0));

        Assert.Same(FixTileSet.Empty, FixTileSet.FromRom([]));
        Assert.Equal(0, FixTileSet.Empty.TileCount);
        Assert.Equal(64, FixTileSet.Empty.GetTilePixels(42).Length);
        Assert.Equal(8, FixTileSet.Empty.GetTileRow(42, 1).Length);
    }
}
