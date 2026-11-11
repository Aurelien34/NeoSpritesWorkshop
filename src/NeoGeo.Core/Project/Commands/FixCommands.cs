namespace NeoGeo.Core.Project.Commands;

/// <summary>A cell write of <see cref="SetFixCellsCommand"/>.</summary>
/// <param name="Column">Column (0–39).</param>
/// <param name="Row">Hardware row (0–31).</param>
/// <param name="Value">Raw cell word (<c>palette &lt;&lt; 12 | tile</c>).</param>
public readonly record struct FixCellEdit(int Column, int Row, ushort Value);

/// <summary>
/// Writes cells of the fix layer (one cell, an area, a brush stroke…) with a single notification.
/// Consecutive edits with the same merge key merge (brush stroke): undo restores the cells as they were before the first.
/// </summary>
public sealed class SetFixCellsCommand : DocumentCommand
{
    // Cell index (column + row × 40) → value written / value before. Several edits of one cell: the last one wins.
    private readonly Dictionary<int, ushort> _new = [];
    private readonly Dictionary<int, ushort> _old = [];

    /// <summary>Writes <paramref name="edits"/>.</summary>
    public SetFixCellsCommand(IEnumerable<FixCellEdit> edits)
    {
        ArgumentNullException.ThrowIfNull(edits);
        foreach (var e in edits)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)e.Column, (uint)FixLayer.Columns, nameof(edits));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)e.Row, (uint)FixLayer.Rows, nameof(edits));
            _new[e.Column + (e.Row * FixLayer.Columns)] = e.Value;
        }

        if (_new.Count == 0)
        {
            throw new ArgumentException("Expected at least one cell.", nameof(edits));
        }
    }

    /// <inheritdoc/>
    public override string Description => _new.Count == 1 ? "Edit fix cell" : "Edit fix cells";

    /// <summary>Writes one cell.</summary>
    public static SetFixCellsCommand Cell(int column, int row, ushort value) => new([new FixCellEdit(column, row, value)]);

    /// <summary>Writes a rectangle from <paramref name="values"/> (row by row, <paramref name="width"/> × <paramref name="height"/>).</summary>
    public static SetFixCellsCommand Area(int column, int row, int width, int height, ReadOnlySpan<ushort> values)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (values.Length != width * height)
        {
            throw new ArgumentException($"Expected {width * height} values (got {values.Length}).", nameof(values));
        }

        var edits = new FixCellEdit[values.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                edits[x + (y * width)] = new FixCellEdit(column + x, row + y, values[x + (y * width)]);
            }
        }

        return new SetFixCellsCommand(edits);
    }

    /// <summary>Fills a rectangle with one value.</summary>
    public static SetFixCellsCommand Fill(int column, int row, int width, int height, ushort value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var values = new ushort[width * height];
        Array.Fill(values, value);
        return Area(column, row, width, height, values);
    }

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var cells = project.Fix.Cells.ToArray();
        _old.Clear();
        foreach (var (index, value) in _new)
        {
            _old[index] = cells[index];
            cells[index] = value;
        }

        project.Fix.SetCells(cells);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        var cells = project.Fix.Cells.ToArray();
        foreach (var (index, value) in _old)
        {
            cells[index] = value;
        }

        project.Fix.SetCells(cells);
    }

    /// <inheritdoc/>
    protected override bool MergeCore(DocumentCommand next)
    {
        var edit = (SetFixCellsCommand)next;
        foreach (var (index, value) in edit._new)
        {
            _old.TryAdd(index, edit._old[index]);
            _new[index] = value;
        }

        return true;
    }
}
