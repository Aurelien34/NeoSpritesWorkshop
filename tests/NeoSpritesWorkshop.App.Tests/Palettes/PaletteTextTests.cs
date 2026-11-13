using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Tests.Palettes;

public sealed class PaletteTextTests
{
    private static Palette Sample(ushort seed)
    {
        var raw = new ushort[16];
        for (var i = 0; i < raw.Length; i++)
        {
            raw[i] = (ushort)(seed + (i * 0x1111));
        }

        return new Palette(raw);
    }

    [Fact]
    public void APaletteRoundTripsThroughItsText()
    {
        var palette = Sample(0x8001);
        var text = PaletteText.FormatPalette(palette);
        Assert.StartsWith("$8001, $9112, ", text);
        Assert.True(PaletteText.TryParsePalettes(text, out var parsed, out _));
        Assert.Equal(palette, Assert.Single(parsed));

        // What follows dc.w in the generated code, and other separators.
        Assert.True(PaletteText.TryParsePalettes("\tdc.w " + text, out parsed, out _));
        Assert.Equal(palette, Assert.Single(parsed));
        Assert.True(PaletteText.TryParsePalettes(string.Join(' ', palette.RawColors.ToArray().Select(w => $"0x{w:X4}")), out parsed, out _));
        Assert.Equal(palette, Assert.Single(parsed));
    }

    [Fact]
    public void AnAsmFileRoundTrips()
    {
        Palette[] palettes = [Sample(0x8000), Sample(0x0123)];
        var text = PaletteText.FormatAsmFile("myPal", "two palettes", palettes);
        Assert.Contains("myPal_start:", text);
        Assert.Contains("\tdc.w $8000, $9111", text);
        Assert.True(PaletteText.TryParsePalettes(text, out var parsed, out _));
        Assert.Equal(palettes, parsed);
    }

    [Fact]
    public void LabelsCommentsAndDirectivesAreIgnored()
    {
        var palette = Sample(0x0F00);
        var words = PaletteText.FormatPalette(palette).Split(", ");
        var text = $"""
            * header comment $FFFF
            	global pal_start, pal_end ; $1234
            	section text
            pal_start: dc.w {string.Join(", ", words[..8])} ; first half $DEAD
            	DC.W {string.Join(",", words[8..])}
            pal_end:
            """;
        Assert.True(PaletteText.TryParsePalettes(text, out var parsed, out var error), error);
        Assert.Equal(palette, Assert.Single(parsed));
    }

    [Fact]
    public void InvalidTextIsRejected()
    {
        Assert.False(PaletteText.TryParseWords("", out _, out _));
        Assert.False(PaletteText.TryParseWords("$12G4", out _, out var error));
        Assert.Equal("$12G4", error);
        Assert.False(PaletteText.TryParsePalettes("$0001, $0002", out _, out error));
        Assert.Equal("2", error);
        Assert.True(PaletteText.TryParseWords(" $7fff ", out var words, out _));
        Assert.Equal(new NeoColor(0x7FFF), Assert.Single(words));
    }
}
