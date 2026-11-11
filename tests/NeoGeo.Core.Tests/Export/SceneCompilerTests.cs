using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Tests.Export;

public class SceneCompilerTests
{
    [Fact]
    public void Sprite_palettes_are_the_used_ones_unique_by_value_in_table_order()
    {
        var p = ExportSamples.Build();

        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        Assert.Equal(
            [new Palette(ExportSamples.PaletteA), new Palette(ExportSamples.PaletteB), new Palette(ExportSamples.PaletteC)],
            compiled.SpritePalettes);
    }

    [Fact]
    public void Table_order_wins_over_tile_order()
    {
        var p = ExportSamples.Build();
        var c = p.Palettes.GetById(ExportSamples.CId);
        p.Palettes.Remove(ExportSamples.CId);
        p.Palettes.Insert(0, ExportSamples.CId, c.Palette, c.Name);   // C first in the table
        p.Scenes[0].Objects[1].Columns[0].Tiles[0] = new SpriteTileRef(1, ExportSamples.FixId); // fix palette shared by a tile

        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        Assert.Equal(
            [new Palette(ExportSamples.PaletteC), new Palette(ExportSamples.FixWords), new Palette(ExportSamples.PaletteA), new Palette(ExportSamples.PaletteB)],
            compiled.SpritePalettes);
        Assert.Equal(16 + 3, compiled.Objects[0].Columns[0].Scb1[3] >> 8); // B
        Assert.Equal(16 + 1, compiled.Objects[1].Columns[0].Scb1[1] >> 8); // fix palette
    }

    [Fact]
    public void Scb1_uses_the_palette_index_plus_the_sprite_palette_base()
    {
        var p = ExportSamples.Build();
        p.Export.SpritePaletteBase = 100;

        var ship = SceneCompiler.Compile(p, p.Scenes[0]).Objects[0];

        // A → 100, B → 101, C → 102, duplicate of A → 100.
        Assert.Equal(100, ship.Columns[0].Scb1[1] >> 8);
        Assert.Equal(101, ship.Columns[0].Scb1[3] >> 8);
        Assert.Equal(102, ship.Columns[1].Scb1[1] >> 8);
        Assert.Equal(100, ship.Columns[1].Scb1[3] >> 8);
    }

    [Theory]
    [InlineData(0x12345u, true, false, AutoAnim.None, 16, 0x2345, 0x1011)]
    [InlineData(0x00010u, false, true, AutoAnim.TwoBit, 17, 0x0010, 0x1106)]
    [InlineData(0xABCDEu, false, false, AutoAnim.ThreeBit, 18, 0xBCDE, 0x12A8)]
    [InlineData(0xFFFFFu, true, true, AutoAnim.None, 0x1FF, 0xFFFF, 0xFFF3)]
    public void Scb1_words(uint tile, bool flipH, bool flipV, AutoAnim anim, int palette, int low, int high)
    {
        var t = new SpriteTileRef(tile, 0, flipH, flipV, anim);

        Assert.Equal((ushort)low, SceneCompiler.Scb1Low(t));
        Assert.Equal((ushort)high, SceneCompiler.Scb1High(t, palette));
    }

    [Theory]
    [InlineData(16, 2, 0xF002)]
    [InlineData(-8, 1, 0xFC01)]
    [InlineData(496, 32, 0x0020)]
    [InlineData(0, 33, 0xF821)]
    public void Scb3_main(int y, int tiles, int expected) => Assert.Equal((ushort)expected, SceneCompiler.Scb3Main(y, tiles));

    [Fact]
    public void Scb2_scb3_sticky_and_scb4()
    {
        Assert.Equal(0x0FC8, SceneCompiler.Scb2(200, 15));
        Assert.Equal(0x0EFF, SceneCompiler.Scb2(255, 0x1E)); // shrinkH masked to 4 bits
        Assert.Equal(0x0042, SceneCompiler.Scb3Sticky(2));
        Assert.Equal(0x0041, SceneCompiler.Scb3Sticky(33)); // old tool masks sticky sizes to 5 bits
        Assert.Equal(0x6000, SceneCompiler.Scb4(192));
        Assert.Equal(0xFE80, SceneCompiler.Scb4(-3));
    }

    [Fact]
    public void Columns_use_the_object_shrinkV_and_their_own_shrinkH_and_tile_count()
    {
        var p = ExportSamples.Build();

        var ship = SceneCompiler.Compile(p, p.Scenes[0]).Objects[0];

        Assert.False(ship.Columns[0].Sticky);
        Assert.True(ship.Columns[1].Sticky);
        Assert.Equal([0x0FC8, 0x0EC8], ship.Columns.Select(c => (int)c.Scb2));
        Assert.Equal([0xF002, 0x0042], ship.Columns.Select(c => (int)c.Scb3));
        Assert.Equal([0x6000, 0x0000], ship.Columns.Select(c => (int)c.Scb4));
    }

    [Fact]
    public void Object_names_fall_back_to_the_index()
    {
        var p = ExportSamples.Build();
        p.Scenes[0].Objects[0].Name = "";

        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        Assert.Equal(["0", "1"], compiled.Objects.Select(o => o.Name));
        Assert.Equal(3, compiled.ColumnCount);
    }

    [Fact]
    public void Fix_map_keeps_non_empty_rows_2_to_31_with_the_row_number()
    {
        var p = ExportSamples.Build();

        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        Assert.Equal(2, compiled.FixMapRowCount);
        var map = compiled.FixMap.ToArray();
        Assert.Equal(82, map.Length);
        Assert.Equal(5, map[0]);
        Assert.Equal(0x2041, map[1 + 3]);
        Assert.Equal(31, map[41]);
        Assert.Equal(0xF0FF, map[^1]);
        Assert.Equal(0x0041, compiled.FixCells[0]); // full grid kept for the VRAM image
    }

    [Fact]
    public void Fix_map_filler_is_the_tile_of_row_2_column_0()
    {
        var p = ExportSamples.Build();
        p.Fix.Fill(0x00FF);
        p.Fix[0, 2] = 0x0041; // the filler becomes $041: every other row is "non-empty"

        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        Assert.Equal(30, compiled.FixMapRowCount); // rows 2–31: each has $0FF tiles, which differ from the filler
        Assert.Equal(2, compiled.FixMap[0]);
    }

    [Fact]
    public void Fix_palettes_follow_the_slots()
    {
        var p = ExportSamples.Build();

        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        Assert.Equal(16, compiled.FixPalettes.Count);
        Assert.Equal(new Palette(ExportSamples.FixWords), compiled.FixPalettes[0]);
        Assert.Equal(new Palette(ExportSamples.PaletteA), compiled.FixPalettes[1]);
    }

    [Fact]
    public void Missing_palette_references_throw_with_a_location()
    {
        var p = ExportSamples.Build();
        p.Scenes[0].Objects[1].Columns[0].Tiles[0] = new SpriteTileRef(1, 42);
        var ex = Assert.Throws<ExportException>(() => SceneCompiler.Compile(p, p.Scenes[0]));
        Assert.Equal("scenes[0].objects[1].columns[0].tiles[0]", ex.Location);

        var q = ExportSamples.Build();
        q.Fix.SetPaletteId(4, 77);
        Assert.Equal("fixLayer.palettes[4]", Assert.Throws<ExportException>(() => SceneCompiler.Compile(q, q.Scenes[0])).Location);
    }

    [Fact]
    public void Unknown_scene_throws() =>
        Assert.Throws<ExportException>(() => SceneCompiler.Compile(ExportSamples.Build(), Guid.NewGuid()));
}
