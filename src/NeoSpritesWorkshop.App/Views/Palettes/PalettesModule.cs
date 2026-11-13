using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Views.Palettes;

/// <summary>Palette editor (T26): the "Palettes" panel of the bottom area and the fix palette launcher of T25.</summary>
public sealed class PalettesModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<IPaletteFileService, PaletteFileService>();
        services.AddToolPanel<PalettesPanelViewModel>();

        // "Edit palette…" of the fix layer editor (T25): replaces its placeholder (TryAdd there), the last registration wins.
        services.AddSingleton<IFixPaletteEditorLauncher, FixPaletteEditorLauncher>();
    }
}
