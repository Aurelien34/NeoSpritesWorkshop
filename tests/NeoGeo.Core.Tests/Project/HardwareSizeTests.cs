using System.Text.Json.Nodes;
using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Project.Legacy;

namespace NeoGeo.Core.Tests.Project;

/// <summary>Hardware height distinct from the tile count (decision D11, task T16).</summary>
public class HardwareSizeTests
{
    /// <summary>A project with one object of 2 columns × <paramref name="tiles"/> tiles and the given size.</summary>
    private static NeoProject Build(int tiles, int? size, byte shrinkV = 127)
    {
        var p = NeoProject.CreateNew("test");
        int pal = p.Palettes.Add(new Palette(ProjectSamples.Words(0x1234)));
        var obj = new SpriteObject
        {
            Id = new Guid("9f2e0000-0000-4000-8000-000000000010"),
            Name = "zoomed",
            X = 40,
            Y = 30,
            ShrinkV = shrinkV,
            Size = size,
        };
        for (int c = 0; c < 2; c++)
        {
            var column = new SpriteColumn();
            for (int t = 0; t < tiles; t++)
            {
                column.Tiles.Add(new SpriteTileRef((uint)(100 + (c * 32) + t), pal));
            }

            obj.Columns.Add(column);
        }

        p.Scenes[0].Objects.Add(obj);
        return p;
    }

    [Fact]
    public void Effective_size_defaults_to_the_tile_count_of_column_0()
    {
        Assert.Equal(16, Build(16, null).Scenes[0].Objects[0].EffectiveSize);
        Assert.Equal(8, Build(16, 8).Scenes[0].Objects[0].EffectiveSize);
        Assert.Equal(0, new SpriteObject().EffectiveSize);
    }

    [Fact]
    public void Size_is_written_only_when_it_differs_from_the_tile_count()
    {
        Assert.DoesNotContain("\"size\"", ProjectSerializer.Serialize(Build(16, null)), StringComparison.Ordinal);
        Assert.DoesNotContain("\"size\"", ProjectSerializer.Serialize(Build(16, 16)), StringComparison.Ordinal);

        var json = ProjectSerializer.Serialize(Build(16, 8));
        Assert.Contains("\"shrinkV\": 127,\n          \"size\": 8,\n          \"hidden\": false,", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(8)]
    [InlineData(20)]
    public void Files_with_and_without_size_round_trip_identically(int? size)
    {
        var json = ProjectSerializer.Serialize(Build(16, size));
        var back = ProjectSerializer.Deserialize(json);
        Assert.Equal(size, back.Scenes[0].Objects[0].Size);
        Assert.Equal(json, ProjectSerializer.Serialize(back));
    }

    [Fact]
    public void Committed_example_without_size_is_unchanged()
    {
        var path = Path.Combine(ProjectSamples.DataDir, "v2", "example.ngp");
        var text = File.ReadAllText(path).ReplaceLineEndings("\n");
        var project = ProjectSerializer.Deserialize(text);
        Assert.All(project.Scenes.SelectMany(s => s.Objects), o => Assert.Null(o.Size));
        Assert.Equal(text, ProjectSerializer.Serialize(project));
    }

    [Fact]
    public void Clone_and_object_properties_command_keep_the_size()
    {
        var p = Build(16, 8);
        var obj = p.Scenes[0].Objects[0];
        Assert.Equal(8, obj.Clone().Size);
        Assert.Equal(8, obj.Clone(newId: true).Size);

        var stack = new UndoStack(p);
        stack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { Size = 12 }));
        Assert.Equal(12, obj.Size);
        stack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { X = 7 }));
        Assert.Equal(12, obj.Size);
        stack.Undo();
        stack.Undo();
        Assert.Equal(8, obj.Size);
        stack.Redo();
        Assert.Equal(12, obj.Size);
    }

    [Fact]
    public void Scb3_uses_the_size_and_scb1_all_tiles()
    {
        var compiled = SceneCompiler.Compile(Build(16, 8), Build(16, 8).Scenes[0]);
        var columns = compiled.Objects[0].Columns;
        Assert.Equal(SceneCompiler.Scb3Main(30, 8), columns[0].Scb3);
        Assert.Equal(SceneCompiler.Scb3Sticky(8), columns[1].Scb3);
        Assert.All(columns, c => Assert.Equal((16, 8, 32), (c.TileCount, c.Size, c.Scb1.Length)));

        var plain = SceneCompiler.Compile(Build(16, null), Build(16, null).Scenes[0]).Objects[0].Columns;
        Assert.Equal(SceneCompiler.Scb3Main(30, 16), plain[0].Scb3);
        Assert.All(plain, c => Assert.Equal(16, c.Size));
    }

    [Fact]
    public void Vram_gets_the_size_and_every_tile()
    {
        var p = Build(16, 8);
        var state = VramBuilder.Build(p, p.Scenes[0].Id);
        var main = state.GetAttributes(1);
        Assert.Equal(8, main.Size);
        Assert.Equal(127, main.ZoomV);
        Assert.Equal(115u, state.GetTile(1, 15).Tile);
        Assert.Equal(147u, state.GetTile(2, 15).Tile);
        Assert.Equal(0u, state.GetTile(1, 16).Tile);
    }

    [Fact]
    public void Asm_scb3_block_carries_the_size()
    {
        var p = Build(16, 8);
        var asm = AsmExporter.Export(p, p.Scenes[0].Id, new ExportSettings());
        var scb3 = SceneCompiler.Scb3Main(30, 8);
        Assert.Contains(FormattableString.Invariant($"${scb3:x4}"), asm, StringComparison.Ordinal);
        Assert.Contains("Sprite zoomed, 16 vertical tiles", asm, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_reports_size_out_of_range_and_missing_tiles()
    {
        static List<ProjectDiagnostic> Validate(NeoProject p) => ProjectValidator.Validate(p);

        Assert.DoesNotContain(Validate(Build(16, 8)), d => d.Severity != DiagnosticSeverity.Info);
        Assert.DoesNotContain(Validate(Build(16, null)), d => d.Severity != DiagnosticSeverity.Info);

        Assert.Contains(Validate(Build(16, 0)), d => d is { Code: "NSP016", Severity: DiagnosticSeverity.Error });
        Assert.Contains(Validate(Build(16, 33)), d => d is { Code: "NSP016", Severity: DiagnosticSeverity.Error });

        // Size 8 with shrink 127 reads tiles 0-15: 10 tiles per column are not enough (both columns reported).
        var missing = Validate(Build(10, 8));
        Assert.Equal(2, missing.Count(d => d is { Code: "NSP017", Severity: DiagnosticSeverity.Warning }));
        Assert.Contains("up to 15", missing.First(d => d.Code == "NSP017").Message, StringComparison.Ordinal);

        // Without shrink, a size larger than the tile count reads missing tiles too.
        Assert.Contains(Validate(Build(4, 8, shrinkV: 255)), d => d.Code == "NSP017");

        // A size smaller than the tile count without shrink reads nothing missing.
        Assert.DoesNotContain(Validate(Build(16, 8, shrinkV: 255)), d => d.Code == "NSP017");
    }

    [Fact]
    public void V1_export_keeps_the_first_size_tiles_and_reports_the_loss()
    {
        var exporter = new LegacyProjectExporter();
        var p = Build(16, 8);
        Assert.Contains(exporter.GetDataLoss(p), d => d is { Code: LegacyDiagnostics.HardwareHeight, Severity: DiagnosticSeverity.Warning });

        var v1 = JsonNode.Parse(exporter.ExportJson(p, null, []))!;
        var sprite = v1["Sprites"]![0]!;
        Assert.Equal(8, sprite["Tiles"]!.AsArray().Count);
        Assert.Equal(8, sprite["StickySprites"]![0]!["Tiles"]!.AsArray().Count);
        Assert.Equal(107, (int)sprite["Tiles"]![7]!["TileNumber"]!);

        // No size, or a size equal to the tile count: nothing lost, nothing truncated.
        Assert.DoesNotContain(exporter.GetDataLoss(Build(16, null)), d => d.Code == LegacyDiagnostics.HardwareHeight);
        Assert.DoesNotContain(exporter.GetDataLoss(Build(16, 16)), d => d.Code == LegacyDiagnostics.HardwareHeight);

        // A size larger than the tile count cannot be kept either.
        var larger = Build(4, 8, shrinkV: 255);
        Assert.Contains(exporter.GetDataLoss(larger), d => d.Code == LegacyDiagnostics.HardwareHeight);
        Assert.Equal(4, JsonNode.Parse(exporter.ExportJson(larger, null, []))!["Sprites"]![0]!["Tiles"]!.AsArray().Count);
    }
}
