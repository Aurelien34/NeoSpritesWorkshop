using System.Diagnostics.CodeAnalysis;

namespace NeoGeo.Core.Rom.Sources;

/// <summary>
/// Gets the <see cref="RomSet"/> of a game from the first source that can provide it (configured order, typically
/// the region cache then the zips), and keeps the last one in memory (one game at a time). Thread-safe.
/// </summary>
public sealed class RomSetProvider
{
    private readonly IRomSource[] _sources;
    private readonly Lock _lock = new();
    private RomSet? _current;

    public RomSetProvider(params IEnumerable<IRomSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _sources = [.. sources];
        foreach (var source in _sources)
        {
            ArgumentNullException.ThrowIfNull(source, nameof(sources));
        }
    }

    /// <summary>Sources, in the order they are tried.</summary>
    public IReadOnlyList<IRomSource> Sources => _sources;

    /// <summary>The ROMs kept in memory (last game loaded), or null.</summary>
    public RomSet? Current
    {
        get
        {
            lock (_lock)
            {
                return _current;
            }
        }
    }

    /// <summary>
    /// Returns the ROMs of a game: the kept set when it is the same game, otherwise loads them from the sources in order
    /// and keeps them. The previous game is released before loading another one (to avoid holding two sets of tiles);
    /// on failure nothing is kept and <paramref name="error"/> lists the reason given by each source.
    /// </summary>
    public bool TryGet(string gameCode, [NotNullWhen(true)] out RomSet? set, out string? error)
    {
        if (TryGetCurrent(gameCode, out set))
        {
            error = null;
            return true;
        }

        Unload();
        var errors = new List<string>();
        foreach (var source in _sources)
        {
            if (source.TryLoad(gameCode, out set, out var sourceError))
            {
                Keep(set);
                error = null;
                return true;
            }

            errors.Add(sourceError ?? source.Name);
        }

        set = null;
        error = Combine(gameCode, errors);
        return false;
    }

    /// <summary>Asynchronous variant of <see cref="TryGet"/>; the progress (0 to 1) restarts for each source tried.</summary>
    public async Task<RomLoadResult> GetAsync(string gameCode, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        if (TryGetCurrent(gameCode, out var current))
        {
            progress?.Report(1.0);
            return RomLoadResult.Success(current);
        }

        Unload();
        var errors = new List<string>();
        foreach (var source in _sources)
        {
            var result = await source.LoadAsync(gameCode, progress, cancellationToken).ConfigureAwait(false);
            if (result.Succeeded)
            {
                Keep(result.Set);
                return result;
            }

            errors.Add(result.Error ?? source.Name);
        }

        return RomLoadResult.Failure(Combine(gameCode, errors));
    }

    /// <summary>Releases the kept ROMs (the memory is reclaimed once no renderer references them).</summary>
    public void Unload()
    {
        lock (_lock)
        {
            _current = null;
        }
    }

    private bool TryGetCurrent(string gameCode, [NotNullWhen(true)] out RomSet? set)
    {
        var code = RomSourceBase.NormalizeGameCode(gameCode);
        lock (_lock)
        {
            set = code is not null && _current is { } c && string.Equals(c.GameCode, code, StringComparison.Ordinal) ? c : null;
        }

        return set is not null;
    }

    private void Keep(RomSet set)
    {
        lock (_lock)
        {
            _current = set;
        }
    }

    private static string Combine(string gameCode, List<string> errors) =>
        errors.Count == 0
            ? $"No ROM source configured for '{gameCode}'."
            : $"ROMs of '{gameCode}' not found. " + string.Join(" | ", errors);
}
