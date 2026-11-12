using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;
using PixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Tests.Controls;

public class PixelCanvasInteractionTests
{
    // Zoom 4, origin at (0, 0): pixel (x, y) spans screen [4x, 4x + 4).
    private static CanvasTestHost CreateHost(bool selection = true)
    {
        var host = new CanvasTestHost();
        host.SetView(4, 0, 0);
        host.Canvas.IsSelectionEnabled = selection;
        return host;
    }

    private static Point At(int x, int y) => new((x * 4) + 2, (y * 4) + 2);

    private static void PressEscape(CanvasTestHost host)
    {
        host.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        host.Window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
    }

    // ----- Rubber band ------------------------------------------------------------------------

    [AvaloniaTheory]
    [InlineData(RawInputModifiers.None, CanvasSelectionMode.Replace)]
    [InlineData(RawInputModifiers.Shift, CanvasSelectionMode.Add)]
    [InlineData(RawInputModifiers.Control, CanvasSelectionMode.Toggle)]
    public void RubberBandCoversThePixelsBetweenPressAndRelease(RawInputModifiers modifiers, CanvasSelectionMode expectedMode)
    {
        if (modifiers == RawInputModifiers.Control && OperatingSystem.IsMacOS())
        {
            modifiers = RawInputModifiers.Meta;
        }

        using var host = CreateHost();
        var canvas = host.Canvas;
        var live = new List<PixelRect>();
        var selects = new List<PixelRectSelectEventArgs>();
        canvas.RectSelecting += (_, e) => live.Add(e.Rect);
        canvas.RectSelect += (_, e) => selects.Add(e);

        host.Window.MouseDown(At(10, 7), MouseButton.Left);
        host.Window.MouseMove(At(6, 9));
        Assert.True(canvas.IsInteracting);
        Assert.Equal(new PixelRect(6, 7, 5, 3), canvas.Marquee.Rect);
        host.Window.MouseMove(At(2, 2), modifiers);
        host.Window.MouseUp(At(2, 2), MouseButton.Left, modifiers);

        Assert.Equal([new PixelRect(6, 7, 5, 3), new PixelRect(2, 2, 9, 6)], live);
        var select = Assert.Single(selects);
        Assert.Equal(new PixelRect(2, 2, 9, 6), select.Rect);
        Assert.Equal(expectedMode, select.Mode);
        Assert.Null(canvas.Marquee.Rect);
        Assert.False(canvas.IsInteracting);
    }

    [AvaloniaFact]
    public void ClickOrDisabledSelectionRaisesNoRubberBand()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        var selects = 0;
        var clicks = 0;
        canvas.RectSelect += (_, _) => selects++;
        canvas.PixelClick += (_, _) => clicks++;

        // Within the click tolerance: a click, not a rubber band.
        host.Window.MouseDown(new Point(20, 20), MouseButton.Left);
        host.Window.MouseMove(new Point(23, 22));
        host.Window.MouseUp(new Point(23, 22), MouseButton.Left);
        Assert.Equal(0, selects);
        Assert.Equal(1, clicks);

        // Selection disabled (pencil-like use): elementary drag only.
        canvas.IsSelectionEnabled = false;
        var dragged = 0;
        canvas.PixelDragged += (_, _) => dragged++;
        host.Window.MouseDown(At(2, 2), MouseButton.Left);
        host.Window.MouseMove(At(12, 12));
        Assert.Null(canvas.Marquee.Rect);
        host.Window.MouseUp(At(12, 12), MouseButton.Left);
        Assert.Equal(0, selects);
        Assert.Equal(1, dragged);
    }

    [AvaloniaFact]
    public void EscapeCancelsTheRubberBand()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        var selects = 0;
        canvas.RectSelect += (_, _) => selects++;

        host.Window.MouseDown(At(2, 2), MouseButton.Left);
        host.Window.MouseMove(At(8, 8));
        Assert.NotNull(canvas.Marquee.Rect);
        PressEscape(host);
        Assert.Null(canvas.Marquee.Rect);
        host.Window.MouseMove(At(9, 9));
        Assert.Null(canvas.Marquee.Rect);
        host.Window.MouseUp(At(9, 9), MouseButton.Left);
        Assert.Equal(0, selects);
    }

    // ----- Item drag --------------------------------------------------------------------------

    private sealed class DragRecorder
    {
        public DragRecorder(PixelCanvas canvas, PixelRect item, IReadOnlyList<PixelRect>? targets = null)
        {
            canvas.ItemHitTest = item.Contains;
            canvas.DragStarted += (_, e) =>
            {
                Started.Add((e.X, e.Y));
                e.MovingBounds = item;
                e.SnapTargets = targets;
                e.Cancel = CancelStart;
            };
            canvas.DragDelta += (_, e) => Deltas.Add(e);
            canvas.DragCompleted += (_, e) => Completed.Add(e);
        }

        public bool CancelStart { get; set; }

        public List<(int X, int Y)> Started { get; } = [];

        public List<PixelDragDeltaEventArgs> Deltas { get; } = [];

        public List<PixelDragCompletedEventArgs> Completed { get; } = [];
    }

    [AvaloniaFact]
    public void ItemDragRaisesStartDeltasAndCompletion()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        var recorder = new DragRecorder(canvas, new PixelRect(4, 4, 8, 8));
        var selects = 0;
        canvas.RectSelect += (_, _) => selects++;

        host.Window.MouseDown(At(5, 6), MouseButton.Left);
        host.Window.MouseMove(At(5, 6) + new Point(1, 0)); // same pixel, within tolerance
        Assert.Empty(recorder.Started);
        host.Window.MouseMove(At(8, 6));
        host.Window.MouseMove(At(8, 6) + new Point(1, 1)); // same pixel: no new delta
        host.Window.MouseMove(At(10, 3));
        host.Window.MouseUp(At(10, 3), MouseButton.Left);

        Assert.Equal([(5, 6)], recorder.Started);
        Assert.Equal([(3, 0), (5, -3)], recorder.Deltas.Select(d => (d.Dx, d.Dy)));
        Assert.Equal(new PixelDragCompletedEventArgs(5, -3, false, false), Assert.Single(recorder.Completed));
        Assert.Equal(0, selects);
        Assert.False(canvas.IsInteracting);
    }

    [AvaloniaFact]
    public void ItemDragSnapsToTheGridAndEdgesUnlessAltIsHeld()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        canvas.Snapping = new CanvasSnapSettings(8, SnapToEdges: true, Threshold: 2);
        var recorder = new DragRecorder(canvas, new PixelRect(4, 4, 8, 8), [new PixelRect(30, 200, 4, 4)]);

        host.Window.MouseDown(At(5, 5), MouseButton.Left);
        host.Window.MouseMove(At(7, 5));   // raw (2, 0): top-left (6, 4) → grid (8, 8)
        Assert.Equal((4, 4, 2, 0), (recorder.Deltas[^1].Dx, recorder.Deltas[^1].Dy, recorder.Deltas[^1].RawDx, recorder.Deltas[^1].RawDy));
        Assert.Null(canvas.SnapGuides.GuideX);

        host.Window.MouseMove(At(21, 5));  // raw (16, 0): right edge 28 near 30 → x = 22
        Assert.Equal(18, recorder.Deltas[^1].Dx);
        Assert.Equal(30, recorder.Deltas[^1].GuideX);
        Assert.Equal(30, canvas.SnapGuides.GuideX);

        host.Window.MouseMove(At(21, 5), RawInputModifiers.Alt); // Alt: raw delta
        Assert.Equal((16, 0), (recorder.Deltas[^1].Dx, recorder.Deltas[^1].Dy));
        Assert.Null(canvas.SnapGuides.GuideX);

        host.Window.MouseUp(At(21, 5), MouseButton.Left, RawInputModifiers.Alt);
        Assert.Equal(new PixelDragCompletedEventArgs(16, 0, false, false), Assert.Single(recorder.Completed));
        Assert.Null(canvas.SnapGuides.GuideX);
        Assert.Null(canvas.SnapGuides.GuideY);
    }

    [AvaloniaFact]
    public void EscapeCancelsTheItemDrag()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        var recorder = new DragRecorder(canvas, new PixelRect(4, 4, 8, 8));
        var released = 0;
        canvas.PixelReleased += (_, _) => released++;

        host.Window.MouseDown(At(5, 5), MouseButton.Left);
        host.Window.MouseMove(At(9, 9));
        PressEscape(host);
        Assert.Equal(new PixelDragCompletedEventArgs(0, 0, true, false), Assert.Single(recorder.Completed));
        Assert.False(canvas.IsInteracting);

        // The rest of the gesture is ignored; the elementary events still end normally.
        host.Window.MouseMove(At(12, 12));
        host.Window.MouseUp(At(12, 12), MouseButton.Left);
        Assert.Single(recorder.Deltas);
        Assert.Single(recorder.Completed);
        Assert.Equal(1, released);

        // A new drag works again.
        host.Window.MouseDown(At(5, 5), MouseButton.Left);
        host.Window.MouseMove(At(7, 5));
        host.Window.MouseUp(At(7, 5), MouseButton.Left);
        Assert.Equal(new PixelDragCompletedEventArgs(2, 0, false, false), recorder.Completed[^1]);
    }

    [AvaloniaFact]
    public void RefusedDragStartRaisesNothingElse()
    {
        using var host = CreateHost();
        var recorder = new DragRecorder(host.Canvas, new PixelRect(4, 4, 8, 8)) { CancelStart = true };
        var selects = 0;
        host.Canvas.RectSelect += (_, _) => selects++;

        host.Window.MouseDown(At(5, 5), MouseButton.Left);
        host.Window.MouseMove(At(9, 9));
        host.Window.MouseUp(At(9, 9), MouseButton.Left);

        Assert.Single(recorder.Started);
        Assert.Empty(recorder.Deltas);
        Assert.Empty(recorder.Completed);
        Assert.Equal(0, selects);
    }

    // ----- Drag and drop ----------------------------------------------------------------------

    [AvaloniaFact]
    public void DraggingOutStartsADragAndDropWithThePayload()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        var payload = new object();
        canvas.ItemHitTest = new PixelRect(4, 4, 8, 8).Contains;
        canvas.DragStarted += (_, e) =>
        {
            e.MovingBounds = new PixelRect(4, 4, 8, 8);
            e.DragDropPayload = payload;
            e.AllowedEffects = DragDropEffects.Move;
        };
        var completed = new List<PixelDragCompletedEventArgs>();
        canvas.DragCompleted += (_, e) => completed.Add(e);
        PixelCanvasDragData? sent = null;
        DragDropEffects sentEffects = default;
        canvas.DragDropStarter = (_, transfer, effects) =>
        {
            sent = transfer.TryGetValue(PixelCanvasDragData.Format);
            sentEffects = effects;
            return Task.FromResult(DragDropEffects.Move);
        };
        PixelDragDropCompletedEventArgs? finished = null;
        canvas.ItemDragDropCompleted += (_, e) => finished = e;

        host.Window.MouseDown(At(6, 7), MouseButton.Left);
        host.Window.MouseMove(At(20, 7));   // inside: an ordinary move
        Assert.Empty(completed);
        host.Window.MouseMove(new Point(-5, 30)); // out of the canvas
        CanvasTestHost.Pump();

        Assert.Equal(new PixelDragCompletedEventArgs(0, 0, true, true), Assert.Single(completed));
        Assert.NotNull(sent);
        Assert.Same(payload, sent.Payload);
        Assert.Same(canvas, sent.Source);
        Assert.Equal(new PixelRect(4, 4, 8, 8), sent.Bounds);
        Assert.Equal((2, 3), (sent.GrabX, sent.GrabY));
        Assert.Equal(DragDropEffects.Move, sentEffects);
        Assert.NotNull(finished);
        Assert.Equal(DragDropEffects.Move, finished.Effect);
        Assert.False(canvas.IsInteracting);
    }

    [AvaloniaFact]
    public void AFailingPlatformDragEndsWithNoEffectInsteadOfThrowing()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        canvas.ItemHitTest = new PixelRect(4, 4, 8, 8).Contains;
        canvas.DragStarted += (_, e) =>
        {
            e.MovingBounds = new PixelRect(4, 4, 8, 8);
            e.DragDropPayload = new object();
            e.AllowedEffects = DragDropEffects.Move;
        };
        canvas.DragDropStarter = (_, _, _) => Task.FromException<DragDropEffects>(new InvalidOperationException("no drag source"));
        PixelDragDropCompletedEventArgs? finished = null;
        canvas.ItemDragDropCompleted += (_, e) => finished = e;

        host.Window.MouseDown(At(6, 7), MouseButton.Left);
        host.Window.MouseMove(new Point(-5, 30));
        CanvasTestHost.Pump();

        Assert.NotNull(finished);
        Assert.Equal(DragDropEffects.None, finished.Effect);
        Assert.False(canvas.IsInteracting);
    }

    [AvaloniaFact]
    public void DropTargetPreviewsAndReceivesTheItems()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        canvas.Snapping = new CanvasSnapSettings(8);
        var data = new PixelCanvasDragData("items", new PixelRect(100, 100, 16, 8), 3, 2, source: null);
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(PixelCanvasDragData.Format, data));
        var over = new List<(int X, int Y, PixelRect Bounds, DragDropEffects Effect)>();
        canvas.ItemDragOver += (_, e) => over.Add((e.X, e.Y, e.DropBounds, e.Effect));
        PixelRect? dropped = null;
        canvas.ItemDrop += (_, e) => dropped = e.DropBounds;
        var effects = DragDropEffects.Copy | DragDropEffects.Move;

        // Not a drop target yet: ignored.
        host.Window.DragDrop(At(20, 10), RawDragEventType.DragEnter, transfer, effects, RawInputModifiers.None);
        Assert.Empty(over);
        Assert.False(canvas.DropPreview.IsActive);
        host.Window.DragDrop(At(20, 10), RawDragEventType.DragLeave, transfer, effects, RawInputModifiers.None);

        canvas.AllowItemDrop = true;
        host.Window.DragDrop(At(20, 10), RawDragEventType.DragEnter, transfer, effects, RawInputModifiers.None);
        host.Window.DragDrop(At(22, 11), RawDragEventType.DragOver, transfer, effects, RawInputModifiers.None);

        // Pointer (22, 11) − grab (3, 2) = (19, 9) → grid 8: (16, 8).
        Assert.Equal((22, 11, new PixelRect(16, 8, 16, 8), DragDropEffects.Move), over[^1]);
        Assert.True(canvas.DropPreview.IsActive);
        Assert.True(canvas.DropPreview.IsAccepted);
        Assert.Equal(new PixelRect(16, 8, 16, 8), canvas.DropPreview.Preview);

        // Ctrl/Cmd: copy.
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        host.Window.DragDrop(At(22, 11), RawDragEventType.DragOver, transfer, effects, command);
        Assert.Equal(DragDropEffects.Copy, over[^1].Effect);

        host.Window.DragDrop(At(30, 20), RawDragEventType.Drop, transfer, effects, RawInputModifiers.None);
        Assert.Equal(new PixelRect(24, 16, 16, 8), dropped);
        Assert.False(canvas.DropPreview.IsActive);
    }

    [AvaloniaFact]
    public void DropIsRefusedOnTheSourceCanvasOrByTheView()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        canvas.AllowItemDrop = true;
        var data = new PixelCanvasDragData("items", new PixelRect(0, 0, 4, 4), 0, 0, canvas);
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(PixelCanvasDragData.Format, data));
        var drops = 0;
        canvas.ItemDrop += (_, _) => drops++;
        var effects = DragDropEffects.Copy | DragDropEffects.Move;

        host.Window.DragDrop(At(5, 5), RawDragEventType.DragEnter, transfer, effects, RawInputModifiers.None);
        Assert.True(canvas.DropPreview.IsActive);
        Assert.False(canvas.DropPreview.IsAccepted);
        host.Window.DragDrop(At(5, 5), RawDragEventType.Drop, transfer, effects, RawInputModifiers.None);
        Assert.Equal(0, drops);

        // From elsewhere, but refused by the view.
        var other = new PixelCanvasDragData("items", new PixelRect(0, 0, 4, 4), 0, 0, null);
        using var transfer2 = new DataTransfer();
        transfer2.Add(DataTransferItem.Create(PixelCanvasDragData.Format, other));
        canvas.ItemDragOver += (_, e) => e.Effect = DragDropEffects.None;
        host.Window.DragDrop(At(5, 5), RawDragEventType.DragEnter, transfer2, effects, RawInputModifiers.None);
        Assert.False(canvas.DropPreview.IsAccepted);
        host.Window.DragDrop(At(5, 5), RawDragEventType.Drop, transfer2, effects, RawInputModifiers.None);
        Assert.Equal(0, drops);
    }

    // ----- Overlays and allocations -----------------------------------------------------------

    [AvaloniaFact]
    public void SelectionOverlayOutlinesOutsideTheSelectedPixels()
    {
        using var host = CreateHost();
        var canvas = host.Canvas;
        canvas.Source!.Clear(0xFF000000);
        canvas.Invalidate();
        var overlay = new SelectionOverlay { SelectionFill = null, ShowHandles = false };
        overlay.Selected.Add(new PixelRect(10, 10, 4, 4));
        canvas.Overlays.Add(overlay);

        var frame = host.Capture();
        Assert.Equal(0xFF000000u, ReadPixel(frame, 40, 40));        // first selected pixel untouched
        Assert.Equal(0xFF000000u, ReadPixel(frame, 55, 55));        // last selected pixel untouched
        Assert.Equal(0xFF30D0FFu, ReadPixel(frame, 39, 45));        // outline just outside, left
        Assert.Equal(0xFF30D0FFu, ReadPixel(frame, 56, 45));        // right

        overlay.SetMoveOffset(5, 0);
        frame = host.Capture();
        Assert.Equal(0xFF30D0FFu, ReadPixel(frame, 59, 45));        // moved with the drag preview
        Assert.Equal(0xFF000000u, ReadPixel(frame, 39, 45));
    }

    [AvaloniaFact]
    public void SteadyItemDragDoesNotAllocatePerFrame()
    {
        using var host = new CanvasTestHost(new PixelBuffer(512, 512), 1200, 800);
        var canvas = host.Canvas;
        host.SetView(4, 0, 0);
        canvas.Overlays.Add(new GridOverlay());
        var selection = new SelectionOverlay();
        selection.Selected.Add(new PixelRect(4, 4, 32, 32));
        canvas.Overlays.Add(selection);
        canvas.Snapping = new CanvasSnapSettings(0, SnapToEdges: true); // edges only: the delta changes at almost every pixel, like the baseline
        PixelRect[] targets = [new PixelRect(100, 100, 16, 16), new PixelRect(200, 50, 8, 8), new PixelRect(0, 0, 320, 224)];
        canvas.ItemHitTest = new PixelRect(4, 4, 32, 32).Contains;
        canvas.DragStarted += (_, e) =>
        {
            e.MovingBounds = new PixelRect(4, 4, 32, 32);
            e.SnapTargets = targets;
        };
        canvas.DragDelta += (_, e) => selection.SetMoveOffset(e.Dx, e.Dy);

        // Baseline handler: the same redraw per pixel change, driven by the elementary drag of T21a. Each
        // redraw costs Avalonia's composition recording (a few KiB, not our code), so it must be in both.
        canvas.PixelDragged += (_, e) =>
        {
            if (!canvas.IsSelectionEnabled)
            {
                selection.SetMoveOffset(e.X - 10, e.Y - 10);
            }
        };

        using var target = new RenderTargetBitmap(new PixelSize(1200, 800));
        void Frames(int count, int start)
        {
            for (var i = 0; i < count; i++)
            {
                host.Window.MouseMove(At(10 + ((start + i) % 90), 10 + ((start + i) % 40)));
                using var context = target.CreateDrawingContext();
                canvas.Render(context);
            }
        }

        // Baseline: the same pointer moves, redraws and frames during an elementary drag (no item drag).
        canvas.IsSelectionEnabled = false;
        host.Window.MouseDown(At(10, 10), MouseButton.Left);
        Frames(60, 0);
        var baseline = Measure(() => Frames(60, 60));
        host.Window.MouseUp(At(10, 10), MouseButton.Left);

        canvas.IsSelectionEnabled = true;
        host.Window.MouseDown(At(10, 10), MouseButton.Left);
        Frames(60, 0); // warm-up
        Assert.True(canvas.IsInteracting);
        var allocated = Measure(() => Frames(60, 60));
        host.Window.MouseUp(At(10, 10), MouseButton.Left);

        Assert.True(allocated - baseline < 4 * 1024, $"Item drag allocated {allocated - baseline} B more than an elementary drag over 60 frames (baseline {baseline} B).");
    }

    private static long Measure(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static uint ReadPixel(WriteableBitmap bitmap, int x, int y) => FramePixels.From(bitmap)[x, y];
}
