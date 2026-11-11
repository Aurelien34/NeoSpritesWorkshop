using System.Diagnostics.CodeAnalysis;

namespace NeoGeo.Core.Rom.Sources;

/// <summary>A place the ROMs of a game can be loaded from (region cache, MAME zips, ...).</summary>
public interface IRomSource
{
    /// <summary>Short name of the source, used in error messages (e.g. <c>cache</c>, <c>zip</c>).</summary>
    string Name { get; }

    /// <summary>Loads the ROMs of a game. Never throws for a missing or invalid ROM: returns false with a clear message.</summary>
    /// <param name="gameCode">MAME short name of the game (case-insensitive).</param>
    /// <param name="set">The loaded ROMs when the method returns true.</param>
    /// <param name="error">Why the ROMs could not be loaded (which file is missing, in which folder or zip) when it returns false.</param>
    bool TryLoad(string gameCode, [NotNullWhen(true)] out RomSet? set, out string? error);

    /// <summary>
    /// Asynchronous variant of <see cref="TryLoad"/>, run on the thread pool. Reports a progress between 0 and 1.
    /// Throws <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is canceled.
    /// </summary>
    Task<RomLoadResult> LoadAsync(string gameCode, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
}

/// <summary>Result of an asynchronous ROM load: either a <see cref="RomSet"/> or an error message.</summary>
public sealed record RomLoadResult(RomSet? Set, string? Error)
{
    /// <summary>True when <see cref="Set"/> is available.</summary>
    [MemberNotNullWhen(true, nameof(Set))]
    public bool Succeeded => Set is not null;

    public static RomLoadResult Success(RomSet set) => new(set, null);

    public static RomLoadResult Failure(string error) => new(null, error);
}

/// <summary>A ROM file or region is missing or invalid. Thrown inside the sources, turned into an error message by <see cref="RomSourceBase"/>.</summary>
public sealed class RomLoadException : Exception
{
    public RomLoadException(string message)
        : base(message)
    {
    }

    public RomLoadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
