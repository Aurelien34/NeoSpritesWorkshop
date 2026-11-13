using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;

namespace NeoSpritesWorkshop.App.ViewModels.Palettes;

/// <summary>
/// Changes colors of the palette of a hardware fix slot (0–15). When that palette is also referenced elsewhere
/// (another fix slot or sprite tiles), it is first copied to a new palette that only this slot uses, so the edit
/// changes this slot alone ("copy on write"). Consecutive edits of the same slot with the same merge key merge.
/// </summary>
public sealed class EditFixPaletteCommand : DocumentCommand
{
    private readonly Dictionary<int, NeoColor> _colors = [];
    private bool _prepared;
    private int _oldId;
    private Palette? _oldPalette;
    private int _newId = -1;
    private string? _newName;

    /// <summary>Sets <paramref name="colors"/> (index 0–15 → color) in the palette of fix slot <paramref name="slot"/>.</summary>
    public EditFixPaletteCommand(int slot, IReadOnlyDictionary<int, NeoColor> colors)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)slot, (uint)FixLayer.PaletteCount, nameof(slot));
        ArgumentNullException.ThrowIfNull(colors);
        foreach (var (index, color) in colors)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Palette.Size, nameof(colors));
            _colors[index] = color;
        }

        Slot = slot;
    }

    /// <summary>Sets color <paramref name="index"/> of the palette of fix slot <paramref name="slot"/>.</summary>
    public EditFixPaletteCommand(int slot, int index, NeoColor color)
        : this(slot, new Dictionary<int, NeoColor> { [index] = color })
    {
    }

    /// <summary>Replaces the 16 colors of the palette of fix slot <paramref name="slot"/>.</summary>
    public EditFixPaletteCommand(int slot, Palette palette)
        : this(slot, Enumerable.Range(0, Palette.Size).ToDictionary(i => i, i => palette[i]))
    {
    }

    /// <summary>Hardware fix palette slot.</summary>
    public int Slot { get; }

    /// <summary>True when the first execution copied a shared palette for this slot.</summary>
    public bool Detached => _newId >= 0;

    /// <inheritdoc/>
    public override string Description => "Edit fix palette";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        if (!_prepared)
        {
            _oldId = project.Fix.GetPaletteId(Slot);
            _oldPalette = project.Palettes.GetById(_oldId).Palette;
            var shared = project.CountPaletteUsages().GetValueOrDefault(_oldId) > 1;
            if (shared)
            {
                _newId = project.Palettes.NextId;
                _newName = $"fix {Slot}";
            }

            _prepared = true;
        }

        var palette = Apply(_oldPalette!);
        if (Detached)
        {
            project.Palettes.Insert(project.Palettes.Count, _newId, palette, _newName);
            project.Fix.SetPaletteId(Slot, _newId);
        }
        else
        {
            project.Palettes.SetPalette(_oldId, palette);
        }
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        if (Detached)
        {
            project.Fix.SetPaletteId(Slot, _oldId);
            project.Palettes.Remove(_newId);
        }
        else
        {
            project.Palettes.SetPalette(_oldId, _oldPalette!);
        }
    }

    /// <inheritdoc/>
    protected override bool MergeCore(DocumentCommand next)
    {
        var edit = (EditFixPaletteCommand)next;
        if (edit.Slot != Slot || edit.Detached)
        {
            return false;
        }

        foreach (var (index, color) in edit._colors)
        {
            _colors[index] = color;
        }

        return true;
    }

    private Palette Apply(Palette palette)
    {
        foreach (var (index, color) in _colors)
        {
            palette = palette.With(index, color);
        }

        return palette;
    }
}
