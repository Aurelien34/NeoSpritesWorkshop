using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NeoGeo.Core.Capture;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>A <c>.nscap</c> file of the capture library.</summary>
/// <param name="Path">Full path.</param>
/// <param name="Timestamp">Capture time: from the plugin file name (<c>&lt;game&gt;_&lt;yyyyMMdd-HHmmss&gt;_&lt;frame&gt;</c>, UTC), else the file time.</param>
/// <param name="Frame">MAME frame number parsed from the file name, when it follows the plugin naming.</param>
/// <param name="Size">File size in bytes.</param>
public sealed record CaptureEntry(string Path, DateTimeOffset Timestamp, long? Frame, long Size)
{
    /// <summary>File name without the <c>.nscap</c> extension.</summary>
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// The <c>.nscap</c> files of the current game (see <see cref="CapturePaths"/>): listing, automatic refresh (the
/// folder is watched, so captures written by the MAME plugin appear on their own), rename, delete (recycle bin) and import.
/// </summary>
public interface ICaptureLibrary : IDisposable
{
    /// <summary>Game whose captures are listed (lower case), or null.</summary>
    string? Game { get; }

    /// <summary>Folder of the captures of <see cref="Game"/>, or null.</summary>
    string? Directory { get; }

    /// <summary>Captures, most recent first.</summary>
    IReadOnlyList<CaptureEntry> Entries { get; }

    /// <summary>Raised after <see cref="Entries"/> changed (any thread: marshal to the UI thread).</summary>
    event EventHandler? EntriesChanged;

    /// <summary>Lists (and watches) the captures of <paramref name="game"/>; null clears the list.</summary>
    void SetGame(string? game);

    /// <summary>Lists the folder again.</summary>
    void Refresh();

    /// <summary>Renames a capture (the extension is kept); returns the new path.</summary>
    /// <exception cref="ArgumentException">Empty or invalid name.</exception>
    /// <exception cref="IOException">A capture with this name already exists, or the file cannot be renamed.</exception>
    string Rename(CaptureEntry entry, string newName);

    /// <summary>Moves a capture to the recycle bin (or to the <c>.trash</c> folder of the library where there is none).</summary>
    void Delete(CaptureEntry entry);

    /// <summary>
    /// Copies an external <c>.nscap</c> into the library of its own game (read first: an invalid file is rejected)
    /// and returns the new path. The file name is kept, with a <c>-2</c>, <c>-3</c>… suffix if it is taken.
    /// </summary>
    /// <exception cref="CaptureFormatException">The file is not a valid capture.</exception>
    string Import(string path, out string game);
}

/// <inheritdoc cref="ICaptureLibrary"/>
public sealed class CaptureLibrary : ICaptureLibrary
{
    private static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(150);

    private readonly CapturePaths _paths;
    private readonly ICaptureTrash _trash;
    private readonly ILogger<CaptureLibrary> _logger;
    private readonly Lock _lock = new();
    private readonly Timer _refreshTimer;
    private FileSystemWatcher? _watcher;
    private IReadOnlyList<CaptureEntry> _entries = [];
    private bool _disposed;

    public CaptureLibrary(CapturePaths paths, ICaptureTrash trash, ILogger<CaptureLibrary>? logger = null)
    {
        _paths = paths;
        _trash = trash;
        _logger = logger ?? NullLogger<CaptureLibrary>.Instance;
        _refreshTimer = new Timer(_ => Refresh());
    }

    public string? Game { get; private set; }

    public string? Directory { get; private set; }

    public IReadOnlyList<CaptureEntry> Entries
    {
        get
        {
            lock (_lock)
            {
                return _entries;
            }
        }
    }

    public event EventHandler? EntriesChanged;

    public void SetGame(string? game)
    {
        var normalized = string.IsNullOrWhiteSpace(game) ? null : CapturePaths.NormalizeGame(game);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (normalized == Game && (_watcher is not null || normalized is null))
            {
                return;
            }

            StopWatching();
            Game = normalized;
            Directory = normalized is null ? null : _paths.GetCapturesDirectory(normalized);
            if (Directory is not null)
            {
                StartWatching(Directory);
            }
        }

        Refresh();
    }

    public void Refresh()
    {
        string? directory;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            directory = Directory;
        }

        var entries = directory is null ? [] : List(directory);
        lock (_lock)
        {
            if (_disposed || directory != Directory)
            {
                return;
            }

            if (SameEntries(_entries, entries))
            {
                return;
            }

            _entries = entries;
        }

        EntriesChanged?.Invoke(this, EventArgs.Empty);
    }

    public string Rename(CaptureEntry entry, string newName)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var name = (newName ?? string.Empty).Trim();
        if (name.EndsWith(CaptureFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^CaptureFile.Extension.Length].TrimEnd();
        }

        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..")
        {
            throw new ArgumentException($"Invalid capture name: {newName}", nameof(newName));
        }

        var folder = Path.GetDirectoryName(entry.Path)!;
        var target = Path.Combine(folder, name + CaptureFile.Extension);
        if (string.Equals(target, entry.Path, StringComparison.Ordinal))
        {
            return target;
        }

        // A case-only rename on a case-insensitive file system targets the same file: allowed.
        var sameFile = string.Equals(target, entry.Path, StringComparison.OrdinalIgnoreCase);
        if (!sameFile && File.Exists(target))
        {
            throw new IOException($"A capture named {name} already exists.");
        }

        RetryWhileInUse(() => File.Move(entry.Path, target));
        _logger.LogInformation("Capture renamed: {Old} -> {New}", entry.FileName, Path.GetFileName(target));
        Refresh();
        return target;
    }

    public void Delete(CaptureEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        RetryWhileInUse(() => _trash.MoveToTrash(entry.Path));
        _logger.LogInformation("Capture deleted: {File}", entry.FileName);
        Refresh();
    }

    public string Import(string path, out string game)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var capture = CaptureFile.Read(path);
        game = CapturePaths.NormalizeGame(capture.Meta.Game);
        var folder = _paths.GetCapturesDirectory(game);
        System.IO.Directory.CreateDirectory(folder);
        var baseName = Path.GetFileNameWithoutExtension(path);
        var target = Path.Combine(folder, baseName + CaptureFile.Extension);
        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            return target;
        }

        for (var i = 2; File.Exists(target); i++)
        {
            target = Path.Combine(folder, $"{baseName}-{i.ToString(CultureInfo.InvariantCulture)}{CaptureFile.Extension}");
        }

        // Copy to a temporary name first: the watcher must never list a half-written capture.
        var temp = target + ".tmp";
        File.Copy(path, temp, overwrite: true);
        File.Move(temp, target);
        _logger.LogInformation("Capture imported: {Source} -> {Target}", path, target);
        Refresh();
        return target;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopWatching();
        }

        _refreshTimer.Dispose();
    }

    /// <summary>
    /// Runs a file operation again for a short while when it fails with an <see cref="IOException"/>: a thumbnail or a
    /// document may be reading the capture at that moment (Windows refuses to move an open file).
    /// </summary>
    internal static void RetryWhileInUse(Action action, int attempts = 10)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (IOException) when (attempt < attempts)
            {
                Thread.Sleep(50);
            }
        }
    }

    /// <summary>Parses a plugin file name: <c>&lt;game&gt;_&lt;yyyyMMdd-HHmmss&gt;_&lt;frame&gt;[-n]</c>.</summary>
    internal static bool TryParseFileName(string name, out DateTimeOffset timestamp, out long frame)
    {
        timestamp = default;
        frame = 0;
        var parts = name.Split('_');
        if (parts.Length < 3)
        {
            return false;
        }

        var framePart = parts[^1];
        var dash = framePart.IndexOf('-', StringComparison.Ordinal);
        if (dash > 0)
        {
            framePart = framePart[..dash];
        }

        return DateTimeOffset.TryParseExact(parts[^2], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture,
                   DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out timestamp)
               && long.TryParse(framePart, NumberStyles.None, CultureInfo.InvariantCulture, out frame);
    }

    private static List<CaptureEntry> List(string directory)
    {
        var result = new List<CaptureEntry>();
        if (!System.IO.Directory.Exists(directory))
        {
            return result;
        }

        try
        {
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*" + CaptureFile.Extension))
            {
                // EnumerateFiles("*.nscap") may also match "*.nscap.tmp"-like names on some platforms.
                if (!file.Name.EndsWith(CaptureFile.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var name = Path.GetFileNameWithoutExtension(file.Name);
                long? frame = null;
                DateTimeOffset timestamp;
                if (TryParseFileName(name, out var parsed, out var parsedFrame))
                {
                    timestamp = parsed;
                    frame = parsedFrame;
                }
                else
                {
                    timestamp = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);
                }

                result.Add(new CaptureEntry(file.FullName, timestamp, frame, file.Length));
            }
        }
        catch (IOException)
        {
            // Folder removed while listing: keep what was found.
        }
        catch (UnauthorizedAccessException)
        {
        }

        result.Sort((a, b) =>
        {
            var byTime = b.Timestamp.CompareTo(a.Timestamp);
            return byTime != 0 ? byTime : string.Compare(b.Path, a.Path, StringComparison.Ordinal);
        });
        return result;
    }

    private static bool SameEntries(IReadOnlyList<CaptureEntry> a, IReadOnlyList<CaptureEntry> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (var i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
            {
                return false;
            }
        }

        return true;
    }

    private void StartWatching(string directory)
    {
        try
        {
            System.IO.Directory.CreateDirectory(directory);
            var watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
            };
            watcher.Created += OnFolderChanged;
            watcher.Deleted += OnFolderChanged;
            watcher.Renamed += OnFolderChanged;
            watcher.Changed += OnFolderChanged;
            watcher.Error += (_, _) => ScheduleRefresh();
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "Cannot watch the capture folder {Folder}", directory);
        }
    }

    private void StopWatching()
    {
        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
    }

    private void OnFolderChanged(object sender, FileSystemEventArgs e) => ScheduleRefresh();

    private void ScheduleRefresh()
    {
        lock (_lock)
        {
            if (!_disposed)
            {
                // Debounced: a capture produces several notifications (temporary file, rename, size changes).
                _refreshTimer.Change(RefreshDelay, Timeout.InfiniteTimeSpan);
            }
        }
    }
}
