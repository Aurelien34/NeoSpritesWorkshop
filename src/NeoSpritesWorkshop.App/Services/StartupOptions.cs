namespace NeoSpritesWorkshop.App.Services;

/// <summary>
/// Command line of the application, compatible with the legacy tool (README D10, NeoBubbleMan
/// <c>make edit</c>): <c>NeoSpritesWorkshop [&lt;MAME dir&gt;] [&lt;project.ngp&gt;]</c>.
/// <list type="bullet">
/// <item>two arguments: MAME directory, then project;</item>
/// <item>one argument: a project if it ends with <c>.ngp</c> or is an existing file, otherwise the MAME directory.</item>
/// </list>
/// The MAME directory given here overrides the settings for the session only (it is not saved).
/// </summary>
public sealed record StartupOptions(string? MameDirectory, string? ProjectPath, IReadOnlyList<string> IgnoredArguments)
{
    public const string ProjectExtension = ".ngp";

    public static StartupOptions Empty { get; } = new(null, null, []);

    public static StartupOptions Parse(IReadOnlyList<string> args)
    {
        var positional = new List<string>();
        var ignored = new List<string>();
        foreach (var arg in args)
        {
            if (string.IsNullOrWhiteSpace(arg))
            {
                continue;
            }

            // Options are not defined yet; -psn_* is passed by the macOS Finder.
            if (arg.StartsWith('-') && !File.Exists(arg) && !Directory.Exists(arg))
            {
                ignored.Add(arg);
                continue;
            }

            positional.Add(arg);
        }

        string? mame = null;
        string? project = null;
        if (positional.Count >= 2)
        {
            mame = positional[0];
            project = positional[1];
            ignored.AddRange(positional.Skip(2));
        }
        else if (positional.Count == 1)
        {
            var single = positional[0];
            if (single.EndsWith(ProjectExtension, StringComparison.OrdinalIgnoreCase) || File.Exists(single))
            {
                project = single;
            }
            else
            {
                mame = single;
            }
        }

        return new StartupOptions(Normalize(mame), Normalize(project), ignored);
    }

    private static string? Normalize(string? path)
    {
        if (path is null)
        {
            return null;
        }

        path = path.Trim().Trim('"');
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
