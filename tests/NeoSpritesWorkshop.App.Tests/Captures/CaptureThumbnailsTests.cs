using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Captures;

namespace NeoSpritesWorkshop.App.Tests.Captures;

public sealed class CaptureThumbnailsTests
{
    [Fact]
    public void FitInsideShrinksByTheSmallestIntegerFactor()
    {
        var image = new PixelBuffer(160, 32);
        image[4, 1] = 0xFF445566;

        Assert.Same(image, CaptureThumbnails.FitInside(image, 160, 64));
        var small = CaptureThumbnails.FitInside(image, 64, 64); // factor 3
        Assert.Equal((53, 10), (small.Width, small.Height));
        Assert.Equal(0xFF445566u, small[1, 0]); // central pixel of the block (3..5, 0..2)
    }

    [Fact]
    public void ShrinkKeepsTheCentralPixelOfEachBlock()
    {
        var image = new PixelBuffer(4, 4);
        image[1, 1] = 0xFFFF0000;
        image[3, 3] = 0xFF00FF00;

        var half = CaptureThumbnails.Shrink(image, 2);

        Assert.Equal((2, 2), (half.Width, half.Height));
        Assert.Equal(0xFFFF0000u, half[0, 0]);
        Assert.Equal(0xFF00FF00u, half[1, 1]);
    }

    [Fact]
    public void ScreenThumbnailIsAQuarterOfTheScreen()
    {
        var thumbnail = CaptureThumbnails.RenderScreen(CaptureTestKit.CreateState(), CaptureTestKit.RomSet);

        Assert.Equal((80, 56), (thumbnail.Width, thumbnail.Height));
    }

    /// <summary>
    /// Writes screenshots of the capture view (Skia headless rendering) to the folder named by the environment
    /// variable <c>NSW_SCREENSHOTS_DIR</c>; does nothing otherwise.
    /// </summary>
    [AvaloniaFact]
    public async Task WriteCaptureScreenshots()
    {
        var directory = Environment.GetEnvironmentVariable("NSW_SCREENSHOTS_DIR");
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        using var host = CaptureTestKit.CreateHost();
        var captures = host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game);
        CaptureTestKit.WriteCapture(captures, frame: 1);
        var path = CaptureTestKit.WriteCapture(captures, frame: 2, time: DateTimeOffset.UtcNow);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, "Test game");
        var window = host.ShowWindow();
        var panel = host.Services.GetRequiredService<CapturesPanelViewModel>();
        await panel.ThumbnailTask;
        var doc = panel.OpenCapture(path);
        await doc.LoadTask;
        ShellTestHost.PumpUntil(() => doc.Objects.All(o => o.Thumbnail is not null));
        doc.ClickAt(20, 20, NeoSpritesWorkshop.App.Controls.CanvasSelectionMode.Replace);
        doc.HoverAt(104, 52);
        ShellTestHost.Pump();
        window.CaptureRenderedFrame()!.Save(Path.Combine(directory, "capture-view.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
