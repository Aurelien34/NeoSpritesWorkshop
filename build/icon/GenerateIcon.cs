// Generates the application icon in every format the packages need, from a square source PNG (pixel art).
// Usage (from the repository root): dotnet run build/icon/GenerateIcon.cs [source.png] [output folder]
// Defaults: src/NeoSpritesWorkshop.App/Packaging/icon-source.png, output in src/NeoSpritesWorkshop.App/Packaging.
// Each size is resampled with nearest neighbour (pixels stay sharp). The output is deterministic: running it again
// must not change the committed files. To change the icon, replace icon-source.png and run the script again.
using System.IO.Compression;
using System.Text;

var packaging = Path.Combine("src", "NeoSpritesWorkshop.App", "Packaging");
var source = args.Length > 0 ? args[0] : Path.Combine(packaging, "icon-source.png");
var output = args.Length > 1 ? args[1] : packaging;
Directory.CreateDirectory(output);

var (sourceSize, sourcePixels) = DecodePng(File.ReadAllBytes(source));

// Decodes a non-interlaced, 8-bit, square PNG (indexed with optional tRNS, RGB, gray, gray+alpha or RGBA) into ARGB.
static (int Size, uint[] Pixels) DecodePng(byte[] file)
{
    int width = 0, height = 0, colorType = 0;
    byte[] palette = [], alphas = [];
    using var idat = new MemoryStream();
    for (var i = 8; i < file.Length;)
    {
        var length = (file[i] << 24) | (file[i + 1] << 16) | (file[i + 2] << 8) | file[i + 3];
        var type = Encoding.ASCII.GetString(file, i + 4, 4);
        var data = file.AsSpan(i + 8, length);
        switch (type)
        {
            case "IHDR":
                width = (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];
                height = (data[4] << 24) | (data[5] << 16) | (data[6] << 8) | data[7];
                colorType = data[9];
                if (data[8] != 8 || data[12] != 0)
                {
                    throw new InvalidDataException("Only 8-bit, non-interlaced PNG sources are supported.");
                }

                break;
            case "PLTE": palette = data.ToArray(); break;
            case "tRNS": alphas = data.ToArray(); break;
            case "IDAT": idat.Write(data); break;
        }

        i += 12 + length;
    }

    if (width != height || width == 0)
    {
        throw new InvalidDataException("The icon source must be a square PNG.");
    }

    var channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new InvalidDataException("Unsupported PNG colour type.") };
    var stride = width * channels;
    var raw = new byte[height * (stride + 1)];
    idat.Position = 0;
    using (var z = new ZLibStream(idat, CompressionMode.Decompress))
    {
        z.ReadExactly(raw);
    }

    var pixels = new uint[width * height];
    var previous = new byte[stride];
    var line = new byte[stride];
    for (var y = 0; y < height; y++)
    {
        var filter = raw[y * (stride + 1)];
        for (var x = 0; x < stride; x++)
        {
            int a = x >= channels ? line[x - channels] : 0, b = previous[x], c = x >= channels ? previous[x - channels] : 0;
            var predictor = filter switch
            {
                0 => 0,
                1 => a,
                2 => b,
                3 => (a + b) / 2,
                4 => Paeth(a, b, c),
                _ => throw new InvalidDataException("Invalid PNG filter."),
            };
            line[x] = (byte)(raw[y * (stride + 1) + 1 + x] + predictor);
        }

        for (var x = 0; x < width; x++)
        {
            var o = x * channels;
            uint r, g, bl, al = 255;
            switch (colorType)
            {
                case 3:
                    var index = line[o];
                    (r, g, bl) = (palette[index * 3], palette[index * 3 + 1], palette[index * 3 + 2]);
                    al = index < alphas.Length ? alphas[index] : 255u;
                    break;
                case 0: r = g = bl = line[o]; break;
                case 4: r = g = bl = line[o]; al = line[o + 1]; break;
                default:
                    (r, g, bl) = (line[o], line[o + 1], line[o + 2]);
                    if (colorType == 6) { al = line[o + 3]; }
                    break;
            }

            pixels[y * width + x] = al == 0 ? 0 : (al << 24) | (r << 16) | (g << 8) | bl;
        }

        (previous, line) = (line, previous);
    }

    return (width, pixels);
}

static int Paeth(int a, int b, int c)
{
    int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
    return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
}

byte[] Png(int size)
{
    var raw = new byte[size * (size * 4 + 1)];
    for (var y = 0; y < size; y++)
    {
        var row = y * (size * 4 + 1);
        raw[row] = 0; // filter: none
        for (var x = 0; x < size; x++)
        {
            // Nearest neighbour, sampled at the centre of the target pixel.
            var argb = sourcePixels[((2 * y + 1) * sourceSize / (2 * size)) * sourceSize + (2 * x + 1) * sourceSize / (2 * size)];
            var o = row + 1 + x * 4;
            raw[o] = (byte)(argb >> 16);
            raw[o + 1] = (byte)(argb >> 8);
            raw[o + 2] = (byte)argb;
            raw[o + 3] = (byte)(argb >> 24);
        }
    }

    using var ms = new MemoryStream();
    ms.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    var ihdr = new byte[13];
    WriteBe(ihdr, 0, (uint)size);
    WriteBe(ihdr, 4, (uint)size);
    ihdr[8] = 8; // bit depth
    ihdr[9] = 6; // RGBA
    Chunk(ms, "IHDR", ihdr);
    using (var z = new MemoryStream())
    {
        using (var zs = new ZLibStream(z, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zs.Write(raw);
        }

        Chunk(ms, "IDAT", z.ToArray());
    }

    Chunk(ms, "IEND", []);
    return ms.ToArray();
}

void Chunk(Stream s, string type, byte[] data)
{
    var header = new byte[8];
    WriteBe(header, 0, (uint)data.Length);
    Encoding.ASCII.GetBytes(type, 0, 4, header, 4);
    s.Write(header);
    s.Write(data);
    var crc = Crc32(header.AsSpan(4), 0xFFFFFFFF);
    crc = Crc32(data, crc) ^ 0xFFFFFFFF;
    var c = new byte[4];
    WriteBe(c, 0, crc);
    s.Write(c);
}

static uint Crc32(ReadOnlySpan<byte> data, uint crc)
{
    foreach (var b in data)
    {
        crc ^= b;
        for (var k = 0; k < 8; k++)
        {
            crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
    }

    return crc;
}

static void WriteBe(byte[] buffer, int offset, uint value)
{
    buffer[offset] = (byte)(value >> 24);
    buffer[offset + 1] = (byte)(value >> 16);
    buffer[offset + 2] = (byte)(value >> 8);
    buffer[offset + 3] = (byte)value;
}

// PNG files (window icon, Linux .desktop icon).
File.WriteAllBytes(Path.Combine(output, "icon.png"), Png(256));
File.WriteAllBytes(Path.Combine(output, "icon-512.png"), Png(512));

// Windows .ico: PNG-compressed entries (supported since Windows Vista).
int[] icoSizes = [16, 32, 48, 64, 128, 256];
using (var ico = new MemoryStream())
using (var w = new BinaryWriter(ico))
{
    var images = icoSizes.Select(Png).ToArray();
    w.Write((ushort)0);
    w.Write((ushort)1);
    w.Write((ushort)images.Length);
    var offset = 6 + 16 * images.Length;
    for (var i = 0; i < images.Length; i++)
    {
        w.Write((byte)(icoSizes[i] % 256)); // 0 means 256
        w.Write((byte)(icoSizes[i] % 256));
        w.Write((byte)0); // palette
        w.Write((byte)0);
        w.Write((ushort)1); // planes
        w.Write((ushort)32); // bits per pixel
        w.Write((uint)images[i].Length);
        w.Write((uint)offset);
        offset += images[i].Length;
    }

    foreach (var image in images)
    {
        w.Write(image);
    }

    w.Flush();
    File.WriteAllBytes(Path.Combine(output, "icon.ico"), ico.ToArray());
}

// macOS .icns: PNG entries (icp4 16, icp5 32, icp6 64, ic07 128, ic08 256, ic09 512, ic10 1024).
(string Type, int Size)[] icnsEntries =
    [("icp4", 16), ("icp5", 32), ("icp6", 64), ("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024)];
using (var icns = new MemoryStream())
{
    var body = new MemoryStream();
    foreach (var (type, size) in icnsEntries)
    {
        var png = Png(size);
        var header = new byte[8];
        Encoding.ASCII.GetBytes(type, 0, 4, header, 0);
        WriteBe(header, 4, (uint)(png.Length + 8));
        body.Write(header);
        body.Write(png);
    }

    var fileHeader = new byte[8];
    Encoding.ASCII.GetBytes("icns", 0, 4, fileHeader, 0);
    WriteBe(fileHeader, 4, (uint)(body.Length + 8));
    icns.Write(fileHeader);
    body.WriteTo(icns);
    File.WriteAllBytes(Path.Combine(output, "icon.icns"), icns.ToArray());
}

Console.WriteLine($"Icon written to {Path.GetFullPath(output)}");
