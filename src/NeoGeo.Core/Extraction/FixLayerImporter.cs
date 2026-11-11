using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Extraction;

/// <summary>Fix layer content read from a <see cref="VideoState"/>.</summary>
/// <param name="Cells">The 40 × 32 cells in <see cref="FixLayer"/> order (index = column + row × 40), words <c>pal&lt;&lt;12 | tile</c>.</param>
/// <param name="Palettes">Hardware palettes 0-15 of the active bank (the fix palettes).</param>
/// <param name="Source">Tile source of the fix layer (LSPC register).</param>
public sealed record FixLayerSnapshot(ushort[] Cells, IReadOnlyList<Palette> Palettes, FixSource Source);

/// <summary>Reads the fix layer of a capture (replaces the old "Copy fix layer" and "Copy fix palettes").</summary>
public static class FixLayerImporter
{
    /// <summary>Copies the fix map (column-major in VRAM) into project order, with palettes 0-15 and the tile source.</summary>
    public static FixLayerSnapshot FromVideoState(VideoState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var cells = new ushort[FixLayer.Columns * FixLayer.Rows];
        var vram = state.Vram;
        for (int col = 0; col < FixLayer.Columns; col++)
        {
            int address = VideoState.FixMapBase + (col * VideoState.FixRows);
            for (int row = 0; row < FixLayer.Rows; row++)
            {
                cells[col + (row * FixLayer.Columns)] = vram[address + row];
            }
        }

        var palettes = new Palette[FixLayer.PaletteCount];
        for (int i = 0; i < palettes.Length; i++)
        {
            palettes[i] = new Palette(state.GetPaletteWords(i));
        }

        return new FixLayerSnapshot(cells, palettes, state.Registers.FixedLayerSource);
    }
}
