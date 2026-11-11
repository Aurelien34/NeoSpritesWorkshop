using System.IO.Compression;
using System.Text;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Tests.Project;

public sealed class ProjectSerializerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsw-t10-" + Guid.NewGuid().ToString("N"));

    public ProjectSerializerTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string ExamplePath => Path.Combine(ProjectSamples.DataDir, "v2", "example.ngp");

    [Fact]
    public void RoundTripIsIdentical()
    {
        var json = ProjectSerializer.Serialize(ProjectSamples.BuildExample());
        var back = ProjectSerializer.Deserialize(json);
        Assert.Equal(json, ProjectSerializer.Serialize(back));

        Assert.Equal("pulstar", back.GameCode);
        Assert.Equal([0, 1, 2], back.Palettes.Select(e => e.Id));
        Assert.Equal("ship", back.Palettes.GetById(2).Name);
        Assert.Equal(FixLayer.MakeCell(0xABC, 15), back.Fix[39, 31]);
        var ship = back.Scenes[0].Objects[0];
        Assert.Equal(new SpriteSource(null, 87), ship.Source);
        Assert.Equal(new SpriteTileRef(0xF0001, 1, false, true, AutoAnim.ThreeBit), ship.Columns[1].Tiles[1]);
        Assert.Equal((byte)200, ship.ShrinkV);
        Assert.Equal(0x8000, back.Scenes[0].Backdrop!.Value.Raw);
        Assert.False(back.Export.Scb4);
        Assert.Equal(ProjectFileFormat.V2, back.FileFormat);
    }

    [Fact]
    public void CommittedExampleMatchesSerializerOutput()
    {
        // Regenerate with NSW_UPDATE_BASELINES=1 after an intended format change (and update project-format-v2.md).
        var json = ProjectSerializer.Serialize(ProjectSamples.BuildExample());
        if (Environment.GetEnvironmentVariable("NSW_UPDATE_BASELINES") == "1")
        {
            File.WriteAllText(ExamplePath, json, new UTF8Encoding(false));
        }

        Assert.Equal(json, File.ReadAllText(ExamplePath).ReplaceLineEndings("\n"));
    }

    [Fact]
    public void OutputIsReadable()
    {
        var json = ProjectSerializer.Serialize(ProjectSamples.BuildExample());
        Assert.StartsWith("{\n  \"format\": \"neosprites-project\",\n  \"version\": 2,", json, StringComparison.Ordinal);
        Assert.Contains("\"colors\": [\"$0000\", \"$0111\",", json, StringComparison.Ordinal);
        Assert.Contains("{ \"tile\": 44322, \"palette\": 2, \"flipH\": false, \"flipV\": false, \"anim\": \"none\" }", json, StringComparison.Ordinal);
        Assert.Contains("\"1041 00FF", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
    }

    [Fact]
    public void FutureVersionIsRefusedClearly()
    {
        var json = ProjectSerializer.Serialize(NeoProject.CreateNew()).Replace("\"version\": 2", "\"version\": 3", StringComparison.Ordinal);
        var ex = Assert.Throws<ProjectFormatException>(() => new ProjectSerializer().Load(Encoding.UTF8.GetBytes(json), "future.ngp"));
        Assert.True(ex.IsFutureVersion);
        Assert.Equal(3, ex.FileVersion);
        Assert.Contains("newer version", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"format\":\"other\",\"version\":2}")]
    [InlineData("{\"format\":\"neosprites-project\"}")]
    [InlineData("{\"hello\":1}")]
    [InlineData("not json")]
    public void InvalidFilesThrowProjectFormatException(string content) =>
        Assert.Throws<ProjectFormatException>(() => new ProjectSerializer().Load(Encoding.UTF8.GetBytes(content)));

    [Fact]
    public void InvalidContentIsReportedWithContext()
    {
        var json = ProjectSerializer.Serialize(ProjectSamples.BuildExample()).Replace("\"1041 00FF", "\"1041 ZZZZ", StringComparison.Ordinal);
        var ex = Assert.Throws<ProjectFormatException>(() => ProjectSerializer.Deserialize(json));
        Assert.Contains("fixLayer.cells[2]", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ZlibAndBomInputsAreAccepted()
    {
        var bytes = Encoding.UTF8.GetBytes(ProjectSerializer.Serialize(ProjectSamples.BuildExample()));
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(bytes);
        }

        Assert.Equal("pulstar", new ProjectSerializer().Load(ms.ToArray()).Project.GameCode);
        byte[] withBom = [0xEF, 0xBB, 0xBF, .. bytes];
        Assert.Equal("pulstar", new ProjectSerializer().Load(withBom).Project.GameCode);
    }

    [Fact]
    public void UnknownTopLevelPropertiesAndEditorStateArePreserved()
    {
        var json = ProjectSerializer.Serialize(NeoProject.CreateNew()).Replace(
            "\"version\": 2,", "\"version\": 2, \"futureThing\": {\"a\": [1, 2]}, \"editor\": {\"zoom\": 3},", StringComparison.Ordinal);
        var back = ProjectSerializer.Serialize(ProjectSerializer.Deserialize(json));
        Assert.Contains("\"editor\": { \"zoom\": 3 }", back, StringComparison.Ordinal);
        Assert.Contains("\"futureThing\": {", back, StringComparison.Ordinal);
    }

    [Fact]
    public void SaveNewProjectWritesV2AtomicallyAndUpdatesDocument()
    {
        var path = Path.Combine(_dir, "sub", "new.ngp");
        var p = ProjectSamples.BuildExample();
        Assert.Empty(new ProjectSerializer().Save(p, path));
        Assert.Equal(ProjectFileFormat.V2, p.FileFormat);
        Assert.Equal(path, p.FilePath);
        Assert.Equal([path], Directory.GetFiles(Path.Combine(_dir, "sub")));

        var loaded = new ProjectSerializer().Load(path);
        Assert.Equal(ProjectFileFormat.V2, loaded.Project.FileFormat);
        Assert.Equal(path, loaded.Project.FilePath);
        Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix));
    }

    [Fact]
    public void V1WithoutImporterIsRefused()
    {
        var ex = Assert.Throws<ProjectFormatException>(() => new ProjectSerializer().Load("{\"GameCode\":\"x\",\"Sprites\":[]}"u8));
        Assert.Contains("legacy", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void V1FileIsImportedThroughTheHookAndSavedBackAsV1WithBackup()
    {
        var path = Path.Combine(_dir, "old.ngp");
        var original = Compress("{\"GameCode\":\"pulstar\",\"Sprites\":[]}"u8.ToArray());
        File.WriteAllBytes(path, original);
        var importer = new FakeImporter();
        var exporter = new FakeExporter();
        var serializer = new ProjectSerializer(importer, exporter);

        var result = serializer.Load(path);
        Assert.Equal(ProjectFileFormat.V1, result.Project.FileFormat);
        Assert.True(importer.Context!.WasCompressed);
        Assert.Equal("{\"GameCode\":\"pulstar\",\"Sprites\":[]}", importer.Json);
        Assert.Single(result.Diagnostics);

        serializer.Save(result.Project, path); // default: v1, in place
        Assert.Equal(1, exporter.Calls);
        Assert.Equal(original, File.ReadAllBytes(path + ProjectSerializer.V1BackupSuffix));
        Assert.Equal(FakeExporter.Content, File.ReadAllBytes(path));
        Assert.Equal(ProjectFileFormat.V1, result.Project.FileFormat);

        serializer.Save(result.Project, path); // the backup keeps the true original
        Assert.Equal(original, File.ReadAllBytes(path + ProjectSerializer.V1BackupSuffix));
    }

    [Fact]
    public void ExplicitConversionOfAV1FileInPlaceMakesBackupAndSwitchesToV2()
    {
        var path = Path.Combine(_dir, "conv.ngp");
        File.WriteAllText(path, "{\"GameCode\":\"x\",\"Sprites\":[]}");
        var serializer = new ProjectSerializer(new FakeImporter(), null);
        var p = serializer.Load(path).Project;

        Assert.Throws<InvalidOperationException>(() => serializer.Save(p, path)); // v1 by default, no exporter
        serializer.Save(p, path, ProjectFileFormat.V2);
        Assert.True(File.Exists(path + ProjectSerializer.V1BackupSuffix));
        Assert.Equal(ProjectFileFormat.V2, p.FileFormat);
        Assert.Equal(ProjectFileFormat.V2, serializer.Load(path).Project.FileFormat);
    }

    [Fact]
    public void SaveAsV1ElsewhereDoesNotBackUp()
    {
        var path = Path.Combine(_dir, "other.ngp");
        var p = ProjectSamples.BuildExample();
        new ProjectSerializer(null, new FakeExporter()).Save(p, path, ProjectFileFormat.V1);
        Assert.Equal(FakeExporter.Content, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix));
        Assert.Equal(ProjectFileFormat.V1, p.FileFormat);
    }

    [Fact]
    public void BackupPathComparisonFollowsThePlatform()
    {
        var caseInsensitive = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();
        Assert.Equal(caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal, ProjectSerializer.PathComparison);

        var lower = Path.Combine(_dir, "case.ngp");
        var upper = Path.Combine(_dir, "CASE.ngp");
        File.WriteAllText(lower, "{\"GameCode\":\"x\",\"Sprites\":[]}");
        var serializer = new ProjectSerializer(new FakeImporter(), new FakeExporter());
        var p = serializer.Load(lower).Project;
        if (!caseInsensitive)
        {
            File.WriteAllText(upper, "another file");
        }

        serializer.Save(p, upper); // the opened v1 file only on a case-insensitive platform
        Assert.Equal(caseInsensitive, File.Exists(upper + ProjectSerializer.V1BackupSuffix));
    }

    private static byte[] Compress(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            z.Write(data);
        }

        return ms.ToArray();
    }

    private sealed class FakeImporter : ILegacyImporter
    {
        public LegacyImportContext? Context { get; private set; }

        public string? Json { get; private set; }

        public NeoProject Import(ReadOnlyMemory<byte> utf8Json, LegacyImportContext context, ICollection<ProjectDiagnostic> diagnostics)
        {
            Context = context;
            Json = Encoding.UTF8.GetString(utf8Json.Span);
            diagnostics.Add(new ProjectDiagnostic(DiagnosticSeverity.Info, "LEG000", "fake import"));
            return NeoProject.CreateNew("pulstar");
        }
    }

    private sealed class FakeExporter : ILegacyExporter
    {
        public static readonly byte[] Content = [0x78, 0x9C, 1, 2, 3];

        public int Calls { get; private set; }

        public IReadOnlyList<ProjectDiagnostic> GetDataLoss(NeoProject project) => [];

        public void Export(NeoProject project, Stream output, ICollection<ProjectDiagnostic> diagnostics)
        {
            Calls++;
            output.Write(Content);
        }
    }
}
