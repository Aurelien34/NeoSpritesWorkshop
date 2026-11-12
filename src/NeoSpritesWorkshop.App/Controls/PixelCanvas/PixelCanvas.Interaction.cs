using Avalonia;
using Avalonia.Input;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Object-editor interaction (T21b): rubber-band selection, item drag with snapping and Escape to cancel,
/// in-process drag and drop between canvases. Enabled by <see cref="IsSelectionEnabled"/>; the elementary
/// events of T21a (<see cref="PixelPressed"/>…) are raised unchanged in every case.
/// </summary>
public partial class PixelCanvas
{
    public static readonly StyledProperty<bool> IsSelectionEnabledProperty =
        AvaloniaProperty.Register<PixelCanvas, bool>(nameof(IsSelectionEnabled));

    public static readonly StyledProperty<CanvasSnapSettings> SnappingProperty =
        AvaloniaProperty.Register<PixelCanvas, CanvasSnapSettings>(nameof(Snapping), CanvasSnapSettings.None);

    public static readonly StyledProperty<bool> AllowItemDropProperty =
        AvaloniaProperty.Register<PixelCanvas, bool>(nameof(AllowItemDrop));

    private readonly PixelItemDragEventArgs _dropArgs = new();
    private GestureState _gesture;
    private int _pressX;
    private int _pressY;
    private PointerPressedEventArgs? _pressEvent;
    private PixelDragStartedEventArgs? _dragArgs;
    private int _dragDx;
    private int _dragDy;

    private enum GestureState
    {
        None,
        Pending,
        PendingOnItem,
        RectSelecting,
        ItemDrag,
        Ignored,
    }

    /// <summary>Rubber band changed during a drag on empty space (once per pixel change).</summary>
    public event EventHandler<PixelRectSelectEventArgs>? RectSelecting;

    /// <summary>Rubber band released: select the items in <see cref="PixelRectSelectEventArgs.Rect"/> (Shift adds, Ctrl/Cmd toggles). Not raised after Escape.</summary>
    public event EventHandler<PixelRectSelectEventArgs>? RectSelect;

    /// <summary>An item drag starts (see <see cref="PixelDragStartedEventArgs"/>: describe the moved bounds, snap targets, drag-and-drop payload).</summary>
    public event EventHandler<PixelDragStartedEventArgs>? DragStarted;

    /// <summary>The snapped delta of the item drag changed.</summary>
    public event EventHandler<PixelDragDeltaEventArgs>? DragDelta;

    /// <summary>The item drag ended: released, canceled (Escape, capture lost) or dragged out to another view.</summary>
    public event EventHandler<PixelDragCompletedEventArgs>? DragCompleted;

    /// <summary>Dragged items enter or move over this canvas (requires <see cref="AllowItemDrop"/>).</summary>
    public event EventHandler<PixelItemDragEventArgs>? ItemDragOver;

    /// <summary>Dragged items were dropped on this canvas with an effect other than none.</summary>
    public event EventHandler<PixelItemDragEventArgs>? ItemDrop;

    /// <summary>A drag and drop started from this canvas ended (on the source canvas).</summary>
    public event EventHandler<PixelDragDropCompletedEventArgs>? ItemDragDropCompleted;

    /// <summary>
    /// Enables rubber-band selection and item drags with the left button. Off by default (paint tools such as
    /// the pencil of T25 only use the elementary events).
    /// </summary>
    public bool IsSelectionEnabled
    {
        get => GetValue(IsSelectionEnabledProperty);
        set => SetValue(IsSelectionEnabledProperty, value);
    }

    /// <summary>
    /// Returns true when an item lies at an image pixel: a press there starts an item drag, elsewhere a rubber band.
    /// Null = no items (always a rubber band). Called once per press.
    /// </summary>
    public Func<int, int, bool>? ItemHitTest { get; set; }

    /// <summary>Snapping of item drags (default none). Holding Alt disables it temporarily.</summary>
    public CanvasSnapSettings Snapping
    {
        get => GetValue(SnappingProperty);
        set => SetValue(SnappingProperty, value);
    }

    /// <summary>Accepts <see cref="PixelCanvasDragData"/> dropped from other views (raises <see cref="ItemDragOver"/> and <see cref="ItemDrop"/>).</summary>
    public bool AllowItemDrop
    {
        get => GetValue(AllowItemDropProperty);
        set => SetValue(AllowItemDropProperty, value);
    }

    /// <summary>Rubber band drawn during a rectangular selection (built in, drawn after <see cref="Overlays"/>; brushes can be changed).</summary>
    public MarqueeOverlay Marquee { get; } = new();

    /// <summary>Guides of the edges that attracted the current drag (built in).</summary>
    public SnapGuideOverlay SnapGuides { get; } = new();

    /// <summary>Drop target feedback (built in).</summary>
    public DropPreviewOverlay DropPreview { get; } = new();

    /// <summary>True while a rubber band or an item drag is in progress.</summary>
    public bool IsInteracting => _gesture is GestureState.RectSelecting or GestureState.ItemDrag;

    /// <summary>Starts the platform drag and drop (tests replace it: headless platforms have no drag source).</summary>
    internal Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>>? DragDropStarter { get; set; }

    /// <summary>Cancels the current rubber band or item drag (Escape): no <see cref="RectSelect"/>, <see cref="DragCompleted"/> with <c>IsCanceled</c>.</summary>
    public bool CancelInteraction()
    {
        switch (_gesture)
        {
            case GestureState.RectSelecting:
                Marquee.Rect = null;
                _gesture = GestureState.Ignored;
                return true;
            case GestureState.ItemDrag:
                EndItemDrag(canceled: true, draggedOut: false);
                _gesture = GestureState.Ignored;
                return true;
            default:
                return false;
        }
    }

    private void InitializeInteraction()
    {
        AddHandler(DragDrop.DragEnterEvent, OnItemDragOver);
        AddHandler(DragDrop.DragOverEvent, OnItemDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnItemDragLeave);
        AddHandler(DragDrop.DropEvent, OnItemDropped);
    }

    private void OnInteractionPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == AllowItemDropProperty)
        {
            DragDrop.SetAllowDrop(this, change.GetNewValue<bool>());
        }
        else if (change.Property == IsSelectionEnabledProperty && !change.GetNewValue<bool>())
        {
            CancelInteraction();
        }
    }

    private void BeginGesture(PointerPressedEventArgs e, in PixelPointerEventArgs args)
    {
        _gesture = GestureState.None;
        if (!IsSelectionEnabled)
        {
            return;
        }

        _pressX = args.X;
        _pressY = args.Y;
        _pressEvent = e;
        _gesture = ItemHitTest is { } hit && hit(args.X, args.Y) ? GestureState.PendingOnItem : GestureState.Pending;
    }

    private void UpdateGesture(Point position, in PixelPointerEventArgs args)
    {
        switch (_gesture)
        {
            case GestureState.Pending when _movedBeyondClick:
                _gesture = GestureState.RectSelecting;
                UpdateRubberBand(args);
                break;
            case GestureState.RectSelecting:
                UpdateRubberBand(args);
                break;
            case GestureState.PendingOnItem when _movedBeyondClick:
                StartItemDrag(args);
                if (_gesture == GestureState.ItemDrag)
                {
                    UpdateItemDrag(position, args);
                }

                break;
            case GestureState.ItemDrag:
                UpdateItemDrag(position, args);
                break;
        }
    }

    private void CompleteGesture(in PixelPointerEventArgs args)
    {
        var state = _gesture;
        _gesture = GestureState.None;
        _pressEvent = null;
        if (state == GestureState.RectSelecting)
        {
            var rect = Marquee.Rect ?? GetRubberBand(args.X, args.Y);
            Marquee.Rect = null;
            RectSelect?.Invoke(this, new PixelRectSelectEventArgs(rect, args.Modifiers));
        }
        else if (state == GestureState.ItemDrag)
        {
            EndItemDrag(canceled: false, draggedOut: false);
        }
    }

    /// <summary>Capture lost or button released elsewhere: cancel what is in progress.</summary>
    private void AbortGesture()
    {
        CancelInteraction();
        _gesture = GestureState.None;
        _pressEvent = null;
    }

    private CorePixelRect GetRubberBand(int x, int y) =>
        CorePixelRect.FromEdges(Math.Min(_pressX, x), Math.Min(_pressY, y), Math.Max(_pressX, x) + 1, Math.Max(_pressY, y) + 1);

    private void UpdateRubberBand(in PixelPointerEventArgs args)
    {
        var rect = GetRubberBand(args.X, args.Y);
        if (Marquee.Rect != rect)
        {
            Marquee.Rect = rect;
            RectSelecting?.Invoke(this, new PixelRectSelectEventArgs(rect, args.Modifiers));
        }
    }

    private void StartItemDrag(in PixelPointerEventArgs args)
    {
        var started = new PixelDragStartedEventArgs(_pressX, _pressY, args.Modifiers);
        DragStarted?.Invoke(this, started);
        if (started.Cancel)
        {
            _gesture = GestureState.Ignored;
            return;
        }

        _dragArgs = started;
        _dragDx = 0;
        _dragDy = 0;
        _gesture = GestureState.ItemDrag;
    }

    private void UpdateItemDrag(Point position, in PixelPointerEventArgs args)
    {
        var drag = _dragArgs!;
        if (drag.DragDropPayload is not null && !new Rect(Bounds.Size).Contains(position) && _pressEvent is not null)
        {
            StartDragOut(drag);
            return;
        }

        var rawDx = args.X - _pressX;
        var rawDy = args.Y - _pressY;
        var snapping = Snapping;
        var result = snapping.IsEnabled && (args.Modifiers & KeyModifiers.Alt) == 0
            ? CanvasSnapper.Snap(drag.MovingBounds, rawDx, rawDy, snapping, drag.SnapTargets)
            : new CanvasSnapResult(rawDx, rawDy, null, null);
        SnapGuides.SetGuides(result.GuideX, result.GuideY);
        if (result.Dx != _dragDx || result.Dy != _dragDy)
        {
            _dragDx = result.Dx;
            _dragDy = result.Dy;
            DragDelta?.Invoke(this, new PixelDragDeltaEventArgs(result.Dx, result.Dy, rawDx, rawDy, result.GuideX, result.GuideY, args.Modifiers));
        }
    }

    private void EndItemDrag(bool canceled, bool draggedOut)
    {
        SnapGuides.SetGuides(null, null);
        var (dx, dy) = canceled ? (0, 0) : (_dragDx, _dragDy);
        _dragArgs = null;
        _dragDx = 0;
        _dragDy = 0;
        DragCompleted?.Invoke(this, new PixelDragCompletedEventArgs(dx, dy, canceled, draggedOut));
    }

    private async void StartDragOut(PixelDragStartedEventArgs drag)
    {
        var pressEvent = _pressEvent!;
        var bounds = drag.MovingBounds;
        var data = new PixelCanvasDragData(drag.DragDropPayload!, bounds, _pressX - bounds.X, _pressY - bounds.Y, this);
        var allowed = drag.AllowedEffects;
        EndItemDrag(canceled: true, draggedOut: true);
        _gesture = GestureState.Ignored;
        _pressEvent = null;

        var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(PixelCanvasDragData.Format, data));
        var starter = DragDropStarter ?? DragDrop.DoDragDropAsync;
        DragDropEffects effect;
        try
        {
            effect = await starter(pressEvent, transfer, allowed);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // async void: an exception escaping here would bring the application down. A failed platform
            // drag simply ends with no effect (the items stay where they were).
            effect = DragDropEffects.None;
        }

        ItemDragDropCompleted?.Invoke(this, new PixelDragDropCompletedEventArgs(data, effect));
    }

    // ----- Drop target ------------------------------------------------------------------------

    private bool PrepareDropArgs(DragEventArgs e)
    {
        if (!AllowItemDrop || e.DataTransfer.TryGetValue(PixelCanvasDragData.Format) is not { } data)
        {
            return false;
        }

        var position = e.GetPosition(this);
        var pixel = GetPixelAt(position);
        var modifiers = e.KeyModifiers;
        var allowed = e.DragEffects; // on entry: the effects allowed by the source
        var args = _dropArgs;
        args.Data = data;
        args.X = pixel.X;
        args.Y = pixel.Y;
        args.Modifiers = modifiers;
        args.AllowedEffects = allowed;

        var x = pixel.X - data.GrabX;
        var y = pixel.Y - data.GrabY;
        var grid = Snapping.GridSize;
        if (grid > 0 && (modifiers & KeyModifiers.Alt) == 0)
        {
            x = CanvasSnapper.RoundToGrid(x, grid);
            y = CanvasSnapper.RoundToGrid(y, grid);
        }

        args.DropBounds = new CorePixelRect(x, y, data.Bounds.Width, data.Bounds.Height);
        var wanted = (modifiers & Services.Shortcuts.Command) != 0 ? DragDropEffects.Copy : DragDropEffects.Move;
        args.Effect = ReferenceEquals(data.Source, this) ? DragDropEffects.None
            : (allowed & wanted) != 0 ? wanted
            : (allowed & DragDropEffects.Move) != 0 ? DragDropEffects.Move
            : allowed & DragDropEffects.Copy;
        return true;
    }

    private void OnItemDragOver(object? sender, DragEventArgs e)
    {
        if (!PrepareDropArgs(e))
        {
            return;
        }

        ItemDragOver?.Invoke(this, _dropArgs);
        var effect = _dropArgs.Effect & _dropArgs.AllowedEffects;
        e.DragEffects = effect;
        e.Handled = true;
        DropPreview.Set(true, effect != DragDropEffects.None, _dropArgs.DropBounds);
    }

    private void OnItemDragLeave(object? sender, DragEventArgs e) => DropPreview.Set(false, false, null);

    private void OnItemDropped(object? sender, DragEventArgs e)
    {
        DropPreview.Set(false, false, null);
        if (!PrepareDropArgs(e))
        {
            return;
        }

        ItemDragOver?.Invoke(this, _dropArgs);
        var effect = _dropArgs.Effect & _dropArgs.AllowedEffects;
        _dropArgs.Effect = effect;
        e.DragEffects = effect;
        e.Handled = true;
        if (effect != DragDropEffects.None)
        {
            ItemDrop?.Invoke(this, _dropArgs);
            e.DragEffects = _dropArgs.Effect & _dropArgs.AllowedEffects;
        }
    }
}
