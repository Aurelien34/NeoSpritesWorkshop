using System.Text.Json;
using System.Text.Json.Nodes;

namespace NeoGeo.Mame.Inject;

/// <summary>State of the injection reported by the plugin (<c>inject</c> object of <c>status.json</c>).</summary>
/// <param name="State"><c>none</c>, <c>frozen</c> (kept until released) or <c>once</c> (machine paused, ends on resume).</param>
/// <param name="File">Name of the injected file.</param>
/// <param name="BlockedWrites">Game writes to VRAM and palettes neutralised so far (diagnostic).</param>
public sealed record InjectionState(string State, string? File = null, long BlockedWrites = 0)
{
    /// <summary>No injection.</summary>
    public static InjectionState None { get; } = new("none");

    /// <summary>An injection is shown in MAME.</summary>
    public bool IsActive => State is "frozen" or "once";
}

/// <summary>
/// Preview of a scene in the running MAME (task T15): <c>inject.bin</c> written in the exchange folder, then the
/// <c>inject</c> command of the nsworkshop plugin (<c>capture-format.md</c> §7).
/// </summary>
public static class MameInjection
{
    /// <summary>Plugin command that injects a file.</summary>
    public const string InjectCommand = "inject";

    /// <summary>Plugin command that ends the injection.</summary>
    public const string ReleaseCommand = "release";

    /// <summary>
    /// Shows <paramref name="data"/> in MAME. With <paramref name="freeze"/> (default), the injection stays until
    /// <see cref="ReleaseInjectionAsync"/> (or the plugin menu entry « Release injection »), the game running behind it;
    /// without, MAME is paused on the injected image and the game takes the display back when it is resumed.
    /// Injecting again while an injection is active replaces it (the state saved for the release is the one of the
    /// first injection).
    /// </summary>
    /// <exception cref="PluginChannelException">The plugin reported an error, or MAME exited.</exception>
    public static async Task<PluginStatus> InjectAsync(this PluginChannel channel, InjectionData data, bool freeze = true,
        TimeSpan? timeout = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(data);
        Directory.CreateDirectory(channel.ExchangeDirectory);
        InjectFile.Write(data, Path.Combine(channel.ExchangeDirectory, InjectFile.DefaultFileName));
        // relative to the exchange folder: no path encoding issue (capture-format.md §2)
        var args = new JsonObject { ["file"] = InjectFile.DefaultFileName, ["freeze"] = freeze };
        var status = await channel.SendAsync(InjectCommand, args, timeout, null, ct).ConfigureAwait(false);
        ThrowIfError(status, InjectCommand);
        return status;
    }

    /// <summary>
    /// Ends the injection. With <paramref name="restore"/> (default), the VRAM, palettes and registers saved before the
    /// first injection are written back; otherwise the game redraws over the injected image by itself (only what it
    /// rewrites). Succeeds when nothing is injected.
    /// </summary>
    /// <exception cref="PluginChannelException">The plugin reported an error, or MAME exited.</exception>
    public static async Task<PluginStatus> ReleaseInjectionAsync(this PluginChannel channel, bool restore = true,
        TimeSpan? timeout = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        var status = await channel.SendAsync(ReleaseCommand, new JsonObject { ["restore"] = restore }, timeout, null, ct).ConfigureAwait(false);
        ThrowIfError(status, ReleaseCommand);
        return status;
    }

    /// <summary>
    /// Reads the injection state from <c>status.json</c> (it also changes from MAME: menu entry, resume after a one-shot
    /// injection). <see cref="InjectionState.None"/> when the file or the property is absent.
    /// </summary>
    public static InjectionState ReadInjectionState(this PluginChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        byte[] bytes;
        try
        {
            using var stream = new FileStream(channel.StatusPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return InjectionState.None;
        }

        return ParseInjectionState(bytes);
    }

    /// <summary>Parses the <c>inject</c> object of a <c>status.json</c> content.</summary>
    public static InjectionState ParseInjectionState(ReadOnlySpan<byte> statusJson)
    {
        try
        {
            // status.json may hold ANSI paths (capture-format.md §2): Latin-1 never fails and keeps ASCII intact
            var text = System.Text.Encoding.Latin1.GetString(statusJson);
            using var doc = JsonDocument.Parse(text);
            if (!doc.RootElement.TryGetProperty("inject", out var inject) || inject.ValueKind != JsonValueKind.Object)
            {
                return InjectionState.None;
            }

            var state = inject.TryGetProperty("state", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()! : "none";
            var file = inject.TryGetProperty("file", out var f) && f.ValueKind == JsonValueKind.String && f.GetString() is { Length: > 0 } name ? name : null;
            var blocked = inject.TryGetProperty("blockedWrites", out var b) && b.TryGetInt64(out var n) ? n : 0;
            return new InjectionState(state, file, blocked);
        }
        catch (JsonException)
        {
            return InjectionState.None;
        }
    }

    private static void ThrowIfError(PluginStatus status, string command)
    {
        if (status.IsError)
        {
            throw new PluginChannelException($"The command '{command}' failed: {status.LastError}", status);
        }
    }
}
