using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Logging;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>Headless tests of the scene document view model: selection, commands (undo/redo), drop, budgets.</summary>
public sealed class SceneDocumentViewModelTests
{
    private static IUndoStack Undo(ShellTestHost host) => host.Services.GetRequiredService<IProjectSession>().UndoStack;

    private static SceneObjectViewModel Item(SceneDocumentViewModel doc, string name) => doc.Objects.Single(o => o.Object.Name == name);

    private static string[] Names(SceneDocumentViewModel doc) => [.. doc.Scene.Objects.Select(o => o.Name!)];

    [AvaloniaFact]
    public async Task TheDocumentListsTheObjectsFrontFirstAndRendersThem()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));

        Assert.Equal(["D", "C", "B", "A"], doc.Objects.Select(o => o.Object.Name));
        Assert.Equal([3, 2, 1, 0], doc.Objects.Select(o => o.Index));
        Assert.Equal("scene:" + doc.Scene.Id.ToString("N"), doc.DocumentId);
        Assert.Contains(doc.Scene.Name, doc.Title);
        Assert.IsType<SceneInspectorViewModel>(((IInspectable)doc).InspectorContent);
        Assert.Same(doc.Scene, ((ISceneDocument)doc).Scene);
        Assert.Null(doc.RomWarning);
        Assert.Null(doc.ErrorMessage);
        Assert.Equal(512, doc.Image.Width);
        Assert.Same(Item(doc, "A").Object, doc.Preview.GetObjectAt(20, 20));
        Assert.Equal("32×32", Item(doc, "A").SizeText);

        await doc.ThumbnailsTask;
        Assert.All(doc.Objects, o => Assert.NotNull(o.Thumbnail));
    }

    [AvaloniaFact]
    public async Task ASceneLevelChangeRendersThePreviewAgain()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var empty = (300 * doc.Image.Width) + 500;
        var before = doc.Image.Pixels[empty];

        doc.Scene.Backdrop = new NeoColor(0x7FFF);
        doc.Project.NotifyChanged(DocumentChangeScope.Scenes, doc.Scene);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(before, doc.Image.Pixels[empty]);
    }

    [AvaloniaFact]
    public async Task ClicksAndRubberBandSelectWithTheModifiers()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));

        doc.ClickAt(20, 20, CanvasSelectionMode.Replace);
        Assert.Equal(["A"], doc.SelectedObjects.Select(o => o.Object.Name));
        Assert.True(Item(doc, "A").IsSelected);

        doc.ClickAt(104, 52, CanvasSelectionMode.Add);
        Assert.Equal(["A", "B"], doc.SelectedObjects.Select(o => o.Object.Name));

        doc.ClickAt(20, 20, CanvasSelectionMode.Toggle);
        Assert.Equal(["B"], doc.SelectedObjects.Select(o => o.Object.Name));

        doc.ClickAt(300, 300, CanvasSelectionMode.Replace); // empty area
        Assert.False(doc.HasSelection);

        doc.SelectInRect(new PixelRect(90, 40, 40, 20), CanvasSelectionMode.Replace);
        Assert.Equal(["C", "B"], doc.SelectedObjects.Select(o => o.Object.Name));
        doc.SelectInRect(new PixelRect(0, 0, 30, 30), CanvasSelectionMode.Add);
        Assert.Equal(3, doc.SelectedObjects.Count);
        doc.SelectInRect(new PixelRect(118, 40, 30, 20), CanvasSelectionMode.Toggle);
        Assert.Equal(["B", "A"], doc.SelectedObjects.Select(o => o.Object.Name));

        doc.SelectAllCommand.Execute(null);
        Assert.Equal(4, doc.SelectedObjects.Count);
        Assert.Equal("4/4", doc.SelectionText[..3]);
        doc.ClearSelectionCommand.Execute(null);
        Assert.Empty(doc.SelectedObjects);

        // The list writes IsSelected (two-way binding): the document follows.
        Item(doc, "D").IsSelected = true;
        Item(doc, "C").IsSelected = true;
        Assert.Equal(["D", "C"], doc.SelectedObjects.Select(o => o.Object.Name));
        Item(doc, "D").IsSelected = false;
        Assert.Equal(["C"], doc.SelectedObjects.Select(o => o.Object.Name));
    }

    [AvaloniaFact]
    public async Task HiddenAndLockedObjectsAreNotPickedOnTheCanvas()
    {
        using var host = SceneTestKit.CreateHost();
        var objects = SceneTestKit.DefaultObjects();
        objects.Add(SceneTestKit.MakeObject(16, 16, columns: 2, tiles: 2, name: "TopLocked"));
        objects[^1].Locked = true;
        objects[1].Hidden = true; // B
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host), objects);

        // TopLocked covers A: the click goes through it.
        Assert.Same(Item(doc, "A"), doc.HitTest(20, 20));
        Assert.Null(doc.HitTest(104, 52));
        doc.SelectAllCommand.Execute(null);
        doc.SelectInRect(new PixelRect(0, 0, 320, 224), CanvasSelectionMode.Replace);
        Assert.DoesNotContain(doc.SelectedObjects, o => o.Object.Locked || o.Object.Hidden);
    }

    [AvaloniaFact]
    public async Task ADragPreviewsWithoutTouchingTheModelThenMakesOneUndoStep()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var undo = Undo(host);
        var a = Item(doc, "A").Object;
        var before = doc.Image.Pixels.ToArray();
        var undoCount = ((ProjectUndoStack)undo).Inner.UndoCount;

        var info = doc.BeginDrag(20, 20, CanvasSelectionMode.Replace);
        Assert.NotNull(info);
        Assert.Equal(new PixelRect(16, 16, 32, 32), info.MovingBounds);
        Assert.Contains(new PixelRect(100, 48, 16, 16), info.SnapTargets);
        Assert.Contains(new PixelRect(0, 0, 320, 224), info.SnapTargets);
        Assert.Contains(new PixelRect(16, 0, 288, 224), info.SnapTargets);
        Assert.Equal(["A"], doc.SelectedObjects.Select(o => o.Object.Name));

        doc.PreviewDrag(30, 10);
        Assert.Equal((16, 16), (a.X, a.Y));
        Assert.NotEqual(before, doc.Image.Pixels);
        Assert.Same(a, doc.Preview.GetObjectAt(50, 30));

        // Cancel (Escape): the picture comes back, nothing recorded.
        doc.EndDrag(0, 0, canceled: true);
        Assert.Equal(before, doc.Image.Pixels);
        Assert.Equal(undoCount, ((ProjectUndoStack)undo).Inner.UndoCount);

        Assert.NotNull(doc.BeginDrag(20, 20, CanvasSelectionMode.Replace));
        doc.PreviewDrag(10, 0);
        doc.PreviewDrag(30, 10);
        doc.EndDrag(30, 10, canceled: false);
        SceneTestKit.Flush();
        Assert.Equal((46, 26), (a.X, a.Y));
        Assert.Equal(undoCount + 1, ((ProjectUndoStack)undo).Inner.UndoCount);
        Assert.Equal("Move object", undo.UndoDescription);

        Assert.True(undo.Undo());
        SceneTestKit.Flush();
        Assert.Equal((16, 16), (a.X, a.Y));
        Assert.Equal(before, doc.Image.Pixels);
        Assert.True(undo.Redo());
        SceneTestKit.Flush();
        Assert.Equal((46, 26), (a.X, a.Y));
    }

    [AvaloniaFact]
    public async Task DraggingAnUnselectedObjectSelectsItAndLockedObjectsStayInPlace()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        Item(doc, "D").IsLocked = true;
        SceneTestKit.Flush();
        doc.Select(Item(doc, "D"));
        doc.Select(Item(doc, "B"), CanvasSelectionMode.Add);

        // Shift-drag on A adds it; the locked D is selected but does not move.
        Assert.NotNull(doc.BeginDrag(20, 20, CanvasSelectionMode.Add));
        doc.EndDrag(5, 5, canceled: false);
        SceneTestKit.Flush();
        Assert.Equal((21, 21), (Item(doc, "A").Object.X, Item(doc, "A").Object.Y));
        Assert.Equal((105, 53), (Item(doc, "B").Object.X, Item(doc, "B").Object.Y));
        Assert.Equal((200, 100), (Item(doc, "D").Object.X, Item(doc, "D").Object.Y));

        // Nothing movable: the drag is refused.
        doc.Select(Item(doc, "D"));
        Assert.Null(doc.BeginDrag(300, 300, CanvasSelectionMode.Replace));
    }

    [AvaloniaFact]
    public async Task ArrowMovesOfTheSameSelectionAreOneUndoStep()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var undo = (ProjectUndoStack)Undo(host);
        var count = undo.Inner.UndoCount;
        doc.Select(Item(doc, "B"));
        doc.Select(Item(doc, "C"), CanvasSelectionMode.Add);

        doc.Nudge(1, 0);
        doc.Nudge(8, 0);
        doc.Nudge(0, -1);
        SceneTestKit.Flush();
        Assert.Equal((109, 47), (Item(doc, "B").Object.X, Item(doc, "B").Object.Y));
        Assert.Equal((125, 47), (Item(doc, "C").Object.X, Item(doc, "C").Object.Y));
        Assert.Equal(count + 1, undo.Inner.UndoCount);

        // Another selection: a new step.
        doc.Select(Item(doc, "A"));
        doc.Nudge(-1, 0);
        Assert.Equal(count + 2, undo.Inner.UndoCount);

        undo.Undo();
        undo.Undo();
        SceneTestKit.Flush();
        Assert.Equal((100, 48), (Item(doc, "B").Object.X, Item(doc, "B").Object.Y));
        Assert.Equal((16, 16), (Item(doc, "A").Object.X, Item(doc, "A").Object.Y));
    }

    [AvaloniaFact]
    public async Task TheDisplayOrderChangesWithTheShortcutsAndTheList()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var undo = Undo(host);
        var original = Names(doc);

        doc.Select(Item(doc, "A"));
        doc.BringForwardCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(["B", "A", "C", "D"], Names(doc));
        Assert.Equal(["D", "C", "A", "B"], doc.Objects.Select(o => o.Object.Name));
        Assert.True(Item(doc, "A").IsSelected);

        doc.BringToFrontCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(["B", "C", "D", "A"], Names(doc));

        doc.SendBackwardCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(["B", "C", "A", "D"], Names(doc));

        doc.Select(Item(doc, "D"));
        doc.Select(Item(doc, "C"), CanvasSelectionMode.Add);
        doc.SendToBackCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(["C", "D", "B", "A"], Names(doc));

        // List drag: the selection (C, D) dropped before the first item of the list (front).
        doc.MoveSelectionInList(0);
        SceneTestKit.Flush();
        Assert.Equal(["B", "A", "C", "D"], Names(doc));
        Assert.Equal(["D", "C", "A", "B"], doc.Objects.Select(o => o.Object.Name));

        // Dropped after the last item: at the back.
        doc.Select(Item(doc, "A"));
        doc.MoveSelectionInList(doc.Objects.Count);
        SceneTestKit.Flush();
        Assert.Equal(["A", "B", "C", "D"], Names(doc));

        // No change (A is already at the back): no command.
        var undoStack = (ProjectUndoStack)undo;
        var count = undoStack.Inner.UndoCount;
        doc.SendToBackCommand.Execute(null);
        Assert.Equal(count, undoStack.Inner.UndoCount);

        // Six reorders, six undo steps.
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal("Reorder objects", undo.UndoDescription);
            undo.Undo();
        }

        SceneTestKit.Flush();
        Assert.Equal(original, Names(doc));
    }

    [AvaloniaFact]
    public async Task DeleteDuplicateHideLockAndRenameAreUndoable()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var undo = Undo(host);
        var initial = SceneTestKit.Snapshot(doc.Project);

        // Delete.
        doc.Select(Item(doc, "B"));
        doc.Select(Item(doc, "D"), CanvasSelectionMode.Add);
        doc.DeleteCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(["A", "C"], Names(doc));
        Assert.Empty(doc.SelectedObjects);
        Assert.Equal(2, doc.Objects.Count);
        undo.Undo();
        SceneTestKit.Flush();
        Assert.Equal(["A", "B", "C", "D"], Names(doc));
        undo.Redo();
        SceneTestKit.Flush();
        Assert.Equal(["A", "C"], Names(doc));
        undo.Undo();
        SceneTestKit.Flush();

        // Duplicate: copies after the source, moved by 8 px, new ids, selected.
        doc.Select(Item(doc, "A"));
        doc.DuplicateCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(["A", "A", "B", "C", "D"], Names(doc));
        var copy = doc.Scene.Objects[1];
        Assert.NotEqual(doc.Scene.Objects[0].Id, copy.Id);
        Assert.Equal((24, 24), (copy.X, copy.Y));
        Assert.Same(copy, Assert.Single(doc.SelectedObjects).Object);
        undo.Undo();
        SceneTestKit.Flush();
        Assert.Equal(4, doc.Scene.Objects.Count);

        // Hide / show, lock / unlock (toolbar and list toggles).
        doc.Select(Item(doc, "A"));
        doc.Select(Item(doc, "B"), CanvasSelectionMode.Add);
        doc.ToggleHiddenCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.True(Item(doc, "A").Object.Hidden && Item(doc, "B").Object.Hidden);
        Assert.Null(doc.Preview.GetObjectAt(20, 20));
        Assert.Equal("Hide objects", undo.UndoDescription);
        doc.ToggleHiddenCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.False(Item(doc, "A").Object.Hidden);
        Item(doc, "C").IsLocked = true;
        SceneTestKit.Flush();
        Assert.True(Item(doc, "C").Object.Locked);
        Assert.True(Item(doc, "C").IsLocked);

        // Rename (inline, F2): empty = no name (the index is the label).
        doc.Select(Item(doc, "D"));
        doc.BeginRenameCommand.Execute(null);
        var d = doc.SelectedObjects[0];
        Assert.True(d.IsRenaming);
        Assert.Equal("D", d.EditName);
        d.EditName = "  door ";
        doc.CommitRenameCommand.Execute(d);
        SceneTestKit.Flush();
        Assert.Equal("door", d.Object.Name);
        Assert.Equal("door", d.DisplayName);
        doc.BeginRenameCommand.Execute(d);
        d.EditName = "";
        doc.CommitRenameCommand.Execute(d);
        SceneTestKit.Flush();
        Assert.Null(d.Object.Name);
        Assert.Contains("3", d.DisplayName);
        doc.BeginRenameCommand.Execute(d);
        doc.CancelRenameCommand.Execute(d);
        Assert.False(d.IsRenaming);

        while (undo.CanUndo && SceneTestKit.Snapshot(doc.Project) != initial)
        {
            undo.Undo();
        }

        SceneTestKit.Flush();
        Assert.Equal(initial, SceneTestKit.Snapshot(doc.Project));
        Assert.Equal(["D", "C", "B", "A"], doc.Objects.Select(o => o.DisplayName));
    }

    [AvaloniaFact]
    public async Task CaptureObjectsDropAtThePointerOrAtTheirCapturePositionAsOneUndoStep()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host), []);
        var undo = Undo(host);
        var state = CaptureTestKit.CreateState();
        var objects = ObjectExtractor.Extract(state).Where(o => o.FirstSprite is 1 or 5).ToList();
        var payload = new CaptureObjectsPayload("cap", state, objects);
        var palettesBefore = doc.Project.Palettes.Count;
        Assert.True(SceneDocumentViewModel.CanDrop(payload));
        Assert.False(SceneDocumentViewModel.CanDrop("text"));

        // Dropped 40 px right, 8 px down of their capture position (dx, dy from the canvas DropBounds).
        Assert.True(doc.Drop(payload, 40, 8));
        SceneTestKit.Flush();
        Assert.Equal(2, doc.Scene.Objects.Count);
        Assert.Equal((56, 24), (doc.Scene.Objects[0].X, doc.Scene.Objects[0].Y));
        Assert.Equal((140, 56), (doc.Scene.Objects[1].X, doc.Scene.Objects[1].Y));
        Assert.Equal("cap", doc.Scene.Objects[0].Source?.Capture);
        Assert.Equal(2, doc.SelectedObjects.Count);
        Assert.True(doc.Project.Palettes.Count > palettesBefore);

        undo.Undo();
        SceneTestKit.Flush();
        Assert.Empty(doc.Scene.Objects);
        Assert.Empty(doc.Objects);
        Assert.Equal(palettesBefore, doc.Project.Palettes.Count);

        // Option: the capture position.
        doc.DropAtOriginalPosition = true;
        Assert.Equal(payload.Bounds, doc.GetDropBounds(payload, new PixelRect(1, 2, 3, 4)));
        Assert.True(doc.Drop(payload, 40, 8));
        SceneTestKit.Flush();
        Assert.Equal((16, 16), (doc.Scene.Objects[0].X, doc.Scene.Objects[0].Y));
        doc.DropAtOriginalPosition = false;
        Assert.Equal(new PixelRect(1, 2, 3, 4), doc.GetDropBounds(payload, new PixelRect(1, 2, 3, 4)));
    }

    [AvaloniaFact]
    public async Task BudgetsAreShownAndWarnWhenExceeded()
    {
        using var host = SceneTestKit.CreateHost();
        var scene = SceneTestKit.NewProject(host);
        var doc = await SceneTestKit.OpenSceneAsync(host, scene);
        var status = host.Services.GetRequiredService<IStatusService>();
        var monitor = host.Services.GetRequiredService<SceneStatusMonitor>();
        SceneTestKit.Flush();

        // 5 columns, palettes 1, 2, 3.
        Assert.Equal(new SceneBudget(5, 380, 3, 240), doc.Budget);
        Assert.False(doc.IsOverBudget);
        Assert.Equal("5/380 sprites · 3/240 palettes", doc.BudgetText);
        Assert.Equal(doc.BudgetText, status.Budgets);
        Assert.Equal(doc.Budget, monitor.Budget);

        // Palettes are counted by value: a duplicate of palette 1 used by a tile does not count.
        var duplicateId = doc.Project.Palettes.Add(SceneTestKit.MakePalette(1));
        var column = doc.Scene.Objects[1].Columns[0].Clone();
        column.Tiles[0] = column.Tiles[0] with { PaletteId = duplicateId };
        Undo(host).Execute(SetColumnsCommand.ForColumn(doc.Scene.Objects[1], 0, column));
        SceneTestKit.Flush();
        Assert.Equal(3, doc.Budget.Palettes);

        // 380 + 1 columns: exceeded, warning in the status bar.
        Undo(host).Execute(new AddObjectsCommand(scene, [SceneTestKit.MakeObject(0, 0, columns: 376)]));
        SceneTestKit.Flush();
        Assert.Equal(381, doc.Budget.Sprites);
        Assert.True(doc.IsOverBudget);
        Assert.StartsWith("⚠", status.Budgets);

        // The validator diagnostic (NSP010) appears in the journal.
        var journal = host.Services.GetRequiredService<JournalSink>();
        Assert.Contains(journal.Entries, e => e.Message.Contains("NSP010", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task UndoFromTheShellRefreshesTheDocument()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var image = doc.Image.Pixels.ToArray();
        doc.Select(Item(doc, "A"));
        doc.DeleteCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.NotEqual(image, doc.Image.Pixels);

        host.ViewModel.UndoCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Equal(4, doc.Objects.Count);
        Assert.Equal(image, doc.Image.Pixels);
    }

    [AvaloniaFact]
    public async Task TheActiveSceneDocumentIsTheTargetOfAddToScene()
    {
        using var host = SceneTestKit.CreateHost();
        var first = SceneTestKit.NewProject(host);
        var project = host.Services.GetRequiredService<IProjectSession>().Project!;
        var second = new Scene { Name = "second" };
        Undo(host).Execute(new AddSceneCommand(second));
        var doc = await SceneTestKit.OpenSceneAsync(host, second, []);
        var target = host.Services.GetRequiredService<ICaptureSceneTarget>();

        Assert.Same(second, target.GetTargetScene(project));
        Assert.NotSame(first, target.GetTargetScene(project));
        Assert.Same(doc, host.Services.GetRequiredService<IDocumentService>().ActiveDocument);
    }

    [AvaloniaFact]
    public async Task DoubleClickOnTheFixLayerOpensTheFixEditorWhenOneIsAvailable()
    {
        var fixRom = new byte[0x20000];
        new Random(3).NextBytes(fixRom);
        var fix = NeoGeo.Core.Rom.FixTileSet.FromRom(fixRom);
        var roms = new NeoGeo.Core.Rom.RomSet(SceneTestKit.Game, SceneTestKit.OpaqueTiles, fix, fix, NeoGeo.Core.Rom.ZoomRom.Default);
        var launcher = new RecordingFixEditorLauncher();
        using var host = SceneTestKit.CreateHost(roms, launcher);
        var scene = SceneTestKit.NewProject(host);
        var project = host.Services.GetRequiredService<IProjectSession>().Project!;
        project.Fix.Fill(FixLayer.MakeCell(0x20, 0));
        project.Fix[5, 10] = FixLayer.MakeCell(0x41, 0);
        var doc = await SceneTestKit.OpenSceneAsync(host, scene, []);

        var (x, y) = Enumerable.Range(40, 8).SelectMany(px => Enumerable.Range(64, 8).Select(py => (px, py))).First(p => doc.Preview.IsFixPixel(p.px, p.py));
        Assert.False(doc.TryOpenFixEditor(400, 300)); // outside the fix layer
        Assert.True(doc.TryOpenFixEditor(x, y));
        Assert.Equal([(5, 10)], launcher.Opened);

        doc.ShowFix = false;
        Assert.False(doc.TryOpenFixEditor(x, y));
        doc.ShowFix = true;
        launcher.IsAvailable = false; // the placeholder until T25
        Assert.False(doc.TryOpenFixEditor(x, y));
        Assert.Single(launcher.Opened);
    }

    [AvaloniaFact]
    public async Task WithoutRomTheSceneOpensWithAWarningAndObjectsArePickedByTheirBounds()
    {
        using var host = new ShellTestHost(configureServices: s =>
        {
            s.AddSingleton<ICaptureRomProvider>(new FakeRomProvider(error: "no ROM here"));
            s.AddSingleton<ICaptureFileDialogs>(new FakeCaptureFileDialogs());
            s.AddSingleton<ICaptureTrash>(new FolderTrash());
        });
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));

        Assert.Contains("no ROM here", doc.RomWarning);
        Assert.Null(doc.Preview.GetObjectAt(20, 20)); // nothing drawn
        Assert.Same(Item(doc, "A"), doc.HitTest(20, 20));
        Assert.All(doc.Objects, o => Assert.Null(o.Thumbnail));
    }
}
