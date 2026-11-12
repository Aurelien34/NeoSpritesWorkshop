// Fake MAME for the NeoGeo.Mame tests.
//   -version             prints FAKEMAME_VERSION or "0.276 (mame0276)"
//   -listxml             copies FAKEMAME_LISTXML (or listxml.xml next to the executable) to the standard output
//   <game> [options]     simulates the nsworkshop plugin in NEOSPRITES_EXCHANGE_DIR: status.json, command.json
//                        (capture, dumpRoms, pause, resume, exit), captures/*.nscap and the ROM cache
// Other variables: FAKEMAME_LOG (appends one JSON line per run: arguments, working directory, plugin variables),
// FAKEMAME_EXIT_CODE (exits at once with this code), FAKEMAME_SILENT=1 (never reads command.json),
// FAKEMAME_SECONDS (lifetime of a game run, default 60), FAKEMAME_DUMP_DELAY_MS (delay per dumped block).
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Video;

Func<string, string?> env = Environment.GetEnvironmentVariable;
var versionText = env("FAKEMAME_VERSION") ?? "0.276 (mame0276)";
var version = versionText.Split(' ')[0];
var json = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

if (env("FAKEMAME_LOG") is { Length: > 0 } logPath)
{
    var entry = new JsonObject
    {
        ["args"] = new JsonArray(args.Select(a => (JsonNode)JsonValue.Create(a)).ToArray()),
        ["cwd"] = Environment.CurrentDirectory,
        ["exchange"] = env("NEOSPRITES_EXCHANGE_DIR"),
        ["romCache"] = env("NEOSPRITES_ROM_CACHE_DIR"),
        ["captureKey"] = env("NEOSPRITES_CAPTURE_KEY"),
    };
    File.AppendAllText(logPath, entry.ToJsonString(json) + "\n", Encoding.UTF8);
}

if (int.TryParse(env("FAKEMAME_EXIT_CODE"), out var forcedExit))
{
    Console.Error.WriteLine("fake failure");
    return forcedExit;
}

if (args.Contains("-version"))
{
    Console.WriteLine(versionText);
    return 0;
}

if (args.Contains("-listxml"))
{
    var listXml = env("FAKEMAME_LISTXML") ?? Path.Combine(AppContext.BaseDirectory, "listxml.xml");
    using var output = Console.OpenStandardOutput();
    if (File.Exists(Path.Combine(AppContext.BaseDirectory, "listxml.hang")))
    {
        // simulates a MAME stuck in the middle of its output (cancellation and timeout tests)
        output.Write(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?>\n<mame build=\"0.276\">\n"));
        output.Flush();
        Thread.Sleep(TimeSpan.FromMinutes(2));
        return 0;
    }

    using var input = File.OpenRead(listXml);
    input.CopyTo(output);
    return 0;
}

var game = args.FirstOrDefault(a => !a.StartsWith('-'));
var exchange = env("NEOSPRITES_EXCHANGE_DIR");
if (game is null || string.IsNullOrEmpty(exchange))
{
    Console.Error.WriteLine("fake MAME: no game or NEOSPRITES_EXCHANGE_DIR");
    return 3;
}

Console.WriteLine($"[nsworkshop] active for {game}; exchange={exchange}");
Directory.CreateDirectory(exchange);
var status = new JsonObject
{
    ["alive"] = true,
    ["game"] = game,
    ["mameVersion"] = version,
    ["pluginVersion"] = "1.0.0",
    ["frame"] = 0,
    ["paused"] = false,
    ["captureKey"] = "*",
    ["lastCommandId"] = "",
    ["lastCommand"] = "",
    ["lastResult"] = "ok",
    ["lastError"] = "",
    ["lastCapture"] = "",
};
long frame = 0;
WriteStatus();

var lifetime = TimeSpan.FromSeconds(int.TryParse(env("FAKEMAME_SECONDS"), out var s) ? s : 60);
var deadline = DateTime.UtcNow + lifetime;
var silent = env("FAKEMAME_SILENT") == "1";
var dumpDelay = int.TryParse(env("FAKEMAME_DUMP_DELAY_MS"), out var d) ? d : 5;
var exitRequested = false;
while (!exitRequested && DateTime.UtcNow < deadline)
{
    Thread.Sleep(10);
    frame++;
    if (silent || !TryTakeCommand(out var command))
    {
        continue;
    }

    var id = command?["id"]?.GetValue<string>() ?? "";
    var name = command?["command"]?.GetValue<string>() ?? "";
    var commandArgs = command?["args"] as JsonObject;
    switch (name)
    {
        case "capture":
            var path = WriteCapture(commandArgs?["snapshot"]?.GetValue<bool>() ?? true);
            Finish(id, name, "ok", null, new() { ["lastCapture"] = path.Replace('\\', '/') });
            break;
        case "dumpRoms":
            Dump(id, commandArgs);
            break;
        case "pause":
        case "resume":
            status["paused"] = name == "pause";
            Finish(id, name, "ok");
            break;
        case "exit":
            Finish(id, name, "ok");
            exitRequested = true;
            break;
        case "":
            Finish("", "", "error", "invalid command.json");
            break;
        default:
            Finish(id, name, "error", $"unknown command '{name}'");
            break;
    }
}

status["alive"] = false;
WriteStatus();
Console.WriteLine("Average speed: 100.00%");
return 0;

bool TryTakeCommand(out JsonObject? command)
{
    command = null;
    var path = Path.Combine(exchange, "command.json");
    if (!File.Exists(path))
    {
        return false;
    }

    string text;
    try
    {
        text = File.ReadAllText(path);
        File.Delete(path);
    }
    catch (IOException)
    {
        return false;
    }

    try
    {
        command = JsonNode.Parse(text) as JsonObject ?? [];
    }
    catch (JsonException)
    {
        command = [];
    }

    return true;
}

void Finish(string id, string command, string result, string? error = null, JsonObject? extra = null)
{
    status["lastResult"] = result;
    status["lastError"] = error ?? "";
    if (id.Length > 0 || command.Length == 0)
    {
        status["lastCommandId"] = id;
        status["lastCommand"] = command;
    }

    foreach (var (key, value) in extra ?? [])
    {
        status[key] = value?.DeepClone();
    }

    WriteStatus();
}

void WriteStatus()
{
    status["frame"] = frame;
    var path = Path.Combine(exchange, "status.json");
    var tmp = path + ".tmp";
    File.WriteAllText(tmp, status.ToJsonString(json));
    // like the Lua plugin: remove then rename (os.rename does not replace on Windows)
    for (var attempt = 0; ; attempt++)
    {
        try
        {
            File.Delete(path);
            File.Move(tmp, path);
            return;
        }
        catch (IOException) when (attempt < 50)
        {
            Thread.Sleep(5);
        }
    }
}

string WriteCapture(bool snapshot)
{
    var meta = new CaptureMeta(game) { MameVersion = version, Frame = frame, TimestampUtc = DateTimeOffset.UtcNow };
    var state = new VideoState();
    state.Vram[0] = 0x1234;
    var capture = new FrameCapture(meta, state, snapshot ? [0x89, (byte)'P', (byte)'N', (byte)'G'] : null);
    var dir = Path.Combine(exchange, "captures");
    Directory.CreateDirectory(dir);
    var name = CaptureFile.GetFileName(meta);
    var path = Path.Combine(dir, name);
    for (var n = 2; File.Exists(path); n++)
    {
        path = Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + $"-{n}" + CaptureFile.Extension);
    }

    CaptureFile.Write(capture, path);
    return path;
}

void Dump(string id, JsonObject? dumpArgs)
{
    var cacheRoot = dumpArgs?["cacheDir"]?.GetValue<string>() ?? env("NEOSPRITES_ROM_CACHE_DIR") ?? Path.Combine(exchange, "roms");
    var regions = dumpArgs?["regions"] is JsonArray list ? list.Select(r => r!.GetValue<string>()).ToList() : ["sprites", "fixed", "fixedbios", "zoomy"];
    var dir = Path.Combine(cacheRoot, game.ToLowerInvariant());
    Directory.CreateDirectory(dir);
    File.Delete(Path.Combine(dir, "manifest.json"));
    var sizes = new Dictionary<string, int> { ["sprites"] = 4 * 0x10000, ["fixed"] = 0x20000, ["fixedbios"] = 0x20000, ["zoomy"] = 0x20000 };
    var tags = new Dictionary<string, string> { ["sprites"] = ":cslot1:sprites", ["fixed"] = ":cslot1:fixed", ["fixedbios"] = ":fixedbios", ["zoomy"] = ":spritegen:zoomy" };
    long total = regions.Sum(r => sizes[r]), done = 0;
    status["dump"] = new JsonObject { ["state"] = "running", ["bytesDone"] = 0, ["bytesTotal"] = 0 };
    Finish(id, "dumpRoms", "running");
    var manifest = new JsonObject();
    foreach (var region in regions)
    {
        var data = new byte[sizes[region]];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 7 + region.Length);
        }

        using (var file = File.Create(Path.Combine(dir, region + ".bin.tmp")))
        {
            for (var offset = 0; offset < data.Length; offset += 0x10000)
            {
                file.Write(data, offset, Math.Min(0x10000, data.Length - offset));
                done += Math.Min(0x10000, data.Length - offset);
                status["dump"] = new JsonObject { ["state"] = "running", ["region"] = region, ["bytesDone"] = done, ["bytesTotal"] = total };
                WriteStatus();
                Thread.Sleep(dumpDelay);
            }
        }

        File.Move(Path.Combine(dir, region + ".bin.tmp"), Path.Combine(dir, region + ".bin"), overwrite: true);
        manifest[region] = new JsonObject { ["file"] = region + ".bin", ["size"] = data.Length, ["tag"] = tags[region] };
    }

    var text = new JsonObject { ["game"] = game.ToLowerInvariant(), ["mameVersion"] = version, ["regions"] = manifest }.ToJsonString(json);
    File.WriteAllText(Path.Combine(dir, "manifest.json"), text);
    status["dump"] = new JsonObject { ["state"] = "done", ["bytesDone"] = total, ["bytesTotal"] = total, ["directory"] = dir.Replace('\\', '/') };
    Finish(id, "dumpRoms", "ok");
}
