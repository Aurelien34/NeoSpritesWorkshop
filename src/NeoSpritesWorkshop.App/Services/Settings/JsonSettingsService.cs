using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace NeoSpritesWorkshop.App.Services.Settings;

/// <summary>Stores <see cref="AppSettings"/> in <c>settings.json</c> inside a configuration directory.</summary>
public sealed class JsonSettingsService : ISettingsService
{
    public const string FileName = "settings.json";

    /// <summary>MAME directory suggested on Windows when it exists (README Q1).</summary>
    public const string WindowsDefaultMameDirectory = @"C:\MameNew";

    private readonly ILogger _logger;

    public JsonSettingsService(string directory, ILogger<JsonSettingsService>? logger = null)
    {
        _logger = (ILogger?)logger ?? NullLogger.Instance;
        FilePath = Path.Combine(directory, FileName);
        Current = Load();
    }

    public string FilePath { get; }

    public AppSettings Current { get; }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Current, SettingsJsonContext.Default.AppSettings));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not save settings to {Path}", FilePath);
        }
    }

    public void AddRecentProject(string path)
    {
        var full = Path.GetFullPath(path);
        var list = Current.RecentProjects;
        list.RemoveAll(p => PathsEqual(p, full));
        list.Insert(0, full);
        if (list.Count > AppSettings.MaxRecentProjects)
        {
            list.RemoveRange(AppSettings.MaxRecentProjects, list.Count - AppSettings.MaxRecentProjects);
        }

        Save();
    }

    public void RemoveRecentProject(string path)
    {
        if (Current.RecentProjects.RemoveAll(p => PathsEqual(p, path)) > 0)
        {
            Save();
        }
    }

    /// <summary>Default MAME directory suggestion (null when none is found).</summary>
    public static string? SuggestMameDirectory()
    {
        var fromEnv = Environment.GetEnvironmentVariable("NSW_MAME_DIR");
        if (!string.IsNullOrWhiteSpace(fromEnv) && Directory.Exists(fromEnv))
        {
            return fromEnv;
        }

        return OperatingSystem.IsWindows() && Directory.Exists(WindowsDefaultMameDirectory)
            ? WindowsDefaultMameDirectory
            : null;
    }

    private AppSettings Load()
    {
        if (File.Exists(FilePath))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize(File.ReadAllText(FilePath), SettingsJsonContext.Default.AppSettings);
                if (loaded is not null)
                {
                    Normalize(loaded);
                    return loaded;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Settings file {Path} is unreadable; defaults are used", FilePath);
                TryBackupCorruptFile();
            }
        }

        return new AppSettings { MameDirectory = SuggestMameDirectory() };
    }

    private static void Normalize(AppSettings settings)
    {
        settings.RecentProjects ??= [];
        settings.Layout ??= new LayoutSettings();
        if (string.IsNullOrWhiteSpace(settings.MameExecutable))
        {
            settings.MameExecutable = AppSettings.DefaultMameExecutable;
        }

        if (string.IsNullOrWhiteSpace(settings.Language))
        {
            settings.Language = "en";
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            File.Copy(FilePath, FilePath + ".corrupt", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not back up the corrupt settings file");
        }
    }

    private static bool PathsEqual(string a, string b) =>
        string.Equals(a, b, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
}
