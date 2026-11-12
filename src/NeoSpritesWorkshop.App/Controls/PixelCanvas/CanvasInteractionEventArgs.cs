using Avalonia.Input;
using NeoSpritesWorkshop.App.Services;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>How a click or a rubber band combines with the current selection (P3: Ctrl/Shift to add).</summary>
public enum CanvasSelectionMode
{
    /// <summary>No modifier: the hit items become the selection.</summary>
    Replace,

    /// <summary>Shift: the hit items are added to the selection.</summary>
    Add,

    /// <summary>Ctrl (Cmd on macOS): the hit items are toggled.</summary>
    Toggle,
}

/// <summary>Helpers for <see cref="CanvasSelectionMode"/>.</summary>
public static class CanvasSelection
{
    /// <summary>Selection mode for the modifiers of a pointer event: Ctrl/Cmd = toggle (wins over Shift), Shift = add.</summary>
    public static CanvasSelectionMode GetMode(KeyModifiers modifiers) =>
        (modifiers & Shortcuts.Command) != 0 ? CanvasSelectionMode.Toggle
        : (modifiers & KeyModifiers.Shift) != 0 ? CanvasSelectionMode.Add
        : CanvasSelectionMode.Replace;
}

/// <summary>
/// Rubber band of a <see cref="PixelCanvas"/> (drag on empty space), in image pixels: <see cref="Rect"/> covers
/// every pixel between the press pixel and the current pixel, both included (not clipped to the image).
/// </summary>
public readonly record struct PixelRectSelectEventArgs(CorePixelRect Rect, KeyModifiers Modifiers)
{
    public CanvasSelectionMode Mode => CanvasSelection.GetMode(Modifiers);
}

/// <summary>
/// Start of an item drag (<see cref="PixelCanvas.DragStarted"/>), raised once per drag after the pointer moved
/// beyond <see cref="PixelCanvas.ClickTolerance"/> from a pixel accepted by <see cref="PixelCanvas.ItemHitTest"/>.
/// The handler describes what moves; leaving it untouched still gives unsnapped deltas.
/// </summary>
public sealed class PixelDragStartedEventArgs : EventArgs
{
    internal PixelDragStartedEventArgs(int x, int y, KeyModifiers modifiers)
    {
        X = x;
        Y = y;
        Modifiers = modifiers;
        MovingBounds = new CorePixelRect(x, y, 1, 1);
    }

    /// <summary>Pixel where the button was pressed.</summary>
    public int X { get; }

    public int Y { get; }

    /// <summary>Modifiers at press time.</summary>
    public KeyModifiers Modifiers { get; }

    /// <summary>Set to true to refuse the drag (no delta, no completion).</summary>
    public bool Cancel { get; set; }

    /// <summary>Bounding box of the moved items (image pixels), used for snapping. Default: the press pixel.</summary>
    public CorePixelRect MovingBounds { get; set; }

    /// <summary>Rectangles whose edges attract the moved bounds (other items, screen...). Read during the drag: do not mutate it meanwhile.</summary>
    public IReadOnlyList<CorePixelRect>? SnapTargets { get; set; }

    /// <summary>
    /// Data offered to other views when the pointer leaves the canvas (in-process drag and drop, see
    /// <see cref="PixelCanvasDragData"/>). Null = the drag stays inside the canvas.
    /// </summary>
    public object? DragDropPayload { get; set; }

    /// <summary>Effects allowed for the drag and drop (default copy or move).</summary>
    public DragDropEffects AllowedEffects { get; set; } = DragDropEffects.Copy | DragDropEffects.Move;
}

/// <summary>
/// Move of an item drag (<see cref="PixelCanvas.DragDelta"/>), raised when the snapped delta changes.
/// <see cref="Dx"/>/<see cref="Dy"/> are relative to the drag start; <see cref="RawDx"/>/<see cref="RawDy"/> before snapping.
/// </summary>
public readonly record struct PixelDragDeltaEventArgs(int Dx, int Dy, int RawDx, int RawDy, int? GuideX, int? GuideY, KeyModifiers Modifiers);

/// <summary>
/// End of an item drag (<see cref="PixelCanvas.DragCompleted"/>). When <see cref="IsCanceled"/> is true (Escape,
/// capture lost, or the items were dragged out to another view) the view must restore the items; otherwise it
/// applies the final delta (one undoable command).
/// </summary>
public readonly record struct PixelDragCompletedEventArgs(int Dx, int Dy, bool IsCanceled, bool IsDraggedOut);

/// <summary>
/// In-process drag-and-drop data between <see cref="PixelCanvas"/>es (and any other view that knows
/// <see cref="Format"/>): the payload (identifiers, serialized objects...) plus its geometry.
/// </summary>
public sealed class PixelCanvasDragData
{
    /// <summary>Data format of the drag-and-drop item (in-process only: the payload never leaves the application).</summary>
    public static readonly DataFormat<PixelCanvasDragData> Format = DataFormat.CreateInProcessFormat<PixelCanvasDragData>("NeoSpritesWorkshop.CanvasItems");

    public PixelCanvasDragData(object payload, CorePixelRect bounds, int grabX, int grabY, PixelCanvas? source)
    {
        Payload = payload ?? throw new ArgumentNullException(nameof(payload));
        Bounds = bounds;
        GrabX = grabX;
        GrabY = grabY;
        Source = source;
    }

    /// <summary>What is dragged (supplied by the source view in <see cref="PixelDragStartedEventArgs.DragDropPayload"/>).</summary>
    public object Payload { get; }

    /// <summary>Bounding box of the dragged items in the source image.</summary>
    public CorePixelRect Bounds { get; }

    /// <summary>Position of the pointer relative to the top-left of <see cref="Bounds"/> when the drag started.</summary>
    public int GrabX { get; }

    public int GrabY { get; }

    /// <summary>Canvas the drag comes from (null if it comes from another kind of view).</summary>
    public PixelCanvas? Source { get; }
}

/// <summary>
/// Drag and drop over a target <see cref="PixelCanvas"/> (<see cref="PixelCanvas.ItemDragOver"/> and
/// <see cref="PixelCanvas.ItemDrop"/>). The handler may change <see cref="Effect"/> (None = refused) and
/// <see cref="DropBounds"/> (preview rectangle and drop position). One instance per canvas, reused.
/// </summary>
public sealed class PixelItemDragEventArgs : EventArgs
{
    internal PixelItemDragEventArgs()
    {
    }

    public PixelCanvasDragData Data { get; internal set; } = null!;

    /// <summary>Pixel under the pointer (may be outside the image).</summary>
    public int X { get; internal set; }

    public int Y { get; internal set; }

    public KeyModifiers Modifiers { get; internal set; }

    /// <summary>Effects allowed by the source.</summary>
    public DragDropEffects AllowedEffects { get; internal set; }

    /// <summary>
    /// Effect of the drop. Default: none on the source canvas itself, else copy with Ctrl/Cmd and move otherwise
    /// (restricted to <see cref="AllowedEffects"/>).
    /// </summary>
    public DragDropEffects Effect { get; set; }

    /// <summary>Where the dragged bounds would land (default: grabbed point under the pointer, top-left snapped to the target grid).</summary>
    public CorePixelRect DropBounds { get; set; }
}

/// <summary>End of a drag and drop started by a source canvas (<see cref="PixelCanvas.ItemDragDropCompleted"/>).</summary>
public sealed class PixelDragDropCompletedEventArgs(PixelCanvasDragData data, DragDropEffects effect) : EventArgs
{
    public PixelCanvasDragData Data { get; } = data;

    /// <summary>Effect chosen by the target: on <see cref="DragDropEffects.Move"/>, the source removes the items.</summary>
    public DragDropEffects Effect { get; } = effect;
}
