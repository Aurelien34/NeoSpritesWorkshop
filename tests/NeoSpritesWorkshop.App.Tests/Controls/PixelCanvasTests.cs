using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services;

namespace NeoSpritesWorkshop.App.Tests.Controls;

public class PixelCanvasTests
{
    private static RawInputModifiers CommandRaw => Shortcuts.Command == KeyModifiers.Meta ? RawInputModifiers.Meta : RawInputModifiers.Control;

    // ----- Geometry ---------------------------------------------------------------------------

    [Theory]
    [InlineData(1, 1.0, 1)]
    [InlineData(4, 1.0, 4)]
    [InlineData(1, 1.25, 1)]
    [InlineData(2, 1.25, 3)]
    [InlineData(3, 1.25, 4)]
    [InlineData(1, 1.5, 2)]
    [InlineData(2, 1.5, 3)]
    [InlineData(16, 2.0, 32)]
    public void DevicePixelsPerPixelIsARoundedInteger(int zoom, double scaling, int expected) =>
        Assert.Equal(expected, PixelCanvas.GetDevicePixelsPerPixel(zoom, scaling));

    [AvaloniaFact]
    public void ConvertsBetweenScreenAndPixelsWithOffset()
    {
        using var host = new CanvasTestHost();
        host.SetView(3, 10, 20);
        var canvas = host.Canvas;

        Assert.Equal(new Point(0, 0), canvas.ScreenToPixel(new Point(10, 20)));
        Assert.Equal(new Point(25, 41), canvas.PixelToScreen(new Point(5, 7)));
        Assert.Equal(new Point(1.5, 2), canvas.ScreenToPixel(new Point(14.5, 26)));
        Assert.Equal(new PixelPoint(0, 0), canvas.GetPixelAt(new Point(12.99, 22.99)));
        Assert.Equal(new PixelPoint(1, 1), canvas.GetPixelAt(new Point(13, 23)));

        // Left/top edge: just before the origin is pixel -1 (outside).
        var before = canvas.GetPixelAt(new Point(9.99, 19.99));
        Assert.Equal(new PixelPoint(-1, -1), before);
        Assert.False(canvas.IsInImage(before.X, before.Y));

        // Right/bottom edge of the 64×48 image: last pixel spans [199, 202) × [161, 164).
        Assert.Equal(new PixelPoint(63, 47), canvas.GetPixelAt(new Point(201.99, 163.99)));
        Assert.True(canvas.IsInImage(63, 47));
        Assert.Equal(new PixelPoint(64, 48), canvas.GetPixelAt(new Point(202, 164)));
        Assert.False(canvas.IsInImage(64, 48));
    }

    [AvaloniaTheory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void PixelBoundariesFallOnDevicePixelsWithDisplayScaling(double scaling)
    {
        using var host = new CanvasTestHost(scaling: scaling);
        host.SetView(2, 10.3, 7.9);
        var canvas = host.Canvas;
        Assert.Equal(scaling, canvas.RenderScaling);
        var n = canvas.DevicePixelsPerPixel;

        for (var x = -3; x < 70; x += 7)
        {
            var screen = canvas.PixelToScreen(new Point(x, x));
            var deviceX = screen.X * scaling;
            Assert.Equal(Math.Round(deviceX), deviceX, 9);
            Assert.Equal(Math.Round(screen.Y * scaling), screen.Y * scaling, 9);
            var back = canvas.ScreenToPixel(screen);
            Assert.Equal(x, back.X, 9);
            Assert.Equal(new PixelPoint(x, x), canvas.GetPixelAt(screen + new Point(0.5 / scaling, 0.5 / scaling)));
        }

        Assert.Equal(n / scaling, canvas.Scale, 9);
    }

    // ----- Zoom -------------------------------------------------------------------------------

    [AvaloniaFact]
    public void ZoomIsClampedToItsBounds()
    {
        using var host = new CanvasTestHost();
        var canvas = host.Canvas;
        canvas.Zoom = 0;
        Assert.Equal(PixelCanvas.MinZoom, canvas.Zoom);
        canvas.ZoomOut();
        Assert.Equal(1, canvas.Zoom);
        canvas.Zoom = 99;
        Assert.Equal(PixelCanvas.MaxZoom, canvas.Zoom);
        canvas.ZoomIn();
        Assert.Equal(16, canvas.Zoom);
        canvas.ZoomAt(-5, new Point(10, 10));
        Assert.Equal(1, canvas.Zoom);
    }

    [AvaloniaTheory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    public void ZoomKeepsThePixelUnderTheAnchor(double scaling)
    {
        using var host = new CanvasTestHost(scaling: scaling);
        var canvas = host.Canvas;
        Point[] anchors = [new(0, 0), new(37.3, 81.7), new(150, 120), new(201.9, 163.9), new(399, 299), new(123.456, 7.89)];
        foreach (var anchor in anchors)
        {
            host.SetView(1, 13.7, 21.1);
            for (var zoom = 2; zoom <= PixelCanvas.MaxZoom; zoom++)
            {
                var before = canvas.GetPixelAt(anchor);
                canvas.ZoomAt(zoom, anchor);
                Assert.Equal(zoom, canvas.Zoom);
                Assert.Equal(before, canvas.GetPixelAt(anchor));
            }

            for (var zoom = PixelCanvas.MaxZoom - 3; zoom >= 1; zoom -= 3)
            {
                var before = canvas.GetPixelAt(anchor);
                canvas.ZoomAt(zoom, anchor);
                Assert.Equal(before, canvas.GetPixelAt(anchor));
            }
        }
    }

    [AvaloniaFact]
    public void MouseWheelZoomsCentredOnTheCursor()
    {
        using var host = new CanvasTestHost();
        host.SetView(2, 5, 5);
        var cursor = new Point(101, 77);
        var before = host.Canvas.GetPixelAt(cursor);

        host.Window.MouseWheel(cursor, new Vector(0, 1), RawInputModifiers.None);
        Assert.Equal(3, host.Canvas.Zoom);
        Assert.Equal(before, host.Canvas.GetPixelAt(cursor));

        host.Window.MouseWheel(cursor, new Vector(0, -2), RawInputModifiers.None);
        Assert.Equal(1, host.Canvas.Zoom);
        Assert.Equal(before, host.Canvas.GetPixelAt(cursor));
    }

    [AvaloniaFact]
    public void TouchPadScrollPansAndCtrlScrollZooms()
    {
        using var host = new CanvasTestHost();
        host.SetView(2, 0, 0);

        host.Window.MouseWheel(new Point(50, 50), new Vector(0.2, -0.5), RawInputModifiers.None);
        Assert.Equal(2, host.Canvas.Zoom);
        Assert.Equal(new Vector(0.2 * PixelCanvas.WheelPanStep, -0.5 * PixelCanvas.WheelPanStep), host.Canvas.Offset);

        // Fractional deltas with Ctrl/Cmd accumulate into whole zoom steps.
        host.Window.MouseWheel(new Point(50, 50), new Vector(0, 0.6), CommandRaw);
        Assert.Equal(2, host.Canvas.Zoom);
        host.Window.MouseWheel(new Point(50, 50), new Vector(0, 0.6), CommandRaw);
        Assert.Equal(3, host.Canvas.Zoom);
    }

    [AvaloniaFact]
    public void ZoomToFitPicksTheLargestIntegerZoomAndCentres()
    {
        using var host = new CanvasTestHost();

        // Automatic fit on the first layout: 64×48 in 400×300 → 6× (384×288), centred.
        Assert.Equal(6, host.Canvas.Zoom);
        Assert.Equal(new Vector(8, 6), host.Canvas.Offset);

        host.SetView(1, 0, 0);
        host.Canvas.ZoomToFit();
        Assert.Equal(6, host.Canvas.Zoom);
        Assert.Equal(new Vector(8, 6), host.Canvas.Offset);
    }

    [AvaloniaFact]
    public void ZoomSetFromOutsideKeepsTheViewCentre()
    {
        using var host = new CanvasTestHost();
        host.SetView(2, 11, 9);
        var centre = new Point(200, 150);
        var before = host.Canvas.GetPixelAt(centre);
        host.Canvas.Zoom = 7;
        Assert.Equal(before, host.Canvas.GetPixelAt(centre));
    }

    [AvaloniaFact]
    public void KeyboardShortcutsZoomResetAndFit()
    {
        using var host = new CanvasTestHost();
        host.SetView(2, 0, 0);
        host.Canvas.Focus();

        host.Window.KeyPress(Key.OemPlus, CommandRaw, PhysicalKey.Equal, "=");
        Assert.Equal(3, host.Canvas.Zoom);
        host.Window.KeyPress(Key.OemMinus, CommandRaw, PhysicalKey.Minus, "-");
        host.Window.KeyPress(Key.Subtract, CommandRaw, PhysicalKey.NumPadSubtract, "-");
        Assert.Equal(1, host.Canvas.Zoom);
        host.Window.KeyPress(Key.D9, CommandRaw, PhysicalKey.Digit9, "9");
        Assert.Equal(6, host.Canvas.Zoom);
        host.Window.KeyPress(Key.D0, CommandRaw, PhysicalKey.Digit0, "0");
        Assert.Equal(1, host.Canvas.Zoom);
    }

    [AvaloniaFact]
    public void GKeyTogglesTheGrids()
    {
        using var host = new CanvasTestHost();
        var grid = new GridOverlay();
        var frame = new ScreenFrameOverlay();
        host.Canvas.Overlays.Add(grid);
        host.Canvas.Overlays.Add(frame);
        host.Canvas.Focus();

        host.Window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.G, "g");
        Assert.False(grid.IsVisible);
        Assert.True(frame.IsVisible);
        host.Window.KeyPress(Key.G, RawInputModifiers.None, PhysicalKey.G, "g");
        Assert.True(grid.IsVisible);
    }

    // ----- Pan --------------------------------------------------------------------------------

    [AvaloniaFact]
    public void MiddleButtonDragPansWithoutPixelEvents()
    {
        using var host = new CanvasTestHost();
        host.SetView(4, 10, 10);
        var events = new EventLog(host.Canvas);

        host.Window.MouseDown(new Point(100, 100), MouseButton.Middle);
        Assert.True(host.Canvas.IsPanning);
        host.Window.MouseMove(new Point(130, 90));
        host.Window.MouseMove(new Point(140, 115));
        host.Window.MouseUp(new Point(140, 115), MouseButton.Middle);

        Assert.False(host.Canvas.IsPanning);
        Assert.Equal(new Vector(50, 25), host.Canvas.Offset);
        Assert.Empty(events.Pressed);
        Assert.Empty(events.Clicks);
    }

    [AvaloniaFact]
    public void SpaceAndLeftDragPans()
    {
        using var host = new CanvasTestHost();
        host.SetView(4, 0, 0);
        host.Canvas.Focus();
        var events = new EventLog(host.Canvas);

        host.Window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        host.Window.MouseDown(new Point(50, 50), MouseButton.Left);
        host.Window.MouseMove(new Point(20, 45));
        host.Window.MouseUp(new Point(20, 45), MouseButton.Left);
        host.Window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");

        Assert.Equal(new Vector(-30, -5), host.Canvas.Offset);
        Assert.Empty(events.Pressed);
        Assert.Empty(events.Clicks);

        // Space released: the left button draws again.
        host.Window.MouseDown(new Point(50, 50), MouseButton.Left);
        host.Window.MouseUp(new Point(50, 50), MouseButton.Left);
        Assert.Single(events.Clicks);
    }

    // ----- Pixel events -----------------------------------------------------------------------

    [AvaloniaFact]
    public void HoverIsRaisedOncePerPixel()
    {
        using var host = new CanvasTestHost();
        host.SetView(4, 0, 0);
        var events = new EventLog(host.Canvas);

        host.Window.MouseMove(new Point(1, 1));
        host.Window.MouseMove(new Point(3, 2));     // same pixel (0, 0)
        host.Window.MouseMove(new Point(4, 2));     // (1, 0)
        host.Window.MouseMove(new Point(255.5, 9)); // (63, 2)
        host.Window.MouseMove(new Point(256, 9));   // (64, 2): outside the image

        Assert.Equal(
            [new PixelPointerEventArgs(0, 0, true, KeyModifiers.None), new(1, 0, true, KeyModifiers.None), new(63, 2, true, KeyModifiers.None), new(64, 2, false, KeyModifiers.None)],
            events.Hovers);
    }

    [AvaloniaFact]
    public void ClickReportsThePixelAndModifiers()
    {
        using var host = new CanvasTestHost();
        host.SetView(5, 20, 30);
        var events = new EventLog(host.Canvas);

        host.Window.MouseDown(new Point(47, 52), MouseButton.Left, RawInputModifiers.Shift);
        host.Window.MouseMove(new Point(48, 53), RawInputModifiers.Shift); // within the click tolerance, same pixel
        host.Window.MouseUp(new Point(48, 53), MouseButton.Left, RawInputModifiers.Shift);

        var expected = new PixelPointerEventArgs(5, 4, true, KeyModifiers.Shift);
        Assert.Equal([expected], events.Pressed);
        Assert.Empty(events.Dragged);
        Assert.Equal([expected], events.Released);
        Assert.Equal([expected], events.Clicks);
        Assert.Equal(["pressed", "released", "click"], events.Order);
    }

    [AvaloniaFact]
    public void LeftDragReportsEachNewPixelAndNoClick()
    {
        using var host = new CanvasTestHost();
        host.SetView(4, 0, 0);
        var events = new EventLog(host.Canvas);

        host.Window.MouseDown(new Point(2, 2), MouseButton.Left);
        host.Window.MouseMove(new Point(3, 3));   // same pixel: no drag event
        host.Window.MouseMove(new Point(6, 2));   // (1, 0)
        host.Window.MouseMove(new Point(10, 2));  // (2, 0)
        host.Window.MouseMove(new Point(10, 14)); // (2, 3)
        host.Window.MouseMove(new Point(-6, 14)); // (-2, 3): outside, still reported (captured)
        host.Window.MouseUp(new Point(-6, 14), MouseButton.Left);

        Assert.Equal([new PixelPointerEventArgs(0, 0, true, KeyModifiers.None)], events.Pressed);
        Assert.Equal(
            [new PixelPointerEventArgs(1, 0, true, KeyModifiers.None), new(2, 0, true, KeyModifiers.None), new(2, 3, true, KeyModifiers.None), new(-2, 3, false, KeyModifiers.None)],
            events.Dragged);
        Assert.Equal([new PixelPointerEventArgs(-2, 3, false, KeyModifiers.None)], events.Released);
        Assert.Empty(events.Clicks);
    }

    [AvaloniaFact]
    public void PointerLeavingEndsTheHover()
    {
        using var host = new CanvasTestHost();
        host.SetView(4, 0, 0);
        var ended = 0;
        host.Canvas.PixelHoverEnded += (_, _) => ended++;
        host.Window.MouseMove(new Point(10, 10));

        // Replacing the content makes the pointer leave the canvas.
        host.Window.Content = new Avalonia.Controls.Border();
        host.Window.MouseMove(new Point(11, 10));
        Assert.Equal(1, ended);
    }

    // ----- Rendering (Skia headless) ----------------------------------------------------------

    [AvaloniaTheory]
    [InlineData(1, 1.0)]
    [InlineData(3, 1.0)]
    [InlineData(16, 1.0)]
    [InlineData(1, 1.25)]
    [InlineData(2, 1.25)]
    [InlineData(3, 1.25)]
    [InlineData(1, 1.5)]
    [InlineData(5, 1.5)]
    public void RendersEveryImagePixelAsASharpBlock(int zoom, double scaling)
    {
        using var host = new CanvasTestHost(CanvasTestHost.CreatePattern(40, 30), 300, 200, scaling);
        host.SetView(zoom, 7.3, 5.9);
        var context = host.Canvas.GetRenderContext();
        var frame = FramePixels.From(host.Capture());
        var n = context.DevicePixelsPerPixel;
        var source = host.Canvas.Source!;
        var checkedPixels = 0;

        for (var dy = 0; dy < frame.Height; dy++)
        {
            for (var dx = 0; dx < frame.Width; dx++)
            {
                var px = (int)Math.Floor((dx - context.OffsetDeviceX) / n);
                var py = (int)Math.Floor((dy - context.OffsetDeviceY) / n);
                if (px < 0 || py < 0 || px >= source.Width || py >= source.Height)
                {
                    continue;
                }

                if (frame[dx, dy] != source[px, py])
                {
                    Assert.Fail($"Device pixel ({dx}, {dy}) = {frame[dx, dy]:X8}, expected image pixel ({px}, {py}) = {source[px, py]:X8} (zoom {zoom}, scaling {scaling}).");
                }

                checkedPixels++;
            }
        }

        Assert.True(checkedPixels > 0);
    }

    [AvaloniaFact]
    public void PartialInvalidationCopiesOnlyTheDirtyRectangle()
    {
        var source = CanvasTestHost.CreatePattern(64, 48);
        using var host = new CanvasTestHost(source);
        host.SetView(2, 0, 0);
        host.Capture();
        var bitmap = host.Canvas.Bitmap;
        var copies = bitmap.CopyCount;

        // Nothing changed: rendering again copies nothing.
        host.Canvas.InvalidateVisual();
        host.Capture();
        Assert.Equal(copies, bitmap.CopyCount);

        source[10, 12] = 0xFFFFFFFF;
        source[13, 14] = 0xFF000000;
        host.Canvas.Invalidate(new NeoGeo.Core.Graphics.PixelRect(10, 12, 1, 1));
        host.Canvas.Invalidate(new NeoGeo.Core.Graphics.PixelRect(13, 14, 1, 1));
        var frame = FramePixels.From(host.Capture());
        Assert.Equal(copies + 1, bitmap.CopyCount);
        Assert.Equal(4 * 3, bitmap.LastCopiedPixelCount); // merged bounding rectangle (10..13, 12..14)
        Assert.Equal(0xFFFFFFFF, frame[21, 25]);
        Assert.Equal(0xFF000000, frame[27, 29]);
    }

    [AvaloniaFact]
    public void OverlaysAreDrawnAndInvalidateTheCanvas()
    {
        using var host = new CanvasTestHost(CanvasTestHost.CreatePattern(64, 48));
        host.SetView(4, 0, 0);
        var overlay = new ProbeOverlay();
        host.Canvas.Overlays.Add(overlay);
        var frame = FramePixels.From(host.Capture());
        Assert.True(overlay.RenderCount > 0);
        Assert.Equal(4, overlay.LastContext.Scale);
        Assert.Equal(0xFFFF00FF, frame[4 * 5, 4 * 6]);      // pixel (5, 6) filled by the overlay in pixel space
        Assert.Equal(0xFFFF00FF, frame[(4 * 6) - 1, (4 * 7) - 1]);
        Assert.NotEqual(0xFFFF00FF, frame[4 * 6, 4 * 7]);

        var count = overlay.RenderCount;
        overlay.IsVisible = false;
        frame = FramePixels.From(host.Capture());
        Assert.NotEqual(0xFFFF00FF, frame[4 * 5, 4 * 6]);
        Assert.Equal(count, overlay.RenderCount);

        host.Canvas.Overlays.Remove(overlay);
        overlay.IsVisible = true; // no longer subscribed: harmless
        host.Capture();
        Assert.Equal(count, overlay.RenderCount);
    }

    [AvaloniaFact]
    public void ScreenFrameGreysTheOffscreenAreaOnly()
    {
        using var host = new CanvasTestHost(new PixelBuffer(512, 512), 600, 600);
        host.Canvas.Source!.Clear(0xFFFFFFFF);
        host.Canvas.Invalidate();
        host.SetView(1, 10, 10);
        host.Canvas.Overlays.Add(new ScreenFrameOverlay());
        var frame = FramePixels.From(host.Capture());

        Assert.Equal(0xFFFFFFFF, frame[10 + 100, 10 + 100]);   // inside the 320×224 screen: untouched
        Assert.Equal(0xFFFFFFFF, frame[10 + 319, 10 + 223]);
        Assert.NotEqual(0xFFFFFFFF, frame[10 + 400, 10 + 100]); // right of the screen: greyed
        Assert.NotEqual(0xFFFFFFFF, frame[10 + 100, 10 + 300]); // below: greyed
        Assert.NotEqual(0xFFFFFFFF, frame[10 + 320, 10 + 100]); // frame line just outside the screen
    }

    [AvaloniaFact]
    public void GridLinesAreOneDevicePixelOnCellBoundaries()
    {
        using var host = new CanvasTestHost(new PixelBuffer(64, 48), 400, 300, 1.5);
        host.Canvas.Source!.Clear(0xFF000000);
        host.Canvas.Invalidate();
        host.SetView(2, 0, 0); // 3 device pixels per image pixel
        host.Canvas.Overlays.Add(new GridOverlay { CellSize = 8, MajorCellSize = 16 });
        var frame = FramePixels.From(host.Capture());

        // Minor line at x = 8 → device column 24 − 1 = 23; nothing at 22 and 24.
        var y = 5;
        Assert.NotEqual(0xFF000000, frame[23, y]);
        Assert.Equal(0xFF000000, frame[22, y]);
        Assert.Equal(0xFF000000, frame[24, y]);

        // Major line (x = 16) is brighter than the minor one.
        Assert.True((frame[47, y] & 0xFF) > (frame[23, y] & 0xFF));
    }

    [AvaloniaFact]
    public void OverlaySubscriptionsFollowTheVisualTree()
    {
        var overlay = new SubscriptionCountingOverlay();
        var host = new CanvasTestHost();
        host.Canvas.Overlays.Add(overlay);
        Assert.Equal(1, overlay.Subscribers);

        // A long-lived overlay must not keep a closed canvas alive.
        host.Window.Content = null;
        CanvasTestHost.Pump();
        Assert.Equal(0, overlay.Subscribers);

        host.Window.Content = host.Canvas;
        CanvasTestHost.Pump();
        Assert.Equal(1, overlay.Subscribers);
        host.Dispose();
    }

    private sealed class SubscriptionCountingOverlay : ICanvasOverlay
    {
        public int Subscribers { get; private set; }

        public CanvasOverlaySpace Space => CanvasOverlaySpace.Screen;

        public bool IsVisible => true;

        public event EventHandler? Invalidated
        {
            add => Subscribers++;
            remove => Subscribers--;
        }

        public void Render(Avalonia.Media.DrawingContext context, in CanvasRenderContext canvas)
        {
        }
    }

    private sealed class ProbeOverlay : CanvasOverlay
    {
        private static readonly Avalonia.Media.IBrush Magenta = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Avalonia.Media.Color.FromRgb(0xFF, 0x00, 0xFF));

        public int RenderCount { get; private set; }

        public CanvasRenderContext LastContext { get; private set; }

        public override CanvasOverlaySpace Space => CanvasOverlaySpace.Pixel;

        public override void Render(Avalonia.Media.DrawingContext context, in CanvasRenderContext canvas)
        {
            RenderCount++;
            LastContext = canvas;
            context.FillRectangle(Magenta, new Rect(5, 6, 1, 1));
        }
    }

    private sealed class EventLog
    {
        public EventLog(PixelCanvas canvas)
        {
            canvas.PixelHover += (_, e) => Hovers.Add(e);
            canvas.PixelPressed += (_, e) => { Pressed.Add(e); Order.Add("pressed"); };
            canvas.PixelDragged += (_, e) => { Dragged.Add(e); Order.Add("dragged"); };
            canvas.PixelReleased += (_, e) => { Released.Add(e); Order.Add("released"); };
            canvas.PixelClick += (_, e) => { Clicks.Add(e); Order.Add("click"); };
        }

        public List<PixelPointerEventArgs> Hovers { get; } = [];

        public List<PixelPointerEventArgs> Pressed { get; } = [];

        public List<PixelPointerEventArgs> Dragged { get; } = [];

        public List<PixelPointerEventArgs> Released { get; } = [];

        public List<PixelPointerEventArgs> Clicks { get; } = [];

        public List<string> Order { get; } = [];
    }
}

/// <summary>Captured frame as ARGB values (opaque pixels: premultiplication does not matter).</summary>
internal sealed class FramePixels
{
    private readonly uint[] _pixels;

    private FramePixels(int width, int height, uint[] pixels)
    {
        Width = width;
        Height = height;
        _pixels = pixels;
    }

    public int Width { get; }

    public int Height { get; }

    public uint this[int x, int y] => _pixels[(y * Width) + x];

    public static FramePixels From(WriteableBitmap bitmap)
    {
        using var fb = bitmap.Lock();
        var width = fb.Size.Width;
        var height = fb.Size.Height;
        var row = new int[width];
        var pixels = new uint[width * height];
        var rgba = fb.Format == Avalonia.Platform.PixelFormat.Rgba8888;
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(fb.Address + (y * fb.RowBytes), row, 0, width);
            for (var x = 0; x < width; x++)
            {
                var v = (uint)row[x];
                pixels[(y * width) + x] = rgba ? (v & 0xFF00FF00) | ((v & 0xFF) << 16) | ((v >> 16) & 0xFF) : v;
            }
        }

        return new FramePixels(width, height, pixels);
    }
}
