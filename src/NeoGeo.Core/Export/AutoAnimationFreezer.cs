using NeoGeo.Core.Project;

namespace NeoGeo.Core.Export;

/// <summary>
/// "Freeze the auto-animation" export option (T24): replaces every auto-animated tile by the tile the hardware shows
/// at a given counter value and clears its animation bits, so the exported data looks like that frame on a NeoGeo
/// whose auto-animation is running or not. Pure: the source scene is never modified.
/// </summary>
public static class AutoAnimationFreezer
{
    /// <summary>Highest auto-animation counter value (3-bit counter).</summary>
    public const int MaxFrame = 7;

    /// <summary>
    /// The tile shown at counter <paramref name="frame"/> (masked to 0–7), without animation bits: the 3 (or 2) low bits
    /// of the tile number are replaced by the counter (MAME <c>draw_sprites</c>). A tile without animation is returned as is.
    /// </summary>
    public static SpriteTileRef Freeze(SpriteTileRef tile, int frame)
    {
        ArgumentNullException.ThrowIfNull(tile);
        return tile.Anim switch
        {
            AutoAnim.ThreeBit => tile with { Tile = (tile.Tile & ~7u) | (uint)(frame & 7), Anim = AutoAnim.None },
            AutoAnim.TwoBit => tile with { Tile = (tile.Tile & ~3u) | (uint)(frame & 3), Anim = AutoAnim.None },
            _ => tile,
        };
    }

    /// <summary>
    /// A copy of <paramref name="scene"/> (same ids, name and settings; objects cloned with their ids) whose animated
    /// tiles are frozen at <paramref name="frame"/>. When the scene's auto-animation is disabled the hardware shows the
    /// stored tile numbers, so the animation bits are only cleared. Export it with
    /// <see cref="AsmExporter.Export(NeoProject, Scene, ExportSettings?, AsmWriterOptions?)"/>.
    /// </summary>
    public static Scene Freeze(Scene scene, int frame)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var copy = new Scene
        {
            Id = scene.Id,
            Name = scene.Name,
            AutoAnimSpeed = scene.AutoAnimSpeed,
            AutoAnimEnabled = scene.AutoAnimEnabled,
            Backdrop = scene.Backdrop,
        };
        foreach (var obj in scene.Objects)
        {
            var clone = obj.Clone();
            foreach (var column in clone.Columns)
            {
                for (int i = 0; i < column.Tiles.Count; i++)
                {
                    var tile = column.Tiles[i];
                    column.Tiles[i] = scene.AutoAnimEnabled ? Freeze(tile, frame) : tile with { Anim = AutoAnim.None };
                }
            }

            copy.Objects.Add(clone);
        }

        return copy;
    }

    /// <summary>True when at least one tile of the scene is auto-animated (the option changes the output).</summary>
    public static bool HasAnimatedTiles(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        return scene.Objects.Any(o => o.Columns.Any(c => c.Tiles.Any(t => t.Anim != AutoAnim.None)));
    }
}
