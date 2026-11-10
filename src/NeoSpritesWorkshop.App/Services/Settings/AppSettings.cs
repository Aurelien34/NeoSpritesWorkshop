namespace NeoSpritesWorkshop.App.Services.Settings;

public enum AppTheme
{
    Dark,
    Light,
    System,
}

/// <summary>User settings, persisted as JSON by <see cref="ISettingsService"/>.</summary>
public sealed class AppSettings
{
    public const int CurrentVersion = 1;
    public const int MaxRecentProjects = 10;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>True once the first-run wizard has been completed (or skipped).</summary>
    public bool FirstRunCompleted { get; set; }

    /// <summary>MAME installation directory (contains the executable, <c>roms/</c>, <c>plugins/</c>).</summary>
    public string? MameDirectory { get; set; }

    /// <summary>MAME executable file name, relative to <see cref="MameDirectory"/>.</summary>
    public string MameExecutable { get; set; } = DefaultMameExecutable;

    /// <summary>ROM cache directory (null = <see cref="AppPaths.DefaultRomCacheDirectory"/>).</summary>
    public string? RomCacheDirectory { get; set; }

    /// <summary>Most recent first, at most <see cref="MaxRecentProjects"/> entries.</summary>
    public List<string> RecentProjects { get; set; } = [];

    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>UI culture name (<c>en</c>, <c>fr</c>); applied at the next start.</summary>
    public string Language { get; set; } = "en";

    public LayoutSettings Layout { get; set; } = new();

    /// <summary>Default executable name (README Q1: <c>Mame.exe</c> on Windows).</summary>
    public static string DefaultMameExecutable => OperatingSystem.IsWindows() ? "Mame.exe" : "mame";
}

/// <summary>Persisted layout of the main window and its panels.</summary>
public sealed class LayoutSettings
{
    public double WindowWidth { get; set; } = 1400;
    public double WindowHeight { get; set; } = 860;
    public bool WindowMaximized { get; set; }

    public double LeftPanelWidth { get; set; } = 260;
    public double RightPanelWidth { get; set; } = 300;
    public double BottomPanelHeight { get; set; } = 220;

    public bool LeftPanelVisible { get; set; } = true;
    public bool RightPanelVisible { get; set; } = true;
    public bool BottomPanelVisible { get; set; } = true;

    /// <summary>Identifier of the selected bottom tool panel.</summary>
    public string? SelectedBottomPanel { get; set; }
}
