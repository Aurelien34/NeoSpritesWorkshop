using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Shell;

namespace NeoSpritesWorkshop.App.Tests.Captures;

/// <summary>What the MAME actions do when MAME cannot run (the launch itself is checked by hand, see the T22 sheet).</summary>
public sealed class CaptureMameServiceTests
{
    private static ShellTestHost CreateHost(string? mameDirectory) =>
        new(configureSettings: s => s.MameDirectory = mameDirectory, configureServices: s =>
        {
            s.AddSingleton<ICaptureRomProvider>(new FakeRomProvider());
            s.AddSingleton<ICaptureFileDialogs>(new FakeCaptureFileDialogs());
        });

    [AvaloniaFact]
    public async Task LaunchWithoutProjectExplainsWhatToDo()
    {
        using var host = CreateHost(null);
        var mame = host.Services.GetRequiredService<CaptureMameService>();

        await mame.LaunchAsync();

        Assert.Equal(MameRunState.Stopped, mame.State);
        Assert.Equal(Loc.Get("Capture_NoProjectGame"), Assert.Single(host.Dialogs.Messages).Message);
    }

    [AvaloniaFact]
    public async Task LaunchWithoutMameExplainsHowToConfigureIt()
    {
        using var host = CreateHost(Path.Combine(Path.GetTempPath(), "nsw-tests", "no-mame-" + Guid.NewGuid().ToString("N")));
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var mame = host.Services.GetRequiredService<CaptureMameService>();

        await mame.LaunchAsync();

        Assert.False(mame.IsRunning);
        Assert.Equal(Loc.Get("Capture_NoMame"), Assert.Single(host.Dialogs.Messages).Message);
    }

    [AvaloniaFact]
    public async Task CaptureWithoutMameAsksToLaunchItFirst()
    {
        using var host = CreateHost(null);
        var mame = host.Services.GetRequiredService<CaptureMameService>();

        await mame.CaptureAsync();

        Assert.Equal(Loc.Get("Capture_LaunchMameFirst"), host.Services.GetRequiredService<IStatusService>().Message);
        Assert.Empty(host.Dialogs.Messages);
    }

    [AvaloniaFact]
    public void DefaultsAndStateText()
    {
        using var host = CreateHost(null);
        var mame = host.Services.GetRequiredService<CaptureMameService>();

        Assert.True(mame.LaunchWindowed);
        Assert.False(mame.LaunchDebug);
        Assert.False(mame.IsPluginAlive);
        Assert.False(mame.IsDumping);
        Assert.Contains("MAME", mame.StateText, StringComparison.Ordinal);
        Assert.Null(mame.ProjectGame);

        host.Services.GetRequiredService<IProjectSession>().New("PBobbleN", null);
        Assert.Equal("pbobblen", mame.ProjectGame);
    }
}
