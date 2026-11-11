using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;

namespace NeoGeo.Core.Tests.Project.Commands;

public class DocumentCommandTests
{
    /// <summary>Executes, undoes, redoes and undoes again, comparing the serialized document at each step.</summary>
    private static (NeoProject Project, UndoStack Stack) AssertDoUndoRedo(Func<NeoProject, IDocumentCommand> create, NeoProject? project = null)
    {
        project ??= ProjectSamples.BuildExample();
        var stack = new UndoStack(project);
        var before = ProjectSerializer.Serialize(project);

        stack.Execute(create(project));
        var after = ProjectSerializer.Serialize(project);
        Assert.NotEqual(before, after);

        Assert.True(stack.Undo());
        Assert.Equal(before, ProjectSerializer.Serialize(project));
        Assert.True(stack.Redo());
        Assert.Equal(after, ProjectSerializer.Serialize(project));
        Assert.True(stack.Undo());
        Assert.Equal(before, ProjectSerializer.Serialize(project));
        Assert.True(stack.Redo());
        return (project, stack);
    }

    private static SpriteObject NewObject(int x, uint tile, int paletteId)
    {
        var obj = new SpriteObject { X = x, Y = 32, Name = "obj" + x };
        obj.Columns.Add(new SpriteColumn());
        obj.Columns[0].Tiles.Add(new SpriteTileRef(tile, paletteId));
        return obj;
    }

    [Fact]
    public void AddObjectsAtTheEndAndAtAnIndex()
    {
        var (p, _) = AssertDoUndoRedo(p => new AddObjectsCommand(p.Scenes[0], [NewObject(1, 10, 1), NewObject(2, 11, 2)]));
        Assert.Equal(["ship", null, "obj1", "obj2"], p.Scenes[0].Objects.Select(o => o.Name));

        (p, _) = AssertDoUndoRedo(p => new AddObjectsCommand(p.Scenes[0], [NewObject(3, 12, 1)], index: 1));
        Assert.Equal(["ship", "obj3", null], p.Scenes[0].Objects.Select(o => o.Name));
    }

    [Fact]
    public void AddingAnObjectAlreadyInTheSceneFailsWithoutChange()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var before = ProjectSerializer.Serialize(p);
        Assert.Throws<InvalidOperationException>(() => stack.Execute(new AddObjectsCommand(p.Scenes[0], [p.Scenes[0].Objects[0]])));
        Assert.Equal(before, ProjectSerializer.Serialize(p));
        Assert.False(stack.CanUndo);
        Assert.False(stack.IsModified);
    }

    [Fact]
    public void RemoveNonContiguousObjectsRestoresTheirPositions()
    {
        var p = ProjectSamples.BuildExample();
        p.Scenes[0].Objects.Add(NewObject(5, 20, 2));
        var objects = p.Scenes[0].Objects;
        var ship = objects[0];
        var last = objects[2];

        AssertDoUndoRedo(p => new RemoveObjectsCommand(p.Scenes[0], [last, ship]), p);
        Assert.Single(objects);
        Assert.Null(objects[0].Name);
    }

    [Fact]
    public void MoveObjects()
    {
        var (p, _) = AssertDoUndoRedo(p => new MoveObjectsCommand(p.Scenes[0], p.Scenes[0].Objects, 5, -3));
        Assert.Equal((197, 13), (p.Scenes[0].Objects[0].X, p.Scenes[0].Objects[0].Y));
        Assert.Equal((5, -11), (p.Scenes[0].Objects[1].X, p.Scenes[0].Objects[1].Y));
    }

    [Fact]
    public void ReorderObjects()
    {
        var p = ProjectSamples.BuildExample();
        p.Scenes[0].Objects.Add(NewObject(5, 20, 2));
        var ship = p.Scenes[0].Objects[0];

        AssertDoUndoRedo(p => ReorderObjectsCommand.MoveTo(p.Scenes[0], [ship], int.MaxValue), p);
        Assert.Equal([null, "obj5", "ship"], p.Scenes[0].Objects.Select(o => o.Name));

        Assert.Throws<InvalidOperationException>(() => new UndoStack(p).Execute(new ReorderObjectsCommand(p.Scenes[0], [ship])));
    }

    [Fact]
    public void SetObjectProperties()
    {
        var (p, _) = AssertDoUndoRedo(p =>
        {
            var obj = p.Scenes[0].Objects[0];
            return new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { Name = "boss", ShrinkV = 10, Hidden = true, Source = null });
        });
        var o = p.Scenes[0].Objects[0];
        Assert.Equal(("boss", (byte)10, true, (SpriteSource?)null), (o.Name, o.ShrinkV, o.Hidden, o.Source));
    }

    [Fact]
    public void SetColumnProperties()
    {
        var (p, _) = AssertDoUndoRedo(p =>
        {
            var obj = p.Scenes[0].Objects[0];
            var column = obj.Columns[1].Clone();
            column.ShrinkH = 3;
            column.Tiles[0] = column.Tiles[0] with { FlipV = true, PaletteId = 0 };
            return SetColumnsCommand.ForColumn(obj, 1, column);
        });
        Assert.Equal((byte)3, p.Scenes[0].Objects[0].Columns[1].ShrinkH);
    }

    [Fact]
    public void AddAndRemoveColumns()
    {
        var (p, _) = AssertDoUndoRedo(p =>
        {
            var obj = p.Scenes[0].Objects[0];
            return new SetColumnsCommand(obj, [.. obj.Columns, obj.Columns[0]]);
        });
        Assert.Equal(3, p.Scenes[0].Objects[0].Columns.Count);

        (p, _) = AssertDoUndoRedo(p => new SetColumnsCommand(p.Scenes[0].Objects[0], [p.Scenes[0].Objects[0].Columns[1]]));
        Assert.Equal((byte)14, Assert.Single(p.Scenes[0].Objects[0].Columns).ShrinkH);
    }

    [Fact]
    public void SetFixCellAreaAndFill()
    {
        var (p, _) = AssertDoUndoRedo(_ => SetFixCellsCommand.Cell(3, 4, FixLayer.MakeCell(0x123, 2)));
        Assert.Equal(FixLayer.MakeCell(0x123, 2), p.Fix[3, 4]);

        (p, _) = AssertDoUndoRedo(_ => SetFixCellsCommand.Area(38, 30, 2, 2, [1, 2, 3, 4]));
        Assert.Equal([1, 2, 3, 4], new[] { p.Fix[38, 30], p.Fix[39, 30], p.Fix[38, 31], p.Fix[39, 31] });

        (p, _) = AssertDoUndoRedo(_ => SetFixCellsCommand.Fill(0, 0, FixLayer.Columns, FixLayer.Rows, 0x1020));
        Assert.All(p.Fix.Cells.ToArray(), c => Assert.Equal(0x1020, c));

        Assert.Throws<ArgumentOutOfRangeException>(() => SetFixCellsCommand.Area(39, 0, 2, 1, [1, 2]));
    }

    [Fact]
    public void SetColor()
    {
        var (p, _) = AssertDoUndoRedo(_ => new SetColorCommand(2, 15, new NeoColor(0x7FFF)));
        Assert.Equal(new NeoColor(0x7FFF), p.Palettes.GetById(2).Palette[15]);
    }

    [Fact]
    public void AddPaletteKeepsItsIdOnRedo()
    {
        AddPaletteCommand? command = null;
        var (p, _) = AssertDoUndoRedo(_ => command = new AddPaletteCommand(new Palette(ProjectSamples.Words(0x1234)), "new"));
        Assert.Equal(3, command!.PaletteId);
        Assert.Equal([0, 1, 2, 3], p.Palettes.Select(e => e.Id));
        Assert.Equal("new", p.Palettes.GetById(3).Name);
    }

    [Fact]
    public void MergePalettesRemapsReferencesAndRestoresThem()
    {
        var p = ProjectSamples.BuildExample();
        p.Palettes.Add(new Palette(ProjectSamples.Words(0x0F0F)), "extra");
        p.Fix.SetPaletteId(5, 3);
        AssertDoUndoRedo(_ => new MergePalettesCommand(0, [1, 3]), p);

        Assert.Equal([0, 2], p.Palettes.Select(e => e.Id));
        Assert.All(p.Fix.PaletteIds.ToArray(), id => Assert.Equal(0, id));
        var tiles = p.Scenes.SelectMany(s => s.Objects).SelectMany(o => o.Columns).SelectMany(c => c.Tiles).ToList();
        Assert.All(tiles, t => Assert.Contains(t.PaletteId, new[] { 0, 2 }));
        Assert.Equal(3, tiles.Count(t => t.PaletteId == 0));
        Assert.DoesNotContain(ProjectValidator.Validate(p), d => d.Severity == DiagnosticSeverity.Error);

        Assert.Throws<ArgumentException>(() => new MergePalettesCommand(2, [2]));
        Assert.Throws<InvalidOperationException>(() => new UndoStack(p).Execute(new MergePalettesCommand(2, [1])));
    }

    [Fact]
    public void CompositeCommandUndoesAsOneAndRollsBackOnFailure()
    {
        var (p, stack) = AssertDoUndoRedo(p =>
        {
            var add = new AddPaletteCommand(new Palette(ProjectSamples.Words(0x2222)));
            return new CompositeCommand("Paste", [add, new AddObjectsCommand(p.Scenes[1], [NewObject(9, 1, 3)])]);
        });
        Assert.Equal(1, stack.UndoCount);
        Assert.Equal("Paste", stack.UndoDescription);
        Assert.Single(p.Scenes[1].Objects);

        var before = ProjectSerializer.Serialize(p);
        var failing = new CompositeCommand("Bad", [new SetColorCommand(0, 0, new NeoColor(1)), new SetColorCommand(42, 0, new NeoColor(1))]);
        Assert.Throws<KeyNotFoundException>(() => stack.Execute(failing));
        Assert.Equal(before, ProjectSerializer.Serialize(p));
        Assert.Equal(1, stack.UndoCount);
    }

    [Fact]
    public void ObjectCommandsNotifyTheDocument()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var events = new List<DocumentChangedEventArgs>();
        p.DocumentChanged += (_, e) => events.Add(e);

        stack.Execute(new MoveObjectsCommand(p.Scenes[0], [p.Scenes[0].Objects[0]], 1, 1));
        stack.Undo();
        var obj = p.Scenes[0].Objects[1];
        stack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { Locked = false }));
        stack.Execute(new MergePalettesCommand(2, [1]));

        Assert.Equal(DocumentChangeScope.Objects, events[0].Scope);
        Assert.Same(p.Scenes[0], events[0].Target);
        Assert.Same(p.Scenes[0], events[1].Target);
        Assert.Same(obj, events[2].Target);
        Assert.Contains(events, e => e.Scope == DocumentChangeScope.Palettes);
        Assert.Contains(events, e => e.Scope == DocumentChangeScope.FixLayer);
        Assert.Contains(events.Skip(3), e => e.Scope == DocumentChangeScope.Objects && e.Target == p.Scenes[0]);
    }

    [Fact]
    public void LongHistoryUndoesAndRedoesExactly()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var states = new List<string> { ProjectSerializer.Serialize(p) };
        var scene = p.Scenes[0];
        var ship = scene.Objects[0];
        var added = NewObject(40, 99, 1);

        void Run(IDocumentCommand c)
        {
            stack.Execute(c);
            states.Add(ProjectSerializer.Serialize(p));
        }

        Run(new AddObjectsCommand(scene, [added]));
        Run(new SetColumnsCommand(added, [added.Columns[0], added.Columns[0], added.Columns[0]]));
        Run(new MoveObjectsCommand(scene, [ship, added], 3, 4));
        var newPalette = new AddPaletteCommand(new Palette(ProjectSamples.Words(0x3333)));
        Run(newPalette);
        Run(SetColumnsCommand.ForColumn(added, 2, new SpriteColumn { Tiles = { new SpriteTileRef(7, newPalette.PaletteId) } }));
        Run(new MergePalettesCommand(newPalette.PaletteId, [1]));
        Run(new SetColorCommand(newPalette.PaletteId, 1, new NeoColor(0x1111)));
        Run(SetFixCellsCommand.Fill(1, 1, 3, 3, 0x2001));
        Run(ReorderObjectsCommand.MoveTo(scene, [added], 0));
        Run(new SetColumnsCommand(added, [added.Columns[2]]));
        Run(new RemoveObjectsCommand(scene, [ship]));

        for (var i = states.Count - 2; i >= 0; i--)
        {
            Assert.True(stack.Undo());
            Assert.Equal(states[i], ProjectSerializer.Serialize(p));
        }

        Assert.False(stack.Undo());
        for (var i = 1; i < states.Count; i++)
        {
            Assert.True(stack.Redo());
            Assert.Equal(states[i], ProjectSerializer.Serialize(p));
        }

        Assert.False(stack.Redo());
    }
}
