using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests;

public sealed class MameLauncherTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void CreateStartInfo_BuildsTheCommandLineAndAlwaysSetsTheExchangeFolder()
    {
        using var temp = new TempFolder();
        var mameDir = temp.CreateDirectory("MAME");
        File.WriteAllText(Path.Combine(mameDir, "mame.ini"), "pluginspath plugins;more plugins\n");
        FakeMame.CreatePluginsFolder(temp.CreateDirectory("app", "plugins"));
        var launcher = new MameLauncher(new MameInstallation(Path.Combine(mameDir, "Mame.exe")));
        var exchange = temp.Combine("exchange");

        var start = launcher.CreateStartInfo("pbobblen", new MameLaunchOptions
        {
            ExchangeDirectory = exchange,
            PluginsDirectory = temp.Combine("app", "plugins"),
            Debug = true,
            CaptureKey = "KEYCODE_F11",
            ExtraArguments = ["-video", "none"],
        });

        Assert.Equal(
            ["pbobblen", "-pluginspath", $"{temp.Combine("app", "plugins")};{Path.Combine(mameDir, "plugins")};{Path.Combine(mameDir, "more plugins")}",
             "-plugin", "nsworkshop", "-window", "-debug", "-skip_gameinfo", "-video", "none"],
            start.ArgumentList);
        Assert.Equal(mameDir, start.WorkingDirectory);
        Assert.Equal(PluginPaths.ForPlugin(exchange), start.Environment[PluginEnvironment.ExchangeDir]);
        Assert.Equal("KEYCODE_F11", start.Environment[PluginEnvironment.CaptureKey]);
        Assert.False(start.Environment.ContainsKey(PluginEnvironment.RomCacheDir));
    }

    [Fact]
    public void CreateStartInfo_DisablesTheLegacyPlugin_AndPassesRomPathsWithNoReadConfig()
    {
        using var temp = new TempFolder();
        var mameDir = temp.CreateDirectory("MAME");
        Directory.CreateDirectory(Path.Combine(mameDir, "plugins", "neosprites"));
        File.WriteAllText(Path.Combine(mameDir, "plugins", "neosprites", "plugin.json"), "{}");
        var plugins = FakeMame.CreatePluginsFolder(temp.CreateDirectory("app plugins"));
        var launcher = new MameLauncher(new MameInstallation(Path.Combine(mameDir, "Mame.exe")));

        var start = launcher.CreateStartInfo("pbobblen", new MameLaunchOptions
        {
            ExchangeDirectory = temp.Combine("exchange"),
            PluginsDirectory = plugins,
            RomCacheDirectory = temp.Combine("roms cache"),
            NoReadConfig = true,
            Window = false,
            SkipGameInfo = false,
            WorkingDirectory = temp.Path,
        });

        Assert.Equal(
            ["pbobblen", "-noreadconfig", "-rompath", Path.Combine(mameDir, "roms"), "-pluginspath", $"{plugins};{Path.Combine(mameDir, "plugins")}",
             "-plugin", "nsworkshop", "-noplugin", "neosprites"],
            start.ArgumentList);
        Assert.Equal(temp.Path, start.WorkingDirectory);
        Assert.Equal(PluginPaths.ForPlugin(temp.Combine("roms cache")), start.Environment[PluginEnvironment.RomCacheDir]);
    }

    [Fact]
    public void CreateStartInfo_RequiresThePlugin()
    {
        using var temp = new TempFolder();
        var launcher = new MameLauncher(new MameInstallation(temp.Combine("Mame.exe")));

        Assert.Throws<MameException>(() => launcher.CreateStartInfo("pbobblen", new MameLaunchOptions
        {
            ExchangeDirectory = temp.Combine("exchange"),
            PluginsDirectory = temp.Path,
        }));
    }

    [Fact]
    public void FindBundledPluginsDirectory_FindsThePluginOfTheRepository()
    {
        var plugins = MameLauncher.FindBundledPluginsDirectory();
        Assert.NotNull(plugins);
        Assert.True(File.Exists(Path.Combine(plugins, "nsworkshop", "init.lua")));
    }

    [Fact]
    public void FindBundledPluginsDirectory_FindsThePluginNextToThePackagedApplication()
    {
        using var temp = new TempFolder();
        var app = temp.CreateDirectory("NeoSpritesWorkshop");
        FakeMame.CreatePluginsFolder(temp.CreateDirectory("NeoSpritesWorkshop", "plugins"));
        FakeMame.CreatePluginsFolder(temp.CreateDirectory("NeoSpritesWorkshop", "mame", "plugins"));

        Assert.Equal(Path.Combine(app, "plugins"), MameLauncher.FindBundledPluginsDirectory(app));
    }

    [Fact]
    public void FindBundledPluginsDirectory_FindsThePluginInTheMacOsBundleResources()
    {
        using var temp = new TempFolder();
        var macOs = temp.CreateDirectory("NeoSpritesWorkshop.app", "Contents", "MacOS");
        var plugins = temp.CreateDirectory("NeoSpritesWorkshop.app", "Contents", "Resources", "plugins");
        FakeMame.CreatePluginsFolder(plugins);

        Assert.Equal(plugins, MameLauncher.FindBundledPluginsDirectory(macOs));
    }

    [Fact]
    public void FindBundledPluginsDirectory_FindsTheDevelopmentTreeInAParentFolder()
    {
        using var temp = new TempFolder();
        var plugins = temp.CreateDirectory("repo", "mame", "plugins");
        FakeMame.CreatePluginsFolder(plugins);
        var bin = temp.CreateDirectory("repo", "src", "App", "bin");

        Assert.Equal(plugins, MameLauncher.FindBundledPluginsDirectory(bin));
    }

    [Fact]
    public void FindBundledPluginsDirectory_IgnoresAPluginsFolderWithoutTheNsworkshopPlugin()
    {
        using var temp = new TempFolder();
        temp.CreateDirectory("app", "plugins", "other");
        var app = temp.Combine("app");

        Assert.Null(MameLauncher.FindBundledPluginsDirectory(app));
    }

    [Fact]
    public void PluginPaths_UsesAnAsciiFormOfNonAsciiFolders()
    {
        using var temp = new TempFolder();
        var dir = temp.Combine("échange ü");

        var path = PluginPaths.ForPlugin(dir);

        Assert.True(Directory.Exists(dir));
        if (OperatingSystem.IsWindows() && path != Path.GetFullPath(dir))
        {
            Assert.True(PluginPaths.IsAscii(path));
            Assert.Equal(new DirectoryInfo(dir).FullName, new DirectoryInfo(path).FullName, ignoreCase: true);
            File.WriteAllText(Path.Combine(path, "probe.txt"), "x");
            Assert.True(File.Exists(Path.Combine(dir, "probe.txt")));
        }
        else
        {
            Assert.Equal(Path.GetFullPath(dir), path);
        }

        var plain = Path.Combine(Path.GetTempPath(), "nsw-tests", "nsw-plain");
        if (PluginPaths.IsAscii(plain))
        {
            Assert.Equal(Path.GetFullPath(plain), PluginPaths.ForPlugin(plain));
        }
    }

    [Fact]
    public async Task Launch_FakeMame_CaptureDumpAndExit_InPathsWithSpacesAndNonAsciiCharacters()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.CreateDirectory("MAME é"));
        var plugins = FakeMame.CreatePluginsFolder(temp.CreateDirectory("app", "plugins"));
        var exchange = temp.Combine("app data ü", "exchange", "pbobblen");
        var log = temp.Combine("fake.log");
        using var launcher = new MameLauncher(mame);
        var started = new ConcurrentQueue<MameSession>();
        var exited = new ConcurrentQueue<MameSession>();
        launcher.SessionStarted += (_, s) => started.Enqueue(s);
        launcher.SessionExited += (_, s) => exited.Enqueue(s);

        // stale files of an earlier session are removed
        Directory.CreateDirectory(exchange);
        File.WriteAllText(Path.Combine(exchange, "status.json"), """{"alive":true}""");

        // 50 ms per dumped block: the progress of each region lasts several polls of the channel (25 ms)
        var options = Options(exchange, plugins, log) with
        {
            Environment = new Dictionary<string, string?> { ["FAKEMAME_LOG"] = log, ["FAKEMAME_DUMP_DELAY_MS"] = "50" },
        };
        using var session = launcher.Launch("pbobblen", options);
        Assert.True(launcher.IsRunning);
        Assert.Same(session, launcher.Current);
        Assert.Throws<InvalidOperationException>(() => launcher.Launch("pbobblen", Options(exchange, plugins, log)));
        var arrived = new ConcurrentQueue<string>();
        session.Channel.CaptureArrived += (_, e) => arrived.Enqueue(e.Path);

        var capture = await session.Channel.CaptureAsync(ct: Ct);
        Assert.StartsWith(Path.Combine(exchange, "captures"), capture);
        var read = CaptureFile.Read(capture);
        Assert.Equal("pbobblen", read.Meta.Game);
        Assert.Equal(0x1234, read.VideoState.Vram[0]);
        await PluginChannelTests.WaitUntil(() => arrived.Contains(capture));

        var service = new RomCacheService(temp.Combine("app data ü", "roms"));
        Assert.Equal(RomCacheState.Missing, service.GetState("pbobblen", "0.276"));
        var progress = new ConcurrentQueue<RomCacheProgress>();
        var result = await service.EnsureAsync(session.Channel, "pbobblen", session.Channel.Status!.MameVersion,
            new PluginChannelTests.SyncProgress<RomCacheProgress>(progress.Enqueue), Ct);
        Assert.True(result.Dumped);
        Assert.Equal(service.GetGameDirectory("pbobblen"), result.Directory);
        Assert.Contains(progress, p => p.Region == "sprites");
        Assert.Equal(1.0, progress.Last().Fraction);
        Assert.Equal(RomCacheState.Valid, service.GetState("pbobblen", "0.276"));
        Assert.Equal(RomCacheState.Stale, service.GetState("pbobblen", "0.277"));
        Assert.True(service.Source.TryLoad("pbobblen", out var set, out var error), error);
        Assert.Equal(4 * 0x10000 / 128, set.Sprites.TileCount);
        Assert.False(File.Exists(Path.Combine(result.Directory, "zoomy.bin")));

        var again = await service.EnsureAsync(session.Channel, "pbobblen", "0.276", ct: Ct);
        Assert.False(again.Dumped);

        await session.Channel.PauseAsync(Ct);
        Assert.True(session.Channel.Status!.Paused);
        await session.Channel.ResumeAsync(Ct);

        Assert.True(await session.StopAsync(TimeSpan.FromSeconds(20), Ct));
        Assert.Equal(0, await session.WaitForExitAsync(Ct));
        Assert.Equal(MameSessionState.Exited, session.State);
        Assert.Equal(0, session.ExitCode);
        Assert.False(launcher.IsRunning);
        await PluginChannelTests.WaitUntil(() => !exited.IsEmpty);
        Assert.Same(session, Assert.Single(started));
        Assert.False(session.Channel.IsAlive);
        Assert.Contains(session.Output, l => l.Contains("active for pbobblen", StringComparison.Ordinal));

        // the fake saw the plugin variables and arguments
        var entry = JsonNode.Parse(File.ReadAllLines(log).Single())!;
        Assert.Equal(PluginPaths.ForPlugin(exchange), entry["exchange"]!.GetValue<string>());
        // same folder, whatever its spelling (macOS reports /var/... as /private/var/...)
        var cwd = entry["cwd"]!.GetValue<string>();
        File.WriteAllText(Path.Combine(mame.Directory, "cwd-probe.txt"), "x");
        Assert.True(File.Exists(Path.Combine(cwd, "cwd-probe.txt")), cwd);
        Assert.Contains("nsworkshop", entry["args"]!.AsArray().Select(a => a!.GetValue<string>()));
    }

    [Fact]
    public async Task Session_ReportsTheExitCodeOfACrash_AndPendingCommandsFail()
    {
        using var temp = new TempFolder();
        var mame = FakeMame.Install(temp.Path);
        var plugins = FakeMame.CreatePluginsFolder(temp.CreateDirectory("plugins app"));
        using var launcher = new MameLauncher(mame);

        using var crash = launcher.Launch("pbobblen", Options(temp.Combine("x1"), plugins) with
        {
            Environment = new Dictionary<string, string?> { ["FAKEMAME_EXIT_CODE"] = "7" },
        });
        Assert.Equal(7, await crash.WaitForExitAsync(Ct));
        Assert.Equal(7, crash.ExitCode);
        await Assert.ThrowsAsync<PluginChannelException>(() => crash.Channel.CaptureAsync(ct: Ct));

        // MAME without a working plugin: StopAsync kills it
        using var silent = launcher.Launch("pbobblen", Options(temp.Combine("x2"), plugins) with
        {
            Environment = new Dictionary<string, string?> { ["FAKEMAME_SILENT"] = "1" },
        });
        Assert.False(await silent.StopAsync(TimeSpan.FromMilliseconds(500), Ct));
        await silent.WaitForExitAsync(Ct);
        Assert.True(silent.HasExited);
    }

    [Trait("Category", "RequiresRoms")]
    [RequiresRomsFact]
    public async Task RealMame_LaunchCaptureDumpAndStop()
    {
        var mame = RealMame.Installation ?? Skip<MameInstallation>("No MAME executable in NSW_MAME_DIR.");
        var plugins = RealMame.RepositoryPlugins ?? Skip<string>("mame/plugins/nsworkshop not found.");
        if (!File.Exists(Path.Combine(TestEnvironment.RomsDir!, "pbobblen.zip")))
        {
            Assert.Skip("pbobblen.zip not found in NSW_ROMS_DIR.");
        }

        using var temp = new TempFolder();
        var exchange = temp.Combine("données app", "exchange", "pbobblen");
        // -noreadconfig and a temporary working directory: nothing is written in the MAME folder
        using var launcher = new MameLauncher(mame, MameConfiguration.Default(mame.Directory));
        using var session = launcher.Launch("pbobblen", new MameLaunchOptions
        {
            ExchangeDirectory = exchange,
            PluginsDirectory = plugins,
            NoReadConfig = true,
            RomPaths = [TestEnvironment.RomsDir!],
            WorkingDirectory = temp.Path,
            Window = true,
            ExtraArguments = ["-video", "none", "-sound", "none", "-nothrottle", "-seconds_to_run", "120"],
        });
        try
        {
            var capture = await session.Channel.CaptureAsync(ct: Ct);
            Assert.True(File.Exists(capture), capture);
            Assert.StartsWith(Path.Combine(exchange, "captures"), capture);
            Assert.Equal("pbobblen", CaptureFile.Read(capture).Meta.Game);

            var service = new RomCacheService(temp.Combine("données app", "roms"));
            var result = await service.EnsureAsync(session.Channel, "pbobblen", session.Channel.Status!.MameVersion, ct: Ct);
            Assert.True(result.Dumped);
            Assert.True(Directory.Exists(result.Directory));
            Assert.Equal(RomCacheState.Valid, service.GetState("pbobblen", await mame.GetVersionAsync(Ct)));
            Assert.True(service.Source.TryLoad("pbobblen", out var set, out var error), error);

            var zip = new ZipRomSource(TestEnvironment.RomsDir!, await LoadSampleCatalogAsync(temp));
            Assert.True(zip.TryLoad("pbobblen", out var fromZip, out error), error);
            Assert.Equal(fromZip.Sprites.Pixels.ToArray(), set.Sprites.Pixels.ToArray());

            Assert.True(await session.StopAsync(TimeSpan.FromSeconds(30), Ct));
            Assert.Equal(0, session.ExitCode);
            Assert.False(session.Channel.Status!.Alive);
        }
        finally
        {
            session.Kill();
            foreach (var line in session.Output)
            {
                TestContext.Current.TestOutputHelper?.WriteLine(line);
            }
        }
    }

    private static Task<GameCatalog> LoadSampleCatalogAsync(TempFolder temp)
    {
        var catalog = new GameCatalog(new MameInstallation(temp.Combine("none.exe")), temp.Combine("catalog"), [TestEnvironment.RomsDir!]);
        using var stream = File.OpenRead(FakeMame.SampleListXml);
        catalog.Load(GameCatalog.ParseListXml(stream));
        return Task.FromResult(catalog);
    }

    private static MameLaunchOptions Options(string exchange, string plugins, string? log = null) => new()
    {
        ExchangeDirectory = exchange,
        PluginsDirectory = plugins,
        Environment = log is null ? new Dictionary<string, string?>() : new Dictionary<string, string?> { ["FAKEMAME_LOG"] = log },
    };

    private static T Skip<T>(string reason)
    {
        Assert.Skip(reason);
        return default!;
    }
}
