using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Mame.Inject;

/// <summary>
/// A run of consecutive words written by the plugin: VRAM words (index 0–0x87FF) or palette RAM words
/// (index 0–0x1FFF: bank 0 then bank 1).
/// </summary>
public sealed record WordRange
{
    public WordRange(int start, ushort[] words)
    {
        ArgumentNullException.ThrowIfNull(words);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        if (words.Length is 0 or > ushort.MaxValue)
        {
            throw new ArgumentException("A range holds 1 to 65535 words.", nameof(words));
        }

        Start = start;
        Words = words;
    }

    /// <summary>Index of the first word.</summary>
    public int Start { get; }

    /// <summary>Words, from <see cref="Start"/>.</summary>
    public ushort[] Words { get; }

    /// <summary>Index after the last word.</summary>
    public int End => Start + Words.Length;

    /// <summary>Copies <paramref name="count"/> words of <paramref name="source"/> from <paramref name="start"/>.</summary>
    public static WordRange From(ReadOnlySpan<ushort> source, int start, int count) => new(start, source.Slice(start, count).ToArray());

    public bool Equals(WordRange? other) => other is not null && Start == other.Start && Words.AsSpan().SequenceEqual(other.Words);

    public override int GetHashCode() => HashCode.Combine(Start, Words.Length);
}

/// <summary>
/// LSPC registers applied by an injection. Null members are left as the game set them. The other registers of a
/// capture (VRAM offset and modulo, palette bank, shadow, auto-animation counters) are game state and never injected.
/// </summary>
public sealed record InjectionRegisters
{
    /// <summary>Auto-animation speed (0–255), in frames per step.</summary>
    public int? AutoAnimSpeed { get; init; }

    /// <summary>Auto-animation disabled.</summary>
    public bool? AutoAnimDisabled { get; init; }

    /// <summary>Fix layer source.</summary>
    public FixSource? FixedLayerSource { get; init; }

    /// <summary>The injectable registers of a video state.</summary>
    public static InjectionRegisters From(LspcRegisters registers)
    {
        ArgumentNullException.ThrowIfNull(registers);
        return new()
        {
            AutoAnimSpeed = registers.AutoAnimSpeed,
            AutoAnimDisabled = registers.AutoAnimDisabled,
            FixedLayerSource = registers.FixedLayerSource,
        };
    }
}

/// <summary>Content of an <c>inject.bin</c> file (<c>capture-format.md</c> §7): what the plugin writes into MAME.</summary>
public sealed class InjectionData
{
    /// <summary>VRAM words to write (sorted, not overlapping); empty = VRAM untouched.</summary>
    public IReadOnlyList<WordRange> Vram { get; init; } = [];

    /// <summary>Palette RAM words to write, both banks (index 0x1000 and up = bank 1); empty = palettes untouched.</summary>
    public IReadOnlyList<WordRange> Palettes { get; init; } = [];

    /// <summary>Registers to apply, or null.</summary>
    public InjectionRegisters? Registers { get; init; }

    /// <summary>True when the VRAM ranges cover the whole VRAM.</summary>
    public bool IsFullVram => Vram.Count == 1 && Vram[0].Start == 0 && Vram[0].Words.Length == VideoState.VramWords;

    /// <summary>True when the palette ranges cover both whole banks.</summary>
    public bool IsFullPaletteRam => Palettes.Count == 1 && Palettes[0].Start == 0 && Palettes[0].Words.Length == VideoState.PaletteRamWords;

    /// <summary>Checks the bounds and order of the ranges.</summary>
    /// <exception cref="ArgumentException">A range is out of bounds or overlaps the previous one.</exception>
    public void Validate()
    {
        Check(Vram, VideoState.VramWords, "VRAM");
        Check(Palettes, VideoState.PaletteRamWords, "palette");

        static void Check(IReadOnlyList<WordRange> ranges, int limit, string what)
        {
            var previousEnd = 0;
            foreach (var r in ranges)
            {
                if (r.Start < previousEnd || r.End > limit)
                {
                    throw new ArgumentException($"The {what} range {r.Start:X4}+{r.Words.Length:X} is out of bounds or overlaps the previous one.");
                }

                previousEnd = r.End;
            }
        }
    }
}
