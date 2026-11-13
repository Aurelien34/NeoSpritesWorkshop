using System.Text;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Golden;

/// <summary>Pixel comparison of a rendered frame with the MAME snapshot, and the difference image.</summary>
internal static class GoldenComparer
{
    /// <summary>Number of pixels whose RGB differ (alpha ignored: the MAME PNG is opaque RGB).</summary>
    public static int CountDifferences(PixelBuffer expected, PixelBuffer actual)
    {
        var count = 0;
        for (var i = 0; i < expected.Pixels.Length; i++)
        {
            if (((expected.Pixels[i] ^ actual.Pixels[i]) & 0xFFFFFF) != 0)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Rows that contain differences, as ranges (<c>"51-75, 8-15"</c>), with the X extent of each range.</summary>
    public static string DescribeRows(PixelBuffer expected, PixelBuffer actual)
    {
        var text = new StringBuilder();
        int start = -1, minX = int.MaxValue, maxX = -1;
        for (var y = 0; y <= expected.Height; y++)
        {
            int rowMin = int.MaxValue, rowMax = -1;
            if (y < expected.Height)
            {
                for (var x = 0; x < expected.Width; x++)
                {
                    var i = (y * expected.Width) + x;
                    if (((expected.Pixels[i] ^ actual.Pixels[i]) & 0xFFFFFF) != 0)
                    {
                        rowMin = Math.Min(rowMin, x);
                        rowMax = x;
                    }
                }
            }

            if (rowMax >= 0)
            {
                start = start < 0 ? y : start;
                minX = Math.Min(minX, rowMin);
                maxX = Math.Max(maxX, rowMax);
            }
            else if (start >= 0)
            {
                text.Append(text.Length > 0 ? "; " : "").Append($"rows {start}-{y - 1} x {minX}-{maxX}");
                (start, minX, maxX) = (-1, int.MaxValue, -1);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Writes MAME | renderer | differences side by side (differences in red over a dimmed MAME picture).
    /// </summary>
    public static void WriteDiffPng(string path, PixelBuffer expected, PixelBuffer actual)
    {
        int w = expected.Width, h = expected.Height;
        var image = new PixelBuffer(w * 3, h);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var e = expected.Pixels[(y * w) + x] | 0xFF000000;
                var a = actual.Pixels[(y * w) + x] | 0xFF000000;
                image[x, y] = e;
                image[x + w, y] = a;
                image[x + (2 * w), y] = ((e ^ a) & 0xFFFFFF) != 0 ? 0xFFFF0000 : Dim(e);
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        PngWriter.Write(path, image);
    }

    private static uint Dim(uint argb)
    {
        var luma = ((((argb >> 16) & 0xFF) * 3) + (((argb >> 8) & 0xFF) * 6) + (argb & 0xFF)) / 10 / 3;
        return 0xFF000000 | (luma << 16) | (luma << 8) | luma;
    }
}
