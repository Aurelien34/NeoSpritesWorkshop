using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Graphics;

public class PixelBufferTests
{
    private const uint Red = 0xFFFF0000;
    private const uint Blue = 0xFF0000FF;
    private const uint Clear = 0x00123456; // alpha 0, must be skipped

    private static PixelBuffer Numbered(int w, int h)
    {
        var b = new PixelBuffer(w, h);
        for (var i = 0; i < b.Pixels.Length; i++)
        {
            b.Pixels[i] = 0xFF000000u | (uint)(i + 1);
        }

        return b;
    }

    /// <summary>Straightforward reference implementation of a scaled, clipped, transparent blit.</summary>
    private static void ReferenceBlitScaled(PixelBuffer dst, PixelBuffer src, PixelRect srcRect, int x, int y, int scale)
    {
        for (var sy = srcRect.Y; sy < srcRect.Bottom; sy++)
        {
            for (var sx = srcRect.X; sx < srcRect.Right; sx++)
            {
                if (!src.Bounds.Contains(sx, sy))
                {
                    continue;
                }

                var c = src[sx, sy];
                if (c >> 24 == 0)
                {
                    continue;
                }

                for (var j = 0; j < scale; j++)
                {
                    for (var i = 0; i < scale; i++)
                    {
                        var dx = x + ((sx - srcRect.X) * scale) + i;
                        var dy = y + ((sy - srcRect.Y) * scale) + j;
                        if (dst.Bounds.Contains(dx, dy))
                        {
                            dst[dx, dy] = c;
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void ConstructionAndRows()
    {
        var b = new PixelBuffer(4, 3);
        Assert.Equal(12, b.Pixels.Length);
        b[2, 1] = Red;
        Assert.Equal(Red, b.Row(1)[2]);
        Assert.Equal(Red, b.Pixels[6]);
        Assert.Throws<ArgumentOutOfRangeException>(() => b.Row(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => b[4, 0]);
        Assert.Throws<ArgumentException>(() => new PixelBuffer(2, 2, new uint[3]));
    }

    [Fact]
    public void ClearAndFillClip()
    {
        var b = new PixelBuffer(4, 4);
        b.Clear(Blue);
        Assert.All(b.Pixels, p => Assert.Equal(Blue, p));

        b.Fill(new PixelRect(-1, 2, 3, 10), Red);
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                Assert.Equal(y >= 2 && x < 2 ? Red : Blue, b[x, y]);
            }
        }
    }

    [Fact]
    public void BlitSkipsTransparentPixels()
    {
        var src = new PixelBuffer(2, 1);
        src.Pixels[0] = Red;
        src.Pixels[1] = Clear;
        var dst = new PixelBuffer(3, 1);
        dst.Clear(Blue);

        dst.Blit(src, 1, 0);
        Assert.Equal([Blue, Red, Blue], dst.Pixels);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-2, -1)]
    [InlineData(5, 4)]
    [InlineData(7, 0)]
    [InlineData(-10, 0)]
    public void BlitClipsLikeReference(int x, int y)
    {
        var src = Numbered(5, 4);
        src.Pixels[3] = Clear;
        var rect = new PixelRect(1, -1, 3, 4);

        var expected = new PixelBuffer(8, 6);
        ReferenceBlitScaled(expected, src, rect, x, y, 1);
        var actual = new PixelBuffer(8, 6);
        actual.Blit(src, rect, x, y);
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(-3, -1, 2)]
    [InlineData(-5, 2, 3)]
    [InlineData(4, 5, 3)]
    [InlineData(1, 1, 4)]
    [InlineData(-1, -1, 1)]
    public void BlitScaledMatchesReference(int x, int y, int scale)
    {
        var src = Numbered(4, 3);
        src.Pixels[5] = Clear;
        var rect = new PixelRect(-1, 0, 4, 3);

        var expected = new PixelBuffer(11, 9);
        expected.Clear(Blue);
        ReferenceBlitScaled(expected, src, rect, x, y, scale);
        var actual = new PixelBuffer(11, 9);
        actual.Clear(Blue);
        actual.BlitScaled(src, rect, x, y, scale);
        Assert.Equal(expected.Pixels, actual.Pixels);
    }

    [Fact]
    public void CropCopiesRegion()
    {
        var src = Numbered(4, 4);
        var c = src.Crop(new PixelRect(1, 2, 2, 2));
        Assert.Equal([src[1, 2], src[2, 2], src[1, 3], src[2, 3]], c.Pixels);
        Assert.Throws<ArgumentOutOfRangeException>(() => src.Crop(new PixelRect(3, 3, 2, 1)));

        var clone = src.Clone();
        clone.Pixels[0] = 0;
        Assert.NotEqual(0u, src.Pixels[0]);
    }

    [Fact]
    public void BlitAndBlitScaledDoNotAllocate()
    {
        var src = Numbered(16, 16);
        var dst = new PixelBuffer(320, 224);
        var rect = new PixelRect(0, 0, 16, 16);

        // Warm up (JIT, tiering).
        for (var i = 0; i < 100; i++)
        {
            dst.Blit(src, 10, 10);
            dst.Blit(src, rect, -5, 220);
            dst.BlitScaled(src, 3, 3, 3);
            dst.BlitScaled(src, rect, -7, 200, 4);
            dst.Fill(rect, Red);
        }

        // A per-call allocation shows in every pass; a one-off runtime allocation (tiered JIT recompiling the method
        // mid-loop, seen on the macOS runner) does not, so one clean pass out of three is enough.
        var passes = new List<long>();
        for (var pass = 0; pass < 3 && (passes.Count == 0 || passes[^1] != 0); pass++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
            {
                dst.Blit(src, 10, 10);
                dst.Blit(src, rect, -5, 220);
                dst.BlitScaled(src, 3, 3, 3);
                dst.BlitScaled(src, rect, -7, 200, 4);
                dst.Fill(rect, Red);
            }

            passes.Add(GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(passes[^1] == 0, $"Allocated bytes per pass: {string.Join(", ", passes)}");
    }

    [Fact]
    public void PixelRectIntersect()
    {
        var a = new PixelRect(0, 0, 10, 10);
        Assert.Equal(new PixelRect(5, 5, 5, 5), a.Intersect(new PixelRect(5, 5, 20, 20)));
        Assert.True(a.Intersect(new PixelRect(20, 0, 5, 5)).IsEmpty);
        Assert.Equal(20, PixelRect.FromEdges(5, 0, 25, 1).Width);
    }
}
