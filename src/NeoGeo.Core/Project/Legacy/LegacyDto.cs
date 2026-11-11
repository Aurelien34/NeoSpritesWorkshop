using System.Text.Json;
using System.Text.Json.Serialization;

namespace NeoGeo.Core.Project.Legacy;

// DTOs mirroring the legacy v1 JSON (legacy-ngp-format.md §2): PascalCase names, numeric AutoAnim.
// Everything is nullable so that missing or null members are tolerated; ranges are checked by the importer.
#pragma warning disable CA1812 // Instantiated by System.Text.Json.

internal sealed class LegacyProjectDto
{
    public string? GameCode { get; set; }

    public List<LegacySpriteDto?>? Sprites { get; set; }

    public List<LegacyPaletteDto?>? FixPalettes { get; set; }

    public List<LegacyFixItemDto?>? FixLayerItems { get; set; }
}

internal sealed class LegacySpriteDto
{
    public List<LegacyTileDto?>? Tiles { get; set; }

    public long? ShrinkingH { get; set; }

    public long? ShrinkingV { get; set; }

    public bool? Sticky { get; set; }

    public long? PositionX { get; set; }

    public long? PositionY { get; set; }

    public List<LegacySpriteDto?>? StickySprites { get; set; }

    public long? Scb1Address { get; set; }

    public string? Name { get; set; }
}

internal sealed class LegacyTileDto
{
    public long? TileNumber { get; set; }

    public bool? FlipH { get; set; }

    public bool? FlipV { get; set; }

    public long? AutoAnim { get; set; }

    public LegacyPaletteDto? Palette { get; set; }
}

internal sealed class LegacyPaletteDto
{
    public List<LegacyColorDto?>? Colors { get; set; }
}

internal sealed class LegacyColorDto
{
    public long R { get; set; }

    public long G { get; set; }

    public long B { get; set; }
}

internal sealed class LegacyFixItemDto
{
    public long TileNumber { get; set; }

    public long PaletteNumber { get; set; }
}

#pragma warning restore CA1812

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(LegacyProjectDto))]
internal sealed partial class LegacyJsonContext : JsonSerializerContext;
