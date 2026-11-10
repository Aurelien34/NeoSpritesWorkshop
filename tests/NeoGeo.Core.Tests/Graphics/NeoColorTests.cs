using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Graphics;

public class NeoColorTests
{
    [Fact]
    public void ComponentsRoundTripForAllWords()
    {
        for (var raw = 0; raw <= 0xFFFF; raw++)
        {
            var c = new NeoColor((ushort)raw);
            var rebuilt = NeoColor.FromComponents(c.R5, c.G5, c.B5, c.Dark);
            if (rebuilt.Raw != raw)
            {
                Assert.Fail($"${raw:X4} -> ({c.R5},{c.G5},{c.B5},{c.Dark}) -> {rebuilt}");
            }
        }
    }

    [Fact]
    public void ComponentBitLayout()
    {
        // bit 15 dark, 14 R0, 13 G0, 12 B0, 11-8 R4..1, 7-4 G4..1, 3-0 B4..1
        Assert.Equal(1, new NeoColor(0x4000).R5);
        Assert.Equal(1, new NeoColor(0x2000).G5);
        Assert.Equal(1, new NeoColor(0x1000).B5);
        Assert.Equal(30, new NeoColor(0x0F00).R5);
        Assert.Equal(30, new NeoColor(0x00F0).G5);
        Assert.Equal(30, new NeoColor(0x000F).B5);
        Assert.True(new NeoColor(0x8000).Dark);
        Assert.False(new NeoColor(0x7FFF).Dark);
        Assert.Equal(0x7FFF, NeoColor.FromComponents(31, 31, 31).Raw);
        Assert.Throws<ArgumentOutOfRangeException>(() => NeoColor.FromComponents(32, 0, 0));
    }

    [Fact]
    public void ComponentLevelsMatchMameLookupTables()
    {
        for (var i = 0; i < 32; i++)
        {
            Assert.Equal(MameColorReference.Normal[i], NeoColor.ComponentLevel(i, dark: false));
            Assert.Equal(MameColorReference.Dark[i], NeoColor.ComponentLevel(i, dark: true));
            Assert.Equal(MameColorReference.Shadow[i], NeoColor.ComponentLevel(i, dark: false, shadow: true));
            Assert.Equal(MameColorReference.DarkShadow[i], NeoColor.ComponentLevel(i, dark: true, shadow: true));
        }
    }

    [Fact]
    public void ToArgb32MatchesMameControlValues()
    {
        foreach (var (raw, rgb, shadowRgb) in MameColorReference.Pens)
        {
            Assert.Equal(0xFF000000u | rgb, new NeoColor(raw).ToArgb32());
            Assert.Equal(0xFF000000u | shadowRgb, new NeoColor(raw).ToArgb32Shadow());
        }
    }

    [Fact]
    public void DarkBitMakesColorsDarker()
    {
        for (var raw = 0; raw < 0x8000; raw++)
        {
            var normal = new NeoColor((ushort)raw).ToArgb32();
            var dark = new NeoColor((ushort)(raw | 0x8000)).ToArgb32();
            for (var shift = 0; shift < 24; shift += 8)
            {
                Assert.True(((dark >> shift) & 0xFF) <= ((normal >> shift) & 0xFF), $"${raw:X4}");
            }
        }
    }

    [Fact]
    public void ToArgb32IsOpaqueAndConsistentWithLevels()
    {
        for (var raw = 0; raw <= 0xFFFF; raw++)
        {
            var c = new NeoColor((ushort)raw);
            var expected = 0xFF000000u
                | ((uint)NeoColor.ComponentLevel(c.R5, c.Dark) << 16)
                | ((uint)NeoColor.ComponentLevel(c.G5, c.Dark) << 8)
                | NeoColor.ComponentLevel(c.B5, c.Dark);
            if (c.ToArgb32() != expected)
            {
                Assert.Fail($"{c}: {c.ToArgb32():X8} != {expected:X8}");
            }
        }
    }

    [Fact]
    public void ToArgb32IsThreadSafeOnFirstUse()
    {
        var results = new uint[8];
        Parallel.For(0, results.Length, i => results[i] = new NeoColor(0x49CC).ToArgb32Shadow());
        Assert.All(results, r => Assert.Equal(0xFF597171u, r));
    }

    [Theory]
    [InlineData((ushort)0x7FFF, "$7FFF")]
    [InlineData((ushort)0x0000, "$0000")]
    [InlineData((ushort)0x00AB, "$00AB")]
    public void ToStringUsesDollarHex(ushort raw, string expected)
    {
        Assert.Equal(expected, new NeoColor(raw).ToString());
        Assert.Equal(expected, $"{new NeoColor(raw)}");
    }

    [Theory]
    [InlineData("$7FFF", 0x7FFF)]
    [InlineData("0x7fff", 0x7FFF)]
    [InlineData("0X49CC", 0x49CC)]
    [InlineData("7FFF", 0x7FFF)]
    [InlineData("  $ab ", 0x00AB)]
    [InlineData("0", 0)]
    public void ParseAcceptsSupportedForms(string text, int expected)
    {
        Assert.Equal(expected, NeoColor.Parse(text).Raw);
        Assert.True(NeoColor.TryParse(text, out var c));
        Assert.Equal(expected, c.Raw);
    }

    [Theory]
    [InlineData("")]
    [InlineData("$")]
    [InlineData("0x")]
    [InlineData("12345")]
    [InlineData("$-1")]
    [InlineData("GGGG")]
    [InlineData("$$12")]
    [InlineData(null)]
    public void TryParseRejectsInvalidText(string? text)
    {
        Assert.False(NeoColor.TryParse(text, out _));
        if (text is not null)
        {
            Assert.Throws<FormatException>(() => NeoColor.Parse(text));
        }
    }

    [Fact]
    public void ParseRoundTripsToString()
    {
        for (var raw = 0; raw <= 0xFFFF; raw += 7)
        {
            var c = new NeoColor((ushort)raw);
            Assert.Equal(c, NeoColor.Parse(c.ToString()));
        }
    }
}
