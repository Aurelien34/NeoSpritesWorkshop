using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Video.Rendering;

/// <summary>
/// The picture a test expects, described pixel by pixel in drawing order with pens (palette, color index) instead of
/// colors. It relies on the palette of <see cref="RenderKit.NewState"/>, where every pen has its own color.
/// </summary>
internal sealed class ExpectedFrame
{
    private readonly int _bank;
    private readonly int[] _pen;
    private readonly ushort[] _owner;
    private readonly byte[] _tile;
    private readonly bool[] _fix;

    public ExpectedFrame(int width = LspcRenderer.VisibleWidth, int height = LspcRenderer.VisibleHeight, int bank = 0, bool backdrop = true)
    {
        Width = width;
        Height = height;
        _bank = bank;
        _pen = new int[width * height];
        _owner = new ushort[width * height];
        _tile = new byte[width * height];
        _fix = new bool[width * height];
        Array.Fill(_pen, backdrop ? 0xFFF : -1);
        Array.Fill(_owner, FrameBuffer.NoSprite);
        Array.Fill(_tile, FrameBuffer.NoTile);
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>A sprite pixel; ignored when the color index is 0 (transparent) or the position is outside the frame.</summary>
    public void Sprite(int x, int y, int palette, int colorIndex, int sprite, int tile)
    {
        if (colorIndex == 0 || (uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return;
        }

        var i = (y * Width) + x;
        _pen[i] = (palette * 16) + colorIndex;
        _owner[i] = (ushort)sprite;
        _tile[i] = (byte)tile;
    }

    /// <summary>A fix layer pixel; ignored when the color index is 0 or the position is outside the frame.</summary>
    public void Fix(int x, int y, int palette, int colorIndex)
    {
        if (colorIndex == 0 || (uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return;
        }

        var i = (y * Width) + x;
        _pen[i] = (palette * 16) + colorIndex;
        _fix[i] = true;
    }

    /// <summary>Number of pixels that are not the background.</summary>
    public int DrawnPixels => _owner.Count(o => o != FrameBuffer.NoSprite) + _fix.Count(f => f);

    public void AssertMatches(FrameBuffer frame)
    {
        Assert.Equal(Width, frame.Width);
        Assert.Equal(Height, frame.Height);
        for (var i = 0; i < _pen.Length; i++)
        {
            var expectedColor = _pen[i] < 0 ? 0u : RenderKit.PenArgb(_pen[i], _bank);
            if (frame.Image.Pixels[i] != expectedColor
                || frame.OwnerSprite[i] != _owner[i]
                || frame.OwnerTile[i] != _tile[i]
                || frame.FixMask[i] != _fix[i])
            {
                Assert.Fail(
                    $"Pixel ({i % Width}, {i / Width}): expected pen {Describe(_pen[i])} (color {expectedColor:X8}), sprite {_owner[i]}, tile {_tile[i]}, fix {_fix[i]}; " +
                    $"got color {frame.Image.Pixels[i]:X8}, sprite {frame.OwnerSprite[i]}, tile {frame.OwnerTile[i]}, fix {frame.FixMask[i]}.");
            }
        }
    }

    private static string Describe(int pen) => pen < 0 ? "none" : $"{pen >> 4}:{pen & 15}";
}
