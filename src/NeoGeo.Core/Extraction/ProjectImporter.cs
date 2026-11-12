using System.Globalization;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Extraction;

/// <summary>Options of <see cref="ProjectImporter.ToSpriteObjects"/>. Immutable (use <c>with</c>).</summary>
public sealed record ObjectImportOptions
{
    /// <summary>Default options: auto-animation bits kept.</summary>
    public static ObjectImportOptions Default { get; } = new();

    /// <summary>
    /// Replaces each auto-animated tile by the tile displayed at <see cref="AutoAnimFrame"/> and clears its animation
    /// mode. False (default): the tile number and the animation mode are kept as stored in SCB1.
    /// </summary>
    public bool FreezeAutoAnimation { get; init; }

    /// <summary>
    /// Auto-animation counter used by <see cref="FreezeAutoAnimation"/>. Null: the state's counter, or no substitution
    /// at all when the state has auto-animation disabled (the hardware then shows the stored tile).
    /// </summary>
    public int? AutoAnimFrame { get; init; }

    /// <summary>Value of <see cref="SpriteSource.Capture"/> on the created objects (null: none).</summary>
    public string? CaptureName { get; init; }
}

/// <summary>Converts extracted <see cref="HardwareObject"/>s into project <see cref="SpriteObject"/>s.</summary>
public static class ProjectImporter
{
    /// <summary>
    /// Formerly (T11): a vertical zoom made the hardware read tiles beyond the object size, which the project could
    /// not keep. No longer emitted since T16 (D11): those tiles are imported and <see cref="SpriteObject.Size"/> keeps
    /// the hardware height. Sizes of 33 or more are still reported by <see cref="SizeTruncatedCode"/>.
    /// </summary>
    public const string TilesBeyondSizeCode = "NSX001";

    /// <summary>Warning: a size of 33 or more (shrunk graphics repeated) was reduced to 32 tiles.</summary>
    public const string SizeTruncatedCode = "NSX002";

    /// <summary>Warning: an object of size 0 (never displayed) was skipped.</summary>
    public const string ZeroHeightSkippedCode = "NSX003";

    /// <summary>Default name prefix: objects are named <c>obj_&lt;first sprite index&gt;</c>.</summary>
    public const string DefaultNamePrefix = "obj_";

    /// <summary>
    /// Creates one <see cref="SpriteObject"/> per object, in enumeration order. The palettes used by the tiles (active
    /// bank of <paramref name="state"/>) are added to <paramref name="target"/>, or reused when an equal palette is
    /// already there (<see cref="PaletteTable.GetOrAdd"/>).
    /// </summary>
    /// <param name="state">The state the objects were extracted from (not modified).</param>
    /// <param name="objects">Objects from <see cref="ObjectExtractor.Extract(VideoState, ExtractionOptions?)"/>.</param>
    /// <param name="target">Palette table of the destination project.</param>
    /// <param name="options">Options (null: <see cref="ObjectImportOptions.Default"/>).</param>
    /// <param name="diagnostics">Receives what could not be represented (codes NSX001-NSX003); may be null.</param>
    /// <remarks>
    /// X keeps the SCB4 convention and Y the project convention (<c>496 − SCB3 field</c>), so that the export
    /// (<c>SceneCompiler</c>) writes back the same SCB2-SCB4 words for the first column. Each column keeps
    /// <see cref="HardwareObject.TileCount"/> tiles, plus the tiles beyond it that a vertical zoom below 255 makes the
    /// hardware read (<see cref="ObjectExtractor.GetUsedTileMask"/>, up to the highest one); in that case
    /// <see cref="SpriteObject.Size"/> is set to the hardware size (decision D11).
    /// </remarks>
    public static IReadOnlyList<SpriteObject> ToSpriteObjects(
        VideoState state,
        IEnumerable<HardwareObject> objects,
        PaletteTable target,
        ObjectImportOptions? options = null,
        ICollection<ProjectDiagnostic>? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(target);
        options ??= ObjectImportOptions.Default;

        int? frame = options.FreezeAutoAnimation
            ? options.AutoAnimFrame ?? (state.Registers.AutoAnimDisabled ? null : state.Registers.AutoAnimCounter)
            : null;

        Span<int> paletteIds = stackalloc int[VideoState.PalettesPerBank];
        paletteIds.Fill(-1);
        var result = new List<SpriteObject>();
        foreach (var obj in objects)
        {
            ArgumentNullException.ThrowIfNull(obj, nameof(objects));
            string location = string.Create(CultureInfo.InvariantCulture, $"sprite {obj.FirstSprite}");
            if (obj.TileCount == 0)
            {
                diagnostics?.Add(new(DiagnosticSeverity.Warning, ZeroHeightSkippedCode, "The object has a size of 0 (never displayed) and was skipped.", location));
                continue;
            }

            if (obj.Size > 32)
            {
                diagnostics?.Add(new(
                    DiagnosticSeverity.Warning,
                    SizeTruncatedCode,
                    string.Create(CultureInfo.InvariantCulture, $"Size {obj.Size} (repeated shrunk graphics) was reduced to 32 tiles."),
                    location));
            }

            int tileCount = ImportedTileCount(obj);
            var sprite = new SpriteObject
            {
                Name = DefaultNamePrefix + obj.FirstSprite.ToString(CultureInfo.InvariantCulture),
                X = obj.X,
                Y = obj.Y,
                ShrinkV = (byte)obj.ZoomV,
                Size = tileCount != obj.TileCount ? obj.TileCount : null,
                Source = new SpriteSource(options.CaptureName, obj.FirstSprite),
            };

            for (int c = 0; c < obj.ColumnCount; c++)
            {
                int hw = obj.Sprites[c];
                var column = new SpriteColumn { ShrinkH = (byte)obj.ZoomH[c] };
                for (int t = 0; t < tileCount; t++)
                {
                    var entry = state.GetTile(hw, t);
                    int palette = entry.Palette;
                    if (paletteIds[palette] < 0)
                    {
                        paletteIds[palette] = target.GetOrAdd(new Palette(state.GetPaletteWords(palette)));
                    }

                    var tile = entry.Tile;
                    var anim = entry.Anim;
                    if (options.FreezeAutoAnimation)
                    {
                        if (frame is int counter)
                        {
                            tile = entry.GetAnimatedTile(counter);
                        }

                        anim = AutoAnim.None;
                    }

                    column.Tiles.Add(new SpriteTileRef(tile, paletteIds[palette], entry.FlipH, entry.FlipV, anim));
                }

                sprite.Columns.Add(column);
            }

            result.Add(sprite);
        }

        return result;
    }

    /// <summary>
    /// Tiles imported per column: the size (at most 32), extended to the highest tile the hardware reads when a vertical
    /// zoom below 255 reads tiles beyond it.
    /// </summary>
    private static int ImportedTileCount(HardwareObject obj)
    {
        if (!obj.UsesTilesBeyondSize)
        {
            return obj.TileCount;
        }

        uint used = ObjectExtractor.GetUsedTileMask(obj.Size, obj.ZoomV);
        int highest = 31 - System.Numerics.BitOperations.LeadingZeroCount(used);
        return Math.Max(obj.TileCount, highest + 1);
    }
}
