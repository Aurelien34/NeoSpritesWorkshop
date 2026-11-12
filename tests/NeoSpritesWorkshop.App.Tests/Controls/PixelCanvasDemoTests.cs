using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Controls.Demo;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels;
using PixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Tests.Controls;

public class PixelCanvasDemoTests
{
    [AvaloniaFact]
    public void DemoPageOpensFromTheShellInDebugBuilds()
    {
        using var host = new ShellTestHost();
        var window = host.ShowWindow();
        host.ViewModel.ShowPixelCanvasDemoCommand.Execute(null);
        ShellTestHost.Pump();

        if (!MainWindowViewModel.IsDebugBuild)
        {
            Assert.DoesNotContain(host.ViewModel.Documents, d => d is PixelCanvasDemoViewModel);
            return;
        }

        Assert.IsType<PixelCanvasDemoViewModel>(host.ViewModel.ActiveDocument);
        var view = window.GetVisualDescendants().OfType<PixelCanvasDemoView>().Single();
        Assert.Same(((PixelCanvasDemoViewModel)host.ViewModel.ActiveDocument!).Image, view.Canvas.Source);

        // Opening it again activates the same tab.
        host.ViewModel.ShowPixelCanvasDemoCommand.Execute(null);
        Assert.Single(host.ViewModel.Documents, d => d is PixelCanvasDemoViewModel);
    }

    [Fact]
    public void StepMovesTheSquareAndReturnsBothPositions()
    {
        var vm = new PixelCanvasDemoViewModel();
        var before = vm.Image.Clone();
        var dirty = vm.Step();

        Assert.Equal(PixelCanvasDemoViewModel.SquareSize + 3, dirty.Width);
        Assert.Equal(PixelCanvasDemoViewModel.SquareSize + 2, dirty.Height);
        for (var y = 0; y < vm.Image.Height; y++)
        {
            for (var x = 0; x < vm.Image.Width; x++)
            {
                var inside = x >= dirty.X && y >= dirty.Y && x < dirty.X + dirty.Width && y < dirty.Y + dirty.Height;
                if (!inside)
                {
                    Assert.Equal(before[x, y], vm.Image[x, y]);
                }
            }
        }
    }

    [AvaloniaFact]
    public void ThumbnailsUseIntegerScales()
    {
        var star = PixelCanvasDemoViewModel.CreateStar();
        var fixedScale = new PixelImage { Source = star, Scale = 3, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        var fit = new PixelImage { Source = star, Scale = 0 };
        var panel = new StackPanel { Children = { fixedScale, new Border { Width = 56, Height = 40, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Child = fit } } };
        var window = new Window { Width = 200, Height = 200, Content = panel };
        window.SetRenderScaling(1.25);
        window.Show();
        CanvasTestHost.Pump();

        // 3× at 125 % → round(3.75) = 4 device pixels per pixel → 64 device px = 51.2 logical.
        Assert.Equal(64 / 1.25, fixedScale.Bounds.Width, 6);
        Assert.Equal(4, fixedScale.GetDevicePixelsPerPixel(fixedScale.Bounds.Size));

        // Fit in 56×40 logical = 70×50 device: floor(50 / 16) = 3 device pixels per pixel.
        Assert.Equal(3, fit.GetDevicePixelsPerPixel(fit.Bounds.Size));

        var frame = FramePixels.From(window.CaptureRenderedFrame()!);
        var origin = fixedScale.TranslatePoint(default, window)!.Value * 1.25;
        var ox = (int)Math.Round(origin.X);
        var oy = (int)Math.Round(origin.Y);
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 64; x++)
            {
                var expected = star[x / 4, y / 4];
                if (expected >> 24 == 0xFF)
                {
                    Assert.Equal(expected, frame[ox + x, oy + y]);
                }
            }
        }

        window.Close();
    }

    private static (Window Window, PixelCanvasDemoView View, PixelCanvasDemoViewModel Vm) ShowDemo()
    {
        var vm = new PixelCanvasDemoViewModel();
        var view = new PixelCanvasDemoView { DataContext = vm };
        var window = new Window { Width = 1200, Height = 700, Content = view };
        window.Show();
        CanvasTestHost.Pump();
        return (window, view, vm);
    }

    /// <summary>Window coordinates of the centre of image pixel (x, y) of a canvas.</summary>
    private static Point WindowPoint(Window window, PixelCanvas canvas, double x, double y) =>
        canvas.TranslatePoint(canvas.PixelToScreen(new Point(x + 0.5, y + 0.5)), window)!.Value;

    [AvaloniaFact]
    public void DemoSelectsAndMovesRectanglesWithSnapping()
    {
        var (window, view, vm) = ShowDemo();
        var canvas = view.Canvas;
        canvas.ZoomAt(2, default);
        canvas.Offset = new Vector(0, 0);
        CanvasTestHost.Pump();
        var a = vm.SourceItems.Single(i => i.Name == "A");
        var b = vm.SourceItems.Single(i => i.Name == "B");

        // Rubber band around A and B, then move them by about 11 pixels to the right: 8 px grid.
        window.MouseDown(WindowPoint(window, canvas, 20, 20), MouseButton.Left);
        window.MouseMove(WindowPoint(window, canvas, 90, 50));
        window.MouseUp(WindowPoint(window, canvas, 90, 50), MouseButton.Left);
        Assert.Equal([a, b], view.SourceEditor!.SelectedItems);
        Assert.Equal(2, view.SourceEditor.Selection.Selected.Count);

        window.MouseDown(WindowPoint(window, canvas, 30, 30), MouseButton.Left);
        window.MouseMove(WindowPoint(window, canvas, 41, 30));
        Assert.Equal(8, view.SourceEditor.Selection.MoveX);
        window.MouseUp(WindowPoint(window, canvas, 41, 30), MouseButton.Left);

        Assert.Equal(new PixelRect(32, 24, 32, 48), a.Bounds);
        Assert.Equal(new PixelRect(80, 32, 16, 16), b.Bounds);
        Assert.Equal(0, view.SourceEditor.Selection.MoveX);
        window.Close();
    }

    [AvaloniaFact]
    public void DemoDragsARectangleToTheSceneCanvas()
    {
        var (window, view, vm) = ShowDemo();
        var source = view.Canvas;
        var target = view.TargetCanvas;
        var a = vm.SourceItems.Single(i => i.Name == "A");

        // Headless platforms have no drag source: forward the data to the target canvas like the OS would.
        source.DragDropStarter = (_, transfer, effects) =>
        {
            var p = WindowPoint(window, target, 100, 60);
            window.DragDrop(p, RawDragEventType.DragEnter, transfer, effects, RawInputModifiers.None);
            window.DragDrop(p, RawDragEventType.DragOver, transfer, effects, RawInputModifiers.None);
            Assert.True(target.DropPreview.IsActive);
            Assert.True(target.DropPreview.IsAccepted);
            window.DragDrop(p, RawDragEventType.Drop, transfer, effects, RawInputModifiers.None);
            return Task.FromResult(vm.TargetItems.Count == 1 ? DragDropEffects.Move : DragDropEffects.None);
        };

        window.MouseDown(WindowPoint(window, source, 30, 30), MouseButton.Left);
        window.MouseMove(WindowPoint(window, source, 40, 30));
        window.MouseMove(target.TranslatePoint(new Point(20, 20), window)!.Value);
        CanvasTestHost.Pump();

        var dropped = Assert.Single(vm.TargetItems);
        Assert.Equal("A", dropped.Name);
        Assert.Equal(a.Bounds.Width, dropped.Bounds.Width);
        Assert.Equal(0, dropped.Bounds.X % 8); // snapped to the target grid
        Assert.DoesNotContain(a, vm.SourceItems);
        Assert.Equal([dropped], view.TargetEditor!.SelectedItems);
        Assert.False(target.DropPreview.IsActive);
        window.Close();
    }

    /// <summary>
    /// Writes screenshots of the demo page for the visual check (T21a acceptance). Runs only when
    /// <c>NSW_SCREENSHOTS_DIR</c> is set; nothing is written otherwise.
    /// </summary>
    [AvaloniaFact]
    public void WriteDemoScreenshots()
    {
        var directory = Environment.GetEnvironmentVariable("NSW_SCREENSHOTS_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        (int Zoom, double Scaling, Point Anchor)[] shots =
        [
            (1, 1.0, default), (4, 1.0, new(160, 100)), (2, 1.25, new(160, 112)), (3, 1.5, new(160, 100)),
        ];
        foreach (var (zoom, scaling, anchor) in shots)
        {
            var view = new PixelCanvasDemoView { DataContext = new PixelCanvasDemoViewModel() };
            var window = new Window { Width = 640, Height = 440, Content = view };
            window.SetRenderScaling(scaling);
            window.Show();
            CanvasTestHost.Pump();
            view.Canvas.ZoomAt(zoom, view.Canvas.Bounds.Center);
            if (zoom == 1)
            {
                view.Canvas.Offset = new Vector(4, 4);
            }
            else
            {
                // Bring the anchor pixel to the centre of the canvas.
                var c = view.Canvas.Bounds.Center;
                view.Canvas.Offset = new Vector(c.X - (anchor.X * view.Canvas.Scale), c.Y - (anchor.Y * view.Canvas.Scale));
            }

            CanvasTestHost.Pump();
            var frame = window.CaptureRenderedFrame()!;
            frame.Save(Path.Combine(directory, $"demo-zoom{zoom}-scale{(int)(scaling * 100)}.png"), PngBitmapEncoderOptions.Default);
            window.Close();
        }
    }
}
