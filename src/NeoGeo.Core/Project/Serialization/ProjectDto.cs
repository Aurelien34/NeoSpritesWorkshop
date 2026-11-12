using System.Text.Json;
using System.Text.Json.Serialization;

namespace NeoGeo.Core.Project.Serialization;

// File shape of project-format-v2.md §2. Declaration order = property order in the file.
#pragma warning disable CA1812 // instantiated by System.Text.Json

internal sealed class ProjectDto
{
    public string? Format { get; set; }

    public int Version { get; set; }

    public string? Game { get; set; }

    public List<PaletteDto>? Palettes { get; set; }

    public FixLayerDto? FixLayer { get; set; }

    public List<SceneDto>? Scenes { get; set; }

    public ExportDto? Export { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Editor { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }
}

internal sealed class PaletteDto
{
    public int Id { get; set; }

    public string? Name { get; set; }

    public List<string>? Colors { get; set; }
}

internal sealed class FixLayerDto
{
    public string? Source { get; set; }

    public List<int>? Palettes { get; set; }

    public int Columns { get; set; }

    public int Rows { get; set; }

    public List<string>? Cells { get; set; }
}

internal sealed class SceneDto
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    public AutoAnimationDto? AutoAnimation { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Backdrop { get; set; }

    public List<ObjectDto>? Objects { get; set; }
}

internal sealed class AutoAnimationDto
{
    public int Speed { get; set; } = 8;

    public bool Enabled { get; set; } = true;
}

internal sealed class ObjectDto
{
    public string? Id { get; set; }

    public string? Name { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int ShrinkV { get; set; } = 255;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Size { get; set; }

    public bool Hidden { get; set; }

    public bool Locked { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SourceDto? Source { get; set; }

    public List<ColumnDto>? Columns { get; set; }
}

internal sealed class SourceDto
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Capture { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Sprite { get; set; }
}

internal sealed class ColumnDto
{
    public int ShrinkH { get; set; } = 15;

    public List<TileDto>? Tiles { get; set; }
}

internal sealed class TileDto
{
    public uint Tile { get; set; }

    public int Palette { get; set; }

    public bool FlipH { get; set; }

    public bool FlipV { get; set; }

    public string? Anim { get; set; }
}

internal sealed class ExportDto
{
    public string? Prefix { get; set; }

    public int SpritePaletteBase { get; set; } = 16;

    public BlocksDto? Blocks { get; set; }

    public string? OutputPath { get; set; }
}

internal sealed class BlocksDto
{
    public bool FixPalettes { get; set; } = true;

    public bool FixMap { get; set; } = true;

    public bool SpritePalettes { get; set; } = true;

    public bool Scb1 { get; set; } = true;

    public bool Scb2 { get; set; } = true;

    public bool Scb3 { get; set; } = true;

    public bool Scb4 { get; set; } = true;
}

#pragma warning restore CA1812

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(ProjectDto))]
internal sealed partial class ProjectJsonContext : JsonSerializerContext;
