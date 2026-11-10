namespace NeoSpritesWorkshop.App.Services.Mame;

/// <summary>A NeoGeo game whose ROM set is available in the MAME ROM path.</summary>
/// <param name="Code">MAME short name (e.g. <c>pbobblen</c>).</param>
/// <param name="Title">Full title as reported by <c>-listfull</c>.</param>
/// <param name="Year">Release year, when known.</param>
/// <param name="Manufacturer">Manufacturer, when known.</param>
public sealed record GameInfo(string Code, string Title, string? Year = null, string? Manufacturer = null)
{
    public string DisplayName => Year is null ? $"{Title} ({Code})" : $"{Title} ({Code}, {Year})";
}

public enum MameValidationStatus
{
    Ok,
    DirectoryNotFound,
    ExecutableNotFound,
    VersionNotSupported,
}

/// <summary>Result of the validation of a MAME installation.</summary>
public sealed record MameValidationResult(MameValidationStatus Status, string? ExecutablePath = null, string? Version = null)
{
    public bool IsValid => Status == MameValidationStatus.Ok;
}

/// <summary>
/// MAME installation services used by the shell (first-run wizard, settings, new project).
/// The real implementation belongs to T14 (<c>NeoGeo.Mame</c>).
/// </summary>
public interface IMameService
{
    /// <summary>Best guess of the MAME directory on this machine (null when none is found).</summary>
    string? SuggestDirectory();

    /// <summary>Checks the directory, the executable and the MAME version.</summary>
    Task<MameValidationResult> ValidateAsync(string? mameDirectory, string executableName, CancellationToken cancellationToken = default);

    /// <summary>NeoGeo games whose ROM set is present, sorted by title.</summary>
    Task<IReadOnlyList<GameInfo>> GetAvailableGamesAsync(string mameDirectory, string executableName, CancellationToken cancellationToken = default);
}

/// <summary>
/// Shell actions that drive MAME (toolbar "Launch MAME" F5 and "Capture" F9).
/// The real implementation belongs to T14 (launch) and T22 (capture).
/// </summary>
public interface IMameActions
{
    bool CanLaunch { get; }

    bool CanCapture { get; }

    Task LaunchAsync(CancellationToken cancellationToken = default);

    Task CaptureAsync(CancellationToken cancellationToken = default);
}
