using NeoGeo.Core.Rom.Decoding;

namespace NeoGeo.Core.Rom;

/// <summary>
/// Decoded NeoGeo sprite tiles (16 × 16, color index 0-15 stored as 1 byte per pixel, 256 bytes per tile, row-major).
/// Immutable and thread-safe once built.
/// </summary>
/// <remarks>
/// <para>Decoding follows MAME 0.276 <c>neosprite_optimized_device</c>: the whole ROM is decoded once at load time
/// (MAME does the same), which doubles the size of the C-ROM data (32 MiB of C-ROM → 64 MiB decoded,
/// 48 MiB → 96 MiB) but keeps the line renderer trivial.</para>
/// <para>Tile numbers are masked like MAME (<see cref="AddressMask"/>); a masked tile beyond the end of the ROM is transparent.</para>
/// </remarks>
public sealed class SpriteTileSet
{
    /// <summary>Tile width and height in pixels.</summary>
    public const int TileSize = 16;

    /// <summary>Size of a decoded tile in bytes.</summary>
    public const int TileBytes = SpriteTileDecoder.DecodedTileSize;

    /// <summary>Size of an encoded (C-ROM) tile in bytes.</summary>
    public const int RawTileBytes = SpriteTileDecoder.RawTileSize;

    private static readonly byte[] TransparentTile = new byte[TileBytes];

    private readonly byte[] _pixels;

    private SpriteTileSet(byte[] pixels, int tileCount, int addressMask)
    {
        _pixels = pixels;
        TileCount = tileCount;
        AddressMask = addressMask;
    }

    /// <summary>An empty tile set: every tile is transparent.</summary>
    public static SpriteTileSet Empty { get; } = new([], 0, 0);

    /// <summary>Number of decoded tiles (raw length / 128, rounded up; at most 2^20).</summary>
    public int TileCount { get; }

    /// <summary>
    /// Mask applied to a tile number before lookup, as MAME does (<c>m_sprite_gfx_address_mask</c>):
    /// raw ROM length rounded up to the next power of two, divided by 128, minus 1.
    /// It can be larger than <c>TileCount - 1</c> when the ROM size is not a power of two.
    /// </summary>
    public int AddressMask { get; }

    /// <summary>All decoded pixels (<c>TileCount * 256</c> bytes).</summary>
    public ReadOnlySpan<byte> Pixels => _pixels;

    /// <summary>
    /// Decodes a MAME <c>sprites</c> region (C-ROM pairs interleaved as <c>ROM_LOAD16_BYTE</c>, cf. capture-format.md §4).
    /// This overload copies the data first to decode it in parallel; prefer the <c>byte[]</c> overload.
    /// </summary>
    public static SpriteTileSet FromMameRegion(ReadOnlySpan<byte> spritesRegion) =>
        FromMameRegion(spritesRegion.ToArray());

    /// <summary>Decodes a MAME <c>sprites</c> region (no copy of the input; decoded in parallel).</summary>
    public static SpriteTileSet FromMameRegion(byte[] spritesRegion)
    {
        ArgumentNullException.ThrowIfNull(spritesRegion);
        var tileCount = SpriteTileDecoder.ComputeTileCount(spritesRegion.LongLength);
        var pixels = AllocatePixels(tileCount);
        SpriteTileDecoder.DecodeRegion(spritesRegion, pixels, tileCount, parallel: true);
        return new SpriteTileSet(pixels, tileCount, SpriteTileDecoder.ComputeAddressMask(spritesRegion.LongLength));
    }

    /// <summary>
    /// Decodes a single C-ROM pair given as separate files: <paramref name="cOdd"/> = c1 (or c3, c5…), <paramref name="cEven"/> = c2 (c4, c6…).
    /// Both files must have the same length. Equivalent to <see cref="FromMameRegion(byte[])"/> on the interleaved region.
    /// </summary>
    public static SpriteTileSet FromCRomPair(ReadOnlySpan<byte> cOdd, ReadOnlySpan<byte> cEven) =>
        FromCRomPairs([(cOdd.ToArray(), cEven.ToArray())]);

    /// <summary>
    /// Decodes C-ROM pairs loaded one after the other, as MAME does for a standard cartridge
    /// (pair n at region offset <c>sum of the previous pair sizes × 2</c>).
    /// The two files of a pair must have the same length; every pair but the last must be a multiple of 64 bytes.
    /// </summary>
    public static SpriteTileSet FromCRomPairs(IEnumerable<(byte[] odd, byte[] even)> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var list = new List<(byte[] Odd, byte[] Even)>(pairs);
        long regionLength = 0;
        for (var i = 0; i < list.Count; i++)
        {
            var (odd, even) = list[i];
            if (odd is null || even is null)
            {
                throw new ArgumentException($"C-ROM pair {i} has a null file.", nameof(pairs));
            }

            if (odd.Length != even.Length)
            {
                throw new ArgumentException($"C-ROM pair {i}: odd and even files differ in length ({odd.Length} vs {even.Length}).", nameof(pairs));
            }

            if (i < list.Count - 1 && odd.Length % 64 != 0)
            {
                throw new ArgumentException($"C-ROM pair {i}: length {odd.Length} is not a multiple of 64 bytes.", nameof(pairs));
            }

            regionLength += 2L * odd.Length;
        }

        var tileCount = SpriteTileDecoder.ComputeTileCount(regionLength);
        var pixels = AllocatePixels(tileCount);
        var firstTile = 0;
        foreach (var (odd, even) in list)
        {
            if (firstTile >= tileCount)
            {
                break;
            }

            SpriteTileDecoder.DecodePair(odd, even, pixels, firstTile, tileCount - firstTile, parallel: true);
            firstTile += odd.Length / 64;
        }

        return new SpriteTileSet(pixels, tileCount, SpriteTileDecoder.ComputeAddressMask(regionLength));
    }

    /// <summary>
    /// Returns the 256 pixels (16 rows of 16 bytes) of a tile, after applying <see cref="AddressMask"/>.
    /// A tile beyond the end of the ROM returns a transparent tile.
    /// </summary>
    public ReadOnlySpan<byte> GetTilePixels(int tile)
    {
        var t = tile & AddressMask;
        return t < TileCount ? new ReadOnlySpan<byte>(_pixels, t * TileBytes, TileBytes) : TransparentTile;
    }

    /// <summary>Returns the 16 pixels of row <paramref name="row"/> (0-15, masked) of a tile, after applying <see cref="AddressMask"/>.</summary>
    public ReadOnlySpan<byte> GetTileRow(int tile, int row)
    {
        var t = tile & AddressMask;
        return t < TileCount
            ? new ReadOnlySpan<byte>(_pixels, (t * TileBytes) | ((row & 0x0F) << 4), TileSize)
            : new ReadOnlySpan<byte>(TransparentTile, 0, TileSize);
    }

    private static byte[] AllocatePixels(int tileCount) =>
        tileCount == 0 ? [] : GC.AllocateUninitializedArray<byte>(tileCount * TileBytes);
}
