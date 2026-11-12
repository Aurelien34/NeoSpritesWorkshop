using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Export;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Code;

namespace NeoSpritesWorkshop.App.Tests.Code;

public sealed class CodePanelViewModelTests
{
    private static readonly ExportSettings DemoSettings = new() { Prefix = "demo", SpritePaletteBase = 16 };

    private static async Task<string> OpenAsync(ShellTestHost host, NeoProject project, string name = "demo")
    {
        var path = Path.Combine(host.ConfigDirectory, name + ".ngp");
        Directory.CreateDirectory(host.ConfigDirectory);
        new ProjectSerializer().Save(project, path, ProjectFileFormat.V2);
        await host.Services.GetRequiredService<IProjectSession>().OpenAsync(path);
        return path;
    }

    [AvaloniaFact]
    public void WithoutProjectThePanelExplainsWhatToDo()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);

        Assert.False(panel.HasProject);
        Assert.Equal(string.Empty, panel.Text);
        Assert.NotNull(panel.Notice);
        Assert.Equal(ToolPanelPlacement.Bottom, panel.Placement);
        Assert.Equal(0, panel.Order);
        Assert.Contains(host.Services.GetServices<IToolPanel>(), p => ReferenceEquals(p, panel));
    }

    [AvaloniaFact]
    public async Task OpeningAProjectGeneratesItsCodeAndLoadsItsOptions()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var project = CodeTestKit.CreateProject(3);
        project.Export.Prefix = "pre";
        project.Export.Scb3 = false;
        await OpenAsync(host, project);
        await panel.WaitForIdleAsync();

        Assert.True(panel.HasProject);
        Assert.Null(panel.Notice);
        Assert.Equal("pre", panel.Prefix);
        Assert.False(panel.Scb3);
        Assert.Contains("preFixPalettes_start:", panel.Text);
        Assert.DoesNotContain("scb3", panel.Text);
        Assert.NotEmpty(panel.Blocks);
        Assert.Equal(["scene"], panel.Scenes.Select(s => s.Name));
        Assert.Equal(new CodeBudgets(3, 380, 1, 240), panel.Result.Budgets);
    }

    [AvaloniaFact]
    public async Task ChangingAnOptionIsStoredInTheProjectAsOneUndoableStepAndRegenerates()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        await OpenAsync(host, CodeTestKit.CreateProject(2));
        await panel.WaitForIdleAsync();
        var session = host.Services.GetRequiredService<IProjectSession>();
        Assert.False(session.IsModified);

        panel.Prefix = "a";
        panel.Prefix = "ab";
        panel.Scb4 = false;
        await panel.WaitForIdleAsync();

        Assert.Equal("ab", session.Project!.Export.Prefix);
        Assert.False(session.Project.Export.Scb4);
        Assert.True(session.IsModified);
        Assert.Contains("abFixPalettes_start:", panel.Text);
        Assert.DoesNotContain("scb4", panel.Text);

        // Undo (the typing of the prefix is merged in one step): the controls and the code follow.
        Assert.True(session.UndoStack.Undo());
        Assert.True(panel.Scb4);
        Assert.Equal("ab", panel.Prefix);
        Assert.True(session.UndoStack.Undo());
        Assert.Equal(string.Empty, panel.Prefix);
        await panel.WaitForIdleAsync();
        Assert.Contains("demoFixPalettes_start:", panel.Text);
        Assert.False(session.IsModified);
    }

    [AvaloniaFact]
    public async Task EditingTheProjectRegeneratesTheCodeOnceAfterTheDelay()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        panel.Delay = TimeSpan.FromMilliseconds(150);
        await OpenAsync(host, CodeTestKit.CreateProject(1));
        await panel.WaitForIdleAsync();
        var before = panel.Text;
        var changes = 0;
        panel.CodeChanged += (_, _) => changes++;

        var session = host.Services.GetRequiredService<IProjectSession>();
        var scene = session.Project!.Scenes[0];
        session.UndoStack.Execute(new AddObjectsCommand(scene, [scene.Objects[0].Clone(newId: true)]));
        session.UndoStack.Execute(new MoveObjectsCommand(scene, [scene.Objects[0]], 8, 0));
        Assert.Equal(before, panel.Text);   // still waiting
        await panel.WaitForIdleAsync();

        Assert.NotEqual(before, panel.Text);
        Assert.Equal(1, changes);
        Assert.Equal(AsmExporter.Export(session.Project, scene.Id, DemoSettings), panel.Text);
    }

    [AvaloniaFact]
    public async Task TheSceneToExportIsChosenAndRemembered()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var project = CodeTestKit.CreateProject(1);
        var second = new Scene { Name = "second" };
        second.Objects.Add(project.Scenes[0].Objects[0].Clone(newId: true));
        second.Objects.Add(project.Scenes[0].Objects[0].Clone(newId: true));
        project.Scenes.Add(second);
        await OpenAsync(host, project);
        await panel.WaitForIdleAsync();
        Assert.Equal("scene", panel.SelectedScene!.Name);
        var firstText = panel.Text;

        panel.SelectedScene = panel.Scenes[1];
        await panel.WaitForIdleAsync();

        Assert.NotEqual(firstText, panel.Text);
        Assert.Equal(second.Id, CodeExportOptions.Read(host.Services.GetRequiredService<IProjectSession>().Project!).SceneId);
        Assert.Equal(2, panel.Result.Budgets!.Sprites);
    }

    [AvaloniaFact]
    public async Task OverBudgetStillGeneratesAndReportsDiagnostics()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var project = CodeTestKit.CreateProject(objects: 7, tiles: 1, distinctPalettes: 7);
        project.Export.SpritePaletteBase = 250;
        await OpenAsync(host, project);
        await panel.WaitForIdleAsync();

        Assert.NotEqual(string.Empty, panel.Text);
        Assert.True(panel.IsOverBudget);
        Assert.Contains(panel.Diagnostics, d => d.Code == "NSP011");
    }

    [AvaloniaFact]
    public async Task BlockNavigationIsRaisedForTheChosenBlockOnly()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        await OpenAsync(host, CodeTestKit.CreateProject(2));
        await panel.WaitForIdleAsync();
        var requested = new List<CodeBlockInfo>();
        panel.BlockNavigationRequested += (_, b) => requested.Add(b);
        var chosen = panel.Blocks[2];

        panel.SelectedBlock = chosen;
        Assert.Equal([chosen], requested);

        // The list is rebuilt by a regeneration: no navigation, selection cleared.
        panel.Scb1 = false;
        await panel.WaitForIdleAsync();
        Assert.Single(requested);
        Assert.Null(panel.SelectedBlock);
    }

    [AvaloniaFact]
    public async Task ExportWritesTheFileOfTheProjectAndRemembersAChosenPath()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, files) = CodeTestKit.GetPanel(host);
        await OpenAsync(host, CodeTestKit.CreateProject(2));
        await panel.WaitForIdleAsync();
        var target = Path.Combine(host.ConfigDirectory, "gen", "out.s");

        // No output path yet: asks for one and remembers it, relative to the project file.
        files.SavePaths.Enqueue(target);
        await panel.ExportCommand.ExecuteAsync(null);

        Assert.Equal(Path.Combine("gen", "out.s"), panel.OutputPath);
        Assert.Equal(panel.Text, await File.ReadAllTextAsync(target));
        Assert.Equal(target, panel.ResolvedOutputPath);
        Assert.False((await File.ReadAllBytesAsync(target)).AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]));

        // With a path: no question, the file is overwritten with the current code.
        File.Delete(target);
        panel.Prefix = "zz";
        await panel.ExportCommand.ExecuteAsync(null);
        Assert.Contains("zzFixPalettes_start:", await File.ReadAllTextAsync(target));
        Assert.Empty(files.SavePaths);
    }

    [AvaloniaFact]
    public async Task SaveAsCopyAllAndOpenFolderUseTheFileService()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, files) = CodeTestKit.GetPanel(host);
        await OpenAsync(host, CodeTestKit.CreateProject(1));
        await panel.WaitForIdleAsync();
        var target = Path.Combine(host.ConfigDirectory, "copy.s");

        files.SavePaths.Enqueue(target);
        await panel.SaveAsCommand.ExecuteAsync(null);
        Assert.Equal(panel.Text, await File.ReadAllTextAsync(target));
        Assert.Equal(string.Empty, panel.OutputPath);   // "Save as" does not change the project

        await panel.CopyAllCommand.ExecuteAsync(null);
        Assert.Equal(panel.Text, files.Clipboard);

        await panel.OpenFolderCommand.ExecuteAsync(null);
        Assert.Equal([host.ConfigDirectory], files.OpenedFolders);

        files.SavePaths.Enqueue(null);
        File.Delete(target);
        await panel.SaveAsCommand.ExecuteAsync(null);
        Assert.False(File.Exists(target));
    }

    [AvaloniaFact]
    public async Task ExportOnSaveWritesTheFileWhenTheProjectIsSaved()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        var path = await OpenAsync(host, CodeTestKit.CreateProject(1));
        await panel.WaitForIdleAsync();
        var session = host.Services.GetRequiredService<IProjectSession>();
        var target = Path.Combine(host.ConfigDirectory, "auto.s");

        panel.OutputPath = "auto.s";
        panel.ExportOnSave = true;
        await panel.WaitForIdleAsync();
        Assert.False(File.Exists(target));   // editing alone does not export
        Assert.True(session.IsModified);

        await session.SaveAsync(path);
        for (var i = 0; i < 100 && !File.Exists(target); i++)
        {
            await Task.Delay(20);
            ShellTestHost.Pump();
        }

        Assert.True(File.Exists(target));
        Assert.Equal(AsmExporter.Export(session.Project!, session.Project!.Scenes[0].Id, DemoSettings), await File.ReadAllTextAsync(target));
        Assert.True(CodeExportOptions.Read(new ProjectSerializer().Load(path).Project).ExportOnSave);   // stored in the file

        // Saving an unchanged project exports again (Saved event, not the modified flag).
        File.Delete(target);
        Assert.False(session.IsModified);
        await session.SaveAsync(path);
        for (var i = 0; i < 100 && !File.Exists(target); i++)
        {
            await Task.Delay(20);
            ShellTestHost.Pump();
        }

        Assert.True(File.Exists(target));

        // Off: saving writes nothing.
        File.Delete(target);
        panel.ExportOnSave = false;
        await session.SaveAsync(path);
        await Task.Delay(100);
        Assert.False(File.Exists(target));
    }

    [AvaloniaFact]
    public async Task AFailedWriteIsReportedInADialog()
    {
        using var host = CodeTestKit.CreateHost();
        var (panel, _) = CodeTestKit.GetPanel(host);
        await OpenAsync(host, CodeTestKit.CreateProject(1));
        await panel.WaitForIdleAsync();
        await File.WriteAllTextAsync(Path.Combine(host.ConfigDirectory, "blocker"), "x");

        panel.OutputPath = Path.Combine("blocker", "out.s");
        await panel.ExportCommand.ExecuteAsync(null);

        Assert.Single(host.Dialogs.Messages);
    }
}
