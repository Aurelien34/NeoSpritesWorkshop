using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Frame of the visible NeoGeo screen (320×224 at the top-left of the plane by default) with the rest of the
/// image greyed out. The frame is drawn just outside <see cref="ScreenRect"/>, one device pixel wide, so
/// it never hides a visible pixel.
/// </summary>
public sealed class ScreenFrameOverlay : CanvasOverlay
{
    /// <summary>Visible area of the NeoGeo screen (LSPC: 320×224).</summary>
    public static readonly CorePixelRect NeoGeoScreen = new(0, 0, 320, 224);

    /// <summary>
    /// Part of <see cref="NeoGeoScreen"/> a CRT displays: the two fix columns (16 pixels) on each side are hidden by the
    /// TV (user decision, 2026-11-13).
    /// </summary>
    public static readonly CorePixelRect DisplayedArea = new(16, 0, 288, 224);

    private CorePixelRect _screenRect = NeoGeoScreen;
    private IBrush _offscreenBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x99, 0x10, 0x10, 0x10));
    private IBrush? _frameBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xC0, 0x40));

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

    /// <summary>Visible screen rectangle in image pixels.</summary>
    public CorePixelRect ScreenRect
    {
        get => _screenRect;
        set => SetAndInvalidate(ref _screenRect, value);
    }

    /// <summary>Brush laid over the off-screen part of the image (semi-transparent).</summary>
    public IBrush OffscreenBrush
    {
        get => _offscreenBrush;
        set => SetAndInvalidate(ref _offscreenBrush, value);
    }

    /// <summary>Brush of the frame line (null = no line).</summary>
    public IBrush? FrameBrush
    {
        get => _frameBrush;
        set => SetAndInvalidate(ref _frameBrush, value);
    }

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        var w = canvas.ImageWidth;
        var h = canvas.ImageHeight;
        if (w == 0 || h == 0)
        {
            return;
        }

        // Screen rectangle clipped to the image.
        var sx0 = Math.Clamp(_screenRect.X, 0, w);
        var sy0 = Math.Clamp(_screenRect.Y, 0, h);
        var sx1 = Math.Clamp(_screenRect.X + _screenRect.Width, sx0, w);
        var sy1 = Math.Clamp(_screenRect.Y + _screenRect.Height, sy0, h);

        // Grey bands: above, below, left, right of the screen.
        FillPixels(context, canvas, _offscreenBrush, 0, 0, w, sy0);
        FillPixels(context, canvas, _offscreenBrush, 0, sy1, w, h - sy1);
        FillPixels(context, canvas, _offscreenBrush, 0, sy0, sx0, sy1 - sy0);
        FillPixels(context, canvas, _offscreenBrush, sx1, sy0, w - sx1, sy1 - sy0);

        if (_frameBrush is null || sx1 <= sx0 || sy1 <= sy0)
        {
            return;
        }

        var hair = canvas.DevicePixel;
        var r = canvas.PixelRectToScreen(sx0, sy0, sx1 - sx0, sy1 - sy0);
        context.FillRectangle(_frameBrush, new Rect(r.Left - hair, r.Top - hair, r.Width + (2 * hair), hair));
        context.FillRectangle(_frameBrush, new Rect(r.Left - hair, r.Bottom, r.Width + (2 * hair), hair));
        context.FillRectangle(_frameBrush, new Rect(r.Left - hair, r.Top, hair, r.Height));
        context.FillRectangle(_frameBrush, new Rect(r.Right, r.Top, hair, r.Height));
    }

    private static void FillPixels(DrawingContext context, in CanvasRenderContext canvas, IBrush brush, int x, int y, int width, int height)
    {
        if (width > 0 && height > 0)
        {
            context.FillRectangle(brush, canvas.PixelRectToScreen(x, y, width, height));
        }
    }
}
