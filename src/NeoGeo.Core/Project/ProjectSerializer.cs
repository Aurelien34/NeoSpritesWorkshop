using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project.Serialization;

namespace NeoGeo.Core.Project;

/// <summary>
/// Loads and saves <c>.ngp</c> projects. v2 is handled here (<c>project-format-v2.md</c>); v1 is delegated to the
/// <see cref="ILegacyImporter"/> / <see cref="ILegacyExporter"/> given to the constructor (T07).
/// </summary>
public sealed class ProjectSerializer
{
    /// <summary>Value of the <c>format</c> discriminator.</summary>
    public const string FormatName = "neosprites-project";

    /// <summary>Highest format version this build reads and the version it writes.</summary>
    public const int CurrentVersion = 2;

    /// <summary>Suffix of the copy made before the first rewrite of a v1 file.</summary>
    public const string V1BackupSuffix = ".v1.bak";

    /// <summary>
    /// How file paths are compared to decide whether a save overwrites the v1 file the document came from:
    /// case-insensitive on Windows and macOS (default file systems), case-sensitive elsewhere (Linux).
    /// </summary>
    public static StringComparison PathComparison { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static readonly ProjectJsonContext Context = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Creates a serializer; without importer/exporter, v1 files can be neither loaded nor saved.</summary>
    public ProjectSerializer(ILegacyImporter? legacyImporter = null, ILegacyExporter? legacyExporter = null)
    {
        LegacyImporter = legacyImporter;
        LegacyExporter = legacyExporter;
    }

    /// <summary>Importer used for v1 files, if any.</summary>
    public ILegacyImporter? LegacyImporter { get; }

    /// <summary>Exporter used to save as v1, if any.</summary>
    public ILegacyExporter? LegacyExporter { get; }

    /// <summary>Loads a project and sets its <see cref="NeoProject.FilePath"/> and <see cref="NeoProject.FileFormat"/>.</summary>
    /// <exception cref="ProjectFormatException">Unknown, invalid or future format, or v1 without importer.</exception>
    public ProjectLoadResult Load(string path)
    {
        var result = Load(File.ReadAllBytes(path), path);
        result.Project.FilePath = Path.GetFullPath(path);
        return result;
    }

    /// <summary>Loads a project from file content (zlib or raw UTF-8 JSON).</summary>
    /// <param name="content">The file bytes.</param>
    /// <param name="sourcePath">Original path, for messages and the importer; may be null.</param>
    public ProjectLoadResult Load(ReadOnlySpan<byte> content, string? sourcePath = null)
    {
        var compressed = content.Length > 0 && content[0] == 0x78;
        byte[] json;
        try
        {
            json = compressed ? Inflate(content) : StripBom(content).ToArray();
        }
        catch (InvalidDataException ex)
        {
            throw new ProjectFormatException($"{Name(sourcePath)}: corrupt zlib stream.", ex);
        }

        var diagnostics = new List<ProjectDiagnostic>();
        NeoProject project;
        using (var doc = ParseDocument(json, sourcePath))
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new ProjectFormatException($"{Name(sourcePath)}: not a project (JSON root is not an object).");
            }

            if (root.TryGetProperty("format", out var format))
            {
                if (format.ValueKind != JsonValueKind.String || format.GetString() != FormatName)
                {
                    throw new ProjectFormatException($"{Name(sourcePath)}: unknown format {format.GetRawText()} (expected \"{FormatName}\").");
                }

                CheckVersion(root, sourcePath);
                project = ReadV2(root, sourcePath);
                project.FileFormat = ProjectFileFormat.V2;
            }
            else if (root.TryGetProperty("Sprites", out _) || root.TryGetProperty("GameCode", out _))
            {
                if (LegacyImporter is null)
                {
                    throw new ProjectFormatException($"{Name(sourcePath)}: legacy v1 project, but no legacy importer is available.");
                }

                project = LegacyImporter.Import(json, new LegacyImportContext(sourcePath, compressed), diagnostics);
                project.FileFormat = ProjectFileFormat.V1;
            }
            else
            {
                throw new ProjectFormatException($"{Name(sourcePath)}: not a NeoSprites project (no \"format\" nor v1 \"Sprites\"/\"GameCode\").");
            }
        }

        project.FilePath = sourcePath;
        return new ProjectLoadResult(project, diagnostics);
    }

    /// <summary>
    /// Saves <paramref name="project"/> atomically (temporary file then rename). The default format is v1 for a
    /// document opened from v1 (README D10) and v2 otherwise. Before overwriting the v1 file the document was opened
    /// from, a copy <c>&lt;file&gt;.v1.bak</c> is made if it does not exist yet. Afterwards the document's
    /// <see cref="NeoProject.FilePath"/> and <see cref="NeoProject.FileFormat"/> reflect the written file.
    /// </summary>
    /// <returns>Diagnostics of the v1 exporter (data loss…), empty for v2.</returns>
    /// <exception cref="InvalidOperationException">v1 requested but no exporter, or <see cref="ProjectFileFormat.New"/> requested.</exception>
    public IReadOnlyList<ProjectDiagnostic> Save(NeoProject project, string path, ProjectFileFormat? format = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var target = format ?? (project.FileFormat == ProjectFileFormat.V1 ? ProjectFileFormat.V1 : ProjectFileFormat.V2);
        var diagnostics = new List<ProjectDiagnostic>();
        byte[] bytes;
        switch (target)
        {
            case ProjectFileFormat.V2:
                bytes = Encoding.UTF8.GetBytes(Serialize(project));
                break;
            case ProjectFileFormat.V1:
                if (LegacyExporter is null)
                {
                    throw new InvalidOperationException("Saving as v1 requires a legacy exporter.");
                }

                using (var ms = new MemoryStream())
                {
                    LegacyExporter.Export(project, ms, diagnostics);
                    bytes = ms.ToArray();
                }

                break;
            default:
                throw new InvalidOperationException($"Cannot save in format {target}.");
        }

        var fullPath = Path.GetFullPath(path);
        if (project.FileFormat == ProjectFileFormat.V1
            && project.FilePath is not null
            && string.Equals(Path.GetFullPath(project.FilePath), fullPath, PathComparison)
            && File.Exists(fullPath)
            && !File.Exists(fullPath + V1BackupSuffix))
        {
            File.Copy(fullPath, fullPath + V1BackupSuffix);
        }

        WriteAtomic(fullPath, bytes);
        project.FilePath = fullPath;
        project.FileFormat = target;
        return diagnostics;
    }

    /// <summary>Serializes to the v2 JSON text (stable layout, LF, final newline).</summary>
    public static string Serialize(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var compact = JsonSerializer.SerializeToUtf8Bytes(ToDto(project), Context.ProjectDto);
        return JsonLayout.Format(compact);
    }

    /// <summary>Parses v2 JSON text (no v1 detection, no zlib).</summary>
    public static NeoProject Deserialize(string json)
    {
        using var doc = ParseDocument(Encoding.UTF8.GetBytes(json), null);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new ProjectFormatException("Not a project (JSON root is not an object).");
        }

        CheckVersion(doc.RootElement, null);
        var project = ReadV2(doc.RootElement, null);
        project.FileFormat = ProjectFileFormat.V2;
        return project;
    }

    private static void WriteAtomic(string path, byte[] bytes)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    private static byte[] Inflate(ReadOnlySpan<byte> content)
    {
        using var input = new MemoryStream(content.ToArray());
        using var z = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        z.CopyTo(output);
        return StripBom(output.GetBuffer().AsSpan(0, (int)output.Length)).ToArray();
    }

    private static ReadOnlySpan<byte> StripBom(ReadOnlySpan<byte> data) =>
        data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? data[3..] : data;

    private static JsonDocument ParseDocument(byte[] json, string? sourcePath)
    {
        try
        {
            return JsonDocument.Parse(json, DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new ProjectFormatException($"{Name(sourcePath)}: invalid JSON ({ex.Message})", ex);
        }
    }

    private static void CheckVersion(JsonElement root, string? sourcePath)
    {
        if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var version))
        {
            throw new ProjectFormatException($"{Name(sourcePath)}: missing or invalid \"version\".");
        }

        if (version > CurrentVersion)
        {
            throw new ProjectFormatException(
                $"{Name(sourcePath)}: project format version {version} was written by a newer version of NeoSprites Workshop; this version reads up to {CurrentVersion}. Please update the application.")
            {
                FileVersion = version,
                IsFutureVersion = true,
            };
        }

        if (version < CurrentVersion)
        {
            throw new ProjectFormatException($"{Name(sourcePath)}: unsupported project format version {version}.") { FileVersion = version };
        }
    }

    private static string Name(string? path) => path is null ? "project" : Path.GetFileName(path);

    private static NeoProject ReadV2(JsonElement root, string? sourcePath)
    {
        ProjectDto? dto;
        try
        {
            dto = root.Deserialize(Context.ProjectDto);
        }
        catch (JsonException ex)
        {
            throw new ProjectFormatException($"{Name(sourcePath)}: invalid v2 project ({ex.Message})", ex);
        }

        try
        {
            return FromDto(dto ?? throw new FormatException("empty document"));
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException)
        {
            throw new ProjectFormatException($"{Name(sourcePath)}: invalid v2 project: {ex.Message}", ex);
        }
    }

    // ---- model -> file ----

    private static ProjectDto ToDto(NeoProject p)
    {
        var dto = new ProjectDto
        {
            Format = FormatName,
            Version = CurrentVersion,
            Game = p.GameCode,
            Palettes = [.. p.Palettes.Select(e => new PaletteDto
            {
                Id = e.Id,
                Name = e.Name,
                Colors = [.. ToStrings(e.Palette.Colors)],
            })],
            FixLayer = ToDto(p.Fix),
            Scenes = [.. p.Scenes.Select(ToDto)],
            Export = new ExportDto
            {
                Prefix = p.Export.Prefix,
                SpritePaletteBase = p.Export.SpritePaletteBase,
                Blocks = new BlocksDto
                {
                    FixPalettes = p.Export.FixPalettes,
                    FixMap = p.Export.FixMap,
                    SpritePalettes = p.Export.SpritePalettes,
                    Scb1 = p.Export.Scb1,
                    Scb2 = p.Export.Scb2,
                    Scb3 = p.Export.Scb3,
                    Scb4 = p.Export.Scb4,
                },
                OutputPath = p.Export.OutputPath,
            },
            Editor = p.EditorState,
        };
        if (p.UnknownProperties.Count > 0)
        {
            dto.Extra = new Dictionary<string, JsonElement>(p.UnknownProperties);
        }

        return dto;
    }

    private static List<string> ToStrings(ReadOnlySpan<NeoColor> colors)
    {
        var list = new List<string>(colors.Length);
        foreach (var c in colors)
        {
            list.Add(c.ToString());
        }

        return list;
    }

    private static FixLayerDto ToDto(FixLayer fix)
    {
        var rows = new List<string>(FixLayer.Rows);
        var sb = new StringBuilder(FixLayer.Columns * 5);
        for (var r = 0; r < FixLayer.Rows; r++)
        {
            sb.Clear();
            for (var c = 0; c < FixLayer.Columns; c++)
            {
                if (c > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(fix[c, r].ToString("X4", CultureInfo.InvariantCulture));
            }

            rows.Add(sb.ToString());
        }

        return new FixLayerDto
        {
            Source = fix.Source == FixSource.Bios ? "bios" : "game",
            Palettes = [.. fix.PaletteIds.ToArray()],
            Columns = FixLayer.Columns,
            Rows = FixLayer.Rows,
            Cells = rows,
        };
    }

    private static SceneDto ToDto(Scene s) => new()
    {
        Id = s.Id.ToString("D"),
        Name = s.Name,
        AutoAnimation = new AutoAnimationDto { Speed = s.AutoAnimSpeed, Enabled = s.AutoAnimEnabled },
        Backdrop = s.Backdrop?.ToString(),
        Objects = [.. s.Objects.Select(o => new ObjectDto
        {
            Id = o.Id.ToString("D"),
            Name = o.Name,
            X = o.X,
            Y = o.Y,
            ShrinkV = o.ShrinkV,
            Size = o.Size is { } size && size != (o.Columns.Count > 0 ? o.Columns[0].Tiles.Count : 0) ? size : null,
            Hidden = o.Hidden,
            Locked = o.Locked,
            Source = o.Source is null ? null : new SourceDto { Capture = o.Source.Capture, Sprite = o.Source.Sprite },
            Columns = [.. o.Columns.Select(c => new ColumnDto
            {
                ShrinkH = c.ShrinkH,
                Tiles = [.. c.Tiles.Select(t => new TileDto
                {
                    Tile = t.Tile,
                    Palette = t.PaletteId,
                    FlipH = t.FlipH,
                    FlipV = t.FlipV,
                    Anim = t.Anim switch { AutoAnim.TwoBit => "2bit", AutoAnim.ThreeBit => "3bit", _ => "none" },
                })],
            })],
        })],
    };

    // ---- file -> model ----

    private static NeoProject FromDto(ProjectDto dto)
    {
        var p = new NeoProject(dto.Game ?? string.Empty);
        foreach (var pal in dto.Palettes ?? [])
        {
            if (pal is null)
            {
                throw new FormatException("null entry in palettes");
            }

            var colors = pal.Colors ?? throw new FormatException($"palette {pal.Id}: missing colors");
            if (colors.Count != Palette.Size)
            {
                throw new FormatException($"palette {pal.Id}: {colors.Count} colors (expected {Palette.Size})");
            }

            var words = new NeoColor[Palette.Size];
            for (var i = 0; i < words.Length; i++)
            {
                words[i] = ParseColor(colors[i], $"palette {pal.Id}");
            }

            if (p.Palettes.Contains(pal.Id))
            {
                throw new FormatException($"duplicate palette id {pal.Id}");
            }

            p.Palettes.Insert(p.Palettes.Count, pal.Id, new Palette(words), pal.Name);
        }

        if (dto.FixLayer is { } fix)
        {
            ReadFix(p.Fix, fix);
        }

        foreach (var s in dto.Scenes ?? [])
        {
            p.Scenes.Add(FromDto(s ?? throw new FormatException("null entry in scenes")));
        }

        if (dto.Export is { } e)
        {
            var b = e.Blocks ?? new BlocksDto();
            p.Export = new ExportSettings
            {
                Prefix = e.Prefix,
                SpritePaletteBase = e.SpritePaletteBase,
                FixPalettes = b.FixPalettes,
                FixMap = b.FixMap,
                SpritePalettes = b.SpritePalettes,
                Scb1 = b.Scb1,
                Scb2 = b.Scb2,
                Scb3 = b.Scb3,
                Scb4 = b.Scb4,
                OutputPath = e.OutputPath,
            };
        }

        p.EditorState = dto.Editor;
        foreach (var (key, value) in dto.Extra ?? [])
        {
            p.UnknownProperties[key] = value.Clone();
        }

        return p;
    }

    private static void ReadFix(FixLayer target, FixLayerDto fix)
    {
        target.Source = fix.Source switch
        {
            null or "game" => FixSource.Game,
            "bios" => FixSource.Bios,
            _ => throw new FormatException($"fixLayer.source: unknown value '{fix.Source}'"),
        };

        if (fix.Columns != FixLayer.Columns || fix.Rows != FixLayer.Rows)
        {
            throw new FormatException($"fixLayer: {fix.Columns}x{fix.Rows} (expected {FixLayer.Columns}x{FixLayer.Rows})");
        }

        var ids = fix.Palettes ?? [];
        if (ids.Count != FixLayer.PaletteCount)
        {
            throw new FormatException($"fixLayer.palettes: {ids.Count} ids (expected {FixLayer.PaletteCount})");
        }

        for (var i = 0; i < ids.Count; i++)
        {
            target.SetPaletteId(i, ids[i]);
        }

        var rows = fix.Cells ?? throw new FormatException("fixLayer.cells missing");
        if (rows.Count != FixLayer.Rows)
        {
            throw new FormatException($"fixLayer.cells: {rows.Count} rows (expected {FixLayer.Rows})");
        }

        var cells = new ushort[FixLayer.Columns * FixLayer.Rows];
        for (var r = 0; r < rows.Count; r++)
        {
            var words = (rows[r] ?? throw new FormatException($"fixLayer.cells[{r}] is null")).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length != FixLayer.Columns)
            {
                throw new FormatException($"fixLayer.cells[{r}]: {words.Length} words (expected {FixLayer.Columns})");
            }

            for (var c = 0; c < words.Length; c++)
            {
                if (!ushort.TryParse(words[c], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var w))
                {
                    throw new FormatException($"fixLayer.cells[{r}]: invalid word '{words[c]}'");
                }

                cells[c + (r * FixLayer.Columns)] = w;
            }
        }

        target.SetCells(cells);
    }

    private static Scene FromDto(SceneDto s)
    {
        var scene = new Scene
        {
            Id = ParseId(s.Id),
            Name = s.Name ?? "scene",
            AutoAnimSpeed = s.AutoAnimation?.Speed ?? 8,
            AutoAnimEnabled = s.AutoAnimation?.Enabled ?? true,
            Backdrop = s.Backdrop is null ? null : ParseColor(s.Backdrop, $"scene '{s.Name}' backdrop"),
        };
        foreach (var o in s.Objects ?? [])
        {
            if (o is null)
            {
                throw new FormatException($"scene '{s.Name}': null entry in objects");
            }

            var obj = new SpriteObject
            {
                Id = ParseId(o.Id),
                Name = o.Name,
                X = o.X,
                Y = o.Y,
                ShrinkV = checked((byte)o.ShrinkV),
                Size = o.Size,
                Hidden = o.Hidden,
                Locked = o.Locked,
                Source = o.Source is null ? null : new SpriteSource(o.Source.Capture, o.Source.Sprite),
            };
            foreach (var c in o.Columns ?? [])
            {
                if (c is null)
                {
                    throw new FormatException($"object '{o.Name}': null entry in columns");
                }

                var column = new SpriteColumn { ShrinkH = checked((byte)c.ShrinkH) };
                foreach (var t in c.Tiles ?? [])
                {
                    if (t is null)
                    {
                        throw new FormatException($"object '{o.Name}': null entry in tiles");
                    }

                    var anim = t.Anim switch
                    {
                        null or "none" => AutoAnim.None,
                        "2bit" => AutoAnim.TwoBit,
                        "3bit" => AutoAnim.ThreeBit,
                        _ => throw new FormatException($"object '{o.Name}': unknown anim '{t.Anim}'"),
                    };
                    column.Tiles.Add(new SpriteTileRef(t.Tile, t.Palette, t.FlipH, t.FlipV, anim));
                }

                obj.Columns.Add(column);
            }

            scene.Objects.Add(obj);
        }

        return scene;
    }

    private static Guid ParseId(string? id) =>
        id is null ? Guid.NewGuid()
        : Guid.TryParse(id, out var g) ? g
        : throw new FormatException($"invalid id '{id}' (expected a GUID)");

    private static NeoColor ParseColor(string text, string where) =>
        NeoColor.TryParse(text, CultureInfo.InvariantCulture, out var c) ? c
        : throw new FormatException($"{where}: invalid color '{text}'");
}
