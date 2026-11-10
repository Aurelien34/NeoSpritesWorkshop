namespace NeoSpritesWorkshop.App.Services;

/// <summary>
/// Resolves the per-user directories of the application, following each OS convention:
/// <c>%APPDATA%</c> on Windows, <c>~/Library/Application Support</c> on macOS and
/// <c>$XDG_CONFIG_HOME</c> (or <c>~/.config</c>) on Linux.
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "NeoSpritesWorkshop";

    /// <summary>Root configuration directory of the application (settings, logs).</summary>
    public static string ConfigDirectory => Path.Combine(GetOsConfigRoot(), AppFolderName);

    /// <summary>Directory of the rolling log files.</summary>
    public static string LogDirectory => Path.Combine(ConfigDirectory, "logs");

    /// <summary>Default ROM cache directory (see capture-format.md, T04).</summary>
    public static string DefaultRomCacheDirectory => Path.Combine(ConfigDirectory, "romcache");

    internal static string GetOsConfigRoot()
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
