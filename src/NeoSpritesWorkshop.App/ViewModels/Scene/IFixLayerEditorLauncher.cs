using NeoGeo.Core.Project;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Opens the fix layer editor (T25) from the scene editor: double click on a fix layer pixel of the scene canvas.
/// The scene module registers <see cref="NoFixLayerEditorLauncher"/> as a placeholder; T25 replaces it from its own module
/// (<c>services.AddSingleton&lt;IFixLayerEditorLauncher, FixLayerEditorLauncher&gt;()</c>: the last registration wins).
/// </summary>
public interface IFixLayerEditorLauncher
{
    /// <summary>False while no fix layer editor exists: the double click is then ignored.</summary>
    bool IsAvailable { get; }

    /// <summary>Opens (or activates) the fix layer editor of <paramref name="project"/> on cell (<paramref name="column"/>, <paramref name="row"/>), 40 × 32 grid.</summary>
    void Open(NeoProject project, int column, int row);
}

/// <summary>Placeholder until T25: no fix layer editor.</summary>
public sealed class NoFixLayerEditorLauncher : IFixLayerEditorLauncher
{
    public bool IsAvailable => false;

    public void Open(NeoProject project, int column, int row)
    {
    }
}
