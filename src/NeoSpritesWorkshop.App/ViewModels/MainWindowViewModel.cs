using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Project;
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
        IToolPanelService panelService,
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
        panelService.ShowRequested += (_, id) => ShowPanel(id);
        ObserveUndoStack();
    }

    /// <summary>Shows a tool panel: its area becomes visible and, for a bottom panel, its tab is selected.</summary>
    public void ShowPanel(string panelId)
    {
        if (BottomPanels.FirstOrDefault(p => p.PanelId == panelId) is { } bottom)
        {
            IsBottomPanelVisible = true;
            SelectedBottomPanel = bottom;
        }
        else if (LeftPanels.Any(p => p.PanelId == panelId))
        {
            IsLeftPanelVisible = true;
        }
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
            if (!Session.HasProject)
            {
                return app;
            }

            var name = Session.FilePath is null ? Session.ProjectName : Path.GetFileName(Session.FilePath);
            var game = GameName;
            return $"{name}{(Session.IsModified ? " •" : string.Empty)} — {(game is null ? string.Empty : game + " — ")}{app}";
        }
    }

    public string GameText => GameName is { } game ? Loc.Format("Toolbar_Game", game) : Loc.Get("Toolbar_NoGame");

    private string? GameName => Session.GameTitle ?? (string.IsNullOrEmpty(Session.Project?.GameCode) ? null : Session.Project.GameCode);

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

    /// <summary>True in Debug builds: shows the internal test pages (View menu).</summary>
#if DEBUG
    public static bool IsDebugBuild => true;
#else
    public static bool IsDebugBuild => false;
#endif

    /// <summary>Opens the internal <see cref="Controls.PixelCanvas"/> test page (Debug builds only, T21a).</summary>
    [RelayCommand]
    public void ShowPixelCanvasDemo()
    {
        if (IsDebugBuild)
        {
            _documents.Open(_documents.Find(Controls.Demo.PixelCanvasDemoViewModel.Id) ?? new Controls.Demo.PixelCanvasDemoViewModel());
        }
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

        IReadOnlyList<ProjectDiagnostic> diagnostics;
        try
        {
            diagnostics = await Session.OpenAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or FormatException
            or ProjectFormatException)
        {
            _logger.LogError(ex, "Could not open {Path}", path);
            await _dialogs.ShowMessageAsync(Loc.Get("Error_Title"), Loc.Format("Error_OpenFailed", path, ex.Message), DialogSeverity.Error);
            return false;
        }

        Settings.AddRecentProject(path);
        Status.Message = Loc.Format("Status_Opened", path);
        _logger.LogInformation("Project opened: {Path}", path);

        // Import remarks (approximations, ignored data…) are shown; informational ones only go to the journal.
        var warnings = diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        if (warnings.Count > 0)
        {
            await _dialogs.ShowMessageAsync(
                Loc.Get("Load_WarningsTitle"),
                Loc.Format("Load_WarningsMessage", Path.GetFileName(path), FormatDiagnostics(warnings)),
                DialogSeverity.Warning);
        }

        return true;
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private Task SaveProjectAsync() => SaveAsync(saveAs: false);

    [RelayCommand(CanExecute = nameof(HasProject))]
    private Task SaveProjectAsAsync() => SaveAsync(saveAs: true);

    [RelayCommand(CanExecute = nameof(CanConvertToV2))]
    private Task ConvertToV2Async() => ConvertProjectToV2Async();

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

    /// <summary>True when the open document comes from (and is saved back to) a legacy v1 file.</summary>
    public bool CanConvertToV2 => Session.HasProject && Session.FileFormat == ProjectFileFormat.V1;

    /// <summary>
    /// Saves the project (README D10). A v1 document is saved back as v1 in place; the first save of the document in
    /// the session asks Save (v1, default) / Convert to v2… / Save As… / Cancel and lists what v1 would lose (asked
    /// again only for a data loss not shown before). A v2 document is saved in place;
    /// a never-saved one asks for a path (v2). Save As asks for the format (the document's one first), then a path.
    /// Returns true if saved.
    /// </summary>
    public async Task<bool> SaveAsync(bool saveAs)
    {
        if (!Session.HasProject)
        {
            return false;
        }

        var path = Session.FilePath;
        if (saveAs)
        {
            var format = await AskSaveAsFormatAsync();
            if (format is null)
            {
                return false;
            }

            var target = await _dialogs.PickProjectToSaveAsync(Loc.Get("Dialog_SaveProject_Title"), path ?? SuggestedNewPath());
            return target is not null && await SaveToAsync(target, format.Value);
        }

        if (path is null)
        {
            var target = await _dialogs.PickProjectToSaveAsync(Loc.Get("Dialog_SaveProject_Title"), SuggestedNewPath());
            return target is not null && await SaveToAsync(target, ProjectFileFormat.V2);
        }

        if (Session.FileFormat != ProjectFileFormat.V1)
        {
            return await SaveToAsync(path, ProjectFileFormat.V2);
        }

        // The v1 confirmation is asked once per document and file in the session (user decision), and again only
        // when saving would lose data that was not shown when it was confirmed. Save As always asks the format.
        var loss = Session.GetV1DataLoss();
        var lossKey = string.Join("\n", loss.Select(d => d.Code + d.Message));
        if (_v1SaveConfirmed is { } confirmed
            && ReferenceEquals(confirmed.Project, Session.Project)
            && string.Equals(confirmed.Path, path, ProjectSerializer.PathComparison)
            && (loss.Count == 0 || confirmed.LossKey == lossKey))
        {
            return await SaveToAsync(path, ProjectFileFormat.V1);
        }

        var message = Loc.Format("SaveV1_Message", Path.GetFileName(path));
        if (loss.Count > 0)
        {
            message += "\n\n" + Loc.Format("SaveV1_DataLoss", FormatDiagnostics(loss));
        }

        var choice = await _dialogs.AskAsync(
            Loc.Get("SaveV1_Title"),
            message,
            [Loc.Get("SaveV1_Save"), Loc.Get("SaveV1_ConvertToV2"), Loc.Get("SaveV1_SaveAs"), Loc.Get("Common_Cancel")],
            cancelIndex: 3,
            loss.Count > 0 ? DialogSeverity.Warning : DialogSeverity.Information);
        switch (choice)
        {
            case 0:
                var saved = await SaveToAsync(path, ProjectFileFormat.V1);
                if (saved)
                {
                    _v1SaveConfirmed = (Session.Project!, path, lossKey);
                }

                return saved;
            case 1:
                return await ConvertProjectToV2Async();
            case 2:
                return await SaveAsync(saveAs: true);
            default:
                return false;
        }
    }

    /// <summary>Document, file and data loss for which "Save as v1" was confirmed in this session.</summary>
    private (NeoProject Project, string Path, string LossKey)? _v1SaveConfirmed;

    /// <summary>
    /// Explicit conversion of a v1 document to v2 (README D10): asks where to write it (the current file by
    /// default; the serializer then keeps the original as <c>.v1.bak</c>). Returns true if saved.
    /// </summary>
    public async Task<bool> ConvertProjectToV2Async()
    {
        if (!Session.HasProject)
        {
            return false;
        }

        var target = await _dialogs.PickProjectToSaveAsync(Loc.Get("Dialog_ConvertToV2_Title"), Session.FilePath ?? SuggestedNewPath());
        return target is not null && await SaveToAsync(target, ProjectFileFormat.V2);
    }

    /// <summary>Asks the format of a Save As (v1 lists its data loss). The document's format comes first (default).</summary>
    private async Task<ProjectFileFormat?> AskSaveAsFormatAsync()
    {
        var v1First = Session.FileFormat == ProjectFileFormat.V1;
        ProjectFileFormat[] formats = v1First ? [ProjectFileFormat.V1, ProjectFileFormat.V2] : [ProjectFileFormat.V2, ProjectFileFormat.V1];
        var message = Loc.Get("SaveAs_Message");
        var loss = Session.GetV1DataLoss();
        if (loss.Count > 0)
        {
            message += "\n\n" + Loc.Format("SaveV1_DataLoss", FormatDiagnostics(loss));
        }

        var choice = await _dialogs.AskAsync(
            Loc.Get("SaveAs_Title"),
            message,
            [.. formats.Select(f => Loc.Get(f == ProjectFileFormat.V1 ? "SaveAs_V1" : "SaveAs_V2")), Loc.Get("Common_Cancel")],
            cancelIndex: 2);
        return choice is 0 or 1 ? formats[choice] : null;
    }

    private async Task<bool> SaveToAsync(string path, ProjectFileFormat format)
    {
        try
        {
            await Session.SaveAsync(path, format);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            _logger.LogError(ex, "Could not save {Path}", path);
            await _dialogs.ShowMessageAsync(Loc.Get("Error_Title"), Loc.Format("Error_SaveFailed", path, ex.Message), DialogSeverity.Error);
            return false;
        }

        Settings.AddRecentProject(path);
        RefreshWelcome();
        Status.Message = Loc.Format("Status_Saved", path);
        _logger.LogInformation("Project saved: {Path} ({Format})", path, format);
        return true;
    }

    private string SuggestedNewPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Session.ProjectName + StartupOptions.ProjectExtension);

    /// <summary>Bulleted list of diagnostics, truncated after a few lines (the journal has them all).</summary>
    internal static string FormatDiagnostics(IReadOnlyList<ProjectDiagnostic> diagnostics)
    {
        const int MaxLines = 12;
        var lines = diagnostics.Take(MaxLines).Select(d => d.Location is null ? $"• {d.Message} ({d.Code})" : $"• {d.Location}: {d.Message} ({d.Code})").ToList();
        if (diagnostics.Count > MaxLines)
        {
            lines.Add(Loc.Format("Load_MoreDiagnostics", diagnostics.Count - MaxLines));
        }

        return string.Join('\n', lines);
    }

    /// <summary>
    /// If the project is modified, asks whether to save it. Returns true when the caller may proceed
    /// (saved or discarded), false if the user cancelled or the save failed.
    /// </summary>
    public async Task<bool> ConfirmDiscardOrSaveAsync()
    {
        if (!Session.IsModified || !Session.HasProject)
        {
            return true;
        }

        var choice = (SaveChangesChoice)await _dialogs.AskAsync(
            Loc.Get("SaveChanges_Title"),
            Loc.Format("SaveChanges_Message", Session.FilePath is null ? Session.ProjectName : Path.GetFileName(Session.FilePath)),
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
        OnPropertyChanged(nameof(CanConvertToV2));
        SaveProjectCommand.NotifyCanExecuteChanged();
        ConvertToV2Command.NotifyCanExecuteChanged();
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
