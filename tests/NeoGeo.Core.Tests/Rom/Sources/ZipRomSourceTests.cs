using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Core.Tests.Rom.Sources;

public sealed class ZipRomSourceTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly byte[] _sfix = RomFixtures.Random(0x20000, 30);
    private readonly byte[] _fix = RomFixtures.Random(0x4000, 31);

    public ZipRomSourceTests() =>
        RomFixtures.WriteZip(_temp.Combine("neogeo.zip"), ("sfix.sfix", _sfix), ("000-lo.lo", new byte[0x20000]));

    public void Dispose() => _temp.Dispose();

    private RomFileInfo SfixInfo => RomFixtures.Rom("sfix.sfix", "fixedbios", 0, _sfix);

    [Fact]
    public void Load_StandardGame_RebuildsTheRegionsMatchingFilesByCrc()
    {
        // Region of 2 C-ROM pairs, ROM_LOAD16_BYTE at 0/1 and 0x8000/0x8001; zip names differ from MAME's.
        var region = RomFixtures.Random(0x10000, 1);
        var (c1, c2) = RomFixtures.SplitPair(region.AsSpan(0, 0x8000));
        var (c3, c4) = RomFixtures.SplitPair(region.AsSpan(0x8000));
        RomFixtures.WriteZip(
            _temp.Combine("std.zip"),
            ("std-c1.bin", c1), ("std-c2.bin", c2), ("std-c3.bin", c3), ("std-c4.bin", c4), ("std-s1.bin", _fix));
        var layout = new GameRomLayout("std", null, "neogeo",
        [
            RomFixtures.Rom("001-c1.c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("001-c2.c2", "cslot1:sprites", 1, c2),
            RomFixtures.Rom("001-c3.c3", "cslot1:sprites", 0x8000, c3),
            RomFixtures.Rom("001-c4.c4", "cslot1:sprites", 0x8001, c4),
            RomFixtures.Rom("001-s1.s1", "cslot1:fixed", 0, _fix),
            RomFixtures.Rom("001-p1.p1", "cslot1:maincpu", 0, [1, 2, 3]),
            SfixInfo,
            RomFixtures.Rom("000-lo.lo", "spritegen:zoomy", 0, new byte[0x20000]),
        ]);

        var source = new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout));

        Assert.True(source.TryLoad("STD", out var set, out var error), error);
        Assert.Equal("std", set.GameCode);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(region), set.Sprites);
        RomFixtures.AssertSameTiles(FixTileSet.FromRom(_fix), set.GameFix);
        RomFixtures.AssertSameTiles(FixTileSet.FromRom(_sfix), set.BiosFix);
        Assert.Same(ZoomRom.Default, set.Zoom);
        Assert.Contains("std.zip", set.Origin);
        Assert.Contains("neogeo.zip", set.Origin);
    }

    [Fact]
    public void Load_Clone_FindsTheFilesOfItsParent()
    {
        var region = RomFixtures.Random(0x4000, 2);
        var (c1, c2) = RomFixtures.SplitPair(region);
        var cloneFix = RomFixtures.Random(0x1000, 3);
        RomFixtures.WriteZip(_temp.Combine("parent.zip"), ("c1", c1), ("c2", c2), ("s1", _fix));
        RomFixtures.WriteZip(_temp.Combine("clone.zip"), ("s1", cloneFix));
        var layout = new GameRomLayout("clone", "parent", "neogeo",
        [
            RomFixtures.Rom("c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("c2", "cslot1:sprites", 1, c2),
            RomFixtures.Rom("s1", "cslot1:fixed", 0, cloneFix),
            SfixInfo,
        ]);

        Assert.True(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("clone", out var set, out var error), error);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(region), set.Sprites);
        RomFixtures.AssertSameTiles(FixTileSet.FromRom(cloneFix), set.GameFix); // the clone's own file, same name as the parent's
    }

    [Fact]
    public void Load_GapsBetweenBanks_AreLeftEmpty()
    {
        // kizuna-like: pair 0 at 0, pair 1 at 0x10000 (gap from 0x4000 to 0x10000).
        var p0 = RomFixtures.Random(0x4000, 4);
        var p1 = RomFixtures.Random(0x4000, 5);
        var (c1, c2) = RomFixtures.SplitPair(p0);
        var (c3, c4) = RomFixtures.SplitPair(p1);
        RomFixtures.WriteZip(_temp.Combine("gaps.zip"), ("c1", c1), ("c2", c2), ("c3", c3), ("c4", c4));
        var layout = new GameRomLayout("gaps", null, "neogeo",
        [
            RomFixtures.Rom("c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("c2", "cslot1:sprites", 1, c2),
            RomFixtures.Rom("c3", "cslot1:sprites", 0x10000, c3),
            RomFixtures.Rom("c4", "cslot1:sprites", 0x10001, c4),
            SfixInfo,
        ]);
        var expected = new byte[0x14000];
        p0.CopyTo(expected, 0);
        p1.CopyTo(expected, 0x10000);

        Assert.True(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("gaps", out var set, out var error), error);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(expected), set.Sprites);
        Assert.Same(FixTileSet.Empty, set.GameFix);
    }

    [Fact]
    public void Load_RomContinueOverride_SplitsTheFile()
    {
        // aof-like: each C-ROM is loaded in two halves, at 0 and 0x8000 (pair 0) and at 0x4000 and 0xC000 (pair 1).
        var region = RomFixtures.Random(0x10000, 6);
        var (c1a, c2a) = RomFixtures.SplitPair(region.AsSpan(0, 0x4000));
        var (c1b, c2b) = RomFixtures.SplitPair(region.AsSpan(0x8000, 0x4000));
        var (c3a, c4a) = RomFixtures.SplitPair(region.AsSpan(0x4000, 0x4000));
        var (c3b, c4b) = RomFixtures.SplitPair(region.AsSpan(0xC000, 0x4000));
        byte[] c1 = [.. c1a, .. c1b], c2 = [.. c2a, .. c2b], c3 = [.. c3a, .. c3b], c4 = [.. c4a, .. c4b];
        RomFixtures.WriteZip(_temp.Combine("cont.zip"), ("c1", c1), ("c2", c2), ("c3", c3), ("c4", c4));
        RomFileInfo[] sprites =
        [
            RomFixtures.Rom("c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("c2", "cslot1:sprites", 1, c2),
            RomFixtures.Rom("c3", "cslot1:sprites", 0x4000, c3),
            RomFixtures.Rom("c4", "cslot1:sprites", 0x4001, c4),
        ];
        var overrides = new Dictionary<string, RomLoadOverride>
        {
            ["c1"] = new("c1", sprites[0].Crc32!.Value, 2, [new(0, 0x2000), new(0x8000, 0x2000)]),
            ["c2"] = new("c2", sprites[1].Crc32!.Value, 2, [new(1, 0x2000), new(0x8001, 0x2000)]),
            ["c3"] = new("c3", sprites[2].Crc32!.Value, 2, [new(0x4000, 0x2000), new(0xC000, 0x2000)]),
            ["c4"] = new("c4", sprites[3].Crc32!.Value, 2, [new(0x4001, 0x2000), new(0xC001, 0x2000)]),
        };
        var layout = new GameRomLayout("cont", null, "neogeo", [.. sprites, SfixInfo]);
        var source = new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout), (_, rom) => overrides.GetValueOrDefault(rom.Name));

        Assert.True(source.TryLoad("cont", out var set, out var error), error);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(region), set.Sprites);
    }

    [Fact]
    public void Load_Load32ByteOverride_InterleavesFourFiles()
    {
        var region = RomFixtures.Random(0x8000, 7);
        var files = new byte[4][];
        for (var f = 0; f < 4; f++)
        {
            files[f] = new byte[0x2000];
            for (var i = 0; i < files[f].Length; i++)
            {
                files[f][i] = region[(4 * i) + f];
            }
        }

        RomFixtures.WriteZip(_temp.Combine("p32.zip"), ("a", files[0]), ("b", files[1]), ("c", files[2]), ("d", files[3]));
        var roms = new RomFileInfo[4];
        var overrides = new Dictionary<string, RomLoadOverride>();
        for (var f = 0; f < 4; f++)
        {
            var name = ((char)('a' + f)).ToString();
            roms[f] = RomFixtures.Rom(name, "cslot1:sprites", f, files[f]);
            overrides[name] = new(name, roms[f].Crc32!.Value, 4, [new(f, 0x2000)]);
        }

        var layout = new GameRomLayout("p32", null, "neogeo", [.. roms, SfixInfo]);
        var source = new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout), (_, rom) => overrides.GetValueOrDefault(rom.Name));

        Assert.True(source.TryLoad("p32", out var set, out var error), error);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(region), set.Sprites);
    }

    [Fact]
    public void Load_MissingFile_SaysWhichFileAndWhichZips()
    {
        var c1 = RomFixtures.Random(0x1000, 8);
        RomFixtures.WriteZip(_temp.Combine("miss.zip"), ("c1", c1));
        var layout = new GameRomLayout("miss", "missparent", "neogeo",
        [
            RomFixtures.Rom("c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("202-c2.c2", "cslot1:sprites", 1, RomFixtures.Random(0x1000, 9)),
            SfixInfo,
        ]);

        Assert.False(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("miss", out var set, out var error));
        Assert.Null(set);
        Assert.StartsWith("zip: ", error);
        Assert.Contains("'202-c2.c2'", error);
        Assert.Contains("miss.zip, neogeo.zip", error);
        Assert.Contains("missparent.zip", error); // reported as absent from the folder
        Assert.Contains(_temp.Path, error);
    }

    [Fact]
    public void Load_MissingBiosZip_IsReported()
    {
        File.Delete(_temp.Combine("neogeo.zip"));
        var c1 = RomFixtures.Random(0x1000, 10);
        RomFixtures.WriteZip(_temp.Combine("nobios.zip"), ("c1", c1));
        var layout = new GameRomLayout("nobios", null, "neogeo", [RomFixtures.Rom("c1", "cslot1:sprites", 0, c1), SfixInfo]);

        Assert.False(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("nobios", out _, out var error));
        Assert.Contains("'sfix.sfix'", error);
        Assert.Contains("neogeo.zip", error);
    }

    [Fact]
    public void Load_BadCrc_IsAnError()
    {
        var c1 = RomFixtures.Random(0x1000, 11);
        RomFixtures.WriteZip(_temp.Combine("bad.zip"), ("c1", c1));
        var wrong = new RomFileInfo("c1", "cslot1:sprites", 0, c1.Length, Crc32.Compute(c1) ^ 1);
        var layout = new GameRomLayout("bad", null, "neogeo", [wrong, SfixInfo]);

        Assert.False(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("bad", out _, out var error));
        Assert.Contains("bad CRC-32", error);
        Assert.Contains("bad.zip", error);
    }

    [Fact]
    public void Load_WrongSize_IsAnError()
    {
        var c1 = RomFixtures.Random(0x1000, 12);
        RomFixtures.WriteZip(_temp.Combine("size.zip"), ("c1", c1));
        var layout = new GameRomLayout("size", null, "neogeo", [new RomFileInfo("c1", "cslot1:sprites", 0, 0x2000, null) with { Crc32 = 1 }, SfixInfo]);

        Assert.False(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("size", out _, out var error));
        Assert.Contains("4096 bytes, 8192 expected", error);
    }

    [Fact]
    public void Load_UnknownGameOrIncompleteLayout_IsAnError()
    {
        var provider = new InMemoryLayoutProvider(
            new GameRomLayout("nospr", null, "neogeo", [SfixInfo]),
            new GameRomLayout("nobiosfix", null, "neogeo", [RomFixtures.Rom("c1", "cslot1:sprites", 0, [1, 2])]));
        var source = new ZipRomSource(_temp.Path, provider);

        Assert.False(source.TryLoad("unknown", out _, out var error));
        Assert.Contains("unknown game 'unknown'", error);
        Assert.False(source.TryLoad("nospr", out _, out error));
        Assert.Contains("no sprite ROM", error);
        Assert.False(source.TryLoad("nobiosfix", out _, out error));
        Assert.Contains("no BIOS fix ROM", error);
    }

    [Fact]
    public void Load_NoDumpEntries_AreSkipped()
    {
        var region = RomFixtures.Random(0x2000, 13);
        var (c1, c2) = RomFixtures.SplitPair(region);
        RomFixtures.WriteZip(_temp.Combine("nodump.zip"), ("c1", c1), ("c2", c2));
        var layout = new GameRomLayout("nodump", null, "neogeo",
        [
            RomFixtures.Rom("c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("c2", "cslot1:sprites", 1, c2),
            new RomFileInfo("s1", "cslot1:fixed", 0, 0x20000, null),
            SfixInfo,
        ]);

        Assert.True(new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout)).TryLoad("nodump", out var set, out var error), error);
        Assert.Same(FixTileSet.Empty, set.GameFix);
    }

    [Fact]
    public async Task LoadAsync_ReportsProgress()
    {
        var c1 = RomFixtures.Random(0x1000, 14);
        RomFixtures.WriteZip(_temp.Combine("asy.zip"), ("c1", c1));
        var layout = new GameRomLayout("asy", null, "neogeo", [RomFixtures.Rom("c1", "cslot1:sprites", 0, c1), SfixInfo]);
        var values = new List<double>();

        var result = await new ZipRomSource(_temp.Path, new InMemoryLayoutProvider(layout))
            .LoadAsync("asy", new SyncProgress(values.Add), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.Error);
        Assert.True(values.Count >= 3);
        Assert.Equal(1.0, values[^1]);
    }

    [Fact]
    public void GameRomLayout_ZipSearchOrder_RemovesDuplicates()
    {
        Assert.Equal(["g", "p", "neogeo"], new GameRomLayout("g", "p", "neogeo", []).ZipSearchOrder);
        Assert.Equal(["g", "neogeo"], new GameRomLayout("g", null, "NeoGeo", []).ZipSearchOrder.Select(n => n.ToLowerInvariant()));
        Assert.Equal(["neogeo"], new GameRomLayout("neogeo", null, "neogeo", []).ZipSearchOrder);
        Assert.Equal("sprites", new RomFileInfo("x", "cslot1:sprites", 0, 0, null).RegionName);
        Assert.Equal("fixedbios", new RomFileInfo("x", "fixedbios", 0, 0, null).RegionName);
    }

    private sealed class SyncProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
