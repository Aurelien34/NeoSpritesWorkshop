using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Capture;

/// <summary>
/// Reads and writes <c>.nscap</c> capture files, format v1 (capture-format.md §3): a 16-byte header
/// (<c>"NSCAP\0\0\0"</c>, u16 version, u16 reserved, u32 chunk count) followed by chunks (FourCC, u32 length, payload),
/// all little-endian. Required chunks: <c>META</c>, <c>VRAM</c>, <c>PALR</c>, <c>REGS</c>; optional: <c>SNAP</c>.
/// Unknown chunks are skipped (and kept in <see cref="FrameCapture.ExtraChunks"/>).
/// </summary>
public static class CaptureFile
{
    /// <summary>File extension, with the dot.</summary>
    public const string Extension = ".nscap";

    /// <summary>Format version written and read by this class.</summary>
    public const int FormatVersion = 1;

    /// <summary>Header size in bytes.</summary>
    public const int HeaderSize = 16;

    public const string MetaChunk = "META";
    public const string VramChunk = "VRAM";
    public const string PaletteChunk = "PALR";
    public const string RegistersChunk = "REGS";
    public const string SnapshotChunk = "SNAP";

    private const int ChunkHeaderSize = 8;
    private const int VramBytes = VideoState.VramWords * 2;
    private const int PaletteBytes = VideoState.PaletteRamWords * 2;

    /// <summary>Magic bytes at the start of a capture file.</summary>
    public static ReadOnlySpan<byte> Magic => "NSCAP\0\0\0"u8;

    /// <summary>Reads a capture file. Errors name the file.</summary>
    /// <exception cref="CaptureFormatException">The file is not a valid capture.</exception>
    public static FrameCapture Read(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        try
        {
            return Read(data);
        }
        catch (CaptureFormatException e)
        {
            throw e.FileVersion is { } version
                ? new CaptureFormatException($"{path}: {e.Message}", version)
                : new CaptureFormatException($"{path}: {e.Message}", e.InnerException ?? e);
        }
    }

    /// <summary>Reads a capture from a stream (read to the end).</summary>
    /// <exception cref="CaptureFormatException">The content is not a valid capture.</exception>
    public static FrameCapture Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Read(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
    }

    /// <summary>Reads a capture from its bytes.</summary>
    /// <exception cref="CaptureFormatException">The content is not a valid capture.</exception>
    public static FrameCapture Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize)
        {
            throw new CaptureFormatException(
                $"Truncated capture file: the header is {HeaderSize} bytes but the file has only {data.Length}.");
        }

        if (!data[..Magic.Length].SequenceEqual(Magic))
        {
            throw new CaptureFormatException("Not a NeoSprites capture file (bad magic, expected \"NSCAP\").");
        }

        int version = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]);
        if (version != FormatVersion)
        {
            throw new CaptureFormatException(
                version > FormatVersion
                    ? $"Unsupported capture format version {version}: this application reads version {FormatVersion} (update the application)."
                    : $"Unsupported capture format version {version}: this application reads version {FormatVersion}.",
                version);
        }

        uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        var known = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var extra = new List<CaptureChunk>();
        int offset = HeaderSize;
        for (uint i = 1; i <= count; i++)
        {
            int remaining = data.Length - offset;
            if (remaining < ChunkHeaderSize)
            {
                throw new CaptureFormatException(
                    $"Truncated capture file: the header declares {count} chunks but chunk {i} is missing at offset {offset} (file size {data.Length}).");
            }

            var idBytes = data.Slice(offset, 4);
            foreach (byte b in idBytes)
            {
                if (b is < 0x20 or > 0x7E)
                {
                    throw new CaptureFormatException($"Corrupted capture file: invalid identifier for chunk {i} at offset {offset}.");
                }
            }

            string id = Encoding.ASCII.GetString(idBytes);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[(offset + 4)..]);
            offset += ChunkHeaderSize;
            if (length > (uint)(data.Length - offset))
            {
                throw new CaptureFormatException(
                    $"Truncated capture file: chunk '{id}' ({i} of {count}) declares {length} bytes at offset {offset} but only {data.Length - offset} remain.");
            }

            byte[] payload = data.Slice(offset, (int)length).ToArray();
            offset += (int)length;
            if (id is MetaChunk or VramChunk or PaletteChunk or RegistersChunk or SnapshotChunk)
            {
                if (!known.TryAdd(id, payload))
                {
                    throw new CaptureFormatException($"Corrupted capture file: duplicate '{id}' chunk.");
                }
            }
            else
            {
                extra.Add(new CaptureChunk(id, payload));
            }
        }

        if (offset != data.Length)
        {
            throw new CaptureFormatException(
                $"Corrupted capture file: {data.Length - offset} unexpected bytes after the last of the {count} declared chunks.");
        }

        var state = new VideoState();
        CopyWords(Require(known, VramChunk, VramBytes), state.Vram);
        CopyWords(Require(known, PaletteChunk, PaletteBytes), state.PaletteRam);
        var meta = ParseMeta(Require(known, MetaChunk, null));
        ParseRegisters(Require(known, RegistersChunk, null), state);
        known.TryGetValue(SnapshotChunk, out var snapshot);
        return new FrameCapture(meta, state, snapshot) { ExtraChunks = extra };
    }

    /// <summary>Writes a capture to a stream.</summary>
    public static void Write(FrameCapture capture, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(stream);
        var chunks = new List<(string Id, byte[] Payload)>
        {
            (MetaChunk, WriteMeta(capture.Meta)),
            (VramChunk, ToBytes(capture.VideoState.Vram)),
            (PaletteChunk, ToBytes(capture.VideoState.PaletteRam)),
            (RegistersChunk, WriteRegisters(capture.VideoState)),
        };
        if (capture.SnapshotPng is { } png)
        {
            chunks.Add((SnapshotChunk, png));
        }

        foreach (var chunk in capture.ExtraChunks)
        {
            if (chunk.Id.Length != 4 || chunk.Id.Any(c => c is < ' ' or > '~'))
            {
                throw new ArgumentException($"Invalid chunk identifier '{chunk.Id}': 4 printable ASCII characters expected.", nameof(capture));
            }

            if (chunk.Id is MetaChunk or VramChunk or PaletteChunk or RegistersChunk or SnapshotChunk)
            {
                throw new ArgumentException($"Extra chunk '{chunk.Id}' duplicates a standard chunk.", nameof(capture));
            }

            chunks.Add((chunk.Id, chunk.Payload));
        }

        Span<byte> header = stackalloc byte[HeaderSize];
        Magic.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], FormatVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..], (uint)chunks.Count);
        stream.Write(header);
        Span<byte> chunkHeader = stackalloc byte[ChunkHeaderSize];
        foreach (var (id, payload) in chunks)
        {
            Encoding.ASCII.GetBytes(id, chunkHeader);
            BinaryPrimitives.WriteUInt32LittleEndian(chunkHeader[4..], (uint)payload.Length);
            stream.Write(chunkHeader);
            stream.Write(payload);
        }
    }

    /// <summary>Writes a capture file atomically (<c>.tmp</c> then rename, replacing an existing file).</summary>
    public static void Write(FrameCapture capture, string path)
    {
        ArgumentNullException.ThrowIfNull(capture);
        string tmp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Write(capture, stream);
            }

            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
    }

    /// <summary>
    /// File name used by the plugin: <c>&lt;game&gt;_&lt;yyyyMMdd-HHmmss&gt;_&lt;frame&gt;.nscap</c> (UTC timestamp).
    /// </summary>
    public static string GetFileName(CaptureMeta meta, DateTimeOffset? timestamp = null)
    {
        ArgumentNullException.ThrowIfNull(meta);
        var time = (timestamp ?? meta.TimestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        return string.Create(CultureInfo.InvariantCulture, $"{meta.Game}_{time:yyyyMMdd-HHmmss}_{meta.Frame}{Extension}");
    }

    private static byte[] Require(Dictionary<string, byte[]> chunks, string id, int? size)
    {
        if (!chunks.TryGetValue(id, out var payload))
        {
            throw new CaptureFormatException($"Invalid capture file: required chunk '{id}' is missing.");
        }

        if (size is { } expected && payload.Length != expected)
        {
            throw new CaptureFormatException(
                $"Invalid capture file: chunk '{id}' must be {expected} bytes ({expected / 2} words), got {payload.Length}.");
        }

        return payload;
    }

    private static void CopyWords(ReadOnlySpan<byte> source, ushort[] target)
    {
        var words = target.AsSpan();
        MemoryMarshal.Cast<byte, ushort>(source).CopyTo(words);
        if (!BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(words, words);
        }
    }

    private static byte[] ToBytes(ushort[] words)
    {
        var bytes = new byte[words.Length * 2];
        var target = MemoryMarshal.Cast<byte, ushort>(bytes.AsSpan());
        words.AsSpan().CopyTo(target);
        if (!BitConverter.IsLittleEndian)
        {
            BinaryPrimitives.ReverseEndianness(target, target);
        }

        return bytes;
    }

    private static JsonElement ParseObject(byte[] payload, string id)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new CaptureFormatException($"Invalid capture file: chunk '{id}' must be a JSON object.");
            }

            return document.RootElement.Clone();
        }
        catch (JsonException e)
        {
            throw new CaptureFormatException($"Invalid capture file: chunk '{id}' is not valid JSON ({e.Message}).", e);
        }
    }

    private static CaptureMeta ParseMeta(byte[] payload)
    {
        var root = ParseObject(payload, MetaChunk);
        if (!root.TryGetProperty("game", out var game) || game.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(game.GetString()))
        {
            throw new CaptureFormatException($"Invalid capture file: chunk '{MetaChunk}' has no 'game'.");
        }

        var meta = new CaptureMeta(game.GetString()!)
        {
            MameVersion = root.TryGetProperty("mameVersion", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null,
            Frame = GetInteger(root, MetaChunk, "frame", 0, long.MaxValue) ?? 0,
            EmulatedTime = root.TryGetProperty("emulatedTime", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetDouble() : 0,
            TimestampUtc = root.TryGetProperty("timestampUtc", out var ts) && ts.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(ts.GetString(), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var stamp)
                ? stamp
                : null,
        };
        if (root.TryGetProperty("screen", out var screen) && screen.ValueKind == JsonValueKind.Object)
        {
            meta = meta with
            {
                ScreenWidth = (int)(GetInteger(screen, MetaChunk, "screen.width", 1, 4096, "width") ?? meta.ScreenWidth),
                ScreenHeight = (int)(GetInteger(screen, MetaChunk, "screen.height", 1, 4096, "height") ?? meta.ScreenHeight),
            };
        }

        if (root.TryGetProperty("midFrameWrites", out var writes) && writes.ValueKind != JsonValueKind.Null)
        {
            meta = meta with { MidFrameWrites = ParseMidFrameWrites(writes, meta.ScreenHeight) };
        }

        return meta;
    }

    private static MidFrameWrites ParseMidFrameWrites(JsonElement writes, int screenHeight)
    {
        if (writes.ValueKind != JsonValueKind.Object)
        {
            throw new CaptureFormatException($"Invalid capture file: 'midFrameWrites' in chunk '{MetaChunk}' must be an object.");
        }

        var vram = (int)(GetInteger(writes, MetaChunk, "midFrameWrites.vram", 0, int.MaxValue, "vram") ?? 0);
        var palette = (int)(GetInteger(writes, MetaChunk, "midFrameWrites.palette", 0, int.MaxValue, "palette") ?? 0);
        var first = GetInteger(writes, MetaChunk, "midFrameWrites.firstLine", 0, screenHeight - 1, "firstLine");
        var last = GetInteger(writes, MetaChunk, "midFrameWrites.lastLine", 0, screenHeight - 1, "lastLine");
        if (vram + (long)palette == 0 || first is null || last is null || first > last)
        {
            throw new CaptureFormatException(
                $"Invalid capture file: 'midFrameWrites' in chunk '{MetaChunk}' needs at least one write and 0 <= firstLine <= lastLine < screen height.");
        }

        return new MidFrameWrites(vram, palette, (int)first, (int)last);
    }

    private static void ParseRegisters(byte[] payload, VideoState state)
    {
        var root = ParseObject(payload, RegistersChunk);
        var regs = state.Registers;
        state.PaletteBank = (int)(GetInteger(root, RegistersChunk, "paletteBank", 0, 1) ?? 0);
        regs.ScreenShadow = GetFlag(root, "screenShadow") ?? false;
        regs.AutoAnimSpeed = (int)(GetInteger(root, RegistersChunk, "autoAnimSpeed", 0, 255) ?? 0);
        regs.AutoAnimDisabled = GetFlag(root, "autoAnimDisabled") ?? false;
        regs.AutoAnimCounter = (int)(GetInteger(root, RegistersChunk, "autoAnimCounter", 0, 255) ?? 0);
        regs.AutoAnimFrameCounter = (int)(GetInteger(root, RegistersChunk, "autoAnimFrameCounter", 0, 255) ?? 0);
        regs.FixedLayerSource = (GetInteger(root, RegistersChunk, "fixedLayerSource", 0, 255) ?? 1) != 0 ? FixSource.Game : FixSource.Bios;
        // MAME stores the modulo as a u16; the model keeps it signed.
        regs.VramModulo = (short)(ushort)(GetInteger(root, RegistersChunk, "vramModulo", short.MinValue, ushort.MaxValue) ?? 1);
        regs.VramOffset = (int)(GetInteger(root, RegistersChunk, "vramOffset", 0, ushort.MaxValue) ?? 0);
    }

    private static long? GetInteger(JsonElement obj, string chunk, string label, long min, long max, string? name = null)
    {
        if (!obj.TryGetProperty(name ?? label, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long n) || n < min || n > max)
        {
            throw new CaptureFormatException(
                $"Invalid capture file: '{label}' in chunk '{chunk}' must be an integer in [{min}, {max}], got {value.GetRawText()}.");
        }

        return n;
    }

    private static bool? GetFlag(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            JsonValueKind.Number when value.TryGetInt64(out long n) => n != 0,
            _ => throw new CaptureFormatException(
                $"Invalid capture file: '{name}' in chunk '{RegistersChunk}' must be 0/1 or a boolean, got {value.GetRawText()}."),
        };
    }

    private static byte[] WriteMeta(CaptureMeta meta)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            // Same key order as the plugin (sorted).
            w.WriteStartObject();
            w.WriteNumber("emulatedTime", meta.EmulatedTime);
            w.WriteNumber("frame", meta.Frame);
            w.WriteString("game", meta.Game);
            if (meta.MameVersion is not null)
            {
                w.WriteString("mameVersion", meta.MameVersion);
            }

            if (meta.MidFrameWrites is { } writes)
            {
                w.WriteStartObject("midFrameWrites");
                w.WriteNumber("firstLine", writes.FirstLine);
                w.WriteNumber("lastLine", writes.LastLine);
                w.WriteNumber("palette", writes.Palette);
                w.WriteNumber("vram", writes.Vram);
                w.WriteEndObject();
            }

            w.WriteStartObject("screen");
            w.WriteNumber("height", meta.ScreenHeight);
            w.WriteNumber("width", meta.ScreenWidth);
            w.WriteEndObject();
            if (meta.TimestampUtc is { } stamp)
            {
                w.WriteString("timestampUtc", stamp.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            }

            w.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static byte[] WriteRegisters(VideoState state)
    {
        var regs = state.Registers;
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteNumber("autoAnimCounter", regs.AutoAnimCounter & 0xFF);
            w.WriteNumber("autoAnimDisabled", regs.AutoAnimDisabled ? 1 : 0);
            w.WriteNumber("autoAnimFrameCounter", regs.AutoAnimFrameCounter & 0xFF);
            w.WriteNumber("autoAnimSpeed", regs.AutoAnimSpeed & 0xFF);
            w.WriteNumber("fixedLayerSource", regs.FixedLayerSource == FixSource.Game ? 1 : 0);
            w.WriteNumber("paletteBank", state.PaletteBank);
            w.WriteNumber("screenShadow", regs.ScreenShadow ? 1 : 0);
            w.WriteNumber("vramModulo", regs.VramModulo & 0xFFFF);
            w.WriteNumber("vramOffset", regs.VramOffset & 0xFFFF);
            w.WriteEndObject();
        }

        return buffer.ToArray();
    }
}
