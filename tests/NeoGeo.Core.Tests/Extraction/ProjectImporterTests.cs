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
        int p16 = project.Palettes[1].Id;
        int p17 = project.Palettes[2].Id;
        Assert.Equal(PaletteWords(s, 16), project.Palettes.GetById(p16).Palette.RawColors.ToArray());
        Assert.Equal(
            [new SpriteTileRef(0x12345, p16, FlipH: true), new SpriteTileRef(7, p17, FlipV: true)],
            obj.Columns[0].Tiles);
        Assert.Equal(
            [new SpriteTileRef(8, p16, Anim: AutoAnim.ThreeBit), new SpriteTileRef(9, p16, Anim: AutoAnim.TwoBit)],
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
        Assert.Equal(8, result[1].Columns[0].Tiles.Count);
        Assert.Equal(
            [ProjectImporter.ZeroHeightSkippedCode, ProjectImporter.SizeTruncatedCode, ProjectImporter.TilesBeyondSizeCode, ProjectImporter.ZeroHeightSkippedCode],
            diagnostics.Select(d => d.Code));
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

        // Neighbours merged into one object.
        RenderKit.SetSprite(s, 30, 100, 180, 1);
        RenderKit.SetSprite(s, 33, 116, 180, 1);
        RenderKit.SetTile(s, 30, 0, 12, 24);
        RenderKit.SetTile(s, 33, 0, 13, 25);

        var project = NeoProject.CreateNew();
        var scene = project.Scenes[0];
        var objects = ObjectExtractor.Extract(s, ExtractionOptions.Default with { MergeNeighbours = true }, tiles);
        Assert.Equal(4, objects.Count);
        scene.Objects.AddRange(ProjectImporter.ToSpriteObjects(s, objects, project.Palettes));
        var rebuilt = VramBuilder.Build(project, scene.Id);

        var options = RenderOptions.Default with { Layers = RenderLayers.Sprites, AutoAnimFrameOverride = 3 };
        var expected = RenderKit.Render(s, tiles, options);
        var actual = RenderKit.Render(rebuilt, tiles, options);
        Assert.Contains(expected.Image.Pixels, p => p != 0);
        Assert.Equal(expected.Image.Pixels, actual.Image.Pixels);
    }
}
