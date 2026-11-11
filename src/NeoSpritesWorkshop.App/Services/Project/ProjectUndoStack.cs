using System.ComponentModel;
using NeoGeo.Core.Project.Commands;

namespace NeoSpritesWorkshop.App.Services.Project;

/// <summary><see cref="IUndoStack"/> over the core <see cref="UndoStack"/> of one document.</summary>
public sealed class ProjectUndoStack : IUndoStack
{
    public ProjectUndoStack(UndoStack inner)
    {
        Inner = inner;
        Inner.PropertyChanged += (_, e) => PropertyChanged?.Invoke(this, e);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The core stack (limit, counts, <see cref="UndoStack.MarkSaved"/>).</summary>
    public UndoStack Inner { get; }

    public bool CanUndo => Inner.CanUndo;

    public bool CanRedo => Inner.CanRedo;

    public string? UndoDescription => Inner.UndoDescription;

    public string? RedoDescription => Inner.RedoDescription;

    public bool IsModified => Inner.IsModified;

    public void Execute(IDocumentCommand command) => Inner.Execute(command);

    public bool Undo() => Inner.Undo();

    public bool Redo() => Inner.Redo();
}

/// <summary>Undo stack of the session while no project is open.</summary>
internal sealed class EmptyUndoStack : IUndoStack
{
    public static EmptyUndoStack Instance { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged
    {
        add { }
        remove { }
    }

    public bool CanUndo => false;

    public bool CanRedo => false;

    public string? UndoDescription => null;

    public string? RedoDescription => null;

    public bool IsModified => false;

    public void Execute(IDocumentCommand command) => throw new InvalidOperationException("No project is open.");

    public bool Undo() => false;

    public bool Redo() => false;
}
