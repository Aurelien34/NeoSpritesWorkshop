using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Tests.Palettes;

/// <summary>"Edit palette…" of the fix layer editor (T25) opens the fix slot in the Palettes panel (T26).</summary>
public sealed class FixPaletteEditorLauncherTests
{
    [AvaloniaFact]
    public void ThePaletteModuleReplacesThePlaceholderLauncher()
    {
        using var host = PaletteTestKit.CreateHost();

        var launcher = host.Services.GetRequiredService<IFixPaletteEditorLauncher>();

        Assert.IsType<FixPaletteEditorLauncher>(launcher);
        Assert.True(launcher.IsAvailable);
    }

    [AvaloniaFact]
    public void EditPaletteShowsThePalettesPanelOnTheActiveFixSlot()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        host.ShowWindow();
        SceneTestKit.NewProject(host);
        var project = host.Services.GetRequiredService<IProjectSession>().Project!;
        host.ViewModel.IsBottomPanelVisible = false;
        host.ViewModel.SelectedBottomPanel = host.ViewModel.BottomPanels.First(p => p != panel);
        ShellTestHost.Pump();

        var editor = host.Services.GetRequiredService<FixLayerEditorLauncher>().OpenEditor(project);
        editor.ActivePalette = 5;
        Assert.True(editor.CanEditPalette);
        Assert.True(editor.EditPaletteCommand.CanExecute(null));
        editor.EditPaletteCommand.Execute(null);
        ShellTestHost.Pump();

        Assert.True(host.ViewModel.IsBottomPanelVisible);
        Assert.Same(panel, host.ViewModel.SelectedBottomPanel);
        Assert.Same(panel.FixPalettes[5], panel.SelectedPalette);
    }

    [AvaloniaFact]
    public void WithoutAProjectTheLauncherDoesNothing()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var launcher = host.Services.GetRequiredService<IFixPaletteEditorLauncher>();

        launcher.Open(new NeoGeo.Core.Project.NeoProject(), 3);

        Assert.Null(panel.SelectedPalette);
    }
}
