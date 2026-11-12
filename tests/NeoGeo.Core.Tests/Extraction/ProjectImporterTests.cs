using NeoGeo.Core.Export;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Extraction;

public class ProjectImporterTests
{
    private static ushort[] PaletteWords(VideoState s, int index) => s.GetPaletteWords(index).ToArray();

    [Fact]
    public void Objects_get_position_zoom_columns_tiles_and_names()
    {
        var s = RenderKit.NewState();
        RenderKit.SetSprite(s, 4, 30, 40, 2, zoomV: 200);
        RenderKit.SetSprite(s, 5, 0, 0, 2, zoomH: 9, sticky: true);
        RenderKit.SetTile(s, 4, 0, 0x12345, 16, flipH: true);
        RenderKit.SetTile(s, 4, 1, 7, 17, flipV: true);
        RenderKit.SetTile(s, 5, 0, 8, 16, anim: AutoAnim.ThreeBit);
        RenderKit.SetTile(s, 5, 1, 9, 16, anim: AutoAnim.TwoBit);
        var project = NeoProject.CreateNew();

        var objects = ProjectImporter.ToSpriteObjects(s, ObjectExtractor.Extract(s), project.Palettes, new ObjectImportOptions { CaptureName = "cap1" });

        var obj = Assert.Single(objects);
        Assert.Equal("obj_4", obj.Name);
        Assert.Equal(new SpriteSource("cap1", 4), obj.Source);
        Assert.Equal(30, obj.X);
        Assert.Equal(40, obj.Y);
        Assert.Equal(200, obj.ShrinkV);
        Assert.Equal(2, obj.Columns.Count);
        Assert.Equal(15, obj.Columns[0].ShrinkH);
        Assert.Equal(9, obj.Columns[1].ShrinkH);

        // D11: zoom 200 makes the hardware read tile 2 of a size-2 sprite; it is imported and the size kept.
        Assert.Equal(2, obj.Size);
        int p16 = project.Palettes[1].Id;
        int p17 = project.Palettes[2].Id;
        int p0 = project.Palettes[3].Id;
        Assert.Equal(PaletteWords(s, 16), project.Palettes.GetById(p16).Palette.RawColors.ToArray());
        Assert.Equal(
            [new SpriteTileRef(0x12345, p16, FlipH: true), new SpriteTileRef(7, p17, FlipV: true), new SpriteTileRef(0, p0)],
            obj.Columns[0].Tiles);
        Assert.Equal(
            [new SpriteTileRef(8, p16, Anim: AutoAnim.ThreeBit), new SpriteTileRef(9, p16, Anim: AutoAnim.TwoBit), new SpriteTileRef(0, p0)],
            obj.Columns[1].Tiles);
        Assert.DoesNotContain(ProjectValidator.Validate(project), d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public void Palettes_are_deduplicated_by_value()
    {
        var s = RenderKit.NewState();
        s.SetPaletteWords(0, 20, s.GetPaletteWords(16));      // palette 20 = palette 16
        s.SetPaletteWords(0, 21, Palette.Black.RawColors);   // palette 21 = black, already in the project
        RenderKit.SetSprite(s, 1, 10, 10, 3);
        RenderKit.SetTile(s, 1, 0, 1, 16);
        RenderKit.SetTile(s, 1, 1, 1, 20);
        RenderKit.SetTile(s, 1, 2, 1, 21);
        RenderKit.SetSprite(s, 2, 100, 10, 1);
        RenderKit.SetTile(s, 2, 0, 1, 16);
        var project = NeoProject.CreateNew();

        var objects = ProjectImporter.ToSpriteObjects(s, ObjectExtractor.Extract(s), project.Palettes);
        Assert.Equal(2, project.Palettes.Count);
        var ids = objects.SelectMany(o => o.Columns[0].Tiles).Select(t => t.PaletteId).ToArray();
        Assert.Equal(ids[0], ids[1]);
        Assert.Equal(0, ids[2]);
        Assert.Equal(ids[0], ids[3]);

        // A second import reuses the same entries.
        ProjectImporter.ToSpriteObjects(s, ObjectExtractor.Extract(s), project.Palettes);
        Assert.Equal(2, project.Palettes.Count);
    }

    [Fact]
    public void Auto_animation_is_kept_or_frozen()
    {
        var s = RenderKit.NewState();
        s.Registers.AutoAnimCounter = 5;
        RenderKit.SetSprite(s, 1, 10, 10, 2);
        RenderKit.SetTile(s, 1, 0, 0x13, 16, anim: AutoAnim.ThreeBit);
        RenderKit.SetTile(s, 1, 1, 0x20, 16, anim: AutoAnim.TwoBit);
        var objects = ObjectExtractor.Extract(s);
        var palettes = NeoProject.CreateNew().Palettes;

        var kept = ProjectImporter.ToSpriteObjects(s, objects, palettes)[0].Columns[0].Tiles;
        Assert.Equal((0x13u, AutoAnim.ThreeBit), (kept[0].Tile, kept[0].Anim));

        var frozen = ProjectImporter.ToSpriteObjects(s, objects, palettes, new ObjectImportOptions { FreezeAutoAnimation = true })[0].Columns[0].Tiles;
        Assert.Equal((0x15u, AutoAnim.None), (frozen[0].Tile, frozen[0].Anim));
        Assert.Equal((0x21u, AutoAnim.None), (frozen[1].Tile, frozen[1].Anim));

        var atFrame2 = ProjectImporter.ToSpriteObjects(s, objects, palettes, new ObjectImportOptions { FreezeAutoAnimation = true, AutoAnimFrame = 2 })[0].Columns[0].Tiles;
        Assert.Equal(0x12u, atFrame2[0].Tile);

        s.Registers.AutoAnimDisabled = true;
        var disabled = ProjectImporter.ToSpriteObjects(s, objects, palettes, new ObjectImportOptions { FreezeAutoAnimation = true })[0].Columns[0].Tiles;
        Assert.Equal((0x13u, AutoAnim.None), (disabled[0].Tile, disabled[0].Anim));
    }

    [Fact]
    public void Unrepresentable_objects_produce_diagnostics()
    {
        var s = RenderKit.NewState();
        RenderKit.SetSprite(s, 1, 10, 10, 40);                 // size 33+: 32 tiles
        RenderKit.SetSprite(s, 2, 50, 10, 8, zoomV: 127);      // reads tiles 8-15
        RenderKit.SetSprite(s, 3, 90, 10, 0);                  // size 0
        var objects = ObjectExtractor.Extract(s, ExtractionOptions.Default with { IgnoreZeroHeight = false, SpriteCount = 4 });
        var diagnostics = new List<ProjectDiagnostic>();

        var result = ProjectImporter.ToSpriteObjects(s, objects, NeoProject.CreateNew().Palettes, null, diagnostics);

        Assert.Equal(["obj_1", "obj_2"], result.Select(o => o.Name));
        Assert.Equal(32, result[0].Columns[0].Tiles.Count);
        Assert.Null(result[0].Size);
        Assert.Equal(
            [ProjectImporter.ZeroHeightSkippedCode, ProjectImporter.SizeTruncatedCode, ProjectImporter.ZeroHeightSkippedCode],
            diagnostics.Select(d => d.Code));
    }

    [Fact]
    public void Tiles_read_beyond_the_size_are_imported_with_the_hardware_size()
    {
        var s = RenderKit.NewState();
        RenderKit.SetSprite(s, 1, 10, 10, 8, zoomV: 127);      // reads tiles 0-15
        RenderKit.SetSprite(s, 2, 0, 0, 8, zoomH: 7, sticky: true);
        for (int t = 0; t < 16; t++)
        {
            RenderKit.SetTile(s, 1, t, 100 + t, 16);
            RenderKit.SetTile(s, 2, t, 200 + t, 16);
        }

        RenderKit.SetSprite(s, 3, 90, 10, 8, zoomV: 255);      // no zoom: 8 tiles, no size
        RenderKit.SetSprite(s, 4, 150, 10, 20, zoomV: 150);    // tiles read fit in the size
        var diagnostics = new List<ProjectDiagnostic>();
        var project = NeoProject.CreateNew();

        var result = ProjectImporter.ToSpriteObjects(s, ObjectExtractor.Extract(s), project.Palettes, null, diagnostics);

        Assert.Empty(diagnostics);
        Assert.Equal(3, result.Count);
        Assert.Equal(8, result[0].Size);
        Assert.Equal(8, result[0].EffectiveSize);
        Assert.All(result[0].Columns, c => Assert.Equal(16, c.Tiles.Count));
        Assert.Equal(115u, result[0].Columns[0].Tiles[15].Tile);
        Assert.Equal(215u, result[0].Columns[1].Tiles[15].Tile);
        Assert.Null(result[1].Size);
        Assert.Equal(8, result[1].Columns[0].Tiles.Count);
        Assert.Null(result[2].Size);
        Assert.Equal(20, result[2].Columns[0].Tiles.Count);

        project.Scenes[0].Objects.AddRange(result);
        Assert.DoesNotContain(ProjectValidator.Validate(project), d => d.Severity != DiagnosticSeverity.Info);
    }

    [Fact]
    public void Extracted_objects_exported_to_vram_render_identically()
    {
        var tiles = RenderKit.SpriteTiles(RenderKit.RandomTilePixels(64, 11, opaque: false));
        var s = RenderKit.NewState();
        s.SetPaletteWords(0, 40, s.GetPaletteWords(16));

        // Sticky chain with horizontal zooms and flips.
        RenderKit.SetSprite(s, 3, 30, 40, 3);
        RenderKit.SetSprite(s, 4, 0, 0, 3, zoomH: 10, sticky: true);
        RenderKit.SetSprite(s, 5, 0, 0, 3, zoomH: 4, sticky: true);
        for (int sprite = 3; sprite <= 5; sprite++)
        {
            for (int t = 0; t < 3; t++)
            {
                RenderKit.SetTile(s, sprite, t, 1 + sprite + t, 16 + t, flipH: t == 1, flipV: sprite == 4);
            }
        }

        // Vertical zoom whose tiles fit in the size; palette 40 equals palette 16.
        RenderKit.SetSprite(s, 10, 200, 60, 16, zoomV: 100);
        for (int t = 0; t < 16; t++)
        {
            RenderKit.SetTile(s, 10, t, 20 + t, t % 2 == 0 ? 40 : 19);
        }

        // Chain wrapping around the right edge, with auto-animated tiles.
        RenderKit.SetSprite(s, 20, 500, 150, 2);
        RenderKit.SetSprite(s, 21, 0, 0, 2, sticky: true);
        RenderKit.SetTile(s, 20, 0, 40, 20, anim: AutoAnim.ThreeBit);
        RenderKit.SetTile(s, 20, 1, 50, 21, anim: AutoAnim.TwoBit);
        RenderKit.SetTile(s, 21, 0, 9, 22);
        RenderKit.SetTile(s, 21, 1, 10, 23);

        // D11: vertical zooms reading tiles beyond the size (size 8, zoom 127: tiles 0-15, with a sticky column;
        // size 12, zoom 200), and a size of 20 whose lines past 256 read inverted tiles within the size.
        RenderKit.SetSprite(s, 40, 20, 100, 8, zoomV: 127);
        RenderKit.SetSprite(s, 41, 0, 0, 8, zoomH: 12, sticky: true);
        RenderKit.SetSprite(s, 50, 250, 20, 20, zoomV: 150);
        RenderKit.SetSprite(s, 60, 150, 120, 12, zoomV: 200);
        for (int t = 0; t < 32; t++)
        {
            RenderKit.SetTile(s, 40, t, (t * 3) % 64, 16 + (t % 4), flipV: t == 9);
            RenderKit.SetTile(s, 41, t, (t * 5) % 64, 17, flipH: t == 12);
            RenderKit.SetTile(s, 50, t, (t * 7) % 64, 18 + (t % 2));
            RenderKit.SetTile(s, 60, t, (t * 11) % 64, 20, flipH: t == 14);
        }

        // Neighbours merged into one object.
        RenderKit.SetSprite(s, 30, 100, 180, 1);
        RenderKit.SetSprite(s, 33, 116, 180, 1);
        RenderKit.SetTile(s, 30, 0, 12, 24);
        RenderKit.SetTile(s, 33, 0, 13, 25);

        var project = NeoProject.CreateNew();
        var scene = project.Scenes[0];
        var objects = ObjectExtractor.Extract(s, ExtractionOptions.Default with { MergeNeighbours = true }, tiles);
        Assert.Equal(7, objects.Count);
        Assert.Equal(2, objects.Count(o => o.UsesTilesBeyondSize));
        scene.Objects.AddRange(ProjectImporter.ToSpriteObjects(s, objects, project.Palettes));
        Assert.Equal(2, scene.Objects.Count(o => o.Size is not null));
        var rebuilt = VramBuilder.Build(project, scene.Id);

        var options = RenderOptions.Default with { Layers = RenderLayers.Sprites, AutoAnimFrameOverride = 3 };
        var expected = RenderKit.Render(s, tiles, options);
        var actual = RenderKit.Render(rebuilt, tiles, options);
        Assert.Contains(expected.Image.Pixels, p => p != 0);
        Assert.Equal(expected.Image.Pixels, actual.Image.Pixels);
    }
}
