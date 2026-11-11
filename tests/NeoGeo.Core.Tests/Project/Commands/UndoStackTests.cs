using System.ComponentModel;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;

namespace NeoGeo.Core.Tests.Project.Commands;

public class UndoStackTests
{
    private static MoveObjectsCommand Move(NeoProject p, int dx, int dy, object? key = null, int objectIndex = 0) =>
        new(p.Scenes[0], [p.Scenes[0].Objects[objectIndex]], dx, dy) { MergeKey = key };

    [Fact]
    public void ConsecutiveMovesWithTheSameKeyMerge()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var before = ProjectSerializer.Serialize(p);
        var drag = new object();

        stack.Execute(Move(p, 1, 0, drag));
        stack.Execute(Move(p, 2, 3, drag));
        stack.Execute(Move(p, 4, -1, drag));
        var after = ProjectSerializer.Serialize(p);

        Assert.Equal(1, stack.UndoCount);
        Assert.Equal((199, 18), (p.Scenes[0].Objects[0].X, p.Scenes[0].Objects[0].Y));
        Assert.True(stack.Undo());
        Assert.Equal(before, ProjectSerializer.Serialize(p));
        Assert.False(stack.CanUndo);
        Assert.True(stack.Redo());
        Assert.Equal(after, ProjectSerializer.Serialize(p));
    }

    [Fact]
    public void MovesWithoutKeyOrWithDifferentKeysOrObjectsStaySeparate()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var drag = new object();

        stack.Execute(Move(p, 1, 0));
        stack.Execute(Move(p, 1, 0));
        stack.Execute(Move(p, 1, 0, drag));
        stack.Execute(Move(p, 1, 0, new object()));
        stack.Execute(Move(p, 1, 0, drag)); // not consecutive with the first drag command
        stack.Execute(Move(p, 1, 0, drag, objectIndex: 1)); // other object
        var obj = p.Scenes[0].Objects[1];
        stack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { X = 50 }) { MergeKey = drag }); // other type

        Assert.Equal(7, stack.UndoCount);
    }

    [Fact]
    public void SliderEditsOfPropertiesColumnsColorsAndFixCellsMerge()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var before = ProjectSerializer.Serialize(p);
        var obj = p.Scenes[0].Objects[0];

        var k1 = new object();
        for (var v = 250; v >= 200; v -= 10)
        {
            stack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { ShrinkV = (byte)v }) { MergeKey = k1 });
        }

        var k2 = new object();
        for (byte s = 14; s > 10; s--)
        {
            var column = obj.Columns[0].Clone();
            column.ShrinkH = s;
            var edit = SetColumnsCommand.ForColumn(obj, 0, column);
            edit.MergeKey = k2;
            stack.Execute(edit);
        }

        var k3 = new object();
        stack.Execute(new SetColorCommand(1, 3, new NeoColor(0x1234)) { MergeKey = k3 });
        stack.Execute(new SetColorCommand(1, 4, new NeoColor(0x2345)) { MergeKey = k3 });
        stack.Execute(new SetColorCommand(1, 3, new NeoColor(0x3456)) { MergeKey = k3 });

        var k4 = new object();
        stack.Execute(SetFixCellsCommand.Cell(0, 2, 0x1111)); // no key: not merged with the next one
        stack.Execute(new SetFixCellsCommand([new FixCellEdit(0, 2, 0x2222), new FixCellEdit(1, 2, 0x3333)]) { MergeKey = k4 });
        stack.Execute(new SetFixCellsCommand([new FixCellEdit(1, 2, 0x4444), new FixCellEdit(2, 2, 0x5555)]) { MergeKey = k4 });

        Assert.Equal((byte)200, obj.ShrinkV);
        Assert.Equal(new NeoColor(0x3456), p.Palettes.GetById(1).Palette[3]);
        Assert.Equal(new NeoColor(0x2345), p.Palettes.GetById(1).Palette[4]);
        Assert.Equal([0x2222, 0x4444, 0x5555], new[] { p.Fix[0, 2], p.Fix[1, 2], p.Fix[2, 2] });
        Assert.Equal((byte)11, obj.Columns[0].ShrinkH);
        Assert.Equal(5, stack.UndoCount); // properties, columns, colors, fix cell, fix stroke

        while (stack.Undo())
        {
        }

        Assert.Equal(before, ProjectSerializer.Serialize(p));
    }

    [Fact]
    public void FixBrushStrokeUndoRestoresTheCellsBeforeTheStroke()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var original = p.Fix[0, 2];
        stack.Execute(SetFixCellsCommand.Cell(5, 5, 0x0001));
        var afterFirst = ProjectSerializer.Serialize(p);

        var stroke = new object();
        stack.Execute(new SetFixCellsCommand([new FixCellEdit(0, 2, 0x0AAA)]) { MergeKey = stroke });
        stack.Execute(new SetFixCellsCommand([new FixCellEdit(0, 2, 0x0BBB), new FixCellEdit(1, 2, 0x0CCC)]) { MergeKey = stroke });
        Assert.Equal(2, stack.UndoCount);

        stack.Undo();
        Assert.Equal(afterFirst, ProjectSerializer.Serialize(p));
        Assert.Equal(original, p.Fix[0, 2]);
        stack.Redo();
        Assert.Equal((ushort)0x0BBB, p.Fix[0, 2]);
        Assert.Equal((ushort)0x0CCC, p.Fix[1, 2]);
    }

    [Fact]
    public void ModifiedFlagFollowsTheSavePoint()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        Assert.False(stack.IsModified);

        stack.Execute(Move(p, 1, 0));
        Assert.True(stack.IsModified);
        stack.MarkSaved();
        Assert.False(stack.IsModified);

        stack.Execute(Move(p, 1, 0));
        Assert.True(stack.IsModified);
        stack.Undo();
        Assert.False(stack.IsModified);
        stack.Undo();
        Assert.True(stack.IsModified);
        stack.Redo();
        Assert.False(stack.IsModified);

        // The saved state is in the redo branch: a new command makes it unreachable.
        stack.Undo();
        stack.Execute(Move(p, 0, 1));
        Assert.True(stack.IsModified);
        stack.Undo();
        Assert.True(stack.IsModified);
    }

    [Fact]
    public void MergingNeverCrossesTheSavePoint()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var drag = new object();
        stack.Execute(Move(p, 1, 0, drag));
        stack.MarkSaved();
        stack.Execute(Move(p, 1, 0, drag));

        Assert.Equal(2, stack.UndoCount);
        Assert.True(stack.IsModified);
        stack.Undo();
        Assert.False(stack.IsModified);
    }

    [Fact]
    public void LimitDropsTheOldestCommands()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p, limit: 3);
        stack.MarkSaved();
        for (var i = 0; i < 5; i++)
        {
            stack.Execute(Move(p, 1, 0));
        }

        Assert.Equal(3, stack.UndoCount);
        while (stack.Undo())
        {
        }

        Assert.Equal(194, p.Scenes[0].Objects[0].X); // two moves could not be undone
        Assert.True(stack.IsModified); // the saved state was trimmed away

        stack.Limit = 1;
        Assert.Equal(0, stack.UndoCount);
        Assert.Equal(3, stack.RedoCount); // the limit only applies to the undo side
        Assert.Throws<ArgumentOutOfRangeException>(() => stack.Limit = 0);
        Assert.Equal(UndoStack.DefaultLimit, new UndoStack(p).Limit);
    }

    [Fact]
    public void ClearKeepsTheModifiedState()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        stack.Execute(Move(p, 1, 0));
        stack.Clear();
        Assert.False(stack.CanUndo);
        Assert.True(stack.IsModified);
        stack.MarkSaved();
        stack.Clear();
        Assert.False(stack.IsModified);
    }

    [Fact]
    public void ExecuteDiscardsTheRedoHistory()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        stack.Execute(Move(p, 1, 0));
        stack.Undo();
        Assert.True(stack.CanRedo);
        Assert.Equal("Move object", stack.RedoDescription);
        stack.Execute(Move(p, 0, 1));
        Assert.False(stack.CanRedo);
        Assert.Equal("Move object", stack.UndoDescription);
        Assert.False(stack.Redo());
    }

    [Fact]
    public void StateChangesAreNotified()
    {
        var p = ProjectSamples.BuildExample();
        var stack = new UndoStack(p);
        var names = new List<string?>();
        var changed = 0;
        ((INotifyPropertyChanged)stack).PropertyChanged += (_, e) => names.Add(e.PropertyName);
        stack.Changed += (_, _) => changed++;

        stack.Execute(Move(p, 1, 0));
        stack.Undo();
        stack.Redo();
        stack.MarkSaved();

        Assert.Equal(4, changed);
        Assert.Contains(nameof(UndoStack.CanUndo), names);
        Assert.Contains(nameof(UndoStack.IsModified), names);
        Assert.Contains(nameof(UndoStack.UndoDescription), names);
    }
}
