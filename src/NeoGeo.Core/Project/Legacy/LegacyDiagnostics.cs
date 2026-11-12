using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project.Legacy;

/// <summary>
/// Diagnostic codes of the v1 import (<c>NSL1xx</c>) and export (<c>NSL2xx</c>), see <c>legacy-ngp-format.md</c> §6.
/// </summary>
public static class LegacyDiagnostics
{
    /// <summary>Info: detected v1 variant (compression, color encoding, layout).</summary>
    public const string Variant = "NSL100";

    /// <summary>Warning: colors that match neither color encoding exactly.</summary>
    public const string InconsistentColors = "NSL101";

    /// <summary>Warning: dark bit copies disagree, majority vote used.</summary>
    public const string DarkBitVote = "NSL102";

    /// <summary>Info: colors of the old tool's default palette (0/85/170/255) approximated.</summary>
    public const string DefaultPaletteApproximated = "NSL103";

    /// <summary>Warning: different RGB triplets give the same NeoGeo word (v1 rewrite not exact for them).</summary>
    public const string ColorCollision = "NSL104";

    /// <summary>Warning: palette missing or without 16 colors (padded with black or truncated).</summary>
    public const string BadPalette = "NSL105";

    /// <summary>Warning: a numeric value is out of range and was clamped or masked.</summary>
    public const string OutOfRange = "NSL106";

    /// <summary>Warning: a sticky column has a different tile count from the main sprite (tiles kept).</summary>
    public const string StickyHeight = "NSL110";

    /// <summary>Info: a sticky column has its own vertical shrink (ignored by the hardware, kept for the v1 rewrite).</summary>
    public const string StickyShrinkV = "NSL111";

    /// <summary>Warning: unexpected sticky structure (main sprite flagged sticky, nested sticky columns flattened).</summary>
    public const string StickyStructure = "NSL112";

    /// <summary>Warning: unknown <c>AutoAnim</c> value, read as none.</summary>
    public const string UnknownAutoAnim = "NSL113";

    /// <summary>Warning: sprite without tiles.</summary>
    public const string EmptyColumn = "NSL114";

    /// <summary>Warning: null entry in a list, skipped.</summary>
    public const string NullEntry = "NSL115";

    /// <summary>Warning: empty fix layer (<c>FixLayerItems: []</c>), filled with tile $0FF palette 0 (§4.9).</summary>
    public const string EmptyFix = "NSL120";

    /// <summary>Warning: <c>FixLayerItems</c> does not have 1200 entries.</summary>
    public const string FixItemCount = "NSL121";

    /// <summary>Warning: <c>FixPalettes</c> does not have 16 entries.</summary>
    public const string FixPaletteCount = "NSL122";

    /// <summary>Warning: scenes other than the exported one are dropped.</summary>
    public const string ExtraScenes = "NSL200";

    /// <summary>Warning: palette names are dropped.</summary>
    public const string PaletteNames = "NSL201";

    /// <summary>Warning: scene auto-animation settings or backdrop are dropped.</summary>
    public const string SceneSettings = "NSL202";

    /// <summary>Info: editor flags of objects (hidden, locked) are dropped.</summary>
    public const string EditorFlags = "NSL203";

    /// <summary>Warning: the fix layer uses the BIOS SFIX, v1 has no such setting.</summary>
    public const string FixSourceBios = "NSL204";

    /// <summary>Warning: content of the fix rows 0–1 is dropped (v1 stores rows 2–31).</summary>
    public const string FixTopRows = "NSL205";

    /// <summary>Warning: export settings are dropped.</summary>
    public const string ExportSettings = "NSL206";

    /// <summary>Info: editor state or unknown top-level properties are dropped.</summary>
    public const string EditorState = "NSL207";

    /// <summary>Warning: palettes used neither by the exported scene nor by the fix layer are dropped.</summary>
    public const string UnusedPalettes = "NSL208";

    /// <summary>Warning: dark bit of colors lost (the file uses the scaled encoding of <c>vram_dump.lua</c>).</summary>
    public const string DarkBitLost = "NSL209";

    /// <summary>Error: a tile or fix slot references a missing palette id (written as black).</summary>
    public const string MissingPalette = "NSL210";

    /// <summary>Warning: object without columns, not exported.</summary>
    public const string EmptyObject = "NSL211";

    /// <summary>Info: capture references of objects are dropped.</summary>
    public const string CaptureReference = "NSL212";

    /// <summary>Warning: the project has no scene, no sprite is written.</summary>
    public const string NoScene = "NSL213";

    /// <summary>
    /// Warning: an object's hardware height (<see cref="SpriteObject.Size"/>) differs from its tile count; v1 has no
    /// size (the tile count is the size): only the first <c>size</c> tiles of each column are written (all of them when
    /// the size is larger).
    /// </summary>
    public const string HardwareHeight = "NSL214";

    internal static ProjectDiagnostic Info(string code, string message, string? location = null) =>
        new(DiagnosticSeverity.Info, code, message, location);

    internal static ProjectDiagnostic Warning(string code, string message, string? location = null) =>
        new(DiagnosticSeverity.Warning, code, message, location);

    internal static ProjectDiagnostic Error(string code, string message, string? location = null) =>
        new(DiagnosticSeverity.Error, code, message, location);
}

/// <summary>Color helpers shared by the importer and the exporter.</summary>
internal static class LegacyColors
{
    /// <summary>The triplet the given encoding writes for a word (the inverse of <see cref="NeoColor.FromLegacyRgb(LegacyRgb, LegacyColorEncoding, out bool)"/>).</summary>
    public static LegacyRgb Encode(NeoColor color, LegacyColorEncoding encoding) => encoding switch
    {
        LegacyColorEncoding.ScreenGeneo => color.ToLegacyRgb(),
        LegacyColorEncoding.Scaled => new LegacyRgb(Scale(color.R5), Scale(color.G5), Scale(color.B5)),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Unknown legacy color encoding."),
    };

    /// <summary>True for the levels of the old tool's hard-coded default palette.</summary>
    public static bool IsDefaultPaletteColor(LegacyRgb c) => IsLevel(c.R) && IsLevel(c.G) && IsLevel(c.B);

    /// <summary><c>vram_dump.lua</c> scaling: <c>c5 * 255 // 31</c>.</summary>
    private static byte Scale(int c5) => (byte)(c5 * 255 / 31);

    private static bool IsLevel(byte c) => c is 0 or 85 or 170 or 255;
}
