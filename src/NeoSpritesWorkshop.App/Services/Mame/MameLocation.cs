using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.Services.Mame;

/// <summary>
/// Effective MAME location for the session: the command-line directory (README D10) takes precedence
/// over the settings without being saved. T14 should read the MAME location from here.
/// </summary>
public sealed class MameLocation
{
    private readonly ISettingsService _settings;

    public MameLocation(ISettingsService settings, StartupOptions startup)
    {
        _settings = settings;
        SessionOverride = startup.MameDirectory;
    }

    /// <summary>MAME directory given on the command line, if any.</summary>
    public string? SessionOverride { get; }

    public string? Directory => SessionOverride ?? _settings.Current.MameDirectory;

    public string Executable => _settings.Current.MameExecutable;

    public string RomCacheDirectory => _settings.Current.RomCacheDirectory ?? AppPaths.DefaultRomCacheDirectory;
}
