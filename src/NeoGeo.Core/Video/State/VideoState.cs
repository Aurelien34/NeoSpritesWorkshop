using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Video;

/// <summary>
/// Complete video state of one NeoGeo frame: VRAM, palette RAM (both banks) and LSPC registers.
/// Decoded accessors are allocation-free value types computed on demand.
/// </summary>
public sealed class VideoState
{
    /// <summary>VRAM size in words (MAME <c>m_videoram</c>).</summary>
    public const int VramWords = 0x8800;

    /// <summary>Palette RAM size in words (2 banks of 4096).</summary>
    public const int PaletteRamWords = 0x2000;

    /// <summary>Words per palette bank.</summary>
    public const int PaletteBankWords = 0x1000;

    /// <summary>Palettes per bank.</summary>
    public const int PalettesPerBank = 256;

    /// <summary>Number of sprites that have an SCB1 tilemap.</summary>
    public const int Scb1SpriteCount = 448;

    /// <summary>Number of SCB2, SCB3 and SCB4 entries.</summary>
    public const int AttributeSpriteCount = 512;

    /// <summary>Tiles per sprite tilemap.</summary>
    public const int TilesPerSprite = 32;

    /// <summary>Fix layer columns.</summary>
    public const int FixColumns = 40;

    /// <summary>Fix layer rows.</summary>
    public const int FixRows = 32;

    /// <summary>VRAM word address of the fix map.</summary>
    public const int FixMapBase = 0x7000;

    /// <summary>VRAM word address of SCB2.</summary>
    public const int Scb2Base = 0x8000;

    /// <summary>VRAM word address of SCB3.</summary>
    public const int Scb3Base = 0x8200;

    /// <summary>VRAM word address of SCB4.</summary>
    public const int Scb4Base = 0x8400;

    private int _paletteBank;

    /// <summary>Creates an empty state: zeroed VRAM and palette RAM, bank 0, default registers.</summary>
    public VideoState()
    {
        Vram = new ushort[VramWords];
        PaletteRam = new ushort[PaletteRamWords];
        Registers = new LspcRegisters();
    }

    /// <summary>The VRAM, <see cref="VramWords"/> words (live array, not a copy).</summary>
    public ushort[] Vram { get; }

    /// <summary>The palette RAM, bank 0 then bank 1 (live array, not a copy).</summary>
    public ushort[] PaletteRam { get; }

    /// <summary>Active palette bank, 0 or 1.</summary>
    public int PaletteBank
    {
        get => _paletteBank;
        set
        {
            if (value is not (0 or 1))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The palette bank is 0 or 1.");
            }

            _paletteBank = value;
        }
    }

    /// <summary>LSPC registers (live object).</summary>
    public LspcRegisters Registers { get; }

    /// <summary>Decodes SCB2-4 of a sprite (0-511).</summary>
    public SpriteAttributes GetAttributes(int sprite)
    {
        CheckAttributeSprite(sprite);
        return new SpriteAttributes(Vram[Scb2Base + sprite], Vram[Scb3Base + sprite], Vram[Scb4Base + sprite]);
    }

    /// <summary>Writes SCB2-4 of a sprite (0-511).</summary>
    public void SetAttributes(int sprite, SpriteAttributes attributes)
    {
        CheckAttributeSprite(sprite);
        Vram[Scb2Base + sprite] = attributes.Scb2;
        Vram[Scb3Base + sprite] = attributes.Scb3;
        Vram[Scb4Base + sprite] = attributes.Scb4;
    }

    /// <summary>Decodes SCB1 tile <paramref name="tileIndex"/> (0-31) of a sprite (0-447).</summary>
    public SpriteTileEntry GetTile(int sprite, int tileIndex)
    {
        int address = TileAddress(sprite, tileIndex);
        return SpriteTileEntry.FromRaw(Vram[address], Vram[address + 1]);
    }

    /// <summary>Writes SCB1 tile <paramref name="tileIndex"/> (0-31) of a sprite (0-447).</summary>
    public void SetTile(int sprite, int tileIndex, SpriteTileEntry tile)
    {
        int address = TileAddress(sprite, tileIndex);
        Vram[address] = tile.Low;
        Vram[address + 1] = tile.High;
    }

    /// <summary>Decodes the fix cell at (<paramref name="col"/> 0-39, <paramref name="row"/> 0-31).</summary>
    public FixCell GetFixCell(int col, int row) => new(Vram[FixAddress(col, row)]);

    /// <summary>Writes the fix cell at (<paramref name="col"/> 0-39, <paramref name="row"/> 0-31).</summary>
    public void SetFixCell(int col, int row, FixCell cell) => Vram[FixAddress(col, row)] = cell.Raw;

    /// <summary>The 16 raw words of a palette (0-255) of the active bank.</summary>
    public ReadOnlySpan<ushort> GetPaletteWords(int index) => GetPaletteWords(_paletteBank, index);

    /// <summary>The 16 raw words of a palette (0-255) of the given bank (0-1).</summary>
    public ReadOnlySpan<ushort> GetPaletteWords(int bank, int index) =>
        PaletteRam.AsSpan(PaletteOffset(bank, index), Palette.Size);

    /// <summary>Writes the 16 raw words of a palette (0-255) of the given bank (0-1).</summary>
    public void SetPaletteWords(int bank, int index, ReadOnlySpan<ushort> colors)
    {
        if (colors.Length != Palette.Size)
        {
            throw new ArgumentException($"A palette has exactly {Palette.Size} colors.", nameof(colors));
        }

        colors.CopyTo(PaletteRam.AsSpan(PaletteOffset(bank, index), Palette.Size));
    }

    /// <summary>
    /// Builds an immutable <see cref="Palette"/> from a palette (0-255) of the active bank.
    /// Allocates: use <see cref="GetPaletteWords(int)"/> in hot paths.
    /// </summary>
    public Palette GetPalette(int index) => new(GetPaletteWords(index));

    /// <summary>Backdrop color: the last color of palette 255 of the active bank.</summary>
    public NeoColor Backdrop => new(PaletteRam[PaletteOffset(_paletteBank, PalettesPerBank - 1) + Palette.Size - 1]);

    /// <summary>Deep copy.</summary>
    public VideoState Clone()
    {
        var copy = new VideoState { _paletteBank = _paletteBank };
        Vram.CopyTo(copy.Vram, 0);
        PaletteRam.CopyTo(copy.PaletteRam, 0);
        copy.Registers.CopyFrom(Registers);
        return copy;
    }

    private static void CheckAttributeSprite(int sprite)
    {
        if ((uint)sprite >= AttributeSpriteCount)
        {
            throw new ArgumentOutOfRangeException(nameof(sprite), sprite, "A sprite index is 0-511.");
        }
    }

    private static int TileAddress(int sprite, int tileIndex)
    {
        if ((uint)sprite >= Scb1SpriteCount)
        {
            throw new ArgumentOutOfRangeException(nameof(sprite), sprite, "SCB1 exists for sprites 0-447.");
        }

        if ((uint)tileIndex >= TilesPerSprite)
        {
            throw new ArgumentOutOfRangeException(nameof(tileIndex), tileIndex, "A sprite has tiles 0-31.");
        }

        return sprite * 64 + tileIndex * 2;
    }

    private static int FixAddress(int col, int row)
    {
        if ((uint)col >= FixColumns)
        {
            throw new ArgumentOutOfRangeException(nameof(col), col, "A fix column is 0-39.");
        }

        if ((uint)row >= FixRows)
        {
            throw new ArgumentOutOfRangeException(nameof(row), row, "A fix row is 0-31.");
        }

        return FixMapBase + col * FixRows + row;
    }

    private static int PaletteOffset(int bank, int index)
    {
        if ((uint)bank > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(bank), bank, "The palette bank is 0 or 1.");
        }

        if ((uint)index >= PalettesPerBank)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "A palette index is 0-255.");
        }

        return bank * PaletteBankWords + index * Palette.Size;
    }
}
