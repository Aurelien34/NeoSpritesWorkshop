using System.Diagnostics;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;

namespace NeoSpritesWorkshop.App.Tests.Controls;

public class PixelCanvasPerformanceTests(ITestOutputHelper output)
{
    /// <summary>
    /// Panning a 512×512 plane at 4× with the grid and the screen frame: the canvas code itself (render
    /// geometry, bitmap flush, overlays) must not allocate per frame once warmed up.
    /// </summary>
    [AvaloniaFact]
    public void PanningRenderLoopDoesNotAllocate()
    {
        using var host = new CanvasTestHost(new PixelBuffer(512, 512), 1200, 800);
        var canvas = host.Canvas;
        canvas.Source!.Clear(0xFF336699);
        canvas.Invalidate();
        canvas.Overlays.Add(new ScreenFrameOverlay());
        canvas.Overlays.Add(new GridOverlay());
        host.SetView(4, 0, 0);

        using var target = new RenderTargetBitmap(new PixelSize(1200, 800));
        void RenderFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                canvas.PanBy(new Vector(i % 2 == 0 ? 3 : -3, 1));
                using var context = target.CreateDrawingContext();
                canvas.Render(context);
            }
        }

        RenderFrames(30); // warm-up (bitmap creation, first flush, JIT)

        // Baseline: creating and disposing the Skia drawing context alone.
        var baseline = MeasureAllocations(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                using var context = target.CreateDrawingContext();
            }
        });
        var stopwatch = Stopwatch.StartNew();
        var allocated = MeasureAllocations(() => RenderFrames(60));
        stopwatch.Stop();
        output.WriteLine($"60 frames: {stopwatch.Elapsed.TotalMilliseconds:0.0} ms (Skia CPU, includes rasterization); allocated {allocated} B, baseline {baseline} B.");

        // Measured ≈ 150 B per frame: the Offset change notification raised by PanBy (Avalonia property system).
        // Nothing may be allocated per pixel, per grid line or per overlay.
        Assert.True(allocated - baseline < 32 * 1024, $"Allocated {allocated - baseline} B over 60 frames.");
    }

    private static long MeasureAllocations(Action action)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
