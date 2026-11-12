using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.ViewModels.Code;

/// <summary>Scene offered by the scene selector of the code panel.</summary>
public sealed record CodeSceneChoice(Guid Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>File, clipboard and shell operations of the code panel (replaced by a fake in tests).</summary>
public interface ICodeFileService
{
    /// <summary>Asks where to save the assembly file; null when cancelled.</summary>
    Task<string?> PickAssemblyToSaveAsync(string suggestedPath);

    /// <summary>Puts text on the clipboard; false when no clipboard is available.</summary>
    Task<bool> SetClipboardTextAsync(string text);

    /// <summary>Opens a folder in the file manager; false when it cannot be opened.</summary>
    Task<bool> OpenFolderAsync(string directory);
}

/// <summary>
/// "Generated code" bottom panel (T27, ux-spec P7): assembly of the chosen scene, always up to date. Options are
/// stored in the project (<see cref="CodeExportOptions"/>), generation runs off the UI thread after a short delay
/// whenever the project changes.
/// </summary>
public sealed partial class CodePanelViewModel : ObservableObject, IToolPanel, IDisposable
{
    public const string Id = "code.generated";

    /// <summary>Default quiet time before a change of the project regenerates the code.</summary>
    public static readonly TimeSpan DefaultDelay = TimeSpan.FromMilliseconds(300);

    private readonly IProjectSession _session;
    private readonly ICodeFileService _files;
    private readonly IDialogService _dialogs;
    private readonly IStatusService _status;
    private readonly ILogger<CodePanelViewModel> _logger;
    private NeoProject? _project;
    private CancellationTokenSource? _pending;
    private CodeGenerationResult _result = CodeGenerationResult.Empty;
    private bool _loading;
    private bool _wasModified;
    private int _generation;

    public CodePanelViewModel(
        IProjectSession session,
        ICodeFileService files,
        IDialogService dialogs,
        IStatusService status,
        ILogger<CodePanelViewModel> logger)
    {
        _session = session;
        _files = files;
        _dialogs = dialogs;
        _status = status;
        _logger = logger;
        _wasModified = session.IsModified;
        _session.ProjectChanged += OnProjectChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        Attach(_session.Project);
    }

    /// <summary>Raised on the thread that generated (the UI thread) after each regeneration.</summary>
    public event EventHandler? CodeChanged;

    /// <summary>Raised when the user picks a block in the navigation list; the view scrolls to it.</summary>
    public event EventHandler<CodeBlockInfo>? BlockNavigationRequested;

    public string PanelId => Id;

    public string Title => Loc.Get("Code_PanelTitle");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Bottom;

    public int Order => 0;

    /// <summary>Quiet time before regenerating (tests shorten it).</summary>
    public TimeSpan Delay { get; set; } = DefaultDelay;

    public ObservableCollection<CodeSceneChoice> Scenes { get; } = [];

    public ObservableCollection<CodeBlockInfo> Blocks { get; } = [];

    public ObservableCollection<ProjectDiagnostic> Diagnostics { get; } = [];

    /// <summary>The generated assembly (empty without project, scene or on error).</summary>
    public string Text => _result.Text ?? string.Empty;

    public CodeGenerationResult Result => _result;

    public bool HasProject => _project is not null;

    [ObservableProperty]
    public partial CodeSceneChoice? SelectedScene { get; set; }

    [ObservableProperty]
    public partial string Prefix { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool FixPalettes { get; set; } = true;

    [ObservableProperty]
    public partial bool FixMap { get; set; } = true;

    [ObservableProperty]
    public partial bool SpritePalettes { get; set; } = true;

    [ObservableProperty]
    public partial bool Scb1 { get; set; } = true;

    [ObservableProperty]
    public partial bool Scb2 { get; set; } = true;

    [ObservableProperty]
    public partial bool Scb3 { get; set; } = true;

    [ObservableProperty]
    public partial bool Scb4 { get; set; } = true;

    [ObservableProperty]
    public partial string OutputPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ExportOnSave { get; set; }

    /// <summary>Block chosen in the navigation list (reset after each regeneration).</summary>
    [ObservableProperty]
    public partial CodeBlockInfo? SelectedBlock { get; set; }

    /// <summary>Message shown instead of the code (no project, no scene, export error), or null.</summary>
    [ObservableProperty]
    public partial string? Notice { get; private set; }

    [ObservableProperty]
    public partial string BudgetText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsOverBudget { get; private set; }

    [ObservableProperty]
    public partial bool IsGenerating { get; private set; }

    [ObservableProperty]
    public partial int LineCount { get; private set; }

    /// <summary>Prefix used when the field is empty (project file name or scene name), for the placeholder text.</summary>
    [ObservableProperty]
    public partial string PrefixPlaceholder { get; private set; } = string.Empty;

    /// <summary>Output path resolved against the project folder, or null when none is set.</summary>
    public string? ResolvedOutputPath => ResolveOutputPath(OutputPath);

    public void Dispose()
    {
        _session.ProjectChanged -= OnProjectChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
        Attach(null);
        CancelPending();
    }

    /// <summary>Regenerates now (without the delay) and completes when the new code is shown.</summary>
    public async Task RegenerateAsync()
    {
        CancelPending();
        var generation = ++_generation;
        var result = await GenerateCoreAsync(CancellationToken.None);
        if (generation == _generation)
        {
            Show(result);
        }
    }

    /// <summary>Asks for a regeneration after <see cref="Delay"/> of quiet; later requests replace this one.</summary>
    public void RequestRegeneration()
    {
        CancelPending();
        var cts = new CancellationTokenSource();
        _pending = cts;
        _ = RunDelayedAsync(cts);
    }

    /// <summary>Completes when no regeneration is waiting or running (tests).</summary>
    public async Task WaitForIdleAsync()
    {
        while (_pending is not null || IsGenerating)
        {
            await Task.Delay(10);
        }
    }

    /// <summary>Generates the code from the current state of the project, ignoring what is shown (copy, save, export).</summary>
    public Task<CodeGenerationResult> GenerateFreshAsync() => GenerateCoreAsync(CancellationToken.None);

    [RelayCommand]
    private async Task CopyAllAsync()
    {
        var result = await GenerateFreshAsync();
        if (result.Text is null)
        {
            await ReportAsync(result);
            return;
        }

        _status.Message = await _files.SetClipboardTextAsync(result.Text)
            ? Loc.Format("Code_Copied", CountLines(result.Text))
            : Loc.Get("Code_ClipboardUnavailable");
    }

    [RelayCommand]
    private async Task SaveAsAsync()
    {
        if (_project is null)
        {
            return;
        }

        var suggested = ResolvedOutputPath ?? Path.Combine(ProjectDirectory ?? string.Empty, DefaultFileName());
        if (await _files.PickAssemblyToSaveAsync(suggested) is { } path)
        {
            await WriteAsync(path, remember: false);
        }
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (_project is null)
        {
            return;
        }

        if (ResolvedOutputPath is { } path)
        {
            await WriteAsync(path, remember: false);
        }
        else if (await _files.PickAssemblyToSaveAsync(Path.Combine(ProjectDirectory ?? string.Empty, DefaultFileName())) is { } chosen)
        {
            await WriteAsync(chosen, remember: true);
        }
    }

    [RelayCommand]
    private async Task BrowseOutputAsync()
    {
        if (_project is null)
        {
            return;
        }

        var suggested = ResolvedOutputPath ?? Path.Combine(ProjectDirectory ?? string.Empty, DefaultFileName());
        if (await _files.PickAssemblyToSaveAsync(suggested) is { } chosen)
        {
            OutputPath = ToStoredPath(chosen);
        }
    }

    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        var directory = ResolvedOutputPath is { } p ? Path.GetDirectoryName(p) : ProjectDirectory;
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            _status.Message = Loc.Get("Code_NoFolder");
            return;
        }

        if (!await _files.OpenFolderAsync(directory))
        {
            _status.Message = Loc.Get("Code_NoFolder");
        }
    }

    partial void OnSelectedSceneChanged(CodeSceneChoice? value) => OptionChanged();

    partial void OnPrefixChanged(string value) => OptionChanged();

    partial void OnFixPalettesChanged(bool value) => OptionChanged();

    partial void OnFixMapChanged(bool value) => OptionChanged();

    partial void OnSpritePalettesChanged(bool value) => OptionChanged();

    partial void OnScb1Changed(bool value) => OptionChanged();

    partial void OnScb2Changed(bool value) => OptionChanged();

    partial void OnScb3Changed(bool value) => OptionChanged();

    partial void OnScb4Changed(bool value) => OptionChanged();

    partial void OnOutputPathChanged(string value)
    {
        OnPropertyChanged(nameof(ResolvedOutputPath));
        OptionChanged();
    }

    partial void OnExportOnSaveChanged(bool value) => OptionChanged();

    partial void OnSelectedBlockChanged(CodeBlockInfo? value)
    {
        if (value is not null && !_loading)
        {
            BlockNavigationRequested?.Invoke(this, value);
        }
    }

    private string? ProjectDirectory => _session.FilePath is { Length: > 0 } f ? Path.GetDirectoryName(Path.GetFullPath(f)) : null;

    private string DefaultFileName()
    {
        var prefix = string.IsNullOrWhiteSpace(Prefix) ? PrefixPlaceholder : Prefix;
        return (string.IsNullOrWhiteSpace(prefix) ? "scene" : prefix) + ".s";
    }

    private string? ResolveOutputPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        if (Path.IsPathRooted(path))
        {
            return path;
        }

        return ProjectDirectory is { } dir ? Path.GetFullPath(Path.Combine(dir, path)) : Path.GetFullPath(path);
    }

    /// <summary>Path stored in the project: relative to the project file when it is saved, otherwise absolute.</summary>
    private string ToStoredPath(string absolutePath) =>
        ProjectDirectory is { } dir ? Path.GetRelativePath(dir, absolutePath) : absolutePath;

    private async Task WriteAsync(string path, bool remember)
    {
        var result = await GenerateFreshAsync();
        if (result.Text is null)
        {
            await ReportAsync(result);
            return;
        }

        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllTextAsync(path, result.Text, CodeGenerator.FileEncoding);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            _logger.LogWarning(ex, "Cannot write {Path}", path);
            await _dialogs.ShowMessageAsync(Loc.Get("Code_ExportFailedTitle"), Loc.Format("Code_ExportFailed", path, ex.Message), DialogSeverity.Error);
            return;
        }

        _logger.LogInformation("Assembly exported: {Path}", path);
        if (remember)
        {
            OutputPath = ToStoredPath(path);
        }

        _status.Message = result.ErrorCount > 0
            ? Loc.Format("Code_ExportedWithWarnings", path, result.ErrorCount + result.WarningCount)
            : Loc.Format("Code_Exported", path);
    }

    private async Task ReportAsync(CodeGenerationResult result)
    {
        var message = result.Error ?? Loc.Get("Code_NoScene");
        _status.Message = message;
        await _dialogs.ShowMessageAsync(Loc.Get("Code_ExportFailedTitle"), message, DialogSeverity.Error);
    }

    private async Task<CodeGenerationResult> GenerateCoreAsync(CancellationToken ct)
    {
        if (_project is null)
        {
            return CodeGenerationResult.Empty;
        }

        CodeSnapshot? snapshot;
        try
        {
            snapshot = CodeSnapshot.Capture(_project, SelectedScene?.Id, CurrentSettings());
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return CodeGenerationResult.Empty with { Error = ex.Message };
        }

        if (snapshot is null)
        {
            return CodeGenerationResult.Empty;
        }

        IsGenerating = true;
        try
        {
            return await Task.Run(() => CodeGenerator.Generate(snapshot), ct);
        }
        finally
        {
            IsGenerating = false;
        }
    }

    private async Task RunDelayedAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(Delay, cts.Token);
            var generation = ++_generation;
            var result = await GenerateCoreAsync(cts.Token);
            if (!cts.IsCancellationRequested && generation == _generation)
            {
                Show(result);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Code generation failed");
        }
        finally
        {
            if (ReferenceEquals(_pending, cts))
            {
                _pending = null;
            }

            cts.Dispose();
        }
    }

    private void CancelPending()
    {
        var pending = _pending;
        _pending = null;
        try
        {
            pending?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void Show(CodeGenerationResult result)
    {
        _result = result;
        _loading = true;
        try
        {
            Blocks.Clear();
            foreach (var block in result.Blocks)
            {
                Blocks.Add(block);
            }

            Diagnostics.Clear();
            foreach (var diagnostic in result.Diagnostics.OrderByDescending(d => d.Severity))
            {
                Diagnostics.Add(diagnostic);
            }

            SelectedBlock = null;
        }
        finally
        {
            _loading = false;
        }

        Notice = !HasProject
            ? Loc.Get("Code_NoProject")
            : result.Error is not null
                ? Loc.Format("Code_Error", result.Error)
                : result.Text is null ? Loc.Get("Code_NoScene") : null;
        BudgetText = result.Budgets is { } b
            ? Loc.Format("Code_Budgets", b.Sprites, b.SpriteLimit, b.Palettes, b.PaletteLimit)
            : string.Empty;
        IsOverBudget = result.Budgets?.IsOverBudget ?? false;
        LineCount = result.Text is null ? 0 : CountLines(result.Text);
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Result));
        CodeChanged?.Invoke(this, EventArgs.Empty);
    }

    private static int CountLines(string text)
    {
        var count = 1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
            {
                count++;
            }
        }

        return count;
    }

    private ExportSettings CurrentSettings()
    {
        var settings = (_project?.Export ?? new ExportSettings()).Clone();
        settings.Prefix = string.IsNullOrWhiteSpace(Prefix) ? null : Prefix.Trim();
        settings.FixPalettes = FixPalettes;
        settings.FixMap = FixMap;
        settings.SpritePalettes = SpritePalettes;
        settings.Scb1 = Scb1;
        settings.Scb2 = Scb2;
        settings.Scb3 = Scb3;
        settings.Scb4 = Scb4;
        settings.OutputPath = string.IsNullOrWhiteSpace(OutputPath) ? null : OutputPath.Trim();
        return settings;
    }

    /// <summary>A control changed: store the options in the project (one undo step) and regenerate.</summary>
    private void OptionChanged()
    {
        if (_loading || _project is null)
        {
            return;
        }

        var current = CodeExportOptions.Read(_project);

        // Nothing is stored for the default scene (the first one) until the user picks another.
        var sceneId = current.SceneId is null && SelectedScene?.Id == _project.Scenes.FirstOrDefault()?.Id ? null : SelectedScene?.Id;
        var options = new CodeExportOptions(CurrentSettings(), sceneId, ExportOnSave);
        if (OptionsEqual(current, options))
        {
            return;
        }

        _loading = true;
        try
        {
            _session.UndoStack.Execute(new SetCodeExportOptionsCommand(_project, options));
        }
        finally
        {
            _loading = false;
        }

        RequestRegeneration();
    }

    private static bool OptionsEqual(CodeExportOptions a, CodeExportOptions b)
    {
        var (x, y) = (a.Settings, b.Settings);
        return a.SceneId == b.SceneId && a.ExportOnSave == b.ExportOnSave
            && x.Prefix == y.Prefix && x.OutputPath == y.OutputPath
            && x.FixPalettes == y.FixPalettes && x.FixMap == y.FixMap && x.SpritePalettes == y.SpritePalettes
            && x.Scb1 == y.Scb1 && x.Scb2 == y.Scb2 && x.Scb3 == y.Scb3 && x.Scb4 == y.Scb4;
    }

    /// <summary>Copies the project's options into the controls (project opened, undo, scenes changed).</summary>
    private void LoadFromProject()
    {
        _loading = true;
        try
        {
            Scenes.Clear();
            if (_project is not null)
            {
                foreach (var scene in _project.Scenes)
                {
                    Scenes.Add(new CodeSceneChoice(scene.Id, scene.Name));
                }
            }

            var options = _project is null ? null : CodeExportOptions.Read(_project);
            SelectedScene = options is null ? null : Scenes.FirstOrDefault(s => s.Id == options.SceneId) ?? Scenes.FirstOrDefault();
            var settings = options?.Settings ?? new ExportSettings();
            Prefix = settings.Prefix ?? string.Empty;
            FixPalettes = settings.FixPalettes;
            FixMap = settings.FixMap;
            SpritePalettes = settings.SpritePalettes;
            Scb1 = settings.Scb1;
            Scb2 = settings.Scb2;
            Scb3 = settings.Scb3;
            Scb4 = settings.Scb4;
            OutputPath = settings.OutputPath ?? string.Empty;
            ExportOnSave = options?.ExportOnSave ?? false;
            UpdatePrefixPlaceholder();
        }
        finally
        {
            _loading = false;
        }

        OnPropertyChanged(nameof(HasProject));
        OnPropertyChanged(nameof(ResolvedOutputPath));
    }

    private void UpdatePrefixPlaceholder()
    {
        if (_project is null || _project.Scenes.Count == 0)
        {
            PrefixPlaceholder = string.Empty;
            return;
        }

        var scene = _project.Scenes.FirstOrDefault(s => s.Id == SelectedScene?.Id) ?? _project.Scenes[0];
        PrefixPlaceholder = NeoGeo.Core.Export.AsmExporter.ResolvePrefix(_project, scene, new ExportSettings());
    }

    private void Attach(NeoProject? project)
    {
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
        }

        _project = project;
        if (_project is not null)
        {
            _project.DocumentChanged += OnDocumentChanged;
        }

        LoadFromProject();
        if (_project is null)
        {
            CancelPending();
            Show(CodeGenerationResult.Empty);
        }
        else
        {
            RequestRegeneration();
        }
    }

    private void OnProjectChanged(object? sender, EventArgs e)
    {
        _wasModified = _session.IsModified;
        Attach(_session.Project);
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (e.Scope.HasFlag(DocumentChangeScope.Export) || e.Scope.HasFlag(DocumentChangeScope.Scenes) || e.Scope.HasFlag(DocumentChangeScope.Metadata))
        {
            // An undo/redo or another view changed the options or the scene list: refresh the controls.
            if (!_loading)
            {
                LoadFromProject();
            }
        }

        RequestRegeneration();
    }

    /// <summary>
    /// "Export on save": the project session has no save event, so a save is recognized by the project going from
    /// modified to saved while its file has just been written (an undo back to the saved state does not touch the file).
    /// </summary>
    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var modified = _session.IsModified;
        var saved = _wasModified && !modified;
        _wasModified = modified;
        if (!saved || !ExportOnSave || _project is null || ResolvedOutputPath is not { } path)
        {
            return;
        }

        if (_session.FilePath is { } file && File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromSeconds(10))
        {
            UpdatePrefixPlaceholder();
            _ = WriteAsync(path, remember: false);
        }
    }
}
