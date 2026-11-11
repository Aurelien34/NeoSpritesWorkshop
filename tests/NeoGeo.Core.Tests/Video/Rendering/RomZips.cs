using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using NeoGeo.Core.Rom;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>
/// Reads real ROMs from the zips of <c>NSW_ROMS_DIR</c> for the <c>RequiresRoms</c> tests (never committed).
/// Only standard cartridges: C-ROMs are plain <c>ROM_LOAD16_BYTE</c> pairs, the S-ROM is a single file.
/// </summary>
internal static partial class RomZips
{
    /// <summary>The ROMs of a game and of the BIOS, or null when a zip or a file is missing.</summary>
    public static RealRoms? Load(string game)
    {
        var pairs = ReadCRomPairs(game);
        var fix = ReadFirst(game, FixRomName());
        var sfix = ReadEntry("neogeo", "sfix.sfix");
        var lo = ReadEntry("neogeo", "000-lo.lo");
        if (pairs is null || pairs.Length == 0 || fix is null || sfix is null || lo is null)
        {
            return null;
        }

        return new RealRoms(SpriteTileSet.FromCRomPairs(pairs), fix, sfix, ZoomRom.FromRom(lo));
    }

    public static byte[]? ReadEntry(string game, string name)
    {
        var path = Path.Combine(TestEnvironment.RomsDir!, game + ".zip");
        if (!File.Exists(path))
        {
            return null;
        }

        using var zip = ZipFile.OpenRead(path);
        var entry = zip.GetEntry(name);
        return entry is null ? null : ReadAll(entry);
    }

    private static byte[]? ReadFirst(string game, Regex name)
    {
        var path = Path.Combine(TestEnvironment.RomsDir!, game + ".zip");
        if (!File.Exists(path))
        {
            return null;
        }

        using var zip = ZipFile.OpenRead(path);
        foreach (var entry in zip.Entries)
        {
            if (name.IsMatch(entry.Name))
            {
                return ReadAll(entry);
            }
        }

        return null;
    }

    private static (byte[] odd, byte[] even)[]? ReadCRomPairs(string game)
    {
        var path = Path.Combine(TestEnvironment.RomsDir!, game + ".zip");
        if (!File.Exists(path))
        {
            return null;
        }

        using var zip = ZipFile.OpenRead(path);
        var roms = new SortedDictionary<int, byte[]>();
        foreach (var entry in zip.Entries)
        {
            var match = CRomName().Match(entry.Name);
            if (match.Success)
            {
                var number = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                roms[int.Parse(number, CultureInfo.InvariantCulture)] = ReadAll(entry);
            }
        }

        var pairs = new (byte[] odd, byte[] even)[roms.Count / 2];
        for (var i = 0; i < pairs.Length; i++)
        {
            if (!roms.TryGetValue((2 * i) + 1, out var odd) || !roms.TryGetValue((2 * i) + 2, out var even))
            {
                return null;
            }

            pairs[i] = (odd, even);
        }

        return pairs;
    }

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        var data = new byte[entry.Length];
        using var stream = entry.Open();
        stream.ReadExactly(data);
        return data;
    }

    // C-ROM numbering: "201-c1.c1", "243-c1.bin", "d96-02.c5" (pbobblen: the number comes from the extension).
    [GeneratedRegex(@"(?:-c(\d+)\.(?:c\d+|bin)$)|(?:\.c(\d+)$)", RegexOptions.IgnoreCase)]
    private static partial Regex CRomName();

    // S-ROM: "201-s1.s1", "243-s1.bin", "d96-04.s1".
    [GeneratedRegex(@"(?:-s1\.(?:s1|bin)$)|(?:\.s1$)", RegexOptions.IgnoreCase)]
    private static partial Regex FixRomName();
}

/// <summary>Real ROMs of one game: decoded sprite tiles, raw S-ROM, raw SFIX and the L0 ROM.</summary>
internal sealed record RealRoms(SpriteTileSet Sprites, byte[] GameFixRom, byte[] BiosFixRom, ZoomRom Zoom)
{
    public FixTileSet GameFix { get; } = FixTileSet.FromRom(GameFixRom);

    public FixTileSet BiosFix { get; } = FixTileSet.FromRom(BiosFixRom);
}
