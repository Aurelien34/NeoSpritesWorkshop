using System.Diagnostics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Core.Tests.Video.Rendering;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Rom.Sources;

/// <summary>
/// Real ROMs from <c>NSW_ROMS_DIR</c> (never committed). <c>pbobblen</c> is a standard cartridge (its last C-ROM pair is
/// half size); <c>aof</c> uses <c>ROM_CONTINUE</c> (special layout). With <c>NSW_MAME_DIR</c>, the regions are also dumped
/// by MAME (T02 spike plugin) to compare the cache source with the zip source.
/// </summary>
[Trait("Category", "RequiresRoms")]
public sealed class RealRomSourceTests(ITestOutputHelper output)
{
    [RequiresRomsFact]
    public void Zip_StandardGame_MatchesTheIndependentCRomPairDecoding()
    {
        var reference = RomZips.Load("pbobblen") ?? SkipMissing<RealRoms>("pbobblen");
        var source = new ZipRomSource(TestEnvironment.RomsDir!, KnownLayouts.Provider);

        Assert.True(source.TryLoad("pbobblen", out var set, out var error), error);

        Assert.Equal(0x500000 / 128, set.Sprites.TileCount);
        Assert.True(reference.Sprites.Pixels.SequenceEqual(set.Sprites.Pixels), "pbobblen sprite tiles differ.");
        RomFixtures.AssertSameTiles(reference.GameFix, set.GameFix);
        RomFixtures.AssertSameTiles(reference.BiosFix, set.BiosFix);
    }

    [RequiresRomsFact]
    public void Zip_SpecialLayout_AppliesTheRomContinueOverride()
    {
        if (!File.Exists(Path.Combine(TestEnvironment.RomsDir!, "aof.zip")))
        {
            Assert.Skip("aof.zip not found in NSW_ROMS_DIR.");
        }

        var withOverride = new ZipRomSource(TestEnvironment.RomsDir!, KnownLayouts.Provider);
        var withoutOverride = new ZipRomSource(TestEnvironment.RomsDir!, KnownLayouts.Provider, (_, _) => null);

        Assert.True(withOverride.TryLoad("aof", out var set, out var error), error);
        Assert.True(withoutOverride.TryLoad("aof", out var naive, out error), error);

        Assert.Equal(0x800000 / 128, set.Sprites.TileCount);
        Assert.Equal(0x600000 / 128, naive.Sprites.TileCount); // -listxml alone: c3/c4 overlap the second half of c1/c2
        Assert.False(set.Sprites.Pixels[..naive.Sprites.Pixels.Length].SequenceEqual(naive.Sprites.Pixels));
    }

    [RequiresRomsFact]
    public void CacheAndZip_GiveIdenticalRomSets()
    {
        if (!TestEnvironment.HasMame)
        {
            Assert.Skip("NSW_MAME_DIR is not set: the regions cannot be dumped by MAME.");
        }

        using var temp = new TempFolder();
        var zip = new ZipRomSource(TestEnvironment.RomsDir!, KnownLayouts.Provider);
        var cache = new RegionCacheRomSource(temp.Combine("cache"));
        var compared = 0;
        foreach (var game in new[] { "pbobblen", "aof" })
        {
            if (!MameRegionDumper.TryDump(game, cache.GetGameDirectory(game), temp.Combine("run-" + game), out var log))
            {
                output.WriteLine($"{game}: not dumped ({log})");
                continue;
            }

            var watch = Stopwatch.StartNew();
            Assert.True(cache.TryLoad(game, out var fromCache, out var error), error);
            watch.Stop();
            Assert.True(zip.TryLoad(game, out var fromZip, out error), error);
            output.WriteLine($"{game}: {fromCache.Sprites.TileCount} tiles, cache load {watch.Elapsed.TotalMilliseconds:F0} ms");

            RomFixtures.AssertSameTiles(fromCache.Sprites, fromZip.Sprites);
            RomFixtures.AssertSameTiles(fromCache.GameFix, fromZip.GameFix);
            RomFixtures.AssertSameTiles(fromCache.BiosFix, fromZip.BiosFix);
            compared++;
        }

        if (compared == 0)
        {
            Assert.Skip("No game could be dumped (missing zip, MAME or spike plugin).");
        }
    }

    private static T SkipMissing<T>(string game)
    {
        Assert.Skip($"{game}.zip or neogeo.zip not found in NSW_ROMS_DIR.");
        return default!;
    }
}

/// <summary>Layouts copied from <c>mame -listxml</c> (MAME 0.276), regions sprites/fixed/fixedbios only.</summary>
internal static class KnownLayouts
{
    private static readonly RomFileInfo Sfix = new("sfix.sfix", "fixedbios", 0, 0x20000, 0xc2ea0cfd);

    public static InMemoryLayoutProvider Provider { get; } = new(
        new GameRomLayout("pbobblen", null, "neogeo",
        [
            new("d96-04.s1", "cslot1:fixed", 0, 0x20000, 0x9caae538),
            Sfix,
            new("068-c1.c1", "cslot1:sprites", 0, 0x100000, 0x7f250f76),
            new("068-c2.c2", "cslot1:sprites", 1, 0x100000, 0x20912873),
            new("068-c3.c3", "cslot1:sprites", 0x200000, 0x100000, 0x4b641ba1),
            new("068-c4.c4", "cslot1:sprites", 0x200001, 0x100000, 0x35072596),
            new("d96-02.c5", "cslot1:sprites", 0x400000, 0x80000, 0xe89ad494),
            new("d96-03.c6", "cslot1:sprites", 0x400001, 0x80000, 0x4b42d7eb),
        ]),
        new GameRomLayout("aof", null, "neogeo",
        [
            new("044-s1.s1", "cslot1:fixed", 0, 0x20000, 0x89903f39),
            Sfix,
            new("044-c1.c1", "cslot1:sprites", 0, 0x200000, 0xddab98a7),
            new("044-c2.c2", "cslot1:sprites", 1, 0x200000, 0xd8ccd575),
            new("044-c3.c3", "cslot1:sprites", 0x200000, 0x200000, 0x403e898a),
            new("044-c4.c4", "cslot1:sprites", 0x200001, 0x200000, 0x6235fbaa),
        ]));
}

/// <summary>
/// Dumps the ROM regions of a game with MAME and the T02 spike plugin (<c>mame/spike/neosprites_spike</c>), until the
/// capture plugin of T08 exists. MAME runs headless in a temporary folder with <c>-noreadconfig</c>: nothing is
/// written in the MAME folder.
/// </summary>
internal static class MameRegionDumper
{
    public static bool TryDump(string game, string cacheDirectory, string workDirectory, out string log)
    {
        var mame = FindMame();
        var spike = FindSpikeFolder();
        if (mame is null || spike is null || !File.Exists(Path.Combine(TestEnvironment.RomsDir!, game + ".zip")))
        {
            log = mame is null ? "MAME executable not found" : spike is null ? "spike plugin not found" : $"{game}.zip not found";
            return false;
        }

        Directory.CreateDirectory(workDirectory);
        var exchange = Path.Combine(workDirectory, "exchange");
        var start = new ProcessStartInfo(mame)
        {
            WorkingDirectory = workDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        string[] args =
        [
            game, "-noreadconfig", "-rompath", TestEnvironment.RomsDir!,
            "-pluginspath", spike + ";" + Path.Combine(TestEnvironment.MameDir!, "plugins"), "-plugin", "neosprites_spike",
            "-video", "none", "-sound", "none", "-nothrottle", "-skip_gameinfo", "-seconds_to_run", "30",
        ];
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        if (Directory.Exists(Path.Combine(TestEnvironment.MameDir!, "plugins", "neosprites")))
        {
            start.ArgumentList.Add("-noplugin");
            start.ArgumentList.Add("neosprites"); // older experimental plugin enabled globally (README Q1)
        }

        start.Environment["NEOSPRITES_EXCHANGE_DIR"] = exchange;
        start.Environment["NEOSPRITES_SPIKE_DUMP_AT"] = "1";
        start.Environment["NEOSPRITES_SPIKE_EXIT_AT"] = "1.5";

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            log = "MAME timed out";
            return false;
        }

        log = stdout.Result + stderr.Result;
        var dumped = Path.Combine(exchange, "roms");
        if (!File.Exists(Path.Combine(dumped, RegionCacheRomSource.ManifestFileName)))
        {
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(cacheDirectory)!);
        Directory.Move(dumped, cacheDirectory);
        return true;
    }

    private static string? FindMame()
    {
        if (TestEnvironment.MameDir is not { } dir)
        {
            return null;
        }

        foreach (var name in new[] { "Mame.exe", "mame.exe", "mame" })
        {
            var path = Path.Combine(dir, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static string? FindSpikeFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var spike = Path.Combine(dir.FullName, "mame", "spike");
            if (File.Exists(Path.Combine(spike, "neosprites_spike", "plugin.json")))
            {
                return spike;
            }
        }

        return null;
    }
}
