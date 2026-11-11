using System.Globalization;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;

namespace NeoGeo.Cli.Commands;

/// <summary><c>neosprites info</c>: summary of a project.</summary>
internal sealed class InfoCommand : ICommand
{
    public IReadOnlyList<string> ValueOptions { get; } = [];

    public IReadOnlyList<string> FlagOptions { get; } = [];

    public string Help => $"""
        Usage: neosprites info <file>

        Prints the game, the scenes with their objects and hardware budgets (sprites out of 381 per frame,
        tiles, palettes) and the validation diagnostics of a .ngp project (v1 or v2).
        Exit code 3 when a validation error is reported.

        {CliApp.GlobalOptionsHelp}
        """;

    public int Execute(ParsedArgs args, CliContext context)
    {
        args.RequirePositionals(1, 1);
        var path = args.Positionals[0];
        var project = context.LoadProject(path).Project;
        var o = context.Out;
        var inv = CultureInfo.InvariantCulture;

        o.WriteLine($"File:      {path}");
        o.WriteLine($"Format:    {project.FileFormat}");
        o.WriteLine($"Game:      {(string.IsNullOrEmpty(project.GameCode) ? "(none)" : project.GameCode)}");
        o.WriteLine($"Palettes:  {project.Palettes.Count} in the table");
        o.WriteLine($"Fix layer: source {project.Fix.Source}, {project.Fix.Cells.ToArray().Count(c => c != 0)} non-empty cells");
        o.WriteLine($"Scenes:    {project.Scenes.Count}");

        var diagnostics = new List<ProjectDiagnostic>(ProjectValidator.Validate(project));
        foreach (var scene in project.Scenes)
        {
            try
            {
                var compiled = SceneCompiler.Compile(project, scene);
                int tiles = scene.Objects.Sum(ob => ob.Columns.Sum(c => c.Tiles.Count));
                o.WriteLine(string.Create(inv, $"  - \"{scene.Name}\": {scene.Objects.Count} objects, {compiled.ColumnCount} hardware sprites (of {LspcRenderer.MaxSpritesPerFrame}), {tiles} tiles, {compiled.SpritePalettes.Count} sprite palettes"));
                diagnostics.AddRange(AsmExporter.CheckLabels(project, scene.Id));
            }
            catch (ExportException ex)
            {
                o.WriteLine($"  - \"{scene.Name}\": cannot be compiled ({ex.Message})");
                diagnostics.Add(new(DiagnosticSeverity.Error, "NSE000", ex.Message, ex.Location));
            }
        }

        o.WriteLine(diagnostics.Count == 0 ? "Diagnostics: none" : $"Diagnostics: {diagnostics.Count}");
        foreach (var d in diagnostics)
        {
            o.WriteLine($"  {d}");
        }

        return diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) ? ExitCodes.Validation : ExitCodes.Success;
    }
}
