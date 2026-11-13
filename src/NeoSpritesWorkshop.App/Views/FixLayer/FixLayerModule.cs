using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Views.FixLayers;

/// <summary>
/// Fix layer editor (T25): the "Fix layer" document, its section of the explorer, and the launcher used by the scene
/// editor (double click on the fix layer). The document is created by <see cref="FixLayerEditorLauncher"/>.
/// </summary>
public sealed class FixLayerModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<FixLayerEditorLauncher>();

        // Replaces the placeholder of the scene module (TryAdd there): the last registration wins.
        services.AddSingleton<IFixLayerEditorLauncher>(sp => sp.GetRequiredService<FixLayerEditorLauncher>());

        // Placeholder until the palette editor (T26) registers its own with AddSingleton.
        services.TryAddSingleton<IFixPaletteEditorLauncher, NoFixPaletteEditorLauncher>();
        services.AddToolPanel<FixLayerPanelViewModel>();
    }
}
