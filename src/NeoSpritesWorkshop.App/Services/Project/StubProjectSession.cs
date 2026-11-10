using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace NeoSpritesWorkshop.App.Services.Project;

/// <summary>Raised by operations that need the project model (T10/T07) while it does not exist yet.</summary>
public sealed class ProjectFeatureNotAvailableException(string message) : NotSupportedException(message);

// TODO(T10): replace with a session backed by NeoGeo.Core.Project (ProjectSerializer, NeoProject, undo stack).
// TODO(T07): opening a v1 .ngp goes through the legacy import.
/// <summary>
/// Placeholder <see cref="IProjectSession"/>. It keeps the shell usable before T10:
/// <list type="bullet">
/// <item><see cref="New"/> creates an in-memory project;</item>
/// <item><see cref="OpenAsync"/> only checks that the file exists and records its path (no parsing);</item>
/// <item><see cref="SaveAsync"/> and <see cref="ExportV1Async"/> refuse to write, so that a user file
/// (e.g. a NeoBubbleMan <c>.ngp</c>) can never be overwritten with placeholder content.</item>
/// </list>
/// </summary>
public sealed partial class StubProjectSession : ObservableObject, IProjectSession
{
    private readonly ILogger<StubProjectSession> _logger;

    public StubProjectSession(ILogger<StubProjectSession> logger) => _logger = logger;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProject))]
    public partial ProjectInfo? Project { get; private set; }

    [ObservableProperty]
    public partial string? FilePath { get; private set; }

    [ObservableProperty]
    public partial ProjectFileFormat FileFormat { get; private set; }

    [ObservableProperty]
    public partial bool IsModified { get; private set; }

    public bool HasProject => Project is not null;

    public IUndoStack UndoStack { get; } = new EmptyUndoStack();

    public event EventHandler? ProjectChanged;

    public void New(string gameCode, string? gameTitle)
    {
        Project = new ProjectInfo("Untitled", gameCode, gameTitle);
        FilePath = null;
        FileFormat = ProjectFileFormat.None;
        IsModified = true;
        _logger.LogInformation("New project for {Game}", gameCode);
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task OpenAsync(string path, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("Project file not found.", path);
        }

        // A v2 file is JSON (starts with '{'); anything else is treated as a legacy v1 file.
        var isV2 = false;
        using (var stream = File.OpenRead(path))
        {
            int b;
            while ((b = stream.ReadByte()) is ' ' or '\t' or '\r' or '\n' or 0xEF or 0xBB or 0xBF)
            {
            }

            isV2 = b == '{';
        }

        Project = new ProjectInfo(Path.GetFileNameWithoutExtension(path), "unknown", null);
        FilePath = Path.GetFullPath(path);
        FileFormat = isV2 ? ProjectFileFormat.V2 : ProjectFileFormat.LegacyV1;
        IsModified = false;
        _logger.LogWarning("Project model not implemented yet (T10): {Path} opened as an empty placeholder ({Format})", path, FileFormat);
        ProjectChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task SaveAsync(string path, CancellationToken cancellationToken = default) =>
        throw new ProjectFeatureNotAvailableException("Saving projects is not available yet (T10).");

    public Task ExportV1Async(string path, CancellationToken cancellationToken = default) =>
        throw new ProjectFeatureNotAvailableException("The v1 export is not available yet (T07/T10).");

    public void Close()
    {
        if (Project is null)
        {
            return;
        }

        Project = null;
        FilePath = null;
        FileFormat = ProjectFileFormat.None;
        IsModified = false;
        ProjectChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class EmptyUndoStack : ObservableObject, IUndoStack
    {
        public bool CanUndo => false;

        public bool CanRedo => false;

        public string? UndoDescription => null;

        public string? RedoDescription => null;

        public void Undo()
        {
        }

        public void Redo()
        {
        }
    }
}
