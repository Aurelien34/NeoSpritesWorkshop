using System.Text.Json;
using System.Text.Json.Nodes;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;

namespace NeoSpritesWorkshop.App.ViewModels.Code;

/// <summary>
/// The options of the code panel as stored in the project: the <see cref="ExportSettings"/> (prefix, blocks, output
/// path) plus what the model has no field for, kept in <see cref="NeoProject.EditorState"/> under <c>codeView</c>
/// (<c>scene</c>: id of the exported scene, <c>exportOnSave</c>). The editor state is ignored by the CLI and not
/// written in v1 files.
/// </summary>
public sealed record CodeExportOptions(ExportSettings Settings, Guid? SceneId, bool ExportOnSave)
{
    private const string Section = "codeView";

    /// <summary>Reads the options of a project (the settings are copied).</summary>
    public static CodeExportOptions Read(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        Guid? scene = null;
        var onSave = false;
        if (project.EditorState is { ValueKind: JsonValueKind.Object } state
            && state.TryGetProperty(Section, out var section)
            && section.ValueKind == JsonValueKind.Object)
        {
            if (section.TryGetProperty("scene", out var s) && s.ValueKind == JsonValueKind.String && Guid.TryParse(s.GetString(), out var id))
            {
                scene = id;
            }

            if (section.TryGetProperty("exportOnSave", out var e) && e.ValueKind == JsonValueKind.True)
            {
                onSave = true;
            }
        }

        return new CodeExportOptions(project.Export.Clone(), scene, onSave);
    }

    /// <summary>Writes the options in a project (no notification).</summary>
    public void Apply(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.Export = Settings.Clone();
        project.EditorState = WithSection(project.EditorState, this);
    }

    private static JsonElement? WithSection(JsonElement? current, CodeExportOptions options)
    {
        JsonObject root = current is { ValueKind: JsonValueKind.Object } c && JsonNode.Parse(c.GetRawText()) is JsonObject existing
            ? existing
            : [];
        if (options.SceneId is null && !options.ExportOnSave)
        {
            root.Remove(Section);
        }
        else
        {
            var section = new JsonObject();
            if (options.SceneId is { } id)
            {
                section["scene"] = id.ToString();
            }

            if (options.ExportOnSave)
            {
                section["exportOnSave"] = true;
            }

            root[Section] = section;
        }

        return root.Count == 0 ? null : JsonSerializer.SerializeToElement(root);
    }
}

/// <summary>Changes the options of the code panel as one undoable step; consecutive edits of a text field merge.</summary>
public sealed class SetCodeExportOptionsCommand : IDocumentCommand
{
    private readonly CodeExportOptions _before;
    private readonly JsonElement? _stateBefore;
    private readonly string? _textField;
    private CodeExportOptions _after;

    public SetCodeExportOptionsCommand(NeoProject project, CodeExportOptions after)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(after);
        _before = CodeExportOptions.Read(project);
        _stateBefore = project.EditorState;
        _after = after;
        _textField = FindTextField(_before, after);
    }

    public string Description => "Change export options";

    public void Do(NeoProject project)
    {
        _after.Apply(project);
        project.NotifyChanged(DocumentChangeScope.Export);
    }

    public void Undo(NeoProject project)
    {
        project.Export = _before.Settings.Clone();
        project.EditorState = _stateBefore;
        project.NotifyChanged(DocumentChangeScope.Export);
    }

    public bool TryMerge(IDocumentCommand next)
    {
        if (next is not SetCodeExportOptionsCommand other || _textField is null || other._textField != _textField)
        {
            return false;
        }

        _after = other._after;
        return true;
    }

    /// <summary>"prefix" or "output" when the options differ only by that text, otherwise null.</summary>
    private static string? FindTextField(CodeExportOptions before, CodeExportOptions after)
    {
        if (before.SceneId != after.SceneId || before.ExportOnSave != after.ExportOnSave)
        {
            return null;
        }

        var (a, b) = (before.Settings, after.Settings);
        var sameBlocks = a.FixPalettes == b.FixPalettes && a.FixMap == b.FixMap && a.SpritePalettes == b.SpritePalettes
            && a.Scb1 == b.Scb1 && a.Scb2 == b.Scb2 && a.Scb3 == b.Scb3 && a.Scb4 == b.Scb4
            && a.SpritePaletteBase == b.SpritePaletteBase;
        if (!sameBlocks)
        {
            return null;
        }

        if (a.Prefix != b.Prefix && a.OutputPath == b.OutputPath)
        {
            return "prefix";
        }

        return a.OutputPath != b.OutputPath && a.Prefix == b.Prefix ? "output" : null;
    }
}
