using System.Diagnostics;
using System.Text.Json;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Core.Tests.Rom.Sources;

public sealed class RegionCacheRomSourceTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly byte[] _sprites = RomFixtures.Random(0x8000, 1);
    private readonly byte[] _fix = RomFixtures.Random(0x2000, 2);
    private readonly byte[] _biosFix = RomFixtures.Random(0x20000, 3);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Load_ReadsTheRegionsAndComputesTheZoomTable()
    {
        var directory = RomFixtures.WriteCache(_temp.Path, "mygame", _sprites, _fix, _biosFix);
        var source = new RegionCacheRomSource(_temp.Path);

        Assert.True(source.TryLoad("MyGame", out var set, out var error), error);
        Assert.Equal("mygame", set.GameCode);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(_sprites), set.Sprites);
        RomFixtures.AssertSameTiles(FixTileSet.FromRom(_fix), set.GameFix);
        RomFixtures.AssertSameTiles(FixTileSet.FromRom(_biosFix), set.BiosFix);
        Assert.Same(ZoomRom.Default, set.Zoom);
        Assert.Contains(directory, set.Origin);
        Assert.True(source.Contains("MYGAME"));
        Assert.Equal(directory, source.GetGameDirectory("MyGame"));
    }

    [Fact]
    public void Load_WithoutGameFix_GivesAnEmptyFixSet()
    {
        RomFixtures.WriteCache(_temp.Path, "nofix", _sprites, null, _biosFix);

        Assert.True(new RegionCacheRomSource(_temp.Path).TryLoad("nofix", out var set, out var error), error);
        Assert.Same(FixTileSet.Empty, set.GameFix);
    }

    [Fact]
    public void Load_ChecksTheCrcWhenTheManifestHasOne()
    {
        var directory = RomFixtures.WriteCache(_temp.Path, "crc", _sprites, _fix, _biosFix, withCrc: true);
        var source = new RegionCacheRomSource(_temp.Path);
        Assert.True(source.TryLoad("crc", out _, out var error), error);

        var corrupted = (byte[])_fix.Clone();
        corrupted[10] ^= 0x40;
        File.WriteAllBytes(Path.Combine(directory, "fixed.bin"), corrupted);

        Assert.False(source.TryLoad("crc", out _, out error));
        Assert.Contains("CRC-32", error);
        Assert.Contains("fixed.bin", error);
    }

    [Fact]
    public void Load_MissingGame_SaysWhichManifestIsMissing()
    {
        Assert.False(new RegionCacheRomSource(_temp.Path).TryLoad("absent", out var set, out var error));
        Assert.Null(set);
        Assert.StartsWith("cache: ", error);
        Assert.Contains(Path.Combine(_temp.Path, "absent", "manifest.json"), error);
        Assert.False(new RegionCacheRomSource(_temp.Path).Contains("absent"));
    }

    [Fact]
    public void Load_MissingRegionFile_SaysWhichFile()
    {
        var directory = RomFixtures.WriteCache(_temp.Path, "g", _sprites, _fix, _biosFix);
        File.Delete(Path.Combine(directory, "fixedbios.bin"));

        Assert.False(new RegionCacheRomSource(_temp.Path).TryLoad("g", out _, out var error));
        Assert.Contains("fixedbios", error);
        Assert.Contains(Path.Combine(directory, "fixedbios.bin"), error);
    }

    [Fact]
    public void Load_SizeMismatch_IsAnError()
    {
        var directory = RomFixtures.WriteCache(_temp.Path, "g", _sprites, _fix, _biosFix);
        File.WriteAllBytes(Path.Combine(directory, "sprites.bin"), RomFixtures.Random(0x4000, 9));

        Assert.False(new RegionCacheRomSource(_temp.Path).TryLoad("g", out _, out var error));
        Assert.Contains("16384 bytes", error);
        Assert.Contains("32768", error);
    }

    [Theory]
    [InlineData("""{ "game": "other", "regions": { "sprites": { "size": 1 }, "fixedbios": { "size": 1 } } }""", "describes game 'other'")]
    [InlineData("""{ "game": "g", "regions": { "fixedbios": { "size": 1 } } }""", "no 'sprites' region")]
    [InlineData("""{ "game": "g", "regions": { "sprites": { "size": 1 } } }""", "no 'fixedbios' region")]
    [InlineData("""{ "regions": {} }""", "missing 'game'")]
    [InlineData("""{ "game": "g" }""", "missing 'regions'")]
    [InlineData("""{ "game": "g", "regions": { "sprites": { "tag": "x" } } }""", "no valid 'size'")]
    [InlineData("""{ "game": "g", "regions": { "sprites": { "size": 1, "file": "../x.bin" } } }""", "invalid 'file'")]
    [InlineData("""{ "game": "g", "regions": { "sprites": { "size": 1, "crc32": "xyz" } } }""", "invalid 'crc32'")]
    [InlineData("""{ "game": """, "not valid JSON")]
    [InlineData("""[]""", "must be a JSON object")]
    public void Load_InvalidManifest_IsAnError(string manifest, string expected)
    {
        Directory.CreateDirectory(_temp.Combine("g"));
        File.WriteAllText(_temp.Combine("g", "manifest.json"), manifest);

        Assert.False(new RegionCacheRomSource(_temp.Path).TryLoad("g", out _, out var error));
        Assert.Contains(expected, error);
    }

    [Fact]
    public void Load_HonorsTheFileProperty()
    {
        var directory = _temp.Combine("g");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "spr.dat"), _sprites);
        File.WriteAllBytes(Path.Combine(directory, "fixedbios.bin"), _biosFix);
        File.WriteAllText(Path.Combine(directory, "manifest.json"), JsonSerializer.Serialize(new
        {
            game = "g",
            regions = new { sprites = new { size = _sprites.Length, file = "spr.dat" }, fixedbios = new { size = _biosFix.Length } },
        }));

        Assert.True(new RegionCacheRomSource(_temp.Path).TryLoad("g", out var set, out var error), error);
        RomFixtures.AssertSameTiles(SpriteTileSet.FromMameRegion(_sprites), set.Sprites);
    }

    [Theory]
    [InlineData("")]
    [InlineData("../g")]
    [InlineData("a b")]
    public void Load_InvalidGameCode_IsAnError(string code)
    {
        Assert.False(new RegionCacheRomSource(_temp.Path).TryLoad(code, out _, out var error));
        Assert.Contains("Invalid game code", error);
    }

    [Fact]
    public async Task LoadAsync_ReportsProgressUpToOne()
    {
        RomFixtures.WriteCache(_temp.Path, "g", _sprites, _fix, _biosFix);
        var values = new List<double>();
        var progress = new SynchronousProgress(values.Add);

        var result = await new RegionCacheRomSource(_temp.Path).LoadAsync("g", progress, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("g", result.Set.GameCode);
        Assert.NotEmpty(values);
        Assert.Equal(1.0, values[^1]);
        for (var i = 1; i < values.Count; i++)
        {
            Assert.True(values[i] >= values[i - 1], "Progress must not go back.");
        }
    }

    [Fact]
    public async Task LoadAsync_Canceled_Throws()
    {
        RomFixtures.WriteCache(_temp.Path, "g", _sprites, _fix, _biosFix);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new RegionCacheRomSource(_temp.Path).LoadAsync("g", null, cts.Token));
    }

    [Fact]
    public async Task LoadAsync_Failure_ReturnsTheError()
    {
        var result = await new RegionCacheRomSource(_temp.Path).LoadAsync("absent", null, TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        Assert.Contains("absent", result.Error);
    }

    /// <summary>
    /// Acceptance criterion: a 32 MiB game loads from the cache in less than 1.5 s (Release), CRC check included. As in
    /// <see cref="NeoGeo.Core.Tests.Video.Rendering.RenderPerfTests"/>, the objective is asserted only with
    /// <c>NSW_PERF_STRICT=1</c>; otherwise the bound is 4 times the objective (shared CI machines, slow disks).
    /// </summary>
    [Fact]
    [Trait("Category", "Perf")]
    public void Load_32MiBGame_IsFast()
    {
        RomFixtures.WriteCache(_temp.Path, "big", RomFixtures.Random(32 << 20, 5), _fix, _biosFix, withCrc: true);
        var source = new RegionCacheRomSource(_temp.Path);
        Assert.True(source.TryLoad("big", out _, out var error), error); // warm-up (JIT, file cache)

        var watch = Stopwatch.StartNew();
        Assert.True(source.TryLoad("big", out var set, out error), error);
        watch.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine($"32 MiB from the cache: {watch.Elapsed.TotalMilliseconds:F0} ms");
        Assert.Equal((32 << 20) / 128, set.Sprites.TileCount);
        const double objectiveSeconds = 1.5;
        var strict = Environment.GetEnvironmentVariable("NSW_PERF_STRICT") == "1";
        var limit = !NeoGeo.Core.Tests.Video.Rendering.RenderPerfTests.IsOptimized() ? 10
            : strict ? objectiveSeconds : 4 * objectiveSeconds;
        Assert.True(watch.Elapsed.TotalSeconds < limit, $"{watch.Elapsed.TotalMilliseconds:F0} ms; the limit is {limit} s.");
    }

    private sealed class SynchronousProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
