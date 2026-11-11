using System.Text;
using System.Text.Json.Nodes;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using static NeoGeo.Core.Tests.Project.Legacy.LegacySamples;

namespace NeoGeo.Core.Tests.Project.Legacy;

public sealed class LegacyExportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsw-t07-" + Guid.NewGuid().ToString("N"));
    private readonly LegacyProjectExporter _exporter = new();

    public LegacyExportTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static NeoProject Import(JsonNode node, bool compressed = true) => LegacyImportTests.Load(node, compressed).Project;

    private byte[] Export(NeoProject project, List<ProjectDiagnostic>? diagnostics = null)
    {
        using var ms = new MemoryStream();
        _exporter.Export(project, ms, diagnostics ?? []);
        return ms.ToArray();
    }

    private static JsonNode ParseV1(byte[] file) => JsonNode.Parse(file[0] == 0x78 ? Inflate(file) : file)!;

    [Fact]
    public void UnchangedImportIsRewrittenIdentically()
    {
        var json = Json(Typical());
        var project = Import(Typical());
        var diagnostics = new List<ProjectDiagnostic>();
        var file = Export(project, diagnostics);

        Assert.Equal(0x78, file[0]);
        Assert.Equal(json, Encoding.UTF8.GetString(Inflate(file)));
        Assert.Empty(diagnostics);
        Assert.Empty(_exporter.GetDataLoss(project));
    }

    [Fact]
    public void NestedStickySpritesAreRewrittenVerbatim()
    {
        var p = V1Palette(PuzzleWords);
        var nested = Sprite(Tiles(1, 50, V1Palette(LegacySamples.Words(0x0F00))), 48, 0, 256, isSticky: true);
        var sticky = Sprite(Tiles(1, 40, p), 16, 0, 128, isSticky: true, sticky: [nested]);
        var node = V1Project("g", [Sprite(Tiles(1, 1, p), 0, 0, 64, sticky: [sticky])], FixPalettes(_ => p), FixItems());
        Assert.Equal(Json(node), Encoding.UTF8.GetString(Inflate(Export(Import(node)))));
    }

    [Fact]
    public void DefaultPaletteAndOddFixShapesAreRewrittenIdentically()
    {
        var node = V1Project("mslug", [], FixPalettes(_ => DefaultPaletteNode()), FixItems());
        Assert.Equal(Json(node), Encoding.UTF8.GetString(Inflate(Export(Import(node)))));

        node = Typical();
        node["FixLayerItems"] = FixItems(40);
        node["FixPalettes"] = null;
        Assert.Equal(Json(node), Encoding.UTF8.GetString(Inflate(Export(Import(node)))));
    }

    [Fact]
    public void VramDumpFileIsRewrittenIdentically()
    {
        ushort[] words = [0x0000, 0x7FFF, 0x4ABC, 0x1234, 0x0F0F, 0x2468, 0x3579, 0x6000, 0x0001, 0x0010, 0x0100, 0x1000, 0x2000, 0x4000, 0x7BDE, 0x0842];
        var json = VramDump((12, 3, 100, -20, [0x12345, 7], words), (13, 3, 116, -20, [9, 10], words));
        var project = DefaultProjectSerializer.Create().Load(Encoding.UTF8.GetBytes(json), "dump.ngp").Project;
        var file = Export(project);
        Assert.Equal(json, Encoding.UTF8.GetString(file));   // raw JSON, same property order, scaled colors
    }

    [Fact]
    public void EditsAreWritten()
    {
        var project = Import(Typical());
        var obj0 = project.Scenes[0].Objects[0];
        obj0.X = 10;
        obj0.ShrinkV = 100;
        obj0.Name = "moved";
        var paletteId = obj0.Columns[0].Tiles[0].PaletteId;
        project.Palettes.SetPalette(paletteId, project.Palettes.GetById(paletteId).Palette.With(0, new NeoColor(0x8123)));
        project.Fix[3, 2] = FixLayer.MakeCell(0x456, 7);

        var v1 = ParseV1(Export(project));
        var s0 = v1["Sprites"]![0]!;
        Assert.Equal(10, (int)s0["PositionX"]!);
        Assert.Equal(100, (int)s0["ShrinkingV"]!);
        Assert.Equal(100, (int)s0["StickySprites"]![0]!["ShrinkingV"]!);   // follows the chain
        Assert.Equal(94, (int)s0["StickySprites"]![0]!["PositionX"]!);     // junk value of the capture, kept
        Assert.Equal("moved", (string?)s0["Name"]);
        var color = s0["Tiles"]![0]!["Palette"]!["Colors"]![0]!;
        Assert.Equal(new NeoColor(0x8123).ToLegacyRgb(), new LegacyRgb((byte)(int)color["R"]!, (byte)(int)color["G"]!, (byte)(int)color["B"]!));
        Assert.Equal(0x456, (int)v1["FixLayerItems"]![3]!["TileNumber"]!);
        Assert.Equal(7, (int)v1["FixLayerItems"]![3]!["PaletteNumber"]!);

        // A modified document still reimports to the same model.
        var back = DefaultProjectSerializer.Create().Load(Export(project), "back_test.ngp").Project;
        Assert.Equal(Normalize(project), Normalize(back));
    }

    [Fact]
    public void NewProjectIsExportedAsOldToolFile()
    {
        var project = NeoProject.CreateNew("pulstar");
        var pal = project.Palettes.Add(new Palette(LegacySamples.Words(0x4321)));
        var obj = new SpriteObject { Name = "ship", X = 500, Y = 30, ShrinkV = 200 };
        for (var c = 0; c < 3; c++)
        {
            var column = new SpriteColumn { ShrinkH = (byte)(15 - c) };
            column.Tiles.Add(new SpriteTileRef((uint)(100 + c), pal, Anim: AutoAnim.ThreeBit));
            obj.Columns.Add(column);
        }

        project.Scenes[0].Objects.Add(new SpriteObject { Source = new SpriteSource(null, 40) });
        project.Scenes[0].Objects[0].Columns.Add(new SpriteColumn());
        project.Scenes[0].Objects[0].Columns[0].Tiles.Add(new SpriteTileRef(1, pal));
        project.Scenes[0].Objects.Add(obj);

        var file = Export(project);
        Assert.Equal(0x78, file[0]);
        var v1 = ParseV1(file);
        Assert.Equal(["GameCode", "Sprites", "FixPalettes", "FixLayerItems"], v1.AsObject().Select(p => p.Key));
        Assert.Equal(16, v1["FixPalettes"]!.AsArray().Count);
        Assert.Equal(1200, v1["FixLayerItems"]!.AsArray().Count);
        var sprites = v1["Sprites"]!.AsArray();
        Assert.Equal(40 * 64, (long)sprites[0]!["Scb1Address"]!);
        var ship = sprites[1]!;
        Assert.Equal(
            ["Tiles", "ShrinkingH", "ShrinkingV", "Sticky", "PositionX", "PositionY", "StickySprites", "Scb1Address", "Name"],
            ship.AsObject().Select(p => p.Key));
        Assert.Equal(2 * 64, (long)ship["Scb1Address"]!);   // sequential: object 0 used hardware sprite 1
        var sticky = ship["StickySprites"]!.AsArray();
        Assert.Equal(2, sticky.Count);
        Assert.True((bool)sticky[0]!["Sticky"]!);
        Assert.Equal((500 + 16) & 0x1FF, (int)sticky[0]!["PositionX"]!);
        Assert.Equal(200, (int)sticky[1]!["ShrinkingV"]!);
        Assert.Equal(13, (int)sticky[1]!["ShrinkingH"]!);
        Assert.Equal(4 * 64, (long)sticky[1]!["Scb1Address"]!);
        Assert.Equal(2, (int)sticky[1]!["Tiles"]![0]!["AutoAnim"]!);

        var back = DefaultProjectSerializer.Create().Load(file, "new.ngp").Project;
        Assert.Equal([1, 3], back.Scenes[0].Objects.Select(o => o.Columns.Count));
        Assert.Equal(LegacySamples.Words(0x4321), back.Palettes.GetById(back.Scenes[0].Objects[1].Columns[2].Tiles[0].PaletteId).Palette.RawColors.ToArray());
    }

    [Fact]
    public void ReportsDataLoss()
    {
        var project = Import(Typical());
        project.Scenes.Add(new Scene { Name = "extra" });
        project.Palettes.SetName(project.Palettes[0].Id, "sky");
        project.Scenes[0].AutoAnimSpeed = 4;
        project.Scenes[0].Objects[0].Hidden = true;
        project.Scenes[0].Objects[1].Source = new SpriteSource("cap1", 3);
        project.Scenes[0].Objects.Add(new SpriteObject());
        project.Fix.Source = FixSource.Bios;
        project.Fix[0, 0] = FixLayer.MakeCell(1, 1);
        project.Export.Prefix = "x";
        project.Palettes.Add(new Palette(LegacySamples.Words(0x0ABC)));
        project.Fix.SetPaletteId(4, 999);

        var codes = _exporter.GetDataLoss(project).Select(d => d.Code).ToHashSet();
        Assert.Equal(
            new HashSet<string>
            {
                LegacyDiagnostics.ExtraScenes, LegacyDiagnostics.PaletteNames, LegacyDiagnostics.SceneSettings, LegacyDiagnostics.EditorFlags,
                LegacyDiagnostics.CaptureReference, LegacyDiagnostics.EmptyObject, LegacyDiagnostics.FixSourceBios, LegacyDiagnostics.FixTopRows,
                LegacyDiagnostics.ExportSettings, LegacyDiagnostics.UnusedPalettes, LegacyDiagnostics.MissingPalette,
            },
            codes);

        var diagnostics = new List<ProjectDiagnostic>();
        var v1 = ParseV1(Export(project, diagnostics));
        Assert.Equal(codes, diagnostics.Select(d => d.Code).ToHashSet());
        Assert.Equal(2, v1["Sprites"]!.AsArray().Count);   // the object without columns is skipped
        Assert.All(v1["FixPalettes"]![4]!["Colors"]!.AsArray(), c => Assert.Equal(0, (int)c!["R"]!));
    }

    [Fact]
    public void ScaledFileCannotHoldTheDarkBit()
    {
        ushort[] words = [.. Enumerable.Range(0, 16).Select(i => (ushort)(i * 0x0421))];
        var json = VramDump((1, 0, 0, 0, [1], words));
        var project = DefaultProjectSerializer.Create().Load(Encoding.UTF8.GetBytes(json), "dump.ngp").Project;
        Assert.DoesNotContain(_exporter.GetDataLoss(project), d => d.Code == LegacyDiagnostics.DarkBitLost);
        var id = project.Scenes[0].Objects[0].Columns[0].Tiles[0].PaletteId;
        project.Palettes.SetPalette(id, project.Palettes.GetById(id).Palette.With(3, new NeoColor(0x8421)));
        Assert.Contains(_exporter.GetDataLoss(project), d => d.Code == LegacyDiagnostics.DarkBitLost);
    }

    [Fact]
    public void ExportsTheRequestedScene()
    {
        var project = Import(Typical());
        var other = new Scene { Name = "other" };
        project.Scenes.Insert(0, other);
        Assert.Equal(2, ParseV1(Export(project))["Sprites"]!.AsArray().Count);   // the imported scene by default

        using var ms = new MemoryStream();
        _exporter.Export(project, other.Id, ms, new List<ProjectDiagnostic>());
        Assert.Empty(ParseV1(ms.ToArray())["Sprites"]!.AsArray());
        Assert.Throws<ArgumentException>(() => _exporter.GetDataLoss(project, Guid.NewGuid()));
    }

    [Fact]
    public void DefaultSerializerSavesAV1DocumentAsV1WithBackup()
    {
        var path = Path.Combine(_dir, "back_test.ngp");
        var original = Zlib(Json(Typical()));
        File.WriteAllBytes(path, original);
        var serializer = DefaultProjectSerializer.Create();
        var (project, _) = serializer.Load(path);
        Assert.Equal(ProjectFileFormat.V1, project.FileFormat);

        var diagnostics = serializer.Save(project, path);
        Assert.Empty(diagnostics);
        Assert.Equal(original, File.ReadAllBytes(path + ProjectSerializer.V1BackupSuffix));
        Assert.Equal(Inflate(original), Inflate(File.ReadAllBytes(path)));
        Assert.Equal(ProjectFileFormat.V1, project.FileFormat);

        // v1 -> v2 -> save -> reload: same model.
        var v2Path = Path.Combine(_dir, "back_test.v2.ngp");
        serializer.Save(project, v2Path, ProjectFileFormat.V2);
        var reloaded = serializer.Load(v2Path).Project;
        Assert.Equal(ProjectSerializer.Serialize(project), ProjectSerializer.Serialize(reloaded));
    }

    /// <summary>v2 JSON with the GUIDs (regenerated by each import) blanked.</summary>
    internal static string Normalize(NeoProject project) =>
        System.Text.RegularExpressions.Regex.Replace(ProjectSerializer.Serialize(project), "\"[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\"", "\"guid\"");
}
