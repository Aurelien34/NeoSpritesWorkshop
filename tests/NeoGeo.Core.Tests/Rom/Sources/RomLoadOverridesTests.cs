using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Core.Tests.Rom.Sources;

public sealed class RomLoadOverridesTests
{
    [Fact]
    public void Aof_MatchesNeogeoCpp()
    {
        // MAME 0.276 neogeo.cpp, ROM_START( aof ): ROM_LOAD16_BYTE( "044-c1.c1", 0x000000, 0x100000 ) ROM_CONTINUE( 0x400000, 0x100000 ) ...
        var c1 = RomLoadOverrides.FindSprite("aof", new RomFileInfo("044-c1.c1", "cslot1:sprites", 0, 0x200000, 0xddab98a7));
        var c4 = RomLoadOverrides.FindSprite("AOF", new RomFileInfo("renamed.bin", "cslot1:sprites", 0x200001, 0x200000, 0x6235fbaa));

        Assert.NotNull(c1);
        Assert.Equal(2, c1.Step);
        Assert.Equal([new RomChunk(0, 0x100000), new RomChunk(0x400000, 0x100000)], c1.Chunks);
        Assert.NotNull(c4);
        Assert.Equal([new RomChunk(0x200001, 0x100000), new RomChunk(0x600001, 0x100000)], c4.Chunks);
    }

    [Fact]
    public void FindSprite_MatchesByCrcThenByNameWhenTheCrcIsUnknown()
    {
        Assert.NotNull(RomLoadOverrides.FindSprite("aof", new RomFileInfo("044-c2.c2", "cslot1:sprites", 1, 0x200000, null)));
        Assert.Null(RomLoadOverrides.FindSprite("aof", new RomFileInfo("044-c2.c2", "cslot1:sprites", 1, 0x200000, 0x12345678)));
        Assert.Null(RomLoadOverrides.FindSprite("mslug", new RomFileInfo("201-c1.c1", "cslot1:sprites", 0, 0x400000, 0x72df9c25)));
    }

    [Fact]
    public void LegacyGamesWithGapsNeedNoOverride()
    {
        // kizuna, kof95, whp (old CRomBankDefinition.cs) only have gaps between banks: -listxml offsets describe them.
        Assert.DoesNotContain("kizuna", RomLoadOverrides.Games);
        Assert.DoesNotContain("kof95", RomLoadOverrides.Games);
        Assert.DoesNotContain("whp", RomLoadOverrides.Games);
        Assert.Contains("aof", RomLoadOverrides.Games);
    }

    [Fact]
    public void AllOverrides_AreConsistent()
    {
        foreach (var game in RomLoadOverrides.Games)
        {
            var written = new HashSet<long>();
            foreach (var o in RomLoadOverrides.GetSprites(game))
            {
                Assert.True(o.Step is 2 or 4, $"{game} {o.FileName}: step {o.Step}");
                Assert.NotEmpty(o.Chunks);
                foreach (var chunk in o.Chunks)
                {
                    Assert.True(chunk.Length > 0 && chunk.RegionOffset >= 0, $"{game} {o.FileName}");
                    Assert.Equal(o.Chunks[0].RegionOffset % o.Step, chunk.RegionOffset % o.Step);

                    // No two files write the same region byte: check the first byte of each lane of the chunk.
                    Assert.True(written.Add(chunk.RegionOffset), $"{game} {o.FileName}: overlap at {chunk.RegionOffset:X}");
                }
            }
        }
    }
}
