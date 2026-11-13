using System.Text;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;

namespace NeoGeo.Cli.Commands;

/// <summary><c>neosprites codegen</c>: drop-in replacement of the old <c>codegen.exe</c>.</summary>
internal sealed class CodegenCommand : ICommand
{
    private static readonly string[] BlockNames = ["fixpalettes", "fixmap", "spritepalettes", "scb1", "scb2", "scb3", "scb4"];

    public IReadOnlyList<string> ValueOptions { get; } = ["scene", "blocks", "prefix", "freeze-anim"];

    public IReadOnlyList<string> FlagOptions { get; } = [];

    public string Help => $"""
        Usage: neosprites codegen <project> <output.s> [--scene <name>] [--blocks <list>] [--prefix <text>] [--freeze-anim <0-7>]

        Generates the 68000 assembly (vasm, Motorola syntax) of a scene of a .ngp project (v1 or v2).
        With no option the behavior is that of the old "codegen <project> <output>": the label prefix is
        the output file name without extension, every block is generated, the first scene is used.

        Options:
          --scene <name>     Scene name (or zero-based index). Default: the first scene
          --blocks <list>    Comma-separated blocks to generate, among: {string.Join(", ", BlockNames)}
                             ("all" = every block, "sprites" = spritepalettes and scb1 to scb4). Default: all
          --prefix <text>    Label prefix. Default: output file name without extension
          --freeze-anim <n>  Replace the auto-animated tiles by their tile at counter n (0-7) and clear
                             their animation bits. Default: tiles exported as they are

        {CliApp.GlobalOptionsHelp}
        """;

    public int Execute(ParsedArgs args, CliContext context)
    {
        args.RequirePositionals(2, 2);
        string projectPath = args.Positionals[0], outputPath = args.Positionals[1];
        var project = context.LoadProject(projectPath).Project;
        var scene = CliContext.SelectScene(project, args.Get("scene"));

        var settings = new ExportSettings
        {
            Prefix = args.Get("prefix") ?? Path.GetFileNameWithoutExtension(outputPath),
            SpritePaletteBase = project.Export.SpritePaletteBase,
        };
        if (args.Get("blocks") is { } blocks)
        {
            ApplyBlocks(settings, blocks);
        }

        var diagnostics = ProjectValidator.Validate(project)
            .Concat(AsmExporter.CheckLabels(project, scene.Id, settings))
            .ToList();
        context.PrintDiagnostics(diagnostics);
        if (diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
        {
            throw new CliException(ExitCodes.Validation, "The project has validation errors; no file generated.");
        }

        string text;
        try
        {
            text = args.Get("freeze-anim") is { } frame
                ? AsmExporter.Export(project, AutoAnimationFreezer.Freeze(scene, ParseFrame(frame)), settings)
                : AsmExporter.Export(project, scene.Id, settings);
        }
        catch (ExportException ex)
        {
            throw new CliException(ExitCodes.Validation, ex.Message);
        }

        CliContext.EnsureParentDirectory(outputPath);
        File.WriteAllText(outputPath, text, new UTF8Encoding(false));
        return ExitCodes.Success;
    }

    private static int ParseFrame(string text) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int frame)
        && frame <= AutoAnimationFreezer.MaxFrame
            ? frame
            : throw new CliException(ExitCodes.Arguments, $"--freeze-anim expects a counter value from 0 to {AutoAnimationFreezer.MaxFrame}, got \"{text}\".");

    private static void ApplyBlocks(ExportSettings s, string list)
    {
        s.FixPalettes = s.FixMap = s.SpritePalettes = s.Scb1 = s.Scb2 = s.Scb3 = s.Scb4 = false;
        foreach (var item in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (item.ToLowerInvariant())
            {
                case "all":
                    s.FixPalettes = s.FixMap = s.SpritePalettes = s.Scb1 = s.Scb2 = s.Scb3 = s.Scb4 = true;
                    break;
                case "sprites":
                    s.SpritePalettes = s.Scb1 = s.Scb2 = s.Scb3 = s.Scb4 = true;
                    break;
                case "fixpalettes":
                    s.FixPalettes = true;
                    break;
                case "fixmap":
                    s.FixMap = true;
                    break;
                case "spritepalettes":
                    s.SpritePalettes = true;
                    break;
                case "scb1":
                    s.Scb1 = true;
                    break;
                case "scb2":
                    s.Scb2 = true;
                    break;
                case "scb3":
                    s.Scb3 = true;
                    break;
                case "scb4":
                    s.Scb4 = true;
                    break;
                default:
                    throw new CliException(ExitCodes.Arguments, $"Unknown block \"{item}\". Expected: {string.Join(", ", BlockNames)}, sprites, all.");
            }
        }
    }
}
