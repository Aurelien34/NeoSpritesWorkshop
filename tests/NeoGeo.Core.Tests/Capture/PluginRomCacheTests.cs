using System.Text;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Core.Tests.Rom.Sources;

namespace NeoGeo.Core.Tests.Capture;

/// <summary>
/// The ROM cache written by the <c>dumpRoms</c> command of the nsworkshop plugin is the layout read by
/// <see cref="RegionCacheRomSource"/> (capture-format.md §4).
/// </summary>
public sealed class PluginRomCacheTests
{
    [Fact]
    public void CacheWrittenLikeThePlugin_IsReadByRegionCacheRomSource()
    {
        using var temp = new TempFolder();
        var random = new Random(42);
        var sprites = RandomBytes(random, 0x100000);
        var fix = RandomBytes(random, 0x20000);
        var bios = RandomBytes(random, 0x20000);
        PluginCacheWriter.Write(temp.Path, "pbobblen",
        [
            ("sprites", ":cslot1:sprites", sprites),
            ("fixed", ":cslot1:fixed", fix),
            ("fixedbios", ":fixedbios", bios),
            ("zoomy", ":spritegen:zoomy", new byte[0x20000]),
        ]);

        var source = new RegionCacheRomSource(temp.Path);

        Assert.True(source.Contains("pbobblen"));
        Assert.Equal(temp.Combine("pbobblen"), source.GetGameDirectory("pbobblen"));
        Assert.True(source.TryLoad("pbobblen", out var set, out var error), error);
        Assert.Equal(0x100000 / 128, set.Sprites.TileCount);
        Assert.Equal(0x20000 / 32, set.GameFix.TileCount);
        Assert.Equal(0x20000 / 32, set.BiosFix.TileCount);
        Assert.Equal(set.Sprites.Pixels.ToArray(), SpriteTileSet.FromMameRegion(sprites).Pixels.ToArray());
        Assert.Equal(set.GameFix.Pixels.ToArray(), FixTileSet.FromRom(fix).Pixels.ToArray());
    }

    [Fact]
    public void CacheWrittenLikeThePlugin_GameWithoutSRom_HasAnEmptyGameFix()
    {
        using var temp = new TempFolder();
        var random = new Random(7);
        PluginCacheWriter.Write(temp.Path, "nosrom",
        [
            ("sprites", ":cslot1:sprites", RandomBytes(random, 0x40000)),
            ("fixedbios", ":fixedbios", RandomBytes(random, 0x20000)),
        ]);

        Assert.True(new RegionCacheRomSource(temp.Path).TryLoad("nosrom", out var set, out var error), error);
        Assert.Equal(0, set.GameFix.TileCount);
    }

    [Fact]
    public void InterruptedPluginDump_WithoutManifest_IsNotACacheEntry()
    {
        // The plugin removes manifest.json first and writes it last.
        using var temp = new TempFolder();
        Directory.CreateDirectory(temp.Combine("mslug"));
        File.WriteAllBytes(temp.Combine("mslug", "sprites.bin"), new byte[1024]);

        var source = new RegionCacheRomSource(temp.Path);

        Assert.False(source.Contains("mslug"));
        Assert.False(source.TryLoad("mslug", out _, out var error));
        Assert.Contains("manifest.json", error);
    }

    private static byte[] RandomBytes(Random random, int size)
    {
        var bytes = new byte[size];
        random.NextBytes(bytes);
        return bytes;
    }
}

/// <summary>
/// Mirrors <c>mame/plugins/nsworkshop/romdump.lua</c>: <c>&lt;root&gt;/&lt;game&gt;/&lt;leaf&gt;.bin</c> plus a
/// <c>manifest.json</c> encoded like the plugin's JSON encoder (sorted keys, no spaces).
/// </summary>
internal static class PluginCacheWriter
{
    public static void Write(string root, string game, IReadOnlyList<(string Leaf, string Tag, byte[] Data)> regions)
    {
        var dir = Path.Combine(root, game);
        Directory.CreateDirectory(dir);
        var entries = new List<string>();
        foreach (var (leaf, tag, data) in regions.OrderBy(r => r.Leaf, StringComparer.Ordinal))
        {
            File.WriteAllBytes(Path.Combine(dir, leaf + ".bin"), data);
            entries.Add($"\"{leaf}\":{{\"file\":\"{leaf}.bin\",\"size\":{data.Length},\"tag\":\"{tag}\"}}");
        }

        var manifest = $"{{\"game\":\"{game}\",\"mameVersion\":\"0.276\",\"regions\":{{{string.Join(",", entries)}}}}}";
        File.WriteAllText(Path.Combine(dir, RegionCacheRomSource.ManifestFileName), manifest, new UTF8Encoding(false));
    }
}
