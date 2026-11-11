using System.Text;
using System.Text.Json.Nodes;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using static NeoGeo.Core.Tests.Project.Legacy.LegacySamples;

namespace NeoGeo.Core.Tests.Project.Legacy;

public sealed class LegacyImportTests
{
    private static readonly ProjectSerializer Serializer = DefaultProjectSerializer.Create();

    internal static ProjectLoadResult Load(JsonNode node, bool compressed = true, string path = "back_test.ngp")
    {
        var json = Json(node);
        return Serializer.Load(compressed ? Zlib(json) : Encoding.UTF8.GetBytes(json), path);
    }

    private static List<ushort> Words(NeoProject p, int id) => [.. p.Palettes.GetById(id).Palette.RawColors.ToArray()];

    [Fact]
    public void ImportsObjectsColumnsAndTiles()
    {
        var (project, diagnostics) = Load(Typical());

        Assert.Equal(ProjectFileFormat.V1, project.FileFormat);
        Assert.Equal("magdrop2", project.GameCode);
        var scene = Assert.Single(project.Scenes);
        Assert.Equal("back_test", scene.Name);
        Assert.Equal(2, scene.Objects.Count);

        var obj0 = scene.Objects[0];
        Assert.Null(obj0.Name);
        Assert.Equal((471, 201, (byte)255), (obj0.X, obj0.Y, obj0.ShrinkV));
        Assert.Equal(new SpriteSource(null, 1728 / 64), obj0.Source);
        Assert.Equal(3, obj0.Columns.Count);
        Assert.All(obj0.Columns, c => Assert.Equal(2, c.Tiles.Count));
        Assert.Equal([44322u, 44323u], obj0.Columns[0].Tiles.Select(t => t.Tile));
        Assert.Equal([300u, 301u], obj0.Columns[2].Tiles.Select(t => t.Tile));

        var obj1 = scene.Objects[1];
        Assert.Equal("win_0", obj1.Name);
        Assert.Equal((511, -15, (byte)211), (obj1.X, obj1.Y, obj1.ShrinkV));
        Assert.Equal((byte)12, Assert.Single(obj1.Columns).ShrinkH);
        var tiles = obj1.Columns[0].Tiles;
        Assert.Equal(new SpriteTileRef(0xF0001, tiles[0].PaletteId, FlipH: true, Anim: AutoAnim.TwoBit), tiles[0]);
        Assert.Equal(new SpriteTileRef(0x12345, tiles[0].PaletteId, FlipV: true, Anim: AutoAnim.ThreeBit), tiles[1]);

        Assert.DoesNotContain(ProjectValidator.Validate(project), d => d.Severity == DiagnosticSeverity.Error);
        Assert.DoesNotContain(diagnostics, d => d.Severity != DiagnosticSeverity.Info);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.Variant && d.Message.Contains("ScreenGeneo colors", StringComparison.Ordinal));
    }

    [Fact]
    public void ReconstructsExactColorWords()
    {
        // D6: R=152 G=192 B=192 is $49CC (the old tool generated $29CC).
        var (project, _) = Load(Typical());
        var obj0 = project.Scenes[0].Objects[0];
        Assert.Equal(PuzzleWords, Words(project, obj0.Columns[0].Tiles[0].PaletteId));
        Assert.Equal(0x49CC, project.Palettes.GetById(obj0.Columns[0].Tiles[0].PaletteId).Palette[0].Raw);
        Assert.Equal(LegacySamples.Words(0x8001), Words(project, obj0.Columns[1].Tiles[0].PaletteId));
        Assert.True(project.Palettes.GetById(obj0.Columns[1].Tiles[0].PaletteId).Palette[0].Dark);
    }

    [Fact]
    public void EveryImportedColorGivesBackTheOriginalTriplet()
    {
        var node = Typical();
        var (project, _) = Load(node);
        var original = node["Sprites"]!.AsArray()
            .SelectMany(s => new[] { s! }.Concat(s!["StickySprites"]!.AsArray().Select(c => c!)))
            .SelectMany(s => s["Tiles"]!.AsArray())
            .Select(t => t!["Palette"]!)
            .Concat(node["FixPalettes"]!.AsArray().Select(p => p!))
            .SelectMany(p => p["Colors"]!.AsArray())
            .Select(c => new LegacyRgb((byte)(int)c!["R"]!, (byte)(int)c["G"]!, (byte)(int)c["B"]!))
            .ToHashSet();
        var imported = project.Palettes.SelectMany(e => e.Palette.Colors.ToArray()).Select(c => c.ToLegacyRgb()).ToHashSet();
        Assert.Equal(original.OrderBy(c => (c.R, c.G, c.B)), imported.OrderBy(c => (c.R, c.G, c.B)));
    }

    [Fact]
    public void PaletteOrderFollowsTheOldGetUniquePalettes()
    {
        // Main sprites first (P1, then P3 via object 1), then sticky columns (P2; P3 already known), then the fix.
        var (project, _) = Load(Typical());
        Assert.Equal(PuzzleWords, Words(project, project.Palettes[0].Id));
        Assert.Equal(LegacySamples.Words(0x1234), Words(project, project.Palettes[1].Id));
        Assert.Equal(LegacySamples.Words(0x8001), Words(project, project.Palettes[2].Id));
        Assert.Equal(LegacySamples.Words(0x0100), Words(project, project.Palettes[3].Id));
        Assert.Equal(3 + 16, project.Palettes.Count);

        var obj0 = project.Scenes[0].Objects[0];
        var obj1 = project.Scenes[0].Objects[1];
        Assert.Equal(obj0.Columns[2].Tiles[0].PaletteId, obj1.Columns[0].Tiles[0].PaletteId);  // deduplicated by value
        Assert.Equal(obj0.Columns[0].Tiles[0].PaletteId, obj1.Columns[0].Tiles[2].PaletteId);
        for (var slot = 0; slot < 16; slot++)
        {
            Assert.Equal(LegacySamples.Words((ushort)(0x0100 + slot)), Words(project, project.Fix.GetPaletteId(slot)));
        }
    }

    [Fact]
    public void FixRowsAreHardwareRows2To31()
    {
        var node = Typical();
        node["FixLayerItems"]![0]!["TileNumber"] = 0x20;
        var (project, _) = Load(node);
        var fix = project.Fix;
        Assert.Equal(FixLayer.MakeCell(0x20, 0), fix[0, 2]);
        Assert.Equal(FixLayer.MakeCell(0x100 + (205 % 0x80), 3), fix[5, 7]);   // stored row 5 = hardware row 7
        Assert.Equal(FixLayer.MakeCell(0xFF, 0), fix[39, 31]);
        for (var col = 0; col < 40; col++)
        {
            Assert.Equal(FixLayer.MakeCell(0x20, 0), fix[col, 0]);   // filler = FixLayerItems[0], palette 0
            Assert.Equal(FixLayer.MakeCell(0x20, 0), fix[col, 1]);
        }
    }

    [Fact]
    public void ImportsFixOnlyProject()
    {
        var node = V1Project("mslug", [], FixPalettes(_ => DefaultPaletteNode()), FixItems());
        var (project, diagnostics) = Load(node, path: "back_eyecatcher_mslug.ngp");
        Assert.Empty(Assert.Single(project.Scenes).Objects);
        Assert.Single(project.Palettes);   // 16 identical default palettes
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.DefaultPaletteApproximated);
        Assert.DoesNotContain(diagnostics, d => d.Severity != DiagnosticSeverity.Info);
    }

    [Fact]
    public void ToleratesNullAndMissingMembers()
    {
        var json = """
            {"GameCode":null,"Sprites":[null,{"Tiles":[{"TileNumber":5,"Palette":null}],"PositionX":3,"PositionY":-4,"StickySprites":null},
             {"Tiles":null,"StickySprites":[{"Tiles":[{"TileNumber":1,"Palette":{"Colors":[]}}]}]}]}
            """;
        var (project, diagnostics) = Serializer.Load(Encoding.UTF8.GetBytes(json), "x.ngp");

        Assert.Equal(string.Empty, project.GameCode);
        var objects = project.Scenes[0].Objects;
        Assert.Equal(2, objects.Count);
        Assert.Equal((3, -4, (byte)255), (objects[0].X, objects[0].Y, objects[0].ShrinkV));
        Assert.Null(objects[0].Name);
        Assert.Null(objects[0].Source);
        Assert.Equal((byte)15, objects[0].Columns[0].ShrinkH);
        Assert.Equal(new SpriteTileRef(5, objects[0].Columns[0].Tiles[0].PaletteId), objects[0].Columns[0].Tiles[0]);
        Assert.Equal(Palette.Black, project.Palettes.GetById(objects[0].Columns[0].Tiles[0].PaletteId).Palette);
        Assert.Empty(objects[1].Columns[0].Tiles);
        Assert.Single(objects[1].Columns[1].Tiles);
        Assert.All(project.Fix.Cells.ToArray(), c => Assert.Equal(FixLayer.DefaultCell, c));

        var codes = diagnostics.Select(d => d.Code).ToHashSet();
        Assert.Superset(
            new HashSet<string>
            {
                LegacyDiagnostics.NullEntry, LegacyDiagnostics.BadPalette, LegacyDiagnostics.EmptyColumn,
                LegacyDiagnostics.StickyHeight, LegacyDiagnostics.EmptyFix, LegacyDiagnostics.FixPaletteCount,
            },
            codes);
    }

    [Fact]
    public void WarnsAboutOddFixSizes()
    {
        var node = Typical();
        node["FixLayerItems"] = FixItems(40);
        var palettes = FixPalettes(i => V1Palette(LegacySamples.Words((ushort)i)));
        palettes.RemoveAt(15);
        node["FixPalettes"] = palettes;
        var (project, diagnostics) = Load(node);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.FixItemCount);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.FixPaletteCount);
        Assert.Equal(FixLayer.MakeCell(0xFF, 0), project.Fix[0, 3]);
        Assert.Equal(Palette.Black, project.Palettes.GetById(project.Fix.GetPaletteId(15)).Palette);
    }

    [Fact]
    public void WarnsAboutStickyColumnOfDifferentHeight()
    {
        var p = V1Palette(PuzzleWords);
        var node = V1Project("g", [Sprite(Tiles(3, 1, p), 0, 0, 64, sticky: [Sprite(Tiles(2, 9, p), 16, 0, 128, isSticky: true)])], FixPalettes(_ => p), FixItems());
        var (project, diagnostics) = Load(node);
        var obj = project.Scenes[0].Objects[0];
        Assert.Equal([3, 2], obj.Columns.Select(c => c.Tiles.Count));
        var warning = Assert.Single(diagnostics, d => d.Code == LegacyDiagnostics.StickyHeight);
        Assert.Equal("sprite 0 / sticky 0", warning.Location);
    }

    [Fact]
    public void IgnoresNestedStickySpritesLikeTheOldCodeGen()
    {
        var p = V1Palette(PuzzleWords);
        var nested = Sprite(Tiles(1, 50, V1Palette(LegacySamples.Words(0x0F00))), 48, 0, 256, isSticky: true);
        var sticky = Sprite(Tiles(1, 40, p), 16, 0, 128, isSticky: true, sticky: [nested]);
        var node = V1Project("g", [Sprite(Tiles(1, 1, p), 0, 0, 64, sticky: [sticky])], FixPalettes(_ => p), FixItems());
        var (project, diagnostics) = Load(node);
        Assert.Equal(2, project.Scenes[0].Objects[0].Columns.Count);
        Assert.Single(project.Palettes);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.StickyStructure);
    }

    [Fact]
    public void UnknownAutoAnimIsReadAsNone()
    {
        var node = Typical();
        node["Sprites"]![1]!["Tiles"]![0]!["AutoAnim"] = 7;
        var (project, diagnostics) = Load(node);
        Assert.Equal(AutoAnim.None, project.Scenes[0].Objects[1].Columns[0].Tiles[0].Anim);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.UnknownAutoAnim);
    }

    [Fact]
    public void DarkBitMajorityVoteIsReported()
    {
        var node = Typical();
        node["Sprites"]![1]!["Tiles"]![2]!["Palette"]!["Colors"]![1] = new JsonObject { ["R"] = 4, ["G"] = 4, ["B"] = 0 };
        var (project, diagnostics) = Load(node);
        var id = project.Scenes[0].Objects[1].Columns[0].Tiles[2].PaletteId;
        Assert.Equal(0x8000, project.Palettes.GetById(id).Palette[1].Raw);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.DarkBitVote);
    }

    [Fact]
    public void ImportsVramDumpVariant()
    {
        ushort[] words = [0x0000, 0x7FFF, 0x4ABC, 0x1234, 0x0F0F, 0x2468, 0x3579, 0x6000, 0x0001, 0x0010, 0x0100, 0x1000, 0x2000, 0x4000, 0x7BDE, 0x0842];
        var json = VramDump((12, 3, 100, -20, [0x12345, 7], words), (13, 3, 116, -20, [9, 10], words));
        var (project, diagnostics) = Serializer.Load(Encoding.UTF8.GetBytes(json), "dump.ngp");

        var state = Assert.IsType<LegacyProjectState>(project.LegacyState);
        Assert.False(state.Compressed);
        Assert.Equal(LegacyColorEncoding.Scaled, state.ColorEncoding);
        Assert.Equal(LegacyJsonLayout.VramDump, state.Layout);
        Assert.False(state.HasScb1Address);
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.Variant && d.Message.Contains("Scaled", StringComparison.Ordinal));

        var objects = project.Scenes[0].Objects;
        Assert.Equal(2, objects.Count);   // sticky columns are separate sprites in this variant
        Assert.Equal(new SpriteSource(null, 12), objects[0].Source);
        Assert.Equal(new SpriteSource(null, 13), objects[1].Source);
        Assert.Equal("S12_p3", objects[0].Name);
        Assert.Equal(-20, objects[0].Y);
        Assert.Equal(words, Words(project, objects[0].Columns[0].Tiles[0].PaletteId));   // the dark bit is 0 anyway
        Assert.All(project.Fix.Cells.ToArray(), c => Assert.Equal(FixLayer.DefaultCell, c));
        Assert.Contains(diagnostics, d => d.Code == LegacyDiagnostics.EmptyFix);
    }

    [Fact]
    public void ImportFromStreamAcceptsZlibAndRawJson()
    {
        var importer = new LegacyProjectImporter();
        var json = Json(Typical());
        var zipped = importer.Import(new MemoryStream(Zlib(json)), "a.ngp");
        var raw = importer.Import(new MemoryStream([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)]), "a.ngp");
        Assert.True(((LegacyProjectState)zipped.Project.LegacyState!).Compressed);
        Assert.False(((LegacyProjectState)raw.Project.LegacyState!).Compressed);
        Assert.Equal(ProjectFileFormat.V1, raw.Project.FileFormat);
        Assert.Equal("a.ngp", raw.Project.FilePath);
        Assert.Equal(zipped.Project.Scenes[0].Objects.Count, raw.Project.Scenes[0].Objects.Count);
    }

    [Fact]
    public void InvalidJsonIsAFormatError()
    {
        Assert.Throws<ProjectFormatException>(() => Serializer.Load(Encoding.UTF8.GetBytes("{\"GameCode\":\"x\",\"Sprites\":5}"), "bad.ngp"));
        Assert.Throws<ProjectFormatException>(() => new LegacyProjectImporter().Import(new MemoryStream([0x78, 0x9C, 1, 2, 3])));
    }

    [Fact]
    public void V2RoundTripOfAnImportedProjectIsIdentical()
    {
        var (project, _) = Load(Typical());
        var json = ProjectSerializer.Serialize(project);
        Assert.Equal(json, ProjectSerializer.Serialize(ProjectSerializer.Deserialize(json)));
    }
}
