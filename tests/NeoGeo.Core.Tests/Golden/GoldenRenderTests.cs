using System.Runtime.CompilerServices;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Tests.Graphics;
using NeoGeo.Core.Video;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Golden;

/// <summary>
/// Golden tests (T09): each capture of <c>tests/data/captures</c> is rendered with the real ROMs and compared pixel
/// for pixel with the MAME snapshot of the same frame (SNAP chunk). On a mismatch, a PNG (MAME | renderer |
/// differences) is written to <c>GoldenDiffs/</c> in the test output folder. Known mismatches are skipped by
/// <c>scenes.json</c> with a reason pointing to the T09 sheet.
/// </summary>
[Trait("Category", "RequiresRoms")]
public sealed class GoldenRenderTests(ITestOutputHelper output)
{
    public static TheoryData<string> SceneIds()
    {
        var data = new TheoryData<string>();
        if (GoldenCorpus.Directory is null)
        {
            data.Add(new TheoryDataRow<string>("(no corpus)") { Skip = "tests/data/captures/scenes.json not found above the test binaries." });
            return data;
        }

        foreach (var scene in GoldenCorpus.Scenes)
        {
            data.Add(new TheoryDataRow<string>(scene.Id) { Skip = scene.Skip });
        }

        return data;
    }

    [RequiresRomsTheory]
    [MemberData(nameof(SceneIds))]
    public void Capture_RendersLikeMame(string id)
    {
        var scene = GoldenCorpus.Scenes.Single(s => s.Id == id);
        var capture = CaptureFile.Read(GoldenCorpus.CapturePath(scene));
        Assert.Equal(scene.Game, capture.Meta.Game);
        Assert.Equal(scene.Frame, capture.Meta.Frame);
        Assert.NotNull(capture.SnapshotPng);

        if (!GoldenCorpus.TryGetRoms(scene.Game, out var roms, out var error))
        {
            Assert.Skip($"ROMs of {scene.Game} not available: {error}");
        }

        var expected = PngReader.Read(new MemoryStream(capture.SnapshotPng!));
        var frame = FrameBuffer.Create();
        new LspcRenderer().Render(capture.VideoState, roms, RenderOptions.Default, frame);
        var actual = frame.Image;
        Assert.Equal((capture.Meta.ScreenWidth, capture.Meta.ScreenHeight), (expected.Width, expected.Height));
        Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));

        var differences = GoldenComparer.CountDifferences(expected, actual);
        if (differences > 0)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "GoldenDiffs", id + ".png");
            GoldenComparer.WriteDiffPng(path, expected, actual);
            output.WriteLine($"Difference image: {path}");
            Assert.Fail($"{id}: {differences} pixels differ from MAME ({GoldenComparer.DescribeRows(expected, actual)}).");
        }

        output.WriteLine($"{id} ({scene.Game}, frame {scene.Frame}): identical to MAME.");
    }
}

/// <summary>[Theory] skipped when the ROMs directory is unavailable. Use with [Trait("Category","RequiresRoms")].</summary>
public sealed class RequiresRomsTheoryAttribute : TheoryAttribute
{
    public RequiresRomsTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber) =>
        Skip = TestEnvironment.SkipReason(TestEnvironment.RomsVar, TestEnvironment.HasRoms);
}
