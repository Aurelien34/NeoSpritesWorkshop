using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Export;

public class VramBuilderTests
{
    [Fact]
    public void Places_objects_on_consecutive_sprites_from_sprite_1()
    {
        var p = ExportSamples.Build();

        var result = VramBuilder.BuildDetailed(p, p.Scenes[0].Id);

        Assert.Empty(result.Diagnostics);
        Assert.Equal([(1, 2), (3, 1)], result.Placements.Select(pl => (pl.FirstSprite, pl.SpriteCount)));
        Assert.Same(p.Scenes[0].Objects[1], result.FindObject(3));
        Assert.Same(p.Scenes[0].Objects[0], result.FindObject(2));
        Assert.Null(result.FindObject(0));
        Assert.Null(result.FindObject(4));

        var vram = result.State.Vram;
        Assert.All(vram.AsSpan(0, 64).ToArray(), w => Assert.Equal(0, w)); // sprite 0: no tile
        Assert.Equal([0x2345, 0x1011, 0x0010, 0x1106, 0, 0], vram.AsSpan(64, 6).ToArray().Select(w => (int)w));
        Assert.Equal([0xBCDE, 0x12A8, 0x0011, 0x1000], vram.AsSpan(128, 4).ToArray().Select(w => (int)w));
        Assert.Equal([0x00FF, 0x1100], vram.AsSpan(192, 2).ToArray().Select(w => (int)w));
        Assert.Equal([0, 0x0FC8, 0x0EC8, 0x0FFF, 0], vram.AsSpan(VideoState.Scb2Base, 5).ToArray().Select(w => (int)w));
        Assert.Equal([0, 0xF002, 0x0042, 0xFC01, 0], vram.AsSpan(VideoState.Scb3Base, 5).ToArray().Select(w => (int)w));
        Assert.Equal([0xBE00, 0x6000, 0x0000, 0xFE80, 0], vram.AsSpan(VideoState.Scb4Base, 5).ToArray().Select(w => (int)w));
    }

    [Fact]
    public void Decoding_the_vram_gives_back_the_objects()
    {
        // Stand-in for the VramBuilder → ObjectExtractor (T11) round trip until T11 is available.
        var p = ExportSamples.Build();
        var result = VramBuilder.BuildDetailed(p, p.Scenes[0].Id);
        var state = result.State;
        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);

        foreach (var placement in result.Placements)
        {
            var obj = placement.Object;
            var main = state.GetAttributes(placement.FirstSprite);
            Assert.False(main.Sticky);
            Assert.Equal(obj.X & 0x1FF, main.X);
            Assert.Equal(obj.Y, main.Y);
            Assert.Equal(obj.ShrinkV, main.ZoomV);
            Assert.Equal(obj.Columns[0].Tiles.Count, main.Size);
            for (int c = 0; c < obj.Columns.Count; c++)
            {
                var attributes = state.GetAttributes(placement.FirstSprite + c);
                Assert.Equal(c > 0, attributes.Sticky);
                Assert.Equal(obj.Columns[c].ShrinkH, attributes.ZoomH);
                for (int t = 0; t < obj.Columns[c].Tiles.Count; t++)
                {
                    var expected = obj.Columns[c].Tiles[t];
                    var tile = state.GetTile(placement.FirstSprite + c, t);
                    Assert.Equal(expected.Tile, tile.Tile);
                    Assert.Equal((expected.FlipH, expected.FlipV, expected.Anim), (tile.FlipH, tile.FlipV, tile.Anim));
                    Assert.Equal(p.Palettes.GetById(expected.PaletteId).Palette, state.GetPalette(tile.Palette));
                }
            }
        }

        Assert.Equal(compiled.ColumnCount, result.Placements.Sum(pl => pl.SpriteCount));
    }

    [Fact]
    public void Writes_palettes_fix_map_backdrop_and_registers()
    {
        var p = ExportSamples.Build();
        p.Fix.Source = FixSource.Bios;

        var state = VramBuilder.Build(p, p.Scenes[0].Id);

        Assert.Equal(ExportSamples.FixWords, state.GetPaletteWords(0, 0).ToArray());
        Assert.Equal(ExportSamples.PaletteA, state.GetPaletteWords(0, 1).ToArray());
        Assert.Equal(ExportSamples.FixWords, state.GetPaletteWords(0, 15).ToArray());
        Assert.Equal(ExportSamples.PaletteA, state.GetPaletteWords(0, 16).ToArray());
        Assert.Equal(ExportSamples.PaletteB, state.GetPaletteWords(0, 17).ToArray());
        Assert.Equal(ExportSamples.PaletteC, state.GetPaletteWords(0, 18).ToArray());
        Assert.All(state.GetPaletteWords(0, 19).ToArray(), w => Assert.Equal(0, w));
        Assert.Equal(new NeoColor(0x8421), state.Backdrop);

        Assert.Equal(0x0041, state.GetFixCell(0, 0).Raw);   // rows 0–1 are written too (preview)
        Assert.Equal(0x1020, state.GetFixCell(0, 2).Raw);
        Assert.Equal(0x2041, state.GetFixCell(3, 5).Raw);
        Assert.Equal(0xF0FF, state.GetFixCell(39, 31).Raw);
        Assert.Equal(0x0020, state.GetFixCell(10, 10).Raw);

        Assert.Equal(5, state.Registers.AutoAnimSpeed);
        Assert.True(state.Registers.AutoAnimDisabled);
        Assert.Equal(FixSource.Bios, state.Registers.FixedLayerSource);
        Assert.Equal(0, state.PaletteBank);
    }

    [Fact]
    public void Honours_first_sprite_bank_and_palette_base()
    {
        var p = ExportSamples.Build();
        p.Export.SpritePaletteBase = 32;

        var result = VramBuilder.BuildDetailed(SceneCompiler.Compile(p, p.Scenes[0]), new VramBuildOptions { FirstSprite = 10, PaletteBank = 1 });

        Assert.Equal(1, result.State.PaletteBank);
        Assert.Equal(10, result.Placements[0].FirstSprite);
        Assert.Equal(0xF002, result.State.Vram[VideoState.Scb3Base + 10]);
        Assert.Equal(32, result.State.GetTile(10, 0).Palette);
        Assert.Equal(ExportSamples.PaletteA, result.State.GetPaletteWords(1, 32).ToArray());
        Assert.All(result.State.GetPaletteWords(0, 32).ToArray(), w => Assert.Equal(0, w));
    }

    [Fact]
    public void Reports_what_does_not_fit_in_vram()
    {
        var p = ExportSamples.Build();
        var scene = p.Scenes[0];
        var tall = new SpriteColumn();
        for (int t = 0; t < 33; t++)
        {
            tall.Tiles.Add(new SpriteTileRef((uint)t, ExportSamples.BId));
        }

        scene.Objects[1].Columns[0] = tall;
        var many = new SpriteObject { Name = "many" };
        for (int c = 0; c < 450; c++)
        {
            many.Columns.Add(new SpriteColumn { Tiles = { new SpriteTileRef(1, ExportSamples.BId) } });
        }

        scene.Objects.Add(many);
        p.Export.SpritePaletteBase = 254;

        var result = VramBuilder.BuildDetailed(p, scene.Id);

        Assert.Equal(
            [VramBuilder.PaletteOverflowCode, VramBuilder.BackdropOverlapCode, VramBuilder.TileOverflowCode, VramBuilder.SpriteOverflowCode],
            result.Diagnostics.Select(d => d.Code));
        Assert.Equal(VideoState.Scb1SpriteCount - 4, result.Placements[2].SpriteCount);
        Assert.Equal(0x0021, result.State.Vram[VideoState.Scb3Base + 3] & 0x3F); // size field keeps 33
    }

    [Fact]
    public void Rejects_an_invalid_first_sprite()
    {
        var p = ExportSamples.Build();
        var compiled = SceneCompiler.Compile(p, p.Scenes[0]);
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => VramBuilder.BuildDetailed(compiled, new VramBuildOptions { FirstSprite = 448 }));
    }

    [Fact]
    public void Unused_sprite_0_is_parked_off_screen()
    {
        // The LSPC draws sprite 0 on every scanline, even with size 0: with an opaque tile 0 (common in real ROMs),
        // a sprite 0 left at X = 0 shows a column on the left of the screen.
        var p = ExportSamples.Build();
        var opaque = new byte[16 * 256];
        Array.Fill(opaque, (byte)7);
        var tiles = RenderKit.SpriteTiles(opaque);

        var state = VramBuilder.Build(p, p.Scenes[0].Id);
        var frame = RenderKit.Render(state, tiles);

        Assert.DoesNotContain((ushort)0, frame.OwnerSprite);

        state.Vram[VideoState.Scb4Base] = 0; // control: not parked, sprite 0 shows up
        frame = RenderKit.Render(state, tiles);
        Assert.Contains((ushort)0, frame.OwnerSprite);
    }

    [Fact]
    public void Sprite_0_is_not_parked_when_the_scene_starts_on_it()
    {
        var p = ExportSamples.Build();

        var result = VramBuilder.BuildDetailed(p, p.Scenes[0].Id, options: new VramBuildOptions { FirstSprite = 0 });

        Assert.Equal(0x6000, result.State.Vram[VideoState.Scb4Base]);
    }
}
