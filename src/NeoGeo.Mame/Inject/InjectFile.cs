using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Mame.Inject;

/// <summary>
/// <c>inject.bin</c> reader and writer (<c>capture-format.md</c> §7): same container as <c>.nscap</c> (16-byte header,
/// FourCC chunks, little-endian) with its own magic. Chunks: <c>VRAM</c> (whole VRAM, as in a capture) or <c>VRMP</c>
/// (VRAM ranges), <c>PALR</c> (both palette banks, as in a capture) or <c>PALP</c> (palette ranges), <c>REGS</c> (JSON).
/// Every chunk is optional; unknown chunks are ignored by the plugin.
/// </summary>
public static class InjectFile
{
    /// <summary>Default file name, in the exchange folder.</summary>
    public const string DefaultFileName = "inject.bin";

    /// <summary>Format version.</summary>
    public const int FormatVersion = 1;

    /// <summary>Size of the header.</summary>
    public const int HeaderSize = 16;

    /// <summary>Magic of the header (8 bytes).</summary>
    public static ReadOnlySpan<byte> Magic => "NSINJCT\0"u8;

    /// <summary>FourCC of the chunks.</summary>
    public const string VramChunk = "VRAM", VramRangesChunk = "VRMP", PaletteChunk = "PALR", PaletteRangesChunk = "PALP", RegistersChunk = "REGS";

    /// <summary>Serialises <paramref name="data"/>.</summary>
    public static byte[] ToBytes(InjectionData data)
    {
        using var stream = new MemoryStream();
        Write(data, stream);
        return stream.ToArray();
    }

    /// <summary>Writes <paramref name="data"/> to a stream.</summary>
    public static void Write(InjectionData data, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(stream);
        data.Validate();

        var chunks = new List<(string Id, byte[] Payload)>();
        if (data.IsFullVram)
        {
            chunks.Add((VramChunk, Words(data.Vram[0].Words)));
        }
        else if (data.Vram.Count > 0)
        {
            chunks.Add((VramRangesChunk, Ranges(data.Vram)));
        }

        if (data.IsFullPaletteRam)
        {
            chunks.Add((PaletteChunk, Words(data.Palettes[0].Words)));
        }
        else if (data.Palettes.Count > 0)
        {
            chunks.Add((PaletteRangesChunk, Ranges(data.Palettes)));
        }

        if (data.Registers is { } regs)
        {
            chunks.Add((RegistersChunk, Registers(regs)));
        }

        Span<byte> header = stackalloc byte[HeaderSize];
        Magic.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], FormatVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..], (uint)chunks.Count);
        stream.Write(header);
        Span<byte> chunkHeader = stackalloc byte[8];
        foreach (var (id, payload) in chunks)
        {
            Encoding.ASCII.GetBytes(id, chunkHeader);
            BinaryPrimitives.WriteUInt32LittleEndian(chunkHeader[4..], (uint)payload.Length);
            stream.Write(chunkHeader);
            stream.Write(payload);
        }
    }

    /// <summary>Writes <paramref name="data"/> to a file (<c>.tmp</c> then renamed: the plugin never reads a partial file).</summary>
    public static void Write(InjectionData data, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var bytes = ToBytes(data);
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Reads an <c>inject.bin</c> file (tests, tools).</summary>
    /// <exception cref="InvalidDataException">Invalid content.</exception>
    public static InjectionData Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize || !bytes[..8].SequenceEqual(Magic))
        {
            throw new InvalidDataException("Not an inject file (bad magic).");
        }

        var version = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        if (version != FormatVersion)
        {
            throw new InvalidDataException($"Unsupported inject file version {version}.");
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        IReadOnlyList<WordRange> vram = [], palettes = [];
        InjectionRegisters? registers = null;
        var pos = HeaderSize;
        for (var i = 0; i < count; i++)
        {
            if (pos + 8 > bytes.Length)
            {
                throw new InvalidDataException("Truncated chunk header.");
            }

            var id = Encoding.ASCII.GetString(bytes.Slice(pos, 4));
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[(pos + 4)..]);
            pos += 8;
            if (length < 0 || pos + length > bytes.Length)
            {
                throw new InvalidDataException($"Truncated chunk {id}.");
            }

            var payload = bytes.Slice(pos, length);
            pos += length;
            switch (id)
            {
                case VramChunk:
                    vram = [new WordRange(0, ReadFull(payload, VideoState.VramWords, id))];
                    break;
                case VramRangesChunk:
                    vram = ReadRanges(payload, id);
                    break;
                case PaletteChunk:
                    palettes = [new WordRange(0, ReadFull(payload, VideoState.PaletteRamWords, id))];
                    break;
                case PaletteRangesChunk:
                    palettes = ReadRanges(payload, id);
                    break;
                case RegistersChunk:
                    registers = ReadRegisters(payload);
                    break;
            }
        }

        if (pos != bytes.Length)
        {
            throw new InvalidDataException("Bytes after the last chunk.");
        }

        var data = new InjectionData { Vram = vram, Palettes = palettes, Registers = registers };
        try
        {
            data.Validate();
        }
        catch (ArgumentException e)
        {
            throw new InvalidDataException(e.Message, e);
        }

        return data;
    }

    private static byte[] Words(ReadOnlySpan<ushort> words)
    {
        var bytes = new byte[words.Length * 2];
        for (var i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), words[i]);
        }

        return bytes;
    }

    private static byte[] Ranges(IReadOnlyList<WordRange> ranges)
    {
        var bytes = new byte[ranges.Sum(r => 4 + (r.Words.Length * 2))];
        var pos = 0;
        foreach (var r in ranges)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(pos), (ushort)r.Start);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(pos + 2), (ushort)r.Words.Length);
            pos += 4;
            Words(r.Words).CopyTo(bytes, pos);
            pos += r.Words.Length * 2;
        }

        return bytes;
    }

    private static byte[] Registers(InjectionRegisters regs)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            // keys sorted, integers only, as in the REGS chunk of a capture
            w.WriteStartObject();
            if (regs.AutoAnimDisabled is { } disabled)
            {
                w.WriteNumber("autoAnimDisabled", disabled ? 1 : 0);
            }

            if (regs.AutoAnimSpeed is { } speed)
            {
                w.WriteNumber("autoAnimSpeed", Math.Clamp(speed, 0, 255));
            }

            if (regs.FixedLayerSource is { } source)
            {
                w.WriteNumber("fixedLayerSource", source == FixSource.Game ? 1 : 0);
            }

            w.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static ushort[] ReadFull(ReadOnlySpan<byte> payload, int words, string id)
    {
        if (payload.Length != words * 2)
        {
            throw new InvalidDataException($"Chunk {id} must hold {words} words.");
        }

        return ReadWords(payload);
    }

    private static ushort[] ReadWords(ReadOnlySpan<byte> payload)
    {
        var words = new ushort[payload.Length / 2];
        for (var i = 0; i < words.Length; i++)
        {
            words[i] = BinaryPrimitives.ReadUInt16LittleEndian(payload[(i * 2)..]);
        }

        return words;
    }

    private static List<WordRange> ReadRanges(ReadOnlySpan<byte> payload, string id)
    {
        var ranges = new List<WordRange>();
        var pos = 0;
        while (pos < payload.Length)
        {
            if (pos + 4 > payload.Length)
            {
                throw new InvalidDataException($"Chunk {id}: truncated range header.");
            }

            int start = BinaryPrimitives.ReadUInt16LittleEndian(payload[pos..]);
            int count = BinaryPrimitives.ReadUInt16LittleEndian(payload[(pos + 2)..]);
            pos += 4;
            if (count == 0 || pos + (count * 2) > payload.Length)
            {
                throw new InvalidDataException($"Chunk {id}: empty or truncated range.");
            }

            ranges.Add(new WordRange(start, ReadWords(payload.Slice(pos, count * 2))));
            pos += count * 2;
        }

        return ranges;
    }

    private static InjectionRegisters ReadRegisters(ReadOnlySpan<byte> payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload.ToArray());
            var root = doc.RootElement;
            int? Get(string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
            return new InjectionRegisters
            {
                AutoAnimSpeed = Get("autoAnimSpeed"),
                AutoAnimDisabled = Get("autoAnimDisabled") is { } d ? d != 0 : null,
                FixedLayerSource = Get("fixedLayerSource") is { } s ? (s != 0 ? FixSource.Game : FixSource.Bios) : null,
            };
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Invalid REGS chunk.", e);
        }
    }
}
