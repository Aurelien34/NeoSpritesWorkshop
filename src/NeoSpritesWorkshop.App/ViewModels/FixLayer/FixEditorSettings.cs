using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>
/// Character → tile table of the text tool: an ASCII preset (<c>tile = Offset + code × Step</c>, the old tool's
/// "H offset" being <see cref="Step"/>) plus explicit <see cref="Overrides"/>, which win. A space writes the fill tile
/// when <see cref="SpaceIsFill"/> and no override maps it.
/// </summary>
public sealed record FixTextMapping(int Offset, int Step, bool SpaceIsFill, IReadOnlyDictionary<char, int> Overrides)
{
    /// <summary>Default table: <c>tile = code</c> (fonts laid out in ASCII order from tile 0), space = fill tile.</summary>
    public static FixTextMapping Default { get; } = new(0, 1, true, new Dictionary<char, int>());

    /// <summary>Tile written for <paramref name="c"/>, or false when the character maps outside the 12-bit tile range.</summary>
    public bool TryMap(char c, int fillTile, out int tile)
    {
        if (Overrides.TryGetValue(c, out tile))
        {
            return true;
        }

        if (c == ' ' && SpaceIsFill)
        {
            tile = fillTile;
            return true;
        }

        tile = Offset + (c * Step);
        return tile is >= 0 and <= 0xFFF;
    }

    /// <summary>Offset that maps <paramref name="c"/> to <paramref name="tile"/> with the current step (old tool: picked tile = 'A').</summary>
    public int OffsetFor(char c, int tile) => tile - (c * Step);

    /// <summary>Overrides as text, one <c>A=$141</c> per line, in character order.</summary>
    public string FormatOverrides()
    {
        var text = new StringBuilder();
        foreach (var (c, tile) in Overrides.OrderBy(p => p.Key))
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(c).Append("=$").Append(tile.ToString("X3", CultureInfo.InvariantCulture));
        }

        return text.ToString();
    }

    /// <summary>
    /// Parses overrides written as <see cref="FormatOverrides"/> (blank lines ignored; the character is the first one of
    /// the line, so <c>==$010</c> maps '='). Returns false with the 1-based number of the first invalid line.
    /// </summary>
    public static bool TryParseOverrides(string? text, out Dictionary<char, int> overrides, out int badLine)
    {
        overrides = [];
        badLine = 0;
        var lines = (text ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Trim().Length == 0)
            {
                continue;
            }

            if (line.Length < 3 || line[1] != '=' || !FixHex.TryParseTile(line[2..], out var tile))
            {
                badLine = i + 1;
                return false;
            }

            overrides[line[0]] = tile;
        }

        return true;
    }

    public bool Equals(FixTextMapping? other) =>
        other is not null && Offset == other.Offset && Step == other.Step && SpaceIsFill == other.SpaceIsFill
        && Overrides.Count == other.Overrides.Count
        && Overrides.All(p => other.Overrides.TryGetValue(p.Key, out var t) && t == p.Value);

    public override int GetHashCode() => HashCode.Combine(Offset, Step, SpaceIsFill, Overrides.Count);
}

/// <summary>Hexadecimal tile numbers as typed by the user: <c>$141</c>, <c>0x141</c> or <c>141</c>.</summary>
public static class FixHex
{
    public static bool TryParseTile(string? text, out int tile)
    {
        tile = 0;
        var s = (text ?? string.Empty).Trim();
        if (s.StartsWith('$'))
        {
            s = s[1..];
        }
        else if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            s = s[2..];
        }

        return s.Length is > 0 and <= 3
            && int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out tile)
            && tile is >= 0 and <= 0xFFF;
    }

    /// <summary>Signed variant for offsets (<c>-$20</c>), within ±$FFF.</summary>
    public static bool TryParseOffset(string? text, out int offset)
    {
        var s = (text ?? string.Empty).Trim();
        var negative = s.StartsWith('-');
        if (TryParseTile(negative ? s[1..] : s, out offset))
        {
            offset = negative ? -offset : offset;
            return true;
        }

        return false;
    }

    public static string Format(int tile) => "$" + tile.ToString("X3", CultureInfo.InvariantCulture);

    public static string FormatOffset(int offset) => offset < 0 ? "-" + Format(-offset) : Format(offset);
}

/// <summary>
/// Settings of the fix layer editor saved in the project, in <see cref="NeoProject.EditorState"/> under <c>fixEditor</c>
/// (ignored by the CLI, not written in v1 files): the fill tile and the text table.
/// <see cref="FillTile"/> null = the tile of cell (0, 2), which is also what the ASM export treats as the filler
/// (<c>asm-output.md</c> §3).
/// </summary>
public sealed record FixEditorSettings(int? FillTile, FixTextMapping Text)
{
    public const string Section = "fixEditor";

    public static FixEditorSettings Default { get; } = new(null, FixTextMapping.Default);

    /// <summary>The fill tile: <see cref="FillTile"/>, or the tile of cell (0, 2) of the layer.</summary>
    public int ResolveFillTile(FixLayerModel fix) => FillTile ?? ExportFillTile(fix);

    /// <summary>Tile the ASM export treats as the filler of empty rows: the tile of cell (0, 2).</summary>
    public static int ExportFillTile(FixLayerModel fix) => FixLayerModel.TileOf(fix[0, 2]);

    public static FixEditorSettings Read(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.EditorState is not { ValueKind: JsonValueKind.Object } state
            || !state.TryGetProperty(Section, out var section) || section.ValueKind != JsonValueKind.Object)
        {
            return Default;
        }

        int? fill = section.TryGetProperty("fillTile", out var f) && TryInt(f, out var fv) && fv is >= 0 and <= 0xFFF ? fv : null;
        var text = FixTextMapping.Default;
        if (section.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.Object)
        {
            var offset = t.TryGetProperty("offset", out var o) && TryInt(o, out var ov) && Math.Abs(ov) <= 0xFFF ? ov : 0;
            var step = t.TryGetProperty("step", out var s) && TryInt(s, out var sv) && sv is >= 1 and <= 64 ? sv : 1;
            var space = !t.TryGetProperty("spaceIsFill", out var sp) || sp.ValueKind != JsonValueKind.False;
            var map = new Dictionary<char, int>();
            if (t.TryGetProperty("map", out var m) && m.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in m.EnumerateObject())
                {
                    if (p.Name.Length == 1 && TryInt(p.Value, out var tile) && tile is >= 0 and <= 0xFFF)
                    {
                        map[p.Name[0]] = tile;
                    }
                }
            }

            text = new FixTextMapping(offset, step, space, map);
        }

        return new FixEditorSettings(fill, text);
    }

    private static bool TryInt(JsonElement e, out int value)
    {
        value = 0;
        return e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out value);
    }

    /// <summary>Writes the settings in the project's editor state (no notification); the other sections are kept.</summary>
    public void Apply(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        JsonObject root = project.EditorState is { ValueKind: JsonValueKind.Object } c && JsonNode.Parse(c.GetRawText()) is JsonObject existing
            ? existing
            : [];
        if (this == Default)
        {
            root.Remove(Section);
        }
        else
        {
            var section = new JsonObject();
            if (FillTile is { } fill)
            {
                section["fillTile"] = fill;
            }

            if (Text != FixTextMapping.Default)
            {
                var map = new JsonObject();
                foreach (var (ch, tile) in Text.Overrides.OrderBy(p => p.Key))
                {
                    map[ch.ToString()] = tile;
                }

                section["text"] = new JsonObject
                {
                    ["offset"] = Text.Offset,
                    ["step"] = Text.Step,
                    ["spaceIsFill"] = Text.SpaceIsFill,
                    ["map"] = map,
                };
            }

            root[Section] = section;
        }

        project.EditorState = root.Count == 0 ? null : JsonSerializer.SerializeToElement(root);
    }
}

/// <summary>
/// Changes the fix editor settings as one undoable step. Consecutive changes of the same text field (<paramref name="mergeField"/>
/// not null) merge, so typing in a field is one step.
/// </summary>
public sealed class SetFixEditorSettingsCommand(NeoProject project, FixEditorSettings after, string? mergeField = null) : IDocumentCommand
{
    private readonly JsonElement? _stateBefore = project.EditorState;
    private FixEditorSettings _after = after;

    public string Description => "Change fix editor settings";

    public FixEditorSettings After => _after;

    public void Do(NeoProject project)
    {
        _after.Apply(project);
        project.NotifyChanged(DocumentChangeScope.FixLayer, _after);
    }

    public void Undo(NeoProject project)
    {
        project.EditorState = _stateBefore;
        project.NotifyChanged(DocumentChangeScope.FixLayer, FixEditorSettings.Read(project));
    }

    public bool TryMerge(IDocumentCommand next)
    {
        if (mergeField is null || next is not SetFixEditorSettingsCommand other || other.MergeField != mergeField)
        {
            return false;
        }

        _after = other._after;
        return true;
    }

    private string? MergeField => mergeField;
}

/// <summary>Changes the tile source of the fix layer (game S-ROM or BIOS SFIX).</summary>
public sealed class SetFixSourceCommand(FixSource source) : IDocumentCommand
{
    private FixSource _before;

    public string Description => "Change fix tile source";

    public void Do(NeoProject project)
    {
        _before = project.Fix.Source;
        project.Fix.Source = source;
    }

    public void Undo(NeoProject project) => project.Fix.Source = _before;

    public bool TryMerge(IDocumentCommand next) => false;
}
