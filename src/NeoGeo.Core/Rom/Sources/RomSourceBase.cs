using System.Diagnostics.CodeAnalysis;

namespace NeoGeo.Core.Rom.Sources;

/// <summary>
/// Common implementation of <see cref="IRomSource"/>: derived classes implement <see cref="Load"/>, which throws
/// <see cref="RomLoadException"/> (or an I/O exception) on failure; this class turns failures into error messages.
/// </summary>
public abstract class RomSourceBase : IRomSource
{
    public abstract string Name { get; }

    public bool TryLoad(string gameCode, [NotNullWhen(true)] out RomSet? set, out string? error)
    {
        var result = LoadSafe(gameCode, null, CancellationToken.None);
        set = result.Set;
        error = result.Error;
        return result.Succeeded;
    }

    public Task<RomLoadResult> LoadAsync(string gameCode, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.Run(() => LoadSafe(gameCode, progress, cancellationToken), cancellationToken);
    }

    /// <summary>Loads the ROMs of <paramref name="gameCode"/> (already validated and lower case).</summary>
    /// <exception cref="RomLoadException">A file or region is missing or invalid (message for the user).</exception>
    protected abstract RomSet Load(string gameCode, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>Normalizes a game code: trimmed, lower case, only characters allowed in MAME short names.</summary>
    internal static string? NormalizeGameCode(string? gameCode)
    {
        if (string.IsNullOrWhiteSpace(gameCode))
        {
            return null;
        }

        var code = gameCode.Trim().ToLowerInvariant();
        foreach (var c in code)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                return null;
            }
        }

        return code;
    }

    private RomLoadResult LoadSafe(string gameCode, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var code = NormalizeGameCode(gameCode);
        if (code is null)
        {
            return RomLoadResult.Failure($"Invalid game code '{gameCode}'.");
        }

        try
        {
            var set = Load(code, progress, cancellationToken);
            progress?.Report(1.0);
            return RomLoadResult.Success(set);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (RomLoadException ex)
        {
            return RomLoadResult.Failure($"{Name}: {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return RomLoadResult.Failure($"{Name}: {ex.Message}");
        }
    }
}
