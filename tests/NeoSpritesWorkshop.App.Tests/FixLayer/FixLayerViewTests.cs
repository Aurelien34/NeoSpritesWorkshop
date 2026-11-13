using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.TestSupport;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using NeoSpritesWorkshop.App.Views.FixLayers;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;
using PixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Tests.FixLayers;

/// <summary>The fix layer views in the real main window (headless), and the legacy example of the acceptance criteria.</summary>
public sealed class FixLayerViewTests
{
    private sealed record Ui(Window Window, FixLayerEditorView View, PixelCanvas Grid, PixelCanvas Picker);

    private static async Task<(Ui Ui, FixLayerEditorViewModel Editor)> OpenAsync(ShellTestHost host)
    {
        var window = host.ShowWindow();
        var editor = await FixLayerTestKit.OpenEditorAsync(host);
        ShellTestHost.Pump();
        var view = window.FindDescendant<FixLayerEditorView>();
        Assert.NotNull(view);
        return (new Ui(window, view, view.FindControl<PixelCanvas>("GridCanvas")!, view.FindControl<PixelCanvas>("PickerCanvas")!), editor);
    }

    private static void Raise<T>(PixelCanvas canvas, string eventName, T args)
    {
        // The pointer events are raised by the pointer handling of the canvas; invoke their subscribers directly.
        var field = typeof(PixelCanvas).GetField(eventName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var handler = (EventHandler<T>?)field?.GetValue(canvas);
        Assert.NotNull(handler);
        handler(canvas, args);
    }

    private static PixelPointerEventArgs At(int x, int y, KeyModifiers modifiers = KeyModifiers.None) => new(x, y, true, modifiers);

    [AvaloniaFact]
    public async Task TheEditorTabShowsTheGridThePickerAndTheOverlays()
    {
        using var host = FixLayerTestKit.CreateHost();
        FixLayerTestKit.NewProject(host);
        var (ui, editor) = await OpenAsync(host);

        Assert.Same(editor.Image, ui.Grid.Source);
        Assert.Same(editor.Picker.Image, ui.Picker.Source);
        Assert.Contains(ui.View.ScreenFrame, ui.Grid.Overlays);
        Assert.Equal(new PixelRect(16, 16, 288, 224), ui.View.ScreenFrame.ScreenRect);
        Assert.Contains(ui.View.Cells, ui.Grid.Overlays);
        Assert.Contains(ui.View.PickerSelection, ui.Picker.Overlays);
        Assert.Equal(editor.Title, Assert.IsType<FixLayerEditorViewModel>(host.Services.GetRequiredService<IDocumentService>().ActiveDocument).Title);

        // Picker selection → overlay; hover → footprint.
        Raise(ui.Picker, "PixelPressed", At(17, 9));
        Raise(ui.Picker, "PixelDragged", At(30, 20));
        Raise(ui.Picker, "PixelReleased", At(30, 20));
        Assert.Equal(new PixelRect(16, 8, 16, 16), Assert.Single(ui.View.PickerSelection.Selected));
        Assert.Equal("$012 (2 × 2)", editor.Picker.SelectionText);
        Raise(ui.Grid, "PixelHover", At(81, 81));
        Assert.Equal(new PixelRect(80, 80, 16, 16), ui.View.Cells.Hovered);

        // Displayed area (framed): columns 2–37, rows 2–29.
        Assert.True(FixLayerEditorViewModel.IsDisplayed(2, 2));
        Assert.True(FixLayerEditorViewModel.IsDisplayed(37, 29));
        Assert.False(FixLayerEditorViewModel.IsDisplayed(1, 10));
        Assert.False(FixLayerEditorViewModel.IsDisplayed(38, 10));
        Assert.False(FixLayerEditorViewModel.IsDisplayed(10, 1));
        Assert.False(FixLayerEditorViewModel.IsDisplayed(10, 30));
    }

    [AvaloniaFact]
    public async Task CanvasEventsPaintAndAltClickPicks()
    {
        using var host = FixLayerTestKit.CreateHost();
        var project = FixLayerTestKit.NewProject(host);
        var (ui, editor) = await OpenAsync(host);
        editor.Picker.Select(0x141);
        editor.ActivePalette = 2;

        Raise(ui.Grid, "PixelPressed", At(8, 16));
        Raise(ui.Grid, "PixelDragged", At(16, 16));
        Raise(ui.Grid, "PixelReleased", At(16, 16));
        Assert.Equal(FixLayerModel.MakeCell(0x141, 2), project.Fix[1, 2]);
        Assert.Equal(FixLayerModel.MakeCell(0x141, 2), project.Fix[2, 2]);

        project.Fix[5, 5] = FixLayerModel.MakeCell(0x077, 9);
        Raise(ui.Grid, "PixelPressed", At(41, 41, KeyModifiers.Alt));
        Raise(ui.Grid, "PixelReleased", At(41, 41));
        Assert.Equal((9, 0x077), (editor.ActivePalette, editor.Picker.SelectionTile));
        Assert.Equal(9, ui.View.FindControl<ListBox>("PaletteList")!.SelectedIndex);
    }

    [AvaloniaFact]
    public async Task KeyboardSelectsToolsAndTypesText()
    {
        using var host = FixLayerTestKit.CreateHost();
        var project = FixLayerTestKit.NewProject(host);
        var (ui, editor) = await OpenAsync(host);
        editor.TextOffsetText = "$100";

        ui.Grid.Focus();
        ui.Window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
        Assert.Equal(FixTool.Rectangle, editor.Tool);
        Assert.True(ui.View.FindControl<RadioButton>("RectangleTool")!.IsChecked);
        ui.Window.KeyPress(Key.T, RawInputModifiers.None, PhysicalKey.T, "t");
        Assert.Equal(FixTool.Text, editor.Tool);

        Raise(ui.Grid, "PixelPressed", At(3 * 8, 4 * 8));
        Raise(ui.Grid, "PixelReleased", At(3 * 8, 4 * 8));
        ui.Grid.Focus();
        ui.Window.KeyTextInput("Go");
        Assert.Equal(FixLayerModel.MakeCell(0x147, 0), project.Fix[3, 4]);
        Assert.Equal(FixLayerModel.MakeCell(0x16F, 0), project.Fix[4, 4]);

        // In text mode letters do not switch tools, and G does not toggle the grid.
        var gridVisible = ui.View.Grid.IsVisible;
        ui.Window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.R, "r");
        ui.Window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.G, "g");
        Assert.Equal(FixTool.Text, editor.Tool);
        Assert.Equal(gridVisible, ui.View.Grid.IsVisible);
        Assert.Equal(new PixelRect(5 * 8, 4 * 8, 8, 8), Assert.Single(ui.View.Cells.Selected)); // text cursor

        ui.Window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Assert.Equal((4, 4), editor.Cursor);
        Assert.Equal(FixLayerModel.MakeCell(0x0FF, 0), project.Fix[4, 4]);
        ui.Window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Assert.Equal((4, 5), editor.Cursor);
    }

    [AvaloniaFact]
    public async Task TheExplorerSectionOpensTheEditor()
    {
        using var host = FixLayerTestKit.CreateHost();
        var window = host.ShowWindow();
        var panel = host.Services.GetRequiredService<FixLayerPanelViewModel>();
        Assert.False(panel.OpenCommand.CanExecute(null));
        FixLayerTestKit.NewProject(host);
        ShellTestHost.Pump();
        Assert.True(panel.OpenCommand.CanExecute(null));
        Assert.Contains("0", panel.SummaryText);

        var view = window.FindDescendant<FixLayerPanelView>();
        Assert.NotNull(view);
        view.FindControl<Button>("OpenFixEditorButton")!.Command!.Execute(null);
        ShellTestHost.Pump();
        Assert.IsType<FixLayerEditorViewModel>(host.Services.GetRequiredService<IDocumentService>().ActiveDocument);
        Assert.NotNull(window.FindDescendant<FixLayerEditorView>());

        host.Services.GetRequiredService<IProjectSession>().Project!.Fix[3, 10] = FixLayerModel.MakeCell(1, 0);
        Assert.Contains("1", panel.SummaryText);
    }

    /// <summary>
    /// Acceptance criterion: <c>tests/data/legacy/back_eyecatcher_mslug.ngp</c> opens with its fix layer and palettes; text,
    /// fill and pencil edits undo and redo, and the ASM export follows. Tiles are synthetic (no ROM in the repository).
    /// </summary>
    [AvaloniaFact]
    [Trait("Category", "RequiresLegacyData")]
    public async Task TheLegacyMslugExampleShowsItsFixLayerAndEditsRoundTrip()
    {
        Assert.SkipUnless(TestEnvironment.HasLegacyData, TestEnvironment.LegacyDataSkipReason ?? "no legacy data");
        var dir = Path.Combine(Path.GetTempPath(), "nsw-tests", "fix-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "back_eyecatcher_mslug.ngp");
        File.Copy(Path.Combine(TestEnvironment.LegacyDataDir!, "back_eyecatcher_mslug.ngp"), path);

        using var host = FixLayerTestKit.CreateHost();
        var session = host.Services.GetRequiredService<IProjectSession>();
        await session.OpenAsync(path);
        var project = session.Project!;
        Assert.Equal(ProjectFileFormat.V1, session.FileFormat);
        var editor = await FixLayerTestKit.OpenEditorAsync(host);

        // Every cell is drawn with its tile and the palette of its slot; the slots match the project.
        for (var row = 0; row < FixLayerModel.Rows; row++)
        {
            for (var col = 0; col < FixLayerModel.Columns; col++)
            {
                Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, col, row), $"cell {col}, {row}");
            }
        }

        Assert.All(editor.Palettes, s => Assert.Equal(project.Fix.GetPaletteId(s.Slot), s.PaletteId));
        // The example's fix layer is blank (tile $0FF, palette 0 everywhere) but has real fix palettes.
        Assert.All(project.Fix.Cells.ToArray(), c => Assert.Equal(FixLayerModel.DefaultCell, c));
        Assert.Equal(0x0FF, editor.FillTile);
        Assert.Contains(editor.Palettes, s => s.Swatch.Pixels.Distinct().Count() > 1);
        var usedSlots = Enumerable.Range(0, 40 * 32).Select(i => FixLayerModel.PaletteOf(project.Fix.Cells[i])).Distinct().ToList();
        Assert.All(usedSlots, slot => Assert.True(project.Palettes.Contains(project.Fix.GetPaletteId(slot))));

        var scene = project.Scenes[0].Id;
        var original = FixLayerTestKit.Snapshot(project);
        var originalAsm = AsmExporter.Export(project, scene);

        // Text, flood fill, pencil.
        editor.Tool = FixTool.Text;
        editor.PointerPressed(2 * 8, 25 * 8);
        editor.TypeText("NSW");
        editor.Tool = FixTool.Fill;
        editor.Picker.Select(0x0AA);
        editor.PointerPressed(0, 31 * 8);
        editor.Tool = FixTool.Pencil;
        editor.Picker.Select(0x0BB);
        editor.PointerPressed(10 * 8, 12 * 8);
        editor.PointerDragged(11 * 8, 12 * 8);
        editor.PointerReleased(11 * 8, 12 * 8);
        var edited = FixLayerTestKit.Snapshot(project);
        var editedAsm = AsmExporter.Export(project, scene);
        Assert.NotEqual(originalAsm, editedAsm);
        Assert.Contains("$00bb", editedAsm, StringComparison.OrdinalIgnoreCase);

        var undo = session.UndoStack;
        for (var i = 0; i < 3; i++)
        {
            Assert.True(undo.Undo());
        }

        Assert.Equal(original, FixLayerTestKit.Snapshot(project));
        Assert.Equal(originalAsm, AsmExporter.Export(project, scene));
        Assert.True(FixLayerTestKit.CellMatches(editor, FixLayerTestKit.GameFix, 10, 12));
        for (var i = 0; i < 3; i++)
        {
            Assert.True(undo.Redo());
        }

        Assert.Equal(edited, FixLayerTestKit.Snapshot(project));
        Assert.Equal(editedAsm, AsmExporter.Export(project, scene));
    }

    /// <summary>Headless screenshot of the editor: <c>NSW_SCREENSHOTS_DIR=&lt;dir&gt; dotnet test --filter WriteFixLayerScreenshot</c> (nothing is versioned).</summary>
    [AvaloniaFact]
    public async Task OpeningOnACellFromTheSceneKeepsItsPaletteAndScrollsThePickerToItsTile()
    {
        // Regression: the editor opened from the scene (double click) showed palette 0 and the top of the picker.
        using var host = FixLayerTestKit.CreateHost();
        var project = FixLayerTestKit.NewProject(host);
        project.Fix[12, 20] = FixLayerModel.MakeCell(0xA56, 7);
        var window = host.ShowWindow();

        host.Services.GetRequiredService<IFixLayerEditorLauncher>().Open(project, 12, 20);
        var editor = Assert.IsType<FixLayerEditorViewModel>(host.Services.GetRequiredService<IDocumentService>().ActiveDocument);
        await editor.LoadTask;
        FixLayerTestKit.Flush();
        ShellTestHost.Pump();

        var view = window.FindDescendant<FixLayerEditorView>();
        Assert.NotNull(view);
        Assert.Equal(7, editor.ActivePalette);
        Assert.Equal(7, view.FindControl<ListBox>("PaletteList")!.SelectedIndex);
        Assert.Equal(0xA56, editor.Picker.SelectionTile);

        // The selected tile is inside the visible part of the picker.
        AssertTileVisible(view, editor);

        // Same from a scene tab while the editor is open in the background.
        project.Fix[3, 25] = FixLayerModel.MakeCell(0x3C1, 9);
        var documents = host.Services.GetRequiredService<IDocumentService>();
        var sceneDoc = host.Services.GetRequiredService<ScenesPanelViewModel>().OpenScene(project.Scenes[0]);
        await sceneDoc.LoadTask;
        ShellTestHost.Pump();
        Assert.Same(sceneDoc, documents.ActiveDocument);

        host.Services.GetRequiredService<IFixLayerEditorLauncher>().Open(project, 3, 25);
        FixLayerTestKit.Flush();
        ShellTestHost.Pump();
        view = window.FindDescendant<FixLayerEditorView>();
        Assert.NotNull(view);
        Assert.Same(editor, documents.ActiveDocument);
        Assert.Equal(9, editor.ActivePalette);
        Assert.Equal(9, view.FindControl<ListBox>("PaletteList")!.SelectedIndex);
        Assert.Equal(0x3C1, editor.Picker.SelectionTile);
        AssertTileVisible(view, editor);
    }

    private static void AssertTileVisible(FixLayerEditorView view, FixLayerEditorViewModel editor)
    {
        var picker = view.FindControl<PixelCanvas>("PickerCanvas")!;
        var top = (editor.Picker.SelectionRect.Y * picker.Scale) + picker.Offset.Y;
        Assert.InRange(top, 0, picker.Bounds.Height - (8 * picker.Scale));
    }

    [AvaloniaFact]
    public async Task WriteFixLayerScreenshot()
    {
        var directory = Environment.GetEnvironmentVariable("NSW_SCREENSHOTS_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        using var host = FixLayerTestKit.CreateHost();
        FixLayerTestKit.NewProject(host);
        var (ui, editor) = await OpenAsync(host);
        editor.Tool = FixTool.Text;
        editor.TextOffsetText = "$100";
        editor.PointerPressed(2 * 8, 3 * 8);
        editor.TypeText("HELLO");
        editor.Picker.SelectBlock(0x141, 3, 2);
        editor.HoverAt(100, 100);
        ShellTestHost.Pump();
        ui.Window.CaptureRenderedFrame()!.Save(Path.Combine(directory, "fix-layer-editor.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
