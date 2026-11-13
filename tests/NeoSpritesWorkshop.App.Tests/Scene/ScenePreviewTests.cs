using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>The rendering pipeline of the scene editor (VramBuilder + LspcRenderer, incremental drag patch).</summary>
public sealed class ScenePreviewTests
{
    private static (NeoProject Project, Scene Scene) CreateProject(params SpriteObject[] objects)
    {
        var project = NeoProject.CreateNew(SceneTestKit.Game);
        project.Palettes.Add(SceneTestKit.MakePalette(1));
        project.Palettes.Add(SceneTestKit.MakePalette(2));
        project.Palettes.Add(SceneTestKit.MakePalette(3));
        var scene = project.Scenes[0];
        scene.Objects.AddRange(objects);
        return (project, scene);
    }

    private static ScenePreview Render(NeoProject project, Scene scene)
    {
        var preview = new ScenePreview { Roms = SceneTestKit.OpaqueRomSet };
        preview.Rebuild(project, scene);
        preview.Render();
        return preview;
    }

    [Fact]
    public void ParkedSprite0IsNotDrawnOnTheFullPlane()
    {
        var (project, scene) = CreateProject(SceneTestKit.MakeObject(16, 16));
        var preview = Render(project, scene);

        // Control: without the filter, the parked sprite 0 (X = 380, tile 0 opaque) shows on the full plane.
        var frame = FrameBuffer.Create(RenderArea.FullPlane);
        new LspcRenderer().Render(preview.Build!.State, SceneTestKit.OpaqueRomSet, RenderOptions.Default with { Area = RenderArea.FullPlane }, frame);
        Assert.Equal(VramBuilder.ParkedSprite0Scb4, preview.Build.State.Vram[VideoState.Scb4Base]);
        Assert.Contains((ushort)0, frame.OwnerSprite); // SCB2 = 0: one pixel wide at X = 380

        // The preview never draws sprite 0, anywhere.
        Assert.DoesNotContain(preview.Frame.OwnerSprite, owner => owner == 0);
        Assert.False(preview.DrawnSprites.Contains(0));
        Assert.Same(scene.Objects[0], preview.GetObjectAt(20, 20));
    }

    [Fact]
    public void HiddenObjectsKeepTheirSpritesButAreNotDrawn()
    {
        var a = SceneTestKit.MakeObject(16, 16, name: "A");
        var b = SceneTestKit.MakeObject(64, 16, name: "B");
        b.Hidden = true;
        var (project, scene) = CreateProject(a, b);
        var preview = Render(project, scene);

        Assert.Equal(2, preview.GetPlacement(b)!.FirstSprite); // b still uses its sprite (same numbering as the export)
        Assert.Same(a, preview.GetObjectAt(20, 20));
        Assert.Null(preview.GetObjectAt(68, 20));
        Assert.False(preview.DrawnSprites.Contains(2));
    }

    [Fact]
    public void TheDragPatchGivesTheSamePictureAsARebuildAndCanBeUndone()
    {
        var moved = SceneTestKit.MakeObject(40, 30, columns: 3, tiles: 2, name: "moved");
        moved.Columns[1].ShrinkH = 7;
        moved.ShrinkV = 200;
        var (project, scene) = CreateProject(SceneTestKit.MakeObject(16, 16, columns: 2, tiles: 3), moved, SceneTestKit.MakeObject(90, 50));
        var preview = Render(project, scene);
        var original = preview.Frame.Image.Pixels.ToArray();

        preview.ApplyOffset([moved], 37, -21);
        preview.Render();
        var patched = preview.Frame.Image.Pixels.ToArray();
        var patchedOwners = preview.Frame.OwnerSprite.ToArray();

        moved.X += 37;
        moved.Y -= 21;
        var reference = Render(project, scene);
        Assert.Equal(reference.Frame.Image.Pixels, patched);
        Assert.Equal(reference.Frame.OwnerSprite, patchedOwners);
        Assert.NotEqual(original, patched);

        moved.X -= 37;
        moved.Y += 21;
        preview.ApplyOffset([moved], 0, 0);
        preview.Render();
        Assert.Equal(original, preview.Frame.Image.Pixels);
    }

    [Fact]
    public void BoundsFollowTheZoomsTheSizeAndTheHardwareWrapAround()
    {
        var obj = SceneTestKit.MakeObject(500, 10, columns: 3, tiles: 4);
        obj.Columns[0].ShrinkH = 15;
        obj.Columns[1].ShrinkH = 7;
        obj.Columns[2].ShrinkH = 0;
        // Past the right edge of the plane, the columns wrap to x = 0: X 500 is shown as -12.
        Assert.Equal(new PixelRect(-12, 10, 16 + 8 + 1, 64), ScenePreview.GetBounds(obj));
        Assert.Equal(-1, ScenePreview.GetBounds(SceneTestKit.MakeObject(511, 0, columns: 21)).X);
        Assert.Equal(480, ScenePreview.GetBounds(SceneTestKit.MakeObject(480, 0, columns: 2)).X);

        obj.Size = 32;
        Assert.Equal(512, ScenePreview.GetBounds(obj).Height);
        obj.Size = null;

        // X wraps at 512; Y is normalized to −15…496 like the hardware (SCB3 field).
        Assert.Equal(new PixelRect(4, -10, 25, 64), ScenePreview.GetBounds(obj, dx: 16, dy: -20));
        Assert.Equal(-15, ScenePreview.GetBounds(SceneTestKit.MakeObject(0, -15)).Y);
        Assert.Equal(496, ScenePreview.GetBounds(SceneTestKit.MakeObject(0, -16)).Y);
    }

    [Theory]
    [InlineData(0, 0, 0, 2)]
    [InlineData(319, 239, 39, 31)]
    [InlineData(8, 500, 1, 0)]
    [InlineData(8, 511, 1, 1)]
    public void FixCellsAreMappedLikeTheFullPlaneRender(int x, int y, int column, int row) =>
        Assert.Equal((column, row), ScenePreview.GetFixCell(x, y));

    [Theory]
    [InlineData(320, 0)]
    [InlineData(0, 240)]
    [InlineData(0, 495)]
    public void PixelsOutsideTheFixLayerHaveNoCell(int x, int y) => Assert.Null(ScenePreview.GetFixCell(x, y));

    [Fact]
    public void AFixCellUnderAPixelIsTheCellDrawnThere()
    {
        // A fix tile with opaque pixels at cell (5, 10): the full-plane render covers the pixels mapped to it.
        var fixRom = new byte[0x20000];
        new Random(3).NextBytes(fixRom);
        var fix = NeoGeo.Core.Rom.FixTileSet.FromRom(fixRom);
        var roms = new NeoGeo.Core.Rom.RomSet(SceneTestKit.Game, SceneTestKit.OpaqueTiles, fix, fix, NeoGeo.Core.Rom.ZoomRom.Default);
        var (project, scene) = CreateProject();
        project.Fix.Fill(FixLayer.MakeCell(0x20, 0));
        project.Fix[5, 10] = FixLayer.MakeCell(0x41, 0);
        var preview = new ScenePreview { Roms = roms };
        preview.Rebuild(project, scene);
        preview.Render();

        var hits = 0;
        for (var y = 0; y < 512; y++)
        {
            for (var x = 0; x < 320; x++)
            {
                if (preview.IsFixPixel(x, y) && ScenePreview.GetFixCell(x, y) == (5, 10))
                {
                    hits++;
                }
            }
        }

        Assert.InRange(hits, 1, 64);
        Assert.Contains(Enumerable.Range(40, 8), x => Enumerable.Range(64, 8).Any(y => preview.IsFixPixel(x, y)));
    }

    [Fact]
    public void ASceneThatCannotBeCompiledShowsAnEmptyPlaneAndTheReason()
    {
        var (project, scene) = CreateProject(SceneTestKit.MakeObject(16, 16, paletteId: 99));
        var preview = Render(project, scene);

        Assert.Null(preview.Build);
        Assert.Contains("99", preview.Error);
        Assert.DoesNotContain(preview.Frame.Image.Pixels, p => p != 0);
        Assert.Null(preview.GetObjectAt(20, 20));
    }

    [Fact]
    public void ASteadyDragRenderDoesNotAllocate()
    {
        var objects = Enumerable.Range(0, 40).Select(i => SceneTestKit.MakeObject((i * 12) % 300, (i * 7) % 200, columns: 3, tiles: 4)).ToArray();
        var (project, scene) = CreateProject(objects);
        var preview = Render(project, scene);
        var moving = objects.Take(10).ToList();
        preview.ApplyOffset(moving, 1, 1);
        preview.Render(); // warm-up

        // Nothing per frame. Tiered JIT work (call counting, tier-1 promotion, OSR) can allocate a few KB
        // on this thread during one batch, so a batch may be retried: a real per-frame allocation fails every batch.
        long allocated = 0;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 30; i++)
            {
                preview.ApplyOffset(moving, i, -i);
                preview.Render();
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated < 1024)
            {
                break;
            }
        }

        Assert.True(allocated < 1024, $"{allocated} B allocated over 30 frames.");
    }
}
