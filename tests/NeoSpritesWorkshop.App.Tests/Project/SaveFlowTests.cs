using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Project.Legacy;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Logging;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels;

namespace NeoSpritesWorkshop.App.Tests.Project;

/// <summary>Real project session through the main window: open, save (README D10), convert, Save As, dirty flag.</summary>
public sealed class SaveFlowTests : IDisposable
{
    private const int SaveV1 = 0;
    private const int ConvertToV2 = 1;
    private const int SaveAsFromPrompt = 2;
    private const int Cancel = 3;

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));

    public SaveFlowTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [AvaloniaFact]
    public async Task SavingAnUnchangedV1ProjectRewritesItAsV1InPlace()
    {
        var path = WriteV1("wip.ngp");
        var original = File.ReadAllBytes(path);
        using var host = OpenHost(path, out var vm);

        host.Dialogs.Answers.Enqueue(SaveV1);
        Assert.True(await vm.SaveAsync(saveAs: false));

        // Save / Convert to v2… / Save As… / Cancel, Save first (default); no data loss for an unchanged import.
        Assert.Equal([Loc.Get("SaveV1_Save"), Loc.Get("SaveV1_ConvertToV2"), Loc.Get("SaveV1_SaveAs"), Loc.Get("Common_Cancel")], Assert.Single(host.Dialogs.Choices));
        Assert.DoesNotContain(Loc.Format("SaveV1_DataLoss", string.Empty).Trim(), host.Dialogs.Questions[0], StringComparison.Ordinal);
        Assert.Empty(host.Dialogs.SavePickerTitles); // same place, no picker
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix)); // same v1 content: file left untouched
        Assert.Equal(ProjectFileFormat.V1, vm.Session.FileFormat);
        Assert.False(vm.Session.IsModified);
    }

    [AvaloniaFact]
    public async Task EditUndoneBeforeSavingLeavesTheV1FileUntouched()
    {
        var path = WriteV1("wip.ngp");
        var original = File.ReadAllBytes(path);
        var stamp = File.GetLastWriteTimeUtc(path).AddMinutes(-5);
        File.SetLastWriteTimeUtc(path, stamp);
        using var host = OpenHost(path, out var vm);
        var scene = vm.Session.Project!.Scenes[0];
        vm.Session.UndoStack.Execute(new MoveObjectsCommand(scene, [scene.Objects[1]], 0, 4));
        vm.Session.UndoStack.Undo();
        vm.Session.UndoStack.Redo();
        vm.Session.UndoStack.Execute(new MoveObjectsCommand(scene, [scene.Objects[1]], 0, -4));
        Assert.True(vm.Session.IsModified);

        host.Dialogs.Answers.Enqueue(SaveV1);
        Assert.True(await vm.SaveAsync(saveAs: false));

        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix));
        Assert.False(vm.Session.IsModified);
    }

    [AvaloniaFact]
    public async Task EditThroughTheUndoStackMarksTheProjectModifiedUntilSaved()
    {
        var path = WriteV1("wip.ngp");
        using var host = OpenHost(path, out var vm);
        var session = vm.Session;
        var changes = new List<string?>();
        session.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        Assert.False(session.IsModified);
        Assert.DoesNotContain("•", vm.WindowTitle, StringComparison.Ordinal);

        var obj = session.Project!.Scenes[0].Objects[0];
        session.UndoStack.Execute(new MoveObjectsCommand(session.Project.Scenes[0], [obj], 8, 0));
        Assert.True(session.IsModified);
        Assert.Contains(nameof(session.IsModified), changes);
        Assert.Contains("•", vm.WindowTitle, StringComparison.Ordinal);
        Assert.True(vm.UndoCommand.CanExecute(null));

        Assert.True(session.UndoStack.Undo());
        Assert.False(session.IsModified);
        Assert.True(session.UndoStack.Redo());
        Assert.True(session.IsModified);

        // Closing asks; Save writes v1 in place.
        host.Dialogs.Answers.Enqueue((int)SaveChangesChoice.Save);
        host.Dialogs.Answers.Enqueue(SaveV1);
        Assert.True(await vm.ConfirmDiscardOrSaveAsync());
        Assert.False(session.IsModified);
        Assert.Equal(2, host.Dialogs.Questions.Count);

        Assert.True(File.Exists(path + ProjectSerializer.V1BackupSuffix)); // first real rewrite: original kept
        var reloaded = DefaultProjectSerializer.Create().Load(path).Project;
        Assert.Equal(ProjectFileFormat.V1, reloaded.FileFormat);
        Assert.Equal(obj.X, reloaded.Scenes[0].Objects[0].X);

        // Undoing past the save point makes it modified again.
        Assert.True(session.UndoStack.Undo());
        Assert.True(session.IsModified);
    }

    [AvaloniaFact]
    public async Task SavingAsV1WarnsAboutDataLossAndCanBeCancelled()
    {
        var path = WriteV1("wip.ngp");
        var original = File.ReadAllBytes(path);
        using var host = OpenHost(path, out var vm);
        vm.Session.UndoStack.Execute(new AddPaletteCommand(new Palette(new ushort[16]), "my palette"));

        host.Dialogs.Answers.Enqueue(Cancel);
        Assert.False(await vm.SaveAsync(saveAs: false));

        var question = Assert.Single(host.Dialogs.Questions);
        Assert.Contains(LegacyDiagnostics.PaletteNames, question, StringComparison.Ordinal);
        Assert.Contains("palette names", question, StringComparison.Ordinal);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.True(vm.Session.IsModified);

        // Saving anyway writes v1 (the name is lost) and reports the same loss in the journal.
        host.Dialogs.Answers.Enqueue(SaveV1);
        Assert.True(await vm.SaveAsync(saveAs: false));
        Assert.Equal(ProjectFileFormat.V1, ProjectFiles.FormatOf(path));
        Assert.Contains(host.Services.GetRequiredService<JournalSink>().Entries, e => e.Message.Contains(LegacyDiagnostics.PaletteNames, StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task V1SaveIsConfirmedOnlyOnceUnlessNewDataLossAppears()
    {
        var path = WriteV1("wip.ngp");
        using var host = OpenHost(path, out var vm);
        var scene = vm.Session.Project!.Scenes[0];

        host.Dialogs.Answers.Enqueue(SaveV1);
        Assert.True(await vm.SaveAsync(saveAs: false));
        Assert.Single(host.Dialogs.Questions);

        // Later saves of the same document: no question, written as v1.
        vm.Session.UndoStack.Execute(new MoveObjectsCommand(scene, [scene.Objects[0]], 8, 0));
        Assert.True(await vm.SaveAsync(saveAs: false));
        Assert.Single(host.Dialogs.Questions);
        Assert.Equal(ProjectFileFormat.V1, ProjectFiles.FormatOf(path));
        Assert.False(vm.Session.IsModified);

        // A data loss not shown at confirmation time asks again.
        vm.Session.UndoStack.Execute(new AddPaletteCommand(new Palette(new ushort[16]), "my palette"));
        host.Dialogs.Answers.Enqueue(SaveV1);
        Assert.True(await vm.SaveAsync(saveAs: false));
        Assert.Equal(2, host.Dialogs.Questions.Count);
        Assert.Contains(LegacyDiagnostics.PaletteNames, host.Dialogs.Questions[1], StringComparison.Ordinal);

        // That loss is now acknowledged: the next save does not ask.
        vm.Session.UndoStack.Execute(new MoveObjectsCommand(scene, [scene.Objects[0]], -8, 0));
        Assert.True(await vm.SaveAsync(saveAs: false));
        Assert.Equal(2, host.Dialogs.Questions.Count);
    }

    [AvaloniaFact]
    public async Task SaveAsFromTheV1PromptAsksTheFormatAgain()
    {
        var path = WriteV1("wip.ngp");
        var copy = Path.Combine(_dir, "copy.ngp");
        using var host = OpenHost(path, out var vm);

        host.Dialogs.Answers.Enqueue(SaveAsFromPrompt);
        host.Dialogs.Answers.Enqueue(0); // Save As format: v1 first for a v1 document
        host.Dialogs.SavePaths.Enqueue(copy);
        Assert.True(await vm.SaveAsync(saveAs: false));

        Assert.Equal(2, host.Dialogs.Questions.Count);
        Assert.Equal(ProjectFileFormat.V1, ProjectFiles.FormatOf(copy));

        // The menu's Save As always asks the format, even after a confirmed v1 save.
        host.Dialogs.Answers.Enqueue(2); // Save As dialog: v1 / v2 / Cancel
        Assert.False(await vm.SaveAsync(saveAs: true));
        Assert.Equal(3, host.Dialogs.Questions.Count);
    }

    [AvaloniaFact]
    public async Task ConvertToV2InPlaceKeepsAV1Backup()
    {
        var path = WriteV1("wip.ngp");
        var original = File.ReadAllBytes(path);
        using var host = OpenHost(path, out var vm);

        // From the save confirmation: Convert to v2… then the picker (same file suggested and chosen).
        host.Dialogs.Answers.Enqueue(ConvertToV2);
        host.Dialogs.SavePaths.Enqueue(path);
        Assert.True(await vm.SaveAsync(saveAs: false));

        Assert.Equal([Loc.Get("Dialog_ConvertToV2_Title")], host.Dialogs.SavePickerTitles);
        Assert.Equal(ProjectFileFormat.V2, ProjectFiles.FormatOf(path));
        Assert.Equal(original, File.ReadAllBytes(path + ProjectSerializer.V1BackupSuffix));
        Assert.Equal(ProjectFileFormat.V2, vm.Session.FileFormat);
        Assert.False(vm.CanConvertToV2);
        Assert.False(vm.ConvertToV2Command.CanExecute(null));

        // A v2 document is then saved in place without any question.
        vm.Session.UndoStack.Execute(SetFixCellsCommand.Cell(1, 2, 0x1041));
        Assert.True(await vm.SaveAsync(saveAs: false));
        Assert.Single(host.Dialogs.Questions);
        Assert.Equal(original, File.ReadAllBytes(path + ProjectSerializer.V1BackupSuffix));
    }

    [AvaloniaFact]
    public async Task ConvertToV2MenuCommandCanWriteElsewhere()
    {
        var path = WriteV1("wip.ngp");
        var original = File.ReadAllBytes(path);
        var target = Path.Combine(_dir, "wip-v2.ngp");
        using var host = OpenHost(path, out var vm);
        Assert.True(vm.ConvertToV2Command.CanExecute(null));

        host.Dialogs.SavePaths.Enqueue(target);
        await vm.ConvertToV2Command.ExecuteAsync(null);

        Assert.Equal(ProjectFileFormat.V2, ProjectFiles.FormatOf(target));
        Assert.Equal(original, File.ReadAllBytes(path)); // the v1 file is untouched
        Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix));
        Assert.Equal(target, vm.Session.FilePath);
        Assert.Empty(host.Dialogs.Questions);
    }

    [AvaloniaFact]
    public async Task SaveAsOffersBothFormatsWithTheDocumentFormatFirst()
    {
        var path = WriteV1("wip.ngp");
        using var host = OpenHost(path, out var vm);

        // v1 document: v1 first.
        var copyV1 = Path.Combine(_dir, "copy-v1.ngp");
        host.Dialogs.Answers.Enqueue(0);
        host.Dialogs.SavePaths.Enqueue(copyV1);
        Assert.True(await vm.SaveAsync(saveAs: true));
        Assert.Equal([Loc.Get("SaveAs_V1"), Loc.Get("SaveAs_V2"), Loc.Get("Common_Cancel")], host.Dialogs.Choices[0]);
        Assert.Equal(ProjectFileFormat.V1, ProjectFiles.FormatOf(copyV1));
        Assert.Equal(copyV1, vm.Session.FilePath);

        // Choosing v2 in Save As writes v2.
        var copyV2 = Path.Combine(_dir, "copy-v2.ngp");
        host.Dialogs.Answers.Enqueue(1);
        host.Dialogs.SavePaths.Enqueue(copyV2);
        Assert.True(await vm.SaveAsync(saveAs: true));
        Assert.Equal(ProjectFileFormat.V2, ProjectFiles.FormatOf(copyV2));
        Assert.Equal(ProjectFileFormat.V2, vm.Session.FileFormat);

        // v2 document: v2 first; v1 still available.
        var backToV1 = Path.Combine(_dir, "back-v1.ngp");
        host.Dialogs.Answers.Enqueue(1);
        host.Dialogs.SavePaths.Enqueue(backToV1);
        Assert.True(await vm.SaveAsync(saveAs: true));
        Assert.Equal([Loc.Get("SaveAs_V2"), Loc.Get("SaveAs_V1"), Loc.Get("Common_Cancel")], host.Dialogs.Choices[2]);
        Assert.Equal(ProjectFileFormat.V1, ProjectFiles.FormatOf(backToV1));

        // Cancel: nothing written.
        host.Dialogs.Answers.Enqueue(2); // Save As dialog: Cancel
        Assert.False(await vm.SaveAsync(saveAs: true));
        Assert.Equal(3, host.Dialogs.SavePickerTitles.Count);
        Assert.False(File.Exists(path + ProjectSerializer.V1BackupSuffix));
    }

    [AvaloniaFact]
    public async Task SavingANewProjectAsksForAPathAndWritesV2()
    {
        using var host = new ShellTestHost();
        host.ShowWindow();
        var vm = host.ViewModel;
        vm.Session.New("mslug", "Metal Slug");
        Assert.Equal(Loc.Get("Project_Untitled"), vm.Session.ProjectName);
        var target = Path.Combine(_dir, "new.ngp");
        host.Dialogs.SavePaths.Enqueue(target);

        Assert.True(await vm.SaveAsync(saveAs: false));

        Assert.Empty(host.Dialogs.Questions);
        Assert.Equal(ProjectFileFormat.V2, ProjectFiles.FormatOf(target));
        Assert.Equal(target, vm.Session.FilePath);
        Assert.Equal("new", vm.Session.ProjectName);
        Assert.Equal(ProjectFileFormat.V2, vm.Session.FileFormat);
        Assert.Equal(target, host.Settings.Current.RecentProjects[0]);
        Assert.Contains("new.ngp", vm.WindowTitle, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task ImportWarningsAreShownAfterOpening()
    {
        var path = Path.Combine(_dir, "dump.ngp");
        ProjectFiles.WriteV1WithImportWarnings(path);
        using var host = new ShellTestHost();
        host.ShowWindow();

        Assert.True(await host.ViewModel.OpenProjectFileAsync(path, confirmed: true));

        var (title, message) = Assert.Single(host.Dialogs.Messages);
        Assert.Equal(Loc.Get("Load_WarningsTitle"), title);
        Assert.Contains(LegacyDiagnostics.NullEntry, message, StringComparison.Ordinal);
        Assert.Contains(LegacyDiagnostics.EmptyFix, message, StringComparison.Ordinal);
        Assert.DoesNotContain(LegacyDiagnostics.Variant, message, StringComparison.Ordinal); // info: journal only
        Assert.Equal(ProjectFileFormat.V1, host.ViewModel.Session.FileFormat);
    }

    [Fact]
    public void LongDiagnosticListsAreTruncated()
    {
        var diagnostics = Enumerable.Range(0, 20)
            .Select(i => new ProjectDiagnostic(DiagnosticSeverity.Warning, "NSL999", $"message {i}", i == 0 ? "sprite 0" : null))
            .ToList();

        var text = MainWindowViewModel.FormatDiagnostics(diagnostics);

        var lines = text.Split('\n');
        Assert.Equal(13, lines.Length);
        Assert.Equal("• sprite 0: message 0 (NSL999)", lines[0]);
        Assert.Contains("8", lines[^1], StringComparison.Ordinal);
    }

    private string WriteV1(string name)
    {
        var path = Path.Combine(_dir, name);
        ProjectFiles.WriteV1(path);
        return path;
    }

    private static ShellTestHost OpenHost(string path, out MainWindowViewModel vm)
    {
        var host = new ShellTestHost();
        host.ShowWindow();
        vm = host.ViewModel;
        var opened = vm.OpenProjectFileAsync(path, confirmed: true);
        ShellTestHost.PumpUntil(() => opened.IsCompleted);
        Assert.True(opened.Result);
        Assert.Equal(ProjectFileFormat.V1, vm.Session.FileFormat);
        return host;
    }
}
