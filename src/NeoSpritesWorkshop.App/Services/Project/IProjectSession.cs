using System.ComponentModel;

namespace NeoSpritesWorkshop.App.Services.Project;

/// <summary>
/// Minimal description of the open project used by the shell (title bar, explorer, status bar).
/// TODO(T10): expose the real <c>NeoGeo.Core.Project.NeoProject</c> next to (or instead of) this record.
/// </summary>
public sealed record ProjectInfo(string Name, string GameCode, string? GameTitle);

/// <summary>Format of the file the current project was loaded from.</summary>
public enum ProjectFileFormat
{
    /// <summary>Never saved.</summary>
    None,

    /// <summary>Legacy <c>.ngp</c> (v1), opened through the import (README D5/D10).</summary>
    LegacyV1,

    /// <summary>Current JSON format (project-format-v2.md).</summary>
    V2,
}

/// <summary>Undo/redo history of the project (implemented by T10).</summary>
public interface IUndoStack : INotifyPropertyChanged
{
    bool CanUndo { get; }

    bool CanRedo { get; }

    /// <summary>Description of the next undoable command (for menus/tooltips), or null.</summary>
    string? UndoDescription { get; }

    string? RedoDescription { get; }

    void Undo();

    void Redo();
}

/// <summary>
/// The current project: model, file path, modified state, undo stack and change notifications.
/// All views share this session; documents subscribe to <see cref="ProjectChanged"/>.
/// </summary>
public interface IProjectSession : INotifyPropertyChanged
{
    /// <summary>The open project, or null when none is open.</summary>
    ProjectInfo? Project { get; }

    bool HasProject { get; }

    /// <summary>Path of the project file, or null for a new unsaved project.</summary>
    string? FilePath { get; }

    ProjectFileFormat FileFormat { get; }

    bool IsModified { get; }

    IUndoStack UndoStack { get; }

    /// <summary>Raised when a project is created, opened or closed.</summary>
    event EventHandler? ProjectChanged;

    /// <summary>Creates a new, unsaved project for <paramref name="gameCode"/>.</summary>
    void New(string gameCode, string? gameTitle);

    /// <summary>Opens a v2 project or imports a v1 <c>.ngp</c>.</summary>
    Task OpenAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Saves the project in v2 format to <paramref name="path"/>.</summary>
    Task SaveAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Writes a legacy v1 copy of the project (README D10).</summary>
    Task ExportV1Async(string path, CancellationToken cancellationToken = default);

    void Close();
}
