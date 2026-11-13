using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Golden;

/// <summary>
/// The golden capture corpus of <c>tests/data/captures</c> (docs/plan/reference/golden-corpus.md): the scene list
/// (<c>scenes.json</c>), the <c>.nscap</c> files (MAME video state + SNAP) and the ROM file lists of the games
/// (<c>layouts/&lt;game&gt;.json</c>, from <c>mame -listxml</c>: names, sizes, offsets and CRCs, no ROM content).
/// </summary>
internal static class GoldenCorpus
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly Lazy<IReadOnlyList<GoldenScene>> LazyScenes = new(LoadScenes);
    private static readonly Lock RomLock = new();
    private static RomSetProvider? _provider;

    /// <summary><c>tests/data/captures</c>, found above the test binaries, or null.</summary>
    public static string? Directory { get; } = FindDirectory();

    public static IReadOnlyList<GoldenScene> Scenes => LazyScenes.Value;

    public static string CapturePath(GoldenScene scene) => Path.Combine(Directory!, scene.Id + ".nscap");

    /// <summary>
    /// The ROMs of a game: the region cache of <c>NSW_ROM_CACHE_DIR</c> when set (a cache root as written by the
    /// plugin's <c>dumpRoms</c>), then the zips of <c>NSW_ROMS_DIR</c> with the committed layout. One game is kept
    /// in memory at a time (the theory rows are sorted by game).
    /// </summary>
    public static bool TryGetRoms(string game, [NotNullWhen(true)] out RomSet? roms, out string? error)
    {
        lock (RomLock)
        {
            if (_provider is null)
            {
                var sources = new List<IRomSource>();
                var cache = Environment.GetEnvironmentVariable("NSW_ROM_CACHE_DIR");
                if (!string.IsNullOrWhiteSpace(cache) && System.IO.Directory.Exists(cache))
                {
                    sources.Add(new RegionCacheRomSource(cache));
                }

                sources.Add(new ZipRomSource(TestEnvironment.RomsDir!, new LayoutFiles(Path.Combine(Directory!, "layouts"))));
                _provider = new RomSetProvider(sources);
            }

            return _provider.TryGet(game, out roms, out error);
        }
    }

    private static string? FindDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "data", "captures");
            if (File.Exists(Path.Combine(candidate, "scenes.json")))
            {
                return candidate;
            }
        }

        return null;
    }

    private static IReadOnlyList<GoldenScene> LoadScenes()
    {
        if (Directory is null)
        {
            return [];
        }

        var scenes = JsonSerializer.Deserialize<List<GoldenScene>>(File.ReadAllText(Path.Combine(Directory, "scenes.json")), Json) ?? [];
        return [.. scenes.OrderBy(s => s.Game, StringComparer.Ordinal).ThenBy(s => s.Id, StringComparer.Ordinal)];
    }

    /// <summary><see cref="IGameRomLayoutProvider"/> reading <c>layouts/&lt;game&gt;.json</c> (written by capture.ps1).</summary>
    private sealed class LayoutFiles(string directory) : IGameRomLayoutProvider
    {
        public bool TryGetLayout(string gameCode, [NotNullWhen(true)] out GameRomLayout? layout, out string? error)
        {
            var path = Path.Combine(directory, gameCode + ".json");
            if (!File.Exists(path))
            {
                (layout, error) = (null, $"{path} not found (run tests/data/captures/tools/capture.ps1).");
                return false;
            }

            var file = JsonSerializer.Deserialize<LayoutFile>(File.ReadAllText(path), Json)!;
            var roms = file.Roms.Select(r => new RomFileInfo(r.Name, r.Region, r.Offset, r.Size, uint.Parse(r.Crc, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            layout = new GameRomLayout(file.Game, file.CloneOf, file.Bios, [.. roms]);
            error = null;
            return true;
        }
    }

    private sealed record LayoutFile(string Game, string? CloneOf, string? Bios, List<LayoutRom> Roms);

    private sealed record LayoutRom(string Name, string Region, long Offset, long Size, string Crc);
}

/// <summary>One scene of <c>scenes.json</c>.</summary>
/// <param name="Id">File name of the capture without <c>.nscap</c>.</param>
/// <param name="Game">MAME short name.</param>
/// <param name="Frame">Screen frame number of the capture (emulated, from the machine start).</param>
/// <param name="Inputs">Inputs pressed before the capture (<c>frame:field:frames;...</c>), or empty.</param>
/// <param name="Covers">What the scene tests.</param>
/// <param name="Skip">Known mismatch with MAME (reason, pointing to the T09 sheet), or null.</param>
internal sealed record GoldenScene(
    string Id,
    string Game,
    long Frame,
    string? Inputs,
    string? Covers,
    [property: JsonPropertyName("skip")] string? Skip);
