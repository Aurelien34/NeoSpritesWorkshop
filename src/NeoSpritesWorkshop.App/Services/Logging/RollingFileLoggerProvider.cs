using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace NeoSpritesWorkshop.App.Services.Logging;

/// <summary>
/// Minimal rolling file logger: one file per day (<c>neosprites-yyyyMMdd.log</c>), rolled over to
/// <c>neosprites-yyyyMMdd.N.log</c> when it exceeds <see cref="MaxFileBytes"/>; only the
/// <see cref="RetainedFiles"/> most recent files are kept. Thread-safe, synchronous, flushed per entry.
/// </summary>
public sealed class RollingFileLoggerProvider : ILoggerProvider
{
    public const string FilePrefix = "neosprites-";

    private readonly Lock _lock = new();
    private readonly string _directory;
    private readonly LogLevel _minimumLevel;
    private StreamWriter? _writer;
    private string? _currentPath;
    private bool _disposed;

    public RollingFileLoggerProvider(string directory, LogLevel minimumLevel = LogLevel.Information)
    {
        _directory = directory;
        _minimumLevel = minimumLevel;
    }

    public long MaxFileBytes { get; init; } = 5 * 1024 * 1024;

    public int RetainedFiles { get; init; } = 10;

    /// <summary>Path of the file currently written (null before the first entry).</summary>
    public string? CurrentFilePath => _currentPath;

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _writer?.Dispose();
            _writer = null;
        }
    }

    private void Write(string category, LogLevel level, string message, Exception? exception)
    {
        var now = DateTime.Now;
        var sb = new StringBuilder(128);
        sb.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
          .Append(' ').Append(LevelTag(level))
          .Append(' ').Append(category)
          .Append(": ").Append(message);
        if (exception is not null)
        {
            sb.AppendLine().Append(exception);
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                EnsureWriter(now);
                _writer!.WriteLine(sb.ToString());
                _writer.Flush();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never crash the application.
                _writer?.Dispose();
                _writer = null;
            }
        }
    }

    private void EnsureWriter(DateTime now)
    {
        var baseName = FilePrefix + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        if (_writer is not null && _currentPath is not null
            && Path.GetFileName(_currentPath).StartsWith(baseName, StringComparison.Ordinal)
            && _writer.BaseStream.Length < MaxFileBytes)
        {
            return;
        }

        _writer?.Dispose();
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, baseName + ".log");
        for (var n = 1; File.Exists(path) && new FileInfo(path).Length >= MaxFileBytes; n++)
        {
            path = Path.Combine(_directory, $"{baseName}.{n}.log");
        }

        _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
        _currentPath = path;
        PurgeOldFiles();
    }

    private void PurgeOldFiles()
    {
        // The file being written always counts as one of the retained files.
        var files = new DirectoryInfo(_directory).GetFiles(FilePrefix + "*.log")
            .Where(f => !string.Equals(f.FullName, Path.GetFullPath(_currentPath!), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .ThenByDescending(f => f.Name.Length)
            .ThenByDescending(f => f.Name, StringComparer.Ordinal)
            .Skip(Math.Max(0, RetainedFiles - 1));
        foreach (var file in files)
        {
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ignore: retried at the next roll-over.
            }
        }
    }

    internal static string LevelTag(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "---",
    };

    private sealed class FileLogger(RollingFileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= provider._minimumLevel;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write(category, logLevel, formatter(state, exception), exception);
            }
        }
    }
}
