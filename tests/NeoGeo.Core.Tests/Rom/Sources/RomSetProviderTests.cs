using System.Diagnostics.CodeAnalysis;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Core.Tests.Rom.Sources;

public sealed class RomSetProviderTests
{
    [Fact]
    public void TryGet_UsesTheFirstSourceThatSucceeds()
    {
        var first = new FakeSource("cache", "g1");
        var second = new FakeSource("zip", "g1", "g2");
        var provider = new RomSetProvider(first, second);

        Assert.True(provider.TryGet("g2", out var set, out var error), error);
        Assert.Equal("zip", set.Origin);
        Assert.Equal(1, first.Calls);
        Assert.Equal(1, second.Calls);

        Assert.True(provider.TryGet("g1", out set, out _));
        Assert.Equal("cache", set.Origin);
        Assert.Equal(1, second.Calls);
    }

    [Fact]
    public void TryGet_KeepsTheLastGame()
    {
        var source = new FakeSource("cache", "g1", "g2");
        var provider = new RomSetProvider(source);

        Assert.True(provider.TryGet("g1", out var a, out _));
        Assert.True(provider.TryGet("G1", out var b, out _));
        Assert.Same(a, b);
        Assert.Same(a, provider.Current);
        Assert.Equal(1, source.Calls);

        Assert.True(provider.TryGet("g2", out var c, out _));
        Assert.Equal("g2", c.GameCode);
        Assert.Same(c, provider.Current);
        Assert.True(provider.TryGet("g1", out var d, out _));
        Assert.NotSame(a, d); // only one game is kept
        Assert.Equal(3, source.Calls);
    }

    [Fact]
    public void Unload_ReleasesTheKeptGame()
    {
        var source = new FakeSource("cache", "g1");
        var provider = new RomSetProvider(source);
        Assert.True(provider.TryGet("g1", out _, out _));

        provider.Unload();

        Assert.Null(provider.Current);
        Assert.True(provider.TryGet("g1", out _, out _));
        Assert.Equal(2, source.Calls);
    }

    [Fact]
    public void TryGet_Failure_CombinesTheErrorsAndKeepsNothing()
    {
        var provider = new RomSetProvider(new FakeSource("cache", "g1"), new FakeSource("zip"));
        Assert.True(provider.TryGet("g1", out _, out _));

        Assert.False(provider.TryGet("x", out var set, out var error));

        Assert.Null(set);
        Assert.Null(provider.Current);
        Assert.Contains("'x'", error);
        Assert.Contains("cache: no x", error);
        Assert.Contains("zip: no x", error);
    }

    [Fact]
    public void TryGet_WithoutSources_IsAnError()
    {
        Assert.False(new RomSetProvider().TryGet("g", out _, out var error));
        Assert.Contains("No ROM source", error);
    }

    [Fact]
    public async Task GetAsync_FallsBackAndKeeps()
    {
        var provider = new RomSetProvider(new FakeSource("cache"), new FakeSource("zip", "g"));

        var result = await provider.GetAsync("g", null, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded, result.Error);
        Assert.Same(result.Set, provider.Current);

        var again = await provider.GetAsync("g", null, TestContext.Current.CancellationToken);
        Assert.Same(result.Set, again.Set);

        var failure = await provider.GetAsync("h", null, TestContext.Current.CancellationToken);
        Assert.False(failure.Succeeded);
        Assert.Contains("cache: no h", failure.Error);
    }

    [Fact]
    public void Provider_WorksWithTheRealSources()
    {
        using var temp = new TempFolder();
        var sprites = RomFixtures.Random(0x1000, 1);
        var sfix = RomFixtures.Random(0x20000, 2);
        RomFixtures.WriteCache(temp.Combine("cache"), "cached", sprites, null, sfix);
        Directory.CreateDirectory(temp.Combine("roms"));
        var (c1, c2) = RomFixtures.SplitPair(sprites);
        RomFixtures.WriteZip(temp.Combine("roms", "zipped.zip"), ("c1", c1), ("c2", c2));
        RomFixtures.WriteZip(temp.Combine("roms", "neogeo.zip"), ("sfix.sfix", sfix));
        var layouts = new InMemoryLayoutProvider(new GameRomLayout("zipped", null, "neogeo",
        [
            RomFixtures.Rom("c1", "cslot1:sprites", 0, c1),
            RomFixtures.Rom("c2", "cslot1:sprites", 1, c2),
            RomFixtures.Rom("sfix.sfix", "fixedbios", 0, sfix),
        ]));
        var provider = new RomSetProvider(new RegionCacheRomSource(temp.Combine("cache")), new ZipRomSource(temp.Combine("roms"), layouts));

        Assert.True(provider.TryGet("cached", out var fromCache, out var error), error);
        Assert.StartsWith("cache ", fromCache.Origin);
        Assert.Equal(0, layouts.Calls);
        Assert.True(provider.TryGet("zipped", out var fromZip, out error), error);
        Assert.StartsWith("zip ", fromZip.Origin);
        RomFixtures.AssertSameTiles(fromCache.Sprites, fromZip.Sprites);
        RomFixtures.AssertSameTiles(fromCache.BiosFix, fromZip.BiosFix);
    }

    private sealed class FakeSource(string name, params string[] games) : IRomSource
    {
        public int Calls { get; private set; }

        public string Name => name;

        public bool TryLoad(string gameCode, [NotNullWhen(true)] out RomSet? set, out string? error)
        {
            Calls++;
            var code = gameCode.ToLowerInvariant();
            if (games.Contains(code))
            {
                set = new RomSet(code, SpriteTileSet.Empty, FixTileSet.Empty, FixTileSet.Empty, ZoomRom.Default) { Origin = name };
                error = null;
                return true;
            }

            set = null;
            error = $"{name}: no {code}";
            return false;
        }

        public Task<RomLoadResult> LoadAsync(string gameCode, IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
            Task.FromResult(TryLoad(gameCode, out var set, out var error) ? RomLoadResult.Success(set) : RomLoadResult.Failure(error!));
    }
}
