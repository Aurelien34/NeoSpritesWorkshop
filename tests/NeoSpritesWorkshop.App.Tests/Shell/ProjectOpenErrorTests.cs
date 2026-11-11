using Avalonia.Headless.XUnit;

namespace NeoSpritesWorkshop.App.Tests.Shell;

public sealed class ProjectOpenErrorTests
{
    [AvaloniaTheory]
    [InlineData("{\"format\":\"neosprites-project\",\"version\":3}", "newer version")]
    [InlineData("{\"something\":\"else\"}", "not a NeoSprites project")]
    [InlineData("not json at all", "bad.ngp")]
    public async Task InvalidProjectFileShowsTheFormatErrorInsteadOfCrashing(string content, string expected)
    {
        using var host = new ShellTestHost();
        host.ShowWindow();
        var vm = host.ViewModel;
        Directory.CreateDirectory(host.ConfigDirectory);
        var path = Path.Combine(host.ConfigDirectory, "bad.ngp");
        File.WriteAllText(path, content);

        Assert.False(await vm.OpenProjectFileAsync(path, confirmed: true));

        var message = Assert.Single(host.Dialogs.Messages).Message;
        Assert.Contains(expected, message, StringComparison.Ordinal);
        Assert.False(vm.Session.HasProject);
        Assert.DoesNotContain(path, host.Settings.Current.RecentProjects);
    }

    [AvaloniaFact]
    public async Task CorruptZlibFileShowsAMessage()
    {
        using var host = new ShellTestHost();
        host.ShowWindow();
        Directory.CreateDirectory(host.ConfigDirectory);
        var path = Path.Combine(host.ConfigDirectory, "corrupt.ngp");
        File.WriteAllBytes(path, [0x78, 0x9C, 0xFF, 0xFF, 0x00, 0x13]);

        Assert.False(await host.ViewModel.OpenProjectFileAsync(path, confirmed: true));
        Assert.Contains("zlib", Assert.Single(host.Dialogs.Messages).Message, StringComparison.Ordinal);
        Assert.False(host.ViewModel.Session.HasProject);
    }

    [AvaloniaFact]
    public async Task FailedOpenKeepsTheCurrentProject()
    {
        using var host = new ShellTestHost();
        host.ShowWindow();
        var vm = host.ViewModel;
        vm.Session.New("mslug", "Metal Slug");
        var project = vm.Session.Project;
        Directory.CreateDirectory(host.ConfigDirectory);
        var path = Path.Combine(host.ConfigDirectory, "future.ngp");
        File.WriteAllText(path, "{\"format\":\"neosprites-project\",\"version\":99}");

        Assert.False(await vm.OpenProjectFileAsync(path, confirmed: true));
        Assert.Contains("newer version", Assert.Single(host.Dialogs.Messages).Message, StringComparison.Ordinal);
        Assert.Same(project, vm.Session.Project);
    }
}
