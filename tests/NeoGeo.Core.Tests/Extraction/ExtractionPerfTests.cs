using System.Diagnostics;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Extraction;

/// <summary>
/// Plan objective: extracting the 381 sprites of a frame takes less than 1 ms. Same policy as the render benchmark:
/// strict with <c>NSW_PERF_STRICT=1</c> on an optimized build, generous otherwise.
/// </summary>
[Trait("Category", "Perf")]
[Collection(PerfCollection.Name)]
public class ExtractionPerfTests(ITestOutputHelper output)
{
    private const double ObjectiveMs = 1.0;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Extracting_381_sprites_is_fast(bool merge)
    {
        var state = BuildState();
        var options = ExtractionOptions.Default with { MergeNeighbours = merge, IgnoreOffscreen = true };
        bool optimized = RenderPerfTests.IsOptimized();

        for (int i = 0; i < (optimized ? 200 : 5); i++)
        {
            ObjectExtractor.Extract(state, options);
        }

        double best = double.MaxValue;
        for (int batch = 0; batch < 5; batch++)
        {
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                ObjectExtractor.Extract(state, options);
            }

            best = Math.Min(best, watch.Elapsed.TotalMilliseconds / 20);
        }

        output.WriteLine($"Extraction (merge: {merge}): {best:F4} ms ({RenderPerfTests.BuildKind()}).");
        bool strict = Environment.GetEnvironmentVariable("NSW_PERF_STRICT") == "1";
        double limit = !optimized ? 50 * ObjectiveMs : strict ? ObjectiveMs : 4 * ObjectiveMs;
        Assert.True(best < limit, $"Extraction took {best:F3} ms; the limit is {limit} ms.");
    }

    /// <summary>381 sprites: rows of 16-pixel single sprites (half of them adjacent) and sticky chains.</summary>
    private static VideoState BuildState()
    {
        var random = new Random(5);
        var state = new VideoState();
        for (int sprite = 0; sprite < LspcRenderer.MaxSpritesPerFrame; sprite++)
        {
            bool sticky = sprite % 4 == 3;
            int x = (sprite * 16) & 0x1FF;
            int y = random.Next(0, 4) * 32;
            RenderKit.SetSprite(state, sprite, x, y, 2, zoomH: random.Next(14, 16), sticky: sticky);
        }

        return state;
    }
}
