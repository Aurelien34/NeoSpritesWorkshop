using NeoGeo.Core.Video;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>
/// Rendering with real ROMs read from the zips of <c>NSW_ROMS_DIR</c> (never committed): real tiles, real SFIX,
/// real L0 table. The video states are synthetic; the comparison with real MAME screenshots is the job of the
/// golden corpus (T09).
/// </summary>
[Trait("Category", "RequiresRoms")]
[Collection(PerfCollection.Name)]
public class RealRomRenderTests(ITestOutputHelper output)
{
    [RequiresRomsFact]
    public void GeneratedL0Table_IsTheRealRom()
    {
        var lo = RomZips.ReadEntry("neogeo", "000-lo.lo");
        if (lo is null)
        {
            Assert.Skip("neogeo.zip (000-lo.lo) not found in NSW_ROMS_DIR.");
        }

        // The synthetic tests use a table generated from its rule (RenderKit.BuildL0Table): it must be the real one.
        var generated = RenderKit.BuildL0Table();
        Assert.Equal(0x20000, lo.Length);
        Assert.True(lo.AsSpan(0, 0x10000).SequenceEqual(generated), "The generated L0 table differs from 000-lo.lo.");
        Assert.True(lo.AsSpan(0x10000).SequenceEqual(generated), "The second half of 000-lo.lo is not a copy of the first.");
    }

    [RequiresRomsFact]
    public void RealRoms_RandomScenes_MatchMame()
    {
        // pbobblen: 5 MiB sprite region (address mask rounded up to 8 MiB); mslug: 16 MiB.
        var tested = 0;
        foreach (var game in (string[])["pbobblen", "mslug"])
        {
            var roms = RomZips.Load(game);
            if (roms is null)
            {
                output.WriteLine($"{game}.zip or neogeo.zip not found: skipped.");
                continue;
            }

            tested++;
            for (var seed = 1; seed <= 4; seed++)
            {
                foreach (var hiddenRatio in (double[])[0.3, 0.9])
                {
                    var scene = RandomScene.Create(seed, hiddenRatio, roms.Sprites, roms.GameFixRom, roms.BiosFixRom, roms.Zoom);

                    var expected = scene.RenderReference();
                    var actual = scene.Render();

                    MameEquivalenceTests.AssertSameImage(expected, actual.Image.Pixels, LspcRenderer.VisibleWidth);
                }
            }

            output.WriteLine($"{game}: {roms.Sprites.TileCount} sprite tiles (mask {roms.Sprites.AddressMask:X}), 8 random scenes identical to the MAME port.");
        }

        if (tested == 0)
        {
            Assert.Skip("No game zip (pbobblen, mslug) with neogeo.zip found in NSW_ROMS_DIR.");
        }
    }

    [RequiresRomsFact]
    [Trait("Category", "Perf")]
    public void RealRoms_FullFrame_Timing()
    {
        // lastbld2: 48 MiB of sprite data (96 MiB decoded), so that tile rows are spread over a large memory area.
        var roms = RomZips.Load("lastbld2") ?? RomZips.Load("mslug");
        if (roms is null)
        {
            Assert.Skip("No game zip (lastbld2, mslug) with neogeo.zip found in NSW_ROMS_DIR.");
        }

        var scene = StressScene.Create(roms.Sprites, roms.GameFix, roms.BiosFix, roms.Zoom);

        var (best, median) = RenderPerfTests.Measure(scene, RenderOptions.Default);

        output.WriteLine($"Real ROMs ({roms.Sprites.TileCount} tiles), 320x224, 381 sprites: best {best:F3} ms, median {median:F3} ms per frame ({RenderPerfTests.BuildKind()}).");
        RenderPerfTests.AssertWithinBudget(best);
    }
}
