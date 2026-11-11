namespace NeoGeo.Cli;

/// <summary>Process exit codes (the first two match the old <c>codegen</c> tool).</summary>
public static class ExitCodes
{
    /// <summary>Success.</summary>
    public const int Success = 0;

    /// <summary>Invalid command line.</summary>
    public const int Arguments = 1;

    /// <summary>Input file not found.</summary>
    public const int FileNotFound = 2;

    /// <summary>Invalid project or validation error.</summary>
    public const int Validation = 3;

    /// <summary>ROM set missing.</summary>
    public const int MissingRom = 4;
}

/// <summary>An error that ends a command with a message and an exit code.</summary>
internal sealed class CliException(int exitCode, string message) : Exception(message)
{
    public int ExitCode { get; } = exitCode;
}
