using NeoGeo.Core.Extraction;

namespace NeoGeo.Core.Project;

/// <summary>
/// Checks the invariants of <c>project-format-v2.md</c> §3 and the hardware budgets.
/// Codes: NSP001 duplicate palette id · NSP002 unknown fix palette id · NSP003 unknown tile palette id ·
/// NSP004 object without column · NSP005 column tile count outside 1–32 · NSP006 columns of unequal height ·
/// NSP007 tile number over 20 bits · NSP008 shrinkH over 15 · NSP009 X outside 0–511 ·
/// NSP010 too many hardware sprites in a scene · NSP011 too many sprite palettes in a scene ·
/// NSP012 duplicate scene or object id · NSP013 duplicate scene name · NSP014 sprite palette base outside 0–255 ·
/// NSP015 no scene · NSP016 size outside 1–32 · NSP017 the hardware reads tiles a column does not have.
/// </summary>
public static class ProjectValidator
{
    /// <summary>Hardware sprites available for a scene (sprite 0 is not used).</summary>
    public const int MaxHardwareSprites = 380;

    /// <summary>Hardware palettes.</summary>
    public const int HardwarePalettes = 256;

    /// <summary>Maximum tiles per column.</summary>
    public const int MaxTilesPerColumn = 32;

    /// <summary>Returns all diagnostics of <paramref name="project"/> (empty when valid).</summary>
    public static List<ProjectDiagnostic> Validate(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var d = new List<ProjectDiagnostic>();

        // NSP001 is defensive: PaletteTable.Insert already refuses duplicate ids, so it only fires if a future
        // loader or table implementation lets one through. Kept because the code is part of the frozen format doc.
        var seenPalettes = new HashSet<int>();
        foreach (var entry in project.Palettes)
        {
            if (!seenPalettes.Add(entry.Id))
            {
                d.Add(Error("NSP001", $"Duplicate palette id {entry.Id}.", "palettes"));
            }
        }

        for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
        {
            var id = project.Fix.GetPaletteId(slot);
            if (!project.Palettes.Contains(id))
            {
                d.Add(Error("NSP002", $"Fix palette slot {slot} references unknown palette id {id}.", "fixLayer"));
            }
        }

        var exp = project.Export;
        if (exp.SpritePaletteBase is < 0 or >= HardwarePalettes)
        {
            d.Add(Error("NSP014", $"Sprite palette base {exp.SpritePaletteBase} is outside 0-255.", "export"));
        }

        if (project.Scenes.Count == 0)
        {
            d.Add(Warning("NSP015", "The project has no scene.", null));
        }

        var paletteBudget = HardwarePalettes - Math.Clamp(exp.SpritePaletteBase, 0, HardwarePalettes);
        var ids = new HashSet<Guid>();
        var sceneNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var scene in project.Scenes)
        {
            var sceneLoc = $"scene '{scene.Name}'";
            if (!ids.Add(scene.Id))
            {
                d.Add(Error("NSP012", $"Duplicate id {scene.Id}.", sceneLoc));
            }

            if (!sceneNames.Add(scene.Name))
            {
                d.Add(Warning("NSP013", $"Duplicate scene name '{scene.Name}'.", sceneLoc));
            }

            var hardwareSprites = 0;
            var scenePalettes = new HashSet<int>();
            for (var o = 0; o < scene.Objects.Count; o++)
            {
                var obj = scene.Objects[o];
                var objLoc = $"{sceneLoc} / object {o}" + (obj.Name is null ? string.Empty : $" '{obj.Name}'");
                ValidateObject(project, obj, objLoc, ids, scenePalettes, d);
                hardwareSprites += obj.Columns.Count;
            }

            if (hardwareSprites > MaxHardwareSprites)
            {
                d.Add(Error("NSP010", $"{hardwareSprites} hardware sprites (maximum {MaxHardwareSprites}).", sceneLoc));
            }

            if (scenePalettes.Count > paletteBudget)
            {
                d.Add(Error("NSP011", $"{scenePalettes.Count} distinct sprite palettes (maximum {paletteBudget} with base {exp.SpritePaletteBase}).", sceneLoc));
            }
        }

        return d;
    }

    private static void ValidateObject(
        NeoProject project, SpriteObject obj, string loc, HashSet<Guid> ids, HashSet<int> scenePalettes, List<ProjectDiagnostic> d)
    {
        if (!ids.Add(obj.Id))
        {
            d.Add(Error("NSP012", $"Duplicate id {obj.Id}.", loc));
        }

        if (obj.X is < 0 or > 511)
        {
            d.Add(Warning("NSP009", $"X = {obj.X} is outside 0-511 (only 9 bits are exported).", loc));
        }

        if (obj.Columns.Count == 0)
        {
            d.Add(Error("NSP004", "Object has no column.", loc));
            return;
        }

        if (obj.Size is { } size && size is < 1 or > MaxTilesPerColumn)
        {
            d.Add(Error("NSP016", $"size = {size} (expected 1-{MaxTilesPerColumn}).", loc));
        }

        var height = obj.Columns[0].Tiles.Count;
        for (var c = 0; c < obj.Columns.Count; c++)
        {
            var column = obj.Columns[c];
            var colLoc = $"{loc} / column {c}";
            if (column.Tiles.Count is < 1 or > MaxTilesPerColumn)
            {
                d.Add(Error("NSP005", $"{column.Tiles.Count} tiles (expected 1-{MaxTilesPerColumn}).", colLoc));
            }

            if (c > 0 && column.Tiles.Count != height)
            {
                d.Add(Warning("NSP006", $"{column.Tiles.Count} tiles, column 0 has {height} (the hardware uses the main sprite's size for the whole chain).", colLoc));
            }

            if (obj.Size is { } s and >= 1 and <= MaxTilesPerColumn && column.Tiles.Count is >= 1 and < MaxTilesPerColumn
                && ObjectExtractor.GetUsedTileMask(s, obj.ShrinkV) >> column.Tiles.Count is var missing and not 0)
            {
                int last = 31 - System.Numerics.BitOperations.LeadingZeroCount(missing << column.Tiles.Count);
                d.Add(Warning(
                    "NSP017",
                    $"size {s} with shrinkV {obj.ShrinkV} reads tiles up to {last}, but the column has {column.Tiles.Count}: the missing tiles are not exported (whatever is in VRAM is shown).",
                    colLoc));
            }

            if (column.ShrinkH > 15)
            {
                d.Add(Error("NSP008", $"shrinkH = {column.ShrinkH} (maximum 15).", colLoc));
            }

            for (var t = 0; t < column.Tiles.Count; t++)
            {
                var tile = column.Tiles[t];
                if (tile.Tile > 0xFFFFF)
                {
                    d.Add(Error("NSP007", $"Tile number {tile.Tile} exceeds 20 bits.", $"{colLoc} / tile {t}"));
                }

                if (!project.Palettes.Contains(tile.PaletteId))
                {
                    d.Add(Error("NSP003", $"Unknown palette id {tile.PaletteId}.", $"{colLoc} / tile {t}"));
                }
                else
                {
                    scenePalettes.Add(project.Palettes.TryFind(project.Palettes.GetById(tile.PaletteId).Palette, out var first) ? first : tile.PaletteId);
                }
            }
        }
    }

    private static ProjectDiagnostic Error(string code, string message, string? location) =>
        new(DiagnosticSeverity.Error, code, message, location);

    private static ProjectDiagnostic Warning(string code, string message, string? location) =>
        new(DiagnosticSeverity.Warning, code, message, location);
}
