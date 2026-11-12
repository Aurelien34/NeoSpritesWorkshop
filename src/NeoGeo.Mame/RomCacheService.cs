using System.Text.Json;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Mame;

/// <summary>State of the ROM cache of a game.</summary>
public enum RomCacheState
{
    /// <summary>No valid entry (no manifest, or an invalid one).</summary>
    Missing,

    /// <summary>Entry written by another MAME version: dumped again.</summary>
    Stale,

    /// <summary>Entry usable as is.</summary>
    Valid,
}

/// <summary>Progress of <see cref="RomCacheService.EnsureAsync"/>.</summary>
/// <param name="Game">Game.</param>
/// <param name="Region">Region being dumped, or null.</param>
/// <param name="BytesDone">Bytes written.</param>
/// <param name="BytesTotal">Bytes to write (0 until known).</param>
public sealed record RomCacheProgress(string Game, string? Region, long BytesDone, long BytesTotal)
{
    /// <summary>Progress between 0 and 1.</summary>
    public double Fraction => BytesTotal > 0 ? Math.Clamp((double)BytesDone / BytesTotal, 0, 1) : 0;
}

/// <summary>Result of <see cref="RomCacheService.EnsureAsync"/>.</summary>
/// <param name="Game">Game.</param>
/// <param name="Dumped">True when <c>dumpRoms</c> was sent; false when the cache was already valid.</param>
/// <param name="Directory">Folder of the game in the cache.</param>
public sealed record RomCacheResult(string Game, bool Dumped, string Directory);

/// <summary>
/// The ROM cache of the application (<c>&lt;app data&gt;/roms/&lt;game&gt;/</c>, <c>capture-format.md</c> §4): checks
/// whether the entry of a game is present and was written by the running MAME version, and sends <c>dumpRoms</c>
/// to the plugin otherwise. Also builds the <see cref="RomSetProvider"/> of the application (cache, then zips).
/// </summary>
public sealed class RomCacheService
{
    /// <summary>Regions dumped by default (<c>zoomy</c> is not read: the L0 table is computed).</summary>
    public static readonly IReadOnlyList<string> DefaultRegions = ["sprites", "fixed", "fixedbios"];

    /// <summary>Creates the service on a cache root (created when needed).</summary>
    public RomCacheService(string cacheRoot)
    {
        CacheRoot = Path.GetFullPath(cacheRoot);
        Source = new RegionCacheRomSource(CacheRoot);
    }

    /// <summary>Root of the cache.</summary>
    public string CacheRoot { get; }

    /// <summary>Reader of the cache (T04).</summary>
    public RegionCacheRomSource Source { get; }

    /// <summary>Regions requested from the plugin.</summary>
    public IReadOnlyList<string> Regions { get; init; } = DefaultRegions;

    /// <summary>Folder of a game in the cache.</summary>
    public string GetGameDirectory(string game) => Source.GetGameDirectory(game);

    /// <summary>
    /// State of the entry of a game: <see cref="RomCacheState.Valid"/> when it can be loaded by
    /// <see cref="RegionCacheRomSource"/> and its <c>mameVersion</c> equals <paramref name="mameVersion"/> (null = any version).
    /// </summary>
    public RomCacheState GetState(string game, string? mameVersion)
    {
        if (!Source.Contains(game) || !Source.TryLoad(game, out _, out _))
        {
            return RomCacheState.Missing;
        }

        if (mameVersion is null)
        {
            return RomCacheState.Valid;
        }

        return string.Equals(ReadManifestVersion(game), mameVersion, StringComparison.Ordinal) ? RomCacheState.Valid : RomCacheState.Stale;
    }

    /// <summary>
    /// Makes sure the cache of the running game is valid for the running MAME version: sends <c>dumpRoms</c> through
    /// <paramref name="channel"/> when the entry is missing or stale, with progress, then checks the result.
    /// </summary>
    /// <param name="channel">Channel of the running MAME session.</param>
    /// <param name="game">Game running in MAME.</param>
    /// <param name="mameVersion">Version of the running MAME (<see cref="PluginStatus.MameVersion"/> or <see cref="MameInstallation.Version"/>).</param>
    /// <param name="progress">Dump progress.</param>
    /// <param name="ct">Cancellation (the dump itself goes on in MAME).</param>
    /// <exception cref="PluginChannelException">The plugin reported an error or MAME exited.</exception>
    /// <exception cref="RomLoadException">The dumped entry cannot be read.</exception>
    public async Task<RomCacheResult> EnsureAsync(PluginChannel channel, string game, string? mameVersion,
        IProgress<RomCacheProgress>? progress = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentException.ThrowIfNullOrWhiteSpace(game);
        var directory = GetGameDirectory(game);
        if (GetState(game, mameVersion) == RomCacheState.Valid)
        {
            return new RomCacheResult(game, false, directory);
        }

        var dumpProgress = progress is null ? null : new SyncProgress<RomDumpStatus>(d =>
            progress.Report(new RomCacheProgress(game, d.Region, d.BytesDone, d.BytesTotal)));
        Directory.CreateDirectory(CacheRoot);
        await channel.DumpRomsAsync(CacheRoot, Regions, dumpProgress, ct: ct).ConfigureAwait(false);
        if (!Source.TryLoad(game, out _, out var error))
        {
            throw new RomLoadException(error ?? $"The ROM cache of {game} is not valid after the dump.");
        }

        return new RomCacheResult(game, true, directory);
    }

    /// <summary>
    /// ROM provider of the application: this cache first, then the zips of MAME (cartridges without special layout)
    /// when a layout provider (the <see cref="GameCatalog"/>) and a ROM folder are given.
    /// </summary>
    public RomSetProvider CreateProvider(IGameRomLayoutProvider? layouts = null, string? romsDirectory = null)
    {
        var sources = new List<IRomSource> { Source };
        if (layouts is not null && romsDirectory is not null)
        {
            sources.Add(new ZipRomSource(romsDirectory, layouts));
        }

        return new RomSetProvider(sources);
    }

    private string? ReadManifestVersion(string game)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(GetGameDirectory(game), "manifest.json")));
            return doc.RootElement.TryGetProperty("mameVersion", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
