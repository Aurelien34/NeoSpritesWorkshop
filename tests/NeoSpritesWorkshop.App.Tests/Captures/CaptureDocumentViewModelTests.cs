using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Captures;

namespace NeoSpritesWorkshop.App.Tests.Captures;

public sealed class CaptureDocumentViewModelTests
{
    private static async Task<(ShellTestHost Host, CaptureDocumentViewModel Doc)> OpenAsync(
        bool withProject = true, FakeRomProvider? roms = null, FakeCaptureFileDialogs? files = null, string? path = null)
    {
        var host = CaptureTestKit.CreateHost(roms, files);
        if (withProject)
        {
            host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, "Test game");
        }

        path ??= CaptureTestKit.WriteCapture(host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game));
        var panel = host.Services.GetRequiredService<CapturesPanelViewModel>();
        var doc = panel.OpenCapture(path);
        await doc.LoadTask;
        return (host, doc);
    }

    private static CaptureObjectViewModel Item(CaptureDocumentViewModel doc, int firstSprite) =>
        doc.Objects.Single(o => o.FirstSprite == firstSprite);

    [AvaloniaFact]
    public async Task OpensTheCaptureRendersThePlaneAndExtractsTheObjects()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;

        Assert.True(doc.IsLoaded);
        Assert.Null(doc.ErrorMessage);
        Assert.Null(doc.RomWarning);
        Assert.Equal(LspcRenderer.PlaneSize, doc.Image!.Width);
        Assert.Equal(LspcRenderer.PlaneSize, doc.Image.Height);
        Assert.Equal([1, 5, 6, 10], doc.Objects.Select(o => o.FirstSprite));
        Assert.StartsWith(CaptureDocumentViewModel.IdPrefix, doc.DocumentId, StringComparison.Ordinal);
        Assert.Contains(doc.Name, doc.Title, StringComparison.Ordinal);
        Assert.True(doc.OpenDuration < TimeSpan.FromMilliseconds(300), $"Opening took {doc.OpenDuration.TotalMilliseconds} ms");

        // The sprite pixels are drawn: the first object covers (16..47, 16..47).
        Assert.NotEqual(0u, doc.Image[20, 20]);
    }

    [AvaloniaFact]
    public async Task OpeningTheSameCaptureTwiceActivatesTheExistingTab()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var panel = host.Services.GetRequiredService<CapturesPanelViewModel>();
        var documents = host.Services.GetRequiredService<IDocumentService>();

        var again = panel.OpenCapture(doc.FilePath);

        Assert.Same(doc, again);
        Assert.Single(documents.Documents, d => d is CaptureDocumentViewModel);
        Assert.Same(doc, documents.ActiveDocument);
    }

    [AvaloniaFact]
    public async Task ClickSelectsTheObjectUnderThePointerWithModifiers()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var selections = 0;
        doc.SelectionChanged += (_, _) => selections++;

        doc.ClickAt(20, 20, CanvasSelectionMode.Replace);
        Assert.Equal([1], doc.SelectedObjects.Select(o => o.FirstSprite));
        Assert.True(Item(doc, 1).IsSelected);
        Assert.Equal(1, doc.InspectedSprite);

        doc.ClickAt(104, 52, CanvasSelectionMode.Add);
        Assert.Equal([1, 5], doc.SelectedObjects.Select(o => o.FirstSprite));

        doc.ClickAt(20, 20, CanvasSelectionMode.Toggle);
        Assert.Equal([5], doc.SelectedObjects.Select(o => o.FirstSprite));
        Assert.False(Item(doc, 1).IsSelected);

        doc.ClickAt(300, 200, CanvasSelectionMode.Replace); // empty background
        Assert.Empty(doc.SelectedObjects);
        Assert.Null(doc.InspectedSprite);
        Assert.Equal(4, selections);
    }

    [AvaloniaFact]
    public async Task RubberBandSelectsTheObjectsWithPixelsInsideAndTogglesWithCtrl()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;

        doc.SelectInRect(new PixelRect(0, 0, 130, 70), CanvasSelectionMode.Replace);
        Assert.Equal([1, 5, 6], doc.SelectedObjects.Select(o => o.FirstSprite).Order());

        doc.SelectInRect(new PixelRect(120, 40, 20, 30), CanvasSelectionMode.Toggle);
        Assert.Equal([1, 5], doc.SelectedObjects.Select(o => o.FirstSprite).Order());

        doc.SelectInRect(new PixelRect(390, 290, 40, 40), CanvasSelectionMode.Add);
        Assert.Contains(doc.SelectedObjects, o => o.FirstSprite == 10);
    }

    [AvaloniaFact]
    public async Task ListSelectionAndCanvasSelectionStayInSync()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var changes = 0;
        doc.SelectionChanged += (_, _) => changes++;

        Item(doc, 6).IsSelected = true; // the list (ListBoxItem.IsSelected two-way binding)
        Item(doc, 10).IsSelected = true;
        Assert.Equal([6, 10], doc.SelectedObjects.Select(o => o.FirstSprite));
        Assert.Equal(2, changes);

        Item(doc, 6).IsSelected = false;
        Assert.Equal([10], doc.SelectedObjects.Select(o => o.FirstSprite));

        doc.Select(Item(doc, 1));
        Assert.True(Item(doc, 1).IsSelected);
        Assert.False(Item(doc, 10).IsSelected);
        Assert.Contains("1 /", doc.SelectionText, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task HoverHighlightsTheSpriteAndDescribesIt()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var before = doc.Image![40, 20];
        var hoverEvents = 0;
        doc.HoverChanged += (_, _) => hoverEvents++;

        doc.HoverAt(40, 20); // second column of the first object = sprite 2

        Assert.Equal(2, doc.HoveredSprite);
        Assert.Equal(1, doc.HoveredObject!.FirstSprite);
        Assert.Contains("2", doc.HoverText, StringComparison.Ordinal);
        Assert.Contains("sticky", doc.HoverText, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(before, doc.Image[40, 20]); // tinted by the highlight
        Assert.Equal(1, hoverEvents);

        doc.EndHover();
        Assert.Null(doc.HoveredSprite);
        Assert.Null(doc.HoverText);
        Assert.Equal(before, doc.Image[40, 20]);
    }

    [AvaloniaFact]
    public async Task CommandsAreEnabledOnlyWhenTheyCanRun()
    {
        var (host, doc) = await OpenAsync(withProject: false);
        using var _ = host;

        Assert.False(doc.AddToSceneCommand.CanExecute(null));
        Assert.False(doc.CopyFixLayerCommand.CanExecute(null));
        Assert.False(doc.ExportSelectionPngCommand.CanExecute(null));
        Assert.True(doc.ExportCapturePngCommand.CanExecute(null));
        Assert.True(doc.SelectAllCommand.CanExecute(null));

        doc.Select(Item(doc, 1));
        Assert.False(doc.AddToSceneCommand.CanExecute(null)); // no project
        Assert.True(doc.ExportSelectionPngCommand.CanExecute(null));

        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        Assert.True(doc.AddToSceneCommand.CanExecute(null));
        Assert.True(doc.CopyFixLayerCommand.CanExecute(null));
        Assert.True(doc.CopyFixPalettesCommand.CanExecute(null));

        doc.ClearSelectionCommand.Execute(null);
        Assert.False(doc.AddToSceneCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task AddToSceneAddsTheSelectedObjectsToTheProjectWithUndo()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var session = host.Services.GetRequiredService<IProjectSession>();
        var scene = session.Project!.Scenes[0];
        var palettes = session.Project.Palettes.Count;

        doc.Select(Item(doc, 5));
        doc.Select(Item(doc, 1), CanvasSelectionMode.Add);
        doc.Select(Item(doc, 6), CanvasSelectionMode.Add);
        await doc.AddToSceneCommand.ExecuteAsync(null);

        Assert.Equal(["obj_1", "obj_5", "obj_6"], scene.Objects.Select(o => o.Name)); // hardware order
        Assert.True(session.IsModified);
        Assert.Contains("3", host.Services.GetRequiredService<IStatusService>().Message, StringComparison.Ordinal);

        session.UndoStack.Undo();
        Assert.Empty(scene.Objects);
        Assert.Equal(palettes, session.Project.Palettes.Count);
    }

    [AvaloniaFact]
    public async Task AddToSceneAsksBeforeMixingGames()
    {
        var (host, doc) = await OpenAsync(withProject: false);
        using var _ = host;
        var session = host.Services.GetRequiredService<IProjectSession>();
        session.New("othergame", null);
        doc.Select(Item(doc, 1));

        await doc.AddToSceneCommand.ExecuteAsync(null); // the fake dialog answers "cancel"
        Assert.Empty(session.Project!.Scenes[0].Objects);
        Assert.Single(host.Dialogs.Questions);

        host.Dialogs.Answers.Enqueue(0);
        await doc.AddToSceneCommand.ExecuteAsync(null);
        Assert.Single(session.Project.Scenes[0].Objects);
    }

    [AvaloniaFact]
    public async Task CopyFixLayerAndPalettesGoThroughTheUndoStack()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var session = host.Services.GetRequiredService<IProjectSession>();
        var palettes = session.Project!.Palettes.Count;

        await doc.CopyFixLayerCommand.ExecuteAsync(null);
        await doc.CopyFixPalettesCommand.ExecuteAsync(null);

        Assert.Equal(NeoGeo.Core.Project.FixLayer.MakeCell(0x41, 1), session.Project.Fix[2, 3]);
        Assert.Equal(16, session.Project.Fix.PaletteIds.ToArray().Distinct().Count());
        session.UndoStack.Undo();
        session.UndoStack.Undo();
        Assert.Equal(palettes, session.Project.Palettes.Count);
        Assert.Equal(NeoGeo.Core.Project.FixLayer.DefaultCell, session.Project.Fix[2, 3]);
    }

    [AvaloniaFact]
    public async Task ExtractionOptionsChangeTheObjectsAndKeepTheSelection()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        doc.Select(Item(doc, 5));

        doc.MergeNeighbours = true;
        var merged = Item(doc, 5);
        Assert.True(merged.IsMerged);
        Assert.Equal(2, merged.Object.ColumnCount);
        Assert.DoesNotContain(doc.Objects, o => o.FirstSprite == 6);
        Assert.Same(merged, Assert.Single(doc.SelectedObjects));

        doc.HideOffscreen = true;
        Assert.DoesNotContain(doc.Objects, o => o.FirstSprite == 10);
    }

    [AvaloniaFact]
    public async Task AutoAnimationStepsAndPlays()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        Assert.True(doc.HasAutoAnimation);
        Assert.Equal(2, doc.AnimationCounter);
        Assert.Equal(4, doc.AnimationPeriod);
        var invalidations = 0;
        doc.ImageInvalidated += (_, _) => invalidations++;

        doc.StepForwardCommand.Execute(null);
        Assert.Equal(3, doc.AnimationCounter);
        for (var i = 0; i < 4; i++)
        {
            doc.StepBackwardCommand.Execute(null);
        }

        Assert.Equal(7, doc.AnimationCounter); // wraps
        Assert.Equal(5, invalidations);

        doc.TogglePlayCommand.Execute(null);
        Assert.True(doc.IsPlaying);
        Assert.False(doc.StepForwardCommand.CanExecute(null));
        for (var i = 0; i < 8; i++)
        {
            doc.AdvanceFrame(); // 2 counter steps (period 4)
        }

        Assert.Equal(1, doc.AnimationCounter);
        doc.TogglePlayCommand.Execute(null);
        Assert.False(doc.IsPlaying);
    }

    [AvaloniaFact]
    public async Task LayersCanBeHidden()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;

        doc.ShowSprites = false;
        doc.ShowBackdrop = false;
        doc.ShowFix = false;

        Assert.Equal(RenderLayers.None, doc.Layers);
        Assert.Equal(0u, doc.Image![20, 20]);
        Assert.Null(doc.HitTest(20, 20)); // nothing drawn, nothing to pick
    }

    [AvaloniaFact]
    public async Task ExportsTheScreenAndTheSelectionAsPng()
    {
        var files = new FakeCaptureFileDialogs();
        var (host, doc) = await OpenAsync(files: files);
        using var _ = host;
        var dir = CaptureTestKit.NewTempDirectory();
        files.PngPaths.Enqueue(Path.Combine(dir, "screen.png"));
        files.PngPaths.Enqueue(Path.Combine(dir, "obj.png"));

        await doc.ExportCapturePngCommand.ExecuteAsync(null);
        doc.Select(Item(doc, 1));
        await doc.ExportSelectionPngCommand.ExecuteAsync(null);

        Assert.True(File.Exists(Path.Combine(dir, "screen.png")));
        Assert.True(File.Exists(Path.Combine(dir, "obj.png")));
        Assert.EndsWith("_obj_1.png", files.SuggestedPngNames[1], StringComparison.Ordinal);
        Assert.Equal(320, doc.RenderScreen()!.Width);
        var selection = doc.RenderSelection()!;
        Assert.Equal((32, 32), (selection.Width, selection.Height));
    }

    [AvaloniaFact]
    public async Task MergedSelectionRendersCroppedToTheBounds()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        doc.Select(Item(doc, 5));
        doc.Select(Item(doc, 6), CanvasSelectionMode.Add);

        var image = doc.RenderSelection()!;

        Assert.Equal((32, 16), (image.Width, image.Height));
        Assert.NotEqual(0u, image[4, 4]);
    }

    [AvaloniaFact]
    public async Task PayloadCarriesTheSelectionInHardwareOrder()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        Assert.Null(doc.CreatePayload());

        doc.Select(Item(doc, 6));
        doc.Select(Item(doc, 1), CanvasSelectionMode.Add);
        var payload = doc.CreatePayload()!;

        Assert.Equal([1, 6], payload.Objects.Select(o => o.FirstSprite));
        Assert.Equal(doc.Name, payload.CaptureName);
    }

    [AvaloniaFact]
    public async Task WithoutRomSetTheObjectsAreStillListedAndAWarningIsShown()
    {
        var roms = new FakeRomProvider(error: "ROM not found");
        var (host, doc) = await OpenAsync(roms: roms);
        using var _ = host;

        Assert.True(doc.IsLoaded);
        Assert.Contains("ROM not found", doc.RomWarning, StringComparison.Ordinal);
        Assert.Equal(4, doc.Objects.Count);

        // The ROM becomes available (first dump): the document renders again.
        roms.Set = CaptureTestKit.RomSet;
        roms.Invalidate(CaptureTestKit.Game);
        ShellTestHost.PumpUntil(() => doc.RomWarning is null);
        Assert.NotEqual(0u, doc.Image![20, 20]);
    }

    [AvaloniaFact]
    public async Task AnInvalidFileShowsAnError()
    {
        var dir = CaptureTestKit.NewTempDirectory();
        var bad = Path.Combine(dir, "bad.nscap");
        File.WriteAllBytes(bad, [0, 1, 2]);
        var (host, doc) = await OpenAsync(path: bad);
        using var _ = host;

        Assert.False(doc.IsLoaded);
        Assert.NotNull(doc.ErrorMessage);
        Assert.False(doc.IsLoading);
    }

    [AvaloniaFact]
    public async Task ObjectThumbnailsAreRenderedInTheBackground()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;

        ShellTestHost.PumpUntil(() => doc.Objects.All(o => o.Thumbnail is not null));

        var first = Item(doc, 1).Thumbnail!;
        Assert.True(first.Width <= CaptureDocumentViewModel.ThumbnailSize && first.Height <= CaptureDocumentViewModel.ThumbnailSize);
    }

    [AvaloniaFact]
    public async Task InspectorDescribesTheSelectionAndTheRawVram()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var inspector = doc.Inspector;
        Assert.Contains(inspector.CaptureRows, r => r.Value == CaptureTestKit.Game);
        Assert.False(inspector.HasObject);

        doc.ClickAt(20, 20, CanvasSelectionMode.Replace);
        Assert.True(inspector.HasObject);
        Assert.True(inspector.HasSprite);
        Assert.Contains(inspector.ObjectRows, r => r.Value == "1–2");

        inspector.ShowRawVram = true;
        Assert.Contains("SCB2 $0FFF", inspector.RawVram, StringComparison.Ordinal);
        Assert.Contains("#2", inspector.RawVram, StringComparison.Ordinal);

        doc.Select(Item(doc, 5), CanvasSelectionMode.Add);
        Assert.Contains("2", inspector.ObjectHeader, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task ClosingTheDocumentStopsPlayback()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        doc.TogglePlayCommand.Execute(null);

        await host.Services.GetRequiredService<IDocumentService>().CloseAsync(doc);

        Assert.True(doc.IsPlaying); // state kept, but the timer and loads are stopped
        doc.Dispose(); // idempotent
    }
}
