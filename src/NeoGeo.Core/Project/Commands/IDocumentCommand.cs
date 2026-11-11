namespace NeoGeo.Core.Project.Commands;

/// <summary>
/// A reversible edit of a <see cref="NeoProject"/>, executed through an <see cref="UndoStack"/>.
/// Named to avoid any clash with <c>System.Windows.Input.ICommand</c> used by the UI.
/// </summary>
/// <remarks>
/// Contract: <see cref="Do"/> validates its arguments before mutating anything (an exception leaves the document
/// unchanged), records what <see cref="Undo"/> needs, and is called again for a redo on the state it left after
/// <see cref="Undo"/>. Both raise <see cref="NeoProject.DocumentChanged"/> for the parts that do not notify by
/// themselves (scenes, objects, columns, tiles). Commands reference scenes and objects by instance (an undo restores
/// the same instances) and columns and tiles by index, so an undo stack must not outlive its project and the
/// document must only be edited through it while it has a history.
/// </remarks>
public interface IDocumentCommand
{
    /// <summary>Short English description (e.g. "Move objects") for menus and tooltips.</summary>
    string Description { get; }

    /// <summary>Applies the edit (first execution and redo).</summary>
    void Do(NeoProject project);

    /// <summary>Reverts the edit, restoring the exact previous state.</summary>
    void Undo(NeoProject project);

    /// <summary>
    /// Tries to absorb <paramref name="next"/>, a command that has just been done right after this one, so that a
    /// single undo reverts both (e.g. the successive moves of a drag). Returns false when they must stay separate.
    /// </summary>
    bool TryMerge(IDocumentCommand next);
}

/// <summary>
/// Base class of the built-in commands. Merging is opt-in: two consecutive commands merge only when they are of the
/// same type, carry the same non-null <see cref="MergeKey"/> and target the same elements. The UI typically creates
/// one key per gesture (<c>new object()</c> at the start of a drag or of a slider change).
/// </summary>
public abstract class DocumentCommand : IDocumentCommand
{
    /// <summary>Merge key; null (default) = never merged. Set it before executing the command.</summary>
    public object? MergeKey { get; set; }

    /// <inheritdoc/>
    public abstract string Description { get; }

    /// <inheritdoc/>
    public abstract void Do(NeoProject project);

    /// <inheritdoc/>
    public abstract void Undo(NeoProject project);

    /// <inheritdoc/>
    public bool TryMerge(IDocumentCommand next) =>
        MergeKey is not null
        && next is DocumentCommand other
        && other.GetType() == GetType()
        && Equals(MergeKey, other.MergeKey)
        && MergeCore(other);

    /// <summary>
    /// Absorbs <paramref name="next"/> (same type and merge key, already done). Default: no merge.
    /// After a merge, <see cref="Undo"/> must restore the state before this command and <see cref="Do"/> must
    /// produce the state after <paramref name="next"/>.
    /// </summary>
    protected virtual bool MergeCore(DocumentCommand next) => false;
}
