using System.ComponentModel;

namespace NeoGeo.Core.Project.Commands;

/// <summary>
/// Undo/redo history of one <see cref="NeoProject"/>, with a configurable size limit and a "modified since the last
/// save" flag. Implements <see cref="INotifyPropertyChanged"/> (BCL only) for its state properties.
/// </summary>
public sealed class UndoStack : INotifyPropertyChanged
{
    /// <summary>Default maximum number of undoable commands.</summary>
    public const int DefaultLimit = 200;

    private static readonly string[] StateProperties =
        [nameof(CanUndo), nameof(CanRedo), nameof(UndoDescription), nameof(RedoDescription), nameof(UndoCount), nameof(RedoCount), nameof(IsModified)];

    private readonly List<IDocumentCommand> _undo = [];
    private readonly List<IDocumentCommand> _redo = [];
    private int _limit;

    // Number of commands in _undo when the document matched the saved file; NoSavedState if that state can no longer
    // be reached (history trimmed, redo branch discarded, or cleared while modified).
    private int _savedIndex;

    private const int NoSavedState = -1;

    /// <summary>Creates an empty history; the document is considered saved (not modified).</summary>
    public UndoStack(NeoProject project, int limit = DefaultLimit)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        Project = project;
        _limit = limit;
    }

    /// <summary>Raised when a state property changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised after every execute, undo, redo, save mark, clear or trim.</summary>
    public event EventHandler? Changed;

    /// <summary>The edited document.</summary>
    public NeoProject Project { get; }

    /// <summary>Maximum number of undoable commands (≥ 1); the oldest are dropped beyond it.</summary>
    public int Limit
    {
        get => _limit;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _limit = value;
            if (Trim())
            {
                RaiseChanged();
            }
        }
    }

    /// <summary>True if a command can be undone.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>True if a command can be redone.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>Description of the next command to undo, or null.</summary>
    public string? UndoDescription => _undo.Count > 0 ? _undo[^1].Description : null;

    /// <summary>Description of the next command to redo, or null.</summary>
    public string? RedoDescription => _redo.Count > 0 ? _redo[^1].Description : null;

    /// <summary>Number of undoable commands.</summary>
    public int UndoCount => _undo.Count;

    /// <summary>Number of redoable commands.</summary>
    public int RedoCount => _redo.Count;

    /// <summary>True when the document differs from the last saved state (by history position).</summary>
    public bool IsModified => _savedIndex != _undo.Count;

    /// <summary>
    /// Does <paramref name="command"/> and records it, merging it into the previous command when that command
    /// accepts it (<see cref="IDocumentCommand.TryMerge"/>) and is not the saved state. Discards the redo history.
    /// If <see cref="IDocumentCommand.Do"/> throws, nothing is recorded.
    /// </summary>
    public void Execute(IDocumentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        command.Do(Project);

        if (_redo.Count > 0)
        {
            if (_savedIndex > _undo.Count)
            {
                _savedIndex = NoSavedState;
            }

            _redo.Clear();
        }

        var merged = _undo.Count > 0 && _savedIndex != _undo.Count && _undo[^1].TryMerge(command);
        if (!merged)
        {
            _undo.Add(command);
            Trim();
        }

        RaiseChanged();
    }

    /// <summary>Undoes the last command. Returns false if there is none.</summary>
    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        var command = _undo[^1];
        command.Undo(Project);
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(command);
        RaiseChanged();
        return true;
    }

    /// <summary>Redoes the last undone command. Returns false if there is none.</summary>
    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        var command = _redo[^1];
        command.Do(Project);
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(command);
        RaiseChanged();
        return true;
    }

    /// <summary>Records the current state as saved (<see cref="IsModified"/> becomes false).</summary>
    public void MarkSaved()
    {
        _savedIndex = _undo.Count;
        RaiseChanged();
    }

    /// <summary>
    /// Forgets the history. The modified flag is kept: if the document was modified, the saved state becomes
    /// unreachable and it stays modified until the next <see cref="MarkSaved"/>.
    /// </summary>
    public void Clear()
    {
        var modified = IsModified;
        _undo.Clear();
        _redo.Clear();
        _savedIndex = modified ? NoSavedState : 0;
        RaiseChanged();
    }

    private bool Trim()
    {
        var excess = _undo.Count - _limit;
        if (excess <= 0)
        {
            return false;
        }

        _undo.RemoveRange(0, excess);
        if (_savedIndex != NoSavedState)
        {
            _savedIndex = _savedIndex >= excess ? _savedIndex - excess : NoSavedState;
        }

        return true;
    }

    private void RaiseChanged()
    {
        var handler = PropertyChanged;
        if (handler is not null)
        {
            foreach (var name in StateProperties)
            {
                handler(this, new PropertyChangedEventArgs(name));
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
