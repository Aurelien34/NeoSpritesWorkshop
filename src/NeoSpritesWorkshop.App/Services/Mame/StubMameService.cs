using Microsoft.Extensions.Logging;
using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App.Services.Mame;

// TODO(T14): replace with the real implementation based on NeoGeo.Mame
// (executable probing, `-version`, `-listxml`/`-listfull` filtered on the neogeo BIOS, ROM presence check).
/// <summary>
/// Placeholder <see cref="IMameService"/>: validates by file existence only and returns a fixed game list
/// filtered on the zip files present in <c>roms/</c> (or the whole list if the folder is missing).
/// </summary>
public sealed class StubMameService : IMameService
{
    /// <summary>Hard-coded subset of NeoGeo games, until T14 queries MAME.</summary>
    internal static readonly IReadOnlyList<GameInfo> KnownGames =
    [
        new("aof", "Art of Fighting / Ryuuko no Ken (NGM-044 ~ NGH-044)", "1992", "SNK"),
        new("blazstar", "Blazing Star", "1998", "Yumekobo"),
        new("garou", "Garou - Mark of the Wolves (NGM-2530)", "1999", "SNK"),
        new("kof98", "The King of Fighters '98 - The Slugfest / King of Fighters '98 - Dream Match Never Ends (NGM-2420)", "1998", "SNK"),
        new("lastblad", "The Last Blade / Bakumatsu Roman - Gekka no Kenshi (NGM-2340)", "1997", "SNK"),
        new("mslug", "Metal Slug - Super Vehicle-001", "1996", "Nazca"),
        new("mslug2", "Metal Slug 2 - Super Vehicle-001/II (NGM-2410 ~ NGH-2410)", "1998", "SNK"),
        new("pbobblen", "Puzzle Bobble / Bust-A-Move (Neo-Geo, NGM-083)", "1994", "Taito (SNK license)"),
        new("pulstar", "Pulstar", "1995", "Aicom"),
        new("samsho2", "Samurai Shodown II / Shin Samurai Spirits - Haohmaru Jigokuhen (NGM-063 ~ NGH-063)", "1994", "SNK"),
        new("shocktro", "Shock Troopers (set 1)", "1997", "Saurus"),
        new("twinspri", "Twinkle Star Sprites", "1996", "ADK / SNK"),
    ];

    private readonly ILogger<StubMameService> _logger;

    public StubMameService(ILogger<StubMameService> logger) => _logger = logger;

    public string? SuggestDirectory() => JsonSettingsService.SuggestMameDirectory();

    public Task<MameValidationResult> ValidateAsync(string? mameDirectory, string executableName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mameDirectory) || !Directory.Exists(mameDirectory))
        {
            return Task.FromResult(new MameValidationResult(MameValidationStatus.DirectoryNotFound));
        }

        var exe = Path.Combine(mameDirectory, executableName);
        if (string.IsNullOrWhiteSpace(executableName) || !File.Exists(exe))
        {
            return Task.FromResult(new MameValidationResult(MameValidationStatus.ExecutableNotFound, exe));
        }

        _logger.LogInformation("MAME found at {Executable} (version check not implemented yet)", exe);
        return Task.FromResult(new MameValidationResult(MameValidationStatus.Ok, exe, Version: null));
    }

    public Task<IReadOnlyList<GameInfo>> GetAvailableGamesAsync(string mameDirectory, string executableName, CancellationToken cancellationToken = default)
    {
        var roms = Path.Combine(mameDirectory, "roms");
        if (!Directory.Exists(roms))
        {
            return Task.FromResult(KnownGames);
        }

        IReadOnlyList<GameInfo> present = KnownGames
            .Where(g => File.Exists(Path.Combine(roms, g.Code + ".zip")) || Directory.Exists(Path.Combine(roms, g.Code)))
            .ToList();
        return Task.FromResult(present.Count > 0 ? present : KnownGames);
    }
}

// TODO(T14): launch MAME with the neosprites plugin; TODO(T22): trigger a capture through the command channel.
/// <summary>Placeholder <see cref="IMameActions"/>: logs the request and does nothing.</summary>
public sealed class StubMameActions : IMameActions
{
    private readonly ILogger<StubMameActions> _logger;

    public StubMameActions(ILogger<StubMameActions> logger) => _logger = logger;

    public bool CanLaunch => true;

    public bool CanCapture => true;

    public Task LaunchAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogWarning("Launching MAME is not implemented yet (T14)");
        return Task.CompletedTask;
    }

    public Task CaptureAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogWarning("Capturing is not implemented yet (T14/T22)");
        return Task.CompletedTask;
    }
}
