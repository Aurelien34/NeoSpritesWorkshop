namespace NeoGeo.Core.Rom;

/// <summary>
/// The L0 vertical zoom ROM (<c>000-lo.lo</c>, MAME region <c>zoomy</c>, 128 KiB, part of the BIOS set <c>neogeo.zip</c>).
/// Immutable; exposes the raw bytes and the lookup used by MAME 0.276 <c>neosprite_base_device::draw_sprites</c>.
/// </summary>
/// <remarks>
/// <para>MAME reads <c>m_region_zoomy[(zoom_y &lt;&lt; 8) | zoom_line]</c>, where <c>zoom_y</c> is the SCB2 vertical zoom (0-255)
/// and <c>zoom_line</c> the line within the first half of the sprite (0-255, already mirrored by the caller for the
/// second half). Only the first 64 KiB of the ROM are therefore used by MAME.</para>
/// <para>Entry byte: bits 7-4 = tile index within the sprite column (0-15), bits 3-0 = row within that tile (0-15).
/// For the second (inverted) half of a sprite MAME then does <c>row ^= 0x0F; tile ^= 0x1F</c>; that logic belongs to the renderer.</para>
/// </remarks>
public sealed class ZoomRom
{
    /// <summary>Size of the real L0 ROM.</summary>
    public const int RomSize = 0x20000;

    /// <summary>Number of bytes actually addressed by MAME (<c>256 zoom values × 256 lines</c>).</summary>
    public const int UsedSize = 0x10000;

    private readonly byte[] _data;

    private ZoomRom(byte[] data) => _data = data;

    /// <summary>Raw ROM content (at least <see cref="UsedSize"/> bytes; 128 KiB for the real ROM).</summary>
    public ReadOnlySpan<byte> Data => _data;

    /// <summary>
    /// Wraps a copy of the raw L0 data. Requires at least <see cref="UsedSize"/> bytes
    /// (a synthetic 64 KiB table is accepted for tests; the real ROM is <see cref="RomSize"/> bytes).
    /// </summary>
    public static ZoomRom FromRom(ReadOnlySpan<byte> rom)
    {
        if (rom.Length < UsedSize)
        {
            throw new ArgumentException($"The L0 zoom ROM needs at least {UsedSize} bytes (got {rom.Length}).", nameof(rom));
        }

        return new ZoomRom(rom.ToArray());
    }

    /// <summary>
    /// The standard L0 table computed by <see cref="Generate"/> (shared, immutable).
    /// Used by every ROM source: the L0 ROM is never read from <c>neogeo.zip</c> nor dumped from MAME.
    /// </summary>
    public static ZoomRom Default { get; } = Generate();

    /// <summary>
    /// Computes the content of the real L0 ROM (<c>000-lo.lo</c>, <see cref="RomSize"/> bytes).
    /// </summary>
    /// <remarks>
    /// For a vertical zoom <c>z</c>, the line <c>L</c> (0-255) of the first half of a sprite is kept when
    /// <c>reverse_bits8(L ^ 0x88) &lt;= z</c>; the kept lines fill the row <c>z</c> of the table in increasing order,
    /// the rest of the row is <c>0xFF</c>. The second 64 KiB are a copy of the first. This rule was found by T06 and is
    /// checked byte for byte against <c>000-lo.lo</c> by the <c>RequiresRoms</c> tests.
    /// </remarks>
    public static ZoomRom Generate()
    {
        var data = new byte[RomSize];
        for (var zoom = 0; zoom < 256; zoom++)
        {
            var row = data.AsSpan(zoom << 8, 256);
            var count = 0;
            for (var line = 0; line < 256; line++)
            {
                if (ReverseBits8(line ^ 0x88) <= zoom)
                {
                    row[count++] = (byte)line;
                }
            }

            row[count..].Fill(0xFF);
        }

        data.AsSpan(0, UsedSize).CopyTo(data.AsSpan(UsedSize));
        return new ZoomRom(data);
    }

    private static int ReverseBits8(int value)
    {
        var result = 0;
        for (var bit = 0; bit < 8; bit++)
        {
            result = (result << 1) | ((value >> bit) & 1);
        }

        return result;
    }

    /// <summary>
    /// Raw entry for a vertical zoom value and a line of the first half of the sprite:
    /// <c>Data[(zoomY &lt;&lt; 8) | zoomLine]</c> (both arguments masked to 8 bits).
    /// </summary>
    public byte GetEntry(int zoomY, int zoomLine) => _data[((zoomY & 0xFF) << 8) | (zoomLine & 0xFF)];

    /// <summary>Tile index within the sprite column (bits 7-4 of an entry).</summary>
    public static int TileOf(byte entry) => entry >> 4;

    /// <summary>Row within the tile (bits 3-0 of an entry).</summary>
    public static int RowOf(byte entry) => entry & 0x0F;
}
