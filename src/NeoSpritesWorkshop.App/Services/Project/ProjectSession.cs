using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.Services.Project;

/// <summary>
/// <see cref="IProjectSession"/> backed by the core model: <see cref="ProjectSerializer"/> (built by
/// <c>DefaultProjectSerializer.Create()</c>: v1 import and export wired) and one <see cref="UndoStack"/> per document.
/// <list type="bullet">
/// <item>The modified flag is the undo stack's (<see cref="UndoStack.IsModified"/>): a new project is not modified
/// until its first edit.</item>
/// <item>Saving keeps the format of origin by default (README D10): a v1 document is rewritten as v1 in place; the
/// serializer makes the <c>.v1.bak</c> copy before the first rewrite of the original file.</item>
/// <item>Loading and saving run synchronously on the calling (UI) thread: project files are small, and the document
/// must not be edited while it is being serialized.</item>
/// </list>
/// </summary>
public sealed class ProjectSession : ObservableObject, IProjectSession
{
    private static readonly string[] StateProperties =
    [
        nameof(Project), nameof(HasProject), nameof(ProjectName), nameof(GameTitle),
        nameof(FilePath), nameof(FileFormat), nameof(IsModified), nameof(UndoStack),
    ];

    private readonly ProjectSerializer _serializer;
    private readonly ILogger<ProjectSession> _logger;
    private ProjectUndoStack? _undo;

    public ProjectSession(ProjectSerializer serializer, ILogger<ProjectSession> logger)
    {
        _serializer = serializer;
        _logger = logger;
    }

    public event EventHandler? ProjectChanged;

    public NeoProject? Project { get; private set; }

    public bool HasProject => Project is not null;

    public string? ProjectName => Project is null
        ? null
        : FilePath is { } path ? Path.GetFileNameWithoutExtension(path) : Loc.Get("Project_Untitled");

    public string? GameTitle { get; private set; }

    public string? FilePath => Project?.FilePath;

    public ProjectFileFormat FileFormat => Project?.FileFormat ?? ProjectFileFormat.New;

    public bool IsModified => _undo?.IsModified ?? false;

    public IUndoStack UndoStack => (IUndoStack?)_undo ?? EmptyUndoStack.Instance;

    public void New(string gameCode, string? gameTitle)
    {
        Attach(NeoProject.CreateNew(gameCode), gameTitle);
        _logger.LogInformation("New project for {Game}", gameCode);
    }

    public Task<IReadOnlyList<ProjectDiagnostic>> OpenAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _serializer.Load(path);
        Attach(result.Project, null);
        _logger.LogInformation("Project loaded: {Path} ({Format}, {Count} diagnostics)", Project!.FilePath, Project.FileFormat, result.Diagnostics.Count);
        foreach (var diagnostic in result.Diagnostics)
        {
            _logger.Log(ToLogLevel(diagnostic.Severity), "{Diagnostic}", diagnostic);
        }

        return Task.FromResult(result.Diagnostics);
    }

    public IReadOnlyList<ProjectDiagnostic> GetV1DataLoss() =>
        Project is null || _serializer.LegacyExporter is null ? [] : _serializer.LegacyExporter.GetDataLoss(Project);

    public Task<IReadOnlyList<ProjectDiagnostic>> SaveAsync(string path, ProjectFileFormat? format = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Project is null || _undo is null)
        {
            throw new InvalidOperationException("No project is open.");
        }

        var diagnostics = _serializer.Save(Project, path, format);
        _undo.Inner.MarkSaved();
        _logger.LogInformation("Project saved: {Path} ({Format})", Project.FilePath, Project.FileFormat);
        foreach (var diagnostic in diagnostics)
        {
            _logger.Log(ToLogLevel(diagnostic.Severity), "{Diagnostic}", diagnostic);
        }

        RaiseStateChanged();
        return Task.FromResult(diagnostics);
    }

    public void Close()
    {
        if (Project is not null)
        {
            Attach(null, null);
        }
    }

    private void Attach(NeoProject? project, string? gameTitle)
    {
        if (_undo is not null)
        {
            _undo.PropertyChanged -= OnUndoStackChanged;
        }

        Project = project;
        GameTitle = gameTitle;
        _undo = project is null ? null : new ProjectUndoStack(new UndoStack(project));
        if (_undo is not null)
        {
            _undo.PropertyChanged += OnUndoStackChanged;
        }

        RaiseStateChanged();
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnUndoStackChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IUndoStack.IsModified))
        {
            OnPropertyChanged(nameof(IsModified));
        }
    }

    private void RaiseStateChanged()
    {
        foreach (var name in StateProperties)
        {
            OnPropertyChanged(name);
        }
    }

    private static LogLevel ToLogLevel(DiagnosticSeverity severity) => severity switch
    {
        DiagnosticSeverity.Error => LogLevel.Error,
        DiagnosticSeverity.Warning => LogLevel.Warning,
        _ => LogLevel.Information,
    };
}
