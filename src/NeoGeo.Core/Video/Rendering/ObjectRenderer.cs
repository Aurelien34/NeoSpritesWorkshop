using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;

namespace NeoGeo.Core.Video;

/// <summary>
/// Position and size of a sticky chain of sprites, as displayed by the hardware.
/// </summary>
/// <param name="FirstSprite">Index of the head of the chain (the sprite without the sticky bit).</param>
/// <param name="SpriteCount">Number of sprites: the head and the sticky sprites that follow it.</param>
/// <param name="X">X position of the head, 0-511.</param>
/// <param name="Y">Visible row of the top line (<see cref="SpriteAttributes.Y"/> of the head, -15..496; wraps at 512).</param>
/// <param name="Width">Sum of the sprite widths (<c>zoomH + 1</c> each), at most 512.</param>
/// <param name="Height">
/// Height of the display window in lines: <c>size × 16</c> for a size of 1-31, 512 for a size of 32 and more
/// (the sprite is on every scanline), 0 for a size of 0 (never displayed). The vertical zoom does not change the
/// window: it only changes which tile lines are shown inside it.
/// </param>
public readonly record struct SpriteChainBounds(int FirstSprite, int SpriteCount, int X, int Y, int Width, int Height)
{
    /// <summary>True when the chain covers no pixel.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

/// <summary>
/// Renders a single sticky chain of sprites, alone, into a picture fitted to its size (thumbnails, PNG export).
/// It runs the same scanline code as <see cref="LspcRenderer"/> on a viewport placed on the chain, so zooms,
/// flips, auto-animation and the size ≥ 33 behaviour are exactly those of the complete picture.
/// </summary>
/// <remarks>
/// The hardware limits (381 sprites, 96 per line) are not applied: a chain is always drawn whole.
/// An instance reuses its renderer and work buffers; only the returned picture is allocated. Not thread-safe.
/// </remarks>
public sealed class ObjectRenderer
{
    private readonly LspcRenderer _renderer = new();
    private readonly SpriteSet _filter = new();

    /// <summary>
    /// Finds the chain that contains <paramref name="sprite"/> (0-447) and measures it.
    /// The chain starts at the nearest sprite at or before <paramref name="sprite"/> that has no sticky bit
    /// (sprite 0 if every one of them is sticky) and extends over the sticky sprites that follow.
    /// </summary>
    public static SpriteChainBounds Measure(VideoState state, int sprite)
    {
        ArgumentNullException.ThrowIfNull(state);
        if ((uint)sprite >= VideoState.Scb1SpriteCount)
        {
            throw new ArgumentOutOfRangeException(nameof(sprite), sprite, "A sprite with a tilemap is 0-447.");
        }

        var vram = state.Vram;
        var first = sprite;
        while (first > 0 && (vram[VideoState.Scb3Base + first] & 0x40) != 0)
        {
            first--;
        }

        var head = state.GetAttributes(first);
        var width = head.ZoomH + 1;
        var count = 1;
        while (first + count < VideoState.Scb1SpriteCount && (vram[VideoState.Scb3Base + first + count] & 0x40) != 0)
        {
            width += ((vram[VideoState.Scb2Base + first + count] >> 8) & 0x0F) + 1;
            count++;
        }

        // A sticky sprite 0 has no head: the hardware (and MAME's parse_sprites) starts with 0 rows.
        var rows = head.Sticky ? 0 : head.Size;
        var height = rows == 0 ? 0 : rows >= 32 ? LspcRenderer.PlaneSize : rows * 16;
        return new SpriteChainBounds(first, count, head.X, head.Y, Math.Min(width, LspcRenderer.PlaneSize), height);
    }

    /// <summary>
    /// Renders the chain that contains <paramref name="sprite"/> on a transparent background.
    /// The picture has the size given by <see cref="Measure"/> (it can be empty: 0 lines for a sprite of size 0).
    /// </summary>
    /// <param name="state">Video state; not modified.</param>
    /// <param name="sprite">Any sprite of the chain (0-447).</param>
    /// <param name="sprites">Decoded sprite tiles.</param>
    /// <param name="zoom">Vertical zoom ROM (L0).</param>
    /// <param name="autoAnimFrame">Auto-animation counter override (null = value of the state).</param>
    public PixelBuffer Render(VideoState state, int sprite, SpriteTileSet sprites, ZoomRom zoom, int? autoAnimFrame = null) =>
        RenderFrame(state, sprite, sprites, zoom, autoAnimFrame).Image;

    /// <summary>
    /// Same as <see cref="Render"/>, but returns the whole frame buffer (with the per-pixel sprite and tile owners).
    /// </summary>
    public FrameBuffer RenderFrame(VideoState state, int sprite, SpriteTileSet sprites, ZoomRom zoom, int? autoAnimFrame = null)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(zoom);
        var bounds = Measure(state, sprite);
        var target = new FrameBuffer(bounds.Width, bounds.Height);
        if (bounds.IsEmpty)
        {
            return target;
        }

        _filter.Clear();
        _filter.AddRange(bounds.FirstSprite, bounds.SpriteCount);
        var options = new RenderOptions
        {
            Layers = RenderLayers.Sprites,
            EnforceSpriteLimits = false,
            SpriteFilter = _filter,
            AutoAnimFrameOverride = autoAnimFrame,
        };

        _renderer.RenderViewport(state, sprites, FixTileSet.Empty, FixTileSet.Empty, zoom, options, target, bounds.X, bounds.Y);
        return target;
    }
}
