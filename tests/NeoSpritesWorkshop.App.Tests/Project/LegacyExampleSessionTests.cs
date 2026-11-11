using Microsoft.Extensions.Logging.Abstractions;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.TestSupport;
using NeoSpritesWorkshop.App.Services.Project;

namespace NeoSpritesWorkshop.App.Tests.Project;

/// <summary>The real examples (outside Git, <c>NSW_EXAMPLES_DIR</c>), always copied to a temporary folder.</summary>
[Trait("Category", "RequiresLegacyData")]
public sealed class LegacyExampleSessionTests
{
    [RequiresLegacyDataFact]
    public async Task UnchangedExamplesAreSavedBackByteForByte()
    {
        var examples = Directory.GetFiles(TestEnvironment.ExamplesDir!, "*.ngp");
        Assert.NotEmpty(examples);
        var dir = Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var example in examples)
            {
                var path = Path.Combine(dir, Path.GetFileName(example));
                File.Copy(example, path);
                var original = File.ReadAllBytes(path);
                var session = new ProjectSession(DefaultProjectSerializer.Create(), NullLogger<ProjectSession>.Instance);

                await session.OpenAsync(path);
                Assert.Equal(ProjectFileFormat.V1, session.FileFormat);
                Assert.False(session.IsModified);
                Assert.DoesNotContain(session.GetV1DataLoss(), d => d.Severity >= DiagnosticSeverity.Warning);

                await session.SaveAsync(path); // default format: v1, in place
                Assert.True(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), $"{Path.GetFileName(path)} was not rewritten identically");
                Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix)); // untouched: no backup needed
                Assert.Equal(ProjectFileFormat.V1, session.FileFormat);

                // After an edit, the file is rewritten as v1 and the original kept as .v1.bak.
                var scene = session.Project!.Scenes[0];
                session.UndoStack.Execute(scene.Objects.Count > 0
                    ? new MoveObjectsCommand(scene, [scene.Objects[0]], 1, 0)
                    : SetFixCellsCommand.Cell(10, 10, 0x1041));
                await session.SaveAsync(path);
                Assert.False(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
                Assert.Equal(original, File.ReadAllBytes(path + ProjectSerializer.V1BackupSuffix));
                Assert.Equal(ProjectFileFormat.V1, DefaultProjectSerializer.Create().Load(path).Project.FileFormat);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
