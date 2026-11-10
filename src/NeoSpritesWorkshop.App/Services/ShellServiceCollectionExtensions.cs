using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.Services;

/// <summary>
/// A feature module (T22–T27) registers its services, panels and views here. Every non-abstract
/// implementation with a parameterless constructor found in the application assembly is applied
/// automatically at startup (see <see cref="AppServices"/>): adding a feature never requires editing the shell.
/// </summary>
public interface IShellModule
{
    void ConfigureServices(IServiceCollection services);
}

/// <summary>Registration helpers for the shell extension points.</summary>
public static class ShellServiceCollectionExtensions
{
    /// <summary>Registers a singleton tool panel (left explorer section or bottom tab).</summary>
    public static IServiceCollection AddToolPanel<TPanel>(this IServiceCollection services)
        where TPanel : class, IToolPanel
    {
        services.TryAddSingleton<TPanel>();
        services.AddSingleton<IToolPanel>(sp => sp.GetRequiredService<TPanel>());
        return services;
    }

    /// <summary>Registers a document view model type, created with <c>GetRequiredService</c> (transient).</summary>
    public static IServiceCollection AddDocument<TDocument>(this IServiceCollection services)
        where TDocument : class, IDocumentViewModel
    {
        services.TryAddTransient<TDocument>();
        return services;
    }

    /// <summary>
    /// Maps a view model type to a view type explicitly (when the naming convention does not apply).
    /// The view is created through the container, so it may take constructor dependencies.
    /// </summary>
    public static IServiceCollection AddView<TViewModel, TView>(this IServiceCollection services)
        where TView : Control
    {
        services.AddSingleton(new ViewRegistration(typeof(TViewModel), typeof(TView)));
        services.TryAddTransient<TView>();
        return services;
    }
}
