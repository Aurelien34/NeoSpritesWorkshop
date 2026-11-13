// Generates the application icon (pixel art) in every format the packages need.
// Usage (from the repository root): dotnet run build/icon/GenerateIcon.cs [output folder]
// Default output: src/NeoSpritesWorkshop.App/Packaging. The output is deterministic: running it again must not
// change the committed files. Replace the 16x16 design below (or the generated files) to change the icon.
using System.IO.Compression;
using System.Text;

var output = args.Length > 0 ? args[0] : Path.Combine("src", "NeoSpritesWorkshop.App", "Packaging");
Directory.CreateDirectory(output);

// 16x16 design: a NeoGeo-style sprite (an invader) on a tile with a cartridge-like frame.
// '.' transparent, 'K' frame, 'B'/'b' tile background (checker), 'R' red, 'Y' yellow, 'W' white, 'D' dark.
string[] design =
[
    "..KKKKKKKKKKKK..",
    ".KBbBbBbBbBbBbK.",
    "KBbBbBbBbBbBbBbK",
    "KbBbRbBbBbBbRbBK",
    "KBbBbRbBbBbRbBbK",
    "KbBbRRRRRRRRbBbK",
    "KBbRRWDRRWDRRBbK",
    "KbRRRWDRRWDRRRBK",
    "KBRRRRRRRRRRRRbK",
    "KbRbRRRRRRRRbRBK",
    "KBRbRYYYYYYRbRbK",
    "KbRbRbBbBbBRbRBK",
    "KBbBbRRbBRRbBbBK",
    "KbBbBbBbBbBbBbBK",
    ".KbBbBbBbBbBbBK.",
    "..KKKKKKKKKKKK..",
];

var palette = new Dictionary<char, uint>
{
    ['.'] = 0x00000000,
    ['K'] = 0xFF101018,
    ['B'] = 0xFF1E2A5A,
    ['b'] = 0xFF243270,
    ['R'] = 0xFFE03C28,
    ['Y'] = 0xFFFFD040,
    ['W'] = 0xFFFFFFFF,
    ['D'] = 0xFF101018,
};

byte[] Png(int size)
{
    var scale = size / design.Length;
    var raw = new byte[size * (size * 4 + 1)];
    for (var y = 0; y < size; y++)
    {
        var row = y * (size * 4 + 1);
        raw[row] = 0; // filter: none
        for (var x = 0; x < size; x++)
        {
            var argb = palette[design[y / scale][x / scale]];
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
