using System.Diagnostics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Rom.Decoding;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>Not run in parallel with other tests, so that the timings mean something.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerfCollection
{
    public const string Name = "Perf";
}

/// <summary>
/// Micro-benchmark of the renderer. Objective (plan, T06): a full 320 × 224 frame with 381 sprites in less than
/// 2 ms in Release on a desktop machine. The measured time is written to the test output
/// (<c>dotnet test -c Release --filter Category=Perf --logger "console;verbosity=detailed"</c>).
/// The objective itself is asserted only when the environment variable <c>NSW_PERF_STRICT</c> is <c>1</c>
/// (optimized build on a quiet desktop machine); otherwise the bound is generous, so that Debug builds and
/// shared CI machines only catch gross regressions.
/// </summary>
[Trait("Category", "Perf")]
[Collection(PerfCollection.Name)]
public class RenderPerfTests(ITestOutputHelper output)
{
    /// <summary>Objective of the plan, in milliseconds per frame.</summary>
    private const double ObjectiveMs = 2.0;

    [Fact]
    public void FullFrame_381Sprites_AtTheLineLimit()
    {
        var scene = StressScene.Create();

        var (best, median) = Measure(scene, RenderOptions.Default);

        output.WriteLine($"320x224, 381 sprites (about 96 per line), fix layer: best {best:F3} ms, median {median:F3} ms per frame ({BuildKind()}).");
        AssertWithinBudget(best);
    }

    [Fact]
    public void FullPlane_AllSprites_NoLimits()
    {
        var scene = StressScene.Create();
        var options = RenderOptions.Default with { Area = RenderArea.FullPlane, EnforceSpriteLimits = false };

        var (best, median) = Measure(scene, options);

        output.WriteLine($"512x512 full plane, 448 sprites, no limit: best {best:F3} ms, median {median:F3} ms per frame ({BuildKind()}).");

        // No objective in the plan for the full plane (2.3 times the lines, no per-line limit): informative,
        // with a loose bound against gross regressions.
        Assert.True(best < (IsOptimized() ? 8 * ObjectiveMs : 100 * ObjectiveMs), $"Full plane render took {best:F3} ms.");
    }

    internal static (double BestMs, double MedianMs) Measure(StressScene scene, RenderOptions options, int batches = 15, int framesPerBatch = 40)
    {
        var renderer = new LspcRenderer();
        var frame = FrameBuffer.Create(options.Area);
        var optimized = IsOptimized();
        if (!optimized)
        {
            // Debug build: the figures mean little, keep the test short.
            batches = 3;
            framesPerBatch = 5;
        }

        // Warm-up: let the JIT reach its optimized tier.
        var warmup = Stopwatch.StartNew();
        var warmupFrames = 0;
        while (warmupFrames < (optimized ? 200 : 5) || (optimized && warmup.ElapsedMilliseconds < 400))
        {
            scene.Render(renderer, options, frame);
            warmupFrames++;
        }

        var times = new double[batches];
        for (var batch = 0; batch < batches; batch++)
        {
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < framesPerBatch; i++)
            {
                scene.Render(renderer, options, frame);
            }

            times[batch] = watch.Elapsed.TotalMilliseconds / framesPerBatch;
        }

        Array.Sort(times);
        return (times[0], times[batches / 2]);
    }

    internal static bool IsOptimized() =>
        typeof(LspcRenderer).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false) is not [DebuggableAttribute { IsJITOptimizerDisabled: true }, ..];

    internal static string BuildKind() => IsOptimized() ? "optimized build" : "debug build";

    internal static void AssertWithinBudget(double bestMs)
    {
        // Strict: the objective. Otherwise 4 times the objective for an optimized build (slow or loaded CI
        // machine), 50 times for a Debug build (5 to 10 times slower).
        var strict = Environment.GetEnvironmentVariable("NSW_PERF_STRICT") == "1";
        var limit = !IsOptimized() ? 50 * ObjectiveMs : strict ? ObjectiveMs : 4 * ObjectiveMs;
        Assert.True(bestMs < limit, $"A frame took {bestMs:F3} ms; the limit is {limit} ms ({BuildKind()}{(strict ? ", strict" : string.Empty)}).");
    }
}

/// <summary>
/// Worst realistic frame: the 381 sprites the hardware scans, all full width, spread so that about 96 of them
/// (the hardware limit) cross every scanline, plus a busy fix layer.
/// </summary>
internal sealed class StressScene
{
    private StressScene(VideoState state, SpriteTileSet sprites, FixTileSet gameFix, FixTileSet biosFix, ZoomRom zoom)
    {
        State = state;
        Sprites = sprites;
        GameFix = gameFix;
        BiosFix = biosFix;
        Zoom = zoom;
    }

    public VideoState State { get; }

    public SpriteTileSet Sprites { get; }

    public FixTileSet GameFix { get; }

    public FixTileSet BiosFix { get; }

    public ZoomRom Zoom { get; }

    /// <summary>Synthetic ROMs.</summary>
    public static StressScene Create()
    {
        var random = new Random(2024);
        var tilePixels = new byte[512 * 256];
        for (var i = 0; i < tilePixels.Length; i++)
        {
            tilePixels[i] = random.Next(4) == 0 ? (byte)0 : (byte)random.Next(1, 16);
        }

        var fix = FixTileSet.FromRom(TileEncoders.EncodeFix(RenderKit.RandomFixPixels(256, seed: 7, opaque: false)));
        return Create(RenderKit.SpriteTiles(tilePixels), fix, fix, RenderKit.Zoom);
    }

    /// <summary>The same scene over the given ROMs (e.g. real ones).</summary>
    public static StressScene Create(SpriteTileSet sprites, FixTileSet gameFix, FixTileSet biosFix, ZoomRom zoom)
    {
        var random = new Random(77);
        var state = RenderKit.NewState();
        var tileCount = Math.Max(sprites.TileCount, 1);
        for (var sprite = 0; sprite < VideoState.Scb1SpriteCount; sprite++)
        {
            // 4 tiles high (64 lines) over a 240 line range: 381 × 64 / 240 = about 101 sprites per scanline.
            var x = (sprite * 37) % 320;
            var y = ((sprite * 53) % 240) - 16;
            state.SetAttributes(sprite, new SpriteAttributes(zoomH: 15, zoomV: 255, y, sticky: false, size: 4, x));
            for (var t = 0; t < VideoState.TilesPerSprite; t++)
            {
                state.SetTile(sprite, t, new SpriteTileEntry((uint)random.Next(tileCount), random.Next(16, 256), random.Next(2) == 0, random.Next(2) == 0));
            }
        }

        for (var col = 0; col < VideoState.FixColumns; col++)
        {
            for (var row = 0; row < VideoState.FixRows; row++)
            {
                state.SetFixCell(col, row, new FixCell(random.Next(Math.Max(gameFix.TileCount, 1)), random.Next(16)));
            }
        }

        return new StressScene(state, sprites, gameFix, biosFix, zoom);
    }

    public void Render(LspcRenderer renderer, RenderOptions options, FrameBuffer frame) =>
        renderer.Render(State, Sprites, GameFix, BiosFix, Zoom, options, frame);
}
