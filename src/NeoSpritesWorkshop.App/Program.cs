using Avalonia;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Settings;

namespace NeoSpritesWorkshop.App;

internal static class Program
{
    /// <summary>
    /// Entry point. Command line compatible with the legacy tool (README D10):
    /// <c>NeoSpritesWorkshop [&lt;MAME dir&gt;] [&lt;project.ngp&gt;]</c>.
    /// </summary>
    [STAThread]
    public static void Main(string[] args)
    {
        // The language is applied before any UI is created (changing it requires a restart).
        var settings = new JsonSettingsService(AppPaths.ConfigDirectory);
        Loc.ApplyCulture(settings.Current.Language);

        App.StartupServicesOptions = new AppServicesOptions
        {
            ConfigDirectory = AppPaths.ConfigDirectory,
            LogDirectory = AppPaths.LogDirectory,
            Startup = StartupOptions.Parse(args),
            Settings = settings,
        };

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
