using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Localization;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Hardware budgets of a scene (ux-spec §1 "retour immédiat"), counted like <see cref="ProjectValidator"/> (NSP010,
/// NSP011): hardware sprites = columns of every object (hidden objects included: they are exported), sprite palettes =
/// distinct palettes by value used by the tiles, out of <c>256 − spritePaletteBase</c> (240 by default).
/// </summary>
public readonly record struct SceneBudget(int Sprites, int MaxSprites, int Palettes, int MaxPalettes)
{
    public bool SpritesExceeded => Sprites > MaxSprites;

    public bool PalettesExceeded => Palettes > MaxPalettes;

    public bool IsExceeded => SpritesExceeded || PalettesExceeded;

    /// <summary>"81/380 sprites · 23/240 palettes", prefixed with a warning sign when a budget is exceeded.</summary>
    public string Text => (IsExceeded ? "⚠ " : string.Empty) + Loc.Format("Scene_Budgets", Sprites, MaxSprites, Palettes, MaxPalettes);

    public static SceneBudget Compute(NeoProject project, SceneModel scene)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scene);
        var sprites = 0;
        var palettes = new HashSet<int>();
        foreach (var obj in scene.Objects)
        {
            sprites += obj.Columns.Count;
            foreach (var column in obj.Columns)
            {
                foreach (var tile in column.Tiles)
                {
                    // Distinct by value: an id is counted as the first id of the table with the same colors.
                    if (project.Palettes.TryGetById(tile.PaletteId, out var entry))
                    {
                        palettes.Add(project.Palettes.TryFind(entry!.Palette, out var first) ? first : tile.PaletteId);
                    }
                    else
                    {
                        palettes.Add(tile.PaletteId);
                    }
                }
            }
        }

        var maxPalettes = ProjectValidator.HardwarePalettes - Math.Clamp(project.Export.SpritePaletteBase, 0, ProjectValidator.HardwarePalettes);
        return new SceneBudget(sprites, ProjectValidator.MaxHardwareSprites, palettes.Count, maxPalettes);
    }
}
