using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Tests.Project;

public class ProjectModelTests
{
    [Fact]
    public void PaletteTableAssignsStableIdsAndFindsByValue()
    {
        var p = new NeoProject();
        var a = new Palette(ProjectSamples.Words(1));
        var b = new Palette(ProjectSamples.Words(2));
        Assert.Equal(0, p.Palettes.Add(a));
        Assert.Equal(1, p.Palettes.Add(b, "b"));
        Assert.Equal(0, p.Palettes.GetOrAdd(new Palette(ProjectSamples.Words(1))));
        Assert.Equal(2, p.Palettes.Count);

        Assert.True(p.Palettes.Remove(0));
        Assert.False(p.Palettes.Contains(0));
        Assert.Equal(2, p.Palettes.Add(a)); // ids are never reused while higher ids exist
        Assert.Equal("b", p.Palettes.GetById(1).Name);
        Assert.True(p.Palettes.TryFind(b, out var id));
        Assert.Equal(1, id);
        Assert.Throws<ArgumentException>(() => p.Palettes.Insert(0, 1, a));
        Assert.Throws<KeyNotFoundException>(() => p.Palettes.GetById(42));
    }

    [Fact]
    public void PaletteInsertRestoresPositionAndId()
    {
        var p = new NeoProject();
        p.Palettes.Add(Palette.Black);
        p.Palettes.Add(new Palette(ProjectSamples.Words(5)));
        p.Palettes.Insert(1, 7, new Palette(ProjectSamples.Words(9)), "x");
        Assert.Equal([0, 7, 1], p.Palettes.Select(e => e.Id));
        Assert.Equal(1, p.Palettes.IndexOf(7));
    }

    [Fact]
    public void DocumentChangedIsRaisedByTablesAndSetters()
    {
        var p = NeoProject.CreateNew("game");
        var scopes = new List<DocumentChangeScope>();
        p.DocumentChanged += (_, e) => scopes.Add(e.Scope);

        p.Palettes.SetPalette(0, new Palette(ProjectSamples.Words(3)));
        p.Fix[1, 1] = 0x1234;
        p.Fix[1, 1] = 0x1234; // unchanged: no event
        p.GameCode = "other";
        p.NotifyChanged(DocumentChangeScope.Objects, p.Scenes[0]);

        Assert.Equal([DocumentChangeScope.Palettes, DocumentChangeScope.FixLayer, DocumentChangeScope.Metadata, DocumentChangeScope.Objects], scopes);
    }

    [Fact]
    public void FixCellHelpers()
    {
        var cell = FixLayer.MakeCell(0xABC, 0xD);
        Assert.Equal(0xDABC, cell);
        Assert.Equal(0xABC, FixLayer.TileOf(cell));
        Assert.Equal(0xD, FixLayer.PaletteOf(cell));
        Assert.Throws<ArgumentOutOfRangeException>(() => FixLayer.MakeCell(0x1000, 0));
        var fix = new FixLayer();
        Assert.Equal(FixLayer.DefaultCell, fix[39, 31]);
        Assert.Throws<ArgumentOutOfRangeException>(() => fix[40, 0]);
    }

    [Fact]
    public void CountPaletteUsagesCountsTilesAndFixSlots()
    {
        var p = ProjectSamples.BuildExample();
        var usage = p.CountPaletteUsages();
        Assert.Equal(1, usage[0]);           // fix slot 0
        Assert.Equal(15 + 2 + 1, usage[1]);  // 15 fix slots + 3 tiles
        Assert.Equal(2, usage[2]);
    }

    [Fact]
    public void CloneIsDeep()
    {
        var obj = ProjectSamples.BuildExample().Scenes[0].Objects[0];
        var copy = obj.Clone();
        copy.Columns[0].Tiles.Clear();
        copy.Columns[1].ShrinkH = 0;
        Assert.Equal(2, obj.Columns[0].Tiles.Count);
        Assert.Equal(14, obj.Columns[1].ShrinkH);
        Assert.Equal(obj.Id, copy.Id);
        Assert.NotEqual(obj.Id, obj.Clone(newId: true).Id);
    }
}
