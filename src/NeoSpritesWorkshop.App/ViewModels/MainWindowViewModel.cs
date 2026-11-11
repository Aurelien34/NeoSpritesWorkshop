using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Mame;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Settings;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.ViewModels;

/// <summary>Choices of the "save changes?" confirmation.</summary>
public enum SaveChangesChoice
{
    Save,
    Discard,
    Cancel,
}

/// <summary>Main window: menus, toolbar, documents, tool panels, inspector, status bar, overlays.</summary>
public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly DocumentService _documents;
    private readonly IDialogService _dialogs;
    private readonly IMameActions _mameActions;
    private readonly IThemeService _theme;
    private readonly MameLocation _mameLocation;
    private readonly StartupOptions _startup;
    private readonly ILogger<MainWindowViewModel> _logger;
    private readonly Stack<OverlayViewModel> _overlays = new();
    private IUndoStack? _observedUndoStack;

    public MainWindowViewModel(
        IServiceProvider services,
        ISettingsService settings,
        IProjectSession session,
        DocumentService documents,
        IInspectorService inspector,
        IStatusService status,
        IDialogService dialogs,
        IMameActions mameActions,
        IThemeService theme,
        MameLocation mameLocation,
        StartupOptions startup,
        IEnumerable<IToolPanel> panels,
        ILogger<MainWindowViewModel> logger)
    {
        _services = services;
        Settings = settings;
        Session = session;
        _documents = documents;
        Inspector = inspector;
        Status = status;
        _dialogs = dialogs;
        _mameActions = mameActions;
        _theme = theme;
        _mameLocation = mameLocation;
        _startup = startup;
        _logger = logger;

        var ordered = panels.OrderBy(p => p.Order).ThenBy(p => p.PanelId, StringComparer.Ordinal).ToList();
        LeftPanels = ordered.Where(p => p.Placement == ToolPanelPlacement.Left).ToList();
        BottomPanels = ordered.Where(p => p.Placement == ToolPanelPlacement.Bottom).ToList();
        SelectedBottomPanel = BottomPanels.FirstOrDefault(p => p.PanelId == Layout.SelectedBottomPanel) ?? BottomPanels.FirstOrDefault();

        IsLeftPanelVisible = Layout.LeftPanelVisible;
        IsRightPanelVisible = Layout.RightPanelVisible;
        IsBottomPanelVisible = Layout.BottomPanelVisible;

        _documents.Items.CollectionChanged += OnDocumentsChanged;
        _documents.ActiveDocumentChanged += OnActiveDocumentChanged;
        Session.PropertyChanged += OnSessionPropertyChanged;
        Inspector.PropertyChanged += (_, _) => OnPropertyChanged(nameof(InspectorTitle));
        ObserveUndoStack();
    }

    public ISettingsService Settings { get; }

    public IProjectSession Session { get; }

    public IInspectorService Inspector { get; }

    public IStatusService Status { get; }

    public LayoutSettings Layout => Settings.Current.Layout;

    /// <summary>Raised when the view model asks the window to close (Exit command).</summary>
    public event EventHandler? CloseRequested;

    // ----- Documents and panels -------------------------------------------------------------

    public ObservableCollection<IDocumentViewModel> Documents => _documents.Items;

    public IDocumentViewModel? ActiveDocument
    {
        get => _documents.ActiveDocument;
        set => _documents.ActiveDocument = value;
    }

    public bool HasDocuments => Documents.Count > 0;

    public IReadOnlyList<IToolPanel> LeftPanels { get; }

    public IReadOnlyList<IToolPanel> BottomPanels { get; }

    [ObservableProperty]
    public partial IToolPanel? SelectedBottomPanel { get; set; }

    partial void OnSelectedBottomPanelChanged(IToolPanel? value) => Layout.SelectedBottomPanel = value?.PanelId;

    public string InspectorTitle => Inspector.Current?.InspectorTitle ?? Loc.Get("Inspector_Title");

    // ----- Layout ---------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool IsLeftPanelVisible { get; set; }

    [ObservableProperty]
    public partial bool IsRightPanelVisible { get; set; }

    [ObservableProperty]
    public partial bool IsBottomPanelVisible { get; set; }

    partial void OnIsLeftPanelVisibleChanged(bool value) => Layout.LeftPanelVisible = value;

    partial void OnIsRightPanelVisibleChanged(bool value) => Layout.RightPanelVisible = value;

    partial void OnIsBottomPanelVisibleChanged(bool value) => Layout.BottomPanelVisible = value;

    [RelayCommand]
    private void ToggleLeftPanel() => IsLeftPanelVisible = !IsLeftPanelVisible;

    [RelayCommand]
    private void ToggleRightPanel() => IsRightPanelVisible = !IsRightPanelVisible;

    [RelayCommand]
    private void ToggleBottomPanel() => IsBottomPanelVisible = !IsBottomPanelVisible;

    // ----- Overlays (navigation) ------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverlayVisible))]
    public partial OverlayViewModel? Overlay { get; private set; }

    public bool IsOverlayVisible => Overlay is not null;

    /// <summary>Shows a modal page over the window and waits until it completes.</summary>
    public async Task<bool> ShowOverlayAsync(OverlayViewModel page)
    {
        _overlays.Push(page);
        Overlay = page;
        try
        {
            return await page.Completion;
        }
        finally
        {
            _overlays.Pop();
            Overlay = _overlays.Count > 0 ? _overlays.Peek() : null;
        }
    }

    // ----- Title and status -----------------------------------------------------------------

    public string WindowTitle
    {
        get
        {
            const string app = "NeoSprites Workshop";
            if (Session.Project is not { } p)
            {
                return app;
            }

            var name = Session.FilePath is null ? p.Name : Path.GetFileName(Session.FilePath);
            return $"{name}{(Session.IsModified ? " •" : string.Empty)} — {p.GameTitle ?? p.GameCode} — {app}";
        }
    }

    public string GameText => Session.Project is { } p ? Loc.Format("Toolbar_Game", p.GameTitle ?? p.GameCode) : Loc.Get("Toolbar_NoGame");

    // ----- Startup --------------------------------------------------------------------------

    /// <summary>
    /// Startup sequence: theme, first-run wizard if needed, then the project of the command line
    /// (README D10) or the welcome page.
    /// </summary>
    public async Task InitializeAsync()
    {
        _theme.Apply(Settings.Current.Theme);
        if (_startup.IgnoredArguments.Count > 0)
        {
            _logger.LogWarning("Ignored command-line arguments: {Arguments}", string.Join(' ', _startup.IgnoredArguments));
        }

        if (_mameLocation.SessionOverride is { } overrideDir)
        {
            _logger.LogInformation("MAME directory from the command line (this session only): {Directory}", overrideDir);
        }
        else if (!Settings.Current.FirstRunCompleted)
        {
            await ShowOverlayAsync(ActivatorUtilities.CreateInstance<FirstRunViewModel>(_services));
        }

        if (_startup.ProjectPath is { } project)
        {
            if (await OpenProjectFileAsync(project))
            {
                return;
            }
        }

        ShowWelcome();
    }

    // ----- Commands: project ----------------------------------------------------------------

    [RelayCommand]
    public void ShowWelcome()
    {
        var welcome = _documents.Find(WelcomeViewModel.Id) as WelcomeViewModel ?? new WelcomeViewModel(this);
        welcome.Refresh();
        _documents.Open(welcome);
    }

    [RelayCommand]
    private async Task NewProjectAsync()
    {
        if (!await ConfirmDiscardOrSaveAsync())
        {
            return;
        }

        var page = ActivatorUtilities.CreateInstance<NewProjectViewModel>(_services);
        var loading = page.LoadAsync();
        var accepted = await ShowOverlayAsync(page);
        await loading;
        if (!accepted || page.Result is not { } game)
        {
            return;
        }

        if (!await _documents.CloseAllAsync())
        {
            return;
        }

        Session.New(game.Code, game.Title);
        Status.Message = Loc.Format("Status_NewProject", game.Title);
    }

    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        if (!await ConfirmDiscardOrSaveAsync())
        {
            return;
        }

        var path = await _dialogs.PickProjectToOpenAsync();
        if (path is not null)
        {
            await OpenProjectFileAsync(path, confirmed: true);
        }
    }

    [RelayCommand]
    private async Task OpenRecentProjectAsync(string? path)
    {
        if (path is null || !await ConfirmDiscardOrSaveAsync())
        {
            return;
        }

        await OpenProjectFileAsync(path, confirmed: true);
    }

    /// <summary>Opens <paramref name="path"/> (v2, or v1 through the import). Returns true on success.</summary>
    public async Task<bool> OpenProjectFileAsync(string path, bool confirmed = false)
    {
        if (!confirmed && !await ConfirmDiscardOrSaveAsync())
        {
            return false;
        }

        if (!File.Exists(path))
        {
            Settings.RemoveRecentProject(path);
            await _dialogs.ShowMessageAsync(Loc.Get("Error_Title"), Loc.Format("Error_ProjectNotFound", path), DialogSeverity.Error);
            RefreshWelcome();
            return false;
        }

        if (!await _documents.CloseAllAsync())
        {
            return false;
        }

        try
        {
            await Session.OpenAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or FormatException
            or NeoGeo.Core.Project.ProjectFormatException)
        {
            _logger.LogError(ex, "Could not open {Path}", path);
            await _dialogs.ShowMessageAsync(Loc.Get("Error_Title"), Loc.Format("Error_OpenFailed", path, ex.Message), DialogSeverity.Error);
            return false;
        }

        Settings.AddRecentProject(path);
        Status.Message = Loc.Format("Status_Opened", path);
        _logger.LogInformation("Project opened: {Path}", path);
        return true;
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private Task SaveProjectAsync() => SaveAsync(saveAs: false);

    [RelayCommand(CanExecute = nameof(HasProject))]
    private Task SaveProjectAsAsync() => SaveAsync(saveAs: true);

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task CloseProjectAsync()
    {
        if (await ConfirmDiscardOrSaveAsync() && await _documents.CloseAllAsync())
        {
            Session.Close();
            ShowWelcome();
        }
    }

    public bool HasProject => Session.HasProject;

    /// <summary>
    /// Saves the project. Saving over a v1 file asks first (README D10): save in v2, save in v2 and
    /// also export a v1 copy, or cancel. Returns true if saved.
    /// </summary>
    public async Task<bool> SaveAsync(bool saveAs)
    {
        if (Session.Project is not { } project)
        {
            return false;
        }

        var path = Session.FilePath;
        var exportV1 = false;
        if (!saveAs && path is not null && Session.FileFormat == ProjectFileFormat.LegacyV1)
        {
            var choice = await _dialogs.AskAsync(
                Loc.Get("SaveV1_Title"),
                Loc.Format("SaveV1_Message", Path.GetFileName(path)),
                [Loc.Get("SaveV1_SaveV2"), Loc.Get("SaveV1_SaveV2AndExportV1"), Loc.Get("Common_Cancel")],
                cancelIndex: 2);
            if (choice is not (0 or 1))
            {
                return false;
            }

            exportV1 = choice == 1;
        }

        if (saveAs || path is null)
        {
            var suggested = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), project.Name + StartupOptions.ProjectExtension);
            path = await _dialogs.PickProjectToSaveAsync(Loc.Get("Dialog_SaveProject_Title"), suggested);
            if (path is null)
            {
                return false;
            }
        }

        try
        {
            await Session.SaveAsync(path);
            Settings.AddRecentProject(path);
            Status.Message = Loc.Format("Status_Saved", path);
            _logger.LogInformation("Project saved: {Path}", path);

            if (exportV1)
            {
                var v1Suggested = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, Path.GetFileNameWithoutExtension(path) + ".v1.ngp");
                var v1Path = await _dialogs.PickProjectToSaveAsync(Loc.Get("Dialog_ExportV1_Title"), v1Suggested);
                if (v1Path is not null)
                {
                    await Session.ExportV1Async(v1Path);
                    _logger.LogInformation("v1 copy exported: {Path}", v1Path);
                }
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogError(ex, "Could not save {Path}", path);
            await _dialogs.ShowMessageAsync(Loc.Get("Error_Title"), Loc.Format("Error_SaveFailed", path, ex.Message), DialogSeverity.Error);
            return false;
        }
    }

    /// <summary>
    /// If the project is modified, asks whether to save it. Returns true when the caller may proceed
    /// (saved or discarded), false if the user cancelled or the save failed.
    /// </summary>
    public async Task<bool> ConfirmDiscardOrSaveAsync()
    {
        if (!Session.IsModified || Session.Project is not { } project)
        {
            return true;
        }

        var choice = (SaveChangesChoice)await _dialogs.AskAsync(
            Loc.Get("SaveChanges_Title"),
            Loc.Format("SaveChanges_Message", Session.FilePath is null ? project.Name : Path.GetFileName(Session.FilePath)),
            [Loc.Get("SaveChanges_Save"), Loc.Get("SaveChanges_Discard"), Loc.Get("Common_Cancel")],
            cancelIndex: (int)SaveChangesChoice.Cancel);
        return choice switch
        {
            SaveChangesChoice.Save => await SaveAsync(saveAs: false),
            SaveChangesChoice.Discard => true,
            _ => false,
        };
    }

    /// <summary>Called when the window is about to close: confirmation if the project is modified, then documents.</summary>
    public async Task<bool> ConfirmCloseAsync() =>
        await ConfirmDiscardOrSaveAsync() && await _documents.CloseAllAsync();

    [RelayCommand]
    private void Exit() => CloseRequested?.Invoke(this, EventArgs.Empty);

    // ----- Commands: edit, documents, MAME, tools --------------------------------------------

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => Session.UndoStack.Undo();

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => Session.UndoStack.Redo();

    public bool CanUndo => Session.UndoStack.CanUndo;

    public bool CanRedo => Session.UndoStack.CanRedo;

    [RelayCommand]
    private async Task CloseDocumentAsync(IDocumentViewModel? document)
    {
        document ??= ActiveDocument;
        if (document is not null)
        {
            await _documents.CloseAsync(document);
        }
    }

    [RelayCommand]
    private async Task LaunchMameAsync()
    {
        if (_mameActions.CanLaunch)
        {
            await _mameActions.LaunchAsync();
        }
    }

    [RelayCommand]
    private async Task CaptureAsync()
    {
        if (_mameActions.CanCapture)
        {
            await _mameActions.CaptureAsync();
        }
    }

    [RelayCommand]
    private async Task ShowSettingsAsync()
    {
        var page = ActivatorUtilities.CreateInstance<SettingsViewModel>(_services);
        if (await ShowOverlayAsync(page) && page.RestartRequired)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Settings_Title"), Loc.Get("Settings_RestartRequired"));
        }
    }

    [RelayCommand]
    private Task ShowFirstRunAsync() => ShowOverlayAsync(ActivatorUtilities.CreateInstance<FirstRunViewModel>(_services));

    // ----- Change tracking ------------------------------------------------------------------

    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e) => OnPropertyChanged(nameof(HasDocuments));

    private void OnActiveDocumentChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ActiveDocument));
        Inspector.Inspect(ActiveDocument as IInspectable);
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(GameText));
        OnPropertyChanged(nameof(HasProject));
        SaveProjectCommand.NotifyCanExecuteChanged();
        SaveProjectAsCommand.NotifyCanExecuteChanged();
        CloseProjectCommand.NotifyCanExecuteChanged();
        if (e.PropertyName == nameof(IProjectSession.UndoStack))
        {
            ObserveUndoStack();
        }
    }

    private void ObserveUndoStack()
    {
        if (_observedUndoStack is not null)
        {
            _observedUndoStack.PropertyChanged -= OnUndoStackChanged;
        }

        _observedUndoStack = Session.UndoStack;
        _observedUndoStack.PropertyChanged += OnUndoStackChanged;
        OnUndoStackChanged(null, new PropertyChangedEventArgs(null));
    }

    private void OnUndoStackChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }

    private void RefreshWelcome() => (_documents.Find(WelcomeViewModel.Id) as WelcomeViewModel)?.Refresh();
}
