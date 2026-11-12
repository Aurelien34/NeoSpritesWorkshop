using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Services;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Zoomable, pannable pixel-art view of a <see cref="PixelBuffer"/>, the base of every graphical view
/// (captures, scene, fix layer, palettes). Nearest-neighbour only: one image pixel always covers an integer
/// number of device pixels (<see cref="DevicePixelsPerPixel"/>) and the image origin sits on a device pixel,
/// so nothing is blurred at any zoom or display scaling.
/// <para>
/// Input: wheel = zoom centred on the cursor (Ctrl/Cmd + wheel too; touchpad scrolling pans), Ctrl/Cmd + = / − / 0 / 9
/// = zoom in / out / 100 % / fit, middle button or Space + left drag = pan, G = toggle the <see cref="GridOverlay"/>s.
/// Left button: <see cref="PixelPressed"/>, <see cref="PixelDragged"/>, <see cref="PixelReleased"/>, <see cref="PixelClick"/>;
/// with <see cref="IsSelectionEnabled"/>, also rubber band, item drag with snapping (Escape cancels) and drag and drop.
/// </para>
/// After changing pixels of <see cref="Source"/>, call <see cref="Invalidate"/>.
/// </summary>
public partial class PixelCanvas : Control
{
    public const int MinZoom = 1;
    public const int MaxZoom = 16;

    /// <summary>Pointer travel (logical units) above which a press/release is no longer a click.</summary>
    public const double ClickTolerance = 4;

    /// <summary>Logical units panned per wheel unit of a touchpad scroll.</summary>
    public const double WheelPanStep = 50;

    public static readonly StyledProperty<PixelBuffer?> SourceProperty =
        AvaloniaProperty.Register<PixelCanvas, PixelBuffer?>(nameof(Source));

    public static readonly StyledProperty<int> ZoomProperty =
        AvaloniaProperty.Register<PixelCanvas, int>(nameof(Zoom), 1, defaultBindingMode: BindingMode.TwoWay, coerce: (_, z) => Math.Clamp(z, MinZoom, MaxZoom));

    public static readonly StyledProperty<Vector> OffsetProperty =
        AvaloniaProperty.Register<PixelCanvas, Vector>(nameof(Offset), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        Border.BackgroundProperty.AddOwner<PixelCanvas>();

    public static readonly DirectProperty<PixelCanvas, bool> IsPanningProperty =
        AvaloniaProperty.RegisterDirect<PixelCanvas, bool>(nameof(IsPanning), c => c.IsPanning);

    private static readonly IBrush DefaultBackground = new ImmutableSolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x2E));
    private static readonly RenderOptions NearestNeighbour = new() { BitmapInterpolationMode = BitmapInterpolationMode.None, EdgeMode = EdgeMode.Aliased };
    private static Cursor? s_panCursor;

    private readonly PixelBufferBitmap _bitmap = new();
    private readonly List<ICanvasOverlay> _subscribedOverlays = [];
    private TopLevel? _topLevel;
    private bool _isAttached;
    private bool _viewInitialized;
    private bool _changingView;

    // Pointer state.
    private bool _isPanning;
    private Point _panStartPoint;
    private Vector _panStartOffset;
    private bool _spaceHeld;
    private bool _leftDown;
    private bool _movedBeyondClick;
    private Point _pressPoint;
    private int _lastDragX;
    private int _lastDragY;
    private bool _hasHover;
    private int _hoverX;
    private int _hoverY;
    private Point? _lastPointer;
    private double _wheelZoomAccumulator;
    private double _magnifyAccumulator;

    static PixelCanvas()
    {
        AffectsRender<PixelCanvas>(ZoomProperty, OffsetProperty, BackgroundProperty);
        FocusableProperty.OverrideDefaultValue<PixelCanvas>(true);
        ClipToBoundsProperty.OverrideDefaultValue<PixelCanvas>(true);
    }

    public PixelCanvas()
    {
        Background = DefaultBackground;
        Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        Overlays.CollectionChanged += (_, _) => SyncOverlaySubscriptions();
        AddHandler(PointerTouchPadGestureMagnifyEvent, OnTouchPadMagnify);
        InitializeInteraction();
    }

    /// <summary>Raised when the pixel under the pointer changes (not while panning).</summary>
    public event EventHandler<PixelPointerEventArgs>? PixelHover;

    /// <summary>Raised when the pointer leaves the canvas.</summary>
    public event EventHandler? PixelHoverEnded;

    /// <summary>Left button pressed and released without moving more than <see cref="ClickTolerance"/> (raised after <see cref="PixelReleased"/>).</summary>
    public event EventHandler<PixelPointerEventArgs>? PixelClick;

    /// <summary>Left button pressed (start of an elementary drag; the pointer is captured).</summary>
    public event EventHandler<PixelPointerEventArgs>? PixelPressed;

    /// <summary>Left button held and the pointer moved to another pixel (no snapping, raised once per pixel change).</summary>
    public event EventHandler<PixelPointerEventArgs>? PixelDragged;

    /// <summary>Left button released, or capture lost, after <see cref="PixelPressed"/>.</summary>
    public event EventHandler<PixelPointerEventArgs>? PixelReleased;

    /// <summary>Image shown (null = empty canvas). Changing its pixels requires <see cref="Invalidate"/>.</summary>
    public PixelBuffer? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>Integer zoom, <see cref="MinZoom"/>–<see cref="MaxZoom"/> (two-way by default).</summary>
    public int Zoom
    {
        get => GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>
    /// Position of the image origin (top-left of pixel 0, 0) in the control, logical units (two-way by default).
    /// Rendering rounds it to the nearest device pixel; interactive changes store already rounded values.
    /// </summary>
    public Vector Offset
    {
        get => GetValue(OffsetProperty);
        set => SetValue(OffsetProperty, value);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>True while the view is being dragged (middle button or Space + left button).</summary>
    public bool IsPanning
    {
        get => _isPanning;
        private set => SetAndRaise(IsPanningProperty, ref _isPanning, value);
    }

    /// <summary>Overlays drawn over the image, in order (grid, screen frame; T21b: highlights, selection...).</summary>
    public AvaloniaList<ICanvasOverlay> Overlays { get; } = [];

    /// <summary>Device pixels per logical unit of the window (1.25 at 125 %). Tests may override it.</summary>
    public double RenderScaling => RenderScalingOverride ?? _topLevel?.RenderScaling ?? 1;

    /// <summary>Device pixels covered by one image pixel: <c>max(1, round(Zoom × RenderScaling))</c>.</summary>
    public int DevicePixelsPerPixel => GetDevicePixelsPerPixel(Zoom, RenderScaling);

    /// <summary>Logical units covered by one image pixel (equals <see cref="Zoom"/> at 100 % scaling).</summary>
    public double Scale => DevicePixelsPerPixel / RenderScaling;

    /// <summary>The bitmap mirror of <see cref="Source"/> (diagnostics and tests).</summary>
    public PixelBufferBitmap Bitmap => _bitmap;

    internal double? RenderScalingOverride { get; set; }

    /// <summary>Device pixels per image pixel for a zoom and a display scaling (rounded, at least 1).</summary>
    public static int GetDevicePixelsPerPixel(int zoom, double renderScaling) =>
        Math.Max(1, (int)Math.Round(zoom * renderScaling, MidpointRounding.AwayFromZero));

    /// <summary>
    /// Notifies that pixels of <see cref="Source"/> changed: only <paramref name="rect"/> (whole image when null)
    /// is copied to the display bitmap, at the next render.
    /// </summary>
    public void Invalidate(CorePixelRect? rect = null)
    {
        _bitmap.Invalidate(rect);
        InvalidateVisual();
    }

    /// <summary>Current view geometry, as passed to the overlays.</summary>
    public CanvasRenderContext GetRenderContext()
    {
        var s = RenderScaling;
        var offset = Offset;
        var source = Source;
        return new CanvasRenderContext(
            Bounds.Size,
            source?.Width ?? 0,
            source?.Height ?? 0,
            Zoom,
            s,
            DevicePixelsPerPixel,
            RoundDevice(offset.X * s),
            RoundDevice(offset.Y * s));
    }

    /// <summary>Image coordinates (fractional pixels) under a point of the control.</summary>
    public Point ScreenToPixel(Point screen)
    {
        var c = GetRenderContext();
        return new Point(c.ScreenToPixelX(screen.X), c.ScreenToPixelY(screen.Y));
    }

    /// <summary>Point of the control (logical units) of image coordinates; integer pixels map to their top-left corner.</summary>
    public Point PixelToScreen(Point pixel)
    {
        var c = GetRenderContext();
        return c.PixelToScreen(pixel.X, pixel.Y);
    }

    /// <summary>Pixel under a point of the control (floored; may be outside the image).</summary>
    public PixelPoint GetPixelAt(Point screen)
    {
        var p = ScreenToPixel(screen);
        return new PixelPoint((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
    }

    /// <summary>True if (<paramref name="x"/>, <paramref name="y"/>) is a pixel of <see cref="Source"/>.</summary>
    public bool IsInImage(int x, int y) => Source is { } s && x >= 0 && y >= 0 && x < s.Width && y < s.Height;

    /// <summary>Sets the zoom while keeping the image pixel under <paramref name="anchor"/> (control coordinates) under it.</summary>
    public void ZoomAt(int zoom, Point anchor)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        var oldZoom = Zoom;
        if (zoom == oldZoom)
        {
            return;
        }

        _changingView = true;
        try
        {
            SetCurrentValue(ZoomProperty, zoom);
            KeepAnchor(oldZoom, zoom, anchor);
        }
        finally
        {
            _changingView = false;
        }

        _viewInitialized = true;
    }

    /// <summary>Zooms in one step, centred on <paramref name="anchor"/> (default: pointer if over the canvas, else centre).</summary>
    public void ZoomIn(Point? anchor = null) => ZoomAt(Zoom + 1, anchor ?? DefaultAnchor);

    public void ZoomOut(Point? anchor = null) => ZoomAt(Zoom - 1, anchor ?? DefaultAnchor);

    /// <summary>Zoom 1× (« 100 % »), centred like <see cref="ZoomIn"/>.</summary>
    public void ResetZoom(Point? anchor = null) => ZoomAt(1, anchor ?? DefaultAnchor);

    /// <summary>Largest integer zoom showing the whole image (at least 1×), image centred.</summary>
    public void ZoomToFit()
    {
        var source = Source;
        var size = Bounds.Size;
        if (source is null || size.Width <= 0 || size.Height <= 0)
        {
            return;
        }

        var s = RenderScaling;
        var zoom = MinZoom;
        for (var z = MaxZoom; z > MinZoom; z--)
        {
            var n = GetDevicePixelsPerPixel(z, s);
            if (source.Width * n <= size.Width * s && source.Height * n <= size.Height * s)
            {
                zoom = z;
                break;
            }
        }

        _changingView = true;
        try
        {
            SetCurrentValue(ZoomProperty, zoom);
        }
        finally
        {
            _changingView = false;
        }

        CenterImage();
    }

    /// <summary>Centres the image in the control at the current zoom.</summary>
    public void CenterImage()
    {
        var source = Source;
        if (source is null)
        {
            return;
        }

        var s = RenderScaling;
        var n = DevicePixelsPerPixel;
        SetOffsetDevice(
            RoundDevice(((Bounds.Width * s) - (source.Width * n)) / 2),
            RoundDevice(((Bounds.Height * s) - (source.Height * n)) / 2));
    }

    /// <summary>Moves the view by <paramref name="delta"/> logical units (rounded to device pixels).</summary>
    public void PanBy(Vector delta)
    {
        var s = RenderScaling;
        var offset = Offset;
        SetOffsetDevice(RoundDevice((offset.X + delta.X) * s), RoundDevice((offset.Y + delta.Y) * s));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            _bitmap.Source = change.GetNewValue<PixelBuffer?>();
            InvalidateVisual();
            TryInitializeView();
        }
        else if (change.Property == AllowItemDropProperty || change.Property == IsSelectionEnabledProperty)
        {
            OnInteractionPropertyChanged(change);
        }
        else if (change.Property == ZoomProperty)
        {
            if (!_changingView)
            {
                // Zoom set from outside (binding, code): keep the centre of the view in place.
                _viewInitialized = true;
                KeepAnchor(change.GetOldValue<int>(), change.GetNewValue<int>(), new Point(Bounds.Width / 2, Bounds.Height / 2));
            }
        }
        else if (change.Property == OffsetProperty)
        {
            if (!_changingView)
            {
                _viewInitialized = true;
            }
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        TryInitializeView();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isAttached = true;
        SyncOverlaySubscriptions();
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel is not null)
        {
            _topLevel.ScalingChanged += OnScalingChanged;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        // Overlays may outlive the canvas (held by a view model): never let them keep it alive.
        _isAttached = false;
        SyncOverlaySubscriptions();
        if (_topLevel is not null)
        {
            _topLevel.ScalingChanged -= OnScalingChanged;
            _topLevel = null;
        }
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (Background is { } background)
        {
            context.FillRectangle(background, new Rect(size));
        }

        var canvas = GetRenderContext();
        var bitmap = _bitmap.Flush();
        if (bitmap is not null)
        {
            canvas.GetVisiblePixelRange(out var x0, out var y0, out var x1, out var y1);
            x0 = Math.Max(0, x0);
            y0 = Math.Max(0, y0);
            x1 = Math.Min(canvas.ImageWidth, x1);
            y1 = Math.Min(canvas.ImageHeight, y1);
            if (x1 > x0 && y1 > y0)
            {
                // Only the visible part, cut on whole pixels: same result, less work at high zoom.
                using (context.PushRenderOptions(NearestNeighbour))
                {
                    context.DrawImage(bitmap, new Rect(x0, y0, x1 - x0, y1 - y0), canvas.PixelRectToScreen(x0, y0, x1 - x0, y1 - y0));
                }
            }
        }

        var overlays = Overlays;
        for (var i = 0; i < overlays.Count; i++)
        {
            var overlay = overlays[i];
            if (!overlay.IsVisible)
            {
                continue;
            }

            if (overlay.Space == CanvasOverlaySpace.Pixel)
            {
                var scale = canvas.Scale;
                var origin = canvas.Offset;
                using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(origin.X, origin.Y)))
                {
                    overlay.Render(context, in canvas);
                }
            }
            else
            {
                overlay.Render(context, in canvas);
            }
        }

        // Built-in interaction overlays, always on top (all in screen space).
        if (DropPreview.IsActive && DropPreview.IsVisible)
        {
            DropPreview.Render(context, in canvas);
        }

        if (Marquee.Rect is not null && Marquee.IsVisible)
        {
            Marquee.Render(context, in canvas);
        }

        if ((SnapGuides.GuideX is not null || SnapGuides.GuideY is not null) && SnapGuides.IsVisible)
        {
            SnapGuides.Render(context, in canvas);
        }
    }

    // ----- Input ------------------------------------------------------------------------------

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        var position = point.Position;
        _lastPointer = position;
        Focus(NavigationMethod.Pointer);

        if (_isPanning || _leftDown)
        {
            return;
        }

        var kind = point.Properties.PointerUpdateKind;
        if (kind == PointerUpdateKind.MiddleButtonPressed || (kind == PointerUpdateKind.LeftButtonPressed && _spaceHeld))
        {
            _panStartPoint = position;
            _panStartOffset = Offset;
            IsPanning = true;
            e.Pointer.Capture(this);
            UpdateCursor();
            e.Handled = true;
        }
        else if (kind == PointerUpdateKind.LeftButtonPressed)
        {
            _leftDown = true;
            _movedBeyondClick = false;
            _pressPoint = position;
            var args = CreateArgs(position, e.KeyModifiers);
            _lastDragX = args.X;
            _lastDragY = args.Y;
            e.Pointer.Capture(this);
            e.Handled = true;
            PixelPressed?.Invoke(this, args);
            BeginGesture(e, args);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);
        _lastPointer = position;

        if (_isPanning)
        {
            var s = RenderScaling;
            var delta = position - _panStartPoint;
            SetOffsetDevice(RoundDevice((_panStartOffset.X + delta.X) * s), RoundDevice((_panStartOffset.Y + delta.Y) * s));
            e.Handled = true;
            return;
        }

        var args = CreateArgs(position, e.KeyModifiers);
        if (!_hasHover || args.X != _hoverX || args.Y != _hoverY)
        {
            _hasHover = true;
            _hoverX = args.X;
            _hoverY = args.Y;
            PixelHover?.Invoke(this, args);
        }

        if (_leftDown)
        {
            var travel = position - _pressPoint;
            if (Math.Abs(travel.X) > ClickTolerance || Math.Abs(travel.Y) > ClickTolerance)
            {
                _movedBeyondClick = true;
            }

            if (args.X != _lastDragX || args.Y != _lastDragY)
            {
                _lastDragX = args.X;
                _lastDragY = args.Y;
                PixelDragged?.Invoke(this, args);
            }

            UpdateGesture(position, args);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var position = e.GetPosition(this);
        if (_isPanning)
        {
            if (e.InitialPressMouseButton is MouseButton.Middle or MouseButton.Left)
            {
                EndPan();
                e.Pointer.Capture(null);
                e.Handled = true;
            }

            return;
        }

        if (_leftDown && e.InitialPressMouseButton == MouseButton.Left)
        {
            _leftDown = false;
            var args = CreateArgs(position, e.KeyModifiers);
            e.Pointer.Capture(null);
            e.Handled = true;
            PixelReleased?.Invoke(this, args);
            CompleteGesture(args);
            if (!_movedBeyondClick)
            {
                PixelClick?.Invoke(this, args);
            }
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_isPanning)
        {
            EndPan();
        }

        if (_leftDown)
        {
            _leftDown = false;
            PixelReleased?.Invoke(this, new PixelPointerEventArgs(_lastDragX, _lastDragY, IsInImage(_lastDragX, _lastDragY), KeyModifiers.None));
            AbortGesture();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_isPanning || _leftDown)
        {
            return;
        }

        _lastPointer = null;
        if (_hasHover)
        {
            _hasHover = false;
            PixelHoverEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var position = e.GetPosition(this);
        _lastPointer = position;
        var delta = e.Delta;
        var zoomModifier = (e.KeyModifiers & Shortcuts.Command) != 0;

        // A mouse wheel gives whole vertical notches; a touchpad gives fractional and/or horizontal deltas.
        var isTouchPadScroll = delta.X != 0 || delta.Y != Math.Round(delta.Y);
        if (!zoomModifier && (isTouchPadScroll || (e.KeyModifiers & KeyModifiers.Shift) != 0))
        {
            var pan = (e.KeyModifiers & KeyModifiers.Shift) != 0 && delta.X == 0 ? new Vector(delta.Y, 0) : delta;
            PanBy(pan * WheelPanStep);
        }
        else
        {
            _wheelZoomAccumulator += delta.Y;
            var steps = (int)Math.Truncate(_wheelZoomAccumulator);
            if (steps != 0)
            {
                _wheelZoomAccumulator -= steps;
                ZoomAt(Zoom + steps, position);
            }
        }

        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
        {
            return;
        }

        var modifiers = e.KeyModifiers;
        if (e.Key == Key.Escape && CancelInteraction())
        {
            e.Handled = true;
            return;
        }

        if (modifiers == Shortcuts.Command || modifiers == (Shortcuts.Command | KeyModifiers.Shift))
        {
            switch (e.Key)
            {
                case Key.OemPlus or Key.Add:
                    ZoomIn();
                    e.Handled = true;
                    return;
                case Key.OemMinus or Key.Subtract:
                    ZoomOut();
                    e.Handled = true;
                    return;
                case Key.D0 or Key.NumPad0 when modifiers == Shortcuts.Command:
                    ResetZoom();
                    e.Handled = true;
                    return;
                case Key.D9 or Key.NumPad9 when modifiers == Shortcuts.Command:
                    ZoomToFit();
                    e.Handled = true;
                    return;
            }
        }
        else if (modifiers == KeyModifiers.None)
        {
            switch (e.Key)
            {
                case Key.Space:
                    _spaceHeld = true;
                    UpdateCursor();
                    e.Handled = true;
                    return;
                case Key.G:
                    ToggleGrids();
                    e.Handled = true;
                    return;
            }
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space && _spaceHeld)
        {
            _spaceHeld = false;
            UpdateCursor();
            e.Handled = true;
        }
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        _spaceHeld = false;
        UpdateCursor();
    }

    private void OnTouchPadMagnify(object? sender, PointerDeltaEventArgs e)
    {
        // Pinch: accumulate the magnification and zoom one step per 0.2.
        _magnifyAccumulator += e.Delta.X;
        var steps = (int)Math.Truncate(_magnifyAccumulator / 0.2);
        if (steps != 0)
        {
            _magnifyAccumulator -= steps * 0.2;
            ZoomAt(Zoom + steps, e.GetPosition(this));
        }

        e.Handled = true;
    }

    // ----- Helpers ----------------------------------------------------------------------------

    private Point DefaultAnchor => _lastPointer ?? new Point(Bounds.Width / 2, Bounds.Height / 2);

    private static double RoundDevice(double value) => Math.Round(value, MidpointRounding.AwayFromZero);

    private PixelPointerEventArgs CreateArgs(Point position, KeyModifiers modifiers)
    {
        var p = GetPixelAt(position);
        return new PixelPointerEventArgs(p.X, p.Y, IsInImage(p.X, p.Y), modifiers);
    }

    private void SetOffsetDevice(double x, double y)
    {
        var s = RenderScaling;
        _changingView = true;
        try
        {
            SetCurrentValue(OffsetProperty, new Vector(x / s, y / s));
        }
        finally
        {
            _changingView = false;
        }

        _viewInitialized = true;
    }

    /// <summary>
    /// After a zoom change, moves the image so that the pixel under <paramref name="anchor"/> stays under it.
    /// The offset is rounded to a device pixel, then clamped so the rounding never moves the anchor to a
    /// neighbouring pixel.
    /// </summary>
    private void KeepAnchor(int oldZoom, int newZoom, Point anchor)
    {
        var s = RenderScaling;
        var oldN = GetDevicePixelsPerPixel(oldZoom, s);
        var newN = GetDevicePixelsPerPixel(newZoom, s);
        var offset = Offset;
        var newOffsets = (X: 0.0, Y: 0.0);
        for (var axis = 0; axis < 2; axis++)
        {
            var a = (axis == 0 ? anchor.X : anchor.Y) * s;
            var off = RoundDevice((axis == 0 ? offset.X : offset.Y) * s);
            var image = (a - off) / oldN;
            var pixel = Math.Floor(image);
            var candidate = RoundDevice(a - (image * newN));
            var hi = a - (pixel * newN);          // offset placing the anchor on the left edge of the pixel
            var lo = a - ((pixel + 1) * newN);    // exclusive: anchor on the right edge (next pixel)
            if (candidate > hi)
            {
                candidate = Math.Floor(hi);
            }
            else if (candidate <= lo)
            {
                candidate = Math.Floor(lo) + 1;
            }

            if (axis == 0)
            {
                newOffsets.X = candidate;
            }
            else
            {
                newOffsets.Y = candidate;
            }
        }

        SetOffsetDevice(newOffsets.X, newOffsets.Y);
    }

    private void TryInitializeView()
    {
        if (_viewInitialized || Source is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        ZoomToFit();
        _viewInitialized = true;
    }

    private void EndPan()
    {
        IsPanning = false;
        UpdateCursor();
    }

    private void ToggleGrids()
    {
        var overlays = Overlays;
        for (var i = 0; i < overlays.Count; i++)
        {
            if (overlays[i] is GridOverlay grid)
            {
                grid.IsVisible = !grid.IsVisible;
            }
        }
    }

    private void UpdateCursor()
    {
        if (_isPanning || _spaceHeld)
        {
            s_panCursor ??= new Cursor(StandardCursorType.SizeAll);
            Cursor = s_panCursor;
        }
        else
        {
            Cursor = null;
        }
    }

    private void OnScalingChanged(object? sender, EventArgs e) => InvalidateVisual();

    private void OnOverlayInvalidated(object? sender, EventArgs e) => InvalidateVisual();

    private void SyncOverlaySubscriptions()
    {
        foreach (var overlay in _subscribedOverlays)
        {
            overlay.Invalidated -= OnOverlayInvalidated;
        }

        _subscribedOverlays.Clear();
        if (!_isAttached)
        {
            return;
        }

        foreach (var overlay in Overlays)
        {
            overlay.Invalidated += OnOverlayInvalidated;
            _subscribedOverlays.Add(overlay);
        }

        foreach (var overlay in (ICanvasOverlay[])[Marquee, SnapGuides, DropPreview])
        {
            overlay.Invalidated += OnOverlayInvalidated;
            _subscribedOverlays.Add(overlay);
        }

        InvalidateVisual();
    }
}
