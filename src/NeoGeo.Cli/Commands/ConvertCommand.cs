using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;

namespace NeoGeo.Cli.Commands;

/// <summary><c>neosprites convert</c>: v1 to v2 (default) or v2 to v1 (scripts still reading the legacy format).</summary>
internal sealed class ConvertCommand : ICommand
{
    public IReadOnlyList<string> ValueOptions { get; } = ["to", "scene"];

    public IReadOnlyList<string> FlagOptions { get; } = [];

    public string Help => $"""
        Usage: neosprites convert <input.ngp> [<output.ngp>] [--to v2|v1] [--scene <name>]

        Converts a project file between the legacy v1 format and the v2 format, and prints the warnings
        (approximations at import, data the v1 format cannot hold at export).

        Options:
          --to v2|v1       Target format. Default: v2
          --scene <name>   v1 only: the scene to write (v1 holds a single scene). Default: the first scene
          <output.ngp>     Default: <input name>.v2.ngp or <input name>.v1.ngp next to the input
                           (the input is never overwritten unless you name it explicitly)

        {CliApp.GlobalOptionsHelp}
        """;

    public int Execute(ParsedArgs args, CliContext context)
    {
        args.RequirePositionals(1, 2);
        var target = (args.Get("to") ?? "v2").ToLowerInvariant();
        if (target is not ("v1" or "v2"))
        {
            throw new CliException(ExitCodes.Arguments, "Option --to expects v1 or v2.");
        }

        if (args.Get("scene") is not null && target != "v1")
        {
            throw new CliException(ExitCodes.Arguments, "Option --scene only applies to --to v1 (v2 keeps every scene).");
        }

        var input = args.Positionals[0];
        var project = context.LoadProject(input).Project;
        var output = args.Positionals.Count > 1
            ? args.Positionals[1]
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(input))!, Path.GetFileNameWithoutExtension(input) + "." + target + ".ngp");

        CliContext.EnsureParentDirectory(output);
        if (target == "v2")
        {
            context.PrintDiagnostics(DefaultProjectSerializer.Create().Save(project, output, ProjectFileFormat.V2));
        }
        else if (args.Get("scene") is { } sceneName)
        {
            var scene = CliContext.SelectScene(project, sceneName);
            var diagnostics = new List<ProjectDiagnostic>();
            var temp = output + ".tmp";
            using (var stream = File.Create(temp))
            {
                new LegacyProjectExporter().Export(project, scene.Id, stream, diagnostics);
            }

            File.Move(temp, output, overwrite: true);
            context.PrintDiagnostics(diagnostics);
        }
        else
        {
            context.PrintDiagnostics(DefaultProjectSerializer.Create().Save(project, output, ProjectFileFormat.V1));
        }

        context.Out.WriteLine($"Wrote {output} ({target}).");
        return ExitCodes.Success;
    }
}
