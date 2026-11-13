using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Project.Legacy;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Logging;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Settings;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels;

namespace NeoSpritesWorkshop.App.Services;

/// <summary>Options of the composition root.</summary>
public sealed class AppServicesOptions
{
    /// <summary>Directory of <c>settings.json</c>.</summary>
    public required string ConfigDirectory { get; init; }

    /// <summary>Directory of the rolling log files; null disables file logging (tests).</summary>
    public string? LogDirectory { get; init; }

    public StartupOptions Startup { get; init; } = StartupOptions.Empty;

    /// <summary>Pre-created settings service (Program reads the language before the UI starts).</summary>
    public ISettingsService? Settings { get; init; }

    /// <summary>Scan the application assembly for <see cref="IShellModule"/> implementations (default true).</summary>
    public bool DiscoverModules { get; init; } = true;

    /// <summary>Additional modules (tests).</summary>
    public IReadOnlyList<IShellModule> Modules { get; init; } = [];

    /// <summary>Last-chance overrides applied after every registration (tests: fakes).</summary>
    public Action<IServiceCollection>? Configure { get; init; }
}

/// <summary>Composition root of the application.</summary>
public static class AppServices
{
    public static ServiceProvider Build(AppServicesOptions options)
    {
        var services = new ServiceCollection();
        AddShell(services, options);

        var modules = new List<IShellModule>();
        if (options.DiscoverModules)
        {
            modules.AddRange(DiscoverModules(typeof(AppServices).Assembly));
        }

        modules.AddRange(options.Modules);
        foreach (var module in modules)
        {
            module.ConfigureServices(services);
        }

        options.Configure?.Invoke(services);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    private static void AddShell(IServiceCollection services, AppServicesOptions options)
    {
        var journal = new JournalSink();
        services.AddSingleton(journal);
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Debug);
            // Factory registrations: the container owns (and disposes) the providers.
            builder.Services.AddSingleton<ILoggerProvider>(_ => new JournalLoggerProvider(journal));
            if (options.LogDirectory is { } logDirectory)
            {
                builder.Services.AddSingleton<ILoggerProvider>(_ => new RollingFileLoggerProvider(logDirectory, LogLevel.Debug));
            }
        });

        services.AddSingleton(options.Startup);
        if (options.Settings is not null)
        {
            services.AddSingleton(options.Settings);
        }
        else
        {
            services.AddSingleton<ISettingsService>(sp =>
                new JsonSettingsService(options.ConfigDirectory, sp.GetRequiredService<ILogger<JsonSettingsService>>()));
        }

        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<IDialogService>(sp => sp.GetRequiredService<DialogService>());

        services.AddSingleton<DocumentService>();
        services.AddSingleton<IDocumentService>(sp => sp.GetRequiredService<DocumentService>());
        services.AddSingleton<IInspectorService, InspectorService>();
        services.AddSingleton<IStatusService, StatusService>();
        services.AddSingleton<IToolPanelService, ToolPanelService>();

        // Project session (T10c): v1 import/export wired, format of origin kept on save (README D10).
        services.AddSingleton(_ => DefaultProjectSerializer.Create());
        services.AddSingleton<IProjectSession, ProjectSession>();

        // TODO(T14): replace by the NeoGeo.Mame implementations.
        services.AddSingleton<MameLocation>();
        services.AddSingleton<IMameService, StubMameService>();
        services.AddSingleton<IMameActions, StubMameActions>();

        services.AddSingleton(sp => new ViewLocator(sp, sp.GetServices<ViewRegistration>()));
        services.AddSingleton<MainWindowViewModel>();

        services.AddToolPanel<ProjectExplorerPanelViewModel>();
        services.AddToolPanel<JournalPanelViewModel>();
    }

    internal static IEnumerable<IShellModule> DiscoverModules(Assembly assembly) =>
        assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IShellModule).IsAssignableFrom(t)
                        && t.GetConstructor(Type.EmptyTypes) is not null)
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .Select(t => (IShellModule)Activator.CreateInstance(t)!);
}
