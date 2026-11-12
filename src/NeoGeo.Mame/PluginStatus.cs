using System.Text;
using System.Text.Json;
using System.Text.Unicode;

namespace NeoGeo.Mame;

/// <summary>Content of <c>status.json</c>, written by the nsworkshop plugin (<c>capture-format.md</c> §2).</summary>
public sealed record PluginStatus
{
    /// <summary>The plugin runs on a Neo-Geo machine; false once MAME stops.</summary>
    public bool Alive { get; init; }

    /// <summary>MAME short name of the running game.</summary>
    public string? Game { get; init; }

    /// <summary>MAME version (<c>0.276</c>).</summary>
    public string? MameVersion { get; init; }

    /// <summary>Version of the plugin.</summary>
    public string? PluginVersion { get; init; }

    /// <summary>Screen frame number when the status was written.</summary>
    public long Frame { get; init; }

    /// <summary>MAME is paused.</summary>
    public bool Paused { get; init; }

    /// <summary>Name of the capture key according to MAME (<c>*</c>).</summary>
    public string? CaptureKey { get; init; }

    /// <summary>Id of the last command handled (hotkey and menu actions do not change it).</summary>
    public string? LastCommandId { get; init; }

    /// <summary>Name of the last command handled.</summary>
    public string? LastCommand { get; init; }

    /// <summary><c>ok</c>, <c>error</c> or <c>running</c> (ROM dump in progress).</summary>
    public string? LastResult { get; init; }

    /// <summary>Message of the last error, empty otherwise.</summary>
    public string? LastError { get; init; }

    /// <summary>
    /// Last capture, as built by the plugin. On Windows the path is in the ANSI code page of MAME: use
    /// <see cref="LastCaptureFileName"/> with the captures folder of the channel rather than this path.
    /// </summary>
    public string? LastCapture { get; init; }

    /// <summary>File name of <see cref="LastCapture"/> (ASCII: <c>&lt;game&gt;_&lt;timestamp&gt;_&lt;frame&gt;.nscap</c>).</summary>
    public string? LastCaptureFileName => LastCapture is { Length: > 0 } path ? path[(path.LastIndexOfAny(['/', '\\']) + 1)..] : null;

    /// <summary>State of the last ROM dump, or null.</summary>
    public RomDumpStatus? Dump { get; init; }

    /// <summary>True when the last result is <c>error</c>.</summary>
    public bool IsError => LastResult == "error";

    /// <summary>Parses <c>status.json</c>. Tolerates bytes that are not UTF-8 (paths in the ANSI code page on Windows).</summary>
    public static PluginStatus Parse(ReadOnlySpan<byte> json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json.ToArray());
        }
        catch (JsonException) when (!Utf8.IsValid(json))
        {
            document = JsonDocument.Parse(Encoding.Latin1.GetString(json));
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("status.json is not a JSON object.");
            }

            RomDumpStatus? dump = null;
            if (root.TryGetProperty("dump", out var d) && d.ValueKind == JsonValueKind.Object)
            {
                dump = new RomDumpStatus(String(d, "state") ?? "")
                {
                    Region = String(d, "region"),
                    BytesDone = Number(d, "bytesDone"),
                    BytesTotal = Number(d, "bytesTotal"),
                    Directory = String(d, "directory"),
                };
            }

            return new PluginStatus
            {
                Alive = Bool(root, "alive"),
                Game = String(root, "game"),
                MameVersion = String(root, "mameVersion"),
                PluginVersion = String(root, "pluginVersion"),
                Frame = Number(root, "frame"),
                Paused = Bool(root, "paused"),
                CaptureKey = String(root, "captureKey"),
                LastCommandId = String(root, "lastCommandId"),
                LastCommand = String(root, "lastCommand"),
                LastResult = String(root, "lastResult"),
                LastError = String(root, "lastError"),
                LastCapture = String(root, "lastCapture"),
                Dump = dump,
            };
        }
    }

    private static string? String(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static long Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? (long)d : 0;
}

/// <summary>The <c>dump</c> object of <c>status.json</c>.</summary>
/// <param name="State"><c>running</c>, <c>done</c> or <c>error</c>.</param>
public sealed record RomDumpStatus(string State)
{
    /// <summary>Region being dumped (only while running).</summary>
    public string? Region { get; init; }

    /// <summary>Bytes written so far.</summary>
    public long BytesDone { get; init; }

    /// <summary>Total bytes to write (0 until known).</summary>
    public long BytesTotal { get; init; }

    /// <summary>Folder of the game in the cache, as built by the plugin.</summary>
    public string? Directory { get; init; }

    /// <summary>Progress between 0 and 1.</summary>
    public double Progress => State == "done" ? 1 : BytesTotal > 0 ? Math.Clamp((double)BytesDone / BytesTotal, 0, 1) : 0;
}
