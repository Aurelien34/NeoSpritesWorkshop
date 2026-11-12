using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Capture;

namespace NeoSpritesWorkshop.App.Tests.Captures;

public sealed class CaptureImportTests
{
    private static (NeoProject Project, UndoStack Undo, CaptureObjectsPayload Payload) Setup(params int[] firstSprites)
    {
        var project = NeoProject.CreateNew(CaptureTestKit.Game);
        var state = CaptureTestKit.CreateState();
        var objects = ObjectExtractor.Extract(state).Where(o => firstSprites.Contains(o.FirstSprite)).ToList();
        return (project, new UndoStack(project), new CaptureObjectsPayload("cap", state, objects));
    }

    [Fact]
    public void AddsObjectsAndTheirPalettesAsOneUndoStep()
    {
        var (project, undo, payload) = Setup(1, 5);
        var scene = project.Scenes[0];
        var initialPalettes = project.Palettes.Select(p => p.Id).ToList();

        var command = payload.CreateImportCommand(scene, dx: 10, dy: -4);
        undo.Execute(command);

        Assert.Equal(2, scene.Objects.Count);
        Assert.Equal(initialPalettes.Count + 2, project.Palettes.Count); // palettes 1 and 2 of the capture
        Assert.Equal(2, command.AddedPaletteIds.Count);
        var obj = scene.Objects[0];
        Assert.Equal("obj_1", obj.Name);
        Assert.Equal(new SpriteSource("cap", 1), obj.Source);
        Assert.Equal(16 + 10, obj.X);
        Assert.Equal(2, obj.Columns.Count);
        Assert.All(obj.Columns.SelectMany(c => c.Tiles), t => Assert.True(project.Palettes.Contains(t.PaletteId)));
        Assert.Equal(AutoAnim.ThreeBit, obj.Columns[0].Tiles[1].Anim);
        Assert.Equal(1, undo.UndoCount);

        undo.Undo();
        Assert.Empty(scene.Objects);
        Assert.Equal(initialPalettes, project.Palettes.Select(p => p.Id));

        undo.Redo();
        Assert.Same(obj, scene.Objects[0]);
        Assert.Equal(initialPalettes.Concat(command.AddedPaletteIds), project.Palettes.Select(p => p.Id));
    }

    [Fact]
    public void ReusesAnEqualPaletteOfTheProject()
    {
        var (project, undo, payload) = Setup(5);
        var existing = new Palette(payload.State.GetPaletteWords(2));
        var id = project.Palettes.Add(existing, "mine");
        var count = project.Palettes.Count;

        var command = payload.CreateImportCommand(project.Scenes[0]);
        undo.Execute(command);

        Assert.Empty(command.AddedPaletteIds);
        Assert.Equal(count, project.Palettes.Count);
        Assert.Equal(id, project.Scenes[0].Objects[0].Columns[0].Tiles[0].PaletteId);
    }

    [Fact]
    public void RemapsPaletteIdsWhenTheTableHadDeletedIds()
    {
        var (project, undo, payload) = Setup(10);
        var removed = project.Palettes.Add(Palette.Black);
        project.Palettes.Remove(removed);

        var command = payload.CreateImportCommand(project.Scenes[0]);
        undo.Execute(command);

        var paletteId = project.Scenes[0].Objects[0].Columns[0].Tiles[0].PaletteId;
        Assert.Equal(command.AddedPaletteIds[0], paletteId);
        Assert.True(project.Palettes.Contains(paletteId));
    }

    [Fact]
    public void PayloadBoundsCoverTheObjects()
    {
        var (_, _, payload) = Setup(1, 5);

        Assert.Equal(new PixelRect(16, 16, 116 - 16, 48 + 16 - 16), payload.Bounds);
    }

    [Fact]
    public void CopyFixLayerReplacesCellsAndSourceAndUndoes()
    {
        var project = NeoProject.CreateNew(CaptureTestKit.Game);
        var undo = new UndoStack(project);
        var before = project.Fix.Cells.ToArray();
        var snapshot = FixLayerImporter.FromVideoState(CaptureTestKit.CreateState());

        undo.Execute(new ImportFixLayerCommand(snapshot));

        Assert.Equal(FixLayer.MakeCell(0x41, 1), project.Fix[2, 3]);
        Assert.Equal(FixLayer.MakeCell(0x42, 2), project.Fix[3, 3]);
        undo.Undo();
        Assert.Equal(before, project.Fix.Cells.ToArray());
    }

    [Fact]
    public void CopyFixPalettesPointsTheSlotsToProjectPalettes()
    {
        var project = NeoProject.CreateNew(CaptureTestKit.Game);
        var undo = new UndoStack(project);
        var palettes = FixLayerImporter.FromVideoState(CaptureTestKit.CreateState()).Palettes;
        var reused = project.Palettes.Add(palettes[3]);
        var count = project.Palettes.Count;
        var slots = project.Fix.PaletteIds.ToArray();

        var command = new ImportFixPalettesCommand(palettes);
        undo.Execute(command);

        Assert.Equal(15, command.AddedPaletteIds.Count);
        Assert.Equal(reused, project.Fix.GetPaletteId(3));
        for (var slot = 0; slot < 16; slot++)
        {
            Assert.Equal(palettes[slot], project.Palettes.GetById(project.Fix.GetPaletteId(slot)).Palette);
        }

        undo.Undo();
        Assert.Equal(count, project.Palettes.Count);
        Assert.Equal(slots, project.Fix.PaletteIds.ToArray());

        undo.Redo();
        Assert.Equal(count + 15, project.Palettes.Count);
    }

    [Fact]
    public void SceneTargetIsTheFirstSceneWithoutSceneDocument()
    {
        var documents = new NeoSpritesWorkshop.App.Services.Shell.DocumentService(Microsoft.Extensions.Logging.Abstractions.NullLogger<NeoSpritesWorkshop.App.Services.Shell.DocumentService>.Instance);
        var target = new CaptureSceneTarget(documents);
        var project = NeoProject.CreateNew(CaptureTestKit.Game);

        Assert.Same(project.Scenes[0], target.GetTargetScene(project));
        Assert.Null(target.GetTargetScene(new NeoProject(CaptureTestKit.Game)));
    }
}
