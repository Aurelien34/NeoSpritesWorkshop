using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project.Commands;

/// <summary>Replaces the 16 colors of a palette (paste, text import). Never merged.</summary>
public sealed class SetPaletteCommand : DocumentCommand
{
    private readonly Palette _palette;
    private Palette? _old;

    /// <summary>Sets the colors of palette <paramref name="paletteId"/> to <paramref name="palette"/>.</summary>
    public SetPaletteCommand(int paletteId, Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        PaletteId = paletteId;
        _palette = palette;
    }

    /// <summary>Edited palette id.</summary>
    public int PaletteId { get; }

    /// <inheritdoc/>
    public override string Description => "Replace palette";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        _old = project.Palettes.GetById(PaletteId).Palette;
        project.Palettes.SetPalette(PaletteId, _palette);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project) => project.Palettes.SetPalette(PaletteId, _old!);
}

/// <summary>Points a hardware fix palette slot (0–15) to a palette of the table.</summary>
public sealed class SetFixPaletteCommand : DocumentCommand
{
    private int _old = -1;

    /// <summary>Uses palette <paramref name="paletteId"/> for fix slot <paramref name="slot"/>.</summary>
    public SetFixPaletteCommand(int slot, int paletteId)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)slot, (uint)FixLayer.PaletteCount, nameof(slot));
        Slot = slot;
        PaletteId = paletteId;
    }

    /// <summary>Hardware fix palette slot.</summary>
    public int Slot { get; }

    /// <summary>New palette id of the slot.</summary>
    public int PaletteId { get; }

    /// <inheritdoc/>
    public override string Description => "Set fix palette";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        if (!project.Palettes.Contains(PaletteId))
        {
            throw new InvalidOperationException($"Unknown palette id {PaletteId}.");
        }

        _old = project.Fix.GetPaletteId(Slot);
        project.Fix.SetPaletteId(Slot, PaletteId);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project) => project.Fix.SetPaletteId(Slot, _old);
}

/// <summary>
/// Removes palettes that nothing references (no sprite tile, no fix slot). Undo restores them with the same ids
/// and positions.
/// </summary>
public sealed class RemovePalettesCommand : DocumentCommand
{
    private readonly HashSet<int> _ids;
    private (int Index, int Id, Palette Palette, string? Name)[] _removed = [];

    /// <summary>Removes <paramref name="paletteIds"/>.</summary>
    public RemovePalettesCommand(IEnumerable<int> paletteIds)
    {
        ArgumentNullException.ThrowIfNull(paletteIds);
        _ids = [.. paletteIds];
        if (_ids.Count == 0)
        {
            throw new ArgumentException("Expected at least one palette.", nameof(paletteIds));
        }
    }

    /// <summary>Removed palette ids.</summary>
    public IReadOnlyCollection<int> PaletteIds => _ids;

    /// <inheritdoc/>
    public override string Description => "Remove palettes";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var palettes = project.Palettes;
        if (!_ids.All(palettes.Contains))
        {
            throw new InvalidOperationException("Unknown palette id.");
        }

        var usages = project.CountPaletteUsages();
        if (_ids.Any(id => usages.GetValueOrDefault(id) > 0))
        {
            throw new InvalidOperationException("Only unused palettes can be removed.");
        }

        var removed = new List<(int, int, Palette, string?)>();
        for (var i = 0; i < palettes.Count; i++)
        {
            var e = palettes[i];
            if (_ids.Contains(e.Id))
            {
                removed.Add((i, e.Id, e.Palette, e.Name));
            }
        }

        foreach (var id in _ids)
        {
            palettes.Remove(id);
        }

        _removed = [.. removed];
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        foreach (var (index, id, palette, name) in _removed)
        {
            project.Palettes.Insert(index, id, palette, name);
        }
    }
}

/// <summary>Duplicate detection and clean-up helpers over the palette table.</summary>
public static class PaletteMaintenance
{
    /// <summary>
    /// Groups of palette ids with identical colors (2 ids or more), in table order; the first id of each group is the
    /// one kept by <see cref="CreateMergeDuplicatesCommand"/>.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> FindDuplicateGroups(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var groups = new Dictionary<Palette, List<int>>();
        var order = new List<List<int>>();
        foreach (var entry in project.Palettes)
        {
            if (!groups.TryGetValue(entry.Palette, out var group))
            {
                group = [];
                groups.Add(entry.Palette, group);
                order.Add(group);
            }

            group.Add(entry.Id);
        }

        return [.. order.Where(g => g.Count > 1)];
    }

    /// <summary>Ids of the palettes referenced by no sprite tile and no fix slot, in table order.</summary>
    public static IReadOnlyList<int> FindUnused(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var usages = project.CountPaletteUsages();
        return [.. project.Palettes.Where(e => usages.GetValueOrDefault(e.Id) == 0).Select(e => e.Id)];
    }

    /// <summary>
    /// One undoable step merging every group of identical palettes into its first palette (tiles and fix slots
    /// remapped), or null when there is no duplicate. The rendering does not change.
    /// </summary>
    public static IDocumentCommand? CreateMergeDuplicatesCommand(NeoProject project)
    {
        var groups = FindDuplicateGroups(project);
        return groups.Count == 0
            ? null
            : new CompositeCommand("Merge duplicate palettes", groups.Select(g => new MergePalettesCommand(g[0], g.Skip(1))));
    }

    /// <summary>One undoable step removing every unused palette, or null when there is none.</summary>
    public static IDocumentCommand? CreateRemoveUnusedCommand(NeoProject project)
    {
        var unused = FindUnused(project);
        return unused.Count == 0 ? null : new RemovePalettesCommand(unused);
    }
}
