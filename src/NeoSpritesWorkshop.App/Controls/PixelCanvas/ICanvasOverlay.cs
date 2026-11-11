using Avalonia;
using Avalonia.Media;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>Coordinate space in which an <see cref="ICanvasOverlay"/> draws.</summary>
public enum CanvasOverlaySpace
{
    /// <summary>
    /// Image pixel coordinates: the canvas pushes the zoom and offset transform, so (x, y) is the top-left
    /// corner of image pixel (x, y) and a 1×1 rectangle covers exactly one pixel. Use it for fills
    /// (selection, highlights); strokes are scaled with the zoom.
    /// </summary>
    Pixel,

    /// <summary>
    /// Control coordinates (logical units, no transform). Use <see cref="CanvasRenderContext"/> to place
    /// shapes on pixel boundaries and keep lines one device pixel wide at every zoom (grid, frames, handles).
    /// </summary>
    Screen,
}

/// <summary>
/// Something drawn by a <see cref="PixelCanvas"/> over its image (grid, screen frame; T21b: hover and
/// selection highlights, rubber band, drop preview...). Overlays are drawn in the order of
/// <see cref="PixelCanvas.Overlays"/>, after the image. They must not allocate in <see cref="Render"/>
/// (cache pens and brushes) and must raise <see cref="Invalidated"/> when their look changes.
/// </summary>
public interface ICanvasOverlay
{
    /// <summary>Space of the coordinates used by <see cref="Render"/>.</summary>
    CanvasOverlaySpace Space { get; }

    /// <summary>Hidden overlays are skipped.</summary>
    bool IsVisible { get; }

    /// <summary>Draws the overlay. Called on the UI thread from <see cref="PixelCanvas.Render"/>.</summary>
    void Render(DrawingContext context, in CanvasRenderContext canvas);

    /// <summary>Raised when the overlay must be redrawn; the canvas then invalidates its visual.</summary>
    event EventHandler? Invalidated;
}

/// <summary>Convenience base class: <see cref="IsVisible"/> property and <see cref="Invalidate"/>.</summary>
public abstract class CanvasOverlay : ICanvasOverlay
{
    private bool _isVisible = true;

    public event EventHandler? Invalidated;

    public abstract CanvasOverlaySpace Space { get; }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetAndInvalidate(ref _isVisible, value);
    }

    public abstract void Render(DrawingContext context, in CanvasRenderContext canvas);

    /// <summary>Asks the canvases showing this overlay to redraw.</summary>
    public void Invalidate() => Invalidated?.Invoke(this, EventArgs.Empty);

    /// <summary>Assigns <paramref name="field"/> and invalidates when the value changed.</summary>
    protected void SetAndInvalidate<T>(ref T field, T value)
    {
        if (!EqualityComparer<T>.Default.Equals(field, value))
        {
            field = value;
            Invalidate();
        }
    }
}

/// <summary>
/// View geometry passed to <see cref="ICanvasOverlay.Render"/>. Screen coordinates are logical units of the
/// control; one image pixel covers <see cref="DevicePixelsPerPixel"/> device pixels (always an integer, so
/// nothing is blurred), i.e. <see cref="Scale"/> logical units.
/// </summary>
public readonly struct CanvasRenderContext
{
    public CanvasRenderContext(Size viewportSize, int imageWidth, int imageHeight, int zoom, double renderScaling, int devicePixelsPerPixel, double offsetDeviceX, double offsetDeviceY)
    {
        ViewportSize = viewportSize;
        ImageWidth = imageWidth;
        ImageHeight = imageHeight;
        Zoom = zoom;
        RenderScaling = renderScaling;
        DevicePixelsPerPixel = devicePixelsPerPixel;
        OffsetDeviceX = offsetDeviceX;
        OffsetDeviceY = offsetDeviceY;
    }

    /// <summary>Size of the control (logical units).</summary>
    public Size ViewportSize { get; }

    /// <summary>Size of the source image in pixels (0 without source).</summary>
    public int ImageWidth { get; }

    public int ImageHeight { get; }

    /// <summary>Requested zoom (<see cref="PixelCanvas.Zoom"/>).</summary>
    public int Zoom { get; }

    /// <summary>Device pixels per logical unit (1.25 for a 125 % display scaling).</summary>
    public double RenderScaling { get; }

    /// <summary>Device pixels covered by one image pixel (integer).</summary>
    public int DevicePixelsPerPixel { get; }

    /// <summary>Logical units covered by one image pixel.</summary>
    public double Scale => DevicePixelsPerPixel / RenderScaling;

    /// <summary>Position of the image origin in device pixels (integer values).</summary>
    public double OffsetDeviceX { get; }

    public double OffsetDeviceY { get; }

    /// <summary>Position of the image origin in logical units.</summary>
    public Point Offset => new(OffsetDeviceX / RenderScaling, OffsetDeviceY / RenderScaling);

    /// <summary>Width of one device pixel in logical units (thickness of a crisp hairline).</summary>
    public double DevicePixel => 1 / RenderScaling;

    /// <summary>Screen X (logical) of the left edge of image column <paramref name="x"/>; on a device pixel boundary when x is an integer.</summary>
    public double PixelToScreenX(double x) => (OffsetDeviceX + (x * DevicePixelsPerPixel)) / RenderScaling;

    /// <summary>Screen Y (logical) of the top edge of image row <paramref name="y"/>.</summary>
    public double PixelToScreenY(double y) => (OffsetDeviceY + (y * DevicePixelsPerPixel)) / RenderScaling;

    public Point PixelToScreen(double x, double y) => new(PixelToScreenX(x), PixelToScreenY(y));

    /// <summary>Screen rectangle covering image pixels <paramref name="x"/>…x+w, <paramref name="y"/>…y+h.</summary>
    public Rect PixelRectToScreen(double x, double y, double width, double height)
    {
        var left = PixelToScreenX(x);
        var top = PixelToScreenY(y);
        return new Rect(left, top, PixelToScreenX(x + width) - left, PixelToScreenY(y + height) - top);
    }

    /// <summary>Image X (fractional) under screen X (logical).</summary>
    public double ScreenToPixelX(double screenX) => ((screenX * RenderScaling) - OffsetDeviceX) / DevicePixelsPerPixel;

    public double ScreenToPixelY(double screenY) => ((screenY * RenderScaling) - OffsetDeviceY) / DevicePixelsPerPixel;

    /// <summary>
    /// Range of image pixels visible in the viewport, not clipped to the image: [<paramref name="x0"/>, x1) ×
    /// [<paramref name="y0"/>, y1). Overlays iterate this range instead of the whole image.
    /// </summary>
    public void GetVisiblePixelRange(out int x0, out int y0, out int x1, out int y1)
    {
        x0 = (int)Math.Floor(ScreenToPixelX(0));
        y0 = (int)Math.Floor(ScreenToPixelY(0));
        x1 = (int)Math.Ceiling(ScreenToPixelX(ViewportSize.Width));
        y1 = (int)Math.Ceiling(ScreenToPixelY(ViewportSize.Height));
    }
}
