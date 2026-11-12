using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project;

/// <summary>A scene: an ordered list of sprite objects (order = emission and display priority order at export).</summary>
public sealed class Scene
{
    /// <summary>Stable identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Scene name (export label base).</summary>
    public string Name { get; set; } = "scene";

    /// <summary>Auto-animation timer speed (frames per step, 0–255).</summary>
    public int AutoAnimSpeed { get; set; } = 8;

    /// <summary>Whether auto-animation is enabled.</summary>
    public bool AutoAnimEnabled { get; set; } = true;

    /// <summary>Optional backdrop color.</summary>
    public NeoColor? Backdrop { get; set; }

    /// <summary>Objects, in emission order.</summary>
    public List<SpriteObject> Objects { get; } = [];
}

/// <summary>Where an object comes from.</summary>
/// <param name="Capture">Optional capture reference (reserved, free text).</param>
/// <param name="Sprite">Index of the original hardware sprite (legacy <c>Scb1Address / 64</c>).</param>
public sealed record SpriteSource(string? Capture, int? Sprite);

/// <summary>A sticky sprite chain: column 0 is the main sprite, the next columns are sticky sprites.</summary>
public sealed class SpriteObject
{
    /// <summary>Stable identifier.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Optional name (null: generated at export from the object index).</summary>
    public string? Name { get; set; }

    /// <summary>X position, SCB4 convention (0–511).</summary>
    public int X { get; set; }

    /// <summary>Y position, legacy convention: 496 − SCB3 Y field.</summary>
    public int Y { get; set; }

    /// <summary>Vertical shrink (255 = full size), shared by the chain.</summary>
    public byte ShrinkV { get; set; } = 255;

    /// <summary>
    /// Hardware height (SCB3 size field, in tiles, 1–32), distinct from the number of tiles of the columns (decision
    /// D11): with a vertical shrink below 255 the hardware reads tiles beyond the size, which the columns keep.
    /// Null (default): the number of tiles of column 0 (each column writes its own tile count at export, as before).
    /// </summary>
    public int? Size { get; set; }

    /// <summary>Hardware height actually used: <see cref="Size"/>, or the number of tiles of column 0 (0 without column).</summary>
    public int EffectiveSize => Size ?? (Columns.Count > 0 ? Columns[0].Tiles.Count : 0);

    /// <summary>Hidden in the editor (still exported).</summary>
    public bool Hidden { get; set; }

    /// <summary>Locked in the editor.</summary>
    public bool Locked { get; set; }

    /// <summary>Optional origin (hardware sprite index), used by the v1 export and sorting tools.</summary>
    public SpriteSource? Source { get; set; }

    /// <summary>Columns (hardware sprites of the chain).</summary>
    public List<SpriteColumn> Columns { get; } = [];

    /// <summary>Deep copy (same id unless <paramref name="newId"/>).</summary>
    public SpriteObject Clone(bool newId = false)
    {
        var copy = new SpriteObject
        {
            Id = newId ? Guid.NewGuid() : Id,
            Name = Name,
            X = X,
            Y = Y,
            ShrinkV = ShrinkV,
            Size = Size,
            Hidden = Hidden,
            Locked = Locked,
            Source = Source,
        };
        foreach (var c in Columns)
        {
            copy.Columns.Add(c.Clone());
        }

        return copy;
    }
}

/// <summary>One hardware sprite of a chain: a vertical strip of tiles.</summary>
public sealed class SpriteColumn
{
    /// <summary>Horizontal shrink (15 = full width).</summary>
    public byte ShrinkH { get; set; } = 15;

    /// <summary>Tiles from top to bottom (1–32); may exceed the object's <see cref="SpriteObject.Size"/>.</summary>
    public List<SpriteTileRef> Tiles { get; } = [];

    /// <summary>Copy (tile refs are immutable).</summary>
    public SpriteColumn Clone()
    {
        var copy = new SpriteColumn { ShrinkH = ShrinkH };
        copy.Tiles.AddRange(Tiles);
        return copy;
    }
}

/// <summary>Tile auto-animation mode.</summary>
public enum AutoAnim
{
    /// <summary>No auto-animation.</summary>
    None,

    /// <summary>2-bit auto-animation (4 frames).</summary>
    TwoBit,

    /// <summary>3-bit auto-animation (8 frames).</summary>
    ThreeBit,
}

/// <summary>A tile of a column.</summary>
/// <param name="Tile">Tile number (20 bits).</param>
/// <param name="PaletteId">Palette id in <see cref="PaletteTable"/>.</param>
/// <param name="FlipH">Horizontal flip.</param>
/// <param name="FlipV">Vertical flip.</param>
/// <param name="Anim">Auto-animation mode.</param>
public sealed record SpriteTileRef(uint Tile, int PaletteId, bool FlipH = false, bool FlipV = false, AutoAnim Anim = AutoAnim.None);
