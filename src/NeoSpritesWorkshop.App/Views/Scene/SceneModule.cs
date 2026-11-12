using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Views.Scenes;

/// <summary>
/// Scene editor (T23): "Scenes" section of the explorer, scene documents, status bar budgets.
/// Scene documents take their scene: created by <c>ActivatorUtilities</c> (<see cref="ScenesPanelViewModel.OpenScene"/>), not registered.
/// The capture services it uses (<c>ICaptureRomProvider</c>, <c>ICaptureSceneTarget</c>) are registered by <c>CapturesModule</c> (T22).
/// </summary>
public sealed class SceneModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        // Placeholder until the fix layer editor (T25) registers its own launcher with AddSingleton: TryAdd here, so
        // T25's registration wins whatever the module order.
        services.TryAddSingleton<IFixLayerEditorLauncher, NoFixLayerEditorLauncher>();
        services.TryAddSingleton<SceneStatusMonitor>();
        services.AddToolPanel<ScenesPanelViewModel>();
    }
}
