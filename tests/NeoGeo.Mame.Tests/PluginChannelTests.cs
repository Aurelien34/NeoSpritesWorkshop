using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;

namespace NeoGeo.Mame.Tests;

public sealed class PluginChannelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void PluginStatus_ParsesThePluginFormat()
    {
        var json = """
            {"alive":true,"captureKey":"*","dump":{"bytesDone":5636096,"bytesTotal":11272192,"region":"sprites","state":"running"},"frame":164,"game":"pbobblen","lastCapture":"C:/x\\captures/pbobblen_20261111-221254_9.nscap","lastCommand":"dumpRoms","lastCommandId":"d1","lastError":"","lastResult":"running","mameVersion":"0.276","paused":false,"pluginVersion":"1.0.0"}
            """;

        var status = PluginStatus.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(status.Alive);
        Assert.Equal(("pbobblen", "0.276", "1.0.0", 164L, "*"), (status.Game, status.MameVersion, status.PluginVersion, status.Frame, status.CaptureKey));
        Assert.Equal(("d1", "dumpRoms", "running"), (status.LastCommandId, status.LastCommand, status.LastResult));
        Assert.Equal("pbobblen_20261111-221254_9.nscap", status.LastCaptureFileName);
        Assert.Equal(new RomDumpStatus("running") { Region = "sprites", BytesDone = 5636096, BytesTotal = 11272192 }, status.Dump);
        Assert.Equal(0.5, status.Dump!.Progress);
        Assert.False(status.IsError);
    }

    [Fact]
    public void PluginStatus_ToleratesAnsiPaths()
    {
        // MAME on Windows writes the paths in the ANSI code page: "é" is the single byte 0xE9, not UTF-8
        var bytes = Encoding.Latin1.GetBytes("""{"alive":false,"lastCapture":"C:\\nsw é\\captures/x_1.nscap","lastResult":"ok"}""");

        var status = PluginStatus.Parse(bytes);

        Assert.False(status.Alive);
        Assert.Equal("x_1.nscap", status.LastCaptureFileName);
    }

    [Fact]
    public async Task SendAsync_WritesTheCommandAtomically_AndCompletesOnTheMatchingStatus()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"), watch: false);
        var plugin = Task.Run(async () =>
        {
            var command = await TakeCommandAsync(channel);
            Assert.Equal("capture", command["command"]!.GetValue<string>());
            Assert.False(command["args"]!["snapshot"]!.GetValue<bool>());
            var id = command["id"]!.GetValue<string>();
            WriteStatus(channel, new() { ["alive"] = true, ["lastCommandId"] = "older", ["lastResult"] = "ok" });
            await Task.Delay(100, Ct);
            File.WriteAllText(Path.Combine(channel.CapturesDirectory, "g_1.nscap"), "x");
            WriteStatus(channel, new() { ["alive"] = true, ["lastCommandId"] = id, ["lastResult"] = "ok", ["lastCapture"] = "C:/elsewhere/captures/g_1.nscap" });
        }, Ct);

        var path = await channel.CaptureAsync(snapshot: false, ct: Ct);
        await plugin;

        Assert.Equal(Path.Combine(channel.CapturesDirectory, "g_1.nscap"), path);
        Assert.True(channel.IsAlive);
        Assert.False(File.Exists(channel.CommandPath + ".tmp"));
    }

    [Fact]
    public async Task SendAsync_ReportsRunningStatusesAsProgress_AndErrorsAsExceptions()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"), watch: false);
        var cache = temp.Combine("cache dir é");
        var progress = new ConcurrentQueue<long>();
        var plugin = Task.Run(async () =>
        {
            var command = await TakeCommandAsync(channel);
            var id = command["id"]!.GetValue<string>();
            Assert.Equal(PluginPaths.ForPlugin(cache), command["args"]!["cacheDir"]!.GetValue<string>());
            Assert.Equal(["sprites", "fixedbios"], command["args"]!["regions"]!.AsArray().Select(r => r!.GetValue<string>()));
            for (var done = 0; done <= 2; done++)
            {
                WriteStatus(channel, new()
                {
                    ["lastCommandId"] = id,
                    ["lastResult"] = "running",
                    ["dump"] = new JsonObject { ["state"] = "running", ["region"] = "sprites", ["bytesDone"] = done, ["bytesTotal"] = 4 },
                });
                // the next status overwrites this one: wait until the channel has reported it
                await WaitUntil(() => progress.Contains(done));
            }

            WriteStatus(channel, new() { ["lastCommandId"] = id, ["lastResult"] = "error", ["lastError"] = "region 'fixedbios' not found" });
        }, Ct);

        var error = await Assert.ThrowsAsync<PluginChannelException>(() =>
            channel.DumpRomsAsync(cache, ["sprites", "fixedbios"], new SyncProgress<RomDumpStatus>(d => progress.Enqueue(d.BytesDone)), ct: Ct));
        await plugin;

        Assert.Contains("region 'fixedbios' not found", error.Message);
        Assert.NotEmpty(progress);
        Assert.Equal(2, progress.Last());
        Assert.Equal(progress.Order(), progress);
    }

    [Fact]
    public async Task SendAsync_TimesOutWhenNobodyReadsTheCommand()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"), watch: false);

        var error = await Assert.ThrowsAsync<TimeoutException>(() => channel.SendAsync("pause", timeout: TimeSpan.FromMilliseconds(200), ct: Ct));

        Assert.Contains("command.json was not read", error.Message);
        Assert.True(File.Exists(channel.CommandPath));
    }

    [Fact]
    public async Task SendAsync_FailsAtOnceWhenTheProcessHasExited()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"), watch: false) { HasProcessExited = () => true };

        await Assert.ThrowsAsync<PluginChannelException>(() => channel.SendAsync("pause", timeout: TimeSpan.FromSeconds(30), ct: Ct));
        Assert.False(channel.IsAlive);
    }

    [Fact]
    public async Task CaptureArrived_WaitsForTheFinalRename_AndIsRaisedOncePerFile()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"));
        var arrived = new ConcurrentQueue<string>();
        channel.CaptureArrived += (_, e) => arrived.Enqueue(e.Path);

        // like the plugin: <name>.nscap.tmp written in several pieces, then renamed
        var final = Path.Combine(channel.CapturesDirectory, "pbobblen_20261112-101010_5.nscap");
        await using (var tmp = new FileStream(final + ".tmp", FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            for (var i = 0; i < 5; i++)
            {
                tmp.Write(new byte[1000]);
                tmp.Flush();
                await Task.Delay(30, Ct);
            }
        }

        Assert.Empty(arrived);
        File.Move(final + ".tmp", final);
        await WaitUntil(() => !arrived.IsEmpty);
        File.SetLastWriteTimeUtc(final, DateTime.UtcNow); // a later change does not report it again
        await Task.Delay(300, Ct);

        Assert.Equal([final], arrived);
        Assert.Equal(5000, new FileInfo(final).Length);
    }

    [Fact]
    public async Task CaptureArrived_WaitsUntilAFileWrittenInPlaceIsClosed()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"));
        var arrived = new ConcurrentQueue<(string Path, long Length)>();
        channel.CaptureArrived += (_, e) => arrived.Enqueue((e.Path, new FileInfo(e.Path).Length));

        var path = Path.Combine(channel.CapturesDirectory, "direct_1.nscap");
        await using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            for (var i = 0; i < 4; i++)
            {
                stream.Write(new byte[500]);
                stream.Flush();
                await Task.Delay(50, Ct);
            }
        }

        await WaitUntil(() => !arrived.IsEmpty);
        Assert.Equal([(path, 2000L)], arrived);
    }

    [Fact]
    public async Task StatusChanged_FollowsTheStatusFile()
    {
        using var temp = new TempFolder();
        using var channel = new PluginChannel(temp.Combine("exchange"));
        var statuses = new ConcurrentQueue<PluginStatus>();
        channel.StatusChanged += (_, s) => statuses.Enqueue(s);

        WriteStatus(channel, new() { ["alive"] = true, ["game"] = "pbobblen" });
        await WaitUntil(() => statuses.Any(s => s.Alive));
        WriteStatus(channel, new() { ["alive"] = false, ["game"] = "pbobblen" });
        await WaitUntil(() => channel.Status?.Alive == false);

        Assert.False(channel.IsAlive);
    }

    private static async Task<JsonObject> TakeCommandAsync(PluginChannel channel)
    {
        await WaitUntil(() => File.Exists(channel.CommandPath));
        var command = JsonNode.Parse(await File.ReadAllTextAsync(channel.CommandPath, Ct))!.AsObject();
        File.Delete(channel.CommandPath);
        return command;
    }

    private static void WriteStatus(PluginChannel channel, JsonObject status)
    {
        var tmp = channel.StatusPath + ".tmp";
        File.WriteAllText(tmp, status.ToJsonString());
        File.Delete(channel.StatusPath);
        File.Move(tmp, channel.StatusPath);
    }

    internal static async Task WaitUntil(Func<bool> condition, int timeoutMs = 10000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Condition not met in time.");
            await Task.Delay(20, Ct);
        }
    }

    internal sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
