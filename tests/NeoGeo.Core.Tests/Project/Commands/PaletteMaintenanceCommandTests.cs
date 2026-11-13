using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;

namespace NeoGeo.Core.Tests.Project.Commands;

public class PaletteMaintenanceCommandTests
{
    private static void AssertDoUndoRedo(NeoProject project, IDocumentCommand command)
    {
        var stack = new UndoStack(project);
        var before = ProjectSerializer.Serialize(project);
        stack.Execute(command);
        var after = ProjectSerializer.Serialize(project);
        Assert.NotEqual(before, after);
        Assert.True(stack.Undo());
        Assert.Equal(before, ProjectSerializer.Serialize(project));
        Assert.True(stack.Redo());
        Assert.Equal(after, ProjectSerializer.Serialize(project));
    }

    /// <summary>Colors of every tile and fix slot, resolved through the table (what the renderer sees).</summary>
    private static List<Palette> ResolvedColors(NeoProject p) =>
    [
        .. p.Fix.PaletteIds.ToArray().Select(id => p.Palettes.GetById(id).Palette),
        .. p.Scenes.SelectMany(s => s.Objects).SelectMany(o => o.Columns).SelectMany(c => c.Tiles)
            .Select(t => p.Palettes.GetById(t.PaletteId).Palette),
    ];

    [Fact]
    public void SetPaletteReplacesTheColors()
    {
        var p = ProjectSamples.BuildExample();
        var palette = new Palette(ProjectSamples.Words(0x1357));
        AssertDoUndoRedo(p, new SetPaletteCommand(2, palette));
        Assert.Equal(palette, p.Palettes.GetById(2).Palette);
    }

    [Fact]
    public void SetFixPaletteChangesOneSlot()
    {
        var p = ProjectSamples.BuildExample();
        AssertDoUndoRedo(p, new SetFixPaletteCommand(3, 2));
        Assert.Equal(2, p.Fix.GetPaletteId(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SetFixPaletteCommand(16, 0));
        Assert.Throws<InvalidOperationException>(() => new UndoStack(p).Execute(new SetFixPaletteCommand(0, 99)));
    }

    [Fact]
    public void RemoveUnusedPalettesRestoresIdsAndPositions()
    {
        var p = ProjectSamples.BuildExample();
        var a = p.Palettes.Add(new Palette(ProjectSamples.Words(0x0F0F)), "a");
        var b = p.Palettes.Add(new Palette(ProjectSamples.Words(0x0E0E)));
        Assert.Equal([a, b], PaletteMaintenance.FindUnused(p));

        AssertDoUndoRedo(p, PaletteMaintenance.CreateRemoveUnusedCommand(p)!);
        Assert.Equal([0, 1, 2], p.Palettes.Select(e => e.Id));
        Assert.Empty(PaletteMaintenance.FindUnused(p));
        Assert.Null(PaletteMaintenance.CreateRemoveUnusedCommand(p));

        // A used palette is refused, without change.
        var before = ProjectSerializer.Serialize(p);
        Assert.Throws<InvalidOperationException>(() => new UndoStack(p).Execute(new RemovePalettesCommand([1])));
        Assert.Equal(before, ProjectSerializer.Serialize(p));
    }

    [Fact]
    public void MergeDuplicatesKeepsTheRenderingAndReducesTheTable()
    {
        var p = ProjectSamples.BuildExample();
        var dup1 = p.Palettes.Add(new Palette(ProjectSamples.Words(0x8421)), "dup of 1");
        var dup2 = p.Palettes.Add(new Palette(ProjectSamples.Words(0x4210)));
        var dup0 = p.Palettes.Add(new Palette(ProjectSamples.Words(0x0000)));
        p.Fix.SetPaletteId(4, dup1);
        p.Fix.SetPaletteId(5, dup0);
        var tiles = p.Scenes[0].Objects[0].Columns[0].Tiles;
        tiles[0] = tiles[0] with { PaletteId = dup2 };

        Assert.Equal([[0, dup0], [1, dup1], [2, dup2]], PaletteMaintenance.FindDuplicateGroups(p));
        var colors = ResolvedColors(p);
        var count = p.Palettes.Count;

        AssertDoUndoRedo(p, PaletteMaintenance.CreateMergeDuplicatesCommand(p)!);

        Assert.Equal(count - 3, p.Palettes.Count);
        Assert.Equal(colors, ResolvedColors(p));
        Assert.Empty(PaletteMaintenance.FindDuplicateGroups(p));
        Assert.Null(PaletteMaintenance.CreateMergeDuplicatesCommand(p));
        Assert.DoesNotContain(ProjectValidator.Validate(p), d => d.Severity == DiagnosticSeverity.Error);
    }
}
