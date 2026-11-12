using System.Globalization;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Export;

/// <summary>Error that makes an export impossible (unknown scene, reference to a missing palette…).</summary>
public sealed class ExportException : Exception
{
    /// <summary>Creates the exception.</summary>
    public ExportException(string message, string? location = null)
        : base(location is null ? message : $"{location}: {message}") => Location = location;

    /// <summary>Creates the exception.</summary>
    public ExportException()
    {
    }

    /// <summary>Creates the exception.</summary>
    public ExportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Where in the project the problem is (same convention as <see cref="ProjectDiagnostic.Location"/>).</summary>
    public string? Location { get; }
}

/// <summary>Hardware data of one column (hardware sprite) of an object.</summary>
/// <param name="Sticky">True for columns 1+ (SCB3 sticky bit).</param>
/// <param name="TileCount">Number of tiles of the column (all written to SCB1; may exceed <see cref="Size"/>).</param>
/// <param name="Scb1">SCB1 word pairs (2 × <paramref name="TileCount"/> words).</param>
/// <param name="Scb2">SCB2 word (shrink).</param>
/// <param name="Scb3">SCB3 word (Y, sticky, size).</param>
/// <param name="Scb4">SCB4 word (X).</param>
public sealed record CompiledColumn(bool Sticky, int TileCount, ushort[] Scb1, ushort Scb2, ushort Scb3, ushort Scb4)
{
    /// <summary>
    /// Size written in SCB3 (in tiles): <see cref="SpriteObject.Size"/>, or the column's own tile count when the
    /// object has no size (decision D11). Defaults to <see cref="TileCount"/> when not set.
    /// </summary>
    public int Size { get; init; } = TileCount;
}

/// <summary>Hardware data of one object (a sticky chain).</summary>
/// <param name="Source">The project object.</param>
/// <param name="Index">Index of the object in the scene.</param>
/// <param name="Name">Name used in labels: <see cref="SpriteObject.Name"/>, or the index when the name is null or empty (old tool).</param>
/// <param name="Columns">Columns, main sprite first.</param>
public sealed record CompiledObject(SpriteObject Source, int Index, string Name, IReadOnlyList<CompiledColumn> Columns);

/// <summary>
/// Hardware data of a scene, produced by <see cref="SceneCompiler"/> and consumed by <see cref="AsmExporter"/> and
/// <see cref="VramBuilder"/>.
/// </summary>
public sealed class CompiledScene
{
    internal CompiledScene(
        Scene scene,
        int spritePaletteBase,
        Palette[] fixPalettes,
        FixSource fixSource,
        ushort[] fixCells,
        ushort[] fixMap,
        int fixMapRowCount,
        Palette[] spritePalettes,
        CompiledObject[] objects,
        int columnCount)
    {
        Scene = scene;
        SpritePaletteBase = spritePaletteBase;
        FixPalettes = fixPalettes;
        FixSource = fixSource;
        FixCellsArray = fixCells;
        FixMapArray = fixMap;
        FixMapRowCount = fixMapRowCount;
        SpritePalettes = spritePalettes;
        Objects = objects;
        ColumnCount = columnCount;
    }

    /// <summary>The compiled scene.</summary>
    public Scene Scene { get; }

    /// <summary>First hardware palette of the sprite palettes.</summary>
    public int SpritePaletteBase { get; }

    /// <summary>The 16 hardware fix palettes (slot order).</summary>
    public IReadOnlyList<Palette> FixPalettes { get; }

    /// <summary>Tile source of the fix layer.</summary>
    public FixSource FixSource { get; }

    /// <summary>All fix cells, 40 × 32 words row by row (index = column + row × 40), hardware rows 0–31.</summary>
    public ReadOnlySpan<ushort> FixCells => FixCellsArray;

    /// <summary>Compacted fix map (<c>asm-output.md</c> §3): for each non-empty row 2–31, the row number then 40 cells.</summary>
    public ReadOnlySpan<ushort> FixMap => FixMapArray;

    /// <summary>Number of rows in <see cref="FixMap"/>.</summary>
    public int FixMapRowCount { get; }

    /// <summary>Distinct sprite palettes (by value) used by the scene, in palette-table order (emission order).</summary>
    public IReadOnlyList<Palette> SpritePalettes { get; }

    /// <summary>Compiled objects, in scene order.</summary>
    public IReadOnlyList<CompiledObject> Objects { get; }

    /// <summary>Total number of columns (hardware sprites).</summary>
    public int ColumnCount { get; }

    internal ushort[] FixCellsArray { get; }

    internal ushort[] FixMapArray { get; }
}

/// <summary>
/// Turns a scene of a project into hardware data (palettes, SCB1–4 per object and column, fix map).
/// This is the only implementation of the hardware encoding: the ASM export and the VRAM image both use it.
/// See <c>asm-output.md</c> §3.
/// </summary>
public static class SceneCompiler
{
    /// <summary>First stored row of the fix map (the old tool drops hardware rows 0 and 1).</summary>
    public const int FixMapFirstRow = 2;

    /// <summary>Y origin of the SCB3 encoding (<c>496 − Y</c>).</summary>
    public const int YOrigin = 496;

    /// <summary>Compiles a scene with the project's export settings.</summary>
    public static CompiledScene Compile(NeoProject project, Guid sceneId, ExportSettings? settings = null) =>
        Compile(project, FindScene(project, sceneId), settings);

    /// <summary>Compiles a scene (which should belong to <paramref name="project"/>).</summary>
    public static CompiledScene Compile(NeoProject project, Scene scene, ExportSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scene);
        settings ??= project.Export;
        int paletteBase = settings.SpritePaletteBase;

        var fixPalettes = new Palette[FixLayer.PaletteCount];
        for (int slot = 0; slot < fixPalettes.Length; slot++)
        {
            int id = project.Fix.GetPaletteId(slot);
            fixPalettes[slot] = project.Palettes.TryGetById(id, out var entry)
                ? entry.Palette
                : throw new ExportException($"fix palette slot {slot} references the missing palette id {id}.", $"fixLayer.palettes[{slot}]");
        }

        var fixCells = project.Fix.Cells.ToArray();
        var fixMap = CompactFixMap(fixCells, out int fixRows);

        var spritePalettes = CollectSpritePalettes(project, scene, out var paletteIndexById);

        var objects = new CompiledObject[scene.Objects.Count];
        int columnCount = 0;
        for (int o = 0; o < objects.Length; o++)
        {
            var obj = scene.Objects[o];
            var columns = new CompiledColumn[obj.Columns.Count];
            for (int c = 0; c < columns.Length; c++)
            {
                var column = obj.Columns[c];
                var tiles = column.Tiles;
                var scb1 = new ushort[tiles.Count * 2];
                for (int t = 0; t < tiles.Count; t++)
                {
                    var tile = tiles[t];
                    int palette = paletteBase + paletteIndexById[tile.PaletteId];
                    scb1[t * 2] = Scb1Low(tile);
                    scb1[(t * 2) + 1] = Scb1High(tile, palette);
                }

                bool sticky = c > 0;

                // D11: the SCB3 size is the object's hardware height when set; otherwise each column writes its own
                // tile count (old tool, unchanged output for projects without size).
                int size = obj.Size ?? tiles.Count;
                columns[c] = new CompiledColumn(
                    sticky,
                    tiles.Count,
                    scb1,
                    Scb2(obj.ShrinkV, column.ShrinkH),
                    sticky ? Scb3Sticky(size) : Scb3Main(obj.Y, size),
                    sticky ? (ushort)0 : Scb4(obj.X))
                {
                    Size = size,
                };
            }

            columnCount += columns.Length;
            var name = string.IsNullOrEmpty(obj.Name) ? o.ToString(CultureInfo.InvariantCulture) : obj.Name;
            objects[o] = new CompiledObject(obj, o, name, columns);
        }

        return new CompiledScene(scene, paletteBase, fixPalettes, project.Fix.Source, fixCells, fixMap, fixRows, spritePalettes, objects, columnCount);
    }

    /// <summary>Finds a scene by id.</summary>
    public static Scene FindScene(NeoProject project, Guid sceneId)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Scenes.Find(s => s.Id == sceneId)
            ?? throw new ExportException($"scene {sceneId} not found.");
    }

    /// <summary>SCB1 even word: the 16 low bits of the tile number.</summary>
    public static ushort Scb1Low(SpriteTileRef tile) => (ushort)(tile.Tile & 0xFFFF);

    /// <summary>
    /// SCB1 odd word: <c>flipH | flipV&lt;&lt;1 | 2bit&lt;&lt;2 | 3bit&lt;&lt;3 | tile bits 19–16 &lt;&lt;4 | palette&lt;&lt;8</c>.
    /// </summary>
    public static ushort Scb1High(SpriteTileRef tile, int hardwarePalette) => (ushort)(
        (tile.FlipH ? 1 : 0)
        | (tile.FlipV ? 2 : 0)
        | (tile.Anim == AutoAnim.TwoBit ? 4 : 0)
        | (tile.Anim == AutoAnim.ThreeBit ? 8 : 0)
        | (int)(((tile.Tile >> 16) & 0xF) << 4)
        | ((hardwarePalette & 0xFF) << 8));

    /// <summary>SCB2: <c>shrinkV | (shrinkH &amp; 0xF) &lt;&lt; 8</c>.</summary>
    public static ushort Scb2(byte shrinkV, byte shrinkH) => (ushort)(shrinkV | ((shrinkH & 0xF) << 8));

    /// <summary>SCB3 of a main sprite: <c>((496 + 512 − y) &amp; 0x1FF) &lt;&lt; 7 | (tiles &amp; 0x3F)</c>.</summary>
    public static ushort Scb3Main(int y, int tileCount) => (ushort)((((YOrigin + 512 - y) & 0x1FF) << 7) | (tileCount & 0x3F));

    /// <summary>SCB3 of a sticky sprite: <c>1 &lt;&lt; 6 | (tiles &amp; 0x1F)</c> (old tool).</summary>
    public static ushort Scb3Sticky(int tileCount) => (ushort)(0x40 | (tileCount & 0x1F));

    /// <summary>SCB4 of a main sprite: <c>(x &amp; 0x1FF) &lt;&lt; 7</c> (sticky sprites: 0).</summary>
    public static ushort Scb4(int x) => (ushort)((x & 0x1FF) << 7);

    /// <summary>
    /// Distinct palettes (by value) used by the tiles of a scene, in palette-table order (<c>project-format-v2.md</c> §3:
    /// the table order is the emission order). The legacy importer (T07) orders the table like the old
    /// <c>SpriteManager.GetUniquePalettes</c> (tiles of every column 0, then of every sticky column), so an imported
    /// project gives the old tool's order; palettes added later are emitted after the existing ones.
    /// </summary>
    public static IReadOnlyList<Palette> CollectSpritePalettes(NeoProject project, Scene scene) =>
        CollectSpritePalettes(project, scene, out _);

    private static Palette[] CollectSpritePalettes(NeoProject project, Scene scene, out Dictionary<int, int> indexById)
    {
        var used = new HashSet<int>();
        for (int o = 0; o < scene.Objects.Count; o++)
        {
            var columns = scene.Objects[o].Columns;
            for (int c = 0; c < columns.Count; c++)
            {
                var tiles = columns[c].Tiles;
                for (int t = 0; t < tiles.Count; t++)
                {
                    int id = tiles[t].PaletteId;
                    if (used.Add(id) && !project.Palettes.Contains(id))
                    {
                        throw new ExportException(
                            $"tile references the missing palette id {id}.",
                            $"scenes[{project.Scenes.IndexOf(scene)}].objects[{o}].columns[{c}].tiles[{t}]");
                    }
                }
            }
        }

        var unique = new List<Palette>();
        var indexByValue = new Dictionary<Palette, int>();
        indexById = [];
        foreach (var entry in project.Palettes)
        {
            if (!used.Contains(entry.Id))
            {
                continue;
            }

            if (!indexByValue.TryGetValue(entry.Palette, out int index))
            {
                index = unique.Count;
                unique.Add(entry.Palette);
                indexByValue.Add(entry.Palette, index);
            }

            indexById[entry.Id] = index;
        }

        return [.. unique];
    }

    private static ushort[] CompactFixMap(ushort[] cells, out int rowCount)
    {
        const int cols = FixLayer.Columns;
        int filler = FixLayer.TileOf(cells[FixMapFirstRow * cols]);
        var data = new List<ushort>();
        rowCount = 0;
        for (int row = FixMapFirstRow; row < FixLayer.Rows; row++)
        {
            var line = cells.AsSpan(row * cols, cols);
            bool empty = true;
            foreach (var cell in line)
            {
                if (FixLayer.TileOf(cell) != filler)
                {
                    empty = false;
                    break;
                }
            }

            if (!empty)
            {
                data.Add((ushort)row);
                foreach (var cell in line)
                {
                    data.Add(cell);
                }

                rowCount++;
            }
        }

        return [.. data];
    }
}
