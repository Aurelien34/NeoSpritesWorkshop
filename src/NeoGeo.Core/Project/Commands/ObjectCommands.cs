namespace NeoGeo.Core.Project.Commands;

/// <summary>Inserts objects into a scene (new, pasted or extracted objects).</summary>
public sealed class AddObjectsCommand : DocumentCommand
{
    private readonly Scene _scene;
    private readonly SpriteObject[] _objects;
    private readonly int? _index;
    private int _insertedAt;

    /// <summary>Inserts <paramref name="objects"/> (in this order) at <paramref name="index"/>, or at the end when null.</summary>
    public AddObjectsCommand(Scene scene, IEnumerable<SpriteObject> objects, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(objects);
        _scene = scene;
        _objects = [.. objects];
        _index = index;
        if (_objects.Length == 0 || _objects.Distinct().Count() != _objects.Length || _objects.Any(o => o is null))
        {
            throw new ArgumentException("Expected at least one object, without duplicates.", nameof(objects));
        }
    }

    /// <inheritdoc/>
    public override string Description => _objects.Length == 1 ? "Add object" : "Add objects";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var index = _index ?? _scene.Objects.Count;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)_scene.Objects.Count, "index");
        if (_objects.Any(_scene.Objects.Contains))
        {
            throw new InvalidOperationException("An object is already in the scene.");
        }

        _scene.Objects.InsertRange(index, _objects);
        _insertedAt = index;
        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        _scene.Objects.RemoveRange(_insertedAt, _objects.Length);
        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }
}

/// <summary>Removes objects from a scene; undo puts them back at their positions.</summary>
public sealed class RemoveObjectsCommand : DocumentCommand
{
    private readonly Scene _scene;
    private readonly SpriteObject[] _objects;
    private (int Index, SpriteObject Object)[] _removed = [];

    /// <summary>Removes <paramref name="objects"/> (all must belong to <paramref name="scene"/>).</summary>
    public RemoveObjectsCommand(Scene scene, IEnumerable<SpriteObject> objects)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(objects);
        _scene = scene;
        _objects = [.. objects.Distinct()];
        if (_objects.Length == 0)
        {
            throw new ArgumentException("Expected at least one object.", nameof(objects));
        }
    }

    /// <inheritdoc/>
    public override string Description => _objects.Length == 1 ? "Delete object" : "Delete objects";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var removed = new (int Index, SpriteObject Object)[_objects.Length];
        for (var i = 0; i < _objects.Length; i++)
        {
            var index = _scene.Objects.IndexOf(_objects[i]);
            if (index < 0)
            {
                throw new InvalidOperationException("An object is not in the scene.");
            }

            removed[i] = (index, _objects[i]);
        }

        Array.Sort(removed, (a, b) => a.Index.CompareTo(b.Index));
        for (var i = removed.Length - 1; i >= 0; i--)
        {
            _scene.Objects.RemoveAt(removed[i].Index);
        }

        _removed = removed;
        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        foreach (var (index, obj) in _removed)
        {
            _scene.Objects.Insert(index, obj);
        }

        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }
}

/// <summary>Translates objects. Consecutive moves of the same objects with the same merge key merge (drag).</summary>
public sealed class MoveObjectsCommand : DocumentCommand
{
    private readonly Scene _scene;
    private readonly SpriteObject[] _objects;
    private int _dx;
    private int _dy;

    /// <summary>Moves <paramref name="objects"/> of <paramref name="scene"/> by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public MoveObjectsCommand(Scene scene, IEnumerable<SpriteObject> objects, int dx, int dy)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(objects);
        _scene = scene;
        _objects = [.. objects.Distinct()];
        if (_objects.Length == 0)
        {
            throw new ArgumentException("Expected at least one object.", nameof(objects));
        }

        _dx = dx;
        _dy = dy;
    }

    /// <summary>Total horizontal offset (after merges).</summary>
    public int Dx => _dx;

    /// <summary>Total vertical offset (after merges).</summary>
    public int Dy => _dy;

    /// <inheritdoc/>
    public override string Description => _objects.Length == 1 ? "Move object" : "Move objects";

    /// <inheritdoc/>
    public override void Do(NeoProject project) => Offset(project, _dx, _dy);

    /// <inheritdoc/>
    public override void Undo(NeoProject project) => Offset(project, -_dx, -_dy);

    /// <inheritdoc/>
    protected override bool MergeCore(DocumentCommand next)
    {
        var move = (MoveObjectsCommand)next;
        if (move._scene != _scene || !move._objects.AsSpan().SequenceEqual(_objects))
        {
            return false;
        }

        _dx += move._dx;
        _dy += move._dy;
        return true;
    }

    private void Offset(NeoProject project, int dx, int dy)
    {
        foreach (var obj in _objects)
        {
            obj.X += dx;
            obj.Y += dy;
        }

        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }
}

/// <summary>Changes the order of the objects of a scene (emission and display priority order).</summary>
public sealed class ReorderObjectsCommand : DocumentCommand
{
    private readonly Scene _scene;
    private readonly SpriteObject[] _newOrder;
    private SpriteObject[] _oldOrder = [];

    /// <summary>Sets the object list of <paramref name="scene"/> to <paramref name="newOrder"/>, a permutation of it.</summary>
    public ReorderObjectsCommand(Scene scene, IEnumerable<SpriteObject> newOrder)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(newOrder);
        _scene = scene;
        _newOrder = [.. newOrder];
    }

    /// <inheritdoc/>
    public override string Description => "Reorder objects";

    /// <summary>
    /// Moves <paramref name="objects"/> (kept in their current relative order) so that the first of them ends at
    /// <paramref name="index"/> of the resulting list (clamped). 0 = first emitted; the object count = last.
    /// </summary>
    public static ReorderObjectsCommand MoveTo(Scene scene, IEnumerable<SpriteObject> objects, int index)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(objects);
        var selected = objects.ToHashSet();
        var moving = scene.Objects.Where(selected.Contains).ToList();
        var others = scene.Objects.Where(o => !selected.Contains(o)).ToList();
        others.InsertRange(Math.Clamp(index, 0, others.Count), moving);
        return new ReorderObjectsCommand(scene, others);
    }

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        var current = _scene.Objects;
        if (_newOrder.Length != current.Count || !_newOrder.ToHashSet().SetEquals(current))
        {
            throw new InvalidOperationException("The new order is not a permutation of the scene objects.");
        }

        _oldOrder = [.. current];
        current.Clear();
        current.AddRange(_newOrder);
        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        _scene.Objects.Clear();
        _scene.Objects.AddRange(_oldOrder);
        project.NotifyChanged(DocumentChangeScope.Objects, _scene);
    }
}

/// <summary>Editable scalar properties of a <see cref="SpriteObject"/> (everything but the id and the columns).</summary>
/// <param name="Name">Name.</param>
/// <param name="X">X position.</param>
/// <param name="Y">Y position.</param>
/// <param name="ShrinkV">Vertical shrink.</param>
/// <param name="Hidden">Hidden in the editor.</param>
/// <param name="Locked">Locked in the editor.</param>
/// <param name="Source">Origin.</param>
public sealed record SpriteObjectProperties(string? Name, int X, int Y, byte ShrinkV, bool Hidden, bool Locked, SpriteSource? Source)
{
    /// <summary>
    /// Hardware height (<see cref="SpriteObject.Size"/>, null = tile count of column 0). Not a constructor parameter, to
    /// keep the positional constructor unchanged: use <see cref="From"/> then <c>with</c> so that it is preserved.
    /// </summary>
    public int? Size { get; init; }

    /// <summary>Current properties of <paramref name="obj"/>.</summary>
    public static SpriteObjectProperties From(SpriteObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return new(obj.Name, obj.X, obj.Y, obj.ShrinkV, obj.Hidden, obj.Locked, obj.Source) { Size = obj.Size };
    }

    /// <summary>Writes these properties to <paramref name="obj"/>.</summary>
    public void ApplyTo(SpriteObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        obj.Name = Name;
        obj.X = X;
        obj.Y = Y;
        obj.ShrinkV = ShrinkV;
        obj.Size = Size;
        obj.Hidden = Hidden;
        obj.Locked = Locked;
        obj.Source = Source;
    }
}

/// <summary>
/// Sets the scalar properties of an object, e.g.
/// <c>new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { ShrinkV = 128 })</c>.
/// Consecutive edits of the same object with the same merge key merge (slider).
/// </summary>
public sealed class SetObjectPropertiesCommand : DocumentCommand
{
    private readonly SpriteObject _object;
    private SpriteObjectProperties _new;
    private SpriteObjectProperties? _old;

    /// <summary>Sets the properties of <paramref name="obj"/> to <paramref name="properties"/>.</summary>
    public SetObjectPropertiesCommand(SpriteObject obj, SpriteObjectProperties properties)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(properties);
        _object = obj;
        _new = properties;
    }

    /// <inheritdoc/>
    public override string Description => "Edit object";

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        _old = SpriteObjectProperties.From(_object);
        _new.ApplyTo(_object);
        project.NotifyChanged(DocumentChangeScope.Objects, _object);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        _old!.ApplyTo(_object);
        project.NotifyChanged(DocumentChangeScope.Objects, _object);
    }

    /// <inheritdoc/>
    protected override bool MergeCore(DocumentCommand next)
    {
        var edit = (SetObjectPropertiesCommand)next;
        if (edit._object != _object)
        {
            return false;
        }

        _new = edit._new;
        return true;
    }
}

/// <summary>
/// Replaces the columns of an object (shrinkH, tiles, palettes, flips, added or removed columns). Existing column
/// instances are updated in place (by index); columns added by an undo or redo are new instances.
/// Consecutive edits of the same object with the same merge key merge.
/// </summary>
public sealed class SetColumnsCommand : DocumentCommand
{
    private readonly SpriteObject _object;
    private SpriteColumn[] _new;
    private SpriteColumn[] _old = [];

    /// <summary>Sets the columns of <paramref name="obj"/> to copies of <paramref name="columns"/>.</summary>
    public SetColumnsCommand(SpriteObject obj, IEnumerable<SpriteColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(columns);
        _object = obj;
        _new = [.. columns.Select(c => c.Clone())];
    }

    /// <inheritdoc/>
    public override string Description => "Edit columns";

    /// <summary>Replaces column <paramref name="index"/> of <paramref name="obj"/> by a copy of <paramref name="column"/>.</summary>
    public static SetColumnsCommand ForColumn(SpriteObject obj, int index, SpriteColumn column)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)obj.Columns.Count, nameof(index));
        var columns = obj.Columns.ToArray();
        columns[index] = column;
        return new SetColumnsCommand(obj, columns);
    }

    /// <inheritdoc/>
    public override void Do(NeoProject project)
    {
        _old = [.. _object.Columns.Select(c => c.Clone())];
        Apply(_new);
        project.NotifyChanged(DocumentChangeScope.Objects, _object);
    }

    /// <inheritdoc/>
    public override void Undo(NeoProject project)
    {
        Apply(_old);
        project.NotifyChanged(DocumentChangeScope.Objects, _object);
    }

    /// <inheritdoc/>
    protected override bool MergeCore(DocumentCommand next)
    {
        var edit = (SetColumnsCommand)next;
        if (edit._object != _object)
        {
            return false;
        }

        _new = edit._new;
        return true;
    }

    private void Apply(SpriteColumn[] source)
    {
        var columns = _object.Columns;
        var kept = Math.Min(columns.Count, source.Length);
        for (var i = 0; i < kept; i++)
        {
            columns[i].ShrinkH = source[i].ShrinkH;
            columns[i].Tiles.Clear();
            columns[i].Tiles.AddRange(source[i].Tiles);
        }

        if (columns.Count > kept)
        {
            columns.RemoveRange(kept, columns.Count - kept);
        }

        for (var i = kept; i < source.Length; i++)
        {
            columns.Add(source[i].Clone());
        }
    }
}
