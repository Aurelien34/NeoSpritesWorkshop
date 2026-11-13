using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Capture;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Captures;
using NeoSpritesWorkshop.App.Views.Captures;

namespace NeoSpritesWorkshop.App.Tests.Captures;

/// <summary>T30 (D12): the capture document warns when the frame was modified while it was displayed.</summary>
public sealed class CaptureRasterWarningTests
{
    [AvaloniaFact]
    public async Task ACaptureWithMidFrameWritesShowsTheBanner()
    {
        var (window, doc, banner) = await OpenAsync(new MidFrameWrites(159, 2, 63, 222));
        using (window)
        {
            Assert.True(banner.IsVisible);
            Assert.Equal(doc.RasterWarning, banner.Text);
            Assert.Contains("161", doc.RasterWarning);
            Assert.Contains("63", doc.RasterWarning);
            Assert.Contains("222", doc.RasterWarning);
            Assert.Contains("159", doc.RasterWarningDetails);
            Assert.Equal(doc.RasterWarningDetails, ToolTip.GetTip(banner));
        }
    }

    [AvaloniaFact]
    public async Task ACaptureWithoutMidFrameWritesHasNoBanner()
    {
        var (window, doc, banner) = await OpenAsync(null);
        using (window)
        {
            Assert.False(banner.IsVisible);
            Assert.Null(doc.RasterWarning);
            Assert.Null(doc.RasterWarningDetails);
        }
    }

    private static async Task<(ShellTestHost Host, CaptureDocumentViewModel Doc, TextBlock Banner)> OpenAsync(MidFrameWrites? writes)
    {
        var host = CaptureTestKit.CreateHost();
        var directory = host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game);
        Directory.CreateDirectory(directory);
        var capture = CaptureTestKit.CreateCapture();
        capture = new FrameCapture(capture.Meta with { MidFrameWrites = writes }, capture.VideoState);
        var path = Path.Combine(directory, CaptureFile.GetFileName(capture.Meta));
        CaptureFile.Write(capture, path);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var window = host.ShowWindow();
        var doc = host.Services.GetRequiredService<CapturesPanelViewModel>().OpenCapture(path);
        await doc.LoadTask;
        ShellTestHost.Pump();
        var view = window.FindDescendant<CaptureDocumentView>();
        Assert.NotNull(view);
        return (host, doc, view.FindControl<TextBlock>("RasterBanner")!);
    }
}
