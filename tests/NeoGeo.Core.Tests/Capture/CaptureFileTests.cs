using System.Buffers.Binary;
using System.Text;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Project;
using NeoGeo.Core.Tests.Rom.Sources;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Capture;

public sealed class CaptureFileTests
{
    [Fact]
    public void WriteThenRead_RoundTripsEverything()
    {
        var original = CaptureFixtures.CreateCapture(seed: 1, snapshot: [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);
        original = new FrameCapture(original.Meta, original.VideoState, original.SnapshotPng)
        {
            ExtraChunks = [new CaptureChunk("XTRA", [9, 8, 7])],
        };

        var read = CaptureFile.Read(CaptureFixtures.ToBytes(original));

        Assert.Equal(original.Meta, read.Meta);
        Assert.Equal(original.VideoState.Vram, read.VideoState.Vram);
        Assert.Equal(original.VideoState.PaletteRam, read.VideoState.PaletteRam);
        Assert.Equal(original.VideoState.PaletteBank, read.VideoState.PaletteBank);
        Assert.Equal(original.VideoState.Registers, read.VideoState.Registers);
        Assert.Equal(original.SnapshotPng, read.SnapshotPng);
        var extra = Assert.Single(read.ExtraChunks);
        Assert.Equal("XTRA", extra.Id);
        Assert.Equal([9, 8, 7], extra.Payload);
    }

    [Fact]
    public void WriteThenRead_WithoutSnapshot_HasNullSnapshot()
    {
        var read = CaptureFile.Read(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 2)));

        Assert.Null(read.SnapshotPng);
        Assert.Empty(read.ExtraChunks);
    }

    [Fact]
    public void Write_HeaderAndChunkOrder_FollowTheFormat()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 3, snapshot: [1]));

        Assert.Equal("NSCAP\0\0\0"u8.ToArray(), bytes[..8]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(8)));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(10)));
        Assert.Equal(5u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12)));
        Assert.Equal(["META", "VRAM", "PALR", "REGS", "SNAP"], CaptureFixtures.ChunkIds(bytes));
    }

    [Fact]
    public void Read_NegativeModulo_IsStoredAsU16AndReadBackSigned()
    {
        var capture = CaptureFixtures.CreateCapture(seed: 4);
        capture.VideoState.Registers.VramModulo = -32;

        var bytes = CaptureFixtures.ToBytes(capture);

        Assert.Contains("\"vramModulo\":65504", CaptureFixtures.ChunkText(bytes, "REGS"));
        Assert.Equal(-32, CaptureFile.Read(bytes).VideoState.Registers.VramModulo);
    }

    [Fact]
    public void Read_FileWrittenByThePlugin_IsDecoded()
    {
        // Byte-for-byte what nsworkshop/capture.lua writes: string.pack header and chunks, sorted JSON keys, the
        // registers as raw MAME save item values, words in host (little-endian) order.
        var vram = new byte[0x11000];
        vram[0] = 0x34;
        vram[1] = 0x12; // VRAM[0] = 0x1234
        vram[^2] = 0xCD;
        vram[^1] = 0xAB; // VRAM[0x87FF] = 0xABCD
        var palr = new byte[0x4000];
        BinaryPrimitives.WriteUInt16LittleEndian(palr.AsSpan(0x2000 + 0x1FFE), 0x4110); // bank 1 backdrop
        var chunks = new List<(string, byte[])>
        {
            ("META", Encoding.UTF8.GetBytes("""{"emulatedTime":12.516666666666667,"frame":751,"game":"pbobblen","mameVersion":"0.276","screen":{"height":224,"width":320},"timestampUtc":"2026-11-11T22:12:54Z"}""")),
            ("VRAM", vram),
            ("PALR", palr),
            ("REGS", Encoding.UTF8.GetBytes("""{"autoAnimCounter":13,"autoAnimDisabled":1,"autoAnimFrameCounter":55,"autoAnimSpeed":64,"fixedLayerSource":0,"paletteBank":1,"screenShadow":1,"vramModulo":0,"vramOffset":33280}""")),
        };

        var capture = CaptureFile.Read(CaptureFixtures.Build(chunks));

        Assert.Equal("pbobblen", capture.Meta.Game);
        Assert.Equal("0.276", capture.Meta.MameVersion);
        Assert.Equal(751, capture.Meta.Frame);
        Assert.Equal(12.516666666666667, capture.Meta.EmulatedTime);
        Assert.Equal(new DateTimeOffset(2026, 11, 11, 22, 12, 54, TimeSpan.Zero), capture.Meta.TimestampUtc);
        Assert.Equal((320, 224), (capture.Meta.ScreenWidth, capture.Meta.ScreenHeight));
        Assert.Equal(0x1234, capture.VideoState.Vram[0]);
        Assert.Equal(0xABCD, capture.VideoState.Vram[0x87FF]);
        Assert.Equal(1, capture.VideoState.PaletteBank);
        Assert.Equal(0x4110, capture.VideoState.Backdrop.Raw);
        var regs = capture.VideoState.Registers;
        Assert.Equal(13, regs.AutoAnimCounter);
        Assert.True(regs.AutoAnimDisabled);
        Assert.Equal(55, regs.AutoAnimFrameCounter);
        Assert.Equal(64, regs.AutoAnimSpeed);
        Assert.Equal(FixSource.Bios, regs.FixedLayerSource);
        Assert.True(regs.ScreenShadow);
        Assert.Equal(0, regs.VramModulo);
        Assert.Equal(0x8200, regs.VramOffset);
        Assert.Null(capture.SnapshotPng);
    }

    [Fact]
    public void Read_UnknownChunks_AreSkippedWherever()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 5));
        var chunks = CaptureFixtures.Chunks(bytes);
        chunks.Insert(0, ("ZZZ1", new byte[] { 1, 2, 3 }));
        chunks.Insert(3, ("ZZZ2", Array.Empty<byte>()));
        chunks.Add(("ZZZ3", new byte[100]));

        var read = CaptureFile.Read(CaptureFixtures.Build(chunks));

        Assert.Equal(["ZZZ1", "ZZZ2", "ZZZ3"], read.ExtraChunks.Select(c => c.Id));
        Assert.Equal(CaptureFile.Read(bytes).VideoState.Vram, read.VideoState.Vram);
    }

    [Fact]
    public void Read_BadMagic_Throws()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 6));
        bytes[0] = (byte)'X';

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(bytes));
        Assert.Contains("magic", e.Message);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(0, false)]
    public void Read_UnsupportedVersion_Throws(int version, bool future)
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 7));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), (ushort)version);

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(bytes));
        Assert.Contains($"version {version}", e.Message);
        Assert.Equal(version, e.FileVersion);
        Assert.Equal(future, e.IsFutureVersion);
    }

    [Fact]
    public void Read_EveryTruncation_ThrowsAFormatException()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 8, snapshot: [1, 2, 3, 4]));

        foreach (int length in new[] { 0, 1, 15, 16, 20, 24, 100, 0x11000, bytes.Length - 1 })
        {
            var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(bytes.AsSpan(0, length)));
            Assert.Contains("Truncated", e.Message);
        }
    }

    [Fact]
    public void Read_ChunkLengthBeyondTheEnd_NamesTheChunk()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 9));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(CaptureFile.HeaderSize + 4), uint.MaxValue);

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(bytes));
        Assert.Contains("'META'", e.Message);
    }

    [Fact]
    public void Read_TrailingBytes_Throw()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 10));

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read([.. bytes, 0, 0]));
        Assert.Contains("2 unexpected bytes", e.Message);
    }

    [Theory]
    [InlineData("META")]
    [InlineData("VRAM")]
    [InlineData("PALR")]
    [InlineData("REGS")]
    public void Read_MissingRequiredChunk_Throws(string id)
    {
        var chunks = CaptureFixtures.Chunks(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 11)));
        chunks.RemoveAll(c => c.Id == id);

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(CaptureFixtures.Build(chunks)));
        Assert.Contains($"'{id}' is missing", e.Message);
    }

    [Theory]
    [InlineData("VRAM", 0x11000 - 2)]
    [InlineData("PALR", 0x2000)]
    public void Read_WrongChunkSize_Throws(string id, int size)
    {
        var chunks = CaptureFixtures.Chunks(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 12)));
        int index = chunks.FindIndex(c => c.Id == id);
        chunks[index] = (id, new byte[size]);

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(CaptureFixtures.Build(chunks)));
        Assert.Contains($"'{id}' must be", e.Message);
    }

    [Fact]
    public void Read_DuplicateChunk_Throws()
    {
        var chunks = CaptureFixtures.Chunks(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 13)));
        chunks.Add(chunks[1]);

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(CaptureFixtures.Build(chunks)));
        Assert.Contains("duplicate 'VRAM'", e.Message);
    }

    [Fact]
    public void Read_NonPrintableChunkId_Throws()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 14));
        bytes[CaptureFile.HeaderSize] = 0;

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(bytes));
        Assert.Contains("invalid identifier", e.Message);
    }

    [Theory]
    [InlineData("META", "{\"game\":")]
    [InlineData("META", "[1,2]")]
    [InlineData("META", "{\"frame\":1}")]
    [InlineData("META", "{\"game\":\"x\",\"frame\":-1}")]
    [InlineData("REGS", "{\"paletteBank\":2}")]
    [InlineData("REGS", "{\"autoAnimSpeed\":\"fast\"}")]
    [InlineData("REGS", "{\"screenShadow\":\"yes\"}")]
    public void Read_InvalidJsonChunk_Throws(string id, string json)
    {
        var chunks = CaptureFixtures.Chunks(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 15)));
        int index = chunks.FindIndex(c => c.Id == id);
        chunks[index] = (id, Encoding.UTF8.GetBytes(json));

        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(CaptureFixtures.Build(chunks)));
        Assert.Contains($"'{id}'", e.Message);
    }

    [Fact]
    public void Read_MetaWithMidFrameWrites_ExposesTheCounts()
    {
        var capture = ReadWithMeta("""{"game":"aof","midFrameWrites":{"firstLine":63,"lastLine":222,"palette":2,"vram":159},"screen":{"height":224,"width":320}}""");

        Assert.Equal(new MidFrameWrites(159, 2, 63, 222), capture.Meta.MidFrameWrites);
        Assert.Equal(161, capture.Meta.MidFrameWrites!.Total);
    }

    [Theory]
    [InlineData("""{"game":"pbobblen"}""")]
    [InlineData("""{"game":"pbobblen","midFrameWrites":null}""")]
    public void Read_MetaWithoutMidFrameWrites_HasNull(string meta) => Assert.Null(ReadWithMeta(meta).Meta.MidFrameWrites);

    [Theory]
    [InlineData("""[1]""")]
    [InlineData("""{"vram":0,"palette":0,"firstLine":0,"lastLine":0}""")]
    [InlineData("""{"vram":-1,"palette":3,"firstLine":0,"lastLine":0}""")]
    [InlineData("""{"vram":1,"palette":0,"firstLine":-1,"lastLine":0}""")]
    [InlineData("""{"vram":1,"palette":0,"firstLine":0,"lastLine":224}""")]
    [InlineData("""{"vram":1,"palette":0,"firstLine":10,"lastLine":9}""")]
    [InlineData("""{"vram":1,"palette":0,"firstLine":10}""")]
    [InlineData("""{"vram":2147483648,"palette":0,"firstLine":0,"lastLine":0}""")]
    [InlineData("""{"vram":"many","palette":0,"firstLine":0,"lastLine":0}""")]
    public void Read_InvalidMidFrameWrites_Throws(string writes)
    {
        var e = Assert.Throws<CaptureFormatException>(() => ReadWithMeta($$"""{"game":"aof","midFrameWrites":{{writes}}}"""));
        Assert.Contains("midFrameWrites", e.Message);
    }

    [Fact]
    public void WriteThenRead_RoundTripsMidFrameWrites()
    {
        var original = CaptureFixtures.CreateCapture(seed: 21);
        original = new FrameCapture(original.Meta with { MidFrameWrites = new MidFrameWrites(0, 7, 0, 223) }, original.VideoState);

        var bytes = CaptureFixtures.ToBytes(original);

        Assert.Contains("\"midFrameWrites\":{\"firstLine\":0,\"lastLine\":223,\"palette\":7,\"vram\":0}", CaptureFixtures.ChunkText(bytes, "META"));
        Assert.Equal(original.Meta, CaptureFile.Read(bytes).Meta);
        Assert.DoesNotContain("midFrameWrites", CaptureFixtures.ChunkText(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 22)), "META"));
    }

    private static FrameCapture ReadWithMeta(string meta)
    {
        var chunks = CaptureFixtures.Chunks(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 20)));
        chunks[0] = ("META", Encoding.UTF8.GetBytes(meta));
        return CaptureFile.Read(CaptureFixtures.Build(chunks));
    }

    [Fact]
    public void Read_MinimalJson_UsesDefaults()
    {
        var chunks = CaptureFixtures.Chunks(CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 16)));
        chunks[0] = ("META", "{\"game\":\"mslug\",\"extra\":[1]}"u8.ToArray());
        chunks[3] = ("REGS", "{}"u8.ToArray());

        var capture = CaptureFile.Read(CaptureFixtures.Build(chunks));

        Assert.Equal(new CaptureMeta("mslug"), capture.Meta);
        Assert.Equal(new LspcRegisters(), capture.VideoState.Registers);
        Assert.Equal(0, capture.VideoState.PaletteBank);
    }

    [Fact]
    public void FilePath_WriteIsAtomicAndReadNamesTheFile()
    {
        using var temp = new TempFolder();
        var capture = CaptureFixtures.CreateCapture(seed: 17);
        string path = temp.Combine(CaptureFile.GetFileName(capture.Meta));
        File.WriteAllText(path, "old content");

        CaptureFile.Write(capture, path);

        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(capture.VideoState.Vram, CaptureFile.Read(path).VideoState.Vram);
        File.WriteAllBytes(path, File.ReadAllBytes(path)[..100]);
        var e = Assert.Throws<CaptureFormatException>(() => CaptureFile.Read(path));
        Assert.StartsWith(path, e.Message);
    }

    [Fact]
    public void Read_Stream_MatchesSpan()
    {
        var bytes = CaptureFixtures.ToBytes(CaptureFixtures.CreateCapture(seed: 18));
        using var stream = new MemoryStream(bytes);

        Assert.Equal(CaptureFile.Read(bytes).VideoState.PaletteRam, CaptureFile.Read(stream).VideoState.PaletteRam);
    }

    [Fact]
    public void GetFileName_FollowsThePluginNaming()
    {
        var meta = new CaptureMeta("mslug") { Frame = 4242, TimestampUtc = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)) };

        Assert.Equal("mslug_20260102-020405_4242.nscap", CaptureFile.GetFileName(meta));
    }
}
