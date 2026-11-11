using NeoGeo.Cli.Commands;

namespace NeoGeo.Cli;

/// <summary>Entry point of the <c>neosprites</c> CLI, callable in-process (tests).</summary>
public static class CliApp
{
    /// <summary>Options accepted by every command.</summary>
    internal static readonly string[] GlobalValueOptions = ["mame-dir", "rom-cache-dir"];

    internal const string GlobalOptionsHelp = """
        Global options:
          --mame-dir <dir>        MAME directory (default: the application settings)
          --rom-cache-dir <dir>   ROM region cache (default: the application settings, then
                                  <config dir>/NeoSpritesWorkshop/romcache)
          -h, --help              Show help
        """;

    private static readonly string[] CommandNames = ["codegen", "convert", "render", "info"];

    /// <summary>Runs a command line and returns the exit code.</summary>
    /// <param name="args">Arguments, without the program name.</param>
    /// <param name="stdout">Normal output.</param>
    /// <param name="stderr">Errors and warnings.</param>
    /// <returns>The process exit code (see <see cref="ExitCodes"/>).</returns>
    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        var context = new CliContext(stdout, stderr);
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help" or "-?")
        {
            context.Out.WriteLine(UsageText());
            return args.Length == 0 ? ExitCodes.Arguments : ExitCodes.Success;
        }

        if (args[0] is "--version")
        {
            context.Out.WriteLine(typeof(CliApp).Assembly.GetName().Version?.ToString(3) ?? "0.0.0");
            return ExitCodes.Success;
        }

        ICommand? command = args[0].ToLowerInvariant() switch
        {
            "codegen" => new CodegenCommand(),
            "convert" => new ConvertCommand(),
            "render" => new RenderCommand(),
            "info" => new InfoCommand(),
            _ => null,
        };
        if (command is null)
        {
            context.Err.WriteLine($"Unknown command \"{args[0]}\". Commands: {string.Join(", ", CommandNames)}.");
            context.Err.WriteLine("Run \"neosprites --help\" for usage.");
            return ExitCodes.Arguments;
        }

        try
        {
            var parsed = ParsedArgs.Parse(
                args.Skip(1),
                command.ValueOptions.Concat(GlobalValueOptions).ToHashSet(StringComparer.Ordinal),
                command.FlagOptions.ToHashSet(StringComparer.Ordinal));
            if (parsed.HelpRequested)
            {
                context.Out.WriteLine(command.Help);
                return ExitCodes.Success;
            }

            return command.Execute(parsed, context);
        }
        catch (CliException ex)
        {
            context.Err.WriteLine($"neosprites {args[0]}: {ex.Message}");
            if (ex.ExitCode == ExitCodes.Arguments)
            {
                context.Err.WriteLine($"Run \"neosprites {args[0]} --help\" for usage.");
            }

            return ex.ExitCode;
        }
    }

    internal static string UsageText() => $"""
        neosprites - NeoSprites Workshop command line

        Usage: neosprites <command> [arguments] [options]

        Commands:
          codegen <project> <output.s>         Generate the 68000 assembly of a scene
          convert <input.ngp> [output]         Convert a project between the v1 and v2 formats
          render <capture|project> <out.png>   Render a capture or a scene to a PNG (needs the ROMs)
          info <file>                          Summarize a project (game, objects, budgets, diagnostics)

        The "codegen" alias replaces the old tool: "codegen <project> <output.s>".

        {GlobalOptionsHelp}

        Exit codes: 0 success, 1 invalid arguments, 2 file not found, 3 invalid project or
        validation error, 4 ROM set missing.
        Run "neosprites <command> --help" for the options of a command.
        """;
}
