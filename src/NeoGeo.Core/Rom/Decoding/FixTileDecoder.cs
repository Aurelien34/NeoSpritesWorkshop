namespace NeoGeo.Core.Rom.Decoding;

/// <summary>
/// Decodes NeoGeo fix layer tiles (S-ROM / SFIX format) into 1 byte per pixel (color index 0-15).
/// Port of MAME 0.276 <c>neosprite_base_device::draw_fixed_layer</c> (src/mame/neogeo/neogeo_spr.cpp).
/// </summary>
/// <remarks>
/// 32 bytes per 8 × 8 tile. Pixel columns are stored in pairs: columns 0-1, 2-3, 4-5, 6-7 at byte offsets
/// 0x10, 0x18, 0x00, 0x08, plus the row number. In each byte the low nibble is the left pixel.
/// </remarks>
internal static class FixTileDecoder
{
    /// <summary>Raw (encoded) size of a tile in bytes.</summary>
    public const int RawTileSize = 32;

    /// <summary>Decoded size of a tile in bytes (8 × 8 pixels, 1 byte per pixel).</summary>
    public const int DecodedTileSize = 64;

    /// <summary>Byte offset of each column pair in a raw tile (MAME <c>pix_offsets</c>).</summary>
    public static ReadOnlySpan<byte> ColumnPairOffsets => [0x10, 0x18, 0x00, 0x08];

    /// <summary>Decodes a 32-byte raw tile into 64 pixel bytes.</summary>
    public static void DecodeTile(ReadOnlySpan<byte> raw, Span<byte> pixels)
    {
        raw = raw[..RawTileSize];
        pixels = pixels[..DecodedTileSize];
        var offsets = ColumnPairOffsets;
        for (var y = 0; y < 8; y++)
        {
            for (var i = 0; i < 4; i++)
            {
                var data = raw[offsets[i] + y];
                pixels[(y << 3) | (i << 1)] = (byte)(data & 0x0F);
                pixels[(y << 3) | (i << 1) | 1] = (byte)(data >> 4);
            }
        }
    }
}
