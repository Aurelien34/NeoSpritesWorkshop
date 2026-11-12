using System.ComponentModel;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;

namespace NeoSpritesWorkshop.App.Services.Project;

/// <summary>Undo/redo history of the open project (adapter over the core <see cref="UndoStack"/>).</summary>
public interface IUndoStack : INotifyPropertyChanged
{
    bool CanUndo { get; }

    bool CanRedo { get; }

    /// <summary>Description of the next undoable command (for menus/tooltips), or null.</summary>
    string? UndoDescription { get; }

    string? RedoDescription { get; }

    /// <summary>True when the document differs from its last saved state.</summary>
    bool IsModified { get; }

    /// <summary>Does <paramref name="command"/> on the project and records it (merging when it allows it).</summary>
    /// <exception cref="InvalidOperationException">No project is open.</exception>
    void Execute(IDocumentCommand command);

    /// <summary>Undoes the last command. Returns false if there is none.</summary>
    bool Undo();

    /// <summary>Redoes the last undone command. Returns false if there is none.</summary>
    bool Redo();
}

/// <summary>
/// The current project: model, file path, format of origin, modified state, undo stack and change notifications.
/// All views share this session; documents subscribe to <see cref="ProjectChanged"/> and to
/// <see cref="NeoProject.DocumentChanged"/>. Every edit goes through <see cref="UndoStack"/>.
/// </summary>
public interface IProjectSession : INotifyPropertyChanged
{
    /// <summary>The open project, or null when none is open.</summary>
    NeoProject? Project { get; }

    bool HasProject { get; }

    /// <summary>Display name: file name without extension, or "Untitled" for a never-saved project; null without project.</summary>
    string? ProjectName { get; }

    /// <summary>Title of the game when known (given at creation), otherwise null (show <see cref="NeoProject.GameCode"/>).</summary>
    string? GameTitle { get; }

    /// <summary>Path of the project file, or null for a new unsaved project.</summary>
    string? FilePath { get; }

    /// <summary>
    /// Format of the file the document was loaded from or last saved to (<see cref="ProjectFileFormat.New"/> when
    /// never saved). A <see cref="ProjectFileFormat.V1"/> document is saved back as v1 by default (README D10).
    /// </summary>
    ProjectFileFormat FileFormat { get; }

    /// <summary>
    /// True when the document differs from its file. A new project nobody edited yet is not modified: it holds
    /// nothing worth saving, so closing it does not ask for confirmation.
    /// </summary>
    bool IsModified { get; }

    IUndoStack UndoStack { get; }

    /// <summary>Raised when a project is created, opened or closed (not on edits: see <see cref="NeoProject.DocumentChanged"/>).</summary>
    event EventHandler? ProjectChanged;

    /// <summary>Raised after the project was written to its file by <see cref="SaveAsync"/> (UI thread).</summary>
    event EventHandler? Saved;

    /// <summary>Creates a new, unsaved project for <paramref name="gameCode"/>.</summary>
    void New(string gameCode, string? gameTitle);

    /// <summary>Opens a v2 project or imports a v1 <c>.ngp</c>. The current project is replaced only on success.</summary>
    /// <returns>Load diagnostics (legacy import warnings…).</returns>
    /// <exception cref="ProjectFormatException">Invalid, unknown or future file.</exception>
    Task<IReadOnlyList<ProjectDiagnostic>> OpenAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// What saving the project as v1 would lose (extra scenes, palette names…), for the warning shown before a v1
    /// save; empty without project.
    /// </summary>
    IReadOnlyList<ProjectDiagnostic> GetV1DataLoss();

    /// <summary>
    /// Saves the project to <paramref name="path"/> in <paramref name="format"/> (null: v1 for a v1 document, v2
    /// otherwise). The serializer writes atomically and keeps a <c>.v1.bak</c> copy before the first rewrite of the
    /// v1 file the document came from; saving a v1 document over its own file when the v1 content is unchanged leaves
    /// the file untouched (the old tool's zlib stream cannot be reproduced byte for byte). Afterwards <see cref="FilePath"/>/<see cref="FileFormat"/> describe the written
    /// file and <see cref="IsModified"/> is false.
    /// </summary>
    /// <returns>Diagnostics of the v1 export (data loss), empty for v2.</returns>
    Task<IReadOnlyList<ProjectDiagnostic>> SaveAsync(string path, ProjectFileFormat? format = null, CancellationToken cancellationToken = default);

    void Close();
}
