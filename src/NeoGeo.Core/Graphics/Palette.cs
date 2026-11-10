using System.Runtime.InteropServices;

namespace NeoGeo.Core.Graphics;

/// <summary>
/// An immutable NeoGeo palette of 16 colors, compared by value.
/// Color index 0 is transparent for sprites and the fix layer (the color itself is still stored).
/// </summary>
public sealed class Palette : IEquatable<Palette>
{
    /// <summary>Number of colors in a palette.</summary>
    public const int Size = 16;

    private readonly NeoColor[] _colors;
    private readonly int _hashCode;
    private uint[]? _argb;

    /// <summary>Creates a palette from exactly 16 colors (copied).</summary>
    public Palette(ReadOnlySpan<NeoColor> colors)
    {
        if (colors.Length != Size)
        {
            throw new ArgumentException($"A palette has exactly {Size} colors (got {colors.Length}).", nameof(colors));
        }

        _colors = colors.ToArray();
        _hashCode = ComputeHashCode(_colors);
    }

    /// <summary>Creates a palette from exactly 16 raw NeoGeo words (copied).</summary>
    public Palette(ReadOnlySpan<ushort> rawColors)
        : this(MemoryMarshal.Cast<ushort, NeoColor>(rawColors))
    {
    }

    /// <summary>A palette whose 16 colors are all black (<c>$0000</c>).</summary>
    public static Palette Black { get; } = new(new NeoColor[Size]);

    /// <summary>The 16 colors.</summary>
    public ReadOnlySpan<NeoColor> Colors => _colors;

    /// <summary>The 16 colors as raw words.</summary>
    public ReadOnlySpan<ushort> RawColors => MemoryMarshal.Cast<NeoColor, ushort>(_colors.AsSpan());

    /// <summary>Color at <paramref name="index"/> (0–15).</summary>
    public NeoColor this[int index] => _colors[index];

    /// <summary>
    /// The 16 colors converted with <see cref="NeoColor.ToArgb32"/>, computed once and cached (for rendering).
    /// Index 0 is returned opaque like the others; transparency is the renderer's business.
    /// </summary>
    public ReadOnlySpan<uint> Argb => _argb ??= ComputeArgb();

    /// <summary>Returns a copy of this palette with one color replaced.</summary>
    public Palette With(int index, NeoColor color)
    {
        if ((uint)index >= Size)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "A palette index is 0-15.");
        }

        Span<NeoColor> copy = stackalloc NeoColor[Size];
        _colors.CopyTo(copy);
        copy[index] = color;
        return new Palette(copy);
    }

    /// <inheritdoc/>
    public bool Equals(Palette? other) =>
        other is not null
        && (ReferenceEquals(this, other) || (_hashCode == other._hashCode && RawColors.SequenceEqual(other.RawColors)));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as Palette);

    /// <inheritdoc/>
    public override int GetHashCode() => _hashCode;

    /// <summary>Value equality.</summary>
    public static bool operator ==(Palette? left, Palette? right) => left is null ? right is null : left.Equals(right);

    /// <summary>Value inequality.</summary>
    public static bool operator !=(Palette? left, Palette? right) => !(left == right);

    /// <summary>Space-separated words, e.g. <c>$0000 $7FFF ...</c>.</summary>
    public override string ToString() => string.Join(' ', _colors);

    private uint[] ComputeArgb()
    {
        var argb = new uint[Size];
        for (var i = 0; i < Size; i++)
        {
            argb[i] = _colors[i].ToArgb32();
        }

        return argb;
    }

    private static int ComputeHashCode(NeoColor[] colors)
    {
        var hash = new HashCode();
        hash.AddBytes(MemoryMarshal.AsBytes(colors.AsSpan()));
        return hash.ToHashCode();
    }
}
