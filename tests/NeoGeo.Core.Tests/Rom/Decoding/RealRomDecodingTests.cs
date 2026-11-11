using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Rom.Decoding;

/// <summary>
/// Decoding of real ROMs read from the zips of <c>NSW_ROMS_DIR</c> (never committed).
/// Only standard cartridges are used: their C-ROMs are plain <c>ROM_LOAD16_BYTE</c> pairs.
/// </summary>
[Trait("Category", "RequiresRoms")]
public partial class RealRomDecodingTests(ITestOutputHelper output)
{
    [RequiresRomsFact]
    public void LargeGame_DecodesWithinBudget()
    {
        // lastbld2: 6 × 8 MiB C-ROMs = 48 MiB of sprite data (the largest unencrypted game of the reference set).
        var pairs = ReadCRomPairs("lastbld2");
        if (pairs is null)
        {
            Assert.Skip("lastbld2.zip not found in NSW_ROMS_DIR.");
        }

        var region = InterleaveLoad16Byte(pairs);
        Assert.Equal(48 << 20, region.Length);

        // Warm up (JIT, thread pool) on a small slice, then measure.
        _ = SpriteTileSet.FromMameRegion(region.AsSpan(0, 1 << 20));
        var sw = Stopwatch.StartNew();
        var fromRegion = SpriteTileSet.FromMameRegion(region);
        var regionTime = sw.Elapsed;
        sw.Restart();
        var fromPairs = SpriteTileSet.FromCRomPairs(pairs);
        var pairsTime = sw.Elapsed;

        output.WriteLine($"lastbld2 48 MiB: FromMameRegion {regionTime.TotalMilliseconds:F0} ms, FromCRomPairs {pairsTime.TotalMilliseconds:F0} ms, " +
            $"{fromRegion.TileCount} tiles, decoded {fromRegion.Pixels.Length >> 20} MiB");

        Assert.Equal(48 << 20 >> 7, fromRegion.TileCount);
        Assert.Equal(0x7FFFF, fromRegion.AddressMask);
        Assert.True(fromRegion.Pixels.SequenceEqual(fromPairs.Pixels));
        // Objective: < 1 s for 32 MiB in Release; generous bound so that Debug / loaded CI machines do not fail.
        Assert.True(regionTime < TimeSpan.FromSeconds(5), $"Decoding took {regionTime}.");
    }

    [RequiresRomsFact]
    public void NonPowerOfTwoRegion_UsesMameMask()
    {
        // pbobblen: c1-c4 (4 × 1 MiB) then c5/c6 (2 × 512 KiB) = 5 MiB region; MAME rounds the mask up to 8 MiB.
        var pairs = ReadCRomPairs("pbobblen");
        if (pairs is null)
        {
            Assert.Skip("pbobblen.zip not found in NSW_ROMS_DIR.");
        }

        var set = SpriteTileSet.FromCRomPairs(pairs);

        Assert.Equal(0x500000 >> 7, set.TileCount);
        Assert.Equal(0xFFFF, set.AddressMask);
        Assert.Equal(-1, set.GetTilePixels(set.TileCount).IndexOfAnyExcept((byte)0));
        Assert.True(set.GetTilePixels(0x10000 + 1).SequenceEqual(set.GetTilePixels(1)));
    }

    [RequiresRomsFact]
    public void BiosFixAndZoomRom_Decode()
    {
        var sfix = ReadEntry("neogeo", "sfix.sfix");
        var lo = ReadEntry("neogeo", "000-lo.lo");
        if (sfix is null || lo is null)
        {
            Assert.Skip("neogeo.zip (sfix.sfix, 000-lo.lo) not found in NSW_ROMS_DIR.");
        }

        var fix = FixTileSet.FromRom(sfix);
        Assert.Equal(4096, fix.TileCount);
        Assert.Equal(0xFFF, fix.AddressMask);
        // The SFIX font is in ASCII order (checked visually on a tile sheet): the space is a uniform tile, 'A' is not.
        var space = fix.GetTilePixels(' ');
        Assert.Equal(-1, space.IndexOfAnyExcept(space[0]));
        var letterA = fix.GetTilePixels('A');
        Assert.True(letterA.IndexOfAnyExcept(letterA[0]) >= 0);
        if (Crc32.Compute(sfix) == 0xC2EA0CFD)
        {
            // Regression check of the decoded output for the standard SFIX (value from the visually checked decoder).
            output.WriteLine($"Decoded SFIX CRC32: {Crc32.Compute(fix.Pixels):X8}");
            Assert.Equal(0x13FB3490u, Crc32.Compute(fix.Pixels));
        }

        var zoom = ZoomRom.FromRom(lo);
        Assert.Equal(ZoomRom.RomSize, zoom.Data.Length);
        // Full vertical size (zoom 255): line n of the first half is row n & 15 of tile n >> 4.
        for (var line = 0; line < 256; line++)
        {
            var entry = zoom.GetEntry(255, line);
            Assert.Equal(line >> 4, ZoomRom.TileOf(entry));
            Assert.Equal(line & 15, ZoomRom.RowOf(entry));
        }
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
                roms[int.Parse(number, System.Globalization.CultureInfo.InvariantCulture)] = ReadAll(entry);
            }
        }

        var pairs = new (byte[] odd, byte[] even)[roms.Count / 2];
        for (var i = 0; i < pairs.Length; i++)
        {
            pairs[i] = (roms[(2 * i) + 1], roms[(2 * i) + 2]);
        }

        return pairs;
    }

    private static byte[]? ReadEntry(string game, string name)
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

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        var data = new byte[entry.Length];
        using var stream = entry.Open();
        stream.ReadExactly(data);
        return data;
    }

    private static byte[] InterleaveLoad16Byte((byte[] odd, byte[] even)[] pairs)
    {
        var total = 0;
        foreach (var (odd, _) in pairs)
        {
            total += odd.Length * 2;
        }

        var region = new byte[total];
        var pos = 0;
        foreach (var (odd, even) in pairs)
        {
            for (var i = 0; i < odd.Length; i++)
            {
                region[pos++] = odd[i];
                region[pos++] = even[i];
            }
        }

        return region;
    }

    // C-ROM numbering: "201-c1.c1", "243-c1.bin", "d96-02.c5" (pbobblen: the number comes from the extension).
    [GeneratedRegex(@"(?:-c(\d+)\.(?:c\d+|bin)$)|(?:\.c(\d+)$)", RegexOptions.IgnoreCase)]
    private static partial Regex CRomName();
}
