using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Extraction;

/// <summary>
/// Turns the hardware sprites of a <see cref="VideoState"/> into <see cref="HardwareObject"/>s (sticky chains,
/// optionally merged with their neighbours) and finds the objects under a point or a rectangle.
/// </summary>
public static class ObjectExtractor
{
    // Tiles (bit n = SCB1 tile n) read by the hardware for a (size, vertical zoom) pair, computed on demand.
    // Bit 32 marks a computed entry; 64-bit reads and writes are atomic, and racing threads write the same value.
    private static readonly ulong[] TileMaskCache = new ulong[64 * 256];

    /// <summary>Extracts the objects of a state, without transparency information.</summary>
    public static IReadOnlyList<HardwareObject> Extract(VideoState state, ExtractionOptions? options = null) =>
        Extract(state, options, null);

    /// <summary>
    /// Extracts the objects of a state, in the order of their first sprite.
    /// </summary>
    /// <param name="state">The video state (not modified).</param>
    /// <param name="options">Options (null: <see cref="ExtractionOptions.Default"/>).</param>
    /// <param name="tiles">Sprite tiles, used to compute <see cref="HardwareObject.IsEmpty"/> (null: unknown).</param>
    public static IReadOnlyList<HardwareObject> Extract(VideoState state, ExtractionOptions? options, SpriteTileSet? tiles)
    {
        ArgumentNullException.ThrowIfNull(state);
        options ??= ExtractionOptions.Default;
        int count = options.SpriteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, VideoState.Scb1SpriteCount, nameof(options));

        var vram = state.Vram;
        var chains = new List<Chain>(count);

        // Native sticky chains: a head (no sticky bit, or sprite 0) followed by its sticky sprites.
        int s = 0;
        while (s < count)
        {
            int first = s;
            ushort scb3 = vram[VideoState.Scb3Base + first];
            bool headless = (scb3 & 0x40) != 0; // only possible for sprite 0
            s++;
            while (s < count && (vram[VideoState.Scb3Base + s] & 0x40) != 0)
            {
                s++;
            }

            int size = headless ? 0 : scb3 & 0x3F;
            if (size == 0 && options.IgnoreZeroHeight)
            {
                continue;
            }

            chains.Add(new Chain(
                first,
                s - first,
                vram[VideoState.Scb4Base + first] >> 7,
                headless ? 0 : SpriteAttributes.YOrigin - (scb3 >> 7),
                size,
                vram[VideoState.Scb2Base + first] & 0xFF,
                ChainWidth(vram, first, s - first)));
        }

        List<int[]> groups = options.MergeNeighbours ? MergeNeighbours(vram, chains) : NativeGroups(chains);

        var headOf = new Chain[count];
        foreach (var c in chains)
        {
            headOf[c.First] = c;
        }

        var result = new List<HardwareObject>(groups.Count);
        foreach (var sprites in groups)
        {
            var obj = Build(vram, sprites, headOf[sprites[0]], tiles);
            if (options.IgnoreOffscreen && obj.Visibility == ObjectVisibility.Offscreen)
            {
                continue;
            }

            if (options.IgnoreEmpty && obj.IsEmpty == true)
            {
                continue;
            }

            result.Add(obj);
        }

        return result;
    }

    /// <summary>
    /// Finds the topmost object at a point. With a rendered <paramref name="frame"/> (same area as the coordinates),
    /// uses its <see cref="FrameBuffer.OwnerSprite"/> (exact, transparent pixels excluded); otherwise the bounding
    /// rectangles, coordinates taken modulo 512, the column of the highest sprite index winning.
    /// </summary>
    public static HardwareObject? FindAt(IReadOnlyList<HardwareObject> objects, int x, int y, FrameBuffer? frame = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (frame is not null)
        {
            if ((uint)x >= (uint)frame.Width || (uint)y >= (uint)frame.Height)
            {
                return null;
            }

            int owner = frame.OwnerSprite[(y * frame.Width) + x];
            if (owner == FrameBuffer.NoSprite)
            {
                return null;
            }

            foreach (var obj in objects)
            {
                if (obj.Contains(owner))
                {
                    return obj;
                }
            }

            return null;
        }

        HardwareObject? best = null;
        int bestSprite = -1;
        foreach (var obj in objects)
        {
            int sprite = obj.SpriteAt(x, y);
            if (sprite > bestSprite)
            {
                bestSprite = sprite;
                best = obj;
            }
        }

        return best;
    }

    /// <summary>
    /// Finds the objects in a rectangle, in list order. With a rendered <paramref name="frame"/>, an object is found when
    /// one of its visible pixels is in the rectangle (clipped to the frame); otherwise when its bounding rectangle
    /// intersects it (modulo 512).
    /// </summary>
    public static IReadOnlyList<HardwareObject> FindInRect(IReadOnlyList<HardwareObject> objects, PixelRect rect, FrameBuffer? frame = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var found = new List<HardwareObject>();
        if (frame is not null)
        {
            Span<bool> present = stackalloc bool[VideoState.AttributeSpriteCount];
            int x0 = Math.Max(rect.X, 0);
            int y0 = Math.Max(rect.Y, 0);
            int x1 = Math.Min(rect.X + rect.Width, frame.Width);
            int y1 = Math.Min(rect.Y + rect.Height, frame.Height);
            var owners = frame.OwnerSprite;
            for (int y = y0; y < y1; y++)
            {
                int row = y * frame.Width;
                for (int x = x0; x < x1; x++)
                {
                    int owner = owners[row + x];
                    if (owner < present.Length)
                    {
                        present[owner] = true;
                    }
                }
            }

            foreach (var obj in objects)
            {
                foreach (int sprite in obj.Sprites)
                {
                    if (present[sprite])
                    {
                        found.Add(obj);
                        break;
                    }
                }
            }

            return found;
        }

        foreach (var obj in objects)
        {
            if (obj.Intersects(rect))
            {
                found.Add(obj);
            }
        }

        return found;
    }

    /// <summary>
    /// Bit mask of the SCB1 tiles (bit n = tile n, 0-31) that the hardware reads for a column of the given size
    /// (raw SCB3 field, 0-63) and vertical zoom (0-255), following MAME's <c>draw_sprites</c> and the standard L0 table.
    /// </summary>
    public static uint GetUsedTileMask(int size, int zoomV)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)size, 63u, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)zoomV, 255u, nameof(zoomV));
        int key = (size << 8) | zoomV;
        ulong cached = Volatile.Read(ref TileMaskCache[key]);
        if (cached != 0)
        {
            return (uint)cached;
        }

        uint mask = ComputeTileMask(size, zoomV);
        Volatile.Write(ref TileMaskCache[key], mask | (1UL << 32));
        return mask;
    }

    private static uint ComputeTileMask(int size, int zoomV)
    {
        int height = size == 0 ? 0 : size >= 32 ? 512 : size * 16;
        var zoom = ZoomRom.Default.Data;
        uint mask = 0;
        for (int line = 0; line < height; line++)
        {
            // Same steps as LspcRenderer (MAME draw_sprites l.344-371).
            int zoomLine = line & 0xFF;
            bool invert = (line & 0x100) != 0;
            if (invert)
            {
                zoomLine ^= 0xFF;
            }

            if (size > 0x20)
            {
                zoomLine %= (zoomV + 1) << 1;
                if (zoomLine > zoomV)
                {
                    zoomLine = ((zoomV + 1) << 1) - 1 - zoomLine;
                    invert = !invert;
                }
            }

            int tile = zoom[(zoomV << 8) | zoomLine] >> 4;
            if (invert)
            {
                tile ^= 0x1F;
            }

            mask |= 1u << tile;
        }

        return mask;
    }

    private static int ChainWidth(ushort[] vram, int first, int count)
    {
        int width = 0;
        for (int i = first; i < first + count; i++)
        {
            width += ((vram[VideoState.Scb2Base + i] >> 8) & 0x0F) + 1;
        }

        return Math.Min(width, 512);
    }

    private static List<int[]> NativeGroups(List<Chain> chains)
    {
        var groups = new List<int[]>(chains.Count);
        foreach (var c in chains)
        {
            groups.Add(c.Sprites());
        }

        return groups;
    }

    /// <summary>
    /// Same semantics as the old tool (<c>SpriteManager.MergeNeighbours</c>), with the real column widths and the
    /// vertical zoom checked:
    /// 1. in index order, an object whose first column is right after the previous object (X contiguous modulo 512,
    ///    same Y, same size, same vertical zoom) is appended to it;
    /// 2. the remaining single sprites are chained by position (hash lookup of the right neighbour, wrap included).
    /// Objects are returned in the order of their first sprite.
    /// </summary>
    private static List<int[]> MergeNeighbours(ushort[] vram, List<Chain> chains)
    {
        // Pass 1: consecutive objects (index order).
        var merged = new List<List<int>>();
        var heads = new List<Chain>();
        var widths = new List<int>();
        foreach (var c in chains)
        {
            int last = heads.Count - 1;
            if (last >= 0 && SameRow(heads[last], c) && ((heads[last].X + widths[last]) & 0x1FF) == c.X && widths[last] + c.Width <= 512)
            {
                merged[last].AddRange(c.Sprites());
                widths[last] += c.Width;
                continue;
            }

            var list = new List<int>(c.Count);
            list.AddRange(c.Sprites());
            merged.Add(list);
            heads.Add(c);
            widths.Add(c.Width);
        }

        // Pass 2: single sprites, chained with their right neighbour found by position.
        var singles = new List<int>();
        for (int i = 0; i < merged.Count; i++)
        {
            if (merged[i].Count == 1)
            {
                singles.Add(i);
            }
        }

        var groups = new List<int[]>(merged.Count);
        for (int i = 0; i < merged.Count; i++)
        {
            if (merged[i].Count > 1)
            {
                groups.Add([.. merged[i]]);
            }
        }

        if (singles.Count > 0)
        {
            var byPosition = new Dictionary<long, int>(singles.Count);
            foreach (int i in singles)
            {
                byPosition.TryAdd(PositionKey(heads[i], heads[i].X), i);
            }

            var next = new Dictionary<int, int>();
            var hasPrevious = new HashSet<int>();
            foreach (int i in singles)
            {
                var h = heads[i];
                if (byPosition.TryGetValue(PositionKey(h, (h.X + h.Width) & 0x1FF), out int j) && j != i && hasPrevious.Add(j))
                {
                    next[i] = j;
                }
            }

            var visited = new HashSet<int>();
            foreach (int i in singles)
            {
                if (!hasPrevious.Contains(i))
                {
                    groups.Add(Walk(i, next, visited, heads));
                }
            }

            // What is left forms rings around the plane: start each one at its lowest sprite.
            foreach (int i in singles)
            {
                if (!visited.Contains(i))
                {
                    groups.Add(Walk(i, next, visited, heads));
                }
            }
        }

        groups.Sort(static (a, b) => a[0].CompareTo(b[0]));
        return groups;
    }

    private static int[] Walk(int start, Dictionary<int, int> next, HashSet<int> visited, List<Chain> heads)
    {
        var sprites = new List<int>();
        int width = 0;
        int i = start;
        while (visited.Add(i))
        {
            if (width + heads[i].Width > 512)
            {
                visited.Remove(i);
                break;
            }

            sprites.Add(heads[i].First);
            width += heads[i].Width;
            if (!next.TryGetValue(i, out i))
            {
                break;
            }
        }

        return [.. sprites];
    }

    private static bool SameRow(Chain a, Chain b) =>
        ((a.Y - b.Y) & 0x1FF) == 0 && a.Size == b.Size && a.ZoomV == b.ZoomV;

    private static long PositionKey(Chain c, int x) =>
        ((long)(c.Y & 0x1FF) << 24) | ((long)c.Size << 18) | ((long)c.ZoomV << 10) | (uint)(x & 0x1FF);

    private static HardwareObject Build(ushort[] vram, int[] sprites, Chain head, SpriteTileSet? tiles)
    {
        // Every group starts with the head of a native chain, which gives Y, size and vertical zoom (sticky inheritance).
        int size = head.Size;
        int zoomV = head.ZoomV;
        var zoomH = new int[sprites.Length];
        int width = 0;
        bool merged = head.Count != sprites.Length;
        for (int c = 0; c < sprites.Length; c++)
        {
            zoomH[c] = (vram[VideoState.Scb2Base + sprites[c]] >> 8) & 0x0F;
            width += zoomH[c] + 1;
            if (c > 0 && sprites[c] != sprites[c - 1] + 1)
            {
                merged = true;
            }
        }

        uint used = GetUsedTileMask(size, zoomV);
        int tileCount = Math.Min(size, 32);
        bool beyond = tileCount < 32 && (used >> tileCount) != 0;
        bool? empty = tiles is null ? null : IsTransparent(vram, sprites, used, tiles);
        return new HardwareObject(sprites, zoomH, head.X, head.Y, size, zoomV, Math.Min(width, 512), merged, beyond, empty);
    }

    private static bool IsTransparent(ushort[] vram, int[] sprites, uint used, SpriteTileSet tiles)
    {
        foreach (int sprite in sprites)
        {
            uint mask = used;
            while (mask != 0)
            {
                int t = System.Numerics.BitOperations.TrailingZeroCount(mask);
                mask &= mask - 1;
                int address = (sprite << 6) | (t << 1);
                int attributes = vram[address + 1];
                int code = ((attributes << 12) & 0xF0000) | vram[address];
                int frames = (attributes & 8) != 0 ? 8 : (attributes & 4) != 0 ? 4 : 1;
                int baseCode = code & ~(frames - 1);
                for (int f = 0; f < frames; f++)
                {
                    int tile = frames == 1 ? code : baseCode | f;
                    if (tiles.GetTilePixels(tile).ContainsAnyExcept((byte)0))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private readonly record struct Chain(int First, int Count, int X, int Y, int Size, int ZoomV, int Width)
    {
        public int[] Sprites()
        {
            var sprites = new int[Count];
            for (int i = 0; i < Count; i++)
            {
                sprites[i] = First + i;
            }

            return sprites;
        }
    }
}
