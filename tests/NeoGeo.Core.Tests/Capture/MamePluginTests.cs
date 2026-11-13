using System.Diagnostics;
using System.Text.Json;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Core.Tests.Golden;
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

        using var process = StartMame(Game, mame, plugins, temp.Path, exchange);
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

    /// <summary>
    /// Raster effects (T30, D12): the plugin counts the VRAM and palette writes made while lines are displayed and
    /// stores them in <c>META.midFrameWrites</c>. An autoboot script writes the capture command at the given frame
    /// (the plugin runs it within its 10-frame poll). Measured with MAME 0.276:
    /// <list type="bullet">
    /// <item><c>aof</c> 2900–2965: attract title before the logo animation, no write during the display;</item>
    /// <item><c>aof</c> 2970–3005 (golden scene <c>aof_title_raster</c>): the "FIGHTING" logo is stretched by
    /// rewriting SCB3 on every line, 159 VRAM writes on lines 63–222 of every frame;</item>
    /// <item><c>pbobblen</c> demo (frames 1000–3000): the game keeps writing the VRAM after the start of the display,
    /// 70 to 600 writes on the top lines (0–20 at frame 1800, up to 0–98), so its captures are flagged too: the
    /// warning says that the image <em>may</em> differ, MAME draws those lines with the VRAM of that moment.</item>
    /// </list>
    /// </summary>
    [RequiresRomsTheory]
    [InlineData("aof", 2900, "none")]
    [InlineData("aof", 2980, "raster")]
    [InlineData("pbobblen", 1800, "topLines")]
    public void Plugin_FlagsWritesMadeDuringTheDisplay(string game, int frame, string expected)
    {
        var mame = FindMame() ?? Skip<string>("NSW_MAME_DIR is not set or has no MAME executable.");
        var plugins = FindPluginsFolder() ?? Skip<string>("mame/plugins/nsworkshop not found above the test binaries.");
        if (!File.Exists(Path.Combine(TestEnvironment.RomsDir!, game + ".zip")))
        {
            Assert.Skip($"{game}.zip not found in NSW_ROMS_DIR.");
        }

        using var temp = new TempFolder();
        var exchange = temp.Combine("exchange");
        Directory.CreateDirectory(exchange);
        var script = temp.Combine("trigger.lua");
        File.WriteAllText(script, """
            -- Writes the capture command once the given frame is reached (runs again on each reset: guarded).
            if not nsw_trigger then
              nsw_trigger = { frame = tonumber(os.getenv("NSW_TEST_CAPTURE_FRAME")), dir = os.getenv("NEOSPRITES_EXCHANGE_DIR") }
              nsw_trigger.sub = emu.add_machine_frame_notifier(function()
                local t = nsw_trigger
                if t.done or manager.machine.screens[":screen"]:frame_number() < t.frame then return end
                t.done = true
                local f = io.open(t.dir .. "/command.json.tmp", "w")
                f:write('{"id":"c1","command":"capture","args":{"snapshot":false}}')
                f:close()
                os.rename(t.dir .. "/command.json.tmp", t.dir .. "/command.json")
              end)
            end
            """);

        using var process = StartMame(game, mame, plugins, temp.Path, exchange, script, frame);
        var log = new System.Text.StringBuilder();
        process.OutputDataReceived += (_, e) => { lock (log) { log.AppendLine(e.Data); } };
        process.ErrorDataReceived += (_, e) => { lock (log) { log.AppendLine(e.Data); } };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            var capture = WaitForResult(exchange, "c1", process, log, TimeSpan.FromSeconds(180));
            Assert.Equal("ok", capture.GetProperty("lastResult").GetString());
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

        var path = Assert.Single(Directory.GetFiles(Path.Combine(exchange, "captures")));
        var read = CaptureFile.Read(path);
        output.WriteLine($"{Path.GetFileName(path)}: frame {read.Meta.Frame}, midFrameWrites {read.Meta.MidFrameWrites}");
        Assert.InRange(read.Meta.Frame, frame, frame + 15);
        if (expected == "none")
        {
            Assert.Null(read.Meta.MidFrameWrites);
            return;
        }

        var writes = Assert.IsType<MidFrameWrites>(read.Meta.MidFrameWrites);
        Assert.InRange(writes.FirstLine, 0, writes.LastLine);
        Assert.InRange(writes.LastLine, writes.FirstLine, read.Meta.ScreenHeight - 1);
        if (expected == "raster")
        {
            Assert.Equal(new MidFrameWrites(159, 0, 63, 222), writes); // SCB3 rewrites of the title logo
        }
        else
        {
            Assert.True(writes.Vram > 0 && writes.FirstLine < 10 && writes.LastLine < 60, $"expected writes on the top lines, got {writes}");
        }
    }

    private static Process StartMame(string game, string mame, string plugins, string workDirectory, string exchange,
        string? autobootScript = null, int captureFrame = 0)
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
            game, "-noreadconfig", "-rompath", TestEnvironment.RomsDir!,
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

        if (autobootScript is not null)
        {
            start.ArgumentList.Add("-autoboot_script");
            start.ArgumentList.Add(autobootScript);
            start.Environment["NSW_TEST_CAPTURE_FRAME"] = captureFrame.ToString(System.Globalization.CultureInfo.InvariantCulture);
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

    private static JsonElement WaitForResult(string exchange, string id, Process process, System.Text.StringBuilder log, TimeSpan? timeout = null)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < (timeout ?? TimeSpan.FromSeconds(60)))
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
