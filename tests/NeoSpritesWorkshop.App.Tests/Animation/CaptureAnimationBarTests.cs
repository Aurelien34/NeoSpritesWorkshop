using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Controls.AnimationBar;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Captures;
using NeoSpritesWorkshop.App.Views.Captures;

namespace NeoSpritesWorkshop.App.Tests.Animation;

/// <summary>The capture view hosts the shared animation bar (T24), speed read only, from the capture's registers.</summary>
public sealed class CaptureAnimationBarTests
{
    [AvaloniaFact]
    public async Task TheCaptureViewUsesTheSharedBarWithTheCaptureSettings()
    {
        using var host = CaptureTestKit.CreateHost();
        var path = CaptureTestKit.WriteCapture(host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game));
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var window = host.ShowWindow();
        var doc = host.Services.GetRequiredService<CapturesPanelViewModel>().OpenCapture(path);
        await doc.LoadTask;
        ShellTestHost.Pump();

        var bar = window.FindDescendant<CaptureDocumentView>()!.FindDescendant<AnimationBar>();
        Assert.NotNull(bar);
        Assert.Same(doc.Animation, bar.DataContext);
        Assert.False(doc.Animation.CanEditSpeed);
        Assert.False(doc.Animation.CanHighlight);
        Assert.Equal(doc.HasAutoAnimation, doc.Animation.IsEnabled);
        Assert.Equal(doc.AnimationPeriod, doc.Animation.Period);
        Assert.Equal(doc.AnimationCounter, doc.Animation.Counter);
        Assert.Same(doc.Animation.TogglePlayCommand, doc.TogglePlayCommand);
    }
}
