using NeoGeo.Core.Project;

namespace NeoGeo.Core.Video;

/// <summary>
/// Decoded SCB2, SCB3 and SCB4 words of one sprite. Values are the raw hardware fields:
/// sticky resolution (inheriting Y, size and vertical zoom from the previous sprite) is the renderer's job.
/// </summary>
public readonly record struct SpriteAttributes
{
    /// <summary>Vertical coordinate encoded in SCB3 is <c>496 - Y</c>.</summary>
    public const int YOrigin = 496;

    /// <summary>Creates attributes from decoded values.</summary>
    /// <param name="zoomH">Horizontal zoom, 0-15 (15 = full width).</param>
    /// <param name="zoomV">Vertical zoom, 0-255 (255 = full height).</param>
    /// <param name="y">Decoded Y, <c>496 - field</c>; range -15..496 (taken modulo 512).</param>
    /// <param name="sticky">Sticky chain bit.</param>
    /// <param name="size">Height in tiles, raw 6-bit field (0-63; 33 and more are special cases of the hardware).</param>
    /// <param name="x">X position, 0-511.</param>
    public SpriteAttributes(int zoomH, int zoomV, int y, bool sticky, int size, int x)
    {
        Scb2 = (ushort)(((zoomH & 0x0F) << 8) | (zoomV & 0xFF));
        Scb3 = (ushort)((((YOrigin + 512 - y) & 0x1FF) << 7) | (sticky ? 0x40 : 0) | (size & 0x3F));
        Scb4 = (ushort)((x & 0x1FF) << 7);
    }

    /// <summary>Creates attributes from the raw words.</summary>
    public SpriteAttributes(ushort scb2, ushort scb3, ushort scb4)
    {
        Scb2 = scb2;
        Scb3 = scb3;
        Scb4 = scb4;
    }

    /// <summary>Raw SCB2 word.</summary>
    public ushort Scb2 { get; }

    /// <summary>Raw SCB3 word.</summary>
    public ushort Scb3 { get; }

    /// <summary>Raw SCB4 word.</summary>
    public ushort Scb4 { get; }

    /// <summary>Horizontal zoom, 0-15 (SCB2 bits 11-8).</summary>
    public int ZoomH => (Scb2 >> 8) & 0x0F;

    /// <summary>Vertical zoom, 0-255 (SCB2 bits 7-0).</summary>
    public int ZoomV => Scb2 & 0xFF;

    /// <summary>Decoded Y: <c>496 - (SCB3 &gt;&gt; 7)</c>, range -15..496.</summary>
    public int Y => YOrigin - (Scb3 >> 7);

    /// <summary>Sticky bit (SCB3 bit 6).</summary>
    public bool Sticky => (Scb3 & 0x40) != 0;

    /// <summary>Height in tiles (SCB3 bits 5-0, raw: 0-63).</summary>
    public int Size => Scb3 & 0x3F;

    /// <summary>X position, 0-511 (SCB4 bits 15-7).</summary>
    public int X => Scb4 >> 7;
}

/// <summary>Decoded SCB1 tile entry (two VRAM words).</summary>
public readonly record struct SpriteTileEntry
{
    /// <summary>Creates an entry from decoded values.</summary>
    public SpriteTileEntry(uint tile, int palette, bool flipH = false, bool flipV = false, AutoAnim anim = AutoAnim.None)
    {
        Low = (ushort)(tile & 0xFFFF);
        High = (ushort)(((palette & 0xFF) << 8)
            | ((int)((tile >> 16) & 0x0F) << 4)
            | (anim == AutoAnim.ThreeBit ? 8 : 0)
            | (anim == AutoAnim.TwoBit ? 4 : 0)
            | (flipV ? 2 : 0)
            | (flipH ? 1 : 0));
    }

    private SpriteTileEntry(ushort low, ushort high)
    {
        Low = low;
        High = high;
    }

    /// <summary>Creates an entry from the raw words (even word, odd word).</summary>
    public static SpriteTileEntry FromRaw(ushort low, ushort high) => new(low, high);

    /// <summary>Even word: tile number bits 15-0.</summary>
    public ushort Low { get; }

    /// <summary>Odd word: palette, tile bits 19-16, auto-animation and flip bits.</summary>
    public ushort High { get; }

    /// <summary>20-bit tile number as stored (before auto-animation).</summary>
    public uint Tile => Low | ((uint)((High >> 4) & 0x0F) << 16);

    /// <summary>Palette number, 0-255.</summary>
    public int Palette => High >> 8;

    /// <summary>Horizontal flip.</summary>
    public bool FlipH => (High & 1) != 0;

    /// <summary>Vertical flip.</summary>
    public bool FlipV => (High & 2) != 0;

    /// <summary>Auto-animation mode; the 3-bit flag has priority over the 2-bit flag.</summary>
    public AutoAnim Anim => (High & 8) != 0 ? AutoAnim.ThreeBit : (High & 4) != 0 ? AutoAnim.TwoBit : AutoAnim.None;

    /// <summary>
    /// Tile number after auto-animation: the 3 (or 2) low bits are replaced by the masked <paramref name="animCounter"/>.
    /// </summary>
    public uint GetAnimatedTile(int animCounter) => Anim switch
    {
        AutoAnim.ThreeBit => (Tile & ~7u) | (uint)(animCounter & 7),
        AutoAnim.TwoBit => (Tile & ~3u) | (uint)(animCounter & 3),
        _ => Tile,
    };
}

/// <summary>A fix layer cell: <c>palette &lt;&lt; 12 | tile</c>.</summary>
public readonly record struct FixCell(ushort Raw)
{
    /// <summary>Creates a cell from a tile (12 bits) and a palette (4 bits).</summary>
    public FixCell(int tile, int palette)
        : this((ushort)(((palette & 0xF) << 12) | (tile & 0xFFF)))
    {
    }

    /// <summary>Tile number, 0-4095.</summary>
    public int Tile => Raw & 0xFFF;

    /// <summary>Palette number, 0-15.</summary>
    public int Palette => Raw >> 12;
}
