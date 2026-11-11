using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Export;

/// <summary>
/// PNG export of sprite objects. Objects are drawn unshrunk (16 × 16 pixels per tile, columns side by side), with
/// transparency for color index 0. The export of a whole scene goes through the LSPC renderer (T06) and is not here yet.
/// </summary>
public static class PngExporter
{
    /// <summary>
    /// Renders an object at native size: width = 16 × columns, height = 16 × the tallest column.
    /// </summary>
    /// <param name="obj">The object.</param>
    /// <param name="palettes">Palette table resolving <see cref="SpriteTileRef.PaletteId"/>.</param>
    /// <param name="tiles">Decoded C-ROM tiles.</param>
    /// <param name="animCounter">Auto-animation counter applied to animated tiles (0 = first frame).</param>
    /// <exception cref="ExportException">A tile references a missing palette.</exception>
    public static PixelBuffer RenderObject(SpriteObject obj, PaletteTable palettes, SpriteTileSet tiles, int animCounter = 0)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(palettes);
        ArgumentNullException.ThrowIfNull(tiles);
        const int size = SpriteTileSet.TileSize;

        int rows = 0;
        foreach (var column in obj.Columns)
        {
            rows = Math.Max(rows, column.Tiles.Count);
        }

        var image = new PixelBuffer(Math.Max(1, obj.Columns.Count * size), Math.Max(1, rows * size));
        for (int c = 0; c < obj.Columns.Count; c++)
        {
            var column = obj.Columns[c];
            for (int t = 0; t < column.Tiles.Count; t++)
            {
                var tile = column.Tiles[t];
                if (!palettes.TryGetById(tile.PaletteId, out var entry))
                {
                    throw new ExportException($"tile references the missing palette id {tile.PaletteId}.", $"columns[{c}].tiles[{t}]");
                }

                var argb = entry.Palette.Argb;
                int number = (int)AnimatedTile(tile, animCounter);
                for (int y = 0; y < size; y++)
                {
                    var src = tiles.GetTileRow(number, tile.FlipV ? size - 1 - y : y);
                    var dst = image.Row((t * size) + y).Slice(c * size, size);
                    for (int x = 0; x < size; x++)
                    {
                        byte index = src[tile.FlipH ? size - 1 - x : x];
                        dst[x] = index == 0 ? 0u : argb[index];
                    }
                }
            }
        }

        return image;
    }

    /// <summary>Writes an object as a PNG, enlarged by an integer <paramref name="scale"/> (≥ 1).</summary>
    public static void WriteObject(Stream output, SpriteObject obj, PaletteTable palettes, SpriteTileSet tiles, int scale = 1, int animCounter = 0)
    {
        ArgumentNullException.ThrowIfNull(output);
        PngWriter.Write(output, Scale(RenderObject(obj, palettes, tiles, animCounter), scale));
    }

    /// <summary>Enlarges an image by an integer factor (nearest neighbour).</summary>
    public static PixelBuffer Scale(PixelBuffer image, int scale)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        if (scale == 1)
        {
            return image;
        }

        var scaled = new PixelBuffer(image.Width * scale, image.Height * scale);
        scaled.BlitScaled(image, 0, 0, scale);
        return scaled;
    }

    private static uint AnimatedTile(SpriteTileRef tile, int counter) => tile.Anim switch
    {
        AutoAnim.ThreeBit => (tile.Tile & ~7u) | (uint)(counter & 7),
        AutoAnim.TwoBit => (tile.Tile & ~3u) | (uint)(counter & 3),
        _ => tile.Tile,
    };
}
