using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>The scene inspector (single and multiple edits) and the "Scenes" section of the explorer.</summary>
public sealed class SceneInspectorAndPanelTests
{
    private static SceneObjectViewModel Item(SceneDocumentViewModel doc, string name) => doc.Objects.Single(o => o.Object.Name == name);

    private static ProjectUndoStack Undo(Shell.ShellTestHost host) => (ProjectUndoStack)host.Services.GetRequiredService<IProjectSession>().UndoStack;

    [AvaloniaFact]
    public async Task TheInspectorEditsOneObject()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var inspector = doc.Inspector;
        Assert.False(inspector.HasSelection);
        Assert.Contains("4", inspector.Header);

        var a = Item(doc, "A");
        doc.Select(a);
        Assert.True(inspector.IsSingle);
        Assert.Equal("A", inspector.Name);
        Assert.Equal(16, inspector.X);
        Assert.Equal(255, inspector.Zoom.ShrinkV);
        Assert.Equal(AutoAnim.None, inspector.Animation);
        Assert.Contains("32×32", inspector.Details);
        Assert.Equal(2, inspector.Columns.Count);
        Assert.Equal(2, inspector.Columns[0].Tiles.Count);
        Assert.Equal(15, inspector.Zoom.Columns[1].ShrinkH);

        var count = Undo(host).Inner.UndoCount;
        inspector.X = 40;
        inspector.Y = 20;
        inspector.Zoom.ShrinkV = 128;
        inspector.Name = "arch";
        SceneTestKit.Flush();
        Assert.Equal((40, 20, (byte)128, "arch"), (a.Object.X, a.Object.Y, a.Object.ShrinkV, a.Object.Name));
        Assert.Equal(count + 4, Undo(host).Inner.UndoCount);
        Assert.Equal(40, inspector.X); // reloaded from the model after the refresh

        // Zoom H of a column.
        inspector.Zoom.Columns[1].ShrinkH = 7;
        SceneTestKit.Flush();
        Assert.Equal(7, a.Object.Columns[1].ShrinkH);
        Assert.Equal("24×32", a.SizeText);

        // Tiles grid: select a tile, edit its palette, flips, animation and number.
        inspector.SelectTileCommand.Execute(inspector.Columns[1].Tiles[1]);
        Assert.True(inspector.HasSelectedTile);
        Assert.Equal(1, inspector.TilePalette);
        Assert.Equal("00004", inspector.TileNumber);
        inspector.TilePalette = 3;
        inspector.TileFlipH = true;
        inspector.TileAnimation = AutoAnim.ThreeBit;
        inspector.TileNumber = "$1A";
        SceneTestKit.Flush();
        Assert.Equal(new SpriteTileRef(0x1A, 3, FlipH: true, Anim: AutoAnim.ThreeBit), a.Object.Columns[1].Tiles[1]);
        Assert.Equal(new SpriteTileRef(1, 1), a.Object.Columns[0].Tiles[0]);
        Assert.Equal((1, 1), (inspector.SelectedTile!.Column, inspector.SelectedTile.Row)); // kept across refreshes
        Assert.Contains("A3", inspector.SelectedTile.Flags);
        Assert.Null(inspector.Animation); // mixed now

        // Animation for every tile.
        inspector.Animation = AutoAnim.TwoBit;
        SceneTestKit.Flush();
        Assert.All(a.Object.Columns.SelectMany(c => c.Tiles), t => Assert.Equal(AutoAnim.TwoBit, t.Anim));

        // Invalid tile number: ignored.
        inspector.TileNumber = "zz";
        SceneTestKit.Flush();
        Assert.Equal(0x1Au, a.Object.Columns[1].Tiles[1].Tile);
    }

    [AvaloniaFact]
    public async Task TheInspectorEditsSeveralObjectsInOneStep()
    {
        using var host = SceneTestKit.CreateHost();
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host));
        var inspector = doc.Inspector;
        doc.Select(Item(doc, "B"));
        doc.Select(Item(doc, "C"), CanvasSelectionMode.Add);
        Assert.False(inspector.IsSingle);
        Assert.Contains("2", inspector.Header);
        Assert.Null(inspector.X); // 100 and 116
        Assert.Equal(48, inspector.Y);
        Assert.Null(inspector.Name);
        Assert.Empty(inspector.Columns);

        var count = Undo(host).Inner.UndoCount;
        inspector.X = 64;
        SceneTestKit.Flush();
        Assert.Equal((64, 64), (Item(doc, "B").Object.X, Item(doc, "C").Object.X));
        Assert.Equal(count + 1, Undo(host).Inner.UndoCount);
        Assert.Equal("Edit objects", Undo(host).UndoDescription);

        inspector.Hidden = true;
        SceneTestKit.Flush();
        Assert.True(Item(doc, "B").Object.Hidden && Item(doc, "C").Object.Hidden);
        Item(doc, "C").IsHidden = false;
        SceneTestKit.Flush();
        Assert.Null(inspector.Hidden); // mixed

        inspector.Animation = AutoAnim.ThreeBit;
        SceneTestKit.Flush();
        Assert.Equal("Edit animation", Undo(host).UndoDescription);
        Assert.Equal(AutoAnim.ThreeBit, Item(doc, "B").Object.Columns[0].Tiles[0].Anim);

        Undo(host).Undo();
        SceneTestKit.Flush();
        Assert.Equal(AutoAnim.None, Item(doc, "C").Object.Columns[0].Tiles[0].Anim);
    }

    [AvaloniaFact]
    public async Task TheScenesSectionCreatesRenamesDuplicatesAndDeletesScenes()
    {
        using var host = SceneTestKit.CreateHost();
        var first = SceneTestKit.NewProject(host);
        var project = host.Services.GetRequiredService<IProjectSession>().Project!;
        var panel = host.Services.GetRequiredService<ScenesPanelViewModel>();
        var documents = host.Services.GetRequiredService<IDocumentService>();
        var undo = Undo(host);
        Assert.Equal([first], panel.Items.Select(i => i.Scene));
        Assert.Equal(10, panel.Order);
        Assert.True(panel.HasProject);

        // New: unique name, opened.
        panel.NewSceneCommand.Execute(null);
        Assert.Equal(["scene", "scene2"], project.Scenes.Select(s => s.Name));
        var created = project.Scenes[1];
        Assert.Same(created, panel.SelectedItem?.Scene);
        Assert.Same(created, ((SceneDocumentViewModel)documents.ActiveDocument!).Scene);

        // Undo of the creation closes its document.
        undo.Undo();
        SceneTestKit.Flush();
        Assert.Single(project.Scenes);
        Assert.Single(panel.Items);
        Assert.Null(documents.Find(SceneDocumentViewModel.GetDocumentId(created)));
        undo.Redo();

        // Rename: refused when empty or taken.
        panel.SelectedItem = panel.Items[1];
        panel.BeginRenameCommand.Execute(null);
        Assert.True(panel.Items[1].IsRenaming);
        panel.Items[1].EditName = "scene";
        panel.CommitRenameCommand.Execute(panel.Items[1]);
        Assert.Equal("scene2", created.Name);
        panel.BeginRenameCommand.Execute(null);
        panel.Items[1].EditName = " boss ";
        panel.CommitRenameCommand.Execute(panel.Items[1]);
        Assert.Equal("boss", created.Name);
        Assert.Equal("boss", panel.Items[1].Name);
        var doc = panel.OpenScene(created);
        Assert.Contains("boss", doc.Title);

        // Duplicate: deep copy with new ids, after the source.
        await SceneTestKit.OpenSceneAsync(host, first);
        panel.SelectedItem = panel.Items[0];
        panel.DuplicateCommand.Execute(null);
        Assert.Equal(["scene", "scene_copy", "boss"], project.Scenes.Select(s => s.Name));
        var copy = project.Scenes[1];
        Assert.Equal(first.Objects.Count, copy.Objects.Count);
        Assert.DoesNotContain(copy.Objects, o => first.Objects.Any(f => f.Id == o.Id));
        Assert.Contains("4", panel.Items[1].SummaryText);

        // Delete: undoable, closes the document.
        panel.SelectedItem = panel.Items[2];
        panel.DeleteCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.DoesNotContain(created, project.Scenes);
        Assert.Null(documents.Find(SceneDocumentViewModel.GetDocumentId(created)));
        undo.Undo();
        SceneTestKit.Flush();
        Assert.Equal(["scene", "scene_copy", "boss"], project.Scenes.Select(s => s.Name));

        // Opening twice activates the same document.
        Assert.Same(panel.OpenScene(first), panel.OpenScene(first));
    }

    [AvaloniaFact]
    public async Task ClosingTheProjectEmptiesTheSection()
    {
        using var host = SceneTestKit.CreateHost();
        SceneTestKit.NewProject(host);
        var panel = host.Services.GetRequiredService<ScenesPanelViewModel>();
        Assert.Single(panel.Items);

        host.Services.GetRequiredService<IProjectSession>().Close();
        await Task.Yield();
        Assert.Empty(panel.Items);
        Assert.False(panel.HasProject);
        Assert.False(panel.NewSceneCommand.CanExecute(null));
        Assert.Null(host.Services.GetRequiredService<IStatusService>().Budgets);
    }
}
