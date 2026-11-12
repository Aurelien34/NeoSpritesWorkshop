using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Mame;

/// <summary>
/// The Neo-Geo games known to a MAME executable (from <c>-listxml</c>), with the presence of their ROM set in the
/// <c>rompath</c> folders. <c>-listxml</c> is slow (≈ 300 MB of XML, 3 s or more): the parsed list is cached on disk,
/// indexed by the MAME version and the executable. Also the <see cref="IGameRomLayoutProvider"/> of
/// <see cref="ZipRomSource"/> (T04), from the <c>&lt;rom region= offset= size= crc=&gt;</c> entries.
/// </summary>
public sealed class GameCatalog : IGameRomLayoutProvider
{
    /// <summary>Format of the cache file; a different value forces a new <c>-listxml</c>.</summary>
    public const int CacheFormatVersion = 1;

    /// <summary>Device of the Neo-Geo sprite generator in <c>-listxml</c> (the plugin needs <c>:spritegen</c>).</summary>
    public const string SpriteGeneratorDevice = "neosprite_opt";

    private static readonly string[] UsedRegions = ["sprites", "fixed", "fixedbios"];
    private static readonly string[] RomSetExtensions = [".zip", ".7z"];
    private static readonly TimeSpan ListXmlTimeout = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly object _lock = new();
    private Dictionary<string, NeoGeoGame> _byName = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<GameCatalogEntry> _entries = [];

    /// <summary>Creates a catalogue.</summary>
    /// <param name="installation">MAME executable that is asked <c>-listxml</c>.</param>
    /// <param name="cacheDirectory">Folder of the cache file (application data); created when needed.</param>
    /// <param name="romPaths">Folders searched for ROM sets; null = <c>rompath</c> of <c>mame.ini</c>.</param>
    public GameCatalog(MameInstallation installation, string cacheDirectory, IEnumerable<string>? romPaths = null)
    {
        Installation = installation;
        CacheDirectory = Path.GetFullPath(cacheDirectory);
        RomPaths = romPaths?.ToList() ?? installation.ReadConfiguration().RomPaths;
    }

    /// <summary>MAME executable.</summary>
    public MameInstallation Installation { get; }

    /// <summary>Folder of the cache file.</summary>
    public string CacheDirectory { get; }

    /// <summary>Folders searched for ROM sets, in order.</summary>
    public IReadOnlyList<string> RomPaths { get; }

    /// <summary>True once <see cref="LoadAsync"/> has succeeded (or <see cref="Load(IEnumerable{NeoGeoGame})"/> was called).</summary>
    public bool IsLoaded { get; private set; }

    /// <summary>True when the last load came from the cache file rather than from <c>-listxml</c>.</summary>
    public bool LoadedFromCache { get; private set; }

    /// <summary>All Neo-Geo machines (BIOS sets included), sorted by name.</summary>
    public IReadOnlyList<GameCatalogEntry> Entries
    {
        get
        {
            lock (_lock)
            {
                return _entries;
            }
        }
    }

    /// <summary>Playable games: not a BIOS, runnable, ROM set present.</summary>
    public IReadOnlyList<GameCatalogEntry> AvailableGames =>
        Entries.Where(e => e.HasRom && !e.Game.IsBios && e.Game.IsRunnable).ToList();

    /// <summary>Path of the cache file for this executable and version.</summary>
    public string GetCacheFilePath(string mameVersion)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            OperatingSystem.IsLinux() ? Installation.ExecutablePath : Installation.ExecutablePath.ToUpperInvariant())))[..8];
        var version = string.Concat(mameVersion.Select(c => char.IsAsciiLetterOrDigit(c) || c == '.' ? c : '_'));
        return Path.Combine(CacheDirectory, $"listxml-{version}-{hash}.json");
    }

    /// <summary>
    /// Loads the catalogue: from the cache file when it matches the MAME version and executable (size and date),
    /// otherwise by running <c>-listxml</c> (then the cache is written). Also refreshes the ROM presence.
    /// </summary>
    public async Task LoadAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        var version = await Installation.GetVersionAsync(ct).ConfigureAwait(false);
        var cacheFile = GetCacheFilePath(version);
        var fingerprint = Fingerprint.Of(Installation.ExecutablePath);
        if (!forceRefresh && TryReadCache(cacheFile, version, fingerprint) is { } cached)
        {
            Load(cached);
            LoadedFromCache = true;
            return;
        }

        IReadOnlyList<NeoGeoGame> games = [];
        await MameProcess.RunAsync(Installation, ["-listxml"], ListXmlTimeout,
            stream => Task.Run(() => games = ParseListXml(stream, ct), ct), ct).ConfigureAwait(false);
        WriteCache(cacheFile, new CacheFile(CacheFormatVersion, version, fingerprint, games));
        Load(games);
        LoadedFromCache = false;
    }

    /// <summary>Loads the catalogue from a list of games (tests, other sources) and refreshes the ROM presence.</summary>
    public void Load(IEnumerable<NeoGeoGame> games)
    {
        var byName = new Dictionary<string, NeoGeoGame>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            byName[game.Name] = game;
        }

        lock (_lock)
        {
            _byName = byName;
            IsLoaded = true;
        }

        RefreshRomPresence();
    }

    /// <summary>Searches the ROM sets again (after the user added or removed zips).</summary>
    public void RefreshRomPresence()
    {
        Dictionary<string, NeoGeoGame> byName;
        lock (_lock)
        {
            byName = _byName;
        }

        var entries = byName.Values.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new GameCatalogEntry(g, FindRomSet(g.Name))).ToList();
        lock (_lock)
        {
            _entries = entries;
        }
    }

    /// <summary>Finds a game by its short name (case ignored).</summary>
    public bool TryGetGame(string name, [NotNullWhen(true)] out NeoGeoGame? game)
    {
        lock (_lock)
        {
            return _byName.TryGetValue(name, out game);
        }
    }

    /// <summary>Finds a game entry (with its ROM presence) by its short name.</summary>
    public GameCatalogEntry? Find(string name) =>
        Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Zip, 7z or folder of a ROM set in <see cref="RomPaths"/>, or null.</summary>
    public string? FindRomSet(string name)
    {
        foreach (var dir in RomPaths)
        {
            foreach (var extension in RomSetExtensions)
            {
                var file = Path.Combine(dir, name + extension);
                if (File.Exists(file))
                {
                    return file;
                }
            }

            var folder = Path.Combine(dir, name);
            if (Directory.Exists(folder))
            {
                return folder;
            }
        }

        return null;
    }

    /// <summary>First <see cref="RomPaths"/> entry that contains the zip of the game, else the first entry (for <see cref="ZipRomSource"/>).</summary>
    public string? FindRomDirectory(string name) =>
        RomPaths.FirstOrDefault(d => File.Exists(Path.Combine(d, name + ".zip"))) ?? RomPaths.FirstOrDefault();

    /// <inheritdoc/>
    public bool TryGetLayout(string gameCode, [NotNullWhen(true)] out GameRomLayout? layout, out string? error)
    {
        layout = null;
        if (!IsLoaded)
        {
            error = "The MAME game list is not loaded.";
            return false;
        }

        if (!TryGetGame(gameCode, out var game))
        {
            error = $"Game '{gameCode}' is not a Neo-Geo game known to MAME {Installation.Version}.";
            return false;
        }

        // BIOS: romof of the top parent (neogeo)
        var top = game;
        for (var depth = 0; depth < 8 && top.CloneOf is { } parent && TryGetGame(parent, out var p); depth++)
        {
            top = p;
        }

        var bios = top.RomOf is { } romOf && !string.Equals(romOf, top.Name, StringComparison.OrdinalIgnoreCase) ? romOf : null;
        layout = new GameRomLayout(game.Name, game.CloneOf, bios, game.Roms);
        error = null;
        return true;
    }

    /// <summary>
    /// Parses the output of <c>-listxml</c> and keeps the machines that have the Neo-Geo sprite generator
    /// (<see cref="SpriteGeneratorDevice"/>), devices excluded. Only the ROMs of the regions <c>sprites</c>,
    /// <c>fixed</c> and <c>fixedbios</c> are kept.
    /// </summary>
    public static IReadOnlyList<NeoGeoGame> ParseListXml(Stream xml, CancellationToken ct = default)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            IgnoreWhitespace = true,
            IgnoreComments = true,
            XmlResolver = null,
        };
        var games = new List<NeoGeoGame>();
        using var reader = XmlReader.Create(xml, settings);
        while (reader.ReadToFollowing("machine"))
        {
            ct.ThrowIfCancellationRequested();
            if (ParseMachine(reader) is { } game)
            {
                games.Add(game);
            }
        }

        return games;
    }

    private static NeoGeoGame? ParseMachine(XmlReader reader)
    {
        var name = reader.GetAttribute("name");
        if (string.IsNullOrEmpty(name) || reader.GetAttribute("isdevice") == "yes")
        {
            reader.Skip();
            return null;
        }

        string? description = null, year = null, manufacturer = null;
        var roms = new List<RomFileInfo>();
        var hasSpriteGenerator = false;
        var game = new NeoGeoGame(name, name)
        {
            CloneOf = Empty(reader.GetAttribute("cloneof")),
            RomOf = Empty(reader.GetAttribute("romof")),
            SourceFile = Empty(reader.GetAttribute("sourcefile")),
            IsBios = reader.GetAttribute("isbios") == "yes",
            IsRunnable = reader.GetAttribute("runnable") != "no",
        };

        if (reader.IsEmptyElement)
        {
            return null;
        }

        using (var machine = reader.ReadSubtree())
        {
            machine.Read(); // <machine>
            machine.Read(); // first child
            while (!machine.EOF)
            {
                if (machine.NodeType != XmlNodeType.Element || machine.Depth != 1)
                {
                    machine.Read();
                    continue;
                }

                // each case leaves the reader on the next sibling
                switch (machine.Name)
                {
                    case "description":
                        description = machine.ReadElementContentAsString();
                        break;
                    case "year":
                        year = machine.ReadElementContentAsString();
                        break;
                    case "manufacturer":
                        manufacturer = machine.ReadElementContentAsString();
                        break;
                    case "rom":
                        if (ParseRom(machine) is { } rom)
                        {
                            roms.Add(rom);
                        }

                        machine.Skip();
                        break;
                    case "device_ref":
                        hasSpriteGenerator |= machine.GetAttribute("name") == SpriteGeneratorDevice;
                        machine.Skip();
                        break;
                    default:
                        machine.Skip();
                        break;
                }
            }
        }

        return hasSpriteGenerator
            ? game with { Description = description ?? name, Year = Empty(year), Manufacturer = Empty(manufacturer), Roms = roms }
            : null;
    }

    private static RomFileInfo? ParseRom(XmlReader rom)
    {
        var region = rom.GetAttribute("region");
        var romName = rom.GetAttribute("name");
        if (region is null || romName is null || !UsedRegions.Contains(region[(region.LastIndexOf(':') + 1)..])
            || !long.TryParse(rom.GetAttribute("size"), NumberStyles.None, CultureInfo.InvariantCulture, out var size))
        {
            return null;
        }

        var offset = long.TryParse(rom.GetAttribute("offset"), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var o) ? o : 0;
        uint? crc = rom.GetAttribute("status") != "nodump"
            && uint.TryParse(rom.GetAttribute("crc"), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var c) ? c : null;
        return new RomFileInfo(romName, region, offset, size, crc);
    }

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static IReadOnlyList<NeoGeoGame>? TryReadCache(string path, string version, Fingerprint fingerprint)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var cache = JsonSerializer.Deserialize<CacheFile>(File.ReadAllBytes(path), JsonOptions);
            return cache is { FormatVersion: CacheFormatVersion } && cache.MameVersion == version && cache.Executable == fingerprint
                ? cache.Games
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return null; // unreadable cache: run -listxml again
        }
    }

    private static void WriteCache(string path, CacheFile cache)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(cache, JsonOptions));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the cache is an optimisation only
        }
    }

    /// <summary>Size and date of the executable, stored in the cache: a rebuilt MAME of the same version is listed again.</summary>
    internal sealed record Fingerprint(long Size, DateTime LastWriteUtc)
    {
        public static Fingerprint Of(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? new Fingerprint(info.Length, info.LastWriteTimeUtc) : new Fingerprint(-1, default);
        }
    }

    internal sealed record CacheFile(int FormatVersion, string MameVersion, Fingerprint Executable, IReadOnlyList<NeoGeoGame> Games);
}
