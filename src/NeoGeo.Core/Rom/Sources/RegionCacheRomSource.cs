using System.Globalization;
using System.Text.Json;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Rom.Sources;

/// <summary>
/// Reads the MAME memory regions dumped by the capture plugin (<c>dumpRoms</c> command) into
/// <c>&lt;cache root&gt;/&lt;game&gt;/</c>: <c>manifest.json</c> plus one <c>&lt;region&gt;.bin</c> file per region
/// (contract: <c>docs/plan/reference/capture-format.md</c> §4). Sizes are always checked, CRC-32 when the manifest gives one.
/// </summary>
/// <remarks>
/// Regions used: <c>sprites</c> (required), <c>fixed</c> (optional: games without S-ROM), <c>fixedbios</c> (required).
/// The <c>zoomy</c> region is ignored: the L0 table is computed (<see cref="ZoomRom.Default"/>).
/// </remarks>
public sealed class RegionCacheRomSource : RomSourceBase
{
    /// <summary>Name of the manifest file in a game folder.</summary>
    public const string ManifestFileName = "manifest.json";

    public const string SpritesRegion = "sprites";
    public const string FixedRegion = "fixed";
    public const string FixedBiosRegion = "fixedbios";

    private const int ReadChunk = 4 << 20;

    /// <param name="cacheRoot">Root of the cache (<c>&lt;app data&gt;/roms</c>), containing one folder per game.</param>
    public RegionCacheRomSource(string cacheRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheRoot);
        CacheRoot = cacheRoot;
    }

    public override string Name => "cache";

    /// <summary>Root of the cache, containing one folder per game.</summary>
    public string CacheRoot { get; }

    /// <summary>Folder of a game in the cache: <c>&lt;cache root&gt;/&lt;game&gt;</c> (game code in lower case).</summary>
    public string GetGameDirectory(string gameCode) =>
        Path.Combine(CacheRoot, NormalizeGameCode(gameCode) ?? throw new ArgumentException($"Invalid game code '{gameCode}'.", nameof(gameCode)));

    /// <summary>True when the cache has a manifest for this game (cheap check, the content is not validated).</summary>
    public bool Contains(string gameCode) =>
        NormalizeGameCode(gameCode) is { } code && File.Exists(Path.Combine(CacheRoot, code, ManifestFileName));

    protected override RomSet Load(string gameCode, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(CacheRoot, gameCode);
        var manifestPath = Path.Combine(directory, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            throw new RomLoadException($"no cached ROM regions for '{gameCode}' ({manifestPath} not found).");
        }

        var manifest = RomCacheManifest.Read(manifestPath);
        if (!string.Equals(manifest.Game, gameCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new RomLoadException($"{manifestPath} describes game '{manifest.Game}', not '{gameCode}'.");
        }

        var sprites = manifest.Get(SpritesRegion)
            ?? throw new RomLoadException($"{manifestPath} has no '{SpritesRegion}' region.");
        var biosFix = manifest.Get(FixedBiosRegion)
            ?? throw new RomLoadException($"{manifestPath} has no '{FixedBiosRegion}' region.");
        var gameFix = manifest.Get(FixedRegion);

        // Progress is proportional to the bytes read; decoding the sprites is fast (≈ 40 ms for 48 MiB).
        var total = sprites.Size + biosFix.Size + (gameFix?.Size ?? 0);
        var done = 0L;
        var spriteData = ReadRegion(directory, sprites, total, ref done, progress, cancellationToken);
        var gameFixData = gameFix is null ? null : ReadRegion(directory, gameFix, total, ref done, progress, cancellationToken);
        var biosFixData = ReadRegion(directory, biosFix, total, ref done, progress, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return new RomSet(
            gameCode,
            SpriteTileSet.FromMameRegion(spriteData),
            gameFixData is null ? FixTileSet.Empty : FixTileSet.FromRom(gameFixData),
            FixTileSet.FromRom(biosFixData),
            ZoomRom.Default)
        {
            Origin = $"cache {directory}",
        };
    }

    private static byte[] ReadRegion(
        string directory,
        RomCacheRegion region,
        long total,
        ref long done,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, region.File);
        if (!File.Exists(path))
        {
            throw new RomLoadException($"region '{region.Name}' file not found: {path}.");
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
        if (stream.Length != region.Size)
        {
            throw new RomLoadException(
                $"region '{region.Name}': {path} has {stream.Length} bytes, the manifest says {region.Size}.");
        }

        var data = GC.AllocateUninitializedArray<byte>(checked((int)region.Size));
        var offset = 0;
        while (offset < data.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(data, offset, Math.Min(ReadChunk, data.Length - offset));
            if (read == 0)
            {
                throw new RomLoadException($"region '{region.Name}': {path} is truncated.");
            }

            offset += read;
            done += read;
            progress?.Report(total == 0 ? 1.0 : 0.95 * done / total);
        }

        if (region.Crc32 is { } expected)
        {
            var actual = Crc32.Compute(data);
            if (actual != expected)
            {
                throw new RomLoadException(
                    $"region '{region.Name}': CRC-32 of {path} is {actual:x8}, the manifest says {expected:x8}.");
            }
        }

        return data;
    }
}

/// <summary>One region entry of a cache manifest.</summary>
/// <param name="Name">Region key (last component of the MAME tag, e.g. <c>sprites</c>).</param>
/// <param name="Tag">Full MAME tag (e.g. <c>:cslot1:sprites</c>), informative.</param>
/// <param name="Size">Size in bytes.</param>
/// <param name="File">File name in the game folder (default <c>&lt;name&gt;.bin</c>).</param>
/// <param name="Crc32">Optional CRC-32 of the file.</param>
internal sealed record RomCacheRegion(string Name, string? Tag, long Size, string File, uint? Crc32);

/// <summary>Parsed <c>manifest.json</c> of a cached game (unknown properties are ignored).</summary>
internal sealed class RomCacheManifest
{
    private readonly Dictionary<string, RomCacheRegion> _regions;

    private RomCacheManifest(string game, string? mameVersion, Dictionary<string, RomCacheRegion> regions)
    {
        Game = game;
        MameVersion = mameVersion;
        _regions = regions;
    }

    public string Game { get; }

    public string? MameVersion { get; }

    public RomCacheRegion? Get(string name) => _regions.GetValueOrDefault(name);

    public static RomCacheManifest Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            using var document = JsonDocument.Parse(stream);
            return Parse(document.RootElement, path);
        }
        catch (JsonException ex)
        {
            throw new RomLoadException($"{path} is not valid JSON: {ex.Message}", ex);
        }
    }

    internal static RomCacheManifest Parse(JsonElement root, string path)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new RomLoadException($"{path}: the manifest must be a JSON object.");
        }

        var game = root.TryGetProperty("game", out var g) && g.ValueKind == JsonValueKind.String ? g.GetString() : null;
        if (string.IsNullOrWhiteSpace(game))
        {
            throw new RomLoadException($"{path}: missing 'game'.");
        }

        var mameVersion = root.TryGetProperty("mameVersion", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        if (!root.TryGetProperty("regions", out var regions) || regions.ValueKind != JsonValueKind.Object)
        {
            throw new RomLoadException($"{path}: missing 'regions' object.");
        }

        var result = new Dictionary<string, RomCacheRegion>(StringComparer.Ordinal);
        foreach (var property in regions.EnumerateObject())
        {
            result[property.Name] = ParseRegion(property.Name, property.Value, path);
        }

        return new RomCacheManifest(game, mameVersion, result);
    }

    private static RomCacheRegion ParseRegion(string name, JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new RomLoadException($"{path}: region '{name}' must be an object.");
        }

        if (!element.TryGetProperty("size", out var sizeElement)
            || sizeElement.ValueKind != JsonValueKind.Number
            || !sizeElement.TryGetInt64(out var size)
            || size < 0
            || size > Array.MaxLength)
        {
            throw new RomLoadException($"{path}: region '{name}' has no valid 'size'.");
        }

        var tag = element.TryGetProperty("tag", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;

        var file = name + ".bin";
        if (element.TryGetProperty("file", out var f) && f.ValueKind == JsonValueKind.String)
        {
            file = f.GetString()!;
            if (file.Length == 0 || file != Path.GetFileName(file) || file is "." or "..")
            {
                throw new RomLoadException($"{path}: region '{name}' has an invalid 'file' ({file}); a plain file name is expected.");
            }
        }

        uint? crc = null;
        if (element.TryGetProperty("crc32", out var c) && c.ValueKind != JsonValueKind.Null)
        {
            if (c.ValueKind != JsonValueKind.String
                || !uint.TryParse(c.GetString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            {
                throw new RomLoadException($"{path}: region '{name}' has an invalid 'crc32' (8 hexadecimal digits expected).");
            }

            crc = value;
        }

        return new RomCacheRegion(name, tag, size, file, crc);
    }
}
