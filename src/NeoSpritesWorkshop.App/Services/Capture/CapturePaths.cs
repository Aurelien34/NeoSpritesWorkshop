using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>
/// Per-user folders of the capture workflow, under the application data directory (the folder of
/// <c>settings.json</c>, see <see cref="AppPaths"/>):
/// <code>
/// exchange/&lt;game&gt;/            MAME exchange folder (command.json, status.json), capture-format.md §2
/// exchange/&lt;game&gt;/captures/   the .nscap files of the game (written by the plugin, imported, renamed…)
/// catalog/                       cache of the MAME game catalog (-listxml)
/// </code>
/// The capture library of a game is the <c>captures/</c> folder of its exchange folder: captures taken in MAME
/// appear there without any copy, and stay there between sessions.
/// </summary>
public sealed class CapturePaths
{
    public const string ExchangeFolderName = "exchange";
    public const string CatalogFolderName = "catalog";

    public CapturePaths(ISettingsService settings)
        : this(Path.GetDirectoryName(Path.GetFullPath(settings.FilePath)) ?? AppPaths.ConfigDirectory)
    {
    }

    public CapturePaths(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        DataDirectory = dataDirectory;
    }

    /// <summary>Application data directory.</summary>
    public string DataDirectory { get; }

    /// <summary>Directory of the MAME game catalog cache.</summary>
    public string CatalogDirectory => Path.Combine(DataDirectory, CatalogFolderName);

    /// <summary>MAME exchange folder of a game (<c>NEOSPRITES_EXCHANGE_DIR</c>).</summary>
    public string GetExchangeDirectory(string game) =>
        Path.Combine(DataDirectory, ExchangeFolderName, NormalizeGame(game));

    /// <summary>Folder of the captures of a game (the <c>captures/</c> folder of its exchange folder).</summary>
    public string GetCapturesDirectory(string game) =>
        Path.Combine(GetExchangeDirectory(game), NeoGeo.Mame.PluginChannel.CapturesFolderName);

    /// <summary>MAME short names are lower case; anything that could escape the folder is rejected.</summary>
    internal static string NormalizeGame(string game)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(game);
        var normalized = game.Trim().ToLowerInvariant();
        if (normalized.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || normalized is "." or "..")
        {
            throw new ArgumentException($"Invalid game name: {game}", nameof(game));
        }

        return normalized;
    }
}
