using NeoGeo.Core.Project.Commands;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>Tools of the fix layer editor.</summary>
public enum FixTool
{
    /// <summary>Paints the tile or pattern with the active palette (one undo step per stroke).</summary>
    Pencil,

    /// <summary>Fills a dragged rectangle with the tile or pattern.</summary>
    Rectangle,

    /// <summary>Flood fill of the area of identical cells (4-connected) with the tile or pattern.</summary>
    Fill,

    /// <summary>Paints the fill tile (palette 0).</summary>
    Eraser,

    /// <summary>Places the text cursor; typed characters are written through the character table.</summary>
    Text,

    /// <summary>Picks the tile and palette of a cell (also Alt + click with any tool).</summary>
    Eyedropper,
}

/// <summary>
/// A rectangular block of tiles (a single tile is 1 × 1), painted with the active palette. A block selected in the
/// tile picker holds consecutive tile numbers per row of the picker.
/// </summary>
public sealed record FixPattern
{
    public FixPattern(int width, int height, int[] tiles)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(tiles);
        if (tiles.Length != width * height)
        {
            throw new ArgumentException($"Expected {width * height} tiles.", nameof(tiles));
        }

        Width = width;
        Height = height;
        Tiles = tiles;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Tile numbers, row by row.</summary>
    public IReadOnlyList<int> Tiles { get; }

    public static FixPattern Single(int tile) => new(1, 1, [tile & 0xFFF]);

    /// <summary>Block of the tile picker: <paramref name="width"/> × <paramref name="height"/> tiles from <paramref name="first"/>, rows <paramref name="pickerColumns"/> apart.</summary>
    public static FixPattern Block(int first, int width, int height, int pickerColumns)
    {
        var tiles = new int[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                tiles[x + (y * width)] = (first + x + (y * pickerColumns)) & 0xFFF;
            }
        }

        return new FixPattern(width, height, tiles);
    }

    /// <summary>Tile at (dx, dy) of the pattern repeated in every direction.</summary>
    public int TileAt(int dx, int dy) => Tiles[Mod(dx, Width) + (Mod(dy, Height) * Width)];

    private static int Mod(int a, int n) => ((a % n) + n) % n;
}

/// <summary>Pure editing operations of the fix layer: they compute the cell edits a tool makes (no side effect).</summary>
public static class FixLayerEditing
{
    public const int Columns = FixLayerModel.Columns;
    public const int Rows = FixLayerModel.Rows;

    /// <summary>Whether (column, row) is a cell of the 40 × 32 layer.</summary>
    public static bool Contains(int column, int row) => (uint)column < Columns && (uint)row < Rows;

    /// <summary>The pattern stamped with its top-left corner at (column, row), clipped to the layer.</summary>
    public static List<FixCellEdit> Stamp(FixPattern pattern, int palette, int column, int row)
    {
        var edits = new List<FixCellEdit>(pattern.Width * pattern.Height);
        for (var y = 0; y < pattern.Height; y++)
        {
            for (var x = 0; x < pattern.Width; x++)
            {
                if (Contains(column + x, row + y))
                {
                    edits.Add(new FixCellEdit(column + x, row + y, FixLayerModel.MakeCell(pattern.TileAt(x, y), palette)));
                }
            }
        }

        return edits;
    }

    /// <summary>
    /// The rectangle between two cells (inclusive, any order), filled with the pattern repeated from its top-left
    /// corner, clipped to the layer.
    /// </summary>
    public static List<FixCellEdit> FillRectangle(FixPattern pattern, int palette, int column0, int row0, int column1, int row1)
    {
        var (left, right) = (Math.Max(0, Math.Min(column0, column1)), Math.Min(Columns - 1, Math.Max(column0, column1)));
        var (top, bottom) = (Math.Max(0, Math.Min(row0, row1)), Math.Min(Rows - 1, Math.Max(row0, row1)));
        var edits = new List<FixCellEdit>();
        for (var r = top; r <= bottom; r++)
        {
            for (var c = left; c <= right; c++)
            {
                edits.Add(new FixCellEdit(c, r, FixLayerModel.MakeCell(pattern.TileAt(c - left, r - top), palette)));
            }
        }

        return edits;
    }

    /// <summary>
    /// Flood fill from (column, row): the 4-connected cells whose word equals the start cell's (tile and palette) get the
    /// pattern, repeated from the start cell.
    /// </summary>
    public static List<FixCellEdit> FloodFill(ReadOnlySpan<ushort> cells, FixPattern pattern, int palette, int column, int row)
    {
        var edits = new List<FixCellEdit>();
        if (!Contains(column, row))
        {
            return edits;
        }

        var target = cells[column + (row * Columns)];
        var seen = new bool[Columns * Rows];
        var stack = new Stack<(int C, int R)>();
        stack.Push((column, row));
        seen[column + (row * Columns)] = true;
        while (stack.Count > 0)
        {
            var (c, r) = stack.Pop();
            edits.Add(new FixCellEdit(c, r, FixLayerModel.MakeCell(pattern.TileAt(c - column, r - row), palette)));
            Visit(cells, c + 1, r);
            Visit(cells, c - 1, r);
            Visit(cells, c, r + 1);
            Visit(cells, c, r - 1);
        }

        return edits;

        void Visit(ReadOnlySpan<ushort> cells, int c, int r)
        {
            if (Contains(c, r) && !seen[c + (r * Columns)] && cells[c + (r * Columns)] == target)
            {
                seen[c + (r * Columns)] = true;
                stack.Push((c, r));
            }
        }
    }

    /// <summary>The whole row filled with one word.</summary>
    public static List<FixCellEdit> FillRow(int row, ushort value)
    {
        var edits = new List<FixCellEdit>(Columns);
        for (var c = 0; c < Columns; c++)
        {
            edits.Add(new FixCellEdit(c, row, value));
        }

        return edits;
    }

    /// <summary>
    /// Writes <paramref name="text"/> from (column, row) through the character table: one cell per character, to the
    /// right; a line feed goes to the start column of the next row; writing stops at the right edge of a row (the rest
    /// of that line is dropped) and at the bottom of the layer. Unmapped characters leave their cell unchanged.
    /// Returns the edits and the cell after the last character.
    /// </summary>
    public static List<FixCellEdit> WriteText(string text, FixTextMapping mapping, int fillTile, int palette, int column, int row, out int endColumn, out int endRow)
    {
        var edits = new List<FixCellEdit>();
        var (c, r) = (column, row);
        var clipped = false;
        foreach (var ch in text.Replace("\r\n", "\n", StringComparison.Ordinal))
        {
            if (ch == '\n')
            {
                (c, r, clipped) = (column, r + 1, false);
                continue;
            }

            if (clipped || r >= Rows)
            {
                continue;
            }

            if (mapping.TryMap(ch, fillTile, out var tile))
            {
                edits.Add(new FixCellEdit(c, r, FixLayerModel.MakeCell(tile, palette)));
            }

            if (c + 1 >= Columns)
            {
                clipped = true;
            }
            else
            {
                c++;
            }
        }

        (endColumn, endRow) = (c, Math.Min(r, Rows - 1));
        return edits;
    }

    /// <summary>Keeps only the edits that change a cell (the last edit of a cell wins).</summary>
    public static List<FixCellEdit> Effective(ReadOnlySpan<ushort> cells, IEnumerable<FixCellEdit> edits)
    {
        var last = new Dictionary<int, FixCellEdit>();
        foreach (var e in edits)
        {
            last[e.Column + (e.Row * Columns)] = e;
        }

        var result = new List<FixCellEdit>(last.Count);
        foreach (var (index, e) in last)
        {
            if (cells[index] != e.Value)
            {
                result.Add(e);
            }
        }

        return result;
    }
}
