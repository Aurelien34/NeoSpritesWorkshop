using NeoGeo.Core.Rom.Sources;
using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests;

public sealed class GameCatalogTests
{
    private static IReadOnlyList<NeoGeoGame> ParseSample()
    {
        using var stream = File.OpenRead(FakeMame.SampleListXml);
        return GameCatalog.ParseListXml(stream, TestContext.Current.CancellationToken);
    }

    [Fact]
    public void ParseListXml_KeepsTheMachinesWithTheNeoGeoSpriteGenerator()
    {
        var games = ParseSample();

        // puckman (other driver) and neosprite_opt (device) are left out
        Assert.Equal(["neogeo", "pbobblen", "pbobblenb", "kf2k3pcb"], games.Select(g => g.Name));
        var bios = games[0];
        Assert.True(bios.IsBios);
        var pbobblen = games[1];
        Assert.Equal("Puzzle Bobble / Bust-A-Move (Neo-Geo, NGM-083)", pbobblen.Description);
        Assert.Equal("1994", pbobblen.Year);
        Assert.Equal("Taito", pbobblen.Manufacturer);
        Assert.Equal("neogeo", pbobblen.RomOf);
        Assert.Null(pbobblen.CloneOf);
        Assert.Equal("neogeo/neogeo.cpp", pbobblen.SourceFile);
        Assert.False(pbobblen.IsBios);
        Assert.True(pbobblen.IsRunnable);
        var clone = games[2];
        Assert.Equal("pbobblen", clone.CloneOf);
        Assert.True(clone.IsClone);
    }

    [Fact]
    public void ParseListXml_KeepsTheSpriteAndFixRoms()
    {
        var pbobblen = ParseSample().Single(g => g.Name == "pbobblen");

        Assert.Equal(["fixed", "fixedbios", "sprites", "sprites", "sprites", "sprites", "sprites", "sprites"], pbobblen.Roms.Select(r => r.RegionName));
        var c3 = pbobblen.Roms.Single(r => r.Name == "068-c3.c3");
        Assert.Equal(new RomFileInfo("068-c3.c3", "cslot1:sprites", 0x200000, 1048576, 0x4b641ba1), c3);
        Assert.Equal(0x200001, pbobblen.Roms.Single(r => r.Name == "068-c4.c4").Offset);
        Assert.Equal(new RomFileInfo("sfix.sfix", "fixedbios", 0, 131072, 0xc2ea0cfd), pbobblen.Roms.Single(r => r.RegionName == "fixedbios"));
    }

    [Fact]
    public void TryGetLayout_GivesCloneParentAndBios()
    {
        using var temp = new TempFolder();
        var catalog = new GameCatalog(new MameInstallation(temp.Combine("Mame.exe")), temp.Combine("cache"), [temp.Path]);
        Assert.False(catalog.TryGetLayout("pbobblen", out _, out var error));
        Assert.Contains("not loaded", error);
        catalog.Load(ParseSample());

        Assert.True(catalog.TryGetLayout("PBOBBLENB", out var clone, out error), error);
        Assert.Equal(("pbobblenb", "pbobblen", "neogeo"), (clone.GameCode, clone.CloneOf, clone.Bios));
        Assert.Equal(["pbobblenb", "pbobblen", "neogeo"], clone.ZipSearchOrder);

        Assert.True(catalog.TryGetLayout("pbobblen", out var parent, out _));
        Assert.Equal((null, "neogeo"), (parent.CloneOf, parent.Bios));
        Assert.Equal(8, parent.Roms.Count);

        Assert.True(catalog.TryGetLayout("kf2k3pcb", out var pcb, out _));
        Assert.Null(pcb.Bios);

        Assert.False(catalog.TryGetLayout("puckman", out _, out error));
        Assert.Contains("puckman", error);
    }

    [Fact]
    public void RomPresence_ZipSevenZipOrFolderInAnyRomPath()
    {
        using var temp = new TempFolder();
        var roms1 = temp.CreateDirectory("roms one");
        var roms2 = temp.CreateDirectory("roms deux é");
        File.WriteAllText(Path.Combine(roms2, "pbobblen.zip"), "");
        Directory.CreateDirectory(Path.Combine(roms1, "pbobblenb"));
        File.WriteAllText(Path.Combine(roms1, "neogeo.7z"), "");
        var catalog = new GameCatalog(new MameInstallation(temp.Combine("Mame.exe")), temp.Combine("cache"), [roms1, roms2]);

        catalog.Load(ParseSample());

        Assert.Equal(Path.Combine(roms2, "pbobblen.zip"), catalog.Find("pbobblen")!.RomLocation);
        Assert.Equal(Path.Combine(roms1, "pbobblenb"), catalog.Find("pbobblenb")!.RomLocation);
        Assert.False(catalog.Find("kf2k3pcb")!.HasRom);
        Assert.Equal(["pbobblen", "pbobblenb"], catalog.AvailableGames.Select(e => e.Name)); // the BIOS is not a game
        Assert.Equal(roms2, catalog.FindRomDirectory("pbobblen"));
        Assert.Equal(roms1, catalog.FindRomDirectory("kf2k3pcb"));

        File.WriteAllText(Path.Combine(roms1, "kf2k3pcb.zip"), "");
        catalog.RefreshRomPresence();
        Assert.True(catalog.Find("kf2k3pcb")!.HasRom);
    }

    [Fact]
    public async Task LoadAsync_RunsListXmlOnce_ThenUsesTheCache()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.CreateDirectory("MAME é"), mameIni: "rompath roms\n");
        Directory.CreateDirectory(Path.Combine(mame.Directory, "roms"));
        File.WriteAllText(Path.Combine(mame.Directory, "roms", "pbobblen.zip"), "");
        var cacheDir = temp.Combine("app data", "games");
        var ct = TestContext.Current.CancellationToken;

        var first = new GameCatalog(mame, cacheDir);
        await first.LoadAsync(ct: ct);
        Assert.False(first.LoadedFromCache);
        Assert.Equal(4, first.Entries.Count);
        Assert.True(first.Find("pbobblen")!.HasRom);
        Assert.True(File.Exists(first.GetCacheFilePath("0.276")));

        // without the -listxml output, only the cache can answer
        File.Delete(Path.Combine(mame.Directory, "listxml.xml"));
        var second = new GameCatalog(new MameInstallation(mame.ExecutablePath), cacheDir);
        await second.LoadAsync(ct: ct);
        Assert.True(second.LoadedFromCache);
        Assert.Equal(first.Entries.Select(e => e.Game.Roms.Count), second.Entries.Select(e => e.Game.Roms.Count));
        Assert.True(second.TryGetLayout("pbobblenb", out var layout, out _));
        Assert.Equal("neogeo", layout.Bios);
        Assert.Equal(first.Find("pbobblen")!.Game.Roms, second.Find("pbobblen")!.Game.Roms);

        // forced refresh, or another build of the executable: -listxml again (fails here: no output file)
        await Assert.ThrowsAsync<MameException>(() => second.LoadAsync(forceRefresh: true, ct));
        File.SetLastWriteTimeUtc(mame.ExecutablePath, DateTime.UtcNow.AddMinutes(-5));
        await Assert.ThrowsAsync<MameException>(() => new GameCatalog(new MameInstallation(mame.ExecutablePath), cacheDir).LoadAsync(ct: ct));
    }

    [Fact]
    public async Task LoadAsync_CancellationStopsAMameStuckInTheMiddleOfItsOutput()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.Path);
        File.WriteAllText(Path.Combine(mame.Directory, "listxml.hang"), "");
        var catalog = new GameCatalog(mame, temp.Combine("cache"), [temp.Path]);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(1));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.LoadAsync(ct: cts.Token));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"cancellation took {watch.Elapsed}");
    }

    [Fact]
    public async Task LoadAsync_IgnoresACorruptCache()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.Path);
        var catalog = new GameCatalog(mame, temp.Combine("cache"), [temp.Path]);
        Directory.CreateDirectory(temp.Combine("cache"));
        File.WriteAllText(catalog.GetCacheFilePath("0.276"), "{ not json");

        await catalog.LoadAsync(ct: TestContext.Current.CancellationToken);

        Assert.False(catalog.LoadedFromCache);
        Assert.Equal(4, catalog.Entries.Count);
    }

    [Trait("Category", "RequiresRoms")]
    [RequiresRomsFact]
    public async Task RealMame_ListsTheNeoGeoGames_AndItsLayoutsLoadFromTheZips()
    {
        var mame = RealMame.Installation ?? Skip<MameInstallation>("No MAME executable in NSW_MAME_DIR.");
        if (!File.Exists(Path.Combine(TestEnvironment.RomsDir!, "pbobblen.zip")))
        {
            Assert.Skip("pbobblen.zip not found in NSW_ROMS_DIR.");
        }

        using var temp = new TempFolder();
        var catalog = new GameCatalog(mame, temp.Combine("cache"), [TestEnvironment.RomsDir!]);
        await catalog.LoadAsync(ct: TestContext.Current.CancellationToken);

        Assert.InRange(catalog.Entries.Count, 250, 400);
        Assert.True(catalog.Find("pbobblen")!.HasRom);
        Assert.Contains(catalog.Entries, e => e.Game.IsBios && e.Name == "neogeo");
        Assert.DoesNotContain(catalog.Entries, e => e.Name == "puckman");

        var zip = new ZipRomSource(TestEnvironment.RomsDir!, catalog);
        Assert.True(zip.TryLoad("pbobblen", out var set, out var error), error);
        Assert.True(set.Sprites.TileCount > 0);

        var cached = new GameCatalog(new MameInstallation(mame.ExecutablePath), temp.Combine("cache"), [TestEnvironment.RomsDir!]);
        await cached.LoadAsync(ct: TestContext.Current.CancellationToken);
        Assert.True(cached.LoadedFromCache);
        Assert.Equal(catalog.Entries.Count, cached.Entries.Count);
    }

    private static T Skip<T>(string reason)
    {
        Assert.Skip(reason);
        return default!;
    }
}
