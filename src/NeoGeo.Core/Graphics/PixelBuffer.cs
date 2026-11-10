namespace NeoGeo.Core.Graphics;

/// <summary>
/// A 32-bit ARGB image (non-premultiplied, <c>0xAARRGGBB</c>), stored row by row without padding.
/// Drawing operations clip to the buffer and never allocate.
/// Transparency is binary: a source pixel with alpha 0 is skipped, any other pixel is copied as is.
/// </summary>
public sealed class PixelBuffer
{
    /// <summary>Creates a buffer filled with transparent black (0).</summary>
    public PixelBuffer(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Width = width;
        Height = height;
        Pixels = new uint[checked(width * height)];
    }

    /// <summary>Wraps an existing pixel array (not copied) of exactly <c>width * height</c> elements.</summary>
    public PixelBuffer(int width, int height, uint[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentNullException.ThrowIfNull(pixels);
        if (pixels.Length != checked(width * height))
        {
            throw new ArgumentException($"Expected {width * height} pixels, got {pixels.Length}.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>ARGB32 pixels, row by row (<c>index = y * Width + x</c>).</summary>
    public uint[] Pixels { get; }

    /// <summary>The rectangle (0, 0, Width, Height).</summary>
    public PixelRect Bounds => new(0, 0, Width, Height);

    /// <summary>Pixel at (x, y). No clipping (throws if outside).</summary>
    public uint this[int x, int y]
    {
        get => Pixels[CheckedIndex(x, y)];
        set => Pixels[CheckedIndex(x, y)] = value;
    }

    /// <summary>The pixels of row <paramref name="y"/>.</summary>
    public Span<uint> Row(int y)
    {
        if ((uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, "Row outside the buffer.");
        }

        return Pixels.AsSpan(y * Width, Width);
    }

    /// <summary>Fills the whole buffer with <paramref name="argb"/>.</summary>
    public void Clear(uint argb = 0) => Pixels.AsSpan().Fill(argb);

    /// <summary>Fills a rectangle (clipped to the buffer) with <paramref name="argb"/> (no blending).</summary>
    public void Fill(PixelRect rect, uint argb)
    {
        var r = rect.Intersect(Bounds);
        if (r.IsEmpty)
        {
            return;
        }

        for (var y = r.Y; y < r.Bottom; y++)
        {
            Pixels.AsSpan((y * Width) + r.X, r.Width).Fill(argb);
        }
    }

    /// <summary>Draws the whole of <paramref name="source"/> with its top-left corner at (x, y), skipping alpha-0 pixels.</summary>
    public void Blit(PixelBuffer source, int x, int y) => Blit(source, source.Bounds, x, y);

    /// <summary>
    /// Draws <paramref name="sourceRect"/> of <paramref name="source"/> with its top-left corner at (x, y),
    /// skipping alpha-0 pixels. The source rectangle is clipped to the source, the destination to this buffer.
    /// </summary>
    public void Blit(PixelBuffer source, PixelRect sourceRect, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(source);
        var src = sourceRect.Intersect(source.Bounds);
        x += src.X - sourceRect.X;
        y += src.Y - sourceRect.Y;

        var dst = new PixelRect(x, y, src.Width, src.Height).Intersect(Bounds);
        if (dst.IsEmpty)
        {
            return;
        }

        var sx = src.X + (dst.X - x);
        var sy = src.Y + (dst.Y - y);
        var srcPixels = source.Pixels;
        for (var row = 0; row < dst.Height; row++)
        {
            var from = srcPixels.AsSpan(((sy + row) * source.Width) + sx, dst.Width);
            var to = Pixels.AsSpan(((dst.Y + row) * Width) + dst.X, dst.Width);
            for (var i = 0; i < from.Length; i++)
            {
                var c = from[i];
                if ((c & 0xFF000000u) != 0)
                {
                    to[i] = c;
                }
            }
        }
    }

    /// <summary>
    /// Draws the whole of <paramref name="source"/> magnified by an integer <paramref name="scale"/> (nearest neighbour),
    /// top-left corner at (x, y), skipping alpha-0 pixels.
    /// </summary>
    public void BlitScaled(PixelBuffer source, int x, int y, int scale) => BlitScaled(source, source.Bounds, x, y, scale);

    /// <summary>
    /// Draws <paramref name="sourceRect"/> of <paramref name="source"/> magnified by an integer <paramref name="scale"/>
    /// (nearest neighbour, each source pixel becomes a <c>scale × scale</c> block) with its top-left corner at (x, y),
    /// skipping alpha-0 pixels. Clipped like <see cref="Blit(PixelBuffer, PixelRect, int, int)"/>.
    /// </summary>
    public void BlitScaled(PixelBuffer source, PixelRect sourceRect, int x, int y, int scale)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        if (scale == 1)
        {
            Blit(source, sourceRect, x, y);
            return;
        }

        var src = sourceRect.Intersect(source.Bounds);
        x += (src.X - sourceRect.X) * scale;
        y += (src.Y - sourceRect.Y) * scale;

        var dst = new PixelRect(x, y, src.Width * scale, src.Height * scale).Intersect(Bounds);
        if (dst.IsEmpty)
        {
            return;
        }

        var srcPixels = source.Pixels;
        var firstColumn = (dst.X - x) / scale;
        var firstRepeat = scale - ((dst.X - x) % scale);
        for (var dy = dst.Y; dy < dst.Bottom; dy++)
        {
            var sy = src.Y + ((dy - y) / scale);
            var from = srcPixels.AsSpan((sy * source.Width) + src.X, src.Width);
            var to = Pixels.AsSpan((dy * Width) + dst.X, dst.Width);
            var sx = firstColumn;
            var repeat = firstRepeat;
            for (var i = 0; i < to.Length; i++)
            {
                var c = from[sx];
                if ((c & 0xFF000000u) != 0)
                {
                    to[i] = c;
                }

                if (--repeat == 0)
                {
                    repeat = scale;
                    sx++;
                }
            }
        }
    }

    /// <summary>Returns a new buffer holding a copy of <paramref name="rect"/>, which must lie inside this buffer.</summary>
    public PixelBuffer Crop(PixelRect rect)
    {
        if (rect.Width < 0 || rect.Height < 0 || !Bounds.Contains(rect))
        {
            throw new ArgumentOutOfRangeException(nameof(rect), rect, "The crop rectangle must lie inside the buffer.");
        }

        var result = new PixelBuffer(rect.Width, rect.Height);
        for (var row = 0; row < rect.Height; row++)
        {
            Pixels.AsSpan(((rect.Y + row) * Width) + rect.X, rect.Width).CopyTo(result.Pixels.AsSpan(row * rect.Width, rect.Width));
        }

        return result;
    }

    /// <summary>Returns a deep copy of this buffer.</summary>
    public PixelBuffer Clone() => new(Width, Height, (uint[])Pixels.Clone());

    private int CheckedIndex(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"Pixel ({x}, {y}) is outside the {Width}x{Height} buffer.");
        }

        return (y * Width) + x;
    }
}
