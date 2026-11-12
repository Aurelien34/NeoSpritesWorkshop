using System.Buffers.Binary;
using System.Text;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.Core.Video;
using NeoGeo.Mame.Inject;
using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests.Inject;

public sealed class InjectFileTests
{
    [Fact]
    public void Write_FullVramAndPalettes_UsesTheCaptureChunksAndLayout()
    {
        var vram = Enumerable.Range(0, VideoState.VramWords).Select(i => (ushort)(i * 7)).ToArray();
        var palettes = Enumerable.Range(0, VideoState.PaletteRamWords).Select(i => (ushort)(0x8000 | i)).ToArray();
        var data = new InjectionData
        {
            Vram = [new WordRange(0, vram)],
            Palettes = [new WordRange(0, palettes)],
            Registers = new InjectionRegisters { AutoAnimSpeed = 5, AutoAnimDisabled = true, FixedLayerSource = FixSource.Bios },
        };

        var bytes = InjectFile.ToBytes(data);

        Assert.Equal("NSINJCT\0"u8.ToArray(), bytes[..8]);
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(8)));
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(10)));
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12)));
        var chunks = Chunks(bytes);
        Assert.Equal(["VRAM", "PALR", "REGS"], chunks.Select(c => c.Id));
        Assert.Equal(0x11000, chunks[0].Payload.Length);
        Assert.Equal(7 * 3, BinaryPrimitives.ReadUInt16LittleEndian(chunks[0].Payload.AsSpan(6)));   // little-endian words
        Assert.Equal(0x4000, chunks[1].Payload.Length);
        Assert.Equal("""{"autoAnimDisabled":1,"autoAnimSpeed":5,"fixedLayerSource":0}""", Encoding.UTF8.GetString(chunks[2].Payload));

        var read = InjectFile.Read(bytes);
        Assert.True(read.IsFullVram);
        Assert.True(read.IsFullPaletteRam);
        Assert.Equal(vram, read.Vram[0].Words);
        Assert.Equal(palettes, read.Palettes[0].Words);
        Assert.Equal(data.Registers, read.Registers);
    }

    [Fact]
    public void Write_Ranges_UsesThePartialChunks()
    {
        var data = new InjectionData
        {
            Vram = [new WordRange(0x10, [1, 2, 3]), new WordRange(0x8200, [0xABCD])],
            Palettes = [new WordRange(0x1FFF, [0x7FFF])],
        };

        var bytes = InjectFile.ToBytes(data);

        var chunks = Chunks(bytes);
        Assert.Equal(["VRMP", "PALP"], chunks.Select(c => c.Id));
        Assert.Equal(
            new byte[] { 0x10, 0, 3, 0, 1, 0, 2, 0, 3, 0, 0x00, 0x82, 1, 0, 0xCD, 0xAB },
            chunks[0].Payload);
        Assert.Equal(new byte[] { 0xFF, 0x1F, 1, 0, 0xFF, 0x7F }, chunks[1].Payload);

        var read = InjectFile.Read(bytes);
        Assert.Equal(data.Vram, read.Vram);
        Assert.Equal(data.Palettes, read.Palettes);
        Assert.Null(read.Registers);
    }

    [Fact]
    public void Write_Empty_WritesOnlyTheHeader()
    {
        var bytes = InjectFile.ToBytes(new InjectionData());

        Assert.Equal(InjectFile.HeaderSize, bytes.Length);
        var read = InjectFile.Read(bytes);
        Assert.Empty(read.Vram);
        Assert.Empty(read.Palettes);
    }

    [Fact]
    public void Write_RejectsOverlappingOrOutOfBoundsRanges()
    {
        Assert.Throws<ArgumentException>(() => InjectFile.ToBytes(new InjectionData { Vram = [new WordRange(0x87FF, [1, 2])] }));
        Assert.Throws<ArgumentException>(() => InjectFile.ToBytes(new InjectionData { Vram = [new WordRange(4, [1, 2]), new WordRange(5, [1])] }));
        Assert.Throws<ArgumentException>(() => InjectFile.ToBytes(new InjectionData { Palettes = [new WordRange(0x2000, [1])] }));
        Assert.Throws<ArgumentException>(() => new WordRange(0, []));
    }

    [Fact]
    public void Read_RejectsInvalidFiles()
    {
        var good = InjectFile.ToBytes(new InjectionData { Vram = [new WordRange(0, [1])] });

        Assert.Throws<InvalidDataException>(() => InjectFile.Read(good.AsSpan(0, 10)));
        var badMagic = (byte[])good.Clone();
        badMagic[0] = (byte)'X';
        Assert.Throws<InvalidDataException>(() => InjectFile.Read(badMagic));
        var badVersion = (byte[])good.Clone();
        badVersion[8] = 2;
        Assert.Throws<InvalidDataException>(() => InjectFile.Read(badVersion));
        Assert.Throws<InvalidDataException>(() => InjectFile.Read(good.AsSpan(0, good.Length - 1)));
        Assert.Throws<InvalidDataException>(() => InjectFile.Read([.. good, 0]));
    }

    [Fact]
    public void Write_ToFile_IsAtomic()
    {
        using var temp = new TempFolder();
        var path = temp.Combine("inject.bin");
        File.WriteAllText(path, "old");

        InjectFile.Write(new InjectionData { Palettes = [new WordRange(3, [9])] }, path);

        Assert.False(File.Exists(path + ".tmp"));
        Assert.Equal(new WordRange(3, [9]), Assert.Single(InjectFile.Read(File.ReadAllBytes(path)).Palettes));
    }

    [Fact]
    public void FromVideoState_All_CopiesTheWholeVramAndTheActiveBankIntoBothBanks()
    {
        var state = new VideoState { PaletteBank = 1 };
        state.Vram[0x7000] = 0x1234;
        state.Vram[0x8400] = 0xBE00;
        state.PaletteRam[VideoState.PaletteBankWords + 17] = 0x0F0F;
        state.PaletteRam[17] = 0x1111;     // inactive bank: ignored
        state.Registers.AutoAnimSpeed = 9;
        state.Registers.FixedLayerSource = FixSource.Bios;

        var data = InjectionBuilder.FromVideoState(state);

        Assert.True(data.IsFullVram);
        Assert.Equal(state.Vram, data.Vram[0].Words);
        Assert.NotSame(state.Vram, data.Vram[0].Words);
        Assert.True(data.IsFullPaletteRam);
        Assert.Equal(0x0F0F, data.Palettes[0].Words[17]);
        Assert.Equal(0x0F0F, data.Palettes[0].Words[VideoState.PaletteBankWords + 17]);
        Assert.Equal(new InjectionRegisters { AutoAnimSpeed = 9, AutoAnimDisabled = false, FixedLayerSource = FixSource.Bios }, data.Registers);
    }

    [Fact]
    public void FromVideoState_Parts_WritesOnlyTheirVramRanges()
    {
        var state = new VideoState();

        var sprites = InjectionBuilder.FromVideoState(state, InjectionContent.Sprites);
        Assert.Equal([(0, 0x7000), (0x8000, 0x8600)], sprites.Vram.Select(r => (r.Start, r.End)));
        Assert.Empty(sprites.Palettes);
        Assert.Null(sprites.Registers);

        var fix = InjectionBuilder.FromVideoState(state, InjectionContent.Fix | InjectionContent.Palettes);
        Assert.Equal([(0x7000, 0x7500)], fix.Vram.Select(r => (r.Start, r.End)));
        Assert.True(fix.IsFullPaletteRam);

        Assert.Equal(["VRMP", "PALR"], Chunks(InjectFile.ToBytes(fix)).Select(c => c.Id));
    }

    [RequiresLegacyDataFact]
    public void FromScene_InjectsTheVramBuilderImage()
    {
        var project = DefaultProjectSerializer.Create().Load(Path.Combine(TestEnvironment.LegacyDataDir!, "back_puzzle.ngp")).Project;
        var scene = project.Scenes[0];
        var diagnostics = new List<ProjectDiagnostic>();

        var data = InjectionBuilder.FromScene(project, scene.Id, diagnostics: diagnostics);

        var expected = NeoGeo.Core.Export.VramBuilder.Build(project, scene.Id);
        Assert.Equal(expected.Vram, data.Vram[0].Words);
        Assert.Equal(expected.PaletteRam.AsSpan(0, VideoState.PaletteBankWords).ToArray(), data.Palettes[0].Words[..VideoState.PaletteBankWords]);
        Assert.Equal(expected.PaletteRam.AsSpan(0, VideoState.PaletteBankWords).ToArray(), data.Palettes[0].Words[VideoState.PaletteBankWords..]);
        Assert.Equal(InjectionRegisters.From(expected.Registers), data.Registers);
    }

    internal static List<(string Id, byte[] Payload)> Chunks(byte[] bytes)
    {
        var chunks = new List<(string, byte[])>();
        var pos = InjectFile.HeaderSize;
        while (pos < bytes.Length)
        {
            var id = Encoding.ASCII.GetString(bytes, pos, 4);
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(pos + 4));
            chunks.Add((id, bytes.AsSpan(pos + 8, length).ToArray()));
            pos += 8 + length;
        }

        return chunks;
    }
}
