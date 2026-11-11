using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project.Commands;

/// <summary>
/// Changes one color of a palette. Consecutive color edits of the same palette with the same merge key merge
/// (color picker drag), whatever the color index.
/// </summary>
public sealed class SetColorCommand : DocumentCommand
{
    private readonly Dictionary<int, NeoColor> _colors = [];
    private Palette? _old;

    /// <summary>Sets color <paramref name="index"/> (0–15) of palette <paramref name="paletteId"/>.</summary>
    public SetColorCommand(int paletteId, int index, NeoColor color)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, 16u, nameof(index));
        PaletteId = paletteId;
        _colors[index] = color;
    }

    /// <summary>Edited palette id.</summary>
    public int PaletteId { get; }

    /// <inheritdoc/>
    public override string Description => "Edit color";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var old = project.Palettes.GetById(PaletteId).Palette;
        var palette = old;
        foreach (var (index, color) in _colors)
        {
            palette = palette.With(index, color);
        }

        _old = old;
        project.Palettes.SetPalette(PaletteId, palette);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project) => project.Palettes.SetPalette(PaletteId, _old!);

    /// <inheritdoc/>
    protected override bool MergeCore(DocumentCommand next)
    {
        var edit = (SetColorCommand)next;
        if (edit.PaletteId != PaletteId)
        {
            return false;
        }

        foreach (var (index, color) in edit._colors)
        {
            _colors[index] = color;
        }

        return true;
    }
}

/// <summary>Adds a palette at the end of the table; redo restores the same id.</summary>
public sealed class AddPaletteCommand : DocumentCommand
{
    private readonly Palette _palette;
    private readonly string? _name;
    private int _index = -1;

    /// <summary>Adds <paramref name="palette"/> named <paramref name="name"/>.</summary>
    public AddPaletteCommand(Palette palette, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(palette);
        _palette = palette;
        _name = name;
    }

    /// <summary>Id of the added palette (valid once done), -1 before.</summary>
    public int PaletteId { get; private set; } = -1;

    /// <inheritdoc/>
    public override string Description => "Add palette";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        if (PaletteId < 0)
        {
            PaletteId = project.Palettes.Add(_palette, _name);
            _index = project.Palettes.Count - 1;
        }
        else
        {
            project.Palettes.Insert(_index, PaletteId, _palette, _name);
        }
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project) => project.Palettes.Remove(PaletteId);
}

/// <summary>
/// Merges palettes into one: every tile and fix slot referencing a source palette is remapped to the target,
/// then the sources are removed from the table. Undo restores the palettes (same ids and positions) and the references.
/// </summary>
public sealed class MergePalettesCommand : DocumentCommand
{
    private readonly HashSet<int> _sources;
    private (int Index, int Id, Palette Palette, string? Name)[] _removed = [];
    private (int Slot, int Id)[] _fixSlots = [];
    private (SpriteObject Object, int Column, int Tile, SpriteTileRef Ref)[] _tiles = [];
    private Scene[] _touchedScenes = [];

    /// <summary>Merges <paramref name="sourceIds"/> into <paramref name="targetId"/>.</summary>
    public MergePalettesCommand(int targetId, IEnumerable<int> sourceIds)
    {
        ArgumentNullException.ThrowIfNull(sourceIds);
        TargetId = targetId;
        _sources = [.. sourceIds];
        if (_sources.Count == 0 || _sources.Contains(targetId))
        {
            throw new ArgumentException("Expected at least one source palette, different from the target.", nameof(sourceIds));
        }
    }

    /// <summary>Palette kept.</summary>
    public int TargetId { get; }

    /// <summary>Palettes merged into <see cref="TargetId"/> and removed.</summary>
    public IReadOnlyCollection<int> SourceIds => _sources;

    /// <inheritdoc/>
    public override string Description => "Merge palettes";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var palettes = project.Palettes;
        if (!palettes.Contains(TargetId) || !_sources.All(palettes.Contains))
        {
            throw new InvalidOperationException("Unknown palette id.");
        }

        var removed = new List<(int, int, Palette, string?)>();
        for (var i = 0; i < palettes.Count; i++)
        {
            var e = palettes[i];
            if (_sources.Contains(e.Id))
            {
                removed.Add((i, e.Id, e.Palette, e.Name));
            }
        }

        var fixSlots = new List<(int, int)>();
        for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
        {
            var id = project.Fix.GetPaletteId(slot);
            if (_sources.Contains(id))
            {
                fixSlots.Add((slot, id));
                project.Fix.SetPaletteId(slot, TargetId);
            }
        }

        var tiles = new List<(SpriteObject, int, int, SpriteTileRef)>();
        var scenes = new List<Scene>();
        foreach (var scene in project.Scenes)
        {
            var before = tiles.Count;
            foreach (var obj in scene.Objects)
            {
                for (var c = 0; c < obj.Columns.Count; c++)
                {
                    var column = obj.Columns[c].Tiles;
                    for (var t = 0; t < column.Count; t++)
                    {
                        if (_sources.Contains(column[t].PaletteId))
                        {
                            tiles.Add((obj, c, t, column[t]));
                            column[t] = column[t] with { PaletteId = TargetId };
                        }
                    }
                }
            }

            if (tiles.Count > before)
            {
                scenes.Add(scene);
            }
        }

        foreach (var id in _sources)
        {
            palettes.Remove(id);
        }

        _removed = [.. removed];
        _fixSlots = [.. fixSlots];
        _tiles = [.. tiles];
        _touchedScenes = [.. scenes];
        NotifyScenes(project);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        foreach (var (index, id, palette, name) in _removed)
        {
            project.Palettes.Insert(index, id, palette, name);
        }

        foreach (var (slot, id) in _fixSlots)
        {
            project.Fix.SetPaletteId(slot, id);
        }

        foreach (var (obj, column, tile, tileRef) in _tiles)
        {
            obj.Columns[column].Tiles[tile] = tileRef;
        }

        NotifyScenes(project);
    }

    private void NotifyScenes(NeoProject project)
    {
        foreach (var scene in _touchedScenes)
        {
            project.NotifyChanged(DocumentChangeScope.Objects, scene);
        }
    }
}
