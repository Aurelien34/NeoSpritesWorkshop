using NeoGeo.Core.Extraction;
using NeoGeo.Core.Project;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Extraction;

public class FixLayerImporterTests
{
    [Fact]
    public void Copies_cells_in_project_order_with_palettes_and_source()
    {
        var s = RenderKit.NewState();
        s.PaletteBank = 1;
        s.Registers.FixedLayerSource = FixSource.Bios;
        s.SetFixCell(0, 0, new FixCell(0x123, 4));
        s.SetFixCell(39, 2, new FixCell(0xABC, 15));
        s.SetFixCell(5, 31, new FixCell(0x001, 1));

        var (cells, palettes, source) = FixLayerImporter.FromVideoState(s);

        Assert.Equal(FixLayer.Columns * FixLayer.Rows, cells.Length);
        Assert.Equal(0x4123, cells[0]);
        Assert.Equal(0xFABC, cells[39 + (2 * 40)]);
        Assert.Equal(0x1001, cells[5 + (31 * 40)]);
        Assert.Equal(0, cells[1]);
        Assert.Equal(16, palettes.Count);
        Assert.Equal(s.GetPaletteWords(1, 7).ToArray(), palettes[7].RawColors.ToArray());
        Assert.Equal(FixSource.Bios, source);

        var layer = new FixLayer();
        layer.SetCells(cells);
        Assert.Equal(0xFABC, layer[39, 2]);
    }
}
