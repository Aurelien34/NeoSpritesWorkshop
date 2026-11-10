using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Graphics;

/// <summary>
/// Test-only minimal PNG decoder: 8-bit RGBA, RGB or indexed (PLTE/tRNS), non interlaced, all five filters.
/// Verifies chunk CRCs. Used to compare written PNGs and MAME reference snapshots.
/// </summary>
internal static class PngReader
{
    public static PixelBuffer Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    public static PixelBuffer Read(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var data = ms.ToArray().AsSpan();

        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (!data.StartsWith(signature))
        {
            throw new InvalidDataException("Not a PNG file.");
        }

        int width = 0, height = 0, colorType = -1;
        byte[]? plte = null, trns = null;
        using var idat = new MemoryStream();
        var pos = 8;
        var ended = false;
        while (!ended)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(data[pos..]);
            var type = Encoding.ASCII.GetString(data.Slice(pos + 4, 4));
            var body = data.Slice(pos + 8, length);
            var crc = BinaryPrimitives.ReadUInt32BigEndian(data[(pos + 8 + length)..]);
            if (crc != Crc32.Compute(data.Slice(pos + 4, length + 4)))
            {
                throw new InvalidDataException($"Bad CRC in chunk {type}.");
            }

            switch (type)
            {
                case "IHDR":
                    width = BinaryPrimitives.ReadInt32BigEndian(body);
                    height = BinaryPrimitives.ReadInt32BigEndian(body[4..]);
                    colorType = body[9];
                    if (body[8] != 8 || body[12] != 0 || colorType is not (2 or 3 or 6))
                    {
                        throw new NotSupportedException("Only 8-bit non-interlaced RGB, RGBA or indexed PNGs are supported.");
                    }

                    break;
                case "PLTE":
                    plte = body.ToArray();
                    break;
                case "tRNS":
                    trns = body.ToArray();
                    break;
                case "IDAT":
                    idat.Write(body);
                    break;
                case "IEND":
                    ended = true;
                    break;
            }

            pos += 12 + length;
        }

        var bpp = colorType switch { 2 => 3, 6 => 4, _ => 1 };
        var stride = width * bpp;
        var raw = new byte[(stride + 1) * height];
        idat.Position = 0;
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress))
        {
            zlib.ReadExactly(raw);
        }

        var image = new PixelBuffer(width, height);
        var prev = new byte[stride];
        var cur = new byte[stride];
        for (var y = 0; y < height; y++)
        {
            var line = raw.AsSpan(y * (stride + 1), stride + 1);
            Unfilter(line[0], line[1..], prev, cur, bpp);
            var row = image.Row(y);
            for (var x = 0; x < width; x++)
            {
                row[x] = colorType switch
                {
                    6 => Argb(cur[(x * 4) + 3], cur[x * 4], cur[(x * 4) + 1], cur[(x * 4) + 2]),
                    2 => Argb(255, cur[x * 3], cur[(x * 3) + 1], cur[(x * 3) + 2]),
                    _ => Argb(
                        trns is not null && cur[x] < trns.Length ? trns[cur[x]] : (byte)255,
                        plte![cur[x] * 3], plte[(cur[x] * 3) + 1], plte[(cur[x] * 3) + 2]),
                };
            }

            (prev, cur) = (cur, prev);
        }

        return image;
    }

    private static uint Argb(byte a, byte r, byte g, byte b) => ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b;

    private static void Unfilter(byte filter, ReadOnlySpan<byte> src, byte[] prev, byte[] cur, int bpp)
    {
        for (var i = 0; i < src.Length; i++)
        {
            int a = i >= bpp ? cur[i - bpp] : 0;
            int b = prev[i];
            int c = i >= bpp ? prev[i - bpp] : 0;
            var predictor = filter switch
            {
                0 => 0,
                1 => a,
                2 => b,
                3 => (a + b) / 2,
                4 => Paeth(a, b, c),
                _ => throw new InvalidDataException($"Unknown filter {filter}."),
            };
            cur[i] = (byte)(src[i] + predictor);
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }
}
