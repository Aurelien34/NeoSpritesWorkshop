using System.Globalization;
using System.Text;

namespace NeoGeo.Core.Export;

/// <summary>Text options of <see cref="AsmWriter"/>.</summary>
public sealed class AsmWriterOptions
{
    /// <summary>
    /// Line terminator appended after each line. Default: the platform's, like the old tool
    /// (<c>File.WriteAllLines</c>).
    /// </summary>
    public string NewLine { get; init; } = Environment.NewLine;

    /// <summary>
    /// The old tool writes the <c>section text</c> line as one string with embedded line feeds
    /// (<c>"\n\tsection text\n"</c>), so its Windows output mixes LF and CRLF. False (default) reproduces this byte for byte;
    /// true writes those three lines with <see cref="NewLine"/> too.
    /// </summary>
    public bool NormalizeLineEndings { get; init; }

    /// <summary>Default options (byte-identical to the old tool on the current platform).</summary>
    public static AsmWriterOptions Default { get; } = new();
}

/// <summary>Writes <see cref="AsmBlock"/>s as a vasm (Motorola syntax) source file, in the layout of <c>asm-output.md</c> §1.</summary>
public static class AsmWriter
{
    /// <summary>Writes the file: one <c>global</c> line per block, <c>section text</c>, then the blocks in order.</summary>
    public static void Write(TextWriter writer, IReadOnlyList<AsmBlock> blocks, AsmWriterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(blocks);
        options ??= AsmWriterOptions.Default;
        var nl = options.NewLine;

        foreach (var block in blocks)
        {
            // Trailing space kept on purpose (old tool).
            writer.Write("\tglobal ");
            writer.Write(block.Label);
            writer.Write("_start, ");
            writer.Write(block.Label);
            writer.Write("_end ");
            writer.Write(nl);
        }

        if (options.NormalizeLineEndings)
        {
            writer.Write(nl);
            writer.Write("\tsection text");
            writer.Write(nl);
            writer.Write(nl);
        }
        else
        {
            writer.Write("\n\tsection text\n");
            writer.Write(nl);
        }

        Span<char> hex = stackalloc char[4];
        foreach (var block in blocks)
        {
            writer.Write("; ");
            writer.Write(block.Description);
            writer.Write(nl);
            writer.Write(block.Label);
            writer.Write("_start:");
            writer.Write(nl);

            var data = block.Data;
            var perLine = block.WordsPerLine;
            if (perLine <= 0)
            {
                throw new ArgumentException($"Block {block.Label}: WordsPerLine must be positive.", nameof(blocks));
            }

            for (int i = 0; i < data.Length; i += perLine)
            {
                writer.Write("\tdc.w ");
                int end = Math.Min(i + perLine, data.Length);
                for (int j = i; j < end; j++)
                {
                    if (j != i)
                    {
                        writer.Write(", ");
                    }

                    data[j].TryFormat(hex, out _, "x4", CultureInfo.InvariantCulture);
                    writer.Write('$');
                    writer.Write(hex);
                }

                writer.Write(nl);
            }

            writer.Write(block.Label);
            writer.Write("_end:");
            writer.Write(nl);
            writer.Write(nl);
        }
    }

    /// <summary>Returns the file content as a string.</summary>
    public static string ToText(IReadOnlyList<AsmBlock> blocks, AsmWriterOptions? options = null)
    {
        var sb = new StringBuilder();
        using (var writer = new StringWriter(sb, CultureInfo.InvariantCulture))
        {
            Write(writer, blocks, options);
        }

        return sb.ToString();
    }
}
