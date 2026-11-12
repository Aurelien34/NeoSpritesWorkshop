using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Captures;

namespace NeoSpritesWorkshop.App.Tests.Captures;

public sealed class CapturesPanelViewModelTests
{
    private static string CapturesDirectory(ShellTestHost host) =>
        host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game);

    private static CapturesPanelViewModel Panel(ShellTestHost host) => host.Services.GetRequiredService<CapturesPanelViewModel>();

    [AvaloniaFact]
    public void IsAnExplorerSectionThatNeedsAProject()
    {
        using var host = CaptureTestKit.CreateHost();
        var panel = Panel(host);

        Assert.Contains(host.Services.GetServices<IToolPanel>(), p => p is CapturesPanelViewModel);
        Assert.Equal(ToolPanelPlacement.Left, panel.Placement);
        Assert.False(panel.HasGame);
        Assert.True(panel.IsEmpty);
        Assert.False(panel.ImportCommand.CanExecute(null) && panel.HasGame);
    }

    [AvaloniaFact]
    public async Task ListsTheCapturesOfTheProjectGameWithThumbnails()
    {
        using var host = CaptureTestKit.CreateHost();
        var older = CaptureTestKit.WriteCapture(CapturesDirectory(host), frame: 1, time: new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero));
        var newer = CaptureTestKit.WriteCapture(CapturesDirectory(host), frame: 2, time: new DateTimeOffset(2026, 11, 2, 0, 0, 0, TimeSpan.Zero));
        var panel = Panel(host);

        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);

        Assert.True(panel.HasGame);
        Assert.Equal([newer, older], panel.Items.Select(i => i.Path));
        Assert.Equal(Loc.Format("Capture_FrameNumber", 2L), panel.Items[0].FrameText);
        await panel.ThumbnailTask;
        var thumbnail = panel.Items[0].Thumbnail!;
        Assert.Equal((80, 56), (thumbnail.Width, thumbnail.Height));

        host.Services.GetRequiredService<IProjectSession>().Close();
        Assert.Empty(panel.Items);
        Assert.False(panel.HasGame);
    }

    [AvaloniaFact]
    public void CapturesWrittenByThePluginAppearAutomatically()
    {
        using var host = CaptureTestKit.CreateHost();
        var panel = Panel(host);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        Assert.Empty(panel.Items);

        CaptureTestKit.WriteCapture(CapturesDirectory(host));

        PumpUntil(() => panel.Items.Count == 1);
    }

    [AvaloniaFact]
    public async Task DeleteAsksThenClosesTheDocumentAndRemovesTheFile()
    {
        using var host = CaptureTestKit.CreateHost();
        var path = CaptureTestKit.WriteCapture(CapturesDirectory(host));
        var panel = Panel(host);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var documents = host.Services.GetRequiredService<IDocumentService>();
        panel.OpenCommand.Execute(panel.Items[0]);
        Assert.NotNull(documents.Find(CaptureDocumentViewModel.GetDocumentId(path)));

        await panel.DeleteCommand.ExecuteAsync(panel.Items[0]); // cancelled
        Assert.True(File.Exists(path));

        host.Dialogs.Answers.Enqueue(0);
        await panel.DeleteCommand.ExecuteAsync(panel.Items[0]);

        Assert.False(File.Exists(path));
        Assert.Empty(panel.Items);
        Assert.Null(documents.Find(CaptureDocumentViewModel.GetDocumentId(path)));
    }

    [AvaloniaFact]
    public async Task RenameReopensTheOpenDocument()
    {
        using var host = CaptureTestKit.CreateHost();
        CaptureTestKit.WriteCapture(CapturesDirectory(host));
        var panel = Panel(host);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var documents = host.Services.GetRequiredService<IDocumentService>();
        var item = panel.Items[0];
        panel.OpenCommand.Execute(item);

        panel.BeginRenameCommand.Execute(item);
        Assert.True(item.IsRenaming);
        Assert.Equal(item.Name, item.EditName);
        item.EditName = "boss";
        await panel.CommitRenameCommand.ExecuteAsync(item);

        var expected = Path.Combine(CapturesDirectory(host), "boss.nscap");
        Assert.Equal(expected, Assert.Single(panel.Items).Path);
        Assert.Equal(expected, panel.SelectedItem?.Path);
        var doc = Assert.IsType<CaptureDocumentViewModel>(documents.ActiveDocument);
        Assert.Equal(expected, doc.FilePath);
        Assert.Single(documents.Documents, d => d is CaptureDocumentViewModel);
    }

    [AvaloniaFact]
    public async Task RenameToAnExistingNameShowsAnError()
    {
        using var host = CaptureTestKit.CreateHost();
        CaptureTestKit.WriteCapture(CapturesDirectory(host), frame: 1);
        var other = CaptureTestKit.WriteCapture(CapturesDirectory(host), frame: 2);
        var panel = Panel(host);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var item = panel.Items.First(i => i.Path != other);

        panel.BeginRenameCommand.Execute(item);
        item.EditName = Path.GetFileNameWithoutExtension(other);
        await panel.CommitRenameCommand.ExecuteAsync(item);

        Assert.Single(host.Dialogs.Messages);
        Assert.Equal(2, panel.Items.Count);
    }

    [AvaloniaFact]
    public async Task ImportsCapturesAndSelectsTheImportedOne()
    {
        var files = new FakeCaptureFileDialogs();
        using var host = CaptureTestKit.CreateHost(files: files);
        var panel = Panel(host);
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var outside = CaptureTestKit.NewTempDirectory();
        var good = CaptureTestKit.WriteCapture(outside);
        var bad = Path.Combine(outside, "bad.nscap");
        File.WriteAllText(bad, "not a capture");
        files.Imports.Enqueue([good, bad]);

        await panel.ImportCommand.ExecuteAsync(null);

        var item = Assert.Single(panel.Items);
        Assert.Same(item, panel.SelectedItem);
        Assert.Contains("bad.nscap", Assert.Single(host.Dialogs.Messages).Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void MameActionsOfTheShellAreTheCaptureService()
    {
        using var host = CaptureTestKit.CreateHost();

        var actions = host.Services.GetRequiredService<IMameActions>();

        Assert.Same(host.Services.GetRequiredService<CaptureMameService>(), actions);
        Assert.Same(actions, Panel(host).Mame);
    }

    private static void PumpUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            ShellTestHost.Pump();
            Thread.Sleep(20);
        }

        Assert.True(condition(), "Condition not reached");
    }
}
