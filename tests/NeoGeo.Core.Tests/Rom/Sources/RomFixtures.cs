using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Core.Tests.Rom.Sources;

/// <summary>A temporary folder deleted at the end of the test.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort (a file may still be mapped by the antivirus).
        }
    }
}

/// <summary>Synthetic ROM content and fake caches / zips, generated on the fly.</summary>
internal static class RomFixtures
{
    public static byte[] Random(int length, int seed)
    {
        var data = new byte[length];
        new Random(seed).NextBytes(data);
        return data;
    }

    /// <summary>Splits a <c>ROM_LOAD16_BYTE</c> region part into its odd (even bytes) and even (odd bytes) C-ROMs.</summary>
    public static (byte[] Odd, byte[] Even) SplitPair(ReadOnlySpan<byte> region)
    {
        var odd = new byte[region.Length / 2];
        var even = new byte[region.Length / 2];
        for (var i = 0; i < odd.Length; i++)
        {
            odd[i] = region[2 * i];
            even[i] = region[(2 * i) + 1];
        }

        return (odd, even);
    }

    /// <summary>Writes a zip with the given entries (name → content).</summary>
    public static void WriteZip(string path, params (string Name, byte[] Data)[] entries)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, data) in entries)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
            using var stream = entry.Open();
            stream.Write(data);
        }
    }

    /// <summary>Writes a cache folder <c>&lt;root&gt;/&lt;game&gt;/</c> like the plugin (spike format, extra properties included).</summary>
    public static string WriteCache(
        string root,
        string game,
        byte[] sprites,
        byte[]? fix,
        byte[] biosFix,
        bool withCrc = false,
        bool withZoom = true)
    {
        var directory = Path.Combine(root, game);
        Directory.CreateDirectory(directory);
        var regions = new Dictionary<string, object>();
        void Add(string name, string tag, byte[] data)
        {
            File.WriteAllBytes(Path.Combine(directory, name + ".bin"), data);
            var entry = new Dictionary<string, object>
            {
                ["tag"] = tag,
                ["size"] = data.Length,
                ["endianness"] = "little",
                ["dumpSeconds"] = 0.001,
            };
            if (withCrc)
            {
                entry["crc32"] = Crc32.Compute(data).ToString("x8", CultureInfo.InvariantCulture);
            }

            regions[name] = entry;
        }

        Add("sprites", ":cslot1:sprites", sprites);
        if (fix is not null)
        {
            Add("fixed", ":cslot1:fixed", fix);
        }

        Add("fixedbios", ":fixedbios", biosFix);
        if (withZoom)
        {
            Add("zoomy", ":spritegen:zoomy", new byte[0x20000]);
        }

        var manifest = new Dictionary<string, object>
        {
            ["game"] = game,
            ["mameVersion"] = "0.276",
            ["readU32Loop"] = new Dictionary<string, object> { ["bytes"] = 4, ["seconds"] = 0.1 },
            ["regions"] = regions,
        };
        File.WriteAllText(Path.Combine(directory, RegionCacheRomSource.ManifestFileName), JsonSerializer.Serialize(manifest));
        return directory;
    }

    public static RomFileInfo Rom(string name, string region, long offset, byte[] data) =>
        new(name, region, offset, data.Length, Crc32.Compute(data));

    public static void AssertSameTiles(SpriteTileSet expected, SpriteTileSet actual)
    {
        Assert.Equal(expected.TileCount, actual.TileCount);
        Assert.Equal(expected.AddressMask, actual.AddressMask);
        Assert.True(expected.Pixels.SequenceEqual(actual.Pixels), "Sprite tiles differ.");
    }

    public static void AssertSameTiles(FixTileSet expected, FixTileSet actual)
    {
        Assert.Equal(expected.TileCount, actual.TileCount);
        Assert.True(expected.Pixels.SequenceEqual(actual.Pixels), "Fix tiles differ.");
    }
}

/// <summary>Test implementation of <see cref="IGameRomLayoutProvider"/> (the real one, from <c>-listxml</c>, is T14's).</summary>
internal sealed class InMemoryLayoutProvider : IGameRomLayoutProvider
{
    private readonly Dictionary<string, GameRomLayout> _layouts = new(StringComparer.OrdinalIgnoreCase);

    public InMemoryLayoutProvider(params GameRomLayout[] layouts)
    {
        foreach (var layout in layouts)
        {
            _layouts[layout.GameCode] = layout;
        }
    }

    public int Calls { get; private set; }

    public bool TryGetLayout(string gameCode, [NotNullWhen(true)] out GameRomLayout? layout, out string? error)
    {
        Calls++;
        if (_layouts.TryGetValue(gameCode, out layout))
        {
            error = null;
            return true;
        }

        error = $"unknown game '{gameCode}'";
        return false;
    }
}
