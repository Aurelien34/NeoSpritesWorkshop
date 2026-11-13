using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.Core.Tests.Project;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Export;

/// <summary>The "freeze the auto-animation" export option (T24).</summary>
public class AutoAnimationFreezerTests
{
    private static readonly AsmWriterOptions Lf = new() { NewLine = "\n" };

    [Theory]
    [InlineData(0x12340u, AutoAnim.ThreeBit, 0, 0x12340u)]
    [InlineData(0x12345u, AutoAnim.ThreeBit, 3, 0x12343u)]
    [InlineData(0x12347u, AutoAnim.ThreeBit, 12, 0x12344u)] // counter masked to 0–7
    [InlineData(0x1234Fu, AutoAnim.TwoBit, 6, 0x1234Eu)]    // 2 bits only
    [InlineData(0x12345u, AutoAnim.None, 3, 0x12345u)]
    public void A_tile_is_replaced_by_the_tile_of_the_frame_without_animation(uint tile, AutoAnim anim, int frame, uint expected)
    {
        var source = new SpriteTileRef(tile, 4, FlipH: true, FlipV: false, anim);

        var frozen = AutoAnimationFreezer.Freeze(source, frame);

        Assert.Equal(new SpriteTileRef(expected, 4, true, false, AutoAnim.None), frozen);
    }

    [Fact]
    public void Freezing_a_scene_copies_it_and_leaves_the_source_unchanged()
    {
        var scene = AnimatedScene();
        var before = ProjectSerializer.Serialize(WithScene(scene));

        var frozen = AutoAnimationFreezer.Freeze(scene, 5);

        Assert.Equal(before, ProjectSerializer.Serialize(WithScene(scene)));
        Assert.NotSame(scene, frozen);
        Assert.Equal(scene.Id, frozen.Id);
        Assert.Equal(scene.Name, frozen.Name);
        Assert.Equal(scene.Objects.Select(o => o.Id), frozen.Objects.Select(o => o.Id));
        var tiles = frozen.Objects[0].Columns[0].Tiles;
        Assert.Equal([0x105u, 0x201u, 0x300u], tiles.Select(t => t.Tile));
        Assert.All(tiles, t => Assert.Equal(AutoAnim.None, t.Anim));
        Assert.False(AutoAnimationFreezer.HasAnimatedTiles(frozen));
        Assert.True(AutoAnimationFreezer.HasAnimatedTiles(scene));
    }

    [Fact]
    public void With_the_auto_animation_disabled_only_the_bits_are_cleared()
    {
        var scene = AnimatedScene();
        scene.AutoAnimEnabled = false;

        var frozen = AutoAnimationFreezer.Freeze(scene, 5);

        Assert.Equal([0x100u, 0x203u, 0x300u], frozen.Objects[0].Columns[0].Tiles.Select(t => t.Tile));
        Assert.All(frozen.Objects[0].Columns[0].Tiles, t => Assert.Equal(AutoAnim.None, t.Anim));
    }

    [Fact]
    public void The_exported_scb1_is_that_of_the_frozen_tiles()
    {
        var project = WithScene(AnimatedScene());
        var scene = project.Scenes[0];

        var frozen = AsmExporter.Export(project, AutoAnimationFreezer.Freeze(scene, 5), options: Lf);
        var manual = WithScene(AnimatedScene());
        foreach (var column in manual.Scenes[0].Objects[0].Columns)
        {
            for (var i = 0; i < column.Tiles.Count; i++)
            {
                column.Tiles[i] = column.Tiles[i] with { Tile = AutoAnimationFreezer.Freeze(column.Tiles[i], 5).Tile, Anim = AutoAnim.None };
            }
        }

        Assert.Equal(AsmExporter.Export(manual, manual.Scenes[0].Id, options: Lf), frozen);
        Assert.NotEqual(AsmExporter.Export(project, scene.Id, options: Lf), frozen);
    }

    [Fact]
    public void Export_of_a_scene_object_equals_export_by_id()
    {
        var p = ExportSamples.Build();

        Assert.Equal(AsmExporter.Export(p, p.Scenes[0].Id), AsmExporter.Export(p, p.Scenes[0]));
    }

    [RequiresLegacyDataFact]
    public void Legacy_examples_without_animation_are_unchanged_and_back_shmup_is_animated()
    {
        var serializer = DefaultProjectSerializer.Create();
        foreach (var path in Directory.GetFiles(TestEnvironment.LegacyDataDir!, "*.ngp"))
        {
            var project = serializer.Load(path).Project;
            var scene = project.Scenes[0];
            var normal = AsmExporter.Export(project, scene.Id, options: Lf);
            var frozen = AsmExporter.Export(project, AutoAnimationFreezer.Freeze(scene, 0), options: Lf);
            if (AutoAnimationFreezer.HasAnimatedTiles(scene))
            {
                Assert.NotEqual(normal, frozen);
            }
            else
            {
                Assert.Equal(normal, frozen);
            }

            if (Path.GetFileNameWithoutExtension(path) == "back_shmup")
            {
                Assert.True(AutoAnimationFreezer.HasAnimatedTiles(scene));
                Assert.Contains(scene.Objects.SelectMany(o => o.Columns).SelectMany(c => c.Tiles), t => t.Anim == AutoAnim.ThreeBit);
            }
        }
    }

    private static Scene AnimatedScene()
    {
        var scene = new Scene { Name = "anim" };
        var obj = new SpriteObject { X = 10, Y = 20 };
        var column = new SpriteColumn();
        column.Tiles.Add(new SpriteTileRef(0x100, ExportSamples.AId, Anim: AutoAnim.ThreeBit));
        column.Tiles.Add(new SpriteTileRef(0x203, ExportSamples.AId, Anim: AutoAnim.TwoBit));
        column.Tiles.Add(new SpriteTileRef(0x300, ExportSamples.AId));
        obj.Columns.Add(column);
        scene.Objects.Add(obj);
        return scene;
    }

    private static NeoProject WithScene(Scene scene)
    {
        var project = ExportSamples.Build();
        project.Scenes.Clear();
        project.Scenes.Add(scene);
        return project;
    }
}
