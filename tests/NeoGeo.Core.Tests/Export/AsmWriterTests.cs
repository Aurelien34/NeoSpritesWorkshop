using NeoGeo.Core.Export;

namespace NeoGeo.Core.Tests.Export;

public class AsmWriterTests
{
    private static readonly AsmWriterOptions Lf = new() { NewLine = "\n" };

    [Fact]
    public void Writes_globals_section_and_blocks_like_the_old_tool()
    {
        AsmBlock[] blocks =
        [
            new(AsmBlockKind.Misc, "pHeader", "Header", [0x0002, 0xABCD]),
            new(AsmBlockKind.Misc, "pEmpty", "Nothing", []),
        ];

        var text = AsmWriter.ToText(blocks, Lf);

        Assert.Equal(
            "\tglobal pHeader_start, pHeader_end \n"
            + "\tglobal pEmpty_start, pEmpty_end \n"
            + "\n\tsection text\n\n"
            + "; Header\npHeader_start:\n\tdc.w $0002, $abcd\npHeader_end:\n\n"
            + "; Nothing\npEmpty_start:\npEmpty_end:\n\n",
            text);
    }

    [Fact]
    public void Wraps_lines_at_words_per_line()
    {
        var data = Enumerable.Range(0, 5).Select(i => (ushort)i).ToArray();
        var text = AsmWriter.ToText([new AsmBlock(AsmBlockKind.Misc, "x", "d", data, 2)], Lf);

        Assert.Contains("x_start:\n\tdc.w $0000, $0001\n\tdc.w $0002, $0003\n\tdc.w $0004\nx_end:\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Default_line_endings_mix_embedded_lf_with_the_newline_like_File_WriteAllLines()
    {
        var blocks = new[] { new AsmBlock(AsmBlockKind.Misc, "a", "d", [1]) };

        var legacy = AsmWriter.ToText(blocks, new AsmWriterOptions { NewLine = "\r\n" });
        var normalized = AsmWriter.ToText(blocks, new AsmWriterOptions { NewLine = "\r\n", NormalizeLineEndings = true });

        Assert.StartsWith("\tglobal a_start, a_end \r\n\n\tsection text\n\r\n; d\r\n", legacy, StringComparison.Ordinal);
        Assert.StartsWith("\tglobal a_start, a_end \r\n\r\n\tsection text\r\n\r\n; d\r\n", normalized, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\n", AsmWriter.ToText(blocks, Lf), StringComparison.Ordinal);
        Assert.Equal(Environment.NewLine, AsmWriterOptions.Default.NewLine);
    }

    [Fact]
    public void Rejects_non_positive_words_per_line()
    {
        Assert.Throws<ArgumentException>(() => AsmWriter.ToText([new AsmBlock(AsmBlockKind.Misc, "a", "d", [1], 0)]));
    }
}
