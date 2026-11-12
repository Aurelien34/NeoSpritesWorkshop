using System.Diagnostics;
using System.Text.Json;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Core.Tests.Rom.Sources;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Capture;

/// <summary>
/// Runs MAME headless with the nsworkshop plugin of this repository on <c>pbobblen</c> and drives it through the
/// exchange folder: <c>capture</c>, <c>dumpRoms</c>, <c>exit</c>. MAME runs in a temporary folder with
/// <c>-noreadconfig</c>: nothing is written in the MAME folder. Captures and dumps are deleted afterwards.
/// </summary>
[Trait("Category", "RequiresRoms")]
public sealed class MamePluginTests(ITestOutputHelper output)
{
    private const string Game = "pbobblen";

    [RequiresRomsFact]
    public void Plugin_CapturesAndDumpsTheRomCache()
    {
        var mame = FindMame() ?? Skip<string>("NSW_MAME_DIR is not set or has no MAME executable.");
        var plugins = FindPluginsFolder() ?? Skip<string>("mame/plugins/nsworkshop not found above the test binaries.");
        if (!File.Exists(Path.Combine(TestEnvironment.RomsDir!, Game + ".zip")))
        {
            Assert.Skip($"{Game}.zip not found in NSW_ROMS_DIR.");
        }

        using var temp = new TempFolder();
        var exchange = temp.Combine("exchange");
        var cacheRoot = temp.Combine("cache");
        Directory.CreateDirectory(exchange);
        WriteCommand(exchange, """{"id":"c1","command":"capture","args":{"snapshot":true}}""");

        using var process = StartMame(mame, plugins, temp.Path, exchange);
        var log = new System.Text.StringBuilder();
        process.OutputDataReceived += (_, e) => { lock (log) { log.AppendLine(e.Data); } };
        process.ErrorDataReceived += (_, e) => { lock (log) { log.AppendLine(e.Data); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            var capture = WaitForResult(exchange, "c1", process, log);
            Assert.Equal("ok", capture.GetProperty("lastResult").GetString());
            Assert.True(capture.GetProperty("alive").GetBoolean());
            Assert.Equal(Game, capture.GetProperty("game").GetString());

            var json = JsonSerializer.Serialize(cacheRoot);
            WriteCommand(exchange, $$$"""{"id":"d1","command":"dumpRoms","args":{"regions":["sprites","fixed","fixedbios"],"cacheDir":{{{json}}}}}""");
            var dump = WaitForResult(exchange, "d1", process, log);
            Assert.Equal("ok", dump.GetProperty("lastResult").GetString());
            Assert.Equal("done", dump.GetProperty("dump").GetProperty("state").GetString());

            WriteCommand(exchange, """{"id":"x1","command":"exit"}""");
            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), "MAME did not exit.");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            output.WriteLine(log.ToString());
        }

        Assert.False(File.Exists(Path.Combine(exchange, "command.json")), "command.json was not consumed.");
        Assert.False(ReadStatus(exchange)!.Value.GetProperty("alive").GetBoolean());

        // .nscap
        var files = Directory.GetFiles(Path.Combine(exchange, "captures"));
        var path = Assert.Single(files);
        Assert.Matches(@"^pbobblen_\d{8}-\d{6}_\d+\.nscap$", Path.GetFileName(path));
        var read = CaptureFile.Read(path);
        Assert.Equal(Game, read.Meta.Game);
        Assert.Equal("0.276", read.Meta.MameVersion);
        Assert.Equal((320, 224), (read.Meta.ScreenWidth, read.Meta.ScreenHeight));
        Assert.Equal(CaptureFile.GetFileName(read.Meta), Path.GetFileName(path));
        Assert.NotNull(read.SnapshotPng);
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], read.SnapshotPng![..4]);
        output.WriteLine($"{Path.GetFileName(path)}: {new FileInfo(path).Length} bytes, frame {read.Meta.Frame}");

        // ROM cache: same tiles as the zip source
        var cache = new RegionCacheRomSource(cacheRoot);
        Assert.True(cache.TryLoad(Game, out var fromCache, out var error), error);
        Assert.False(File.Exists(Path.Combine(cacheRoot, Game, "zoomy.bin")));
        var zip = new ZipRomSource(TestEnvironment.RomsDir!, KnownLayouts.Provider);
        Assert.True(zip.TryLoad(Game, out var fromZip, out error), error);
        RomFixtures.AssertSameTiles(fromZip.Sprites, fromCache.Sprites);
        RomFixtures.AssertSameTiles(fromZip.GameFix, fromCache.GameFix);
        RomFixtures.AssertSameTiles(fromZip.BiosFix, fromCache.BiosFix);
    }

    private static Process StartMame(string mame, string plugins, string workDirectory, string exchange)
    {
        var start = new ProcessStartInfo(mame)
        {
            WorkingDirectory = workDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        string[] args =
        [
            Game, "-noreadconfig", "-rompath", TestEnvironment.RomsDir!,
            "-pluginspath", plugins + ";" + Path.Combine(TestEnvironment.MameDir!, "plugins"), "-plugin", "nsworkshop",
            "-video", "none", "-sound", "none", "-nothrottle", "-skip_gameinfo", "-seconds_to_run", "120",
        ];
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        if (Directory.Exists(Path.Combine(TestEnvironment.MameDir!, "plugins", "neosprites")))
        {
            start.ArgumentList.Add("-noplugin");
            start.ArgumentList.Add("neosprites"); // older experimental plugin (README Q1)
        }

        start.Environment["NEOSPRITES_EXCHANGE_DIR"] = exchange;
        return Process.Start(start)!;
    }

    private static void WriteCommand(string exchange, string json)
    {
        var path = Path.Combine(exchange, "command.json");
        File.WriteAllText(path + ".tmp", json);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    private static JsonElement? ReadStatus(string exchange)
    {
        try
        {
            // share deletion: otherwise this read blocks the os.remove + os.rename of the plugin (capture-format.md §2)
            using var stream = new FileStream(Path.Combine(exchange, "status.json"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(stream);
            return doc.RootElement.Clone();
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null; // absent for a moment while the plugin replaces it
        }
    }

    private static JsonElement WaitForResult(string exchange, string id, Process process, System.Text.StringBuilder log)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromSeconds(60))
        {
            if (ReadStatus(exchange) is { } status
                && status.TryGetProperty("lastCommandId", out var last) && last.GetString() == id
                && status.GetProperty("lastResult").GetString() != "running")
            {
                return status;
            }

            if (process.HasExited)
            {
                break;
            }

            Thread.Sleep(50);
        }

        lock (log)
        {
            Assert.Fail($"No result for command {id}. MAME output:\n{log}");
        }

        return default;
    }

    private static string? FindMame()
    {
        if (TestEnvironment.MameDir is not { } dir)
        {
            return null;
        }

        return new[] { "Mame.exe", "mame.exe", "mame" }.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists);
    }

    private static string? FindPluginsFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var plugins = Path.Combine(dir.FullName, "mame", "plugins");
            if (File.Exists(Path.Combine(plugins, "nsworkshop", "plugin.json")))
            {
                return plugins;
            }
        }

        return null;
    }

    private static T Skip<T>(string reason)
    {
        Assert.Skip(reason);
        return default!;
    }
}
