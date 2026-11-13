using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>
/// Pictures of the fix layer editor: the 40 × 32 grid (320 × 256 pixels, hardware rows 0–31) and the tile sheet of the
/// picker. Color index 0 is transparent (as on the hardware); without tiles (no ROM) the non-fill cells are drawn as
/// grey blocks so the layout stays visible.
/// </summary>
public static class FixLayerPictures
{
    public const int TileSize = FixTileSet.TileSize;
    public const int GridWidth = FixLayerModel.Columns * TileSize;
    public const int GridHeight = FixLayerModel.Rows * TileSize;

    /// <summary>Tiles per row of the picker sheet.</summary>
    public const int PickerColumns = 16;

    /// <summary>Tiles of the picker: every 12-bit tile number.</summary>
    public const int PickerTileCount = 0x1000;

    /// <summary>Placeholder of a cell drawn without tiles.</summary>
    public const uint PlaceholderArgb = 0xFF707070;

    /// <summary>Hardware palette of each slot of the layer (missing ids: black).</summary>
    public static Palette[] GetSlotPalettes(NeoProject project)
    {
        var palettes = new Palette[FixLayerModel.PaletteCount];
        for (var i = 0; i < palettes.Length; i++)
        {
            palettes[i] = project.Palettes.TryGetById(project.Fix.GetPaletteId(i), out var entry) ? entry!.Palette : Palette.Black;
        }

        return palettes;
    }

    /// <summary>
    /// Draws the cells over <paramref name="target"/> (320 × 256, already holding the background): opaque pixels only.
    /// </summary>
    public static void DrawGrid(PixelBuffer target, ReadOnlySpan<ushort> cells, Palette[] palettes, FixTileSet? tiles, int fillTile)
    {
        for (var row = 0; row < FixLayerModel.Rows; row++)
        {
            for (var col = 0; col < FixLayerModel.Columns; col++)
            {
                var cell = cells[col + (row * FixLayerModel.Columns)];
                var tile = FixLayerModel.TileOf(cell);
                if (tiles is null || tiles.TileCount == 0)
                {
                    if (tile != fillTile)
                    {
                        target.Fill(new PixelRect((col * TileSize) + 1, (row * TileSize) + 1, TileSize - 2, TileSize - 2), PlaceholderArgb);
                    }

                    continue;
                }

                DrawTile(target, tiles.GetTilePixels(tile), palettes[FixLayerModel.PaletteOf(cell)].Argb, col * TileSize, row * TileSize);
            }
        }
    }

    /// <summary>Draws the picker sheet (16 tiles per row, 4096 tiles) with one palette; index 0 stays transparent.</summary>
    public static void DrawPicker(PixelBuffer target, FixTileSet? tiles, Palette palette)
    {
        target.Clear();
        if (tiles is null || tiles.TileCount == 0)
        {
            return;
        }

        var argb = palette.Argb;
        for (var t = 0; t < PickerTileCount; t++)
        {
            DrawTile(target, tiles.GetTilePixels(t), argb, (t % PickerColumns) * TileSize, (t / PickerColumns) * TileSize);
        }
    }

    private static void DrawTile(PixelBuffer target, ReadOnlySpan<byte> pixels, ReadOnlySpan<uint> argb, int x, int y)
    {
        for (var py = 0; py < TileSize; py++)
        {
            var row = target.Row(y + py).Slice(x, TileSize);
            var src = pixels.Slice(py * TileSize, TileSize);
            for (var px = 0; px < TileSize; px++)
            {
                var index = src[px];
                if (index != 0)
                {
                    row[px] = argb[index];
                }
            }
        }
    }
}
