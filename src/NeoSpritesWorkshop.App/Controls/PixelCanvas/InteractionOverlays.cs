using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>Drawing helpers shared by the overlays (allocation-free, device-pixel aligned).</summary>
public static class CanvasOverlayDrawing
{
    /// <summary>Thickness (logical units) of a crisp line about one logical unit wide: a whole number of device pixels, at least one.</summary>
    public static double LineThickness(in CanvasRenderContext canvas) =>
        Math.Max(1, Math.Round(canvas.RenderScaling, MidpointRounding.AwayFromZero)) / canvas.RenderScaling;

    /// <summary>Strokes <paramref name="rect"/> (screen) with a band of <paramref name="thickness"/> drawn just outside it, so no covered pixel is hidden.</summary>
    public static void StrokeOutside(DrawingContext context, IBrush brush, Rect rect, double thickness)
    {
        context.FillRectangle(brush, new Rect(rect.Left - thickness, rect.Top - thickness, rect.Width + (2 * thickness), thickness));
        context.FillRectangle(brush, new Rect(rect.Left - thickness, rect.Bottom, rect.Width + (2 * thickness), thickness));
        context.FillRectangle(brush, new Rect(rect.Left - thickness, rect.Top, thickness, rect.Height));
        context.FillRectangle(brush, new Rect(rect.Right, rect.Top, thickness, rect.Height));
    }

    /// <summary>Strokes <paramref name="rect"/> with a band drawn just inside it.</summary>
    public static void StrokeInside(DrawingContext context, IBrush brush, Rect rect, double thickness)
    {
        if (rect.Width <= 2 * thickness || rect.Height <= 2 * thickness)
        {
            context.FillRectangle(brush, rect);
            return;
        }

        context.FillRectangle(brush, new Rect(rect.Left, rect.Top, rect.Width, thickness));
        context.FillRectangle(brush, new Rect(rect.Left, rect.Bottom - thickness, rect.Width, thickness));
        context.FillRectangle(brush, new Rect(rect.Left, rect.Top + thickness, thickness, rect.Height - (2 * thickness)));
        context.FillRectangle(brush, new Rect(rect.Right - thickness, rect.Top + thickness, thickness, rect.Height - (2 * thickness)));
    }

    /// <summary>Screen rectangle of a pixel rectangle; false when it is empty or entirely outside the viewport (with a margin for outlines and handles).</summary>
    public static bool TryGetVisibleScreenRect(in CanvasRenderContext canvas, CorePixelRect rect, out Rect screen)
    {
        screen = default;
        if (rect.IsEmpty)
        {
            return false;
        }

        screen = canvas.PixelRectToScreen(rect.X, rect.Y, rect.Width, rect.Height);
        const double margin = 16;
        var size = canvas.ViewportSize;
        return screen.Right >= -margin && screen.Bottom >= -margin && screen.Left <= size.Width + margin && screen.Top <= size.Height + margin;
    }
}

/// <summary>
/// Selection and hover highlights (P3, P4): an outline just outside each selected rectangle, with a dark halo
/// for contrast, a light fill, corner handles, and a thinner outline for the hovered rectangle. The view owns
/// the state: fill <see cref="Selected"/> then call <see cref="CanvasOverlay.Invalidate"/>; during a drag,
/// <see cref="SetMoveOffset"/> moves the drawn selection without touching the list.
/// </summary>
public sealed class SelectionOverlay : CanvasOverlay
{
    private CorePixelRect? _hovered;
    private int _moveX;
    private int _moveY;
    private bool _showHandles = true;
    private double _handleSize = 5;
    private IBrush _selectionBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x30, 0xD0, 0xFF));
    private IBrush? _selectionFill = new ImmutableSolidColorBrush(Color.FromArgb(0x30, 0x30, 0xD0, 0xFF));
    private IBrush _haloBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0x00, 0x00, 0x00));
    private IBrush _hoverBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF));
    private IBrush _handleBrush = new ImmutableSolidColorBrush(Colors.White);

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

    /// <summary>Selected rectangles (image pixels). Call <see cref="CanvasOverlay.Invalidate"/> after changing the list.</summary>
    public List<CorePixelRect> Selected { get; } = [];

    /// <summary>Hovered rectangle (null = none).</summary>
    public CorePixelRect? Hovered
    {
        get => _hovered;
        set => SetAndInvalidate(ref _hovered, value);
    }

    /// <summary>Horizontal offset (pixels) applied to the drawn selection, see <see cref="SetMoveOffset"/>.</summary>
    public int MoveX => _moveX;

    public int MoveY => _moveY;

    /// <summary>Draws handles at the corners of each selected rectangle.</summary>
    public bool ShowHandles
    {
        get => _showHandles;
        set => SetAndInvalidate(ref _showHandles, value);
    }

    /// <summary>Side of a handle in logical units (rounded to device pixels).</summary>
    public double HandleSize
    {
        get => _handleSize;
        set => SetAndInvalidate(ref _handleSize, value);
    }

    public IBrush SelectionBrush
    {
        get => _selectionBrush;
        set => SetAndInvalidate(ref _selectionBrush, value);
    }

    /// <summary>Fill over the selected pixels (null = none).</summary>
    public IBrush? SelectionFill
    {
        get => _selectionFill;
        set => SetAndInvalidate(ref _selectionFill, value);
    }

    public IBrush HaloBrush
    {
        get => _haloBrush;
        set => SetAndInvalidate(ref _haloBrush, value);
    }

    public IBrush HoverBrush
    {
        get => _hoverBrush;
        set => SetAndInvalidate(ref _hoverBrush, value);
    }

    public IBrush HandleBrush
    {
        get => _handleBrush;
        set => SetAndInvalidate(ref _handleBrush, value);
    }

    /// <summary>Moves the drawn selection by (<paramref name="dx"/>, <paramref name="dy"/>) pixels (live drag preview); (0, 0) to reset.</summary>
    public void SetMoveOffset(int dx, int dy)
    {
        if (dx != _moveX || dy != _moveY)
        {
            _moveX = dx;
            _moveY = dy;
            Invalidate();
        }
    }

    /// <summary>Replaces <see cref="Selected"/> and redraws.</summary>
    public void SetSelection(IEnumerable<CorePixelRect> rects)
    {
        Selected.Clear();
        Selected.AddRange(rects);
        Invalidate();
    }

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        var t = CanvasOverlayDrawing.LineThickness(canvas);
        if (_hovered is { } hovered && CanvasOverlayDrawing.TryGetVisibleScreenRect(canvas, hovered, out var hoverRect))
        {
            CanvasOverlayDrawing.StrokeOutside(context, _hoverBrush, hoverRect, canvas.DevicePixel);
        }

        var selected = Selected;
        for (var i = 0; i < selected.Count; i++)
        {
            var r = selected[i];
            r = r with { X = r.X + _moveX, Y = r.Y + _moveY };
            if (!CanvasOverlayDrawing.TryGetVisibleScreenRect(canvas, r, out var screen))
            {
                continue;
            }

            if (_selectionFill is not null)
            {
                context.FillRectangle(_selectionFill, screen);
            }

            CanvasOverlayDrawing.StrokeOutside(context, _haloBrush, screen.Inflate(t), t);
            CanvasOverlayDrawing.StrokeOutside(context, _selectionBrush, screen, t);
            if (_showHandles)
            {
                DrawHandle(context, canvas, screen.Left - t, screen.Top - t, t);
                DrawHandle(context, canvas, screen.Right + t, screen.Top - t, t);
                DrawHandle(context, canvas, screen.Left - t, screen.Bottom + t, t);
                DrawHandle(context, canvas, screen.Right + t, screen.Bottom + t, t);
            }
        }
    }

    private void DrawHandle(DrawingContext context, in CanvasRenderContext canvas, double cx, double cy, double t)
    {
        var s = canvas.RenderScaling;
        var device = Math.Max(3, Math.Round(_handleSize * s, MidpointRounding.AwayFromZero));
        var half = Math.Floor(device / 2) / s;
        var side = device / s;
        var rect = new Rect(cx - half, cy - half, side, side);
        context.FillRectangle(_haloBrush, rect.Inflate(t));
        context.FillRectangle(_handleBrush, rect);
    }
}

/// <summary>Rubber band of a rectangular selection (drawn by the canvas itself, see <see cref="PixelCanvas.Marquee"/>).</summary>
public sealed class MarqueeOverlay : CanvasOverlay
{
    private CorePixelRect? _rect;
    private IBrush _outlineBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x30, 0xD0, 0xFF));
    private IBrush? _fillBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x28, 0x30, 0xD0, 0xFF));
    private IBrush _haloBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0x00, 0x00, 0x00));

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

    /// <summary>Covered pixels (null = hidden).</summary>
    public CorePixelRect? Rect
    {
        get => _rect;
        set => SetAndInvalidate(ref _rect, value);
    }

    public IBrush OutlineBrush
    {
        get => _outlineBrush;
        set => SetAndInvalidate(ref _outlineBrush, value);
    }

    public IBrush? FillBrush
    {
        get => _fillBrush;
        set => SetAndInvalidate(ref _fillBrush, value);
    }

    public IBrush HaloBrush
    {
        get => _haloBrush;
        set => SetAndInvalidate(ref _haloBrush, value);
    }

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        if (_rect is not { } rect || !CanvasOverlayDrawing.TryGetVisibleScreenRect(canvas, rect, out var screen))
        {
            return;
        }

        var t = canvas.DevicePixel;
        if (_fillBrush is not null)
        {
            context.FillRectangle(_fillBrush, screen);
        }

        CanvasOverlayDrawing.StrokeOutside(context, _haloBrush, screen.Inflate(t), t);
        CanvasOverlayDrawing.StrokeOutside(context, _outlineBrush, screen, t);
    }
}

/// <summary>Snapping guides: one-device-pixel lines across the viewport on the edges that attracted a drag (see <see cref="PixelCanvas.SnapGuides"/>).</summary>
public sealed class SnapGuideOverlay : CanvasOverlay
{
    private int? _guideX;
    private int? _guideY;
    private IBrush _brush = new ImmutableSolidColorBrush(Color.FromRgb(0xFF, 0x40, 0xC0));

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

    /// <summary>Image X of the vertical guide (pixel boundary), null = none.</summary>
    public int? GuideX => _guideX;

    /// <summary>Image Y of the horizontal guide, null = none.</summary>
    public int? GuideY => _guideY;

    public IBrush Brush
    {
        get => _brush;
        set => SetAndInvalidate(ref _brush, value);
    }

    /// <summary>Shows the guides (null = hidden); redraws only when they change.</summary>
    public void SetGuides(int? x, int? y)
    {
        if (x != _guideX || y != _guideY)
        {
            _guideX = x;
            _guideY = y;
            Invalidate();
        }
    }

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        var size = canvas.ViewportSize;
        var t = canvas.DevicePixel;
        if (_guideX is { } gx)
        {
            context.FillRectangle(_brush, new Rect(canvas.PixelToScreenX(gx), 0, t, size.Height));
        }

        if (_guideY is { } gy)
        {
            context.FillRectangle(_brush, new Rect(0, canvas.PixelToScreenY(gy), size.Width, t));
        }
    }
}

/// <summary>
/// Drop target feedback (see <see cref="PixelCanvas.DropPreview"/>): a border around the canvas while an item is
/// dragged over it (accent when the drop is accepted, grey when refused) and the rectangle where it would land.
/// </summary>
public sealed class DropPreviewOverlay : CanvasOverlay
{
    private bool _isActive;
    private bool _isAccepted;
    private CorePixelRect? _preview;
    private IBrush _acceptBrush = new ImmutableSolidColorBrush(Color.FromRgb(0x40, 0xE0, 0x80));
    private IBrush _refuseBrush = new ImmutableSolidColorBrush(Color.FromArgb(0xC0, 0x90, 0x90, 0x90));
    private IBrush _previewFill = new ImmutableSolidColorBrush(Color.FromArgb(0x40, 0x40, 0xE0, 0x80));

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

    /// <summary>True while a known item is dragged over the canvas.</summary>
    public bool IsActive => _isActive;

    /// <summary>True when the current drop would be accepted (effect other than none).</summary>
    public bool IsAccepted => _isAccepted;

    /// <summary>Where the dropped bounds would land (shown only when accepted).</summary>
    public CorePixelRect? Preview => _preview;

    public IBrush AcceptBrush
    {
        get => _acceptBrush;
        set => SetAndInvalidate(ref _acceptBrush, value);
    }

    public IBrush RefuseBrush
    {
        get => _refuseBrush;
        set => SetAndInvalidate(ref _refuseBrush, value);
    }

    public IBrush PreviewFill
    {
        get => _previewFill;
        set => SetAndInvalidate(ref _previewFill, value);
    }

    /// <summary>Updates the feedback; redraws only when something changed.</summary>
    public void Set(bool isActive, bool isAccepted, CorePixelRect? preview)
    {
        if (isActive != _isActive || isAccepted != _isAccepted || preview != _preview)
        {
            _isActive = isActive;
            _isAccepted = isAccepted;
            _preview = preview;
            Invalidate();
        }
    }

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        if (!_isActive)
        {
            return;
        }

        var brush = _isAccepted ? _acceptBrush : _refuseBrush;
        var t = 2 * CanvasOverlayDrawing.LineThickness(canvas);
        CanvasOverlayDrawing.StrokeInside(context, brush, new Rect(canvas.ViewportSize), t);
        if (_isAccepted && _preview is { } preview && CanvasOverlayDrawing.TryGetVisibleScreenRect(canvas, preview, out var screen))
        {
            context.FillRectangle(_previewFill, screen);
            CanvasOverlayDrawing.StrokeOutside(context, _acceptBrush, screen, CanvasOverlayDrawing.LineThickness(canvas));
        }
    }
}
