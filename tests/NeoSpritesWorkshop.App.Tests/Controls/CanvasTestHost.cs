using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;

namespace NeoSpritesWorkshop.App.Tests.Controls;

/// <summary>A headless window whose whole client area is a <see cref="PixelCanvas"/> (window and canvas coordinates match).</summary>
internal sealed class CanvasTestHost : IDisposable
{
    public CanvasTestHost(PixelBuffer? source = null, double width = 400, double height = 300, double scaling = 1)
    {
        Canvas = new PixelCanvas { Source = source ?? CreatePattern(64, 48) };
        Window = new Window { Width = width, Height = height, Content = Canvas };
        if (scaling != 1)
        {
            Window.SetRenderScaling(scaling);
        }

        Window.Show();
        Pump();
    }

    public Window Window { get; }

    public PixelCanvas Canvas { get; }

    /// <summary>Distinct opaque colour per pixel: (x, y) → 0xFF_xx_yy_5A (no two neighbours equal).</summary>
    public static PixelBuffer CreatePattern(int width, int height)
    {
        var image = new PixelBuffer(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                image[x, y] = 0xFF000000u | ((uint)(x * 37 % 256) << 16) | ((uint)(y * 53 % 256) << 8) | 0x5Au;
            }
        }

        return image;
    }

    /// <summary>Sets a deterministic view (marks the view as initialised: no automatic fit afterwards).</summary>
    public void SetView(int zoom, double offsetX, double offsetY)
    {
        Canvas.Zoom = zoom;
        Canvas.Offset = new Vector(offsetX, offsetY);
        Pump();
    }

    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Renders a frame (Skia headless) and returns it.</summary>
    public WriteableBitmap Capture()
    {
        Pump();
        return Window.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame rendered (headless drawing?).");
    }

    public void Dispose() => Window.Close();
}
