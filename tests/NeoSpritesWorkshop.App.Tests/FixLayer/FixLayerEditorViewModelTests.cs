using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.Tests.FixLayers;

/// <summary>The fix layer editor document: rendering, tools, pattern, text, settings, undo/redo, launcher.</summary>
public sealed class FixLayerEditorViewModelTests
{
    private const int S = 8;

    private static ushort Cell(int tile, int palette) => FixLayerModel.MakeCell(tile, palette);

    private static async Task<(Shell.ShellTestHost Host, FixLayerEditorViewModel Editor)> OpenAsync(IFixPaletteEditorLauncher? paletteEditor = null)
    {
        var host = FixLayerTestKit.CreateHost(paletteEditor: paletteEditor);
        FixLayerTestKit.NewProject(host);
        var editor = await FixLayerTestKit.OpenEditorAsync(host);
        return (host, editor);
    }

    [AvaloniaFact]
    public async Task TheGridAndThePickerAreDrawnWithTheFixTilesAndPalettes()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var project = editor.Project;
        project.Fix[3, 4] = Cell(0x141, 5);
        project.Fix[39, 31] = Cell(0x0A0, 15);

        Assert.Null(editor.RomWarning);
        Assert.Equal((320, 256), (editor.Image.Width, editor.Image.Height));
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 3, 4));
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 39, 31));
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 0, 0));

        // Picker: tile 0x141 at column 1, row 0x14, drawn with the active palette.
        editor.ActivePalette = 5;
        var palette = FixLayerTestKit.PaletteOfSlot(project, 5);
        var pixels = FixLayerTestKit.GameFix.GetTilePixels(0x141);
        for (var i = 0; i < 64; i++)
        {
            var expected = pixels[i] == 0 ? 0u : palette.Argb[pixels[i]];
            Assert.Equal(expected, editor.Picker.Image[(1 * S) + (i % 8), (0x14 * S) + (i / 8)]);
        }

        // BIOS tiles: the grid and the picker follow the source (undoable).
        editor.UseBiosTiles = true;
        Assert.Equal(FixSource.Bios, project.Fix.Source);
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.BiosFix, 3, 4));
        Assert.True(FixLayerTestKit.Undo(host).Undo());
        Assert.False(editor.UseBiosTiles);
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 3, 4));
    }

    [AvaloniaFact]
    public async Task APencilStrokeIsOneUndoStep()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var undo = FixLayerTestKit.Undo(host);
        var before = FixLayerTestKit.Snapshot(editor.Project);
        editor.Picker.Select(0x141);
        editor.ActivePalette = 3;

        editor.PointerPressed((2 * S) + 3, (5 * S) + 1);
        editor.PointerDragged((3 * S) + 1, (5 * S) + 1);
        editor.PointerDragged((3 * S) + 5, (5 * S) + 1); // same cell: nothing new
        editor.PointerDragged((4 * S) + 1, (6 * S) + 1);
        editor.PointerReleased((4 * S) + 1, (6 * S) + 1);

        Assert.Equal(Cell(0x141, 3), editor.Project.Fix[2, 5]);
        Assert.Equal(Cell(0x141, 3), editor.Project.Fix[3, 5]);
        Assert.Equal(Cell(0x141, 3), editor.Project.Fix[4, 6]);
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 4, 6));
        Assert.True(undo.CanUndo);
        var after = FixLayerTestKit.Snapshot(editor.Project);

        Assert.True(undo.Undo());
        Assert.False(undo.CanUndo);
        Assert.Equal(before, FixLayerTestKit.Snapshot(editor.Project));
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 2, 5));
        Assert.True(undo.Redo());
        Assert.Equal(after, FixLayerTestKit.Snapshot(editor.Project));

        // A second stroke is a second step; a click that changes nothing adds none.
        editor.PointerPressed(10 * S, 10 * S);
        editor.PointerReleased(10 * S, 10 * S);
        editor.PointerPressed(10 * S, 10 * S);
        editor.PointerReleased(10 * S, 10 * S);
        Assert.True(undo.Undo());
        Assert.Equal(after, FixLayerTestKit.Snapshot(editor.Project));
    }

    [AvaloniaFact]
    public async Task APatternIsStampedOnItsOwnGridAlongTheStroke()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        editor.Picker.SelectBlock(0x200, 2, 2);
        Assert.Equal("$200 (2 × 2)", editor.Picker.SelectionText);

        editor.PointerPressed(4 * S, 4 * S);
        editor.PointerDragged(5 * S, 4 * S); // inside the first stamp
        editor.PointerDragged(6 * S, 5 * S); // next block: stamped at (6, 4)
        editor.PointerReleased(6 * S, 5 * S);

        var fix = editor.Project.Fix;
        Assert.Equal([Cell(0x200, 0), Cell(0x201, 0), Cell(0x200, 0), Cell(0x201, 0)], new[] { fix[4, 4], fix[5, 4], fix[6, 4], fix[7, 4] });
        Assert.Equal([Cell(0x210, 0), Cell(0x211, 0), Cell(0x210, 0), Cell(0x211, 0)], new[] { fix[4, 5], fix[5, 5], fix[6, 5], fix[7, 5] });
        Assert.Equal(FixLayerModel.DefaultCell, fix[8, 4]);

        // Footprint of the pencil = the pattern.
        editor.HoverAt(10 * S, 10 * S);
        Assert.Equal(new NeoGeo.Core.Graphics.PixelRect(80, 80, 16, 16), editor.HoverFootprint);
        Assert.Contains("10, 10", editor.HoverText);
    }

    [AvaloniaFact]
    public async Task RectangleFloodFillEraserAndFillRowEditTheLayer()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var fix = editor.Project.Fix;
        var undo = FixLayerTestKit.Undo(host);
        editor.Picker.Select(0x041);
        editor.ActivePalette = 2;

        editor.Tool = FixTool.Rectangle;
        editor.PointerPressed(12 * S, 8 * S);
        editor.PointerDragged(10 * S, 6 * S);
        Assert.Equal(new NeoGeo.Core.Graphics.PixelRect(80, 48, 24, 24), editor.RectanglePreview);
        Assert.Equal(FixLayerModel.DefaultCell, fix[10, 6]); // nothing written before the release
        editor.PointerReleased(10 * S, 6 * S);
        Assert.Null(editor.RectanglePreview);
        Assert.Equal(Cell(0x041, 2), fix[10, 6]);
        Assert.Equal(Cell(0x041, 2), fix[12, 8]);
        Assert.Equal(FixLayerModel.DefaultCell, fix[13, 8]);

        // Flood fill of the rectangle's area (same word) with another tile.
        editor.Tool = FixTool.Fill;
        editor.Picker.Select(0x042);
        editor.PointerPressed(11 * S, 7 * S);
        Assert.Equal(Cell(0x042, 2), fix[10, 6]);
        Assert.Equal(Cell(0x042, 2), fix[12, 8]);
        Assert.Equal(FixLayerModel.DefaultCell, fix[9, 6]);

        // Eraser: fill tile, palette 0.
        editor.Tool = FixTool.Eraser;
        editor.PointerPressed(11 * S, 7 * S);
        editor.PointerReleased(11 * S, 7 * S);
        Assert.Equal(Cell(0x0FF, 0), fix[11, 7]);

        // Fill row: the row of the cursor.
        editor.FillRowCommand.Execute(null);
        Assert.All(Enumerable.Range(0, 40), c => Assert.Equal(Cell(0x0FF, 0), fix[c, 7]));

        // Rectangle, fill, eraser, fill row: four steps.
        for (var i = 0; i < 4; i++)
        {
            Assert.True(undo.Undo());
        }

        Assert.False(undo.CanUndo);
        Assert.Equal(FixLayerModel.DefaultCell, fix[10, 6]);
    }

    [AvaloniaFact]
    public async Task AltClickPicksTheTileAndThePalette()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        editor.Project.Fix[7, 9] = Cell(0x3A5, 11);
        PixelRectHolder revealed = new();
        editor.Picker.RevealRequested += (_, r) => revealed.Rect = r;

        editor.PointerPressed((7 * S) + 2, (9 * S) + 2, alt: true);
        Assert.Equal(11, editor.ActivePalette);
        Assert.Equal(0x3A5, editor.Picker.SelectionTile);
        Assert.Equal(new NeoGeo.Core.Graphics.PixelRect(5 * S, 0x3A * S, S, S), revealed.Rect);
        Assert.Equal(FixLayerModel.DefaultCell, editor.Project.Fix[0, 0]); // nothing painted
        Assert.False(FixLayerTestKit.Undo(host).CanUndo);

        // The eyedropper tool does the same without Alt.
        editor.Tool = FixTool.Eyedropper;
        editor.Project.Fix[1, 1] = Cell(0x010, 4);
        editor.PointerPressed(S, S);
        Assert.Equal((4, 0x010), (editor.ActivePalette, editor.Picker.SelectionTile));
    }

    [AvaloniaFact]
    public async Task TypedTextIsOneStepPerTypingSession()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var fix = editor.Project.Fix;
        var undo = FixLayerTestKit.Undo(host);
        editor.TextOffsetText = "$100";
        Assert.False(editor.TextOffsetError);
        Assert.Equal(0x100, editor.Settings.Text.Offset);
        var afterSettings = FixLayerTestKit.Snapshot(editor.Project);

        editor.Tool = FixTool.Text;
        editor.ActivePalette = 1;
        editor.PointerPressed(5 * S, 3 * S);
        Assert.Equal((5, 3), editor.Cursor);
        editor.TypeText("H");
        editor.TypeText("i");
        editor.TypeText(" ");
        Assert.Equal([Cell(0x148, 1), Cell(0x169, 1), Cell(0x0FF, 1)], new[] { fix[5, 3], fix[6, 3], fix[7, 3] });
        Assert.Equal((8, 3), editor.Cursor);

        editor.Backspace();
        Assert.Equal((7, 3), editor.Cursor);
        Assert.Equal(Cell(0x0FF, 0), fix[7, 3]);
        editor.NewLine();
        Assert.Equal((5, 4), editor.Cursor);
        editor.TypeText("!");
        Assert.Equal(Cell(0x121, 1), fix[5, 4]);

        // The whole session is one step.
        Assert.True(undo.Undo());
        Assert.Equal(afterSettings, FixLayerTestKit.Snapshot(editor.Project));

        // Without auto jump right, the cursor stays.
        editor.AutoJumpRight = false;
        editor.PointerPressed(0, 2 * S);
        editor.TypeText("AB");
        Assert.Equal((0, 2), editor.Cursor);
        Assert.Equal(Cell(0x141, 1), fix[0, 2]);
        Assert.Equal(FixLayerModel.DefaultCell, fix[2, 2]);
    }

    [AvaloniaFact]
    public async Task WriteUsesTheOverridesAndAPickerClickWritesAtTheCursor()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var fix = editor.Project.Fix;
        editor.OverridesText = "A=$300\nb";
        Assert.NotNull(editor.OverridesError);
        Assert.Empty(editor.Settings.Text.Overrides);
        editor.OverridesText = "A=$300\nB=$301";
        Assert.Null(editor.OverridesError);
        Assert.Equal(0x301, editor.Settings.Text.Overrides['B']);

        editor.Tool = FixTool.Text;
        editor.PointerPressed(2 * S, 10 * S);
        editor.TextToWrite = "AB";
        editor.WriteTextCommand.Execute(null);
        Assert.Equal([Cell(0x300, 0), Cell(0x301, 0)], new[] { fix[2, 10], fix[3, 10] });
        Assert.Equal((4, 10), editor.Cursor);

        // Old tool workflow: a click in the picker writes the tile at the cursor, then jumps right.
        editor.Picker.PressAt((5 * S) + 1, (2 * S) + 1);
        editor.Picker.Release();
        editor.PickerClicked();
        Assert.Equal(Cell(0x025, 0), fix[4, 10]);
        Assert.Equal((5, 10), editor.Cursor);

        // Other tools: a picker click only selects.
        editor.Tool = FixTool.Pencil;
        editor.PickerClicked();
        Assert.Equal(FixLayerModel.DefaultCell, fix[5, 10]);
    }

    [AvaloniaFact]
    public async Task TheFillTileIsSavedInTheProjectAndWarnsWhenTheExportUsesAnother()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var undo = FixLayerTestKit.Undo(host);
        Assert.Equal(0x0FF, editor.FillTile);
        Assert.Null(editor.FillTileWarning);

        editor.Picker.Select(0x020);
        editor.UseSelectedAsFillTileCommand.Execute(null);
        Assert.Equal(0x020, editor.FillTile);
        Assert.Equal("$020", editor.FillTileText);
        Assert.Equal(0x020, FixEditorSettings.Read(editor.Project).FillTile);
        Assert.NotNull(editor.FillTileWarning); // cell (0, 2) still holds $0FF
        Assert.True(host.Services.GetRequiredService<IProjectSession>().IsModified);

        // The eraser writes the new fill tile; once cell (0, 2) holds it, the warning goes.
        editor.Tool = FixTool.Eraser;
        editor.PointerPressed(0, 2 * S);
        editor.PointerReleased(0, 2 * S);
        Assert.Null(editor.FillTileWarning);

        Assert.True(undo.Undo());
        Assert.True(undo.Undo());
        Assert.Equal(0x0FF, editor.FillTile);
        Assert.Null(editor.Project.EditorState);

        // 'A' = selected tile (old tool's text origin), and reset.
        editor.Picker.Select(0x141);
        editor.TextStep = 2;
        editor.SelectedIsLetterACommand.Execute(null);
        Assert.True(editor.Settings.Text.TryMap('A', 0, out var a));
        Assert.Equal(0x141, a);
        Assert.Equal(FixHex.FormatOffset(0x141 - (2 * 'A')), editor.TextOffsetText);
    }

    [AvaloniaFact]
    public async Task TheAsmExportReflectsTheEdits()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var project = editor.Project;
        var scene = project.Scenes[0].Id;
        var before = AsmExporter.Export(project, scene);
        Assert.Contains("0 used tiles", before);

        editor.Tool = FixTool.Text;
        editor.TextOffsetText = "$100";
        editor.PointerPressed(1 * S, 20 * S);
        editor.TypeText("OK");
        editor.Tool = FixTool.Pencil;
        editor.Picker.Select(0x123);
        editor.PointerPressed(1 * S, 10 * S);
        editor.PointerReleased(1 * S, 10 * S);

        var after = AsmExporter.Export(project, scene);
        Assert.Contains("2 used tiles", after);
        Assert.Contains("$014F", after, StringComparison.OrdinalIgnoreCase); // 'O' = $14F, palette 0
        Assert.Contains("$0123", after, StringComparison.OrdinalIgnoreCase);

        FixLayerTestKit.Undo(host).Undo();
        FixLayerTestKit.Undo(host).Undo();
        Assert.Contains("0 used tiles", AsmExporter.Export(project, scene));
    }

    [AvaloniaFact]
    public async Task TheFixPalettesListFollowsTheProjectAndOpensThePaletteEditor()
    {
        var recorder = new RecordingPaletteEditorLauncher();
        var (host, editor) = await OpenAsync(recorder);
        using var _ = host;
        Assert.Equal(16, editor.Palettes.Count);
        var slot = editor.Palettes[4];
        Assert.Equal(editor.Project.Fix.GetPaletteId(4), slot.PaletteId);
        Assert.Equal(FixLayerTestKit.PaletteOfSlot(editor.Project, 4).Argb[3] | 0xFF000000, slot.Swatch[3, 0]);

        // A palette change (any source, e.g. T26) is drawn again.
        var id = editor.Project.Fix.GetPaletteId(4);
        var changed = FixLayerTestKit.PaletteOfSlot(editor.Project, 4).With(3, new NeoGeo.Core.Graphics.NeoColor(0x7FFF));
        editor.Project.Palettes.SetPalette(id, changed);
        Assert.Equal(changed.Argb[3] | 0xFF000000, slot.Swatch[3, 0]);

        editor.ActivePalette = 4;
        Assert.True(editor.EditPaletteCommand.CanExecute(null));
        editor.EditPaletteCommand.Execute(null);
        Assert.Equal([4], recorder.Opened);
    }

    [AvaloniaFact]
    public async Task WithoutPaletteEditorTheEditButtonIsDisabled()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        Assert.IsType<NoFixPaletteEditorLauncher>(host.Services.GetRequiredService<IFixPaletteEditorLauncher>());
        Assert.False(editor.EditPaletteCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task TheSceneSpritesCanBeDrawnBelowTheFixLayer()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var project = editor.Project;
        FixLayerTestKit.Undo(host).Execute(new NeoGeo.Core.Project.Commands.AddObjectsCommand(
            project.Scenes[0], [SceneTestKit.MakeObject(40, 40, paletteId: project.Fix.GetPaletteId(1))]));

        // Transparent fix pixels (index 0 of the random tiles) on screen and off screen.
        var (onX, onY) = FindTransparent(editor, 16, 240);
        var (offX, offY) = FindTransparent(editor, 0, 16);
        editor.ShowSprites = true;
        FixLayerTestKit.Flush();
        Assert.Same(project.Scenes[0], editor.UnderlayScene);
        Assert.Equal(0xFF000000, editor.Image[onX, onY] & 0xFF000000); // backdrop or sprite, dimmed
        Assert.Equal(0u, editor.Image[offX, offY]); // nothing off screen

        // The sprite moves: drawn again.
        var obj = project.Scenes[0].Objects[0];
        var before = editor.Image.Pixels.ToArray();
        FixLayerTestKit.Undo(host).Execute(new NeoGeo.Core.Project.Commands.MoveObjectsCommand(project.Scenes[0], [obj], 64, 0));
        FixLayerTestKit.Flush();
        Assert.NotEqual(before, editor.Image.Pixels);

        editor.ShowSprites = false;
        Assert.Equal(0u, editor.Image[onX, onY]);
    }

    private static (int X, int Y) FindTransparent(FixLayerEditorViewModel editor, int top, int bottom)
    {
        for (var y = top; y < bottom; y++)
        {
            for (var x = 0; x < 320; x++)
            {
                if (editor.Image[x, y] == 0)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("No transparent fix pixel");
    }

    [AvaloniaFact]
    public async Task TheSceneLauncherOpensTheEditorOnTheCell()
    {
        using var host = FixLayerTestKit.CreateHost();
        var project = FixLayerTestKit.NewProject(host);
        project.Fix[12, 20] = Cell(0x456, 7);
        var launcher = host.Services.GetRequiredService<IFixLayerEditorLauncher>();
        Assert.IsType<FixLayerEditorLauncher>(launcher);
        Assert.True(launcher.IsAvailable);

        launcher.Open(project, 12, 20);
        var documents = host.Services.GetRequiredService<IDocumentService>();
        var editor = Assert.IsType<FixLayerEditorViewModel>(documents.ActiveDocument);
        await editor.LoadTask;
        Assert.Equal((12, 20), editor.Cursor);
        Assert.Equal(7, editor.ActivePalette);
        Assert.Equal(0x456, editor.Picker.SelectionTile);

        // Opening again activates the same document.
        launcher.Open(project, 1, 2);
        Assert.Same(editor, documents.ActiveDocument);
        Assert.Single(documents.Documents.OfType<FixLayerEditorViewModel>());
        Assert.Equal((1, 2), editor.Cursor);

        // The scene editor's double click (on an opaque fix pixel of cell 12, 20) goes through it.
        var pixels = FixLayerTestKit.GameFix.GetTilePixels(0x456).ToArray();
        var opaque = Enumerable.Range(0, 64).First(i => pixels[i] != 0);
        var sceneDoc = host.Services.GetRequiredService<ScenesPanelViewModel>().OpenScene(project.Scenes[0]);
        await sceneDoc.LoadTask;
        Assert.True(sceneDoc.TryOpenFixEditor((12 * S) + (opaque % 8), ((20 - 2) * S) + (opaque / 8)));
        Assert.Same(editor, documents.ActiveDocument);
        Assert.Equal((12, 20), editor.Cursor);
    }

    [AvaloniaFact]
    public async Task WithoutRomTheLayoutIsStillVisible()
    {
        using var host = new Shell.ShellTestHost(configureServices: s =>
            s.AddSingleton<NeoSpritesWorkshop.App.Services.Capture.ICaptureRomProvider>(new Captures.FakeRomProvider(error: "missing")));
        FixLayerTestKit.NewProject(host);
        var editor = await FixLayerTestKit.OpenEditorAsync(host);
        Assert.NotNull(editor.RomWarning);
        editor.Project.Fix[3, 3] = Cell(0x010, 0);
        Assert.Equal(FixLayerPictures.PlaceholderArgb, editor.Image[(3 * S) + 3, (3 * S) + 3]);
        Assert.Equal(0u, editor.Image[(4 * S) + 3, (3 * S) + 3]); // fill tile: nothing
        Assert.Equal(0u, editor.Picker.Image[3, 3]);
    }

    [AvaloniaFact]
    public async Task ClosingTheDocumentStopsListening()
    {
        var (host, editor) = await OpenAsync();
        using var _ = host;
        var documents = host.Services.GetRequiredService<IDocumentService>();
        Assert.True(await documents.CloseAsync(editor));
        var invalidated = 0;
        editor.ImageInvalidated += (_, _) => invalidated++;
        editor.Project.Fix[0, 0] = Cell(1, 0);
        Assert.Equal(0, invalidated);
    }

    private sealed class PixelRectHolder
    {
        public NeoGeo.Core.Graphics.PixelRect? Rect { get; set; }
    }
}
