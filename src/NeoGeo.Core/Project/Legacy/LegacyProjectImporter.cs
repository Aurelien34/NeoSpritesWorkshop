using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project.Legacy;

/// <summary>
/// Converts a legacy v1 <c>.ngp</c> (old tool or NeoBubbleMan <c>vram_dump.lua</c>) into the v2 model, following
/// <c>legacy-ngp-format.md</c> §4. What v2 cannot hold (sticky column positions, original triplets of approximated
/// colors, file variant…) is kept in a <see cref="LegacyProjectState"/> attached to <see cref="NeoProject.LegacyState"/>,
/// so that <see cref="LegacyProjectExporter"/> can rewrite the file faithfully.
/// </summary>
public sealed partial class LegacyProjectImporter : ILegacyImporter
{
    /// <inheritdoc/>
    public NeoProject Import(ReadOnlyMemory<byte> utf8Json, LegacyImportContext context, ICollection<ProjectDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(diagnostics);
        LegacyProjectDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize(utf8Json.Span, LegacyJsonContext.Default.LegacyProjectDto);
        }
        catch (JsonException ex)
        {
            throw new ProjectFormatException($"{FileName(context.SourcePath)}: invalid v1 project ({ex.Message})", ex);
        }

        if (dto is null)
        {
            throw new ProjectFormatException($"{FileName(context.SourcePath)}: invalid v1 project (null JSON root).");
        }

        var layout = DetectLayout(utf8Json.Span) ?? (context.WasCompressed ? LegacyJsonLayout.ScreenGeneo : LegacyJsonLayout.VramDump);
        return new Builder(dto, context, layout, diagnostics).Build();
    }

    /// <summary>
    /// Reads a whole v1 file (zlib or raw JSON, optional UTF-8 BOM) and imports it.
    /// <see cref="ProjectSerializer.Load(string)"/> does the same for any format; this entry point is for v1-only callers.
    /// </summary>
    /// <param name="input">The file content.</param>
    /// <param name="sourcePath">Original path (scene name, messages), or null.</param>
    /// <exception cref="ProjectFormatException">Corrupt zlib stream or invalid JSON.</exception>
    public ProjectLoadResult Import(Stream input, string? sourcePath = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        var content = buffer.ToArray();
        var compressed = content.Length > 0 && content[0] == 0x78;
        byte[] json;
        if (compressed)
        {
            try
            {
                using var z = new ZLibStream(new MemoryStream(content), CompressionMode.Decompress);
                using var output = new MemoryStream();
                z.CopyTo(output);
                json = output.ToArray();
            }
            catch (InvalidDataException ex)
            {
                throw new ProjectFormatException($"{FileName(sourcePath)}: corrupt zlib stream.", ex);
            }
        }
        else
        {
            json = content;
        }

        var start = json.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
        var diagnostics = new List<ProjectDiagnostic>();
        var project = Import(json.AsMemory(start), new LegacyImportContext(sourcePath, compressed), diagnostics);
        project.FilePath = sourcePath;
        return new ProjectLoadResult(project, diagnostics);
    }

    internal static string FileName(string? path) => path is null ? "project" : Path.GetFileName(path);

    /// <summary>Sprite property order, from the first property of the first sprite; null when there is no sprite.</summary>
    private static LegacyJsonLayout? DetectLayout(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            {
                return null;
            }

            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (!reader.ValueTextEquals("Sprites"u8))
                {
                    reader.Skip();
                    continue;
                }

                if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray
                    || !reader.Read() || reader.TokenType != JsonTokenType.StartObject
                    || !reader.Read() || reader.TokenType != JsonTokenType.PropertyName)
                {
                    return null;
                }

                return reader.ValueTextEquals("Tiles"u8) ? LegacyJsonLayout.ScreenGeneo
                    : reader.ValueTextEquals("Name"u8) ? LegacyJsonLayout.VramDump
                    : null;
            }
        }
        catch (JsonException)
        {
            // Already parsed successfully by the deserializer; be defensive anyway.
        }

        return null;
    }

    [GeneratedRegex(@"^S(\d{1,3})_p\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex VramDumpName();

    private sealed class Builder
    {
        private readonly LegacyProjectDto _dto;
        private readonly LegacyImportContext _context;
        private readonly LegacyJsonLayout _layout;
        private readonly ICollection<ProjectDiagnostic> _diagnostics;
        private readonly NeoProject _project;
        private readonly Dictionary<Palette, int> _paletteIds = [];
        private readonly Dictionary<ushort, LegacyRgb> _firstTripletOfWord = [];
        private readonly HashSet<LegacyRgb> _seenTriplets = [];
        private readonly Dictionary<ushort, LegacyRgb> _overrides = [];
        private LegacyColorEncoding _encoding;
        private int _votedColors;
        private int _inexactColors;
        private int _defaultColors;
        private int _collisions;
        private int _badPalettes;
        private string? _firstBadPalette;
        private int _outOfRange;
        private string? _firstOutOfRange;

        public Builder(LegacyProjectDto dto, LegacyImportContext context, LegacyJsonLayout layout, ICollection<ProjectDiagnostic> diagnostics)
        {
            _dto = dto;
            _context = context;
            _layout = layout;
            _diagnostics = diagnostics;
            _project = new NeoProject(dto.GameCode ?? string.Empty);
        }

        public NeoProject Build()
        {
            var sprites = new List<(int Index, LegacySpriteDto Dto)>();
            if (_dto.Sprites is not null)
            {
                for (var i = 0; i < _dto.Sprites.Count; i++)
                {
                    if (_dto.Sprites[i] is { } s)
                    {
                        sprites.Add((i, s));
                    }
                    else
                    {
                        Add(LegacyDiagnostics.Warning(LegacyDiagnostics.NullEntry, "Null sprite skipped.", $"sprite {i}"));
                    }
                }
            }

            var stickyLists = sprites.Select(s => StickyColumns(s.Dto, s.Index)).ToList();
            _encoding = DetectEncoding(sprites, stickyLists, out var consistent);
            var hasScb1 = sprites.Count == 0
                ? _layout == LegacyJsonLayout.ScreenGeneo
                : sprites.Any(s => s.Dto.Scb1Address is not null) || stickyLists.Any(l => l.Any(c => c.Scb1Address is not null));

            var scene = new Scene { Name = SceneName(_context.SourcePath) };
            var state = new LegacyProjectState
            {
                Compressed = _context.WasCompressed,
                ColorEncoding = _encoding,
                Layout = _layout,
                HasScb1Address = hasScb1,
                SceneId = scene.Id,
            };

            // Palette ids follow the old SpriteManager.GetUniquePalettes order (§4.2): the tiles of every main sprite
            // first, then the tiles of every sticky column. Objects and their first column are built in that first pass.
            var objects = new List<SpriteObject>(sprites.Count);
            foreach (var (index, s) in sprites)
            {
                objects.Add(BuildObject(s, index));
            }

            for (var n = 0; n < sprites.Count; n++)
            {
                var (index, main) = sprites[n];
                var obj = objects[n];
                var chain = new LegacyChainState
                {
                    OriginalSourceSprite = obj.Source?.Sprite,
                    OriginalShrinkV = main.ShrinkingV ?? 255,
                    MainScb1Address = main.Scb1Address,
                    MainSticky = main.Sticky ?? false,
                };
                if (chain.MainSticky)
                {
                    Add(LegacyDiagnostics.Warning(LegacyDiagnostics.StickyStructure, "Main sprite flagged sticky; read as the head of its chain.", $"sprite {index}"));
                }

                var stickies = stickyLists[n];
                for (var k = 0; k < stickies.Count; k++)
                {
                    var sticky = stickies[k];
                    var location = $"sprite {index} / sticky {k}";
                    obj.Columns.Add(BuildColumn(sticky, location));
                    var mainCount = main.Tiles?.Count ?? 0;
                    var count = sticky.Tiles?.Count ?? 0;
                    if (count != mainCount)
                    {
                        Add(LegacyDiagnostics.Warning(LegacyDiagnostics.StickyHeight, $"Sticky column has {count} tiles, main sprite {mainCount}; tiles kept (the hardware uses the main sprite's height).", location));
                    }

                    var shrinkV = sticky.ShrinkingV ?? 255;
                    if (shrinkV != chain.OriginalShrinkV)
                    {
                        Add(LegacyDiagnostics.Info(LegacyDiagnostics.StickyShrinkV, $"Sticky column has ShrinkingV {shrinkV}, chain {chain.OriginalShrinkV}; ignored by the hardware, kept for the v1 rewrite.", location));
                    }

                    var nested = sticky.StickySprites is { Count: > 0 } list
                        ? JsonSerializer.SerializeToUtf8Bytes(list, list.GetType(), LegacyJsonContext.Default)
                        : null;
                    chain.StickyColumns.Add(new LegacyColumnState(
                        sticky.PositionX ?? 0, sticky.PositionY ?? 0, shrinkV, sticky.Sticky ?? true, sticky.Scb1Address, sticky.Name, nested));
                }

                scene.Objects.Add(obj);
                state.Chains[obj.Id] = chain;
            }

            BuildFix(state);
            _project.Scenes.Add(scene);
            foreach (var (word, rgb) in _overrides)
            {
                state.ColorOverrides[word] = rgb;
            }

            _project.LegacyState = state;
            _project.FileFormat = ProjectFileFormat.V1;
            ReportSummary(state, consistent);
            return _project;
        }

        private static string SceneName(string? path)
        {
            var name = path is null ? null : Path.GetFileNameWithoutExtension(path);
            return string.IsNullOrEmpty(name) ? "scene" : name;
        }

        private List<LegacySpriteDto> StickyColumns(LegacySpriteDto main, int index)
        {
            var result = new List<LegacySpriteDto>();
            if (main.StickySprites is null)
            {
                return result;
            }

            for (var k = 0; k < main.StickySprites.Count; k++)
            {
                if (main.StickySprites[k] is not { } sticky)
                {
                    Add(LegacyDiagnostics.Warning(LegacyDiagnostics.NullEntry, "Null sticky sprite skipped.", $"sprite {index} / sticky {k}"));
                    continue;
                }

                result.Add(sticky);
                if (sticky.StickySprites is { Count: > 0 } nested)
                {
                    // Seen in back_samsho.ngp: copies of the next sticky columns. The old CodeGen and the NeoBubbleMan
                    // scripts only read one level, so they are not columns; they are kept verbatim for the v1 rewrite.
                    Add(LegacyDiagnostics.Warning(LegacyDiagnostics.StickyStructure, $"Sticky sprite with {nested.Count} nested sticky sprites; ignored like the old CodeGen does (kept for the v1 rewrite).", $"sprite {index} / sticky {k}"));
                }
            }

            return result;
        }

        private LegacyColorEncoding DetectEncoding(List<(int Index, LegacySpriteDto Dto)> sprites, List<List<LegacySpriteDto>> stickyLists, out bool consistent)
        {
            var colors = new List<LegacyRgb>();
            foreach (var (_, s) in sprites)
            {
                CollectColors(s, colors);
            }

            foreach (var list in stickyLists)
            {
                foreach (var s in list)
                {
                    CollectColors(s, colors);
                }
            }

            foreach (var p in _dto.FixPalettes ?? [])
            {
                CollectColors(p, colors);
            }

            var span = CollectionsMarshal.AsSpan(colors);
            var encoding = NeoColor.DetectLegacyEncoding(span, out consistent);
            if (encoding == LegacyColorEncoding.Scaled && !consistent && AllLowBitsClear(span))
            {
                // Not a scaled file (some colors are not scaled levels) and every component has the ScreenGeneo
                // layout: only dark bit copies disagree, which §4.1 resolves by majority vote.
                encoding = LegacyColorEncoding.ScreenGeneo;
                consistent = true;
            }

            return encoding;

            static bool AllLowBitsClear(ReadOnlySpan<LegacyRgb> colors)
            {
                foreach (var c in colors)
                {
                    if (((c.R | c.G | c.B) & 3) != 0 && !LegacyColors.IsDefaultPaletteColor(c))
                    {
                        return false;
                    }
                }

                return true;
            }

            static void CollectColors(object? source, List<LegacyRgb> colors)
            {
                switch (source)
                {
                    case LegacySpriteDto sprite:
                        foreach (var t in sprite.Tiles ?? [])
                        {
                            CollectColors(t?.Palette, colors);
                        }

                        break;
                    case LegacyPaletteDto palette:
                        foreach (var c in palette.Colors ?? [])
                        {
                            if (c is not null)
                            {
                                colors.Add(new LegacyRgb(ClampByte(c.R), ClampByte(c.G), ClampByte(c.B)));
                            }
                        }

                        break;
                }
            }
        }

        private SpriteObject BuildObject(LegacySpriteDto s, int index)
        {
            var location = $"sprite {index}";
            var obj = new SpriteObject
            {
                Name = s.Name,
                X = ToInt(s.PositionX ?? 0, location),
                Y = ToInt(s.PositionY ?? 0, location),
                ShrinkV = ToByte(s.ShrinkingV ?? 255, location),
            };
            if (s.Scb1Address is { } address)
            {
                if (address >= 0 && address / 64 <= int.MaxValue)
                {
                    obj.Source = new SpriteSource(null, (int)(address / 64));
                }
            }
            else if (s.Name is { } name && VramDumpName().Match(name) is { Success: true } m)
            {
                obj.Source = new SpriteSource(null, int.Parse(m.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
            }

            obj.Columns.Add(BuildColumn(s, location));
            return obj;
        }

        private SpriteColumn BuildColumn(LegacySpriteDto s, string location)
        {
            var column = new SpriteColumn { ShrinkH = ToByte(s.ShrinkingH ?? 15, location) };
            var tiles = s.Tiles ?? [];
            if (tiles.Count == 0)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.EmptyColumn, "Sprite without tiles.", location));
            }

            for (var t = 0; t < tiles.Count; t++)
            {
                var tileLocation = $"{location} / tile {t}";
                if (tiles[t] is not { } tile)
                {
                    Add(LegacyDiagnostics.Warning(LegacyDiagnostics.NullEntry, "Null tile skipped.", tileLocation));
                    continue;
                }

                var anim = tile.AutoAnim switch
                {
                    null or 0 => AutoAnim.None,
                    1 => AutoAnim.TwoBit,
                    2 => AutoAnim.ThreeBit,
                    _ => UnknownAnim(tile.AutoAnim.Value, tileLocation),
                };
                var number = tile.TileNumber ?? 0;
                if (number is < 0 or > uint.MaxValue)
                {
                    CountOutOfRange(tileLocation);
                    number = Math.Clamp(number, 0, uint.MaxValue);
                }

                var paletteId = PaletteId(ConvertPalette(tile.Palette, tileLocation));
                column.Tiles.Add(new SpriteTileRef((uint)number, paletteId, tile.FlipH ?? false, tile.FlipV ?? false, anim));
            }

            return column;
        }

        private AutoAnim UnknownAnim(long value, string location)
        {
            Add(LegacyDiagnostics.Warning(LegacyDiagnostics.UnknownAutoAnim, $"Unknown AutoAnim value {value}, read as none.", location));
            return AutoAnim.None;
        }

        private int PaletteId(Palette palette)
        {
            if (!_paletteIds.TryGetValue(palette, out var id))
            {
                id = _project.Palettes.Add(palette);
                _paletteIds.Add(palette, id);
            }

            return id;
        }

        private Palette ConvertPalette(LegacyPaletteDto? dto, string location)
        {
            var colors = dto?.Colors;
            if (colors is null || colors.Count != Palette.Size || colors.Contains(null))
            {
                _badPalettes++;
                _firstBadPalette ??= location;
            }

            Span<NeoColor> words = stackalloc NeoColor[Palette.Size];
            for (var i = 0; i < Palette.Size; i++)
            {
                if (colors is null || i >= colors.Count || colors[i] is not { } c)
                {
                    continue;
                }

                if (c.R is < 0 or > 255 || c.G is < 0 or > 255 || c.B is < 0 or > 255)
                {
                    CountOutOfRange(location);
                }

                words[i] = ConvertColor(new LegacyRgb(ClampByte(c.R), ClampByte(c.G), ClampByte(c.B)));
            }

            return new Palette(words);
        }

        private NeoColor ConvertColor(LegacyRgb rgb)
        {
            var color = NeoColor.FromLegacyRgb(rgb, _encoding, out var ambiguous);
            if (_seenTriplets.Add(rgb))
            {
                if (ambiguous)
                {
                    if (LegacyColors.IsDefaultPaletteColor(rgb))
                    {
                        _defaultColors++;
                    }
                    else if (_encoding == LegacyColorEncoding.ScreenGeneo && ((rgb.R | rgb.G | rgb.B) & 3) == 0)
                    {
                        _votedColors++;
                    }
                    else
                    {
                        _inexactColors++;
                    }
                }

                if (_firstTripletOfWord.TryAdd(color.Raw, rgb))
                {
                    if (LegacyColors.Encode(color, _encoding) != rgb)
                    {
                        _overrides[color.Raw] = rgb;
                    }
                }
                else
                {
                    _collisions++;
                }
            }

            return color;
        }

        private void BuildFix(LegacyProjectState state)
        {
            var fix = _project.Fix;
            var palettes = _dto.FixPalettes;
            var slotPalettes = new Palette[FixLayer.PaletteCount];
            for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
            {
                slotPalettes[slot] = palettes is not null && slot < palettes.Count
                    ? ConvertPalette(palettes[slot], $"fix palette {slot}")
                    : Palette.Black;
                fix.SetPaletteId(slot, PaletteId(slotPalettes[slot]));
            }

            if (palettes is null || palettes.Count != FixLayer.PaletteCount)
            {
                var count = palettes?.Count ?? 0;
                Add(LegacyDiagnostics.Warning(
                    LegacyDiagnostics.FixPaletteCount,
                    count < FixLayer.PaletteCount
                        ? $"{count} fix palettes instead of 16; missing ones are black."
                        : $"{count} fix palettes instead of 16; extra ones ignored."));
            }

            var items = _dto.FixLayerItems;
            var cells = new ushort[FixLayer.Columns * FixLayer.Rows];
            if (items is null || items.Count == 0)
            {
                Array.Fill(cells, FixLayer.DefaultCell);
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.EmptyFix, "Empty fix layer; filled with tile $0FF, palette 0."));
            }
            else
            {
                const int stored = FixLayer.Columns * (FixLayer.Rows - 2);
                const int first = 2 * FixLayer.Columns;
                var count = Math.Min(items.Count, stored);
                for (var i = 0; i < count; i++)
                {
                    cells[first + i] = FixCell(items[i], i);
                }

                // Rows 0-1 (and missing cells) get the filler tile, FixLayerItems[0] in palette 0 (§4.5).
                var filler = FixLayer.MakeCell(FixLayer.TileOf(cells[first]), 0);
                cells.AsSpan(0, first).Fill(filler);
                cells.AsSpan(first + count).Fill(filler);

                if (items.Count != stored)
                {
                    Add(LegacyDiagnostics.Warning(
                        LegacyDiagnostics.FixItemCount,
                        items.Count < stored
                            ? $"{items.Count} fix layer items instead of 1200; missing cells use the filler tile."
                            : $"{items.Count} fix layer items instead of 1200; extra ones ignored."));
                }
            }

            fix.SetCells(cells);
            if (palettes?.Count != FixLayer.PaletteCount || items?.Count != FixLayer.Columns * (FixLayer.Rows - 2))
            {
                state.Fix = new LegacyFixState
                {
                    ItemCount = items?.Count,
                    PaletteCount = palettes?.Count,
                    Cells = cells,
                    SlotPalettes = slotPalettes,
                    Source = fix.Source,
                };
            }
        }

        private ushort FixCell(LegacyFixItemDto? item, int index)
        {
            if (item is null)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.NullEntry, "Null fix layer item, read as tile $0FF palette 0.", $"fix item {index}"));
                return FixLayer.DefaultCell;
            }

            if (item.TileNumber is < 0 or > 0xFFF || item.PaletteNumber is < 0 or > 15)
            {
                CountOutOfRange($"fix item {index}");
            }

            return FixLayer.MakeCell((int)(item.TileNumber & 0xFFF), (int)(item.PaletteNumber & 0xF));
        }

        private void ReportSummary(LegacyProjectState state, bool consistent)
        {
            Add(LegacyDiagnostics.Info(
                LegacyDiagnostics.Variant,
                $"Legacy v1 project: {(state.Compressed ? "zlib" : "raw JSON")}, {state.ColorEncoding} colors, {state.Layout} layout"
                + (state.HasScb1Address ? "." : ", no Scb1Address.")));
            if (!consistent || _inexactColors > 0)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.InconsistentColors, $"{_inexactColors} colors match no {state.ColorEncoding} value exactly; nearest word used."));
            }

            if (_votedColors > 0)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.DarkBitVote, $"{_votedColors} colors have inconsistent dark bits; majority vote used."));
            }

            if (_defaultColors > 0)
            {
                Add(LegacyDiagnostics.Info(LegacyDiagnostics.DefaultPaletteApproximated, $"{_defaultColors} colors of the old tool's default palette approximated (originals kept for the v1 rewrite)."));
            }

            if (_collisions > 0)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.ColorCollision, $"{_collisions} RGB triplets give a NeoGeo word already produced by another triplet; the v1 rewrite will use the first one."));
            }

            if (_badPalettes > 0)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.BadPalette, $"{_badPalettes} palettes missing or without 16 colors; missing colors are black.", _firstBadPalette));
            }

            if (_outOfRange > 0)
            {
                Add(LegacyDiagnostics.Warning(LegacyDiagnostics.OutOfRange, $"{_outOfRange} values out of range, clamped or masked.", _firstOutOfRange));
            }
        }

        private int ToInt(long value, string location)
        {
            if (value is < int.MinValue or > int.MaxValue)
            {
                CountOutOfRange(location);
                return (int)Math.Clamp(value, int.MinValue, int.MaxValue);
            }

            return (int)value;
        }

        private byte ToByte(long value, string location)
        {
            if (value is < 0 or > 255)
            {
                CountOutOfRange(location);
            }

            return ClampByte(value);
        }

        private static byte ClampByte(long value) => (byte)Math.Clamp(value, 0, 255);

        private void CountOutOfRange(string location)
        {
            _outOfRange++;
            _firstOutOfRange ??= location;
        }

        private void Add(ProjectDiagnostic diagnostic) => _diagnostics.Add(diagnostic);
    }
}
