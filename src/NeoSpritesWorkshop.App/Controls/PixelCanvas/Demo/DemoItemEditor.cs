using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using NeoGeo.Core.Graphics;

namespace NeoSpritesWorkshop.App.Controls.Demo;

/// <summary>Coloured rectangle of the demo (stands for a sprite object of T22/T23).</summary>
public sealed class DemoItem(string name, PixelRect bounds, uint color)
{
    public string Name { get; } = name;

    public PixelRect Bounds { get; set; } = bounds;

    public uint Color { get; } = color;

    public DemoItem Clone() => new(Name, Bounds, Color);
}

/// <summary>Draws <see cref="DemoItem"/>s as filled rectangles (pixel space, brushes cached per colour).</summary>
internal sealed class DemoItemsOverlay(IReadOnlyList<DemoItem> items) : CanvasOverlay
{
    private readonly Dictionary<uint, IBrush> _brushes = [];

    public override CanvasOverlaySpace Space => CanvasOverlaySpace.Pixel;

    public override void Render(DrawingContext context, in CanvasRenderContext canvas)
    {
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!_brushes.TryGetValue(item.Color, out var brush))
            {
                brush = new ImmutableSolidColorBrush(item.Color);
                _brushes[item.Color] = brush;
            }

            var r = item.Bounds;
            context.FillRectangle(brush, new Avalonia.Rect(r.X, r.Y, r.Width, r.Height));
        }
    }
}

/// <summary>
/// What a real object editor (T22, T23) does with the <see cref="PixelCanvas"/> interaction events, on a list
/// of <see cref="DemoItem"/>s: hover, click and rubber-band selection, snapped move, drag and drop to another canvas.
/// </summary>
internal sealed class DemoItemEditor
{
    private readonly List<DemoItem> _selection = [];
    private readonly List<PixelRect> _snapTargets = [];

    public DemoItemEditor(PixelCanvas canvas, List<DemoItem> items)
    {
        Canvas = canvas;
        Items = items;
        ItemsOverlay = new DemoItemsOverlay(items);
        canvas.Overlays.Add(ItemsOverlay);
        canvas.Overlays.Add(Selection);
        canvas.IsSelectionEnabled = true;
        canvas.AllowItemDrop = true;
        canvas.ItemHitTest = HitTestAny;
        canvas.PixelHover += OnPixelHover;
        canvas.PixelHoverEnded += OnPixelHoverEnded;
        canvas.PixelClick += OnPixelClick;
        canvas.RectSelect += OnRectSelect;
        canvas.DragStarted += OnDragStarted;
        canvas.DragDelta += OnDragDelta;
        canvas.DragCompleted += OnDragCompleted;
        canvas.ItemDrop += OnItemDrop;
        canvas.ItemDragDropCompleted += OnItemDragDropCompleted;
    }

    public PixelCanvas Canvas { get; }

    public List<DemoItem> Items { get; }

    public IReadOnlyList<DemoItem> SelectedItems => _selection;

    public SelectionOverlay Selection { get; } = new();

    internal DemoItemsOverlay ItemsOverlay { get; }

    /// <summary>Raised after any change (status text).</summary>
    public event Action<string>? Changed;

    /// <summary>Removes the overlays and handlers from the canvas.</summary>
    public void Detach()
    {
        var canvas = Canvas;
        canvas.Overlays.Remove(ItemsOverlay);
        canvas.Overlays.Remove(Selection);
        canvas.ItemHitTest = null;
        canvas.PixelHover -= OnPixelHover;
        canvas.PixelHoverEnded -= OnPixelHoverEnded;
        canvas.PixelClick -= OnPixelClick;
        canvas.RectSelect -= OnRectSelect;
        canvas.DragStarted -= OnDragStarted;
        canvas.DragDelta -= OnDragDelta;
        canvas.DragCompleted -= OnDragCompleted;
        canvas.ItemDrop -= OnItemDrop;
        canvas.ItemDragDropCompleted -= OnItemDragDropCompleted;
    }

    /// <summary>Topmost item at a pixel.</summary>
    public DemoItem? HitTest(int x, int y)
    {
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            if (Items[i].Bounds.Contains(x, y))
            {
                return Items[i];
            }
        }

        return null;
    }

    public void Select(DemoItem? item, CanvasSelectionMode mode)
    {
        if (mode == CanvasSelectionMode.Replace)
        {
            _selection.Clear();
        }

        if (item is not null)
        {
            if (mode == CanvasSelectionMode.Toggle && _selection.Remove(item))
            {
                // Toggled off.
            }
            else if (!_selection.Contains(item))
            {
                _selection.Add(item);
            }
        }

        SyncSelection($"Selected {_selection.Count}");
    }

    private bool HitTestAny(int x, int y) => HitTest(x, y) is not null;

    private void OnPixelHover(object? sender, PixelPointerEventArgs e) => Selection.Hovered = HitTest(e.X, e.Y)?.Bounds;

    private void OnPixelHoverEnded(object? sender, EventArgs e) => Selection.Hovered = null;

    private void OnPixelClick(object? sender, PixelPointerEventArgs e) => Select(HitTest(e.X, e.Y), CanvasSelection.GetMode(e.Modifiers));

    private void OnRectSelect(object? sender, PixelRectSelectEventArgs e) => SelectInRect(e.Rect, e.Mode);

    private void OnDragDelta(object? sender, PixelDragDeltaEventArgs e) => Selection.SetMoveOffset(e.Dx, e.Dy);

    private void SelectInRect(PixelRect rect, CanvasSelectionMode mode)
    {
        if (mode == CanvasSelectionMode.Replace)
        {
            _selection.Clear();
        }

        foreach (var item in Items)
        {
            if (rect.Intersect(item.Bounds).IsEmpty)
            {
                continue;
            }

            if (mode == CanvasSelectionMode.Toggle && _selection.Remove(item))
            {
                continue;
            }

            if (!_selection.Contains(item))
            {
                _selection.Add(item);
            }
        }

        SyncSelection($"Rubber band {rect.X},{rect.Y} {rect.Width}×{rect.Height} ({mode}): {_selection.Count} selected");
    }

    private void OnDragStarted(object? sender, PixelDragStartedEventArgs e)
    {
        var pressed = HitTest(e.X, e.Y);
        if (pressed is not null && !_selection.Contains(pressed))
        {
            Select(pressed, CanvasSelection.GetMode(e.Modifiers) == CanvasSelectionMode.Replace ? CanvasSelectionMode.Replace : CanvasSelectionMode.Add);
        }

        if (_selection.Count == 0)
        {
            e.Cancel = true;
            return;
        }

        var bounds = _selection[0].Bounds;
        foreach (var item in _selection)
        {
            bounds = PixelRect.FromEdges(Math.Min(bounds.X, item.Bounds.X), Math.Min(bounds.Y, item.Bounds.Y), Math.Max(bounds.Right, item.Bounds.Right), Math.Max(bounds.Bottom, item.Bounds.Bottom));
        }

        _snapTargets.Clear();
        _snapTargets.Add(ScreenFrameOverlay.NeoGeoScreen);
        foreach (var item in Items)
        {
            if (!_selection.Contains(item))
            {
                _snapTargets.Add(item.Bounds);
            }
        }

        e.MovingBounds = bounds;
        e.SnapTargets = _snapTargets;
        e.DragDropPayload = _selection.Select(i => i.Clone()).ToArray();
    }

    private void OnDragCompleted(object? sender, PixelDragCompletedEventArgs e)
    {
        Selection.SetMoveOffset(0, 0);
        if (e.IsCanceled)
        {
            Changed?.Invoke(e.IsDraggedOut ? "Dragged out" : "Move canceled");
            return;
        }

        foreach (var item in _selection)
        {
            item.Bounds = item.Bounds with { X = item.Bounds.X + e.Dx, Y = item.Bounds.Y + e.Dy };
        }

        ItemsOverlay.Invalidate();
        SyncSelection($"Moved by {e.Dx}, {e.Dy}");
    }

    private void OnItemDrop(object? sender, PixelItemDragEventArgs e)
    {
        if (e.Data.Payload is not DemoItem[] dropped)
        {
            e.Effect = DragDropEffects.None;
            return;
        }

        var dx = e.DropBounds.X - e.Data.Bounds.X;
        var dy = e.DropBounds.Y - e.Data.Bounds.Y;
        _selection.Clear();
        foreach (var source in dropped)
        {
            var item = source.Clone();
            item.Bounds = item.Bounds with { X = item.Bounds.X + dx, Y = item.Bounds.Y + dy };
            Items.Add(item);
            _selection.Add(item);
        }

        ItemsOverlay.Invalidate();
        SyncSelection($"Dropped {dropped.Length} ({e.Effect})");
    }

    private void OnItemDragDropCompleted(object? sender, PixelDragDropCompletedEventArgs e)
    {
        if (e.Effect == DragDropEffects.Move && e.Data.Payload is DemoItem[] moved)
        {
            foreach (var clone in moved)
            {
                Items.RemoveAll(i => i.Name == clone.Name && i.Bounds == clone.Bounds);
            }

            _selection.RemoveAll(i => !Items.Contains(i));
            ItemsOverlay.Invalidate();
        }

        SyncSelection($"Drag and drop: {e.Effect}");
    }

    private void SyncSelection(string message)
    {
        Selection.Selected.Clear();
        foreach (var item in _selection)
        {
            Selection.Selected.Add(item.Bounds);
        }

        Selection.Invalidate();
        Changed?.Invoke(message);
    }
}
