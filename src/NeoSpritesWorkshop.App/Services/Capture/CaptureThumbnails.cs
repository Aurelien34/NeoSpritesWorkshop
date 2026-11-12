using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>Small images of the capture view (pure functions, safe on any thread).</summary>
public static class CaptureThumbnails
{
    /// <summary>Width of the screen thumbnails of the capture list (320 / 4).</summary>
    public const int ScreenThumbnailScale = 4;

    /// <summary>
    /// Shrinks an image by the smallest integer factor that makes it fit in <paramref name="maxWidth"/> ×
    /// <paramref name="maxHeight"/> (nearest neighbour, crisp pixel art); returns the image itself when it already fits.
    /// </summary>
    public static PixelBuffer FitInside(PixelBuffer image, int maxWidth, int maxHeight)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxHeight, 1);
        var factor = Math.Max(DivideUp(image.Width, maxWidth), DivideUp(image.Height, maxHeight));
        return factor <= 1 ? image : Shrink(image, factor);
    }

    /// <summary>Keeps one pixel out of <paramref name="factor"/> in each direction (nearest neighbour).</summary>
    public static PixelBuffer Shrink(PixelBuffer image, int factor)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(factor, 1);
        var width = Math.Max(1, image.Width / factor);
        var height = Math.Max(1, image.Height / factor);
        var result = new PixelBuffer(width, height);
        var offset = factor / 2;
        for (var y = 0; y < height; y++)
        {
            var source = image.Row(Math.Min(image.Height - 1, (y * factor) + offset));
            var target = result.Row(y);
            for (var x = 0; x < width; x++)
            {
                target[x] = source[Math.Min(image.Width - 1, (x * factor) + offset)];
            }
        }

        return result;
    }

    /// <summary>Thumbnail of the visible screen of a capture: hardware picture shrunk by <see cref="ScreenThumbnailScale"/>.</summary>
    public static PixelBuffer RenderScreen(VideoState state, RomSet roms)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(roms);
        var frame = FrameBuffer.Create(RenderArea.Visible);
        new LspcRenderer().Render(state, roms, RenderOptions.Default, frame);
        return Shrink(frame.Image, ScreenThumbnailScale);
    }

    private static int DivideUp(int value, int divisor) => (value + divisor - 1) / divisor;
}
