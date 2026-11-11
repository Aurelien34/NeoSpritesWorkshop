using System.Globalization;

namespace NeoGeo.Cli;

/// <summary>Minimal argument parser: positionals, <c>--name value</c> / <c>--name=value</c> options and flags.</summary>
internal sealed class ParsedArgs
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _flags = new(StringComparer.Ordinal);

    public List<string> Positionals { get; } = [];

    public bool HelpRequested { get; private set; }

    /// <summary>Parses <paramref name="args"/>. Throws <see cref="CliException"/> (exit 1) on unknown options.</summary>
    public static ParsedArgs Parse(IEnumerable<string> args, IReadOnlySet<string> valueOptions, IReadOnlySet<string> flagOptions)
    {
        var result = new ParsedArgs();
        using var e = args.GetEnumerator();
        while (e.MoveNext())
        {
            var a = e.Current;
            if (a is "-h" or "--help" or "-?")
            {
                result.HelpRequested = true;
                continue;
            }

            if (!a.StartsWith("--", StringComparison.Ordinal) || a.Length == 2)
            {
                result.Positionals.Add(a);
                continue;
            }

            var body = a[2..];
            string? inline = null;
            int eq = body.IndexOf('=', StringComparison.Ordinal);
            if (eq >= 0)
            {
                inline = body[(eq + 1)..];
                body = body[..eq];
            }

            if (flagOptions.Contains(body))
            {
                if (inline is not null)
                {
                    throw new CliException(ExitCodes.Arguments, $"Option --{body} does not take a value.");
                }

                result._flags.Add(body);
            }
            else if (valueOptions.Contains(body))
            {
                if (inline is null)
                {
                    if (!e.MoveNext())
                    {
                        throw new CliException(ExitCodes.Arguments, $"Option --{body} expects a value.");
                    }

                    inline = e.Current;
                }

                result._values[body] = inline;
            }
            else
            {
                throw new CliException(ExitCodes.Arguments, $"Unknown option --{body}.");
            }
        }

        return result;
    }

    public string? Get(string name) => _values.TryGetValue(name, out var v) ? v : null;

    public bool Has(string name) => _flags.Contains(name);

    /// <summary>Reads an integer option within a range; null when absent.</summary>
    public int? GetInt(string name, int min, int max)
    {
        var text = Get(name);
        if (text is null)
        {
            return null;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n < min || n > max)
        {
            throw new CliException(ExitCodes.Arguments, $"Option --{name} expects an integer between {min} and {max}.");
        }

        return n;
    }

    /// <summary>Checks the number of positionals.</summary>
    public void RequirePositionals(int min, int max)
    {
        if (Positionals.Count < min || Positionals.Count > max)
        {
            throw new CliException(ExitCodes.Arguments, min == max ? $"Expected {min} argument(s), got {Positionals.Count}." : $"Expected {min} to {max} arguments, got {Positionals.Count}.");
        }
    }
}
