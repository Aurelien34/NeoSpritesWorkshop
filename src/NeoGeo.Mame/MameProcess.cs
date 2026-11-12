using System.Diagnostics;
using System.Text;

namespace NeoGeo.Mame;

/// <summary>Short-lived MAME runs (<c>-version</c>, <c>-listxml</c>): output captured, timeout, cancellation.</summary>
internal static class MameProcess
{
    /// <summary>Runs MAME and returns its standard output as text.</summary>
    public static async Task<string> RunAsync(MameInstallation mame, IEnumerable<string> arguments, TimeSpan timeout, CancellationToken ct)
    {
        string? text = null;
        await RunAsync(mame, arguments, timeout, async stream =>
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            text = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
        }, ct).ConfigureAwait(false);
        return text ?? "";
    }

    /// <summary>
    /// Runs MAME and hands its standard output to <paramref name="consumeOutput"/> (streamed: <c>-listxml</c> is about
    /// 300 MB). Throws <see cref="MameException"/> on a start failure, a non-zero exit code or a timeout.
    /// </summary>
    public static async Task RunAsync(MameInstallation mame, IEnumerable<string> arguments, TimeSpan timeout,
        Func<Stream, Task> consumeOutput, CancellationToken ct)
    {
        var start = new ProcessStartInfo(mame.ExecutablePath)
        {
            WorkingDirectory = mame.Directory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var commandLine = string.Join(' ', start.ArgumentList);
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new MameException($"Cannot start {mame.ExecutablePath}.");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            throw new MameException($"Cannot start {mame.ExecutablePath}: {e.Message}", e);
        }

        using (process)
        using (var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            timeoutSource.CancelAfter(timeout);
            // the timeout (and cancellation) must also cover reading the output: a MAME stuck mid-output would
            // otherwise block the read forever
            using var killOnTimeout = timeoutSource.Token.Register(() => Kill(process));
            process.StandardInput.Close();
            var stderr = process.StandardError.ReadToEndAsync(timeoutSource.Token);
            try
            {
                await consumeOutput(process.StandardOutput.BaseStream).ConfigureAwait(false);
                await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is OperationCanceledException || timeoutSource.IsCancellationRequested)
            {
                Kill(process);
                ct.ThrowIfCancellationRequested();
                throw new MameException($"MAME did not answer '{commandLine}' within {timeout.TotalSeconds:0} s.");
            }
            catch (Exception e)
            {
                // the output could not be read or parsed: a failure of MAME explains it better
                if (process.WaitForExit(TimeSpan.FromSeconds(2)) && process.ExitCode != 0)
                {
                    throw new MameException($"'{Path.GetFileName(mame.ExecutablePath)} {commandLine}' failed with exit code {process.ExitCode}.", e);
                }

                Kill(process);
                throw new MameException($"Unexpected output of '{Path.GetFileName(mame.ExecutablePath)} {commandLine}': {e.Message}", e);
            }

            var errors = await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                throw new MameException($"'{Path.GetFileName(mame.ExecutablePath)} {commandLine}' failed with exit code {process.ExitCode}."
                    + (string.IsNullOrWhiteSpace(errors) ? "" : " " + errors.Trim()));
            }
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // already gone
        }
    }
}

/// <summary>A MAME process could not be run or reported an error.</summary>
public sealed class MameException : Exception
{
    public MameException()
    {
    }

    public MameException(string message)
        : base(message)
    {
    }

    public MameException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
