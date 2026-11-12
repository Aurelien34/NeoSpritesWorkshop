using System.IO.Compression;
using System.Text.Json;
using NeoGeo.Core.Graphics;

namespace NeoGeo.Core.Project.Legacy;

/// <summary>
/// Writes a project as a legacy v1 <c>.ngp</c> (<c>legacy-ngp-format.md</c> §5): one scene, colors in the
/// encoding of the original file (old tool layout by default, lossless), fix rows 2–31.
/// When the project was imported from v1, the <see cref="LegacyProjectState"/> it carries makes the output
/// identical to the original file as long as the document is unchanged (same JSON, same compression).
/// </summary>
public sealed class LegacyProjectExporter : ILegacyExporter
{
    private const int StoredFixRows = FixLayer.Rows - 2;
    private const int StoredFixItems = FixLayer.Columns * StoredFixRows;
    private const int FirstStoredCell = 2 * FixLayer.Columns;

    /// <inheritdoc/>
    public IReadOnlyList<ProjectDiagnostic> GetDataLoss(NeoProject project) => GetDataLoss(project, null);

    /// <summary>Lists what the v1 file would lose when exporting <paramref name="sceneId"/> (null: the default scene).</summary>
    /// <exception cref="ArgumentException">Unknown scene id.</exception>
    public IReadOnlyList<ProjectDiagnostic> GetDataLoss(NeoProject project, Guid? sceneId)
    {
        ArgumentNullException.ThrowIfNull(project);
        var state = StateOf(project);
        var scene = SelectScene(project, state, sceneId);
        var result = new List<ProjectDiagnostic>();
        if (scene is null)
        {
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.NoScene, "The project has no scene; the v1 file has no sprite."));
        }

        if (project.Scenes.Count > 1)
        {
            var dropped = project.Scenes.Where(s => s != scene).Select(s => $"'{s.Name}'");
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.ExtraScenes, $"v1 holds a single scene; not saved: {string.Join(", ", dropped)}."));
        }

        var named = project.Palettes.Count(e => e.Name is not null);
        if (named > 0)
        {
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.PaletteNames, $"{named} palette names are not saved in v1."));
        }

        if (scene is not null)
        {
            if (scene.AutoAnimSpeed != 8 || !scene.AutoAnimEnabled || scene.Backdrop is not null)
            {
                result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.SceneSettings, "Scene auto-animation settings and backdrop are not saved in v1.", $"scene '{scene.Name}'"));
            }

            var flagged = scene.Objects.Count(o => o.Hidden || o.Locked);
            if (flagged > 0)
            {
                result.Add(LegacyDiagnostics.Info(LegacyDiagnostics.EditorFlags, $"Hidden/locked flags of {flagged} objects are not saved in v1 (hidden objects are still written)."));
            }

            var captures = scene.Objects.Count(o => o.Source?.Capture is not null);
            if (captures > 0)
            {
                result.Add(LegacyDiagnostics.Info(LegacyDiagnostics.CaptureReference, $"Capture references of {captures} objects are not saved in v1."));
            }

            for (var i = 0; i < scene.Objects.Count; i++)
            {
                var obj = scene.Objects[i];
                if (obj.Columns.Count == 0)
                {
                    result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.EmptyObject, "Object without columns is not written.", ObjectLocation(scene, i)));
                }
                else if (obj.Size is { } size && obj.Columns.Exists(c => c.Tiles.Count != size))
                {
                    result.Add(LegacyDiagnostics.Warning(
                        LegacyDiagnostics.HardwareHeight,
                        $"Hardware height {size} differs from the tile count; v1 has no size: the tiles beyond {size} are not saved (and a larger size is lost).",
                        ObjectLocation(scene, i)));
                }
            }
        }

        var fix = project.Fix;
        if (fix.Source == FixSource.Bios)
        {
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.FixSourceBios, "The fix layer uses the BIOS SFIX; v1 has no such setting (the game S-ROM is assumed)."));
        }

        var filler = FixLayer.MakeCell(FixLayer.TileOf(fix.Cells[FirstStoredCell]), 0);
        if (fix.Cells[..FirstStoredCell].ContainsAnyExcept(filler))
        {
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.FixTopRows, "Fix rows 0–1 are not saved in v1 (rows 2–31 only); their content is lost."));
        }

        var export = project.Export;
        if (export.Prefix is not null || export.SpritePaletteBase != 16 || export.OutputPath is not null
            || !(export.FixPalettes && export.FixMap && export.SpritePalettes && export.Scb1 && export.Scb2 && export.Scb3 && export.Scb4))
        {
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.ExportSettings, "Export settings are not saved in v1."));
        }

        if (project.EditorState is not null || project.UnknownProperties.Count > 0)
        {
            result.Add(LegacyDiagnostics.Info(LegacyDiagnostics.EditorState, "Editor state and unknown properties are not saved in v1."));
        }

        CheckPalettes(project, state, scene, result);
        return result;
    }

    /// <inheritdoc/>
    public void Export(NeoProject project, Stream output, ICollection<ProjectDiagnostic> diagnostics) =>
        Export(project, null, output, diagnostics);

    /// <summary>Writes scene <paramref name="sceneId"/> (null: the imported scene, else the first one) as a v1 file.</summary>
    /// <param name="project">The project.</param>
    /// <param name="sceneId">Scene to write, or null for the default scene.</param>
    /// <param name="output">Receives the file content (zlib unless the original file was raw JSON).</param>
    /// <param name="diagnostics">Receives <see cref="GetDataLoss(NeoProject, Guid?)"/>.</param>
    /// <exception cref="ArgumentException">Unknown scene id.</exception>
    public void Export(NeoProject project, Guid? sceneId, Stream output, ICollection<ProjectDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(output);
        var json = ExportJson(project, sceneId, diagnostics);
        if (StateOf(project).Compressed)
        {
            using var z = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true);
            z.Write(json);
        }
        else
        {
            output.Write(json);
        }
    }

    /// <summary>The v1 JSON (UTF-8, compact, never compressed) of <see cref="Export(NeoProject, Guid?, Stream, ICollection{ProjectDiagnostic})"/>.</summary>
    public byte[] ExportJson(NeoProject project, Guid? sceneId, ICollection<ProjectDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(diagnostics);
        foreach (var d in GetDataLoss(project, sceneId))
        {
            diagnostics.Add(d);
        }

        var state = StateOf(project);
        var writer = new JsonBuilder(project, state);
        return writer.Write(SelectScene(project, state, sceneId));
    }

    private static LegacyProjectState StateOf(NeoProject project) =>
        project.LegacyState as LegacyProjectState ?? LegacyProjectState.Default;

    private static Scene? SelectScene(NeoProject project, LegacyProjectState state, Guid? sceneId)
    {
        if (sceneId is { } id)
        {
            return project.Scenes.Find(s => s.Id == id) ?? throw new ArgumentException($"Unknown scene {id}.", nameof(sceneId));
        }

        return (state.SceneId is { } imported ? project.Scenes.Find(s => s.Id == imported) : null)
            ?? project.Scenes.FirstOrDefault();
    }

    private static string ObjectLocation(Scene scene, int index) => $"scene '{scene.Name}' / object {index}";

    private static void CheckPalettes(NeoProject project, LegacyProjectState state, Scene? scene, List<ProjectDiagnostic> result)
    {
        var used = new HashSet<int>();
        string? firstMissing = null;
        var missing = 0;
        for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
        {
            Use(project.Fix.GetPaletteId(slot), $"fix palette {slot}");
        }

        if (scene is not null)
        {
            for (var i = 0; i < scene.Objects.Count; i++)
            {
                var columns = scene.Objects[i].Columns;
                for (var c = 0; c < columns.Count; c++)
                {
                    for (var t = 0; t < columns[c].Tiles.Count; t++)
                    {
                        Use(columns[c].Tiles[t].PaletteId, $"{ObjectLocation(scene, i)} / column {c} / tile {t}");
                    }
                }
            }
        }

        if (missing > 0)
        {
            result.Add(LegacyDiagnostics.Error(LegacyDiagnostics.MissingPalette, $"{missing} references to missing palette ids; written as black.", firstMissing));
        }

        var unused = project.Palettes.Count(e => !used.Contains(e.Id));
        if (unused > 0)
        {
            result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.UnusedPalettes, $"{unused} palettes are used neither by the scene nor by the fix layer; not saved in v1."));
        }

        if (state.ColorEncoding == LegacyColorEncoding.Scaled)
        {
            var dark = used.Where(project.Palettes.Contains)
                .SelectMany(id => project.Palettes.GetById(id).Palette.Colors.ToArray())
                .Count(c => c.Dark && !state.ColorOverrides.ContainsKey(c.Raw));
            if (dark > 0)
            {
                result.Add(LegacyDiagnostics.Warning(LegacyDiagnostics.DarkBitLost, $"{dark} colors use the dark bit, which the scaled colors of this file (vram_dump.lua variant) cannot hold."));
            }
        }

        void Use(int id, string location)
        {
            if (project.Palettes.Contains(id))
            {
                used.Add(id);
            }
            else
            {
                missing++;
                firstMissing ??= location;
            }
        }
    }

    /// <summary>A v1 sprite (main or sticky column) about to be written.</summary>
    private sealed record V1Sprite(SpriteColumn Column, long ShrinkingV, bool Sticky, long PositionX, long PositionY, long? Scb1Address, string? Name, byte[]? NestedStickySprites = null)
    {
        public List<V1Sprite> StickySprites { get; } = [];
    }

    private sealed class JsonBuilder(NeoProject project, LegacyProjectState state)
    {
        private readonly Dictionary<int, LegacyRgb[]> _palettes = [];

        public byte[] Write(Scene? scene)
        {
            using var buffer = new MemoryStream();
            using (var w = new Utf8JsonWriter(buffer))
            {
                w.WriteStartObject();
                w.WriteString("GameCode", project.GameCode);
                w.WriteStartArray("Sprites");
                foreach (var sprite in BuildSprites(scene))
                {
                    WriteSprite(w, sprite);
                }

                w.WriteEndArray();
                WriteFix(w);
                w.WriteEndObject();
            }

            return buffer.ToArray();
        }

        private List<V1Sprite> BuildSprites(Scene? scene)
        {
            var sprites = new List<V1Sprite>();
            if (scene is null)
            {
                return sprites;
            }

            long nextHardwareSprite = 1;
            foreach (var obj in scene.Objects)
            {
                if (obj.Columns.Count == 0)
                {
                    continue;
                }

                var chain = state.Chains.GetValueOrDefault(obj.Id);
                var original = chain is not null && obj.Source?.Sprite == chain.OriginalSourceSprite;
                var mainScb1 = original && chain!.MainScb1Address is { } a ? a
                    : obj.Source?.Sprite is { } s ? s * 64L
                    : nextHardwareSprite * 64;
                var main = new V1Sprite(V1Column(obj, 0), obj.ShrinkV, chain?.MainSticky ?? false, obj.X, obj.Y, Scb1(mainScb1), obj.Name);
                for (var k = 1; k < obj.Columns.Count; k++)
                {
                    var cs = chain is not null && k - 1 < chain.StickyColumns.Count ? chain.StickyColumns[k - 1] : null;
                    var shrinkV = cs is null || cs.ShrinkingV == chain!.OriginalShrinkV ? obj.ShrinkV : cs.ShrinkingV;
                    var scb1 = original && cs?.Scb1Address is { } b ? b : mainScb1 + (64L * k);
                    main.StickySprites.Add(new V1Sprite(
                        V1Column(obj, k),
                        shrinkV,
                        cs?.Sticky ?? true,
                        cs?.PositionX ?? ((obj.X + (16 * k)) & 0x1FF),
                        cs?.PositionY ?? obj.Y,
                        Scb1(scb1),
                        cs?.Name,
                        cs?.NestedStickySprites));
                }

                sprites.Add(main);
                nextHardwareSprite += obj.Columns.Count;
            }

            return sprites;
        }

        private long? Scb1(long value) => state.HasScb1Address ? value : null;

        // v1 has no size: the tile count is the hardware height (NSL214), so a column keeps its first Size tiles.
        private static SpriteColumn V1Column(SpriteObject obj, int index)
        {
            var column = obj.Columns[index];
            if (obj.Size is not { } size || size < 1 || column.Tiles.Count <= size)
            {
                return column;
            }

            var truncated = new SpriteColumn { ShrinkH = column.ShrinkH };
            truncated.Tiles.AddRange(column.Tiles.GetRange(0, size));
            return truncated;
        }

        private void WriteSprite(Utf8JsonWriter w, V1Sprite s)
        {
            w.WriteStartObject();
            if (state.Layout == LegacyJsonLayout.VramDump)
            {
                WriteName(w, s);
                w.WriteNumber("PositionX", s.PositionX);
                w.WriteNumber("PositionY", s.PositionY);
                w.WriteNumber("ShrinkingH", s.Column.ShrinkH);
                w.WriteNumber("ShrinkingV", s.ShrinkingV);
                w.WriteBoolean("Sticky", s.Sticky);
                WriteStickySprites(w, s);
                WriteTiles(w, s.Column);
                WriteScb1(w, s);
            }
            else
            {
                WriteTiles(w, s.Column);
                w.WriteNumber("ShrinkingH", s.Column.ShrinkH);
                w.WriteNumber("ShrinkingV", s.ShrinkingV);
                w.WriteBoolean("Sticky", s.Sticky);
                w.WriteNumber("PositionX", s.PositionX);
                w.WriteNumber("PositionY", s.PositionY);
                WriteStickySprites(w, s);
                WriteScb1(w, s);
                WriteName(w, s);
            }

            w.WriteEndObject();
        }

        private static void WriteName(Utf8JsonWriter w, V1Sprite s)
        {
            if (s.Name is null)
            {
                w.WriteNull("Name");
            }
            else
            {
                w.WriteString("Name", s.Name);
            }
        }

        private static void WriteScb1(Utf8JsonWriter w, V1Sprite s)
        {
            if (s.Scb1Address is { } address)
            {
                w.WriteNumber("Scb1Address", address);
            }
        }

        private void WriteStickySprites(Utf8JsonWriter w, V1Sprite s)
        {
            if (s.NestedStickySprites is { } nested)
            {
                w.WritePropertyName("StickySprites");
                w.WriteRawValue(nested, skipInputValidation: true);
                return;
            }

            w.WriteStartArray("StickySprites");
            foreach (var sticky in s.StickySprites)
            {
                WriteSprite(w, sticky);
            }

            w.WriteEndArray();
        }

        private void WriteTiles(Utf8JsonWriter w, SpriteColumn column)
        {
            w.WriteStartArray("Tiles");
            foreach (var tile in column.Tiles)
            {
                w.WriteStartObject();
                w.WriteNumber("TileNumber", tile.Tile);
                w.WriteBoolean("FlipH", tile.FlipH);
                w.WriteBoolean("FlipV", tile.FlipV);
                w.WriteNumber("AutoAnim", (int)tile.Anim);
                w.WritePropertyName("Palette");
                WritePalette(w, tile.PaletteId);
                w.WriteEndObject();
            }

            w.WriteEndArray();
        }

        private void WritePalette(Utf8JsonWriter w, int id)
        {
            if (!_palettes.TryGetValue(id, out var colors))
            {
                var palette = project.Palettes.TryGetById(id, out var entry) ? entry.Palette : Palette.Black;
                colors = new LegacyRgb[Palette.Size];
                for (var i = 0; i < colors.Length; i++)
                {
                    var c = palette[i];
                    colors[i] = state.ColorOverrides.TryGetValue(c.Raw, out var original) ? original : LegacyColors.Encode(c, state.ColorEncoding);
                }

                _palettes.Add(id, colors);
            }

            w.WriteStartObject();
            w.WriteStartArray("Colors");
            foreach (var c in colors)
            {
                w.WriteStartObject();
                w.WriteNumber("R", c.R);
                w.WriteNumber("G", c.G);
                w.WriteNumber("B", c.B);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        private void WriteFix(Utf8JsonWriter w)
        {
            var fix = project.Fix;
            var snapshot = state.Fix is { } snap && FixUnchanged(snap) ? snap : null;
            var paletteCount = snapshot is null ? FixLayer.PaletteCount : snapshot.PaletteCount;
            w.WritePropertyName("FixPalettes");
            if (paletteCount is { } pc)
            {
                w.WriteStartArray();
                for (var slot = 0; slot < Math.Min(pc, FixLayer.PaletteCount); slot++)
                {
                    WritePalette(w, fix.GetPaletteId(slot));
                }

                w.WriteEndArray();
            }
            else
            {
                w.WriteNullValue();
            }

            var itemCount = snapshot is null ? StoredFixItems : snapshot.ItemCount;
            w.WritePropertyName("FixLayerItems");
            if (itemCount is { } ic)
            {
                w.WriteStartArray();
                var cells = fix.Cells;
                for (var i = 0; i < Math.Min(ic, StoredFixItems); i++)
                {
                    var cell = cells[FirstStoredCell + i];
                    w.WriteStartObject();
                    w.WriteNumber("TileNumber", FixLayer.TileOf(cell));
                    w.WriteNumber("PaletteNumber", FixLayer.PaletteOf(cell));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }
            else
            {
                w.WriteNullValue();
            }
        }

        private bool FixUnchanged(LegacyFixState snapshot)
        {
            var fix = project.Fix;
            if (fix.Source != snapshot.Source || !fix.Cells.SequenceEqual(snapshot.Cells))
            {
                return false;
            }

            for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
            {
                if (!project.Palettes.TryGetById(fix.GetPaletteId(slot), out var entry) || entry.Palette != snapshot.SlotPalettes[slot])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
