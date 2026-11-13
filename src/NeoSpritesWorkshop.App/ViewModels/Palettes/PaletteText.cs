using System.Globalization;
using System.Text;
using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;

namespace NeoSpritesWorkshop.App.ViewModels.Palettes;

/// <summary>
/// Text forms of colors and palettes, compatible with the generated assembly (vasm, Motorola syntax):
/// a palette is the 16 raw words <c>$0000, $7fff, …</c> (what follows <c>dc.w</c>), a file is a labelled block
/// written by <see cref="AsmWriter"/>.
/// </summary>
public static class PaletteText
{
    /// <summary>One color: <c>$7FFF</c>.</summary>
    public static string FormatColor(NeoColor color) => color.ToString();

    /// <summary>The 16 words of a palette, as written on a <c>dc.w</c> line of the generated assembly.</summary>
    public static string FormatPalette(Palette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var sb = new StringBuilder();
        foreach (var word in palette.RawColors)
        {
            if (sb.Length > 0)
            {
                sb.Append(", ");
            }

            sb.Append('$').Append(word.ToString("x4", CultureInfo.InvariantCulture));
        }

        return sb.ToString();
    }

    /// <summary>An assembly file holding palettes, one labelled block (as in the generated code).</summary>
    public static string FormatAsmFile(string label, string description, IReadOnlyList<Palette> palettes)
    {
        ArgumentNullException.ThrowIfNull(palettes);
        var words = palettes.SelectMany(p => p.RawColors.ToArray()).ToArray();
        var block = new AsmBlock(AsmBlockKind.Palette, label, description, words);
        return AsmWriter.ToText([block], new AsmWriterOptions { NewLine = "\n", NormalizeLineEndings = true });
    }

    /// <summary>
    /// Reads the words of a text: the operands of its <c>dc.w</c> lines when it has some (labels, directives and
    /// <c>;</c> comments are ignored), otherwise every token separated by commas or spaces
    /// (<c>$7FFF</c>, <c>0x7FFF</c> or <c>7FFF</c>). Returns false with a message when a token is not a word.
    /// </summary>
    public static bool TryParseWords(string? text, out List<NeoColor> words, out string? error)
    {
        words = [];
        error = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "empty";
            return false;
        }

        var lines = text.Split('\n').Select(StripComment).ToList();
        var dcLines = lines.Select(DcOperands).Where(o => o is not null).ToList();
        var operands = dcLines.Count > 0 ? dcLines! : lines;
        foreach (var operand in operands)
        {
            foreach (var token in operand!.Split([',', ' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (!NeoColor.TryParse(token, CultureInfo.InvariantCulture, out var color))
                {
                    error = token;
                    words.Clear();
                    return false;
                }

                words.Add(color);
            }
        }

        if (words.Count == 0)
        {
            error = "empty";
            return false;
        }

        return true;
    }

    /// <summary>
    /// Reads palettes (16 words each) from a text, see <see cref="TryParseWords"/>. Fails when the number of words
    /// is not a multiple of 16.
    /// </summary>
    public static bool TryParsePalettes(string? text, out List<Palette> palettes, out string? error)
    {
        palettes = [];
        if (!TryParseWords(text, out var words, out error))
        {
            return false;
        }

        if (words.Count % Palette.Size != 0)
        {
            error = words.Count.ToString(CultureInfo.InvariantCulture);
            return false;
        }

        for (var i = 0; i < words.Count; i += Palette.Size)
        {
            palettes.Add(new Palette(words.GetRange(i, Palette.Size).ToArray()));
        }

        return true;
    }

    private static string StripComment(string line)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith('*'))
        {
            return string.Empty;
        }

        var semicolon = line.IndexOf(';', StringComparison.Ordinal);
        return semicolon >= 0 ? line[..semicolon] : line;
    }

    /// <summary>Operands of a <c>dc.w</c> line (after an optional label), or null.</summary>
    private static string? DcOperands(string line)
    {
        var index = line.IndexOf("dc.w", StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return null;
        }

        var end = index + 4;
        var startsToken = index == 0 || char.IsWhiteSpace(line[index - 1]) || line[index - 1] == ':';
        var endsToken = end == line.Length || char.IsWhiteSpace(line[end]);
        return startsToken && endsToken ? line[end..] : null;
    }
}
