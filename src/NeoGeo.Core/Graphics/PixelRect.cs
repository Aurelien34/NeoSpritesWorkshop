namespace NeoGeo.Core.Graphics;

/// <summary>An integer rectangle in pixel coordinates (X, Y = top-left; Right and Bottom are exclusive).</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    /// <summary>Exclusive right edge.</summary>
    public int Right => X + Width;

    /// <summary>Exclusive bottom edge.</summary>
    public int Bottom => Y + Height;

    /// <summary>True when the rectangle covers no pixel.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>Builds a rectangle from its edges (right and bottom exclusive).</summary>
    public static PixelRect FromEdges(int left, int top, int right, int bottom) => new(left, top, right - left, bottom - top);

    /// <summary>Intersection of two rectangles (empty, with zero size, when they do not overlap).</summary>
    public PixelRect Intersect(PixelRect other)
    {
        var left = Math.Max(X, other.X);
        var top = Math.Max(Y, other.Y);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right <= left || bottom <= top ? new PixelRect(left, top, 0, 0) : FromEdges(left, top, right, bottom);
    }

    /// <summary>True when the pixel (x, y) is inside the rectangle.</summary>
    public bool Contains(int x, int y) => x >= X && y >= Y && x < Right && y < Bottom;

    /// <summary>True when <paramref name="other"/> is entirely inside this rectangle.</summary>
    public bool Contains(PixelRect other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
}
