using System.Collections;
using System.Numerics;

namespace NeoGeo.Core.Video;

/// <summary>
/// A set of hardware sprite indices (0-511) stored as a bitmap: constant-time, allocation-free membership test,
/// usable from the render loop (<see cref="RenderOptions.SpriteFilter"/>, <see cref="RenderOptions.HighlightSprites"/>).
/// Not thread-safe.
/// </summary>
public sealed class SpriteSet : IEnumerable<int>
{
    /// <summary>Number of sprite indices (SCB2-4 entries).</summary>
    public const int Capacity = VideoState.AttributeSpriteCount;

    private readonly ulong[] _bits = new ulong[Capacity / 64];

    /// <summary>Creates an empty set.</summary>
    public SpriteSet()
    {
    }

    /// <summary>Creates a set holding the given sprite indices.</summary>
    public SpriteSet(IEnumerable<int> sprites)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        foreach (var sprite in sprites)
        {
            Add(sprite);
        }
    }

    /// <summary>Creates a set holding <paramref name="count"/> consecutive sprites starting at <paramref name="first"/>.</summary>
    public static SpriteSet FromRange(int first, int count)
    {
        var set = new SpriteSet();
        set.AddRange(first, count);
        return set;
    }

    /// <summary>Number of sprites in the set.</summary>
    public int Count
    {
        get
        {
            var count = 0;
            foreach (var word in _bits)
            {
                count += BitOperations.PopCount(word);
            }

            return count;
        }
    }

    /// <summary>True when the set holds no sprite.</summary>
    public bool IsEmpty
    {
        get
        {
            foreach (var word in _bits)
            {
                if (word != 0)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>True when <paramref name="sprite"/> is in the set (false for an index outside 0-511).</summary>
    public bool Contains(int sprite) =>
        (uint)sprite < Capacity && (_bits[sprite >> 6] & (1UL << (sprite & 63))) != 0;

    /// <summary>Adds a sprite index (0-511).</summary>
    public void Add(int sprite)
    {
        Check(sprite);
        _bits[sprite >> 6] |= 1UL << (sprite & 63);
    }

    /// <summary>Adds <paramref name="count"/> consecutive sprites starting at <paramref name="first"/>.</summary>
    public void AddRange(int first, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            return;
        }

        Check(first);
        Check(first + count - 1);
        for (var sprite = first; sprite < first + count; sprite++)
        {
            _bits[sprite >> 6] |= 1UL << (sprite & 63);
        }
    }

    /// <summary>Removes a sprite index; returns true when it was present.</summary>
    public bool Remove(int sprite)
    {
        if (!Contains(sprite))
        {
            return false;
        }

        _bits[sprite >> 6] &= ~(1UL << (sprite & 63));
        return true;
    }

    /// <summary>Removes every sprite.</summary>
    public void Clear() => Array.Clear(_bits);

    /// <summary>Enumerates the sprite indices in increasing order.</summary>
    public IEnumerator<int> GetEnumerator()
    {
        for (var sprite = 0; sprite < Capacity; sprite++)
        {
            if (Contains(sprite))
            {
                yield return sprite;
            }
        }
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static void Check(int sprite)
    {
        if ((uint)sprite >= Capacity)
        {
            throw new ArgumentOutOfRangeException(nameof(sprite), sprite, "A sprite index is 0-511.");
        }
    }
}
