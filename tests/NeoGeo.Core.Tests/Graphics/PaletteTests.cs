using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Tests.Graphics;

public class PaletteTests
{
    private static ushort[] Words(ushort seed)
    {
        var w = new ushort[16];
        for (var i = 0; i < w.Length; i++)
        {
            w[i] = (ushort)((seed + (i * 0x1111)) & 0xFFFF);
        }

        return w;
    }

    [Fact]
    public void RequiresSixteenColors()
    {
        Assert.Throws<ArgumentException>(() => new Palette(new ushort[15]));
        Assert.Throws<ArgumentException>(() => new Palette(new NeoColor[17]));
    }

    [Fact]
    public void EqualityIsByValue()
    {
        var a = new Palette(Words(3));
        var b = new Palette(Words(3));
        var c = new Palette(Words(4));

        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);
        Assert.True(a != c);
        Assert.False(a.Equals(null));
        Assert.True((Palette?)null == null);
    }

    [Fact]
    public void WorksAsDictionaryKey()
    {
        var set = new HashSet<Palette>();
        for (var i = 0; i < 100; i++)
        {
            set.Add(new Palette(Words((ushort)(i % 10))));
        }

        Assert.Equal(10, set.Count);
    }

    [Fact]
    public void IsImmutableCopy()
    {
        var words = Words(1);
        var p = new Palette(words);
        words[0] = 0xDEAD;
        Assert.Equal(Words(1)[0], p[0].Raw);

        var q = p.With(0, new NeoColor(0x7FFF));
        Assert.Equal(Words(1)[0], p[0].Raw);
        Assert.Equal(0x7FFF, q[0].Raw);
        Assert.NotEqual(p, q);
    }

    [Fact]
    public void ArgbIsCachedAndMatchesColors()
    {
        var p = new Palette(Words(7));
        var argb = p.Argb;
        for (var i = 0; i < 16; i++)
        {
            Assert.Equal(p[i].ToArgb32(), argb[i]);
            Assert.Equal(p.Colors[i].Raw, p.RawColors[i]);
        }

        Assert.True(p.Argb == argb); // same cached memory
    }

    [Fact]
    public void ToStringListsWords()
    {
        var p = Palette.Black.With(15, new NeoColor(0x7FFF));
        Assert.StartsWith("$0000 $0000", p.ToString());
        Assert.EndsWith("$7FFF", p.ToString());
    }
}
