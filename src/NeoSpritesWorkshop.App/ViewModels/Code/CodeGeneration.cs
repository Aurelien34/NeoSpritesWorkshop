using System.Text;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;

namespace NeoSpritesWorkshop.App.ViewModels.Code;

/// <summary>A block of the generated file (data block with its comment, <c>_start</c> and <c>_end</c> labels).</summary>
/// <param name="Label">Label of the block, without the <c>_start</c>/<c>_end</c> suffix.</param>
/// <param name="Description">Comment line preceding the block, without the leading "; ".</param>
/// <param name="FirstLine">1-based line of the comment (first line of the block).</param>
/// <param name="LastLine">1-based line of the <c>_end</c> label.</param>
public sealed record CodeBlockInfo(string Label, string Description, int FirstLine, int LastLine)
{
    public override string ToString() => Label;
}

/// <summary>Hardware budgets used by the exported scene.</summary>
/// <param name="Sprites">Hardware sprites (one per column).</param>
/// <param name="SpriteLimit">Sprites available in the scene.</param>
/// <param name="Palettes">Distinct sprite palettes.</param>
/// <param name="PaletteLimit">Hardware palettes left after the base of the sprite palettes.</param>
public sealed record CodeBudgets(int Sprites, int SpriteLimit, int Palettes, int PaletteLimit)
{
    public bool IsOverBudget => Sprites > SpriteLimit || Palettes > PaletteLimit;
}

/// <summary>Outcome of a generation: text and blocks, or an error; diagnostics are reported either way.</summary>
public sealed record CodeGenerationResult(
    string? Text,
    IReadOnlyList<CodeBlockInfo> Blocks,
    IReadOnlyList<ProjectDiagnostic> Diagnostics,
    CodeBudgets? Budgets,
    string? Error)
{
    public static CodeGenerationResult Empty { get; } = new(null, [], [], null, null);

    public bool Succeeded => Text is not null;

    public int ErrorCount => Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Error);

    public int WarningCount => Diagnostics.Count(d => d.Severity == DiagnosticSeverity.Warning);
}

/// <summary>
/// Immutable copy of what a generation needs, taken on the UI thread so that the work can run on another thread while
/// the user keeps editing the live project.
/// </summary>
public sealed class CodeSnapshot
{
    private CodeSnapshot(string projectJson, ExportSettings settings, int sceneIndex)
    {
        ProjectJson = projectJson;
        Settings = settings;
        SceneIndex = sceneIndex;
    }

    internal string ProjectJson { get; }

    /// <summary>Settings with the label prefix already resolved.</summary>
    internal ExportSettings Settings { get; }

    internal int SceneIndex { get; }

    /// <summary>
    /// Snapshots <paramref name="project"/> for the scene <paramref name="sceneId"/> (null or unknown: the first one).
    /// Returns null when the project has no scene.
    /// </summary>
    public static CodeSnapshot? Capture(NeoProject project, Guid? sceneId, ExportSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.Scenes.Count == 0)
        {
            return null;
        }

        var scene = project.Scenes.FirstOrDefault(s => s.Id == sceneId) ?? project.Scenes[0];
        var effective = (settings ?? project.Export).Clone();
        effective.Prefix = AsmExporter.ResolvePrefix(project, scene, effective);
        return new CodeSnapshot(ProjectSerializer.Serialize(project), effective, project.Scenes.IndexOf(scene));
    }
}

/// <summary>Generation of the assembly shown by the code panel, built on the export of T12 (same text as the CLI).</summary>
public static class CodeGenerator
{
    /// <summary>UTF-8 without byte order mark, as written by the CLI.</summary>
    public static Encoding FileEncoding { get; } = new UTF8Encoding(false);

    /// <summary>Generates the text, blocks, diagnostics and budgets of a snapshot. Thread-safe, never throws.</summary>
    public static CodeGenerationResult Generate(CodeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        NeoProject project;
        try
        {
            project = ProjectSerializer.Deserialize(snapshot.ProjectJson);
        }
        catch (Exception ex) when (ex is ProjectFormatException or InvalidOperationException or ArgumentException)
        {
            return CodeGenerationResult.Empty with { Error = ex.Message };
        }

        var scene = project.Scenes[snapshot.SceneIndex];
        var settings = snapshot.Settings;
        var diagnostics = new List<ProjectDiagnostic>(ProjectValidator.Validate(project));
        try
        {
            diagnostics.AddRange(AsmExporter.CheckLabels(project, scene.Id, settings));
            var compiled = SceneCompiler.Compile(project, scene, settings);
            var text = AsmWriter.ToText(AsmExporter.BuildBlocks(compiled, settings.Prefix!, settings));
            var budgets = new CodeBudgets(
                compiled.ColumnCount,
                ProjectValidator.MaxHardwareSprites,
                compiled.SpritePalettes.Count,
                ProjectValidator.HardwarePalettes - Math.Clamp(settings.SpritePaletteBase, 0, ProjectValidator.HardwarePalettes));
            return new CodeGenerationResult(text, FindBlocks(text), diagnostics, budgets, null);
        }
        catch (ExportException ex)
        {
            return new CodeGenerationResult(null, [], diagnostics, null, ex.Location is { Length: > 0 } ? $"{ex.Message} ({ex.Location})" : ex.Message);
        }
    }

    /// <summary>Generates the text of a scene directly from a project (same output as <c>neosprites codegen</c>).</summary>
    public static CodeGenerationResult Generate(NeoProject project, Guid? sceneId = null, ExportSettings? settings = null) =>
        CodeSnapshot.Capture(project, sceneId, settings) is { } snapshot ? Generate(snapshot) : CodeGenerationResult.Empty;

    /// <summary>
    /// Locates the blocks of a generated file: a comment line, then <c>label_start:</c> … <c>label_end:</c>. Line
    /// breaks are the ones of the text editor (LF, CR LF or CR; the output of the old tool mixes them).
    /// </summary>
    public static IReadOnlyList<CodeBlockInfo> FindBlocks(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var blocks = new List<CodeBlockInfo>();
        string? previous = null;
        string? comment = null;
        string? openLabel = null;
        var commentLine = 0;
        var line = 0;
        foreach (var current in EnumerateLines(text))
        {
            line++;
            if (openLabel is null)
            {
                if (current.EndsWith("_start:", StringComparison.Ordinal)
                    && !current.Contains(' ')
                    && previous is not null
                    && previous.StartsWith("; ", StringComparison.Ordinal))
                {
                    openLabel = current[..^"_start:".Length];
                    comment = previous[2..];
                    commentLine = line - 1;
                }
            }
            else if (current.Length == openLabel.Length + "_end:".Length
                && current.StartsWith(openLabel, StringComparison.Ordinal)
                && current.EndsWith("_end:", StringComparison.Ordinal))
            {
                blocks.Add(new CodeBlockInfo(openLabel, comment ?? string.Empty, commentLine, line));
                openLabel = null;
            }

            previous = current;
        }

        return blocks;
    }

    private static IEnumerable<string> EnumerateLines(string text)
    {
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\n' && c != '\r')
            {
                continue;
            }

            yield return text.Substring(start, i - start);
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
            {
                i++;
            }

            start = i + 1;
        }

        yield return text[start..];
    }
}
