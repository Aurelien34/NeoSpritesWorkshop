using NeoGeo.Core.Rom;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Rom.Sources;

public sealed class ZoomRomGenerateTests
{
    [Fact]
    public void Generate_IsTheTableUsedByTheRendererTests()
    {
        var generated = ZoomRom.Generate();

        Assert.Equal(ZoomRom.RomSize, generated.Data.Length);
        Assert.True(generated.Data[..ZoomRom.UsedSize].SequenceEqual(RenderKit.BuildL0Table()));
        Assert.True(generated.Data[ZoomRom.UsedSize..].SequenceEqual(generated.Data[..ZoomRom.UsedSize]), "Second half must mirror the first.");
        Assert.True(ZoomRom.Default.Data.SequenceEqual(generated.Data));
    }

    [Fact]
    public void Generate_KnownRows()
    {
        var zoom = ZoomRom.Default;
        for (var line = 0; line < 256; line++)
        {
            Assert.Equal(line, zoom.GetEntry(255, line)); // full size: identity
        }

        Assert.Equal(0x88, zoom.GetEntry(0, 0)); // zoom 0 keeps a single line (reverse(0x88 ^ 0x88) = 0)
        Assert.Equal(0xFF, zoom.GetEntry(0, 1));
    }

    [RequiresRomsFact]
    [Trait("Category", "RequiresRoms")]
    public void Generate_IsTheRealL0Rom()
    {
        var lo = RomZips.ReadEntry("neogeo", "000-lo.lo");
        if (lo is null)
        {
            Assert.Skip("neogeo.zip (000-lo.lo) not found in NSW_ROMS_DIR.");
        }

        Assert.True(ZoomRom.Generate().Data.SequenceEqual(lo), "The generated table differs from 000-lo.lo.");
    }
}
