using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace NeoGeo.Core.Graphics;

/// <summary>
/// Minimal PNG encoder (no external dependency): 8-bit RGBA truecolor, or 8-bit indexed with PLTE + tRNS.
/// Non interlaced, every row uses the "Sub" filter, IDAT compressed with <see cref="ZLibStream"/>.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private const byte ColorTypeIndexed = 3;
    private const byte ColorTypeRgba = 6;
    private const byte FilterSub = 1;

    /// <summary>Writes <paramref name="image"/> as an 8-bit RGBA PNG.</summary>
    public static void Write(Stream stream, PixelBuffer image, CompressionLevel compression = CompressionLevel.Optimal)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(image);
        CheckSize(image.Width, image.Height);

        var stride = (image.Width * 4) + 1;
        var raw = new byte[stride * image.Height];
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.Pixels.AsSpan(y * image.Width, image.Width);
            var line = raw.AsSpan(y * stride, stride);
            line[0] = FilterSub;
            var prev = 0u; // Sub filter: left neighbour of the first pixel is 0
            for (var x = 0; x < row.Length; x++)
            {
                var c = row[x];
                var o = 1 + (x * 4);
                line[o] = (byte)((c >> 16) - (prev >> 16));
                line[o + 1] = (byte)((c >> 8) - (prev >> 8));
                line[o + 2] = (byte)(c - prev);
                line[o + 3] = (byte)((c >> 24) - (prev >> 24));
                prev = c;
            }
        }

        WriteImage(stream, image.Width, image.Height, ColorTypeRgba, raw, null, null, compression);
    }

    /// <summary>Writes <paramref name="image"/> as an 8-bit RGBA PNG file.</summary>
    public static void Write(string path, PixelBuffer image, CompressionLevel compression = CompressionLevel.Optimal)
    {
        using var stream = File.Create(path);
        Write(stream, image, compression);
    }

    /// <summary>
    /// Writes an 8-bit indexed PNG. <paramref name="indices"/> holds one palette index per pixel, row by row;
    /// <paramref name="paletteArgb"/> (1–256 entries) gives the PLTE colors and, through their alpha, the tRNS chunk
    /// (omitted when every entry is opaque). Typical use: one tile or object with one NeoGeo palette,
    /// <c>palette.Argb</c> with entry 0 made transparent.
    /// </summary>
    public static void WriteIndexed(
        Stream stream,
        int width,
        int height,
        ReadOnlySpan<byte> indices,
        ReadOnlySpan<uint> paletteArgb,
        CompressionLevel compression = CompressionLevel.Optimal)
    {
        ArgumentNullException.ThrowIfNull(stream);
        CheckSize(width, height);
        if (indices.Length != width * height)
        {
            throw new ArgumentException($"Expected {width * height} indices, got {indices.Length}.", nameof(indices));
        }

        if (paletteArgb.Length is < 1 or > 256)
        {
            throw new ArgumentException("A PNG palette has 1 to 256 entries.", nameof(paletteArgb));
        }

        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] >= paletteArgb.Length)
            {
                throw new ArgumentException($"Index {indices[i]} at pixel {i} is outside the {paletteArgb.Length}-entry palette.", nameof(indices));
            }
        }

        var plte = new byte[paletteArgb.Length * 3];
        var lastTranslucent = -1;
        for (var i = 0; i < paletteArgb.Length; i++)
        {
            var c = paletteArgb[i];
            plte[i * 3] = (byte)(c >> 16);
            plte[(i * 3) + 1] = (byte)(c >> 8);
            plte[(i * 3) + 2] = (byte)c;
            if ((c >> 24) != 0xFF)
            {
                lastTranslucent = i;
            }
        }

        byte[]? trns = null;
        if (lastTranslucent >= 0)
        {
            trns = new byte[lastTranslucent + 1];
            for (var i = 0; i < trns.Length; i++)
            {
                trns[i] = (byte)(paletteArgb[i] >> 24);
            }
        }

        var stride = width + 1;
        var raw = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            var src = indices.Slice(y * width, width);
            var line = raw.AsSpan(y * stride, stride);
            line[0] = FilterSub;
            byte prev = 0;
            for (var x = 0; x < src.Length; x++)
            {
                line[1 + x] = (byte)(src[x] - prev);
                prev = src[x];
            }
        }

        WriteImage(stream, width, height, ColorTypeIndexed, raw, plte, trns, compression);
    }

    private static void WriteImage(
        Stream stream, int width, int height, byte colorType, byte[] filtered, byte[]? plte, byte[]? trns, CompressionLevel compression)
    {
        stream.Write(Signature);

        Span<byte> ihdr = stackalloc byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr, width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr[4..], height);
        ihdr[8] = 8;          // bit depth
        ihdr[9] = colorType;
        ihdr[10] = 0;         // compression: deflate
        ihdr[11] = 0;         // filter method 0
        ihdr[12] = 0;         // no interlace
        WriteChunk(stream, "IHDR", ihdr);

        if (plte is not null)
        {
            WriteChunk(stream, "PLTE", plte);
        }

        if (trns is not null)
        {
            WriteChunk(stream, "tRNS", trns);
        }

        using (var compressed = new MemoryStream())
        {
            using (var zlib = new ZLibStream(compressed, compression, leaveOpen: true))
            {
                zlib.Write(filtered);
            }

            WriteChunk(stream, "IDAT", compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        }

        WriteChunk(stream, "IEND", []);
    }

    private static void WriteChunk(Stream stream, string type, ReadOnlySpan<byte> data)
    {
        Span<byte> header = stackalloc byte[8];
        BinaryPrimitives.WriteInt32BigEndian(header, data.Length);
        Encoding.ASCII.GetBytes(type, header[4..]);
        stream.Write(header);
        stream.Write(data);

        var crc = Crc32.Append(Crc32.Compute(header[4..]), data);
        Span<byte> crcBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crcBytes, crc);
        stream.Write(crcBytes);
    }

    private static void CheckSize(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentException($"A PNG image must have a positive size (got {width}x{height}).");
        }
    }
}
