using System.Globalization;
using System.Text.Json;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.Core.Rom.Sources;

namespace NeoGeo.Cli.Commands;

/// <summary>Writers and shared helpers of a command run.</summary>
internal sealed class CliContext(TextWriter output, TextWriter error)
{
    public TextWriter Out { get; } = output;

    public TextWriter Err { get; } = error;

    /// <summary>Selects a scene by name (case-insensitive), then by zero-based index; null = first scene.</summary>
    public static Scene SelectScene(NeoProject project, string? name)
    {
        if (project.Scenes.Count == 0)
        {
            throw new CliException(ExitCodes.Validation, "The project has no scene.");
        }

        if (name is null)
        {
            return project.Scenes[0];
        }

        var scene = project.Scenes.Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
        if (scene is null && int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < project.Scenes.Count)
        {
            scene = project.Scenes[index];
        }

        return scene ?? throw new CliException(
            ExitCodes.Validation,
            $"Scene \"{name}\" not found. Available: {string.Join(", ", project.Scenes.Select(s => $"\"{s.Name}\""))}.");
    }

    /// <summary>Resolves the ROM cache directory: option, then application settings, then the default location.</summary>
    public static string ResolveRomCacheDirectory(ParsedArgs args)
    {
        if (args.Get("rom-cache-dir") is { Length: > 0 } explicitDir)
        {
            return explicitDir;
        }

        var configDir = Path.Combine(ConfigRoot(), "NeoSpritesWorkshop");
        try
        {
            var settings = Path.Combine(configDir, "settings.json");
            if (File.Exists(settings))
            {
                using var doc = JsonDocument.Parse(
                    File.ReadAllText(settings),
                    new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (doc.RootElement.TryGetProperty("romCacheDirectory", out var p) && p.ValueKind == JsonValueKind.String && p.GetString() is { Length: > 0 } dir)
                {
                    return dir;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable settings: fall back to the default location.
        }

        return Path.Combine(configDir, "romcache");
    }

    /// <summary>Creates the parent directory of <paramref name="path"/> if needed.</summary>
    public static void EnsureParentDirectory(string path)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    public static RegionCacheRomSource OpenCache(string dir) => new(dir);

    /// <summary>Loads a v1 or v2 project; maps failures to exit codes 2 and 3 and prints load diagnostics to stderr.</summary>
    public ProjectLoadResult LoadProject(string path)
    {
        if (!File.Exists(path))
        {
            throw new CliException(ExitCodes.FileNotFound, $"Project file \"{path}\" not found.");
        }

        try
        {
            var result = DefaultProjectSerializer.Create().Load(path);
            PrintDiagnostics(result.Diagnostics);
            return result;
        }
        catch (ProjectFormatException ex)
        {
            throw new CliException(ExitCodes.Validation, $"Cannot read \"{path}\": {ex.Message}");
        }
    }

    public void PrintDiagnostics(IEnumerable<ProjectDiagnostic> diagnostics)
    {
        foreach (var d in diagnostics)
        {
            Err.WriteLine(d.ToString());
        }
    }

    /// <summary>Per-user configuration root (same convention as the application).</summary>
    private static string ConfigRoot()
    {
        if (OperatingSystem.IsWindows())
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            return Path.Combine(home, "Library", "Application Support");
        }

        var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return !string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".config");
    }
}

/// <summary>A CLI command.</summary>
internal interface ICommand
{
    IReadOnlyList<string> ValueOptions { get; }

    IReadOnlyList<string> FlagOptions { get; }

    string Help { get; }

    int Execute(ParsedArgs args, CliContext context);
}
