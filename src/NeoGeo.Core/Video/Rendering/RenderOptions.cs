namespace NeoGeo.Core.Video;

/// <summary>Part of the 512 × 512 sprite plane that is rendered.</summary>
public enum RenderArea
{
    /// <summary>The visible screen, 320 × 224 (MAME visible area: scanlines 16-239, pixels 0-319).</summary>
    Visible,

    /// <summary>
    /// The whole sprite coordinate plane, 512 × 512, to show what lies off screen in an editor.
    /// Plane pixel (x, y) is sprite coordinate X = x and visible row y (so the visible screen is the
    /// top-left 320 × 224 rectangle); both axes wrap at 512 like the hardware coordinates.
    /// </summary>
    FullPlane,
}

/// <summary>Layers drawn by <see cref="LspcRenderer"/>, bottom to top.</summary>
[Flags]
public enum RenderLayers
{
    /// <summary>Nothing: the image is left fully transparent.</summary>
    None = 0,

    /// <summary>Backdrop color (last color of the active palette bank). Without it the background is transparent (ARGB 0).</summary>
    Backdrop = 1,

    /// <summary>Sprites.</summary>
    Sprites = 2,

    /// <summary>Fix layer (above the sprites).</summary>
    Fix = 4,

    /// <summary>Backdrop, sprites and fix layer: the picture shown by the hardware.</summary>
    All = Backdrop | Sprites | Fix,
}

/// <summary>
/// Fix layer bank switching scheme of the cartridge (MAME 0.276 <c>neosprite_base_device::FIX_BANKTYPE_*</c>).
/// Only effective when the fix source is the game S-ROM and that ROM is larger than 128 KiB.
/// </summary>
public enum FixBankType
{
    /// <summary>No bank switching (<c>FIX_BANKTYPE_STD</c>): every standard cartridge.</summary>
    Standard,

    /// <summary>Per-line banks read from VRAM $7500/$7580 (<c>FIX_BANKTYPE_GAROU</c>: Garou, Metal Slug 3…).</summary>
    Garou,

    /// <summary>Per-tile banks read from VRAM $7500 (<c>FIX_BANKTYPE_KOF2000</c>: KOF 2000, Matrimelee…).</summary>
    Kof2000,
}

/// <summary>Options of one <see cref="LspcRenderer"/> render. Immutable: derive variants with a <c>with</c> expression.</summary>
public sealed record RenderOptions
{
    /// <summary>Default highlight tint: half-transparent yellow.</summary>
    public const uint DefaultHighlightColor = 0x80FFFF00;

    /// <summary>The options that reproduce the hardware picture: visible area, every layer, hardware limits enforced.</summary>
    public static RenderOptions Default { get; } = new();

    /// <summary>Rendered area. The target frame buffer must have exactly the size of the area.</summary>
    public RenderArea Area { get; init; } = RenderArea.Visible;

    /// <summary>Layers to draw.</summary>
    public RenderLayers Layers { get; init; } = RenderLayers.All;

    /// <summary>
    /// Auto-animation counter to use instead of <see cref="LspcRegisters.AutoAnimCounter"/> (null = value of the state).
    /// Only the low 3 bits matter. Ignored, like the counter of the state, when auto-animation is disabled in the state.
    /// </summary>
    public int? AutoAnimFrameOverride { get; init; }

    /// <summary>
    /// When true (default), applies the hardware limits exactly as MAME does: only sprites 0-380 are scanned
    /// (381 per frame) and at most 96 sprites are drawn on a scanline.
    /// When false, every sprite that has a tilemap (0-447) is scanned and there is no per-line limit.
    /// </summary>
    public bool EnforceSpriteLimits { get; init; } = true;

    /// <summary>Sprites whose pixels are tinted with <see cref="HighlightColor"/> (null or empty = none).</summary>
    public SpriteSet? HighlightSprites { get; init; }

    /// <summary>
    /// Highlight tint, ARGB: the alpha channel is the blend strength (255 = pixels replaced by the tint color).
    /// </summary>
    public uint HighlightColor { get; init; } = DefaultHighlightColor;

    /// <summary>
    /// When set, only the sprites of this set are drawn (null = every sprite).
    /// The other sprites still take part in the scanline parsing (per-line limit) and in sticky chains,
    /// so the drawn sprites look exactly as in the complete picture, minus what would cover them.
    /// </summary>
    public SpriteSet? SpriteFilter { get; init; }

    /// <summary>Fix layer bank switching scheme of the cartridge (default: none).</summary>
    public FixBankType FixBankType { get; init; } = FixBankType.Standard;
}
