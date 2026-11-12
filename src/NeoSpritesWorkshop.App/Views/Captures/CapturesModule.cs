using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.ViewModels.Captures;

namespace NeoSpritesWorkshop.App.Views.Captures;

/// <summary>
/// Capture view (T22): MAME launch and capture actions of the toolbar, "Captures" section of the explorer and
/// read-only capture documents.
/// </summary>
public sealed class CapturesModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<CapturePaths>();
        services.TryAddSingleton<ICaptureTrash, CaptureTrash>();
        services.TryAddSingleton<ICaptureLibrary, CaptureLibrary>();
        services.TryAddSingleton<ICaptureRomProvider, CaptureRomProvider>();
        services.TryAddSingleton<ICaptureFileDialogs, CaptureFileDialogs>();
        services.TryAddSingleton<ICaptureSceneTarget, CaptureSceneTarget>();

        // Replaces the placeholder toolbar actions of the shell (the last registration wins).
        services.TryAddSingleton<CaptureMameService>();
        services.AddSingleton<IMameActions>(sp => sp.GetRequiredService<CaptureMameService>());

        // Explorer section. Capture documents take their file path: created by ActivatorUtilities, not registered.
        services.AddToolPanel<CapturesPanelViewModel>();
    }
}
