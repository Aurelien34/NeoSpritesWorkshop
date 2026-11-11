using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using NeoGeo.Core.Graphics;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Lightweight thumbnail of a <see cref="PixelBuffer"/> (object lists, tile pickers, palette swatches):
/// integer nearest-neighbour scaling aligned on device pixels, never smoothed (fixes the blurry star of the
/// old tool). <see cref="Scale"/> ≥ 1 gives a fixed zoom (the control asks for that size); 0 picks the
/// largest integer zoom that fits the space given by the layout (at least 1×, centred).
/// After changing pixels of <see cref="Source"/>, call <see cref="Invalidate"/>.
/// </summary>
public class PixelImage : Control
{
    public const int MaxScale = 16;

    public static readonly StyledProperty<PixelBuffer?> SourceProperty =
        AvaloniaProperty.Register<PixelImage, PixelBuffer?>(nameof(Source));

    public static readonly StyledProperty<int> ScaleProperty =
        AvaloniaProperty.Register<PixelImage, int>(nameof(Scale), 1, coerce: (_, s) => Math.Clamp(s, 0, MaxScale));

    private static readonly RenderOptions NearestNeighbour = new() { BitmapInterpolationMode = BitmapInterpolationMode.None, EdgeMode = EdgeMode.Aliased };

    private readonly PixelBufferBitmap _bitmap = new();

    static PixelImage()
    {
        AffectsMeasure<PixelImage>(SourceProperty, ScaleProperty);
        AffectsRender<PixelImage>(SourceProperty, ScaleProperty);
        ClipToBoundsProperty.OverrideDefaultValue<PixelImage>(true);
    }

    public PixelImage() => Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);

    public PixelBuffer? Source
    {
        get => GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    /// <summary>Integer zoom (1–16), or 0 = largest integer zoom that fits.</summary>
    public int Scale
    {
        get => GetValue(ScaleProperty);
        set => SetValue(ScaleProperty, value);
    }

    /// <summary>The bitmap mirror of <see cref="Source"/> (diagnostics and tests).</summary>
    public PixelBufferBitmap Bitmap => _bitmap;

    internal double? RenderScalingOverride { get; set; }

    private double RenderScaling => RenderScalingOverride ?? TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;

    /// <summary>Notifies that pixels of <see cref="Source"/> changed (whole image when <paramref name="rect"/> is null).</summary>
    public void Invalidate(CorePixelRect? rect = null)
    {
        _bitmap.Invalidate(rect);
        InvalidateVisual();
    }

    /// <summary>Device pixels per image pixel used for a given available size (logical units).</summary>
    public int GetDevicePixelsPerPixel(Size available)
    {
        var source = Source;
        var s = RenderScaling;
        if (Scale >= 1 || source is null)
        {
            return PixelCanvas.GetDevicePixelsPerPixel(Math.Max(1, Scale), s);
        }

        var fitX = double.IsInfinity(available.Width) ? int.MaxValue : (int)Math.Floor(available.Width * s / source.Width);
        var fitY = double.IsInfinity(available.Height) ? int.MaxValue : (int)Math.Floor(available.Height * s / source.Height);
        var n = Math.Min(fitX, fitY);
        return n == int.MaxValue ? PixelCanvas.GetDevicePixelsPerPixel(1, s) : Math.Clamp(n, 1, (int)Math.Ceiling(MaxScale * s));
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SourceProperty)
        {
            _bitmap.Source = change.GetNewValue<PixelBuffer?>();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var source = Source;
        if (source is null)
        {
            return default;
        }

        if (Scale == 0 && !double.IsInfinity(availableSize.Width) && !double.IsInfinity(availableSize.Height))
        {
            return availableSize;
        }

        var n = GetDevicePixelsPerPixel(availableSize);
        var s = RenderScaling;
        return new Size(source.Width * n / s, source.Height * n / s);
    }

    public override void Render(DrawingContext context)
    {
        var bitmap = _bitmap.Flush();
        var source = Source;
        if (bitmap is null || source is null)
        {
            return;
        }

        var s = RenderScaling;
        var size = Bounds.Size;
        var n = GetDevicePixelsPerPixel(size);
        var w = source.Width * n;
        var h = source.Height * n;

        // Centred, origin on a device pixel.
        var x = Math.Round(((size.Width * s) - w) / 2, MidpointRounding.AwayFromZero);
        var y = Math.Round(((size.Height * s) - h) / 2, MidpointRounding.AwayFromZero);
        using (context.PushRenderOptions(NearestNeighbour))
        {
            context.DrawImage(bitmap, new Rect(0, 0, source.Width, source.Height), new Rect(x / s, y / s, w / s, h / s));
        }
    }
}
