using System.IO.Compression;
using System.Text.Json;
using NeoGeo.Core.Graphics;
using NeoGeo.TestSupport;

namespace NeoGeo.Core.Tests.Graphics;

public class LegacyColorTests
{
    /// <summary>
    /// The old tool's read formula (NeoGeoExtract SaveStateManager.cs, ~l. 199), reproduced independently:
    /// byte = ((C4..1 &lt;&lt; 2) + (C0 ? 2 : 0) + (Dark ? 1 : 0)) &lt;&lt; 2.
    /// </summary>
    private static LegacyRgb OldToolRead(ushort w)
    {
        var neoColor = (short)w;
        var r = (byte)((((neoColor >> 8 & 0x0f) << 2) + ((neoColor & (1 << 14)) != 0 ? 2 : 0) + ((neoColor & (1 << 15)) != 0 ? 1 : 0)) << 2);
        var g = (byte)((((neoColor >> 4 & 0x0f) << 2) + ((neoColor & (1 << 13)) != 0 ? 2 : 0) + ((neoColor & (1 << 15)) != 0 ? 1 : 0)) << 2);
        var b = (byte)((((neoColor >> 0 & 0x0f) << 2) + ((neoColor & (1 << 12)) != 0 ? 2 : 0) + ((neoColor & (1 << 15)) != 0 ? 1 : 0)) << 2);
        return new LegacyRgb(r, g, b);
    }

    /// <summary>NeoBubbleMan tools/vram_dump.lua: c8 = c5 * 255 // 31, dark bit dropped.</summary>
    private static LegacyRgb VramDumpScale(NeoColor c) =>
        new((byte)(c.R5 * 255 / 31), (byte)(c.G5 * 255 / 31), (byte)(c.B5 * 255 / 31));

    [Fact]
    public void ScreenGeneoRoundTripsAllWords()
    {
        for (var raw = 0; raw <= 0xFFFF; raw++)
        {
            var w = (ushort)raw;
            var rgb = OldToolRead(w);
            var c = NeoColor.FromLegacyRgb(rgb.R, rgb.G, rgb.B, out var ambiguous);
            if (c.Raw != w || ambiguous)
            {
                Assert.Fail($"${w:X4} -> {rgb} -> {c} (ambiguous={ambiguous})");
            }

            if (new NeoColor(w).ToLegacyRgb() != rgb)
            {
                Assert.Fail($"ToLegacyRgb(${w:X4}) = {new NeoColor(w).ToLegacyRgb()}, expected {rgb}");
            }
        }
    }

    [Fact]
    public void ScaledRoundTripsAllWordsWithoutDarkBit()
    {
        for (var raw = 0; raw <= 0xFFFF; raw++)
        {
            var original = new NeoColor((ushort)raw);
            var rgb = VramDumpScale(original);
            var c = NeoColor.FromLegacyRgb(rgb, LegacyColorEncoding.Scaled, out var ambiguous);
            Assert.False(ambiguous);
            Assert.Equal(original.Raw & 0x7FFF, c.Raw);
        }
    }

    [Fact]
    public void KnownExampleFromLegacyDocument()
    {
        // legacy-ngp-format.md §3: R=152 G=192 B=192 is $49CC (the old encoder wrongly produced $29CC).
        Assert.Equal(0x49CC, NeoColor.FromLegacyRgb(152, 192, 192).Raw);
    }

    [Fact]
    public void InconsistentDarkBitUsesMajorityVote()
    {
        var c = NeoColor.FromLegacyRgb(0x04, 0x04, 0x00, out var ambiguous);
        Assert.True(ambiguous);
        Assert.True(c.Dark);

        c = NeoColor.FromLegacyRgb(0x04, 0x00, 0x00, out ambiguous);
        Assert.True(ambiguous);
        Assert.False(c.Dark);

        // Default palette of the old tool (0/85/170/255) is approximated and flagged.
        NeoColor.FromLegacyRgb(85, 85, 255, out ambiguous);
        Assert.True(ambiguous);
    }

    [Fact]
    public void DetectsScreenGeneoEncoding()
    {
        var colors = new LegacyRgb[256];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = OldToolRead((ushort)(i * 257));
        }

        Assert.Equal(LegacyColorEncoding.ScreenGeneo, NeoColor.DetectLegacyEncoding(colors, out var consistent));
        Assert.True(consistent);
    }

    [Fact]
    public void DefaultPaletteDoesNotTriggerScaledDetection()
    {
        LegacyRgb[] colors = [new(0, 0, 170), new(85, 85, 255), new(255, 255, 255), new(152, 192, 192)];
        Assert.Equal(LegacyColorEncoding.ScreenGeneo, NeoColor.DetectLegacyEncoding(colors, out var consistent));
        Assert.True(consistent);
        Assert.Equal(LegacyColorEncoding.ScreenGeneo, NeoColor.DetectLegacyEncoding([]));
    }

    [Fact]
    public void DetectsScaledEncoding()
    {
        var colors = new LegacyRgb[256];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = VramDumpScale(new NeoColor((ushort)(i * 131)));
        }

        Assert.Equal(LegacyColorEncoding.Scaled, NeoColor.DetectLegacyEncoding(colors, out var consistent));
        Assert.True(consistent);
    }

    [Fact]
    public void DetectionReportsColorsMatchingNeitherEncoding()
    {
        // 1 has bits 1-0 set (not ScreenGeneo) and is not c5*255//31 for any c5 (not Scaled).
        LegacyRgb[] colors = [new(1, 0, 0)];
        Assert.Equal(LegacyColorEncoding.Scaled, NeoColor.DetectLegacyEncoding(colors, out var consistent));
        Assert.False(consistent);
    }

    [RequiresLegacyDataFact]
    [Trait("Category", "RequiresLegacyData")]
    public void ExampleProjectColorsAreReconstructedExactly()
    {
        var files = Directory.GetFiles(TestEnvironment.LegacyDataDir!, "*.ngp");
        Assert.NotEmpty(files);

        var significant = 0;
        foreach (var file in files)
        {
            var colors = ReadLegacyColors(file);
            var encoding = NeoColor.DetectLegacyEncoding(colors.ToArray(), out var consistent);
            Assert.True(consistent, file);
            Assert.Equal(LegacyColorEncoding.ScreenGeneo, encoding);

            foreach (var rgb in colors)
            {
                if (IsDefaultPaletteColor(rgb))
                {
                    continue;
                }

                significant++;
                var c = NeoColor.FromLegacyRgb(rgb, encoding, out var ambiguous);
                Assert.False(ambiguous, $"{Path.GetFileName(file)}: {rgb}");
                // Lossless: re-encoding the reconstructed word with the old read formula gives the stored triplet.
                Assert.Equal(rgb, OldToolRead(c.Raw));
                Assert.Equal(rgb, c.ToLegacyRgb());
            }
        }

        Assert.True(significant > 0);
    }

    private static readonly LegacyRgb[] DefaultPalette =
    [
        new(0, 0, 0), new(0, 0, 170), new(170, 0, 0), new(170, 0, 170),
        new(0, 170, 0), new(170, 170, 0), new(0, 170, 170), new(170, 170, 170),
        new(85, 85, 85), new(85, 85, 255), new(255, 85, 85), new(255, 85, 255),
        new(85, 255, 85), new(255, 255, 85), new(85, 255, 255), new(255, 255, 255),
    ];

    private static bool IsDefaultPaletteColor(LegacyRgb rgb) => Array.IndexOf(DefaultPalette, rgb) >= 0;

    /// <summary>Reads every {"R","G","B"} object of a legacy .ngp (zlib-compressed or raw JSON).</summary>
    private static List<LegacyRgb> ReadLegacyColors(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > 0 && bytes[0] == 0x78)
        {
            using var zlib = new ZLibStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var decompressed = new MemoryStream();
            zlib.CopyTo(decompressed);
            bytes = decompressed.ToArray();
        }

        using var doc = JsonDocument.Parse(bytes);
        var result = new List<LegacyRgb>();
        Collect(doc.RootElement, result);
        return result;
    }

    private static void Collect(JsonElement e, List<LegacyRgb> result)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                if (e.TryGetProperty("R", out var r) && e.TryGetProperty("G", out var g) && e.TryGetProperty("B", out var b))
                {
                    result.Add(new LegacyRgb(r.GetByte(), g.GetByte(), b.GetByte()));
                    return;
                }

                foreach (var p in e.EnumerateObject())
                {
                    Collect(p.Value, result);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in e.EnumerateArray())
                {
                    Collect(item, result);
                }

                break;
        }
    }
}
