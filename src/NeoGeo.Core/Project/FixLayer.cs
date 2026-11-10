namespace NeoGeo.Core.Project;

/// <summary>Tile source of the fix layer.</summary>
public enum FixSource
{
    /// <summary>Game S-ROM.</summary>
    Game,

    /// <summary>BIOS SFIX.</summary>
    Bios,
}

/// <summary>
/// The fix layer: 40 × 32 hardware cells (rows 0–31), each a raw word <c>palette &lt;&lt; 12 | tile</c>,
/// plus the palette id used by each of the 16 hardware fix palettes.
/// </summary>
public sealed class FixLayer
{
    /// <summary>Number of columns.</summary>
    public const int Columns = 40;

    /// <summary>Number of hardware rows.</summary>
    public const int Rows = 32;

    /// <summary>Number of hardware fix palettes.</summary>
    public const int PaletteCount = 16;

    /// <summary>Cell of a new layer: tile <c>$0FF</c>, palette 0.</summary>
    public const ushort DefaultCell = 0x00FF;

    private readonly NeoProject? _owner;
    private readonly ushort[] _cells = new ushort[Columns * Rows];
    private readonly int[] _paletteIds = new int[PaletteCount];
    private FixSource _source;

    /// <summary>Creates a detached layer filled with <see cref="DefaultCell"/>, all slots on palette id 0.</summary>
    public FixLayer()
    {
        Array.Fill(_cells, DefaultCell);
    }

    internal FixLayer(NeoProject owner)
        : this() => _owner = owner;

    /// <summary>Tile source.</summary>
    public FixSource Source
    {
        get => _source;
        set
        {
            if (_source != value)
            {
                _source = value;
                Notify();
            }
        }
    }

    /// <summary>All cells, row by row (index = column + row × 40).</summary>
    public ReadOnlySpan<ushort> Cells => _cells;

    /// <summary>Palette ids of the 16 hardware palettes.</summary>
    public ReadOnlySpan<int> PaletteIds => _paletteIds;

    /// <summary>Raw cell word.</summary>
    public ushort this[int column, int row]
    {
        get => _cells[Index(column, row)];
        set
        {
            var i = Index(column, row);
            if (_cells[i] != value)
            {
                _cells[i] = value;
                Notify();
            }
        }
    }

    /// <summary>Builds a cell word.</summary>
    public static ushort MakeCell(int tile, int palette)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)tile, 0xFFFu, nameof(tile));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)palette, 0xFu, nameof(palette));
        return (ushort)((palette << 12) | tile);
    }

    /// <summary>Tile number (12 bits) of a cell word.</summary>
    public static int TileOf(ushort cell) => cell & 0xFFF;

    /// <summary>Hardware palette (0–15) of a cell word.</summary>
    public static int PaletteOf(ushort cell) => cell >> 12;

    /// <summary>Palette id of a hardware palette slot (0–15).</summary>
    public int GetPaletteId(int slot) => _paletteIds[slot];

    /// <summary>Sets the palette id of a hardware palette slot (0–15).</summary>
    public void SetPaletteId(int slot, int paletteId)
    {
        if (_paletteIds[slot] != paletteId)
        {
            _paletteIds[slot] = paletteId;
            Notify();
        }
    }

    /// <summary>Replaces all cells (40 × 32 words, row by row), with a single notification.</summary>
    public void SetCells(ReadOnlySpan<ushort> cells)
    {
        if (cells.Length != _cells.Length)
        {
            throw new ArgumentException($"Expected {_cells.Length} cells (got {cells.Length}).", nameof(cells));
        }

        cells.CopyTo(_cells);
        Notify();
    }

    /// <summary>Fills every cell with one word.</summary>
    public void Fill(ushort cell)
    {
        Array.Fill(_cells, cell);
        Notify();
    }

    private static int Index(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)column, (uint)Columns, nameof(column));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)Rows, nameof(row));
        return column + (row * Columns);
    }

    private void Notify() => _owner?.NotifyChanged(DocumentChangeScope.FixLayer, this);
}
