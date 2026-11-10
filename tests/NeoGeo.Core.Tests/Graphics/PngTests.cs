using System.Text;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Graphics;

public class PngTests
{
    private static PixelBuffer CreateTestImage(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        var rng = new Random(1234);
        for (var i = 0; i < image.Pixels.Length; i++)
        {
            // Mix of random, transparent and repeated pixels.
            image.Pixels[i] = (i % 7) switch
            {
                0 => 0u,
                1 => 0xFF00FF00u,
                _ => (uint)rng.Next() ^ ((uint)rng.Next() << 16),
            };
        }

        return image;
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(320, 224)]
    [InlineData(17, 3)]
    public void RgbaRoundTripsPixelForPixel(int width, int height)
    {
        var image = CreateTestImage(width, height);
        using var ms = new MemoryStream();
        PngWriter.Write(ms, image);
        ms.Position = 0;
        var read = PngReader.Read(ms);

        Assert.Equal(width, read.Width);
        Assert.Equal(height, read.Height);
        Assert.Equal(image.Pixels, read.Pixels);
    }

    [Fact]
    public void IndexedRoundTripsWithTransparency()
    {
        var palette = new Palette([0x0000, 0x7FFF, 0x49CC, 0x8FFF, 0x1234, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x0F00]);
        var argb = palette.Argb.ToArray();
        argb[0] &= 0x00FFFFFF; // color 0 transparent

        const int width = 16, height = 16;
        var indices = new byte[width * height];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = (byte)((i * 5) % 16);
        }

        using var ms = new MemoryStream();
        PngWriter.WriteIndexed(ms, width, height, indices, argb);
        var bytes = ms.ToArray();
        Assert.Contains("PLTE", Encoding.ASCII.GetString(bytes));
        Assert.Contains("tRNS", Encoding.ASCII.GetString(bytes));

        var read = PngReader.Read(new MemoryStream(bytes));
        for (var i = 0; i < indices.Length; i++)
        {
            Assert.Equal(argb[indices[i]], read.Pixels[i]);
        }
    }

    [Fact]
    public void IndexedRejectsOutOfRangeIndex()
    {
        using var ms = new MemoryStream();
        Assert.Throws<ArgumentException>(() => PngWriter.WriteIndexed(ms, 1, 1, [3], [0xFF000000u, 0xFFFFFFFFu]));
    }

    [Fact]
    public void OutputIsDeterministic()
    {
        var image = CreateTestImage(64, 32);
        using var a = new MemoryStream();
        using var b = new MemoryStream();
        PngWriter.Write(a, image);
        PngWriter.Write(b, image);
        Assert.Equal(a.ToArray(), b.ToArray());
    }

    [Fact]
    public void WritesFileToDisk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"nsw-png-{Guid.NewGuid():N}.png");
        try
        {
            var image = CreateTestImage(8, 8);
            PngWriter.Write(path, image);
            Assert.Equal(image.Pixels, PngReader.Read(path).Pixels);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
