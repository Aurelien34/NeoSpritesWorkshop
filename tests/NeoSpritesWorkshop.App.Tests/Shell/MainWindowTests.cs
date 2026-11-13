using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Settings;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels;
using NeoSpritesWorkshop.App.ViewModels.Code;
using NeoSpritesWorkshop.App.ViewModels.Palettes;
using NeoSpritesWorkshop.App.Views.Code;
using NeoSpritesWorkshop.App.Views;

namespace NeoSpritesWorkshop.App.Tests.Shell;

public sealed class NavigationTests
{
    [AvaloniaFact]
    public void StartupShowsWelcomePageWithRecentProjects()
    {
        using var host = new ShellTestHost(configureSettings: s => s.RecentProjects.Add(Path.Combine(Path.GetTempPath(), "recent-one.ngp")));
        var window = host.ShowWindow();

        var vm = host.ViewModel;
        Assert.False(vm.IsOverlayVisible);
        var welcome = Assert.IsType<WelcomeViewModel>(Assert.Single(vm.Documents));
        Assert.Same(welcome, vm.ActiveDocument);
        Assert.True(welcome.HasRecentProjects);
        Assert.Equal("recent-one", welcome.RecentProjects[0].Name);
        Assert.NotNull(window.FindDescendant<WelcomeView>());
        Assert.Equal("NeoSprites Workshop", window.Title);
    }

    [AvaloniaFact]
    public void FirstRunWizardIsShownThenSkipped()
    {
        using var host = new ShellTestHost(firstRunCompleted: false);
        var window = host.ShowWindow();
        var vm = host.ViewModel;

        var wizard = Assert.IsType<FirstRunViewModel>(vm.Overlay);
        Assert.NotNull(window.FindDescendant<FirstRunView>());
        Assert.False(window.Named<Grid>("RootGrid").IsEnabled);
        Assert.Empty(vm.Documents);

        wizard.SkipCommand.Execute(null);
        ShellTestHost.PumpUntil(() => vm.Documents.Count == 1);
        Assert.Null(vm.Overlay);
        Assert.True(window.Named<Grid>("RootGrid").IsEnabled);
        Assert.True(new JsonSettingsService(host.ConfigDirectory).Current.FirstRunCompleted);
    }

    [AvaloniaFact]
    public async Task FirstRunValidatesTheMameDirectory()
    {
        using var host = new ShellTestHost(firstRunCompleted: false);
        var mameDir = Path.Combine(host.ConfigDirectory, "mame");
        Directory.CreateDirectory(mameDir);
        host.ShowWindow();
        var wizard = Assert.IsType<FirstRunViewModel>(host.ViewModel.Overlay);

        wizard.MameDirectory = Path.Combine(host.ConfigDirectory, "nope");
        await wizard.ValidateAsync();
        Assert.False(wizard.IsValid);
        Assert.False(wizard.FinishCommand.CanExecute(null));

        wizard.MameDirectory = mameDir;
        wizard.ExecutableName = "mame-test.exe";
        await wizard.ValidateAsync();
        Assert.False(wizard.IsValid);

        File.WriteAllText(Path.Combine(mameDir, "mame-test.exe"), string.Empty);
        await wizard.ValidateAsync();
        Assert.True(wizard.IsValid);
        wizard.FinishCommand.Execute(null);
        ShellTestHost.PumpUntil(() => host.ViewModel.Overlay is null);

        var saved = new JsonSettingsService(host.ConfigDirectory).Current;
        Assert.Equal(mameDir, saved.MameDirectory);
        Assert.Equal("mame-test.exe", saved.MameExecutable);
    }

    [AvaloniaFact]
    public async Task NewProjectFlowCreatesAProjectFromTheGameList()
    {
        using var host = new ShellTestHost();
        var window = host.ShowWindow();
        var vm = host.ViewModel;

        var running = vm.NewProjectCommand.ExecuteAsync(null);
        ShellTestHost.PumpUntil(() => vm.Overlay is NewProjectViewModel { IsLoading: false });
        var page = (NewProjectViewModel)vm.Overlay!;
        Assert.NotNull(window.FindDescendant<NewProjectView>());
        Assert.NotEmpty(page.Games);

        page.SearchText = "bobble";
        var game = Assert.Single(page.Games);
        Assert.Equal("pbobblen", game.Code);
        Assert.Same(game, page.SelectedGame);

        page.CreateCommand.Execute(null);
        await running;

        var session = host.Services.GetRequiredService<IProjectSession>();
        Assert.Equal("pbobblen", session.Project!.GameCode);
        Assert.False(session.IsModified); // nothing edited yet: nothing to save
        Assert.Equal(NeoGeo.Core.Project.ProjectFileFormat.New, session.FileFormat);
        Assert.Contains("Puzzle Bobble", vm.WindowTitle, StringComparison.Ordinal);
        Assert.Contains("Puzzle Bobble", vm.GameText, StringComparison.Ordinal);
        Assert.True(vm.SaveProjectCommand.CanExecute(null));
        Assert.Empty(vm.Documents); // the welcome page was closed
    }

    [AvaloniaFact]
    public async Task ClosingAModifiedProjectAsksForConfirmation()
    {
        using var host = new ShellTestHost();
        host.ShowWindow();
        var vm = host.ViewModel;
        vm.Session.New("mslug", "Metal Slug");
        Assert.True(await vm.ConfirmCloseAsync()); // untouched new project: no question
        Assert.Empty(host.Dialogs.Questions);

        vm.Session.UndoStack.Execute(NeoGeo.Core.Project.Commands.SetFixCellsCommand.Cell(3, 4, 0x1041));
        host.Dialogs.Answers.Enqueue((int)SaveChangesChoice.Cancel);
        Assert.False(await vm.ConfirmCloseAsync());

        host.Dialogs.Answers.Enqueue((int)SaveChangesChoice.Discard);
        Assert.True(await vm.ConfirmCloseAsync());
        Assert.Equal(2, host.Dialogs.Questions.Count);
    }

    [AvaloniaFact]
    public void CommandLineOpensLegacyProjectAndSavingAsksForV1Choice()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nsw-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var ngp = Path.Combine(dir, "wip.ngp");
        Project.ProjectFiles.WriteV1(ngp);
        var original = File.ReadAllBytes(ngp);
        var mameDir = Path.Combine(dir, "mame");

        using var host = new ShellTestHost(firstRunCompleted: false, startup: StartupOptions.Parse([mameDir, ngp]), configDirectory: Path.Combine(dir, "cfg"));
        host.ShowWindow();
        var vm = host.ViewModel;

        // MAME directory from the command line: no wizard, not saved to the settings.
        Assert.Null(vm.Overlay);
        Assert.Equal(mameDir, host.Services.GetRequiredService<Services.Mame.MameLocation>().Directory);
        Assert.NotEqual(mameDir, host.Settings.Current.MameDirectory);

        // The v1 file is really imported.
        var session = host.Services.GetRequiredService<IProjectSession>();
        Assert.Equal(ngp, session.FilePath);
        Assert.Equal(NeoGeo.Core.Project.ProjectFileFormat.V1, session.FileFormat);
        Assert.Equal("mslug", session.Project!.GameCode);
        Assert.Equal(2, Assert.Single(session.Project.Scenes).Objects.Count);
        Assert.Equal(ngp, host.Settings.Current.RecentProjects[0]);
        Assert.True(vm.ConvertToV2Command.CanExecute(null));

        host.Dialogs.Answers.Enqueue(3); // Save / Convert to v2… / Save As… / Cancel
        var save = vm.SaveAsync(saveAs: false);
        ShellTestHost.PumpUntil(() => save.IsCompleted);
        Assert.False(save.Result);
        Assert.Single(host.Dialogs.Questions);
        Assert.Equal(original, File.ReadAllBytes(ngp));
        Assert.False(File.Exists(ngp + ".v1.bak"));
        Directory.Delete(dir, recursive: true);
    }

    [AvaloniaFact]
    public void MissingProjectFromCommandLineShowsErrorAndWelcome()
    {
        using var host = new ShellTestHost(startup: new StartupOptions(null, Path.Combine(Path.GetTempPath(), "does-not-exist.ngp"), []));
        host.ShowWindow();
        Assert.Single(host.Dialogs.Messages);
        Assert.IsType<WelcomeViewModel>(Assert.Single(host.ViewModel.Documents));
    }

    [AvaloniaFact]
    public void SettingsPageAppliesThemeAndSaves()
    {
        using var host = new ShellTestHost();
        host.ShowWindow();
        var vm = host.ViewModel;
        _ = vm.ShowSettingsCommand.ExecuteAsync(null);
        ShellTestHost.PumpUntil(() => vm.Overlay is SettingsViewModel);
        var page = (SettingsViewModel)vm.Overlay!;

        page.SelectedTheme = page.Themes.First(t => t.Theme == AppTheme.Light);
        Assert.Equal(Avalonia.Styling.ThemeVariant.Light, Avalonia.Application.Current!.RequestedThemeVariant);
        page.SelectedLanguage = page.Languages.First(l => l.CultureName == "fr");
        Assert.True(page.RestartRequired);
        page.SaveCommand.Execute(null);
        ShellTestHost.PumpUntil(() => vm.Overlay is null);

        var saved = new JsonSettingsService(host.ConfigDirectory).Current;
        Assert.Equal(AppTheme.Light, saved.Theme);
        Assert.Equal("fr", saved.Language);
        host.Services.GetRequiredService<IThemeService>().Apply(AppTheme.Dark);
    }
}

public sealed class DocumentTabsTests
{
    [AvaloniaFact]
    public async Task TabsOpenActivateAndClose()
    {
        using var host = new ShellTestHost(modules: [new DummyModule()]);
        var window = host.ShowWindow();
        var docs = host.Services.GetRequiredService<IDocumentService>();
        var tabs = window.Named<TabControl>("DocumentTabs");

        var a = (DummyDocumentViewModel)docs.Open(host.Services.GetRequiredService<DummyDocumentViewModel>());
        var b = (DummyDocumentViewModel)docs.Open(host.Services.GetRequiredService<DummyDocumentViewModel>());
        ShellTestHost.Pump();
        Assert.Equal(3, tabs.ItemCount); // welcome + 2
        Assert.Same(b, tabs.SelectedItem);

        // Re-opening by id activates the existing tab.
        var again = new DummyDocumentViewModel { DocumentId = a.DocumentId };
        Assert.Same(a, docs.Open(again));
        ShellTestHost.Pump();
        Assert.Same(a, tabs.SelectedItem);
        Assert.Equal(3, tabs.ItemCount);

        // A document can refuse to close.
        a.AllowClose = false;
        Assert.False(await docs.CloseAsync(a));
        Assert.Equal(3, tabs.ItemCount);

        a.AllowClose = true;
        await host.ViewModel.CloseDocumentCommand.ExecuteAsync(a);
        ShellTestHost.Pump();
        Assert.True(a.Closed);
        Assert.Equal(2, tabs.ItemCount);
        Assert.NotNull(docs.ActiveDocument);
        Assert.Same(docs.ActiveDocument, tabs.SelectedItem);
    }

    [AvaloniaFact]
    public void CloseShortcutClosesActiveTab()
    {
        using var host = new ShellTestHost(modules: [new DummyModule()]);
        var window = host.ShowWindow();
        var docs = host.Services.GetRequiredService<IDocumentService>();
        var doc = docs.Open(host.Services.GetRequiredService<DummyDocumentViewModel>());
        ShellTestHost.Pump();
        window.Focus();

        window.KeyPress(Shortcuts.CloseDocument.Key, (RawInputModifiers)(int)Shortcuts.CloseDocument.KeyModifiers, PhysicalKey.W, "w");
        ShellTestHost.PumpUntil(() => !docs.Documents.Contains(doc));
        Assert.IsType<WelcomeViewModel>(Assert.Single(docs.Documents));
    }

    [AvaloniaFact]
    public void TabSelectionUpdatesActiveDocumentAndInspector()
    {
        using var host = new ShellTestHost(modules: [new DummyModule()]);
        var window = host.ShowWindow();
        var docs = host.Services.GetRequiredService<IDocumentService>();
        var doc = (DummyDocumentViewModel)docs.Open(host.Services.GetRequiredService<DummyDocumentViewModel>());
        ShellTestHost.Pump();

        Assert.Same(doc, host.Services.GetRequiredService<IInspectorService>().Current);
        Assert.Equal("Dummy: Dummy", host.ViewModel.InspectorTitle);

        var tabs = window.Named<TabControl>("DocumentTabs");
        tabs.SelectedIndex = 0; // welcome page (not inspectable)
        ShellTestHost.Pump();
        Assert.IsType<WelcomeViewModel>(docs.ActiveDocument);
        Assert.Null(host.Services.GetRequiredService<IInspectorService>().Current);
    }
}

public sealed class ExtensionPointTests
{
    [AvaloniaFact]
    public void DummyFeatureIsDisplayedWithoutEditingTheShell()
    {
        using var host = new ShellTestHost(modules: [new DummyModule()]);
        var window = host.ShowWindow();
        var vm = host.ViewModel;

        // Tool panel registered by the module, view mapped explicitly.
        var panel = host.Services.GetRequiredService<DummyToolPanelViewModel>();
        Assert.Contains(panel, vm.BottomPanels);
        Assert.Equal([CodePanelViewModel.Id, PalettesPanelViewModel.Id, "test.dummy", JournalPanelViewModel.Id], vm.BottomPanels.Select(p => p.PanelId));
        vm.SelectedBottomPanel = panel;
        ShellTestHost.Pump();
        Assert.NotNull(window.FindDescendant<DummyPanelControl>());

        // Document view and inspector view resolved by convention, in the test assembly.
        var doc = host.Services.GetRequiredService<IDocumentService>().Open(host.Services.GetRequiredService<DummyDocumentViewModel>());
        ShellTestHost.Pump();
        Assert.NotNull(window.FindDescendant<DummyDocumentView>());
        var inspector = window.Named<ContentControl>("InspectorContent");
        Assert.NotNull(inspector.FindDescendant<DummyInspectorView>());

        // Switching tabs keeps the document view instance (cached by the view locator).
        var view = window.FindDescendant<DummyDocumentView>();
        vm.ActiveDocument = vm.Documents[0];
        ShellTestHost.Pump();
        vm.ActiveDocument = doc;
        ShellTestHost.Pump();
        Assert.Same(view, window.FindDescendant<DummyDocumentView>());
    }

    [AvaloniaFact]
    public void ShellPanelsAreRegistered()
    {
        using var host = new ShellTestHost();
        var window = host.ShowWindow();
        Assert.Contains(host.ViewModel.LeftPanels, p => p.PanelId == ProjectExplorerPanelViewModel.Id);
        Assert.NotNull(window.FindDescendant<ProjectExplorerPanelView>());
        Assert.Equal(["code.generated", PalettesPanelViewModel.Id, JournalPanelViewModel.Id], host.ViewModel.BottomPanels.Select(p => p.PanelId));
        Assert.NotNull(window.FindDescendant<CodePanelView>());   // first bottom tab (Order 0, T27)
        host.ViewModel.SelectedBottomPanel = host.ViewModel.BottomPanels[2];
        ShellTestHost.Pump();
        Assert.NotNull(window.FindDescendant<JournalPanelView>());
    }

    [Fact]
    public void ViewLocatorConvention()
    {
        var locator = new ViewLocator();
        Assert.Equal(typeof(WelcomeView), locator.FindViewType(typeof(WelcomeViewModel)));
        Assert.Equal(typeof(JournalPanelView), locator.FindViewType(typeof(JournalPanelViewModel)));
        Assert.Equal(typeof(DummyDocumentView), locator.FindViewType(typeof(DummyDocumentViewModel)));
        Assert.Null(locator.FindViewType(typeof(DummyToolPanelViewModel))); // needs the explicit mapping
        Assert.Null(locator.FindViewType(typeof(string)));
    }
}

public sealed class LayoutTests
{
    [AvaloniaFact]
    public void PanelsCollapseAndLayoutIsPersisted()
    {
        using var host = new ShellTestHost(configureSettings: s => s.Layout.LeftPanelWidth = 280);
        var window = host.ShowWindow();
        var vm = host.ViewModel;
        var work = window.Named<Grid>("WorkGrid");
        Assert.Equal(280, work.ColumnDefinitions[0].Width.Value);

        // Simulate a splitter drag, then hide the explorer and the bottom panel.
        work.ColumnDefinitions[0].Width = new GridLength(310);
        vm.IsLeftPanelVisible = false;
        vm.ToggleBottomPanelCommand.Execute(null);
        Assert.Equal(0, work.ColumnDefinitions[0].Width.Value);
        Assert.False(window.Named<Border>("LeftPanelHost").IsVisible);
        Assert.False(window.Named<GridSplitter>("LeftSplitter").IsVisible);
        Assert.False(window.Named<Border>("BottomPanelHost").IsVisible);

        window.SaveLayout();
        var saved = new JsonSettingsService(host.ConfigDirectory).Current.Layout;
        Assert.False(saved.LeftPanelVisible);
        Assert.False(saved.BottomPanelVisible);
        Assert.True(saved.RightPanelVisible);
        Assert.Equal(310, saved.LeftPanelWidth);

        // Showing it again restores the width.
        vm.IsLeftPanelVisible = true;
        Assert.Equal(310, work.ColumnDefinitions[0].Width.Value);
        Assert.True(window.Named<Border>("LeftPanelHost").IsVisible);
    }

    [AvaloniaFact]
    public void ToggleShortcutHidesInspector()
    {
        using var host = new ShellTestHost();
        var window = host.ShowWindow();
        window.Focus();
        window.KeyPress(Shortcuts.ToggleInspector.Key, (RawInputModifiers)(int)Shortcuts.ToggleInspector.KeyModifiers, PhysicalKey.I, "i");
        ShellTestHost.Pump();
        Assert.False(host.ViewModel.IsRightPanelVisible);
        Assert.False(window.Named<Border>("RightPanelHost").IsVisible);
    }

    [AvaloniaFact]
    public void ClosingTheWindowSavesTheLayout()
    {
        using var host = new ShellTestHost();
        var window = host.ShowWindow();
        host.ViewModel.IsRightPanelVisible = false;
        window.Close();
        ShellTestHost.PumpUntil(() => !window.IsVisible);
        Assert.False(new JsonSettingsService(host.ConfigDirectory).Current.Layout.RightPanelVisible);
    }
}
