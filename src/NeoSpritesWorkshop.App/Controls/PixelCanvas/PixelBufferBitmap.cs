using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using NeoGeo.Core.Graphics;
using CorePixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Controls;

/// <summary>
/// Mirrors a <see cref="PixelBuffer"/> (ARGB32, non-premultiplied) into an Avalonia <see cref="WriteableBitmap"/>.
/// Changes are accumulated with <see cref="Invalidate"/> and copied by <see cref="Flush"/> (only the dirty
/// rectangle, nothing when clean). The bitmap is recreated only when the buffer size changes. UI thread only.
/// </summary>
public sealed class PixelBufferBitmap : IDisposable
{
    private static readonly Vector Dpi = new(96, 96);

    private PixelBuffer? _source;
    private WriteableBitmap? _bitmap;
    private int[] _rowScratch = [];
    private int _dirtyX0;
    private int _dirtyY0;
    private int _dirtyX1;
    private int _dirtyY1;

    /// <summary>Buffer shown (null = nothing). Setting it marks the whole buffer dirty.</summary>
    public PixelBuffer? Source
    {
        get => _source;
        set
        {
            if (ReferenceEquals(_source, value))
            {
                return;
            }

            _source = value;
            if (value is null || _bitmap is null || _bitmap.PixelSize.Width != value.Width || _bitmap.PixelSize.Height != value.Height)
            {
                _bitmap?.Dispose();
                _bitmap = null;
            }

            Invalidate();
        }
    }

    /// <summary>True when a copy is pending.</summary>
    public bool IsDirty => _dirtyX1 > _dirtyX0 && _dirtyY1 > _dirtyY0;

    /// <summary>Number of copies performed by <see cref="Flush"/> (diagnostics and tests).</summary>
    public int CopyCount { get; private set; }

    /// <summary>Number of pixels copied by the last <see cref="Flush"/> that did copy (diagnostics and tests).</summary>
    public int LastCopiedPixelCount { get; private set; }

    /// <summary>
    /// Marks <paramref name="rect"/> (whole buffer when null) as changed. The rectangle is clipped to the
    /// buffer; successive calls are merged into their bounding rectangle.
    /// </summary>
    public void Invalidate(CorePixelRect? rect = null)
    {
        if (_source is null)
        {
            _dirtyX0 = _dirtyY0 = _dirtyX1 = _dirtyY1 = 0;
            return;
        }

        var r = rect ?? _source.Bounds;
        var x0 = Math.Max(0, r.X);
        var y0 = Math.Max(0, r.Y);
        var x1 = Math.Min(_source.Width, r.X + r.Width);
        var y1 = Math.Min(_source.Height, r.Y + r.Height);
        if (x1 <= x0 || y1 <= y0)
        {
            return;
        }

        if (IsDirty)
        {
            x0 = Math.Min(x0, _dirtyX0);
            y0 = Math.Min(y0, _dirtyY0);
            x1 = Math.Max(x1, _dirtyX1);
            y1 = Math.Max(y1, _dirtyY1);
        }

        (_dirtyX0, _dirtyY0, _dirtyX1, _dirtyY1) = (x0, y0, x1, y1);
    }

    /// <summary>
    /// Copies the pending changes into the bitmap and returns it (null without source). No allocation
    /// unless the bitmap must be (re)created.
    /// </summary>
    public WriteableBitmap? Flush()
    {
        var source = _source;
        if (source is null)
        {
            return null;
        }

        if (_bitmap is null)
        {
            _bitmap = new WriteableBitmap(new PixelSize(source.Width, source.Height), Dpi, PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            (_dirtyX0, _dirtyY0, _dirtyX1, _dirtyY1) = (0, 0, source.Width, source.Height);
        }

        if (!IsDirty)
        {
            return _bitmap;
        }

        var width = _dirtyX1 - _dirtyX0;
        if (_rowScratch.Length < width)
        {
            _rowScratch = new int[source.Width];
        }

        using (var fb = _bitmap.Lock())
        {
            // ARGB32 stored as little-endian uint = bytes B, G, R, A = Bgra8888.
            for (var y = _dirtyY0; y < _dirtyY1; y++)
            {
                var row = source.Row(y).Slice(_dirtyX0, width);
                MemoryMarshal.Cast<uint, int>(row).CopyTo(_rowScratch);
                Marshal.Copy(_rowScratch, 0, fb.Address + (y * fb.RowBytes) + (_dirtyX0 * 4), width);
            }
        }

        CopyCount++;
        LastCopiedPixelCount = width * (_dirtyY1 - _dirtyY0);
        _dirtyX0 = _dirtyY0 = _dirtyX1 = _dirtyY1 = 0;
        return _bitmap;
    }

    public void Dispose()
    {
        _bitmap?.Dispose();
        _bitmap = null;
        _source = null;
    }
}
