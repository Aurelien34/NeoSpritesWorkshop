using System.Diagnostics;

namespace NeoGeo.Mame;

/// <summary>State of a MAME session.</summary>
public enum MameSessionState
{
    /// <summary>The process runs.</summary>
    Running,

    /// <summary>The process has exited (see <see cref="MameSession.ExitCode"/>).</summary>
    Exited,
}

/// <summary>A MAME process started by <see cref="MameLauncher"/>, with its plugin channel and console output.</summary>
public sealed class MameSession : IDisposable
{
    private const int MaxOutputLines = 500;

    private readonly Process _process;
    private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Queue<string> _output = new();
    private int? _exitCode;
    private bool _disposed;

    internal MameSession(string game, Process process, PluginChannel channel)
    {
        Game = game;
        _process = process;
        Channel = channel;
        ProcessId = process.Id;
        StartTime = DateTimeOffset.Now;
        channel.HasProcessExited = () => HasExited;
        process.OutputDataReceived += (_, e) => OnOutput(e.Data);
        process.ErrorDataReceived += (_, e) => OnOutput(e.Data);
        process.Exited += (_, _) => OnExited();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        if (process.HasExited)
        {
            OnExited();
        }
    }

    /// <summary>Game launched.</summary>
    public string Game { get; }

    /// <summary>Process id.</summary>
    public int ProcessId { get; }

    /// <summary>Start time.</summary>
    public DateTimeOffset StartTime { get; }

    /// <summary>Channel with the plugin (exchange folder of the launch).</summary>
    public PluginChannel Channel { get; }

    /// <summary>Running or exited.</summary>
    public MameSessionState State => HasExited ? MameSessionState.Exited : MameSessionState.Running;

    /// <summary>True once the process has exited.</summary>
    public bool HasExited => _exit.Task.IsCompleted;

    /// <summary>Exit code once exited, otherwise null.</summary>
    public int? ExitCode => _exitCode;

    /// <summary>Completes with the exit code when the process exits.</summary>
    public Task<int> Completion => _exit.Task;

    /// <summary>Last lines written by MAME on its standard output and error (at most 500).</summary>
    public IReadOnlyList<string> Output
    {
        get
        {
            lock (_output)
            {
                return [.. _output];
            }
        }
    }

    /// <summary>Raised for each line written by MAME (thread pool).</summary>
    public event EventHandler<string>? OutputReceived;

    /// <summary>Raised once when the process exits (thread pool).</summary>
    public event EventHandler? Exited;

    /// <summary>Waits for the process to exit and returns its exit code.</summary>
    public Task<int> WaitForExitAsync(CancellationToken ct = default) => _exit.Task.WaitAsync(ct);

    /// <summary>
    /// Asks MAME to quit through the plugin (<c>exit</c> command) and waits for the process; kills it when the plugin
    /// does not answer or the process does not exit within <paramref name="timeout"/>. Returns true for a clean exit.
    /// </summary>
    public async Task<bool> StopAsync(TimeSpan? timeout = null, CancellationToken ct = default)
    {
        if (HasExited)
        {
            return true;
        }

        var limit = timeout ?? TimeSpan.FromSeconds(10);
        try
        {
            await Channel.SendAsync("exit", timeout: limit, ct: ct).ConfigureAwait(false);
            await _exit.Task.WaitAsync(limit, ct).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is TimeoutException or PluginChannelException)
        {
            if (HasExited)
            {
                return true;
            }

            Kill();
            return false;
        }
    }

    /// <summary>Kills the MAME process.</summary>
    public void Kill()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // already exited
        }
    }

    /// <summary>Releases the channel and the process handle; MAME itself keeps running (use <see cref="StopAsync"/> or <see cref="Kill"/>).</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Channel.Dispose();
        _process.Dispose();
    }

    private void OnOutput(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (_output)
        {
            _output.Enqueue(line);
            while (_output.Count > MaxOutputLines)
            {
                _output.Dequeue();
            }
        }

        OutputReceived?.Invoke(this, line);
    }

    private void OnExited()
    {
        int code;
        try
        {
            _process.WaitForExit(); // flushes the asynchronous output
            code = _process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            code = -1;
        }

        _exitCode = code;
        if (_exit.TrySetResult(code))
        {
            Channel.RefreshStatus();
            Exited?.Invoke(this, EventArgs.Empty);
        }
    }
}
