using NeoGeo.Core.Video;

namespace NeoGeo.Core.Extraction;

/// <summary>Options of <see cref="ObjectExtractor.Extract"/>. Immutable (use <c>with</c>).</summary>
public sealed record ExtractionOptions
{
    /// <summary>Default options: native sticky chains only, sprites of height 0 ignored, hardware sprite range.</summary>
    public static ExtractionOptions Default { get; } = new();

    /// <summary>
    /// Groups adjacent non-sticky sprites into one object (old tool option "Force sticky sprites"): a sprite whose X is
    /// right after the previous object (same Y, same size, same vertical zoom) is appended to it.
    /// </summary>
    public bool MergeNeighbours { get; init; }

    /// <summary>Skips sprites whose size (SCB3 height) is 0: the hardware never displays them.</summary>
    public bool IgnoreZeroHeight { get; init; } = true;

    /// <summary>Skips objects with no pixel on the visible screen.</summary>
    public bool IgnoreOffscreen { get; init; }

    /// <summary>Skips objects whose tiles are all transparent (needs a tile set; ignored without one).</summary>
    public bool IgnoreEmpty { get; init; }

    /// <summary>
    /// Number of sprites examined, from sprite 0 (1-448). Default: 381, the sprites the hardware displays
    /// (<see cref="LspcRenderer.MaxSpritesPerFrame"/>); 448 also reads the sprites that are never displayed.
    /// </summary>
    public int SpriteCount { get; init; } = LspcRenderer.MaxSpritesPerFrame;
}
