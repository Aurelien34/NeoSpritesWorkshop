using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Extraction;

/// <summary>How much of an object lies inside the visible screen (320 × 224).</summary>
public enum ObjectVisibility
{
    /// <summary>No pixel of the bounding rectangle is on the visible screen.</summary>
    Offscreen,

    /// <summary>The bounding rectangle is partly on the visible screen.</summary>
    Partial,

    /// <summary>The bounding rectangle is entirely on the visible screen.</summary>
    Visible,
}

/// <summary>
/// An object found in a <see cref="Video.VideoState"/>: a group of hardware sprites (columns) displayed side by side,
/// either a native sticky chain or, with <see cref="ExtractionOptions.MergeNeighbours"/>, adjacent sprites merged together.
/// Immutable.
/// </summary>
public sealed class HardwareObject
{
    private readonly int[] _sprites;
    private readonly int[] _zoomH;

    internal HardwareObject(
        int[] sprites,
        int[] zoomH,
        int x,
        int y,
        int size,
        int zoomV,
        int width,
        bool isMerged,
        bool usesTilesBeyondSize,
        bool? isEmpty)
    {
        _sprites = sprites;
        _zoomH = zoomH;
        X = x;
        Y = y;
        Size = size;
        ZoomV = zoomV;
        Width = width;
        Height = size == 0 ? 0 : size >= 32 ? 512 : size * 16;
        IsMerged = isMerged;
        UsesTilesBeyondSize = usesTilesBeyondSize;
        IsEmpty = isEmpty;
        Bounds = new PixelRect(ToScreen(x), ToScreen(y), width, Height);
        Visibility = ComputeVisibility(x, y, width, Height);
    }

    /// <summary>Sprite of the first (leftmost) column.</summary>
    public int FirstSprite => _sprites[0];

    /// <summary>Hardware sprite index of each column, from left to right.</summary>
    public IReadOnlyList<int> Sprites => _sprites;

    /// <summary>Number of columns.</summary>
    public int ColumnCount => _sprites.Length;

    /// <summary>Horizontal zoom (0-15) of each column.</summary>
    public IReadOnlyList<int> ZoomH => _zoomH;

    /// <summary>Vertical zoom (0-255) shared by the columns (that of the first column).</summary>
    public int ZoomV { get; }

    /// <summary>X of the first column, SCB4 convention (0-511).</summary>
    public int X { get; }

    /// <summary>Y of the first column, decoded SCB3 convention (<c>496 − field</c>, -15..496).</summary>
    public int Y { get; }

    /// <summary>Raw SCB3 size of the first column (0-63; 0 for a sticky sprite 0, which has no head).</summary>
    public int Size { get; }

    /// <summary>Number of SCB1 tiles per column that a project keeps: <c>min(Size, 32)</c>.</summary>
    public int TileCount => Math.Min(Size, 32);

    /// <summary>Total width in pixels (sum of <c>zoomH + 1</c>), at most 512.</summary>
    public int Width { get; }

    /// <summary>Height of the display window in lines: <c>Size × 16</c>, 512 for a size of 32 and more, 0 for 0.</summary>
    public int Height { get; }

    /// <summary>
    /// Bounding rectangle on the screen, zoom included. X and Y are normalised to -15..496 (a sprite beyond 496 wraps
    /// to the left or top edge); the rectangle can extend past 512, meaning it wraps around the 512 × 512 plane.
    /// </summary>
    public PixelRect Bounds { get; }

    /// <summary>Position of <see cref="Bounds"/> relative to the visible screen (wrapping included).</summary>
    public ObjectVisibility Visibility { get; }

    /// <summary>True when the columns are not one native sticky chain (built by <see cref="ExtractionOptions.MergeNeighbours"/>).</summary>
    public bool IsMerged { get; }

    /// <summary>
    /// True when a vertical zoom below 255 makes the hardware read SCB1 tiles at or beyond <see cref="TileCount"/>:
    /// the project model (one tile list per column, whose length is the size) cannot keep them.
    /// </summary>
    public bool UsesTilesBeyondSize { get; }

    /// <summary>
    /// True when every tile the hardware reads for this object is fully transparent (all auto-animation frames included);
    /// null when no <see cref="Rom.SpriteTileSet"/> was given to the extractor.
    /// </summary>
    public bool? IsEmpty { get; }

    /// <summary>True when <paramref name="sprite"/> is one of the columns.</summary>
    public bool Contains(int sprite) => Array.IndexOf(_sprites, sprite) >= 0;

    /// <summary>
    /// Sprite of the column under the plane position (<paramref name="x"/>, <paramref name="y"/>), taken modulo 512;
    /// -1 when the position is outside the bounding rectangle.
    /// </summary>
    public int SpriteAt(int x, int y)
    {
        int dx = (x - X) & 0x1FF;
        int dy = (y - Y) & 0x1FF;
        if (dx >= Width || dy >= Height)
        {
            return -1;
        }

        for (int c = 0; c < _sprites.Length; c++)
        {
            int w = _zoomH[c] + 1;
            if (dx < w)
            {
                return _sprites[c];
            }

            dx -= w;
        }

        return -1;
    }

    /// <summary>True when the bounding rectangle intersects <paramref name="rect"/> (plane coordinates, modulo 512).</summary>
    public bool Intersects(PixelRect rect) =>
        rect.Width > 0 && rect.Height > 0
        && AxisIntersects(X, Width, rect.X, rect.Width)
        && AxisIntersects(Y, Height, rect.Y, rect.Height);

    /// <inheritdoc/>
    public override string ToString() =>
        $"Object #{FirstSprite} ({ColumnCount} column(s), {Width}×{Height} at {Bounds.X},{Bounds.Y}{(IsMerged ? ", merged" : string.Empty)})";

    private static int ToScreen(int coordinate)
    {
        coordinate &= 0x1FF;
        return coordinate > 496 ? coordinate - 512 : coordinate;
    }

    private static bool AxisIntersects(int start, int length, int rectStart, int rectLength)
    {
        if (length <= 0)
        {
            return false;
        }

        if (length >= 512 || rectLength >= 512)
        {
            return true;
        }

        return ((rectStart - start) & 0x1FF) < length || ((start - rectStart) & 0x1FF) < rectLength;
    }

    private static ObjectVisibility ComputeVisibility(int x, int y, int width, int height)
    {
        var h = AxisVisibility(x & 0x1FF, width, 320);
        var v = AxisVisibility(y & 0x1FF, height, 224);
        if (h == ObjectVisibility.Offscreen || v == ObjectVisibility.Offscreen)
        {
            return ObjectVisibility.Offscreen;
        }

        return h == ObjectVisibility.Visible && v == ObjectVisibility.Visible ? ObjectVisibility.Visible : ObjectVisibility.Partial;
    }

    private static ObjectVisibility AxisVisibility(int start, int length, int screen)
    {
        if (length <= 0)
        {
            return ObjectVisibility.Offscreen;
        }

        // The interval [start, start + length) wraps at 512: try it at start and at start - 512.
        var result = ObjectVisibility.Offscreen;
        for (int s = start; s >= start - 512; s -= 512)
        {
            int end = s + length;
            if (s >= 0 && end <= screen)
            {
                return ObjectVisibility.Visible;
            }

            if (s < screen && end > 0)
            {
                result = ObjectVisibility.Partial;
            }
        }

        return result;
    }
}
