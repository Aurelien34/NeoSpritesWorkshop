using System.Text.Json;
using System.Text.Json.Nodes;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.TestSupport;
using static NeoGeo.Core.Tests.Project.Legacy.LegacySamples;

namespace NeoGeo.Core.Tests.Project.Legacy;

/// <summary>
/// Tests on the user's real v1 projects (versioned, README Q6): the old tool files in <c>tests/data/legacy</c> and
/// copies of the NeoBubbleMan assets in its <c>NeoBubbleMan</c> subdirectory. Never read another repository directly.
/// </summary>
[Trait("Category", "RequiresLegacyData")]
public sealed class LegacyExamplesTests
{
    private static readonly ProjectSerializer Serializer = DefaultProjectSerializer.Create();

    private static string ExamplesDir => TestEnvironment.ExamplesDir!;

    private static IEnumerable<string> AllFiles()
    {
        var files = Directory.GetFiles(ExamplesDir, "*.ngp").ToList();
        var assets = Path.Combine(ExamplesDir, "NeoBubbleMan");
        if (Directory.Exists(assets))
        {
            files.AddRange(Directory.GetFiles(assets, "*.ngp"));
        }

        return files.Order(StringComparer.Ordinal);
    }

    [RequiresLegacyDataFact]
    public void ExamplesHaveTheExpectedObjectsAndColumns()
    {
        // back_samsho has 60 sprites in the file, but 5 of them are nested sticky copies that the old CodeGen ignores.
        (string Name, int Objects, int Columns)[] expected =
        [
            ("back_puzzle", 18, 86), ("back_samsho", 4, 55), ("back_shmup", 30, 81), ("back_eyecatcher_mslug", 0, 0),
        ];
        foreach (var (name, objects, columns) in expected)
        {
            var path = Path.Combine(ExamplesDir, name + ".ngp");
            var file = File.ReadAllBytes(path);
            var (project, diagnostics) = Serializer.Load(file, path);
            var scene = Assert.Single(project.Scenes);
            Assert.Equal(objects, scene.Objects.Count);
            Assert.Equal(columns, scene.Objects.Sum(o => o.Columns.Count));
            Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);

            using var doc = JsonDocument.Parse(Inflate(file));
            var tiles = doc.RootElement.GetProperty("Sprites").EnumerateArray()
                .Sum(s => s.GetProperty("Tiles").GetArrayLength()
                    + s.GetProperty("StickySprites").EnumerateArray().Sum(c => c.GetProperty("Tiles").GetArrayLength()));
            Assert.Equal(tiles, scene.Objects.Sum(o => o.Columns.Sum(c => c.Tiles.Count)));
        }
    }

    [RequiresLegacyDataFact]
    public void AllRealProjectsImportAndRewriteIdentically()
    {
        var exporter = new LegacyProjectExporter();
        var oldToolFiles = Directory.GetFiles(ExamplesDir, "*.ngp").ToHashSet(StringComparer.Ordinal);
        var exact = 0;
        var count = 0;
        foreach (var path in AllFiles())
        {
            var file = File.ReadAllBytes(path);
            var (project, diagnostics) = Serializer.Load(file, path);
            Assert.DoesNotContain(diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            Assert.DoesNotContain(ProjectValidator.Validate(project), d => d.Severity == DiagnosticSeverity.Error);
            Assert.Empty(exporter.GetDataLoss(project));

            // v1 -> model -> v1: same JSON (and still zlib). Byte for byte for the old tool files; the NeoBubbleMan
            // assets may have been edited by other tools (e.g. B, G, R color member order), so they are compared
            // regardless of property order, as legacy-ngp-format.md §5 requires.
            using var ms = new MemoryStream();
            exporter.Export(project, ms, new List<ProjectDiagnostic>());
            var rewritten = ms.ToArray();
            Assert.Equal(file[0] == 0x78, rewritten[0] == 0x78);
            var name = Path.GetFileName(path);
            if (oldToolFiles.Contains(path))
            {
                Assert.True(Inflate(file).AsSpan().SequenceEqual(Inflate(rewritten)), $"{name}: v1 rewrite differs");
                exact++;
            }
            else
            {
                Assert.True(Canonical(Inflate(file)) == Canonical(Inflate(rewritten)), $"{name}: v1 rewrite differs");
            }

            // v1 -> v2 -> reload: same model.
            var v2 = ProjectSerializer.Serialize(project);
            Assert.Equal(v2, ProjectSerializer.Serialize(ProjectSerializer.Deserialize(v2)));
            count++;
        }

        Assert.True(count >= 4 && exact >= 4, $"only {count} files found ({exact} old tool files)");
        Assert.True(!Directory.Exists(Path.Combine(ExamplesDir, "NeoBubbleMan")) || count > exact, "NeoBubbleMan copies not read");
    }

    [RequiresLegacyDataFact]
    public void ImportedColorsGiveBackTheOriginalTriplets()
    {
        foreach (var path in AllFiles())
        {
            var file = File.ReadAllBytes(path);
            var project = Serializer.Load(file, path).Project;
            var words = project.Palettes.SelectMany(e => e.Palette.Colors.ToArray()).ToHashSet();
            using var doc = JsonDocument.Parse(Inflate(file));
            foreach (var rgb in Triplets(doc.RootElement))
            {
                if (rgb.R is 85 or 170 or 255 || rgb.G is 85 or 170 or 255 || rgb.B is 85 or 170 or 255)
                {
                    continue;   // old tool default palette: approximated (legacy-ngp-format.md §4.1)
                }

                var color = NeoColor.FromLegacyRgb(rgb.R, rgb.G, rgb.B);
                Assert.Contains(color, words);
                Assert.Equal(rgb, color.ToLegacyRgb());
            }
        }
    }

    /// <summary>JSON text with the members of every object sorted by name.</summary>
    private static string Canonical(byte[] json)
    {
        return Sort(JsonNode.Parse(json))?.ToJsonString() ?? "null";

        // Member order is ignored, and a sprite without "StickySprites" equals one with an empty list: some tools
        // (e.g. an early version of NeoBubbleMan's arena03.ngp, since fixed) omit it on sticky columns, the v1 export always writes it.
        static JsonNode? Sort(JsonNode? node) => node switch
        {
            JsonObject o => new JsonObject(o
                .Concat(o.ContainsKey("Tiles") && !o.ContainsKey("StickySprites")
                    ? [KeyValuePair.Create("StickySprites", (JsonNode?)new JsonArray())]
                    : [])
                .OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => KeyValuePair.Create(p.Key, Sort(p.Value)))),
            JsonArray a => new JsonArray([.. a.Select(Sort)]),
            _ => node?.DeepClone(),
        };
    }

    private static IEnumerable<LegacyRgb> Triplets(JsonElement root)
    {
        var sprites = root.GetProperty("Sprites").EnumerateArray().ToList();
        var columns = sprites.Concat(sprites.SelectMany(s => s.GetProperty("StickySprites").EnumerateArray()));
        var palettes = columns.SelectMany(c => c.GetProperty("Tiles").EnumerateArray().Select(t => t.GetProperty("Palette")))
            .Concat(root.GetProperty("FixPalettes").EnumerateArray());
        return palettes.SelectMany(p => p.GetProperty("Colors").EnumerateArray())
            .Select(c => new LegacyRgb((byte)c.GetProperty("R").GetInt32(), (byte)c.GetProperty("G").GetInt32(), (byte)c.GetProperty("B").GetInt32()))
            .Distinct();
    }
}
