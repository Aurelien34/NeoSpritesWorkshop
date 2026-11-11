using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace NeoGeo.Core.Graphics;

/// <summary>
/// A raw 16-bit NeoGeo palette word.
/// <code>
/// bit 15    14  13  12  11-8    7-4     3-0
///     Dark  R0  G0  B0  R4..R1  G4..G1  B4..B1
/// </code>
/// The raw word is always what is stored; RGB is only derived for display.
/// </summary>
public readonly record struct NeoColor(ushort Raw) : ISpanParsable<NeoColor>, ISpanFormattable
{
    /// <summary>Bit 15: the shared "dark" bit (makes the color slightly darker, see <see cref="ToArgb32"/>).</summary>
    public const ushort DarkMask = 0x8000;

    /// <summary>Black (all bits clear).</summary>
    public static NeoColor Black => default;

    /// <summary>Red component, 5 bits (0–31): R4..R1 from bits 11–8, R0 from bit 14.</summary>
    public int R5 => ((Raw >> 7) & 0x1E) | ((Raw >> 14) & 1);

    /// <summary>Green component, 5 bits (0–31): G4..G1 from bits 7–4, G0 from bit 13.</summary>
    public int G5 => ((Raw >> 3) & 0x1E) | ((Raw >> 13) & 1);

    /// <summary>Blue component, 5 bits (0–31): B4..B1 from bits 3–0, B0 from bit 12.</summary>
    public int B5 => ((Raw << 1) & 0x1E) | ((Raw >> 12) & 1);

    /// <summary>The dark bit (bit 15). When set, the color is slightly <b>darker</b>.</summary>
    public bool Dark => (Raw & DarkMask) != 0;

    /// <summary>Builds a color from its 5-bit components and dark bit.</summary>
    public static NeoColor FromComponents(int r5, int g5, int b5, bool dark = false)
    {
        CheckComponent(r5, nameof(r5));
        CheckComponent(g5, nameof(g5));
        CheckComponent(b5, nameof(b5));
        var raw = ((r5 >> 1) << 8) | ((g5 >> 1) << 4) | (b5 >> 1)
            | ((r5 & 1) << 14) | ((g5 & 1) << 13) | ((b5 & 1) << 12)
            | (dark ? DarkMask : 0);
        return new NeoColor((ushort)raw);
    }

    /// <summary>
    /// Converts to an opaque ARGB32 value (0xFFRRGGBB) exactly as MAME 0.276 does
    /// (<c>neogeo_base_state::paletteram_w</c>, "normal" pens).
    /// </summary>
    public uint ToArgb32() => NeoColorTables.Normal[Raw];

    /// <summary>
    /// ARGB32 value of the color when the screen shadow is active (MAME "shadow" pens, at pen offset 0x2000).
    /// </summary>
    public uint ToArgb32Shadow() => NeoColorTables.Shadow[Raw];

    /// <summary>
    /// 8-bit output level of a 5-bit component, as computed by MAME (<c>m_palette_lookup</c>).
    /// </summary>
    public static byte ComponentLevel(int component5, bool dark, bool shadow = false)
    {
        CheckComponent(component5, nameof(component5));
        return NeoColorTables.Levels[((shadow ? 2 : 0) + (dark ? 1 : 0)) * 32 + component5];
    }

    // ---------------------------------------------------------------- legacy (.ngp v1) colors

    /// <summary>
    /// Reconstructs the NeoGeo word from a legacy ScreenGeneo RGB triplet (legacy-ngp-format.md §4.1).
    /// </summary>
    public static NeoColor FromLegacyRgb(byte r, byte g, byte b) =>
        FromLegacyRgb(r, g, b, LegacyColorEncoding.ScreenGeneo, out _);

    /// <summary>
    /// Reconstructs the NeoGeo word from a legacy ScreenGeneo RGB triplet (legacy-ngp-format.md §4.1).
    /// <paramref name="ambiguous"/> is true when the triplet is not an exact ScreenGeneo encoding
    /// (dark bit inconsistent across components, resolved by majority vote, or low bits 1–0 not zero).
    /// </summary>
    public static NeoColor FromLegacyRgb(byte r, byte g, byte b, out bool ambiguous) =>
        FromLegacyRgb(r, g, b, LegacyColorEncoding.ScreenGeneo, out ambiguous);

    /// <summary>
    /// Reconstructs the NeoGeo word from a legacy RGB triplet written with the given encoding
    /// (legacy-ngp-format.md §3, §3bis, §4.1).
    /// <list type="bullet">
    /// <item><see cref="LegacyColorEncoding.ScreenGeneo"/>: lossless, dark bit by majority vote of the three bit-2 copies.</item>
    /// <item><see cref="LegacyColorEncoding.Scaled"/>: <c>c5 = round(c8 * 31 / 255)</c>, dark bit 0 (it was lost).</item>
    /// </list>
    /// <paramref name="ambiguous"/> is true when the triplet is not an exact image of a word under that encoding.
    /// </summary>
    public static NeoColor FromLegacyRgb(byte r, byte g, byte b, LegacyColorEncoding encoding, out bool ambiguous)
    {
        switch (encoding)
        {
            case LegacyColorEncoding.ScreenGeneo:
                {
                    int dr = (r >> 2) & 1, dg = (g >> 2) & 1, db = (b >> 2) & 1;
                    var darkVotes = dr + dg + db;
                    ambiguous = (darkVotes != 0 && darkVotes != 3) || ((r | g | b) & 3) != 0;
                    var raw = (((r >> 4) & 0xF) << 8) | (((g >> 4) & 0xF) << 4) | ((b >> 4) & 0xF)
                        | (((r >> 3) & 1) << 14) | (((g >> 3) & 1) << 13) | (((b >> 3) & 1) << 12)
                        | (darkVotes >= 2 ? DarkMask : 0);
                    return new NeoColor((ushort)raw);
                }
            case LegacyColorEncoding.Scaled:
                {
                    int r5 = Unscale(r), g5 = Unscale(g), b5 = Unscale(b);
                    ambiguous = Scale(r5) != r || Scale(g5) != g || Scale(b5) != b;
                    return FromComponents(r5, g5, b5);
                }
            default:
                throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Unknown legacy color encoding.");
        }
    }

    /// <inheritdoc cref="FromLegacyRgb(byte, byte, byte, LegacyColorEncoding, out bool)"/>
    public static NeoColor FromLegacyRgb(LegacyRgb rgb, LegacyColorEncoding encoding, out bool ambiguous) =>
        FromLegacyRgb(rgb.R, rgb.G, rgb.B, encoding, out ambiguous);

    /// <summary>
    /// Legacy RGB triplet in the ScreenGeneo layout (legacy-ngp-format.md §3), used by the v1 export (§5).
    /// Lossless: <c>FromLegacyRgb(ToLegacyRgb())</c> gives back the same word, dark bit included.
    /// </summary>
    public LegacyRgb ToLegacyRgb()
    {
        var d = (Raw >> 15) & 1;
        return new LegacyRgb(
            (byte)((((Raw >> 8) & 0xF) << 4) | (((Raw >> 14) & 1) << 3) | (d << 2)),
            (byte)((((Raw >> 4) & 0xF) << 4) | (((Raw >> 13) & 1) << 3) | (d << 2)),
            (byte)(((Raw & 0xF) << 4) | (((Raw >> 12) & 1) << 3) | (d << 2)));
    }

    /// <summary>
    /// Detects the encoding of the colors of one legacy file (legacy-ngp-format.md §3bis).
    /// Colors of the hard-coded default palette of the old tool (components 0/85/170/255 only) are ignored.
    /// If any other color is not a valid ScreenGeneo triplet (bits 1–0 set, or dark bit copies inconsistent),
    /// the file is considered <see cref="LegacyColorEncoding.Scaled"/>; otherwise <see cref="LegacyColorEncoding.ScreenGeneo"/>
    /// (also when no significant color is present).
    /// <paramref name="consistent"/> is false when some significant colors match neither encoding exactly.
    /// </summary>
    public static LegacyColorEncoding DetectLegacyEncoding(ReadOnlySpan<LegacyRgb> colors, out bool consistent)
    {
        bool allScreenGeneo = true, allScaled = true;
        foreach (var c in colors)
        {
            if (IsDefaultPaletteLevel(c.R) && IsDefaultPaletteLevel(c.G) && IsDefaultPaletteLevel(c.B))
            {
                continue;
            }

            allScreenGeneo &= IsScreenGeneoTriplet(c);
            allScaled &= IsScaledLevel(c.R) && IsScaledLevel(c.G) && IsScaledLevel(c.B);
        }

        if (allScreenGeneo)
        {
            consistent = true;
            return LegacyColorEncoding.ScreenGeneo;
        }

        consistent = allScaled;
        return LegacyColorEncoding.Scaled;
    }

    /// <inheritdoc cref="DetectLegacyEncoding(ReadOnlySpan{LegacyRgb}, out bool)"/>
    public static LegacyColorEncoding DetectLegacyEncoding(ReadOnlySpan<LegacyRgb> colors) =>
        DetectLegacyEncoding(colors, out _);

    private static bool IsScreenGeneoTriplet(LegacyRgb c)
    {
        if (((c.R | c.G | c.B) & 3) != 0)
        {
            return false;
        }

        var d = c.R & 4;
        return (c.G & 4) == d && (c.B & 4) == d;
    }

    private static bool IsDefaultPaletteLevel(byte c) => c is 0 or 85 or 170 or 255;

    private static bool IsScaledLevel(byte c) => Scale(Unscale(c)) == c;

    /// <summary>vram_dump.lua scaling: <c>c5 * 255 // 31</c>.</summary>
    private static int Scale(int c5) => c5 * 255 / 31;

    /// <summary><c>round(c8 * 31 / 255)</c>.</summary>
    private static int Unscale(int c8) => ((c8 * 31) + 127) / 255;

    private static void CheckComponent(int value, string name)
    {
        if ((uint)value > 31)
        {
            throw new ArgumentOutOfRangeException(name, value, "A NeoGeo color component is 5 bits (0-31).");
        }
    }

    // ---------------------------------------------------------------- text

    /// <summary>Returns the word as <c>$7FFF</c> (upper-case, 4 hex digits).</summary>
    public override string ToString() => "$" + Raw.ToString("X4", CultureInfo.InvariantCulture);

    /// <inheritdoc/>
    public string ToString(string? format, IFormatProvider? formatProvider) => ToString();

    /// <inheritdoc/>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        if (destination.Length < 5)
        {
            charsWritten = 0;
            return false;
        }

        destination[0] = '$';
        var ok = Raw.TryFormat(destination[1..], out var written, "X4", CultureInfo.InvariantCulture);
        charsWritten = written + 1;
        return ok;
    }

    /// <summary>Parses <c>$7FFF</c>, <c>0x7FFF</c> or <c>7FFF</c> (1 to 4 hex digits, case-insensitive).</summary>
    public static NeoColor Parse(string s) => Parse(s.AsSpan(), null);

    /// <inheritdoc cref="Parse(string)"/>
    public static NeoColor Parse(string s, IFormatProvider? provider) => Parse(s.AsSpan(), provider);

    /// <inheritdoc cref="Parse(string)"/>
    public static NeoColor Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        TryParse(s, provider, out var result)
            ? result
            : throw new FormatException($"Invalid NeoGeo color '{s.ToString()}' (expected $7FFF, 0x7FFF or 7FFF).");

    /// <inheritdoc cref="Parse(string)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, out NeoColor result) => TryParse(s.AsSpan(), null, out result);

    /// <inheritdoc cref="Parse(string)"/>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out NeoColor result) =>
        TryParse(s.AsSpan(), provider, out result);

    /// <inheritdoc cref="Parse(string)"/>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out NeoColor result)
    {
        s = s.Trim();
        if (s.StartsWith("$"))
        {
            s = s[1..];
        }
        else if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            s = s[2..];
        }

        if (s.Length is >= 1 and <= 4
            && ushort.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var raw))
        {
            result = new NeoColor(raw);
            return true;
        }

        result = default;
        return false;
    }
}

/// <summary>An 8-bit RGB triplet as stored in legacy <c>.ngp</c> v1 files (<c>{"R":..,"G":..,"B":..}</c>).</summary>
public readonly record struct LegacyRgb(byte R, byte G, byte B);

/// <summary>Encoding of the RGB triplets of a legacy <c>.ngp</c> v1 file (legacy-ngp-format.md §3, §3bis).</summary>
public enum LegacyColorEncoding
{
    /// <summary>
    /// ScreenGeneo (old tool): per component, bits 7–4 = component bits 4..1, bit 3 = component bit 0,
    /// bit 2 = dark bit, bits 1–0 = 0. Lossless.
    /// </summary>
    ScreenGeneo,

    /// <summary>NeoBubbleMan <c>vram_dump.lua</c>: <c>c8 = c5 * 255 // 31</c>; the dark bit is lost.</summary>
    Scaled,
}
