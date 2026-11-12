using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NeoGeo.Mame;

/// <summary>
/// Command channel with the nsworkshop plugin through the exchange folder (<c>capture-format.md</c> §2):
/// <c>command.json</c> written atomically, completion read from <c>status.json</c>, new captures reported by a
/// <see cref="FileSystemWatcher"/> on <c>captures/</c>. Commands are sent one at a time.
/// </summary>
public sealed class PluginChannel : IDisposable
{
    /// <summary>Name of the command file.</summary>
    public const string CommandFileName = "command.json";

    /// <summary>Name of the status file.</summary>
    public const string StatusFileName = "status.json";

    /// <summary>Name of the captures folder.</summary>
    public const string CapturesFolderName = "captures";

    private static readonly JsonSerializerOptions CommandJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _statusLock = new();
    private readonly ConcurrentDictionary<string, byte> _reported = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _captureWatcher;
    private FileSystemWatcher? _statusWatcher;
    private byte[]? _lastStatusBytes;
    private PluginStatus? _status;
    private bool _disposed;

    /// <summary>Opens the channel on an exchange folder (created when needed).</summary>
    /// <param name="exchangeDirectory">Folder given to the plugin by <c>NEOSPRITES_EXCHANGE_DIR</c>.</param>
    /// <param name="watch">Watch <c>captures/</c> and <c>status.json</c> (events); false for a channel used only to send commands.</param>
    public PluginChannel(string exchangeDirectory, bool watch = true)
    {
        ExchangeDirectory = Path.GetFullPath(exchangeDirectory);
        CapturesDirectory = Path.Combine(ExchangeDirectory, CapturesFolderName);
        Directory.CreateDirectory(CapturesDirectory);
        if (watch)
        {
            StartWatching();
        }
    }

    /// <summary>Exchange folder.</summary>
    public string ExchangeDirectory { get; }

    /// <summary>Folder where the plugin writes the <c>.nscap</c> files.</summary>
    public string CapturesDirectory { get; }

    /// <summary>Path of <c>command.json</c>.</summary>
    public string CommandPath => Path.Combine(ExchangeDirectory, CommandFileName);

    /// <summary>Path of <c>status.json</c>.</summary>
    public string StatusPath => Path.Combine(ExchangeDirectory, StatusFileName);

    /// <summary>
    /// Default timeout of a command: the longest time without any change of <c>status.json</c> (a ROM dump publishes
    /// its progress, so a long dump does not time out while it advances).
    /// </summary>
    public TimeSpan DefaultTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Interval between two reads of <c>status.json</c> while a command runs.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(25);

    /// <summary>Longest wait for a new capture file to become readable.</summary>
    public TimeSpan CaptureReadyTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Set by <see cref="MameSession"/>: true once the MAME process has exited (pending commands then fail at once).</summary>
    public Func<bool>? HasProcessExited { get; set; }

    /// <summary>Last status read, or null.</summary>
    public PluginStatus? Status
    {
        get
        {
            lock (_statusLock)
            {
                return _status;
            }
        }
    }

    /// <summary>The plugin reported a running Neo-Geo machine and MAME has not exited.</summary>
    public bool IsAlive => Status?.Alive == true && HasProcessExited?.Invoke() != true;

    /// <summary>Raised when the content of <c>status.json</c> changes (thread pool).</summary>
    public event EventHandler<PluginStatus>? StatusChanged;

    /// <summary>Raised once per new <c>.nscap</c> file of <c>captures/</c>, when it is complete and readable (thread pool).</summary>
    public event EventHandler<CaptureArrivedEventArgs>? CaptureArrived;

    /// <summary>Reads <c>status.json</c> now; returns the last known status when the file is absent or being replaced.</summary>
    public PluginStatus? RefreshStatus()
    {
        byte[] bytes;
        try
        {
            // let the plugin delete and replace the file while it is read (os.remove then os.rename)
            using var stream = new FileStream(StatusPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Status; // absent for a moment while the plugin replaces it
        }

        PluginStatus status;
        lock (_statusLock)
        {
            if (_lastStatusBytes is not null && bytes.AsSpan().SequenceEqual(_lastStatusBytes))
            {
                return _status;
            }

            try
            {
                status = PluginStatus.Parse(bytes);
            }
            catch (JsonException)
            {
                return _status; // partial content: read again later
            }

            _lastStatusBytes = bytes;
            _status = status;
        }

        StatusChanged?.Invoke(this, status);
        return status;
    }

    /// <summary>
    /// Sends a command and waits for its result: <c>status.json</c> with <c>lastCommandId</c> equal to the command id and
    /// <c>lastResult</c> other than <c>running</c>. Returns that status, whose <see cref="PluginStatus.LastResult"/>
    /// may be <c>error</c>. Waits for the previous command first.
    /// </summary>
    /// <exception cref="TimeoutException">No change of <c>status.json</c> within <paramref name="timeout"/>.</exception>
    /// <exception cref="PluginChannelException">MAME exited before answering.</exception>
    public async Task<PluginStatus> SendAsync(string command, JsonObject? args = null, TimeSpan? timeout = null,
        IProgress<PluginStatus>? progress = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var id = Guid.NewGuid().ToString("N");
            WriteCommand(id, command, args);
            return await WaitForResultAsync(id, command, timeout ?? DefaultTimeout, progress, ct).ConfigureAwait(false);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>
    /// Captures the current frame; returns the path of the <c>.nscap</c> file in <see cref="CapturesDirectory"/>.
    /// <see cref="CaptureArrived"/> is raised for this file too, like for a capture made with the MAME hotkey or menu.
    /// </summary>
    public async Task<string> CaptureAsync(bool snapshot = true, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var status = await SendAsync("capture", new JsonObject { ["snapshot"] = snapshot }, timeout, null, ct).ConfigureAwait(false);
        ThrowIfError(status, "capture");
        var name = status.LastCaptureFileName ?? throw new PluginChannelException("The plugin did not report the capture file.", status);
        return Path.Combine(CapturesDirectory, name);
    }

    /// <summary>
    /// Dumps the ROM regions into <c>&lt;cacheRoot&gt;/&lt;game&gt;/</c> (format read by <c>RegionCacheRomSource</c>).
    /// <paramref name="progress"/> receives the dump state at each block.
    /// </summary>
    public async Task<PluginStatus> DumpRomsAsync(string cacheRoot, IEnumerable<string>? regions = null,
        IProgress<RomDumpStatus>? progress = null, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var args = new JsonObject { ["cacheDir"] = PluginPaths.ForPlugin(cacheRoot) };
        if (regions is not null)
        {
            args["regions"] = new JsonArray(regions.Select(r => (JsonNode)JsonValue.Create(r)).ToArray());
        }

        var statusProgress = progress is null ? null : new SyncProgress<PluginStatus>(s =>
        {
            if (s.Dump is { } dump)
            {
                progress.Report(dump);
            }
        });
        var status = await SendAsync("dumpRoms", args, timeout, statusProgress, ct).ConfigureAwait(false);
        ThrowIfError(status, "dumpRoms");
        if (status.Dump is { } done)
        {
            progress?.Report(done);
        }

        return status;
    }

    /// <summary>Pauses the emulation.</summary>
    public async Task PauseAsync(CancellationToken ct = default) => ThrowIfError(await SendAsync("pause", ct: ct).ConfigureAwait(false), "pause");

    /// <summary>Resumes the emulation.</summary>
    public async Task ResumeAsync(CancellationToken ct = default) => ThrowIfError(await SendAsync("resume", ct: ct).ConfigureAwait(false), "resume");

    /// <summary>Asks MAME to quit (the plugin answers, then MAME exits).</summary>
    public async Task ExitAsync(CancellationToken ct = default) => ThrowIfError(await SendAsync("exit", ct: ct).ConfigureAwait(false), "exit");

    /// <summary>Reports the <c>.nscap</c> files of <c>captures/</c> not reported yet (after a watcher overflow, for example).</summary>
    public void ScanCaptures()
    {
        foreach (var file in Directory.EnumerateFiles(CapturesDirectory, "*.nscap"))
        {
            OnCaptureFile(file);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _captureWatcher?.Dispose();
        _statusWatcher?.Dispose();
        _sendLock.Dispose();
    }

    private void WriteCommand(string id, string command, JsonObject? args)
    {
        var json = new JsonObject { ["id"] = id, ["command"] = command };
        if (args is not null)
        {
            json["args"] = args.DeepClone();
        }

        Directory.CreateDirectory(ExchangeDirectory);
        var tmp = CommandPath + ".tmp";
        File.WriteAllText(tmp, json.ToJsonString(CommandJson));
        File.Move(tmp, CommandPath, overwrite: true);
    }

    private async Task<PluginStatus> WaitForResultAsync(string id, string command, TimeSpan timeout,
        IProgress<PluginStatus>? progress, CancellationToken ct)
    {
        var lastChange = DateTime.UtcNow;
        var previous = Status;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var status = RefreshStatus();
            if (status is not null && !ReferenceEquals(status, previous))
            {
                lastChange = DateTime.UtcNow;
                previous = status;
                if (status.LastCommandId == id)
                {
                    if (status.LastResult != "running")
                    {
                        return status;
                    }

                    progress?.Report(status);
                }
            }

            if (HasProcessExited?.Invoke() == true)
            {
                // last chance: the answer may have been written just before the exit
                status = RefreshStatus();
                if (status?.LastCommandId == id && status.LastResult != "running")
                {
                    return status;
                }

                throw new PluginChannelException($"MAME exited before answering the command '{command}'.", status);
            }

            if (DateTime.UtcNow - lastChange > timeout)
            {
                throw new TimeoutException($"The nsworkshop plugin did not answer the command '{command}' within {timeout.TotalSeconds:0.#} s"
                    + (File.Exists(CommandPath) ? " (command.json was not read: is MAME running with the plugin?)." : "."));
            }

            await Task.Delay(PollInterval, ct).ConfigureAwait(false);
        }
    }

    private static void ThrowIfError(PluginStatus status, string command)
    {
        if (status.IsError)
        {
            throw new PluginChannelException($"The command '{command}' failed: {status.LastError}", status);
        }
    }

    private void StartWatching()
    {
        _captureWatcher = new FileSystemWatcher(CapturesDirectory) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
        _captureWatcher.Created += (_, e) => OnCaptureFile(e.FullPath);
        _captureWatcher.Renamed += (_, e) => OnCaptureFile(e.FullPath);
        _captureWatcher.Changed += (_, e) => OnCaptureFile(e.FullPath);
        _captureWatcher.Error += (_, _) => ScanCaptures();
        _captureWatcher.EnableRaisingEvents = true;

        _statusWatcher = new FileSystemWatcher(ExchangeDirectory, StatusFileName) { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
        _statusWatcher.Created += (_, _) => RefreshStatus();
        _statusWatcher.Changed += (_, _) => RefreshStatus();
        _statusWatcher.Renamed += (_, _) => RefreshStatus();
        _statusWatcher.EnableRaisingEvents = true;
    }

    private void OnCaptureFile(string path)
    {
        // the plugin writes <name>.nscap.tmp then renames it: only the final name counts
        if (_disposed || !path.EndsWith(".nscap", StringComparison.OrdinalIgnoreCase) || !_reported.TryAdd(path, 0))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            if (await WaitUntilReadableAsync(path).ConfigureAwait(false) && !_disposed)
            {
                CaptureArrived?.Invoke(this, new CaptureArrivedEventArgs(path));
            }
            else
            {
                _reported.TryRemove(path, out _); // vanished or still locked: a later event may report it
            }
        });
    }

    private async Task<bool> WaitUntilReadableAsync(string path)
    {
        var deadline = DateTime.UtcNow + CaptureReadyTimeout;
        long previousLength = -1;
        while (DateTime.UtcNow < deadline && !_disposed)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                // complete when nobody writes it any more and its size is stable
                if (stream.Length > 0 && stream.Length == previousLength)
                {
                    return true;
                }

                previousLength = stream.Length;
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // still being written
            }

            await Task.Delay(20).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary><see cref="IProgress{T}"/> that reports synchronously (no synchronisation context).</summary>
    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}

/// <summary>A new capture file is complete in the captures folder.</summary>
public sealed class CaptureArrivedEventArgs(string path) : EventArgs
{
    /// <summary>Full path of the <c>.nscap</c> file.</summary>
    public string Path { get; } = path;
}

/// <summary>The plugin reported an error, or MAME exited before answering.</summary>
public sealed class PluginChannelException : Exception
{
    public PluginChannelException()
    {
    }

    public PluginChannelException(string message)
        : base(message)
    {
    }

    public PluginChannelException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public PluginChannelException(string message, PluginStatus? status)
        : base(message) => Status = status;

    /// <summary>Status read when the error was detected.</summary>
    public PluginStatus? Status { get; }
}
