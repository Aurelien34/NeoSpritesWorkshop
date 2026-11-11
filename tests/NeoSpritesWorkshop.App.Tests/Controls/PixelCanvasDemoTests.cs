using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Controls.Demo;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels;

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
