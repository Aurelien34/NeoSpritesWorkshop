using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.State;

public class VideoStateTests
{
    [Fact]
    public void NewState_IsZeroedWithDefaults()
    {
        var s = new VideoState();
        Assert.Equal(0x8800, s.Vram.Length);
        Assert.Equal(8192, s.PaletteRam.Length);
        Assert.All(s.Vram, w => Assert.Equal(0, w));
        Assert.Equal(0, s.PaletteBank);
        Assert.Equal(FixSource.Game, s.Registers.FixedLayerSource);
        Assert.Equal(1, s.Registers.VramModulo);
    }

    [Theory]
    [InlineData(15, 255, 496, true, 32, 511)]
    [InlineData(0, 0, -15, false, 0, 0)]
    [InlineData(7, 128, 0, false, 33, 256)]
    [InlineData(1, 1, 223, true, 63, 1)]
    [InlineData(8, 200, -1, false, 1, 320)]
    public void Attributes_RoundTrip(int zh, int zv, int y, bool sticky, int size, int x)
    {
        var s = new VideoState();
        s.SetAttributes(511, new SpriteAttributes(zh, zv, y, sticky, size, x));
        var a = s.GetAttributes(511);
        Assert.Equal(zh, a.ZoomH);
        Assert.Equal(zv, a.ZoomV);
        Assert.Equal(y, a.Y);
        Assert.Equal(sticky, a.Sticky);
        Assert.Equal(size, a.Size);
        Assert.Equal(x, a.X);
    }

    [Fact]
    public void Attributes_YRoundTripsOverWholeRange()
    {
        for (int y = -15; y <= 496; y++)
        {
            Assert.Equal(y, new SpriteAttributes(0, 0, y, false, 0, 0).Y);
        }
    }

    [Fact]
    public void Scb3_UsesY496MinusField()
    {
        // field 0 -> Y 496; field 496 -> Y 0; field 511 -> Y -15
        Assert.Equal(496, new SpriteAttributes(0, 0, 0).Y);
        Assert.Equal(0, new SpriteAttributes(0, (ushort)(496 << 7), 0).Y);
        Assert.Equal(-15, new SpriteAttributes(0, (ushort)(511 << 7), 0).Y);
        Assert.Equal(496 << 7, new SpriteAttributes(0, 0, 0, false, 0, 0).Scb3);
    }

    [Fact]
    public void Attributes_RawWordLayout()
    {
        var a = new SpriteAttributes(0xA, 0x5C, 496, true, 33, 0x1AB);
        Assert.Equal(0x0A5C, a.Scb2);
        Assert.Equal(0x40 | 33, a.Scb3);
        Assert.Equal(0x1AB << 7, a.Scb4);
    }

    [Fact]
    public void Attributes_WriteTouchesOnlyTheThreeWords()
    {
        var s = new VideoState();
        s.SetAttributes(5, new SpriteAttributes(15, 255, 10, true, 32, 100));
        Assert.Equal(0, s.GetAttributes(4).Scb2);
        Assert.Equal(0, s.GetAttributes(6).Scb4);
        Assert.Equal(s.GetAttributes(5).Scb2, s.Vram[0x8000 + 5]);
        Assert.Equal(s.GetAttributes(5).Scb3, s.Vram[0x8200 + 5]);
        Assert.Equal(s.GetAttributes(5).Scb4, s.Vram[0x8400 + 5]);
    }

    [Theory]
    [InlineData(0u, 0, false, false, AutoAnim.None)]
    [InlineData(0xFFFFFu, 255, true, true, AutoAnim.ThreeBit)]
    [InlineData(0x12345u, 17, true, false, AutoAnim.TwoBit)]
    [InlineData(0x80000u, 1, false, true, AutoAnim.None)]
    public void Tile_RoundTrip(uint tile, int palette, bool flipH, bool flipV, AutoAnim anim)
    {
        var s = new VideoState();
        s.SetTile(447, 31, new SpriteTileEntry(tile, palette, flipH, flipV, anim));
        var t = s.GetTile(447, 31);
        Assert.Equal(tile, t.Tile);
        Assert.Equal(palette, t.Palette);
        Assert.Equal(flipH, t.FlipH);
        Assert.Equal(flipV, t.FlipV);
        Assert.Equal(anim, t.Anim);
    }

    [Fact]
    public void Tile_RawWordLayout()
    {
        var t = new SpriteTileEntry(0xABCDE, 0x12, flipH: true, flipV: true, anim: AutoAnim.TwoBit);
        Assert.Equal(0xBCDE, t.Low);
        Assert.Equal(0x12A7, t.High);
    }

    [Fact]
    public void Tile_LandsAtScb1Address()
    {
        var s = new VideoState();
        s.SetTile(3, 5, new SpriteTileEntry(0x1234, 9));
        Assert.Equal(0x1234, s.Vram[3 * 64 + 10]);
        Assert.Equal(0x0900, s.Vram[3 * 64 + 11]);
    }

    [Fact]
    public void Tile_ThreeBitFlagHasPriority()
    {
        Assert.Equal(AutoAnim.ThreeBit, SpriteTileEntry.FromRaw(0, 0x000C).Anim);
        Assert.Equal(AutoAnim.TwoBit, SpriteTileEntry.FromRaw(0, 0x0004).Anim);
    }

    [Fact]
    public void Tile_AnimatedNumber()
    {
        var three = new SpriteTileEntry(0x100FFu, 0, anim: AutoAnim.ThreeBit);
        Assert.Equal(0x100F8u | 5, three.GetAnimatedTile(5));
        Assert.Equal(0x100F8u | 5, three.GetAnimatedTile(13));
        var two = new SpriteTileEntry(0x100FFu, 0, anim: AutoAnim.TwoBit);
        Assert.Equal(0x100FCu | 2, two.GetAnimatedTile(6));
        var none = new SpriteTileEntry(0x100FFu, 0);
        Assert.Equal(0x100FFu, none.GetAnimatedTile(3));
    }

    [Fact]
    public void FixCell_RoundTripAndColumnMajorAddress()
    {
        var s = new VideoState();
        s.SetFixCell(39, 31, new FixCell(0xFFF, 15));
        s.SetFixCell(1, 2, new FixCell(0x123, 4));
        Assert.Equal(0xFFFF, s.Vram[0x7000 + 39 * 32 + 31]);
        Assert.Equal(0x4123, s.Vram[0x7000 + 1 * 32 + 2]);
        var c = s.GetFixCell(1, 2);
        Assert.Equal(0x123, c.Tile);
        Assert.Equal(4, c.Palette);
        Assert.Equal(new FixCell(0xFFFF), s.GetFixCell(39, 31));
    }

    [Fact]
    public void Palette_AccessFollowsActiveBank()
    {
        var s = new VideoState();
        ushort[] a = new ushort[16];
        ushort[] b = new ushort[16];
        for (int i = 0; i < 16; i++)
        {
            a[i] = (ushort)(0x100 + i);
            b[i] = (ushort)(0x200 + i);
        }

        s.SetPaletteWords(0, 255, a);
        s.SetPaletteWords(1, 255, b);
        Assert.Equal(0x100 + 15, s.PaletteRam[0xFFF]);
        Assert.Equal(0x200, s.PaletteRam[0x1000 + 255 * 16]);
        Assert.True(s.GetPaletteWords(255).SequenceEqual(a));
        Assert.Equal(new NeoColor(0x10F), s.Backdrop);
        s.PaletteBank = 1;
        Assert.True(s.GetPaletteWords(255).SequenceEqual(b));
        Assert.Equal(new Palette(b), s.GetPalette(255));
        Assert.Equal(new NeoColor(0x20F), s.Backdrop);
    }

    [Fact]
    public void InvalidArguments_Throw()
    {
        var s = new VideoState();
        Assert.Throws<ArgumentOutOfRangeException>(() => s.PaletteBank = 2);
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetAttributes(512));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetAttributes(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetTile(448, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetTile(0, 32));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetFixCell(40, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetFixCell(0, 32));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetPaletteWords(256));
        Assert.Throws<ArgumentOutOfRangeException>(() => s.GetPaletteWords(2, 0));
        Assert.Throws<ArgumentException>(() => s.SetPaletteWords(0, 0, new ushort[15]));
    }

    [Fact]
    public void Clone_IsDeep()
    {
        var s = new VideoState { PaletteBank = 1 };
        s.Vram[123] = 0xBEEF;
        s.PaletteRam[7] = 0x1234;
        s.Registers.AutoAnimSpeed = 3;
        s.Registers.FixedLayerSource = FixSource.Bios;
        s.Registers.VramModulo = -1;

        var c = s.Clone();
        Assert.Equal(1, c.PaletteBank);
        Assert.Equal(0xBEEF, c.Vram[123]);
        Assert.Equal(0x1234, c.PaletteRam[7]);
        Assert.Equal(s.Registers, c.Registers);
        Assert.NotSame(s.Vram, c.Vram);
        Assert.NotSame(s.PaletteRam, c.PaletteRam);
        Assert.NotSame(s.Registers, c.Registers);

        c.Vram[123] = 0;
        c.PaletteRam[7] = 0;
        c.Registers.AutoAnimSpeed = 9;
        Assert.Equal(0xBEEF, s.Vram[123]);
        Assert.Equal(0x1234, s.PaletteRam[7]);
        Assert.Equal(3, s.Registers.AutoAnimSpeed);
    }

    [Fact]
    public void Registers_EqualityAndEffectiveCounter()
    {
        var r = new LspcRegisters { AutoAnimCounter = 0x1D, ScreenShadow = true };
        Assert.Equal(5, r.EffectiveAnimCounter);
        var c = r.Clone();
        Assert.Equal(r, c);
        Assert.Equal(r.GetHashCode(), c.GetHashCode());
        c.VramOffset = 1;
        Assert.NotEqual(r, c);
    }
}
