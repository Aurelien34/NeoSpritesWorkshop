using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project.Legacy;

/// <summary>Property order of the sprites of a v1 file, used to rewrite it identically.</summary>
public enum LegacyJsonLayout
{
    /// <summary>Old tool (<c>System.Text.Json</c> order): <c>Tiles, ShrinkingH, ShrinkingV, Sticky, PositionX, PositionY, StickySprites, Scb1Address, Name</c>.</summary>
    ScreenGeneo,

    /// <summary>NeoBubbleMan <c>tools/vram_dump.lua</c>: <c>Name, PositionX, PositionY, ShrinkingH, ShrinkingV, Sticky, StickySprites, Tiles</c>.</summary>
    VramDump,
}

/// <summary>
/// What the v1 importer remembers about the original file so that the v1 exporter can rewrite it faithfully
/// (README D10: a v1 document is saved back as v1). Attached to <see cref="NeoProject.LegacyState"/>; never saved in v2.
/// Only the variant flags are public; the per-object and per-color details are internal to the importer/exporter.
/// </summary>
public sealed class LegacyProjectState
{
    /// <summary>State used when exporting a project that was not imported from v1: old tool variant, zlib, <c>Scb1Address</c> written.</summary>
    public static LegacyProjectState Default { get; } = new();

    /// <summary>True for a zlib file (old tool), false for raw JSON (<c>vram_dump.lua</c>).</summary>
    public bool Compressed { get; init; } = true;

    /// <summary>Encoding of the RGB triplets (legacy-ngp-format.md §3, §3bis).</summary>
    public LegacyColorEncoding ColorEncoding { get; init; } = LegacyColorEncoding.ScreenGeneo;

    /// <summary>Property order of the sprites.</summary>
    public LegacyJsonLayout Layout { get; init; } = LegacyJsonLayout.ScreenGeneo;

    /// <summary>Whether the sprites carry <c>Scb1Address</c> (absent in <c>vram_dump.lua</c> files).</summary>
    public bool HasScb1Address { get; init; } = true;

    /// <summary>Id of the scene built by the import (the scene exported by default).</summary>
    public Guid? SceneId { get; init; }

    /// <summary>Original triplet of the colors whose triplet is not the canonical image of their word (old tool default palette…).</summary>
    internal Dictionary<ushort, LegacyRgb> ColorOverrides { get; } = [];

    /// <summary>Per-object details (by <see cref="SpriteObject.Id"/>) that the v2 model does not hold.</summary>
    internal Dictionary<Guid, LegacyChainState> Chains { get; } = [];

    /// <summary>Snapshot of a fix layer whose v1 shape was not 16 palettes / 1200 items, or null.</summary>
    internal LegacyFixState? Fix { get; set; }
}

/// <summary>v1 values of a sprite chain that the v2 model drops (ignored by the hardware, kept for a faithful rewrite).</summary>
internal sealed class LegacyChainState
{
    /// <summary><see cref="SpriteSource.Sprite"/> as imported; the original <c>Scb1Address</c> values apply while it is unchanged.</summary>
    public int? OriginalSourceSprite { get; init; }

    /// <summary>Vertical shrink of the main sprite as imported.</summary>
    public long OriginalShrinkV { get; init; }

    /// <summary><c>Scb1Address</c> of the main sprite (null when absent).</summary>
    public long? MainScb1Address { get; init; }

    /// <summary><c>Sticky</c> flag of the main sprite (normally false).</summary>
    public bool MainSticky { get; init; }

    /// <summary>The sticky columns, in order.</summary>
    public List<LegacyColumnState> StickyColumns { get; } = [];
}

/// <summary>v1 values of a sticky column; <paramref name="NestedStickySprites"/> is the raw JSON array of its nested sticky sprites, if any.</summary>
internal sealed record LegacyColumnState(long PositionX, long PositionY, long ShrinkingV, bool Sticky, long? Scb1Address, string? Name, byte[]? NestedStickySprites = null);

/// <summary>Fix layer of a file whose <c>FixPalettes</c>/<c>FixLayerItems</c> did not have the standard size.</summary>
internal sealed class LegacyFixState
{
    /// <summary>Number of <c>FixLayerItems</c> (null when the member was null or absent).</summary>
    public int? ItemCount { get; init; }

    /// <summary>Number of <c>FixPalettes</c> (null when the member was null or absent).</summary>
    public int? PaletteCount { get; init; }

    /// <summary>Cells right after the import.</summary>
    public required ushort[] Cells { get; init; }

    /// <summary>Colors of the 16 slots right after the import.</summary>
    public required Palette[] SlotPalettes { get; init; }

    /// <summary>Fix source right after the import.</summary>
    public FixSource Source { get; init; }
}
