namespace NeoSpritesWorkshop.App.Services.Settings;

public interface ISettingsService
{
    /// <summary>Full path of the settings file.</summary>
    string FilePath { get; }

    /// <summary>The live settings object. Mutate it, then call <see cref="Save"/>.</summary>
    AppSettings Current { get; }

    /// <summary>Writes <see cref="Current"/> to disk (atomically).</summary>
    void Save();

    /// <summary>Moves <paramref name="path"/> to the top of the recent projects and saves.</summary>
    void AddRecentProject(string path);

    /// <summary>Removes <paramref name="path"/> from the recent projects and saves.</summary>
    void RemoveRecentProject(string path);
}
