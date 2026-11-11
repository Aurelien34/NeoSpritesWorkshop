using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Pixel grid drawn with one-device-pixel lines on pixel boundaries: minor lines every <see cref="CellSize"/>
/// pixels (8 by default) and major lines every <see cref="MajorCellSize"/> pixels (16 by default, 0 = none).
/// Lines are drawn over the image area only. Minor lines are skipped when they would be closer than
/// <see cref="MinScreenSpacing"/> logical units. <see cref="PixelCanvas"/> toggles its grids with the G key.
/// </summary>
public sealed class GridOverlay : CanvasOverlay
{
    private int _cellSize = 8;
    private int _majorCellSize = 16;
    private IBrush _minorBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x50, 0x80, 0x80, 0x80));
    private IBrush _majorBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0xA0, 0xA0, 0xA0));

    /// <summary>Minimum spacing (logical units) for a set of lines to be drawn.</summary>
    public const double MinScreenSpacing = 4;

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

    /// <summary>Spacing of the minor lines in image pixels (≥ 1).</summary>
    public int CellSize
    {
        get => _cellSize;
        set => SetAndInvalidate(ref _cellSize, Math.Max(1, value));
    }

    /// <summary>Spacing of the major lines in image pixels (0 = no major lines).</summary>
    public int MajorCellSize
    {
        get => _majorCellSize;
        set => SetAndInvalidate(ref _majorCellSize, Math.Max(0, value));
    }

    public IBrush MinorBrush
    {
        get => _minorBrush;
        set => SetAndInvalidate(ref _minorBrush, value);
    }

    public IBrush MajorBrush
    {
        get => _majorBrush;
        set => SetAndInvalidate(ref _majorBrush, value);
    }

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        if (canvas.ImageWidth == 0 || canvas.ImageHeight == 0)
        {
            return;
        }

        if (_cellSize * canvas.Scale >= MinScreenSpacing)
        {
            DrawLines(context, canvas, _cellSize, _majorCellSize, _minorBrush);
        }

        if (_majorCellSize > 0 && _majorCellSize * canvas.Scale >= MinScreenSpacing)
        {
            DrawLines(context, canvas, _majorCellSize, 0, _majorBrush);
        }
    }

    // Draws vertical and horizontal lines every `step` pixels, skipping multiples of `skipStep` (drawn by the major pass).
    private static void DrawLines(DrawingContext context, in CanvasRenderContext canvas, int step, int skipStep, IBrush brush)
    {
        canvas.GetVisiblePixelRange(out var vx0, out var vy0, out var vx1, out var vy1);
        var px0 = Math.Max(0, vx0);
        var py0 = Math.Max(0, vy0);
        var px1 = Math.Min(canvas.ImageWidth, vx1);
        var py1 = Math.Min(canvas.ImageHeight, vy1);
        if (px1 <= px0 || py1 <= py0)
        {
            return;
        }

        var hair = canvas.DevicePixel;
        var top = canvas.PixelToScreenY(py0);
        var bottom = canvas.PixelToScreenY(py1);
        var left = canvas.PixelToScreenX(px0);
        var right = canvas.PixelToScreenX(px1);

        // Lines on internal boundaries only (the image edge is left to the background contrast).
        for (var x = ((px0 / step) + 1) * step; x < px1; x += step)
        {
            if (skipStep > 0 && x % skipStep == 0)
            {
                continue;
            }

            // One device pixel to the left of the boundary when possible so the line hugs the cell edge.
            context.FillRectangle(brush, new Rect(canvas.PixelToScreenX(x) - hair, top, hair, bottom - top));
        }

        for (var y = ((py0 / step) + 1) * step; y < py1; y += step)
        {
            if (skipStep > 0 && y % skipStep == 0)
            {
                continue;
            }

            context.FillRectangle(brush, new Rect(left, canvas.PixelToScreenY(y) - hair, right - left, hair));
        }
    }
}
