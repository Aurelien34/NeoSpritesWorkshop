using NeoGeo.Core.Rom.Decoding;

namespace NeoGeo.Core.Rom;

/// <summary>
/// Decoded NeoGeo fix layer tiles (8 × 8, color index 0-15 stored as 1 byte per pixel, 64 bytes per tile, row-major).
/// Immutable and thread-safe once built.
/// </summary>
/// <remarks>
/// Source: game S-ROM (<c>*.s1</c>, MAME region <c>fixed</c>) or BIOS SFIX (region <c>fixedbios</c>), usually 128 KiB = 4096 tiles.
/// Tile numbers are masked like MAME (<c>draw_fixed_layer</c>: byte offset <c>&amp; (rom length - 1)</c>), see <see cref="AddressMask"/>.
/// Fix bank switching (Garou, MSlug 3, KOF2000…) is not handled here: the caller adds <c>0x1000 × bank</c> to the tile number.
/// </remarks>
public sealed class FixTileSet
{
    /// <summary>Tile width and height in pixels.</summary>
    public const int TileSize = 8;

    /// <summary>Size of a decoded tile in bytes.</summary>
    public const int TileBytes = FixTileDecoder.DecodedTileSize;

    /// <summary>Size of an encoded (S-ROM) tile in bytes.</summary>
    public const int RawTileBytes = FixTileDecoder.RawTileSize;

    private static readonly byte[] TransparentTile = new byte[TileBytes];

    private readonly byte[] _pixels;

    private FixTileSet(byte[] pixels, int tileCount, int addressMask)
    {
        _pixels = pixels;
        TileCount = tileCount;
        AddressMask = addressMask;
    }

    /// <summary>An empty tile set (game without S-ROM): every tile is transparent.</summary>
    public static FixTileSet Empty { get; } = new([], 0, 0);

    /// <summary>Number of decoded tiles (raw length / 32, rounded up).</summary>
    public int TileCount { get; }

    /// <summary>
    /// Mask applied to a tile number before lookup: <c>(rom length - 1) / 32</c>, which is exactly how MAME's byte mask
    /// <c>rom length - 1</c> acts on the tile part of the address. Equals <c>TileCount - 1</c> for a power-of-two ROM.
    /// </summary>
    public int AddressMask { get; }

    /// <summary>All decoded pixels (<c>TileCount * 64</c> bytes).</summary>
    public ReadOnlySpan<byte> Pixels => _pixels;

    /// <summary>
    /// Decodes a raw S-ROM / SFIX image. A partial last tile is padded with zeros.
    /// For a length that is not a multiple of 32 the in-tile masking of MAME is not reproduced (no such ROM is known).
    /// </summary>
    public static FixTileSet FromRom(ReadOnlySpan<byte> rom)
    {
        if (rom.IsEmpty)
        {
            return Empty;
        }

        var tileCount = (rom.Length + RawTileBytes - 1) / RawTileBytes;
        var pixels = GC.AllocateUninitializedArray<byte>(tileCount * TileBytes);
        var fullTiles = rom.Length / RawTileBytes;
        for (var t = 0; t < fullTiles; t++)
        {
            FixTileDecoder.DecodeTile(rom.Slice(t * RawTileBytes, RawTileBytes), pixels.AsSpan(t * TileBytes, TileBytes));
        }

        if (fullTiles < tileCount)
        {
            Span<byte> padded = stackalloc byte[RawTileBytes];
            padded.Clear();
            rom[(fullTiles * RawTileBytes)..].CopyTo(padded);
            FixTileDecoder.DecodeTile(padded, pixels.AsSpan(fullTiles * TileBytes, TileBytes));
        }

        return new FixTileSet(pixels, tileCount, (rom.Length - 1) / RawTileBytes);
    }

    /// <summary>
    /// Returns the 64 pixels (8 rows of 8 bytes) of a tile, after applying <see cref="AddressMask"/>.
    /// </summary>
    public ReadOnlySpan<byte> GetTilePixels(int tile)
    {
        var t = tile & AddressMask;
        return t < TileCount ? new ReadOnlySpan<byte>(_pixels, t * TileBytes, TileBytes) : TransparentTile;
    }

    /// <summary>Returns the 8 pixels of row <paramref name="row"/> (0-7, masked) of a tile, after applying <see cref="AddressMask"/>.</summary>
    public ReadOnlySpan<byte> GetTileRow(int tile, int row)
    {
        var t = tile & AddressMask;
        return t < TileCount
            ? new ReadOnlySpan<byte>(_pixels, (t * TileBytes) | ((row & 0x07) << 3), TileSize)
            : new ReadOnlySpan<byte>(TransparentTile, 0, TileSize);
    }
}
