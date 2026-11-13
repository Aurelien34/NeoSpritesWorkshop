using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Views.Palettes;

/// <summary>Palette editor (T26): the "Palettes" panel of the bottom area.</summary>
public sealed class PalettesModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<IPaletteFileService, PaletteFileService>();
        services.AddToolPanel<PalettesPanelViewModel>();
    }
}
