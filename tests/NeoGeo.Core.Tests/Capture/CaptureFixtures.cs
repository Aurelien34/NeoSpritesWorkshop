using System.Buffers.Binary;
using System.Text;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Capture;

/// <summary>Synthetic captures and raw chunk manipulation.</summary>
internal static class CaptureFixtures
{
    public static FrameCapture CreateCapture(int seed, byte[]? snapshot = null)
    {
        var random = new Random(seed);
        var state = new VideoState { PaletteBank = seed & 1 };
        for (int i = 0; i < state.Vram.Length; i++)
        {
            state.Vram[i] = (ushort)random.Next(0x10000);
        }

        for (int i = 0; i < state.PaletteRam.Length; i++)
        {
            state.PaletteRam[i] = (ushort)random.Next(0x10000);
        }

        var regs = state.Registers;
        regs.AutoAnimSpeed = random.Next(256);
        regs.AutoAnimDisabled = random.Next(2) == 1;
        regs.AutoAnimCounter = random.Next(256);
        regs.AutoAnimFrameCounter = random.Next(256);
        regs.FixedLayerSource = random.Next(2) == 1 ? FixSource.Bios : FixSource.Game;
        regs.VramModulo = random.Next(short.MinValue, short.MaxValue + 1);
        regs.VramOffset = random.Next(0x10000);
        regs.ScreenShadow = random.Next(2) == 1;
        var meta = new CaptureMeta("game" + seed)
        {
            MameVersion = "0.276",
            Frame = random.Next(),
            EmulatedTime = random.NextDouble() * 1000,
            TimestampUtc = new DateTimeOffset(2026, 11, 11, 12, 34, 56, TimeSpan.Zero),
            ScreenWidth = 320,
            ScreenHeight = 224,
        };
        return new FrameCapture(meta, state, snapshot);
    }

    public static byte[] ToBytes(FrameCapture capture)
    {
        using var stream = new MemoryStream();
        CaptureFile.Write(capture, stream);
        return stream.ToArray();
    }

    /// <summary>Builds a capture file from raw chunks, as the Lua plugin does with <c>string.pack</c>.</summary>
    public static byte[] Build(IReadOnlyList<(string Id, byte[] Payload)> chunks)
    {
        using var stream = new MemoryStream();
        var header = new byte[16];
        "NSCAP\0\0\0"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)chunks.Count);
        stream.Write(header);
        foreach (var (id, payload) in chunks)
        {
            var chunkHeader = new byte[8];
            Encoding.ASCII.GetBytes(id, chunkHeader);
            BinaryPrimitives.WriteUInt32LittleEndian(chunkHeader.AsSpan(4), (uint)payload.Length);
            stream.Write(chunkHeader);
            stream.Write(payload);
        }

        return stream.ToArray();
    }

    public static List<(string Id, byte[] Payload)> Chunks(byte[] file)
    {
        var list = new List<(string, byte[])>();
        int offset = 16;
        while (offset < file.Length)
        {
            string id = Encoding.ASCII.GetString(file, offset, 4);
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset + 4));
            list.Add((id, file.AsSpan(offset + 8, length).ToArray()));
            offset += 8 + length;
        }

        return list;
    }

    public static string[] ChunkIds(byte[] file) => [.. Chunks(file).Select(c => c.Id)];

    public static string ChunkText(byte[] file, string id) => Encoding.UTF8.GetString(Chunks(file).Single(c => c.Id == id).Payload);
}
