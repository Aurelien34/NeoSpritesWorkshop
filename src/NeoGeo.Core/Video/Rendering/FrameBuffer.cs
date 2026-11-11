using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Video;

/// <summary>
/// Target of <see cref="LspcRenderer"/>: the picture plus, for every pixel, which hardware sprite produced it
/// (pixel-accurate selection in the editors). All arrays are row-major, <c>index = y * Width + x</c>.
/// </summary>
public sealed class FrameBuffer
{
    /// <summary>Value of <see cref="OwnerSprite"/> where no sprite drew a pixel.</summary>
    public const ushort NoSprite = 0xFFFF;

    /// <summary>Value of <see cref="OwnerTile"/> where no sprite drew a pixel.</summary>
    public const byte NoTile = 0xFF;

    /// <summary>Creates a frame buffer of the given size (at most 512 × 512, the size of the sprite plane).</summary>
    public FrameBuffer(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, LspcRenderer.PlaneSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, LspcRenderer.PlaneSize);
        Image = new PixelBuffer(width, height);
        OwnerSprite = new ushort[width * height];
        OwnerTile = new byte[width * height];
        FixMask = new bool[width * height];
        Array.Fill(OwnerSprite, NoSprite);
        Array.Fill(OwnerTile, NoTile);
    }

    /// <summary>Creates a frame buffer sized for a render area (320 × 224 or 512 × 512).</summary>
    public static FrameBuffer Create(RenderArea area = RenderArea.Visible)
    {
        var (width, height) = LspcRenderer.GetAreaSize(area);
        return new FrameBuffer(width, height);
    }

    /// <summary>Width in pixels.</summary>
    public int Width => Image.Width;

    /// <summary>Height in pixels.</summary>
    public int Height => Image.Height;

    /// <summary>The picture, ARGB32. Pixels drawn by a layer are opaque; without the backdrop layer the rest is 0.</summary>
    public PixelBuffer Image { get; }

    /// <summary>
    /// Index (0-511) of the topmost hardware sprite that drew each pixel, <see cref="NoSprite"/> where there is none.
    /// A fix layer pixel above a sprite does not change this value (see <see cref="FixMask"/>).
    /// </summary>
    public ushort[] OwnerSprite { get; }

    /// <summary>
    /// For each pixel owned by a sprite, the index (0-31) of the tile within that sprite's SCB1 tilemap;
    /// <see cref="NoTile"/> elsewhere.
    /// </summary>
    public byte[] OwnerTile { get; }

    /// <summary>True for each pixel covered by an opaque fix layer pixel.</summary>
    public bool[] FixMask { get; }

    /// <summary>Topmost sprite at (x, y), or <see cref="NoSprite"/>.</summary>
    public ushort GetOwnerSprite(int x, int y) => OwnerSprite[CheckedIndex(x, y)];

    /// <summary>Tile index within the topmost sprite at (x, y), or <see cref="NoTile"/>.</summary>
    public byte GetOwnerTile(int x, int y) => OwnerTile[CheckedIndex(x, y)];

    /// <summary>True when an opaque fix layer pixel covers (x, y).</summary>
    public bool IsFix(int x, int y) => FixMask[CheckedIndex(x, y)];

    /// <summary>Fills the picture with <paramref name="argb"/> and resets the ownership maps. Never allocates.</summary>
    public void Clear(uint argb = 0)
    {
        Image.Clear(argb);
        OwnerSprite.AsSpan().Fill(NoSprite);
        OwnerTile.AsSpan().Fill(NoTile);
        FixMask.AsSpan().Clear();
    }

    private int CheckedIndex(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x), $"Pixel ({x}, {y}) is outside the {Width}x{Height} frame buffer.");
        }

        return (y * Width) + x;
    }
}
