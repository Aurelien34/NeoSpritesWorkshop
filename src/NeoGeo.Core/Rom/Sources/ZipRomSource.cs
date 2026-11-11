using System.Globalization;
using System.IO.Compression;
using System.Text;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Rom.Sources;

/// <summary>
/// Fallback source: rebuilds the MAME regions <c>sprites</c>, <c>fixed</c> and <c>fixedbios</c> from the zips of the
/// MAME <c>roms</c> folder, using the layout given by an <see cref="IGameRomLayoutProvider"/> (<c>-listxml</c>).
/// </summary>
/// <remarks>
/// <para>Files are searched in the zip of the game, then of its parent, then of the BIOS (<c>neogeo.zip</c>), matched
/// by CRC-32 and size first (names in the zips may differ from MAME's), then by name. Their CRC-32 is checked.</para>
/// <para>Sprite files are placed as <c>ROM_LOAD16_BYTE</c> at their <c>-listxml</c> offset (file byte <c>i</c> → region
/// byte <c>offset + 2i</c>), except for the layouts of <see cref="RomLoadOverrides"/> (<c>ROM_CONTINUE</c>,
/// <c>ROM_LOAD32_BYTE</c>). Fix files are copied linearly. Limited to standard cartridges: encrypted games (D4) or
/// cartridges whose fix layer is built by code (<c>ROM_FILL</c>) are not supported.</para>
/// <para>The L0 table is not read: <see cref="ZoomRom.Default"/> is used.</para>
/// </remarks>
public sealed class ZipRomSource : RomSourceBase
{
    /// <summary>Largest region rebuilt (the sprite tile number has 20 bits: 2^20 tiles of 128 bytes).</summary>
    public const long MaxRegionSize = 1L << 27;

    private readonly IGameRomLayoutProvider _layouts;
    private readonly Func<string, RomFileInfo, RomLoadOverride?> _findSpriteOverride;

    /// <param name="romsDirectory">MAME <c>roms</c> folder (one zip per game, <c>neogeo.zip</c> for the BIOS).</param>
    /// <param name="layouts">Provides the ROM files of a game (<c>-listxml</c>).</param>
    public ZipRomSource(string romsDirectory, IGameRomLayoutProvider layouts)
        : this(romsDirectory, layouts, RomLoadOverrides.FindSprite)
    {
    }

    /// <summary>Test constructor: replaces the table of sprite layout overrides.</summary>
    internal ZipRomSource(string romsDirectory, IGameRomLayoutProvider layouts, Func<string, RomFileInfo, RomLoadOverride?> findSpriteOverride)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(romsDirectory);
        ArgumentNullException.ThrowIfNull(layouts);
        RomsDirectory = romsDirectory;
        _layouts = layouts;
        _findSpriteOverride = findSpriteOverride;
    }

    public override string Name => "zip";

    /// <summary>MAME <c>roms</c> folder.</summary>
    public string RomsDirectory { get; }

    protected override RomSet Load(string gameCode, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        if (!_layouts.TryGetLayout(gameCode, out var layout, out var layoutError))
        {
            throw new RomLoadException($"no ROM description for '{gameCode}': {layoutError}");
        }

        var sprites = new List<RomFileInfo>();
        var fixes = new List<RomFileInfo>();
        var biosFixes = new List<RomFileInfo>();
        foreach (var rom in layout.Roms)
        {
            if (rom.Crc32 is null && rom.Size > 0)
            {
                continue; // NO_DUMP: MAME leaves the area empty.
            }

            switch (rom.RegionName)
            {
                case RegionCacheRomSource.SpritesRegion: sprites.Add(rom); break;
                case RegionCacheRomSource.FixedRegion: fixes.Add(rom); break;
                case RegionCacheRomSource.FixedBiosRegion: biosFixes.Add(rom); break;
            }
        }

        if (sprites.Count == 0)
        {
            throw new RomLoadException($"the description of '{gameCode}' has no sprite ROM (region 'sprites').");
        }

        if (biosFixes.Count == 0)
        {
            throw new RomLoadException($"the description of '{gameCode}' has no BIOS fix ROM (region 'fixedbios', sfix.sfix).");
        }

        using var zips = new ZipSet(RomsDirectory, layout.ZipSearchOrder);
        var total = Sum(sprites) + Sum(fixes) + Sum(biosFixes);
        var progressState = new ProgressState(progress, total);

        var spriteRegion = BuildRegion(zips, layout.GameCode, sprites, 2, progressState, cancellationToken);
        var fixRegion = fixes.Count == 0 ? null : BuildRegion(zips, layout.GameCode, fixes, 1, progressState, cancellationToken);
        var biosFixRegion = BuildRegion(zips, layout.GameCode, biosFixes, 1, progressState, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return new RomSet(
            gameCode,
            SpriteTileSet.FromMameRegion(spriteRegion),
            fixRegion is null ? FixTileSet.Empty : FixTileSet.FromRom(fixRegion),
            FixTileSet.FromRom(biosFixRegion),
            ZoomRom.Default)
        {
            Origin = $"zip {string.Join(", ", zips.FoundPaths)}",
        };
    }

    private static long Sum(List<RomFileInfo> roms)
    {
        var sum = 0L;
        foreach (var rom in roms)
        {
            sum += rom.Size;
        }

        return sum;
    }

    /// <summary>Rebuilds one region from its files. <paramref name="step"/>: 2 for sprites (<c>ROM_LOAD16_BYTE</c>), 1 for fix ROMs.</summary>
    private byte[] BuildRegion(
        ZipSet zips,
        string gameCode,
        List<RomFileInfo> roms,
        int step,
        ProgressState progress,
        CancellationToken cancellationToken)
    {
        var placements = new (RomFileInfo Rom, int Step, RomChunk[] Chunks)[roms.Count];
        var size = 0L;
        for (var i = 0; i < roms.Count; i++)
        {
            var rom = roms[i];
            var o = step == 2 ? _findSpriteOverride(gameCode, rom) : null;
            var placement = o is null ? (rom, step, new[] { new RomChunk(rom.Offset, rom.Size) }) : (rom, o.Step, o.Chunks);
            var fileBytes = 0L;
            foreach (var chunk in placement.Item3)
            {
                if (chunk.RegionOffset < 0 || chunk.Length < 0)
                {
                    throw new RomLoadException($"{rom.Name}: invalid offset or size in the ROM description.");
                }

                fileBytes += chunk.Length;
                if (chunk.Length > 0)
                {
                    size = Math.Max(size, chunk.RegionOffset + ((chunk.Length - 1) * placement.Item2) + 1);
                }
            }

            if (fileBytes != rom.Size)
            {
                throw new RomLoadException(
                    $"{rom.Name}: the load description covers {fileBytes} bytes, the file has {rom.Size}.");
            }

            placements[i] = placement;
        }

        if (size > MaxRegionSize)
        {
            throw new RomLoadException($"region '{roms[0].RegionName}' would be {size} bytes (more than {MaxRegionSize}).");
        }

        var region = new byte[size];
        foreach (var (rom, romStep, chunks) in placements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = zips.Read(rom);
            progress.Add(data.Length);
            var fileOffset = 0;
            foreach (var chunk in chunks)
            {
                Place(data.AsSpan(fileOffset, (int)chunk.Length), region.AsSpan(), chunk.RegionOffset, romStep);
                fileOffset += (int)chunk.Length;
            }
        }

        return region;
    }

    private static void Place(ReadOnlySpan<byte> source, Span<byte> region, long regionOffset, int step)
    {
        if (step == 1)
        {
            source.CopyTo(region[(int)regionOffset..]);
            return;
        }

        var target = region[(int)regionOffset..];
        for (int i = 0, j = 0; i < source.Length; i++, j += step)
        {
            target[j] = source[i];
        }
    }

    private sealed class ProgressState(IProgress<double>? progress, long total)
    {
        private long _done;

        public void Add(long bytes)
        {
            _done += bytes;
            progress?.Report(total == 0 ? 1.0 : 0.95 * _done / total);
        }
    }

    /// <summary>The zips of a game, its parent and the BIOS, opened on demand.</summary>
    private sealed class ZipSet(string directory, IReadOnlyList<string> names) : IDisposable
    {
        private readonly ZipArchive?[] _archives = new ZipArchive?[names.Count];
        private readonly bool[] _opened = new bool[names.Count];

        public IEnumerable<string> FoundPaths
        {
            get
            {
                for (var i = 0; i < names.Count; i++)
                {
                    if (_archives[i] is not null)
                    {
                        yield return PathOf(i);
                    }
                }
            }
        }

        public byte[] Read(RomFileInfo rom)
        {
            var entry = Find(rom) ?? throw new RomLoadException(DescribeMissing(rom));
            if (entry.Length != rom.Size)
            {
                throw new RomLoadException(
                    $"{rom.Name}: {entry.FullName} in {ArchivePathOf(entry)} has {entry.Length} bytes, {rom.Size} expected.");
            }

            var data = GC.AllocateUninitializedArray<byte>(checked((int)rom.Size));
            using (var stream = entry.Open())
            {
                stream.ReadExactly(data);
            }

            if (rom.Crc32 is { } expected && Crc32.Compute(data) is var actual && actual != expected)
            {
                throw new RomLoadException(
                    $"{rom.Name}: bad CRC-32 for {entry.FullName} in {ArchivePathOf(entry)} ({actual:x8}, {expected:x8} expected).");
            }

            return data;
        }

        private string ArchivePathOf(ZipArchiveEntry entry)
        {
            for (var i = 0; i < names.Count; i++)
            {
                if (ReferenceEquals(_archives[i], entry.Archive))
                {
                    return PathOf(i);
                }
            }

            return "?";
        }

        public void Dispose()
        {
            foreach (var archive in _archives)
            {
                archive?.Dispose();
            }
        }

        private ZipArchiveEntry? Find(RomFileInfo rom)
        {
            // CRC-32 and size first (names in the zips may differ from MAME's), then the name.
            if (rom.Crc32 is { } crc)
            {
                for (var i = 0; i < names.Count; i++)
                {
                    if (Open(i) is not { } archive)
                    {
                        continue;
                    }

                    foreach (var entry in archive.Entries)
                    {
                        if (entry.Crc32 == crc && entry.Length == rom.Size)
                        {
                            return entry;
                        }
                    }
                }
            }

            for (var i = 0; i < names.Count; i++)
            {
                if (Open(i) is not { } archive)
                {
                    continue;
                }

                foreach (var entry in archive.Entries)
                {
                    if (string.Equals(entry.Name, rom.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry;
                    }
                }
            }

            return null;
        }

        private ZipArchive? Open(int index)
        {
            if (!_opened[index])
            {
                _opened[index] = true;
                var path = PathOf(index);
                if (File.Exists(path))
                {
                    try
                    {
                        _archives[index] = ZipFile.OpenRead(path);
                    }
                    catch (InvalidDataException ex)
                    {
                        throw new RomLoadException($"{path} is not a valid zip: {ex.Message}", ex);
                    }
                }
            }

            return _archives[index];
        }

        private string PathOf(int index) => Path.Combine(directory, names[index] + ".zip");

        private string DescribeMissing(RomFileInfo rom)
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"file '{rom.Name}'");
            if (rom.Crc32 is { } crc)
            {
                text.Append(CultureInfo.InvariantCulture, $" (CRC {crc:x8}, {rom.Size} bytes, region '{rom.Region}')");
            }

            text.Append(" not found in ");
            var searched = new List<string>();
            var missing = new List<string>();
            for (var i = 0; i < names.Count; i++)
            {
                (_archives[i] is null ? missing : searched).Add(names[i] + ".zip");
            }

            text.Append(searched.Count == 0 ? "any zip" : string.Join(", ", searched));
            if (missing.Count > 0)
            {
                text.Append(CultureInfo.InvariantCulture, $" (not found in {directory}: {string.Join(", ", missing)})");
            }

            text.Append('.');
            return text.ToString();
        }
    }
}
