using System.Globalization;
using NeoGeo.Core.Project;

namespace NeoGeo.Core.Export;

/// <summary>
/// Generates the assembly file of a scene, compatible with the old tool (same labels, block order and data;
/// only the color words differ, the old color bug being fixed). See <c>asm-output.md</c>.
/// </summary>
public static class AsmExporter
{
    /// <summary>Diagnostic: a generated label contains characters vasm does not accept in a symbol.</summary>
    public const string InvalidLabelCode = "NSE001";

    /// <summary>Diagnostic: two objects produce the same labels.</summary>
    public const string DuplicateLabelCode = "NSE002";

    /// <summary>Diagnostic: two objects produce labels that differ only by case (clash with vasm <c>-nocase</c>).</summary>
    public const string CaseOnlyLabelCode = "NSE003";

    /// <summary>
    /// Generates the file content of a scene.
    /// </summary>
    /// <param name="project">The project (fix layer and palettes are project-wide).</param>
    /// <param name="sceneId">The scene to export.</param>
    /// <param name="settings">Prefix, palette base and blocks; null = <see cref="NeoProject.Export"/>.</param>
    /// <param name="options">Text options; null = byte-identical to the old tool on this platform.</param>
    /// <exception cref="ExportException">Unknown scene or reference to a missing palette.</exception>
    public static string Export(NeoProject project, Guid sceneId, ExportSettings? settings = null, AsmWriterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Export(project, SceneCompiler.FindScene(project, sceneId), settings, options);
    }

    /// <summary>
    /// Generates the file content of <paramref name="scene"/>, which does not have to belong to the project (e.g. a scene
    /// transformed by <see cref="AutoAnimationFreezer.Freeze(Scene, int)"/>); palettes and fix layer come from the project.
    /// </summary>
    /// <exception cref="ExportException">Reference to a missing palette.</exception>
    public static string Export(NeoProject project, Scene scene, ExportSettings? settings = null, AsmWriterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scene);
        settings ??= project.Export;
        var compiled = SceneCompiler.Compile(project, scene, settings);
        return AsmWriter.ToText(BuildBlocks(compiled, ResolvePrefix(project, scene, settings), settings), options);
    }

    /// <summary>
    /// Label prefix: <see cref="ExportSettings.Prefix"/> when set, otherwise the project file name without extension,
    /// otherwise the scene name. (The <c>codegen</c> CLI uses the output file name instead, like the old tool.)
    /// </summary>
    public static string ResolvePrefix(NeoProject project, Scene scene, ExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(settings);
        if (!string.IsNullOrEmpty(settings.Prefix))
        {
            return settings.Prefix;
        }

        return string.IsNullOrEmpty(project.FilePath) ? scene.Name : Path.GetFileNameWithoutExtension(project.FilePath);
    }

    /// <summary>
    /// Builds the blocks of <c>asm-output.md</c> §2, in order, keeping only those enabled in <paramref name="settings"/>
    /// (a disabled SCB block removes its header, object blocks and footer).
    /// </summary>
    public static IReadOnlyList<AsmBlock> BuildBlocks(CompiledScene compiled, string prefix, ExportSettings settings)
    {
        ArgumentNullException.ThrowIfNull(compiled);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(settings);
        var blocks = new List<AsmBlock>();
        var objects = compiled.Objects;

        if (settings.FixPalettes)
        {
            blocks.Add(new AsmBlock(
                AsmBlockKind.Palette,
                prefix + "FixPalettes",
                $"Fix layer palette data, {compiled.FixPalettes.Count}x16 colors palettes. See https://wiki.neogeodev.org/index.php?title=Colors",
                PaletteWords(compiled.FixPalettes)));
        }

        if (settings.FixMap)
        {
            // The old wording says "used tiles" but counts rows; kept verbatim (comments are free, labels and data are not).
            blocks.Add(new AsmBlock(
                AsmBlockKind.FixMap,
                prefix + "FixMap",
                $"Fix map data 40 columns, {compiled.FixMapRowCount} used tiles. The first word of each line is the row number. Set VRAM_MOD ($3C0004) register to 32 when transfering to VRAM",
                compiled.FixMap.ToArray(),
                AsmBlock.FixMapWordsPerLine));
        }

        if (settings.SpritePalettes)
        {
            blocks.Add(new AsmBlock(
                AsmBlockKind.Palette,
                prefix + "SpritePalettes",
                $"Sprite palette data, {compiled.SpritePalettes.Count}x16 colors unique palettes. See https://wiki.neogeodev.org/index.php?title=Colors",
                PaletteWords(compiled.SpritePalettes)));
        }

        if (settings.Scb1)
        {
            blocks.Add(new AsmBlock(
                AsmBlockKind.Misc,
                prefix + "Sprites_scb1_header",
                "Sprite tilemaps (VRAM $0000 to $6FFF). Header data contains object count and sprite count. Each sprite starts with the word length of the given sprite data in order to avoid 64 words padding",
                [(ushort)objects.Count, (ushort)compiled.ColumnCount]));
            foreach (var obj in objects)
            {
                var data = new List<ushort>();
                foreach (var column in obj.Columns)
                {
                    data.Add((ushort)column.Scb1.Length);
                    data.AddRange(column.Scb1);
                }

                int tiles = obj.Columns.Count > 0 ? obj.Columns[0].TileCount : 0;
                blocks.Add(new AsmBlock(
                    AsmBlockKind.Scb1,
                    $"{prefix}Sprite_scb1_{obj.Name}",
                    $"Sprite {obj.Name}, {tiles} vertical tiles, {StickyCount(obj)} sticky sprites",
                    [.. data],
                    AsmBlock.Scb1WordsPerLine));
            }

            blocks.Add(new AsmBlock(AsmBlockKind.Misc, prefix + "Sprites_scb1_footer", "End of tilemaps", []));
        }

        if (settings.Scb2)
        {
            AddAttributeBlocks(blocks, compiled, prefix, AsmBlockKind.Scb2, "scb2", "Sprite shrinking coefficients (VRAM $8000 to $81FF)", "End of shrinking coefficients", c => c.Scb2);
        }

        if (settings.Scb3)
        {
            AddAttributeBlocks(blocks, compiled, prefix, AsmBlockKind.Scb3, "scb3", "Sprite vertical positions (VRAM $8200 to $83FF)", "End of vertical positions", c => c.Scb3);
        }

        if (settings.Scb4)
        {
            AddAttributeBlocks(blocks, compiled, prefix, AsmBlockKind.Scb4, "scb4", "Sprite horizontal positions (VRAM $8400 to $85FF)", "End of horizontal positions", c => c.Scb4);
        }

        return blocks;
    }

    /// <summary>
    /// Checks the labels the export of a scene would generate: characters accepted by vasm (<c>[A-Za-z_.][A-Za-z0-9_.$]*</c>),
    /// duplicates (assembly error) and names differing only by case (error with <c>-nocase</c>, as used by NeoBubbleMan).
    /// </summary>
    public static IReadOnlyList<ProjectDiagnostic> CheckLabels(NeoProject project, Guid sceneId, ExportSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        settings ??= project.Export;
        var scene = SceneCompiler.FindScene(project, sceneId);
        var prefix = ResolvePrefix(project, scene, settings);
        int sceneIndex = project.Scenes.IndexOf(scene);
        var diagnostics = new List<ProjectDiagnostic>();

        if (!IsValidSymbol(prefix + "FixPalettes"))
        {
            diagnostics.Add(new(DiagnosticSeverity.Error, InvalidLabelCode, $"Label prefix \"{prefix}\" is not a valid assembler symbol.", "export.prefix"));
        }

        var exact = new Dictionary<string, int>(StringComparer.Ordinal);
        var folded = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int o = 0; o < scene.Objects.Count; o++)
        {
            var obj = scene.Objects[o];
            var name = string.IsNullOrEmpty(obj.Name) ? o.ToString(CultureInfo.InvariantCulture) : obj.Name;
            var location = $"scenes[{sceneIndex}].objects[{o}]";
            if (!IsValidSymbol("x" + name))
            {
                diagnostics.Add(new(DiagnosticSeverity.Error, InvalidLabelCode, $"Object name \"{name}\" gives an invalid assembler label.", location));
            }

            if (exact.TryGetValue(name, out int other))
            {
                diagnostics.Add(new(DiagnosticSeverity.Error, DuplicateLabelCode, $"Object label \"{name}\" is also used by object {other}.", location));
            }
            else if (folded.TryGetValue(name, out other))
            {
                diagnostics.Add(new(DiagnosticSeverity.Warning, CaseOnlyLabelCode, $"Object label \"{name}\" differs only by case from object {other} (clash with vasm -nocase).", location));
            }

            exact.TryAdd(name, o);
            folded.TryAdd(name, o);
        }

        return diagnostics;
    }

    private static bool IsValidSymbol(string label)
    {
        if (label.Length == 0 || !(char.IsAsciiLetter(label[0]) || label[0] is '_' or '.'))
        {
            return false;
        }

        foreach (var ch in label)
        {
            if (!(char.IsAsciiLetterOrDigit(ch) || ch is '_' or '.' or '$'))
            {
                return false;
            }
        }

        return true;
    }

    private static int StickyCount(CompiledObject obj) => Math.Max(0, obj.Columns.Count - 1);

    private static void AddAttributeBlocks(
        List<AsmBlock> blocks,
        CompiledScene compiled,
        string prefix,
        AsmBlockKind kind,
        string scb,
        string headerDescription,
        string footerDescription,
        Func<CompiledColumn, ushort> word)
    {
        blocks.Add(new AsmBlock(AsmBlockKind.Misc, $"{prefix}Sprites_{scb}_header", headerDescription, []));
        foreach (var obj in compiled.Objects)
        {
            var data = new ushort[obj.Columns.Count];
            for (int c = 0; c < data.Length; c++)
            {
                data[c] = word(obj.Columns[c]);
            }

            blocks.Add(new AsmBlock(kind, $"{prefix}Sprite_{scb}_{obj.Name}", $"Sprite {obj.Name}, {StickyCount(obj)} sticky sprites", data));
        }

        blocks.Add(new AsmBlock(AsmBlockKind.Misc, $"{prefix}Sprites_{scb}_footer", footerDescription, []));
    }

    private static ushort[] PaletteWords(IReadOnlyList<Graphics.Palette> palettes)
    {
        var words = new ushort[palettes.Count * Graphics.Palette.Size];
        for (int i = 0; i < palettes.Count; i++)
        {
            palettes[i].RawColors.CopyTo(words.AsSpan(i * Graphics.Palette.Size));
        }

        return words;
    }
}
