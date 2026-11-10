using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using NeoSpritesWorkshop.App.Views;
using Xunit;

[assembly: AvaloniaTestApplication(typeof(NeoSpritesWorkshop.App.Tests.TestAppBuilder))]

namespace NeoSpritesWorkshop.App.Tests;

public static class TestAppBuilder
{
    public static Avalonia.AppBuilder BuildAvaloniaApp() =>
        Avalonia.AppBuilder.Configure<App>().UseHeadless(new Avalonia.Headless.AvaloniaHeadlessPlatformOptions());
}

public class SmokeTests
{
    [AvaloniaFact]
    public void MainWindowCanBeCreatedWithoutViewModel()
    {
        var window = new MainWindow();
        window.Show();
        Assert.Equal("NeoSprites Workshop", window.Title);
    }
}
