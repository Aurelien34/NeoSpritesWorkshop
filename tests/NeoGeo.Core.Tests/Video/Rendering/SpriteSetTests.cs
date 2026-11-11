using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

public class SpriteSetTests
{
    [Fact]
    public void NewSet_IsEmpty()
    {
        var set = new SpriteSet();

        Assert.True(set.IsEmpty);
        Assert.Equal(0, set.Count);
        Assert.False(set.Contains(0));
        Assert.Empty(set);
    }

    [Fact]
    public void Add_Contains_Remove()
    {
        var set = new SpriteSet { 0, 63, 64, 380, 511 };

        Assert.False(set.IsEmpty);
        Assert.Equal(5, set.Count);
        Assert.True(set.Contains(0));
        Assert.True(set.Contains(63));
        Assert.True(set.Contains(64));
        Assert.True(set.Contains(511));
        Assert.False(set.Contains(1));
        Assert.False(set.Contains(65));
        Assert.Equal([0, 63, 64, 380, 511], set);

        set.Add(63); // already there
        Assert.Equal(5, set.Count);
        Assert.True(set.Remove(63));
        Assert.False(set.Remove(63));
        Assert.False(set.Contains(63));
        Assert.Equal(4, set.Count);

        set.Clear();
        Assert.True(set.IsEmpty);
    }

    [Fact]
    public void Ranges()
    {
        var set = SpriteSet.FromRange(60, 10);

        Assert.Equal(10, set.Count);
        Assert.Equal(Enumerable.Range(60, 10), set);

        set.AddRange(0, 0);
        Assert.Equal(10, set.Count);
        set.AddRange(500, 12);
        Assert.Equal(22, set.Count);
        Assert.True(set.Contains(511));
        Assert.Equal(22, new SpriteSet(set).Count);
    }

    [Fact]
    public void OutOfRangeIndices_AreRejected_ButContainsIsTolerant()
    {
        var set = new SpriteSet();

        Assert.Throws<ArgumentOutOfRangeException>(() => set.Add(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => set.Add(512));
        Assert.Throws<ArgumentOutOfRangeException>(() => set.AddRange(510, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => set.AddRange(0, -1));
        Assert.Throws<ArgumentNullException>(() => new SpriteSet(null!));
        Assert.False(set.Contains(-1));
        Assert.False(set.Contains(512));
        Assert.False(set.Contains(FrameBuffer.NoSprite));
        Assert.False(set.Remove(600));
        Assert.True(set.IsEmpty);
    }
}
