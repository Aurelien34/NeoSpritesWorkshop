using System.Buffers.Binary;
using System.Numerics;

namespace NeoGeo.Core.Rom.Decoding;

/// <summary>
/// Decodes NeoGeo sprite tiles (C-ROM format) into 1 byte per pixel (color index 0-15).
/// Port of MAME 0.276 <c>neosprite_optimized_device::optimize_helper</c> (src/mame/neogeo/neogeo_spr.cpp).
/// </summary>
/// <remarks>
/// Raw tile layout (MAME region <c>sprites</c>, i.e. C-ROM pairs interleaved as <c>ROM_LOAD16_BYTE</c>,
/// even byte = odd C-ROM c1/c3/..., odd byte = even C-ROM c2/c4/...):
/// 128 bytes per tile; bytes 0x40-0x7F hold the left half (x 0-7), bytes 0x00-0x3F the right half (x 8-15);
/// 4 bytes <c>b0 b1 b2 b3</c> per line (<c>line * 4</c>); pixel x of a half =
/// <c>bit_x(b0) | bit_x(b2) &lt;&lt; 1 | bit_x(b1) &lt;&lt; 2 | bit_x(b3) &lt;&lt; 3</c> (bit 0 = leftmost pixel).
/// In C-ROM terms: planes 0 and 1 come from two consecutive bytes of the odd C-ROM, planes 2 and 3 from the even C-ROM.
/// </remarks>
internal static class SpriteTileDecoder
{
    /// <summary>Raw (encoded) size of a tile in bytes.</summary>
    public const int RawTileSize = 128;

    /// <summary>Decoded size of a tile in bytes (16 × 16 pixels, 1 byte per pixel).</summary>
    public const int DecodedTileSize = 256;

    /// <summary>Tile numbers are 20 bits wide in SCB1: tiles beyond this count can never be displayed.</summary>
    public const int MaxTileCount = 1 << 20;

    /// <summary>Number of tiles decoded per parallel work item (512 KiB of raw data).</summary>
    private const int TilesPerBlock = 4096;

    /// <summary><c>Spread[b]</c> has byte x set to bit x of <c>b</c> (little-endian: byte 0 = leftmost pixel).</summary>
    private static readonly ulong[] Spread = BuildSpreadTable();

    /// <summary>
    /// Tile-level address mask applied by MAME to a tile number, for a raw sprite region of <paramref name="regionLength"/> bytes.
    /// MAME (<c>get_region_mask</c>) masks the decoded byte address with the length rounded up to the next power of two,
    /// times 2, minus 1; at 256 decoded bytes per tile this is <c>nextPow2(length) / 128 - 1</c>.
    /// </summary>
    public static int ComputeAddressMask(long regionLength)
    {
        if (regionLength <= RawTileSize)
        {
            return 0;
        }

        var byteMask = (BitOperations.RoundUpToPowerOf2((ulong)regionLength) * 2) - 1;
        return (int)Math.Min(byteMask >> 8, int.MaxValue);
    }

    /// <summary>Number of tiles stored for a raw region (partial last tile padded with zeros, capped at 2^20).</summary>
    public static int ComputeTileCount(long regionLength) =>
        (int)Math.Min((regionLength + RawTileSize - 1) / RawTileSize, MaxTileCount);

    /// <summary>Decodes a MAME <c>sprites</c> region into <paramref name="destination"/> (<c>tileCount * 256</c> bytes).</summary>
    public static void DecodeRegion(byte[] region, byte[] destination, int tileCount, bool parallel)
    {
        var fullTiles = Math.Min(tileCount, region.Length / RawTileSize);
        ForEachBlock(fullTiles, parallel, (first, end) =>
        {
            for (var t = first; t < end; t++)
            {
                DecodeTile(region.AsSpan(t * RawTileSize, RawTileSize), destination.AsSpan(t * DecodedTileSize, DecodedTileSize));
            }
        });

        if (fullTiles < tileCount)
        {
            // Partial last tile: MAME reads past the end of the region; we pad it with zeros.
            Span<byte> padded = stackalloc byte[RawTileSize];
            padded.Clear();
            region.AsSpan(fullTiles * RawTileSize).CopyTo(padded);
            DecodeTile(padded, destination.AsSpan(fullTiles * DecodedTileSize, DecodedTileSize));
        }
    }

    /// <summary>
    /// Decodes one C-ROM pair (as it would appear interleaved in the MAME region) into <paramref name="destination"/>,
    /// starting at tile <paramref name="firstTile"/>. Both ROMs must have the same length.
    /// At most <paramref name="tileLimit"/> tiles are written.
    /// </summary>
    public static void DecodePair(byte[] odd, byte[] even, byte[] destination, int firstTile, int tileLimit, bool parallel)
    {
        // One tile = 64 bytes of each C-ROM.
        var pairTiles = (int)Math.Min((odd.LongLength + 63) / 64, tileLimit);
        var fullTiles = Math.Min(pairTiles, odd.Length / 64);
        ForEachBlock(fullTiles, parallel, (first, end) =>
        {
            for (var t = first; t < end; t++)
            {
                DecodeTile(odd.AsSpan(t * 64, 64), even.AsSpan(t * 64, 64), destination.AsSpan((firstTile + t) * DecodedTileSize, DecodedTileSize));
            }
        });

        if (fullTiles < pairTiles)
        {
            Span<byte> paddedOdd = stackalloc byte[64];
            Span<byte> paddedEven = stackalloc byte[64];
            paddedOdd.Clear();
            paddedEven.Clear();
            odd.AsSpan(fullTiles * 64).CopyTo(paddedOdd);
            even.AsSpan(fullTiles * 64).CopyTo(paddedEven);
            DecodeTile(paddedOdd, paddedEven, destination.AsSpan((firstTile + fullTiles) * DecodedTileSize, DecodedTileSize));
        }
    }

    /// <summary>Decodes a 128-byte raw tile (MAME region layout) into 256 pixel bytes.</summary>
    public static void DecodeTile(ReadOnlySpan<byte> raw, Span<byte> pixels)
    {
        raw = raw[..RawTileSize];
        pixels = pixels[..DecodedTileSize];
        for (var y = 0; y < 16; y++)
        {
            var left = 0x40 | (y << 2);
            var right = y << 2;
            BinaryPrimitives.WriteUInt64LittleEndian(pixels.Slice(y << 4, 8), Combine(raw[left], raw[left | 1], raw[left | 2], raw[left | 3]));
            BinaryPrimitives.WriteUInt64LittleEndian(pixels.Slice((y << 4) | 8, 8), Combine(raw[right], raw[right | 1], raw[right | 2], raw[right | 3]));
        }
    }

    /// <summary>Decodes a tile from 64 bytes of the odd C-ROM and the 64 matching bytes of the even C-ROM.</summary>
    public static void DecodeTile(ReadOnlySpan<byte> odd, ReadOnlySpan<byte> even, Span<byte> pixels)
    {
        odd = odd[..64];
        even = even[..64];
        pixels = pixels[..DecodedTileSize];
        for (var y = 0; y < 16; y++)
        {
            // Region byte 2k = odd[k], 2k+1 = even[k]: b0 b1 b2 b3 = odd[k] even[k] odd[k+1] even[k+1].
            var left = 0x20 | (y << 1);
            var right = y << 1;
            BinaryPrimitives.WriteUInt64LittleEndian(pixels.Slice(y << 4, 8), Combine(odd[left], even[left], odd[left | 1], even[left | 1]));
            BinaryPrimitives.WriteUInt64LittleEndian(pixels.Slice((y << 4) | 8, 8), Combine(odd[right], even[right], odd[right | 1], even[right | 1]));
        }
    }

    /// <summary>8 pixels from the 4 bytes of a half-tile line (MAME bit order: b0 → bit 0, b2 → bit 1, b1 → bit 2, b3 → bit 3).</summary>
    private static ulong Combine(byte b0, byte b1, byte b2, byte b3) =>
        Spread[b0] | (Spread[b2] << 1) | (Spread[b1] << 2) | (Spread[b3] << 3);

    private static void ForEachBlock(int tileCount, bool parallel, Action<int, int> body)
    {
        var blocks = (tileCount + TilesPerBlock - 1) / TilesPerBlock;
        if (!parallel || blocks < 2)
        {
            body(0, tileCount);
            return;
        }

        Parallel.For(0, blocks, b =>
        {
            var first = b * TilesPerBlock;
            body(first, Math.Min(first + TilesPerBlock, tileCount));
        });
    }

    private static ulong[] BuildSpreadTable()
    {
        var table = new ulong[256];
        for (var b = 0; b < 256; b++)
        {
            ulong v = 0;
            for (var x = 0; x < 8; x++)
            {
                v |= (ulong)((b >> x) & 1) << (x * 8);
            }

            table[b] = v;
        }

        return table;
    }
}
