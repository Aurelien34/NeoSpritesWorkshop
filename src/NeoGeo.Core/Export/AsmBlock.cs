namespace NeoGeo.Core.Export;

/// <summary>Kind of data held by an <see cref="AsmBlock"/> (same categories as the old tool).</summary>
public enum AsmBlockKind
{
    /// <summary>Headers, footers and other structural blocks.</summary>
    Misc,

    /// <summary>Palette words (fix or sprite palettes).</summary>
    Palette,

    /// <summary>Compacted fix map.</summary>
    FixMap,

    /// <summary>SCB1 tile maps of an object.</summary>
    Scb1,

    /// <summary>SCB2 shrink coefficients of an object.</summary>
    Scb2,

    /// <summary>SCB3 vertical positions of an object.</summary>
    Scb3,

    /// <summary>SCB4 horizontal positions of an object.</summary>
    Scb4,
}

/// <summary>
/// One labelled data block of the generated assembly file:
/// <c>; description</c>, <c>label_start:</c>, <c>dc.w</c> lines, <c>label_end:</c> (see <c>asm-output.md</c> §1).
/// </summary>
/// <param name="Kind">Data category.</param>
/// <param name="Label">Label base (the writer appends <c>_start</c> and <c>_end</c>).</param>
/// <param name="Description">Comment line written above the block (without the leading <c>; </c>).</param>
/// <param name="Data">Words of the block (may be empty).</param>
/// <param name="WordsPerLine">Words per <c>dc.w</c> line (16 by default, 32 for SCB1, 41 for the fix map).</param>
public sealed record AsmBlock(AsmBlockKind Kind, string Label, string Description, ushort[] Data, int WordsPerLine = AsmBlock.DefaultWordsPerLine)
{
    /// <summary>Default words per line.</summary>
    public const int DefaultWordsPerLine = 16;

    /// <summary>Words per line of the SCB1 blocks.</summary>
    public const int Scb1WordsPerLine = 32;

    /// <summary>Words per line of the fix map block (row number + 40 cells).</summary>
    public const int FixMapWordsPerLine = 41;
}
