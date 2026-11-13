using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Tests.Palettes;

public sealed class PalettesPanelViewModelTests
{
    /// <summary>New project with palettes 1–3 (SceneTestKit) and the 4 default objects (A: 1, B and C: 2, D: 3).</summary>
    private static (IProjectSession Session, NeoProject Project) NewProject(ShellTestHost host, bool objects = true)
    {
        var scene = SceneTestKit.NewProject(host);
        var session = host.Services.GetRequiredService<IProjectSession>();
        if (objects)
        {
            session.UndoStack.Execute(new AddObjectsCommand(scene, SceneTestKit.DefaultObjects()));
        }

        return (session, session.Project!);
    }

    private static string Export(NeoProject project) => AsmExporter.Export(project, project.Scenes[0].Id);

    private static string Word(ushort raw) => "$" + raw.ToString("x4", System.Globalization.CultureInfo.InvariantCulture);

    [AvaloniaFact]
    public void ThePanelListsTheFixSlotsAndTheSpritePalettesWithTheirUsage()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        Assert.False(panel.HasProject);
        Assert.Equal(ToolPanelPlacement.Bottom, panel.Placement);
        Assert.Equal(10, panel.Order);
        Assert.Contains(host.Services.GetServices<IToolPanel>(), p => ReferenceEquals(p, panel));

        var (_, project) = NewProject(host);
        Assert.True(panel.HasProject);
        Assert.Equal(16, panel.FixPalettes.Count);
        Assert.All(panel.FixPalettes, (item, slot) => Assert.Equal(slot, item.FixSlot));

        // Palette 0 is used only by the fix slots: not in the sprite section.
        Assert.Equal([1, 2, 3], panel.SpritePalettes.Select(p => p.PaletteId));
        Assert.Equal(new PaletteUsage(4, 1, 0), panel.SpritePalettes[0].Usage);
        Assert.Equal(new PaletteUsage(2, 2, 0), panel.SpritePalettes[1].Usage);
        Assert.Equal(new PaletteUsage(2, 1, 0), panel.SpritePalettes[2].Usage);
        Assert.Equal(new PaletteUsage(0, 0, 16), panel.FixPalettes[0].Usage);
        Assert.Equal(project.Palettes.GetById(2).Palette, panel.SpritePalettes[1].Palette);
        Assert.Equal(project.Palettes.Count, panel.PaletteCount);
        Assert.Equal(0, panel.DuplicateCount);
        Assert.Equal(0, panel.UnusedCount);
        Assert.NotEmpty(panel.UsedColors);
    }

    [AvaloniaFact]
    public void EditingAColorChangesTheProjectAndTheExportedWordAndIsUndoable()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host);
        var before = SceneTestKit.Snapshot(project);

        panel.SelectCommand.Execute(panel.SpritePalettes[1]);
        panel.SelectedColorIndex = 5;
        Assert.True(panel.Picker.IsEditable);
        Assert.Equal(project.Palettes.GetById(2).Palette[5], panel.Picker.Color);

        // Dark bit and a low bit set: the exact word must reach the generated code.
        panel.Picker.HexText = "$C123";
        panel.Picker.CommitHexCommand.Execute(null);
        Assert.Equal(new NeoColor(0xC123), project.Palettes.GetById(2).Palette[5]);
        Assert.Equal(new NeoColor(0xC123), panel.SpritePalettes[1].Colors[5].Color);
        Assert.Contains(Word(0xC123), Export(project));

        Assert.True(session.UndoStack.Undo());
        Assert.Equal(before, SceneTestKit.Snapshot(project));
        Assert.Equal(project.Palettes.GetById(2).Palette[5], panel.Picker.Color);
        Assert.True(session.UndoStack.Redo());
        Assert.Equal(new NeoColor(0xC123), panel.Picker.Color);
    }

    [AvaloniaFact]
    public void ASliderGestureIsOneUndoStep()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host);
        var before = SceneTestKit.Snapshot(project);

        panel.SelectCommand.Execute(panel.SpritePalettes[0]);
        panel.SelectedColorIndex = 3;
        for (var r = 0; r < 32; r++)
        {
            panel.Picker.Red = r;
        }

        Assert.Equal(31, project.Palettes.GetById(1).Palette[3].R5);
        Assert.True(session.UndoStack.Undo());
        Assert.Equal(before, SceneTestKit.Snapshot(project));

        // Another color: a new gesture.
        Assert.True(session.UndoStack.Redo());
        var afterFirst = SceneTestKit.Snapshot(project);
        panel.SelectedColorIndex = 4;
        panel.Picker.Blue = (panel.Picker.Blue + 1) % 32;
        Assert.True(session.UndoStack.Undo());
        Assert.Equal(afterFirst, SceneTestKit.Snapshot(project));
    }

    [AvaloniaFact]
    public void EditingASharedFixPaletteOnlyChangesItsSlot()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host);
        var before = SceneTestKit.Snapshot(project);
        var count = project.Palettes.Count;

        // All 16 slots start on palette 0.
        panel.SelectCommand.Execute(panel.FixPalettes[3]);
        panel.SelectedColorIndex = 1;
        panel.Picker.SetColor(new NeoColor(0x8F0F));

        Assert.Equal(count + 1, project.Palettes.Count);
        var id = project.Fix.GetPaletteId(3);
        Assert.NotEqual(0, id);
        Assert.Equal(new NeoColor(0x8F0F), project.Palettes.GetById(id).Palette[1]);
        Assert.All(Enumerable.Range(0, 16).Where(s => s != 3), s => Assert.Equal(0, project.Fix.GetPaletteId(s)));
        Assert.Equal(Palette.Black, project.Palettes.GetById(0).Palette);
        Assert.Equal(id, panel.FixPalettes[3].PaletteId);
        Assert.Same(panel.FixPalettes[3], panel.SelectedPalette);
        Assert.Contains(Word(0x8F0F), Export(project));

        // The slot is now alone on its palette: the next edits change it in place.
        panel.Picker.SetColor(new NeoColor(0x0001));
        Assert.Equal(count + 1, project.Palettes.Count);
        Assert.Equal(id, project.Fix.GetPaletteId(3));

        Assert.True(session.UndoStack.Undo());
        Assert.True(session.UndoStack.Undo());
        Assert.Equal(before, SceneTestKit.Snapshot(project));
        Assert.Equal(0, panel.FixPalettes[3].PaletteId);
    }

    [AvaloniaFact]
    public void EditingAFixPaletteSharedWithTilesCopiesItWhenTheSixteenSlotsAreDistinct()
    {
        // As back_samsho.ngp: slot 0 shares palette 1 with tiles, slots 1–15 each have their own palette.
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var (_, project) = NewProject(host);
        project.Fix.SetPaletteId(0, 1);
        for (var slot = 1; slot < 16; slot++)
        {
            project.Fix.SetPaletteId(slot, project.Palettes.Add(SceneTestKit.MakePalette(20 + slot)));
        }

        var shared = project.Palettes.GetById(1).Palette;
        var count = project.Palettes.Count;
        panel.SelectCommand.Execute(panel.FixPalettes[0]);
        panel.SelectedColorIndex = 1;
        panel.Picker.SetColor(new NeoColor(0x8F0F));

        Assert.Equal(count + 1, project.Palettes.Count);
        var id = project.Fix.GetPaletteId(0);
        Assert.NotEqual(1, id);
        Assert.Equal(new NeoColor(0x8F0F), project.Palettes.GetById(id).Palette[1]);
        Assert.Equal(shared, project.Palettes.GetById(1).Palette); // the tiles keep their colors
    }

    [AvaloniaFact]
    public async Task MergingDuplicatesKeepsTheRenderingAndReducesThePaletteCount()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var scene = SceneTestKit.NewProject(host);
        var session = host.Services.GetRequiredService<IProjectSession>();
        var project = session.Project!;
        var dup = project.Palettes.Add(SceneTestKit.MakePalette(2), "copy of 2");
        project.Fix.SetPaletteId(7, project.Palettes.Add(Palette.Black));
        var objects = SceneTestKit.DefaultObjects();
        objects[2].Columns[0].Tiles[0] = objects[2].Columns[0].Tiles[0] with { PaletteId = dup };
        var doc = await SceneTestKit.OpenSceneAsync(host, scene, objects);
        panel.Refresh();
        doc.RefreshNow();
        var image = doc.Image.Pixels.ToArray();
        var asm = Export(project);
        var count = panel.PaletteCount;
        Assert.Equal(2, panel.DuplicateCount);
        Assert.True(panel.SpritePalettes.Single(p => p.PaletteId == dup).IsDuplicate);

        Assert.True(panel.MergeDuplicatesCommand.CanExecute(null));
        panel.MergeDuplicatesCommand.Execute(null);

        Assert.Equal(count - 2, panel.PaletteCount);
        Assert.Equal(count - 2, project.Palettes.Count);
        Assert.Equal(0, panel.DuplicateCount);
        Assert.False(panel.MergeDuplicatesCommand.CanExecute(null));
        Assert.DoesNotContain(panel.SpritePalettes, p => p.PaletteId == dup);
        Assert.Equal(new PaletteUsage(2, 2, 0), panel.SpritePalettes.Single(p => p.PaletteId == 2).Usage);
        doc.RefreshNow();
        Assert.Equal(image, doc.Image.Pixels);
        Assert.Equal(asm, Export(project));

        Assert.True(session.UndoStack.Undo());
        Assert.Equal(count, panel.PaletteCount);
        Assert.Equal(2, panel.DuplicateCount);
    }

    [AvaloniaFact]
    public void UnusedPalettesAreRemovedInOneStep()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host, objects: false);

        // Palettes 1–3 have no tile yet.
        Assert.Equal(3, panel.UnusedCount);
        Assert.All(panel.SpritePalettes, p => Assert.True(p.IsUnused));
        var before = SceneTestKit.Snapshot(project);

        panel.RemoveUnusedCommand.Execute(null);
        Assert.Equal([0], project.Palettes.Select(p => p.Id));
        Assert.Empty(panel.SpritePalettes);
        Assert.Equal(0, panel.UnusedCount);
        Assert.False(panel.RemoveUnusedCommand.CanExecute(null));

        Assert.True(session.UndoStack.Undo());
        Assert.Equal(before, SceneTestKit.Snapshot(project));
        Assert.Equal(3, panel.SpritePalettes.Count);
    }

    [AvaloniaFact]
    public async Task CopyAndPasteAColorAndAPalette()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, files) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host);

        panel.SelectCommand.Execute(panel.SpritePalettes[0]);
        panel.SelectedColorIndex = 2;
        await panel.CopyColorCommand.ExecuteAsync(null);
        Assert.Equal(project.Palettes.GetById(1).Palette[2].ToString(), files.Clipboard);

        await panel.CopyPaletteCommand.ExecuteAsync(null);
        var copied = files.Clipboard;
        Assert.Equal(PaletteText.FormatPalette(project.Palettes.GetById(1).Palette), copied);

        // Paste the whole palette onto palette 3: one undo step.
        panel.SelectCommand.Execute(panel.SpritePalettes[2]);
        var before = SceneTestKit.Snapshot(project);
        await panel.PasteCommand.ExecuteAsync(null);
        Assert.Equal(project.Palettes.GetById(1).Palette, project.Palettes.GetById(3).Palette);
        Assert.True(session.UndoStack.Undo());
        Assert.Equal(before, SceneTestKit.Snapshot(project));

        // One word pastes into the edited color.
        files.Clipboard = "$8765";
        panel.SelectedColorIndex = 9;
        await panel.PasteCommand.ExecuteAsync(null);
        Assert.Equal(new NeoColor(0x8765), project.Palettes.GetById(3).Palette[9]);

        // Anything else is refused without change.
        files.Clipboard = "hello";
        var snapshot = SceneTestKit.Snapshot(project);
        await panel.PasteCommand.ExecuteAsync(null);
        Assert.Equal(snapshot, SceneTestKit.Snapshot(project));
    }

    [AvaloniaFact]
    public async Task AnExportedPaletteFileImportsBackIntoAnotherProject()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, files) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host);
        var path = Path.Combine(host.ConfigDirectory, "pal.s");
        Directory.CreateDirectory(host.ConfigDirectory);

        panel.SelectCommand.Execute(panel.SpritePalettes[1]);
        panel.SelectedColorIndex = 1;
        panel.Picker.SetColor(new NeoColor(0x8ABC));
        var palette = project.Palettes.GetById(2).Palette;
        files.SavePaths.Enqueue(path);
        await panel.ExportPaletteCommand.ExecuteAsync(null);
        Assert.Equal("Palette2.s", files.SuggestedNames[^1]);
        var text = await File.ReadAllTextAsync(path);
        Assert.Contains(Word(0x8abc), text);
        Assert.Contains("\tdc.w " + PaletteText.FormatPalette(palette), text);

        // Same project: already there, nothing added.
        var count = project.Palettes.Count;
        files.OpenPaths.Enqueue(path);
        await panel.ImportPalettesCommand.ExecuteAsync(null);
        Assert.Equal(count, project.Palettes.Count);

        // A new project: added in one undo step, and selected.
        session.New(SceneTestKit.Game, null);
        var other = session.Project!;
        files.OpenPaths.Enqueue(path);
        await panel.ImportPalettesCommand.ExecuteAsync(null);
        Assert.True(other.Palettes.TryFind(palette, out var id));
        Assert.Equal(id, panel.SelectedPalette?.PaletteId);
        Assert.True(session.UndoStack.Undo());
        Assert.False(other.Palettes.TryFind(palette, out _));

        // Invalid text: a message, no change.
        Assert.NotNull(panel.ImportPalettesText("dc.w $0001, $0002"));
    }

    [AvaloniaFact]
    public async Task FixPalettesComeFromACapture()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var (session, project) = NewProject(host);
        var path = CaptureTestKit.WriteCapture(CaptureTestKit.NewTempDirectory());
        var before = SceneTestKit.Snapshot(project);

        await panel.ImportFixPalettesFromCaptureCommand.ExecuteAsync(new CaptureEntry(path, DateTimeOffset.Now, 1234, new FileInfo(path).Length));

        var state = CaptureTestKit.CreateState();
        var log = new System.Text.StringBuilder();
        for (var slot = 0; slot < 16; slot++)
        {
            var expected = new Palette(state.PaletteRam.AsSpan(slot * 16, 16));
            Assert.Equal(expected, project.Palettes.GetById(project.Fix.GetPaletteId(slot)).Palette);
            Assert.Equal(expected, panel.FixPalettes[slot].Palette);
        }

        Assert.True(session.UndoStack.Undo());
        Assert.Equal(before, SceneTestKit.Snapshot(project));
    }

    [AvaloniaFact]
    public async Task SelectingAPaletteHighlightsTheObjectsThatUseIt()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var scene = SceneTestKit.NewProject(host);
        var doc = await SceneTestKit.OpenSceneAsync(host, scene);
        Assert.Same(doc, host.Services.GetRequiredService<IDocumentService>().ActiveDocument);

        panel.SelectCommand.Execute(panel.SpritePalettes.Single(p => p.PaletteId == 2));
        Assert.Equal(["B", "C"], doc.SelectedObjects.Select(o => o.Object.Name).Order());

        // Live refresh: a color change reaches the scene document.
        doc.RefreshNow();
        var image = doc.Image.Pixels.ToArray();
        for (var i = 1; i < 16; i++)
        {
            panel.SelectedColorIndex = i;
            panel.Picker.SetColor(new NeoColor(0x7FFF));
        }

        doc.RefreshNow();
        Assert.NotEqual(image, doc.Image.Pixels);
    }
}
