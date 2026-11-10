using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Tests.Project;

public class ProjectValidatorTests
{
    private static List<string> Codes(NeoProject p) => [.. ProjectValidator.Validate(p).Select(d => d.Code)];

    [Fact]
    public void NewAndExampleProjectsAreValid()
    {
        Assert.Empty(ProjectValidator.Validate(NeoProject.CreateNew("x")));
        Assert.Empty(ProjectValidator.Validate(ProjectSamples.BuildExample()));
    }

    [Fact]
    public void ReportsUnknownPaletteReferences()
    {
        var p = ProjectSamples.BuildExample();
        p.Fix.SetPaletteId(3, 99);
        p.Scenes[0].Objects[0].Columns[0].Tiles[0] = new SpriteTileRef(1, 42);
        Assert.Contains("NSP002", Codes(p));
        Assert.Contains("NSP003", Codes(p));
    }

    [Fact]
    public void ReportsColumnShapeProblems()
    {
        var p = ProjectSamples.BuildExample();
        var obj = p.Scenes[0].Objects[0];
        obj.Columns[1].Tiles.RemoveAt(0);
        obj.Columns[0].ShrinkH = 16;
        var tooTall = new SpriteColumn();
        tooTall.Tiles.AddRange(Enumerable.Repeat(new SpriteTileRef(1, 1), 33));
        obj.Columns.Add(tooTall);
        p.Scenes[0].Objects.Add(new SpriteObject());
        obj.Columns[0].Tiles[0] = new SpriteTileRef(0x100000, 1);

        var diags = ProjectValidator.Validate(p);
        Assert.Contains(diags, d => d is { Code: "NSP006", Severity: DiagnosticSeverity.Warning });
        Assert.Contains(diags, d => d is { Code: "NSP005", Severity: DiagnosticSeverity.Error });
        Assert.Contains(diags, d => d.Code == "NSP008");
        Assert.Contains(diags, d => d.Code == "NSP004");
        Assert.Contains(diags, d => d.Code == "NSP007");
    }

    [Fact]
    public void ReportsHardwareBudgets()
    {
        var p = NeoProject.CreateNew();
        var scene = p.Scenes[0];
        for (var i = 0; i < 381; i++)
        {
            var obj = new SpriteObject();
            var column = new SpriteColumn();
            var id = i < 241 ? p.Palettes.Add(new Palette(ProjectSamples.Words((ushort)(i + 1)))) : 0;
            column.Tiles.Add(new SpriteTileRef(1, id));
            obj.Columns.Add(column);
            scene.Objects.Add(obj);
        }

        var codes = Codes(p);
        Assert.Contains("NSP010", codes);
        Assert.Contains("NSP011", codes);

        scene.Objects.RemoveAt(0);
        p.Export.SpritePaletteBase = 15;
        Assert.Empty(Codes(p));
    }

    [Fact]
    public void ReportsDuplicateIdsAndNames()
    {
        var p = ProjectSamples.BuildExample();
        var dup = p.Scenes[0].Objects[0].Clone();
        p.Scenes[0].Objects.Add(dup);
        p.Scenes[1].Name = p.Scenes[0].Name;
        var codes = Codes(p);
        Assert.Contains("NSP012", codes);
        Assert.Contains("NSP013", codes);
    }
}
