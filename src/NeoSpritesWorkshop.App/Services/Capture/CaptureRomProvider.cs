using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Mame;
using NeoSpritesWorkshop.App.Services.Mame;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>
/// ROM sets used to render captures: the ROM cache dumped by the MAME plugin first, then the zips of MAME
/// (standard cartridges only, layouts from the MAME game catalog loaded on demand). One game is kept in memory.
/// </summary>
public interface ICaptureRomProvider
{
    /// <summary>ROM cache of the application (dumps of the plugin).</summary>
    RomCacheService Cache { get; }

    /// <summary>Loads (or returns the loaded) ROM set of a game, on the thread pool. Never throws for a missing ROM.</summary>
    Task<RomLoadResult> GetAsync(string game, IProgress<double>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Forgets the loaded ROM set and raises <see cref="RomSetChanged"/> (after a dump of the ROM cache).</summary>
    void Invalidate(string game);

    /// <summary>The ROM set of a game may have changed or become available (any thread).</summary>
    event EventHandler<string>? RomSetChanged;
}

/// <inheritdoc cref="ICaptureRomProvider"/>
public sealed class CaptureRomProvider : ICaptureRomProvider
{
    private readonly MameLocation _location;
    private readonly CapturePaths _paths;
    private readonly ILogger<CaptureRomProvider> _logger;
    private readonly Lock _lock = new();
    private (string Cache, string? MameDirectory, string Executable)? _key;
    private RomCacheService? _cache;
    private readonly Dictionary<string, RomSetProvider> _providers = new(StringComparer.Ordinal);

    public CaptureRomProvider(MameLocation location, CapturePaths paths, ILogger<CaptureRomProvider>? logger = null)
    {
        _location = location;
        _paths = paths;
        _logger = logger ?? NullLogger<CaptureRomProvider>.Instance;
    }

    public RomCacheService Cache
    {
        get
        {
            lock (_lock)
            {
                EnsureCurrent();
                return _cache!;
            }
        }
    }

    public event EventHandler<string>? RomSetChanged;

    public async Task<RomLoadResult> GetAsync(string game, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        game = CapturePaths.NormalizeGame(game);
        RomSetProvider provider;
        lock (_lock)
        {
            EnsureCurrent();
            provider = GetProvider(game);
        }

        var result = await provider.GetAsync(game, progress, cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            _logger.LogWarning("No ROM set for {Game}: {Error}", game, result.Error);
        }

        return result;
    }

    public void Invalidate(string game)
    {
        game = CapturePaths.NormalizeGame(game);
        lock (_lock)
        {
            if (_providers.Remove(game, out var provider))
            {
                provider.Unload();
            }
        }

        RomSetChanged?.Invoke(this, game);
    }

    /// <summary>Folder of the MAME ROM path that holds <paramref name="game"/> (or the first one).</summary>
    internal static string? FindRomDirectory(IReadOnlyList<string> romPaths, string game)
    {
        foreach (var path in romPaths)
        {
            if (File.Exists(Path.Combine(path, game + ".zip")) || Directory.Exists(Path.Combine(path, game)))
            {
                return path;
            }
        }

        return romPaths.FirstOrDefault(Directory.Exists);
    }

    // One provider per game: a provider keeps a single ROM set, and captures of one project share a game.
    private RomSetProvider GetProvider(string game)
    {
        if (_providers.TryGetValue(game, out var provider))
        {
            return provider;
        }

        foreach (var other in _providers.Values)
        {
            other.Unload();
        }

        _providers.Clear();
        var mame = TryGetInstallation();
        string? romsDirectory = null;
        IGameRomLayoutProvider? layouts = null;
        if (mame is not null)
        {
            try
            {
                romsDirectory = FindRomDirectory(mame.ReadConfiguration().RomPaths, game);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Cannot read the MAME configuration");
            }

            layouts = new LazyCatalogLayouts(mame, _paths.CatalogDirectory, _logger);
        }

        provider = _cache!.CreateProvider(layouts, romsDirectory);
        _providers[game] = provider;
        return provider;
    }

    private MameInstallation? TryGetInstallation()
    {
        var directory = _location.Directory;
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return null;
        }

        return MameInstallation.FromDirectory(directory, _location.Executable);
    }

    private void EnsureCurrent()
    {
        var key = (_location.RomCacheDirectory, _location.Directory, _location.Executable);
        if (_key == key && _cache is not null)
        {
            return;
        }

        foreach (var provider in _providers.Values)
        {
            provider.Unload();
        }

        _providers.Clear();
        _key = key;
        _cache = new RomCacheService(key.RomCacheDirectory);
    }

    /// <summary>The MAME game catalog, loaded only when the zip fallback needs a layout (≈ 3–5 s the first time).</summary>
    private sealed class LazyCatalogLayouts : IGameRomLayoutProvider
    {
        private readonly Lazy<GameCatalog?> _catalog;

        public LazyCatalogLayouts(MameInstallation mame, string cacheDirectory, ILogger logger) =>
            _catalog = new Lazy<GameCatalog?>(() =>
            {
                try
                {
                    var catalog = new GameCatalog(mame, cacheDirectory);
                    catalog.LoadAsync().GetAwaiter().GetResult();
                    return catalog;
                }
                catch (Exception ex) when (ex is MameException or IOException or UnauthorizedAccessException or InvalidOperationException)
                {
                    logger.LogWarning(ex, "Cannot load the MAME game catalog");
                    return null;
                }
            }, LazyThreadSafetyMode.ExecutionAndPublication);

        public bool TryGetLayout(string gameCode, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameRomLayout? layout, out string? error)
        {
            if (_catalog.Value is not { } catalog)
            {
                layout = null;
                error = "the MAME game catalog is not available";
                return false;
            }

            return catalog.TryGetLayout(gameCode, out layout, out error);
        }
    }
}
