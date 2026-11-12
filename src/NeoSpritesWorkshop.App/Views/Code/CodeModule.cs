using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.ViewModels.Code;

namespace NeoSpritesWorkshop.App.Views.Code;

/// <summary>Generated code view (T27): the "Generated code" panel of the bottom area.</summary>
public sealed class CodeModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.TryAddSingleton<ICodeFileService, CodeFileService>();
        services.AddToolPanel<CodePanelViewModel>();
    }
}
