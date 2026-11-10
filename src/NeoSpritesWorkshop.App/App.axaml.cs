using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.ViewModels;
using NeoSpritesWorkshop.App.Views;

namespace NeoSpritesWorkshop.App;

public partial class App : Application
{
    /// <summary>Composition options prepared by <see cref="Program"/> (null in headless tests).</summary>
    internal static AppServicesOptions? StartupServicesOptions { get; set; }

    /// <summary>The application container (null until the desktop lifetime starts).</summary>
    public ServiceProvider? Services { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && StartupServicesOptions is { } options)
        {
            Services = AppServices.Build(options);
            var logger = Services.GetRequiredService<ILogger<App>>();
            logger.LogInformation("NeoSprites Workshop {Version} started ({Os}, {Culture})",
                typeof(App).Assembly.GetName().Version, Environment.OSVersion, System.Globalization.CultureInfo.CurrentUICulture.Name);
            HookUnhandledExceptions(logger);

            var window = CreateMainWindow(Services);
            desktop.MainWindow = window;
            desktop.Exit += (_, _) => Services.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Creates the main window wired to the container (also used by the headless tests).</summary>
    public static MainWindow CreateMainWindow(IServiceProvider services)
    {
        var vm = services.GetRequiredService<MainWindowViewModel>();
        var window = new MainWindow(vm, services.GetRequiredService<ViewLocator>());
        services.GetRequiredService<DialogService>().Owner = window;
        return window;
    }

    private static void HookUnhandledExceptions(ILogger logger)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            logger.LogCritical(e.ExceptionObject as Exception, "Unhandled exception");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            logger.LogError(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            logger.LogError(e.Exception, "Unhandled UI exception");
            e.Handled = true;
        };
    }
}
