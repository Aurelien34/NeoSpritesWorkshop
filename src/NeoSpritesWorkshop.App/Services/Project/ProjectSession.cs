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
/// serializer makes the <c>.v1.bak</c> copy before the first rewrite of the original file. When the v1 content would
/// not change, the file is left untouched (byte-identical, no backup).</item>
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

    public event EventHandler? Saved;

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

        var diagnostics = UnchangedV1SaveDiagnostics(path, format) is { } loss ? loss : _serializer.Save(Project, path, format);
        _undo.Inner.MarkSaved();
        _logger.LogInformation("Project saved: {Path} ({Format})", Project.FilePath, Project.FileFormat);
        foreach (var diagnostic in diagnostics)
        {
            _logger.Log(ToLogLevel(diagnostic.Severity), "{Diagnostic}", diagnostic);
        }

        RaiseStateChanged();
        Saved?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(diagnostics);
    }

    public void Close()
    {
        if (Project is not null)
        {
            Attach(null, null);
        }
    }

    /// <summary>
    /// When saving a v1 document as v1 over its own file and the v1 content would not change, the file is left
    /// untouched (and no <c>.v1.bak</c> is made): the zlib stream written by the old tool cannot be reproduced byte for
    /// byte, and an unchanged project must not show up as a binary change in the user's repository (NeoBubbleMan).
    /// Returns the export diagnostics in that case, null when the file must be written.
    /// </summary>
    private List<ProjectDiagnostic>? UnchangedV1SaveDiagnostics(string path, ProjectFileFormat? format)
    {
        var project = Project!;
        if (project.FileFormat != ProjectFileFormat.V1
            || format is not (null or ProjectFileFormat.V1)
            || _serializer.LegacyExporter is not { } exporter
            || project.FilePath is null
            || !string.Equals(Path.GetFullPath(project.FilePath), Path.GetFullPath(path), ProjectSerializer.PathComparison)
            || !File.Exists(path))
        {
            return null;
        }

        var diagnostics = new List<ProjectDiagnostic>();
        using var exported = new MemoryStream();
        exporter.Export(project, exported, diagnostics);
        return SameV1Content(File.ReadAllBytes(path), exported.ToArray()) ? diagnostics : null;
    }

    /// <summary>True when both v1 files hold the same JSON (zlib streams are compared once inflated).</summary>
    internal static bool SameV1Content(byte[] a, byte[] b)
    {
        try
        {
            return Decode(a).AsSpan().SequenceEqual(Decode(b));
        }
        catch (InvalidDataException)
        {
            return false;
        }

        static byte[] Decode(byte[] content)
        {
            if (content.Length == 0 || content[0] != 0x78)
            {
                return content;
            }

            using var input = new MemoryStream(content);
            using var z = new System.IO.Compression.ZLibStream(input, System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            z.CopyTo(output);
            return output.ToArray();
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
