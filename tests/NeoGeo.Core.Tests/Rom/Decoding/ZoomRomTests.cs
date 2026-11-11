using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Tests.Rom.Decoding;

public class ZoomRomTests
{
    [Fact]
    public void GetEntry_IndexesLikeMame()
    {
        var data = new byte[ZoomRom.RomSize];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)((i * 7) ^ (i >> 8));
        }

        var rom = ZoomRom.FromRom(data);

        Assert.Equal(ZoomRom.RomSize, rom.Data.Length);
        Assert.Equal(data[(0x80 << 8) | 0x12], rom.GetEntry(0x80, 0x12));
        Assert.Equal(data[0xFFFF], rom.GetEntry(255, 255));
        Assert.Equal(data[0x0100], rom.GetEntry(0x101, 0x100)); // arguments masked to 8 bits
    }

    [Fact]
    public void Entry_SplitsIntoTileAndRow()
    {
        Assert.Equal(0x0A, ZoomRom.TileOf(0xA5));
        Assert.Equal(0x05, ZoomRom.RowOf(0xA5));
        Assert.Equal(0x0F, ZoomRom.TileOf(0xF0));
        Assert.Equal(0x00, ZoomRom.RowOf(0xF0));
    }

    [Fact]
    public void Data_IsCopiedAndTooShortRomIsRejected()
    {
        var data = new byte[ZoomRom.UsedSize];
        var rom = ZoomRom.FromRom(data);
        data[0] = 1;

        Assert.Equal(0, rom.GetEntry(0, 0));
        Assert.Throws<ArgumentException>(() => ZoomRom.FromRom(new byte[ZoomRom.UsedSize - 1]));
    }
}
