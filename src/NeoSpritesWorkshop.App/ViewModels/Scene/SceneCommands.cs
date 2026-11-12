using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

// Scene-level commands: T10b provides the object, column, fix and palette commands but none for the scene list
// (fiche T10, "à ajouter par T23 sur le même modèle"). Scenes are referenced by instance, like the core commands.

/// <summary>Inserts a scene into the project (new or duplicated scene); undo removes it.</summary>
public sealed class AddSceneCommand : DocumentCommand
{
    private readonly SceneModel _scene;
    private readonly int? _index;
    private int _insertedAt;

    /// <summary>Inserts <paramref name="scene"/> at <paramref name="index"/>, or at the end when null.</summary>
    public AddSceneCommand(SceneModel scene, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _scene = scene;
        _index = index;
    }

    public SceneModel Scene => _scene;

    public override string Description => "Add scene";

    public override void Do(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var index = _index ?? project.Scenes.Count;
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)index, (uint)project.Scenes.Count, "index");
        if (project.Scenes.Contains(_scene))
        {
            throw new InvalidOperationException("The scene is already in the project.");
        }

        project.Scenes.Insert(index, _scene);
        _insertedAt = index;
        project.NotifyChanged(DocumentChangeScope.Scenes, _scene);
    }

    public override void Undo(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.Scenes.RemoveAt(_insertedAt);
        project.NotifyChanged(DocumentChangeScope.Scenes, _scene);
    }

    /// <summary>
    /// Deep copy of <paramref name="source"/> with new ids (scene and objects) and the name <paramref name="name"/>.
    /// </summary>
    public static SceneModel Duplicate(SceneModel source, string name)
    {
        ArgumentNullException.ThrowIfNull(source);
        var copy = new SceneModel
        {
            Name = name,
            AutoAnimSpeed = source.AutoAnimSpeed,
            AutoAnimEnabled = source.AutoAnimEnabled,
            Backdrop = source.Backdrop,
        };
        foreach (var obj in source.Objects)
        {
            copy.Objects.Add(obj.Clone(newId: true));
        }

        return copy;
    }
}

/// <summary>Removes a scene from the project; undo puts it back at its position (same instance).</summary>
public sealed class RemoveSceneCommand : DocumentCommand
{
    private readonly SceneModel _scene;
    private int _removedAt = -1;

    public RemoveSceneCommand(SceneModel scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _scene = scene;
    }

    public override string Description => "Delete scene";

    public override void Do(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var index = project.Scenes.IndexOf(_scene);
        if (index < 0)
        {
            throw new InvalidOperationException("The scene is not in the project.");
        }

        project.Scenes.RemoveAt(index);
        _removedAt = index;
        project.NotifyChanged(DocumentChangeScope.Scenes, _scene);
    }

    public override void Undo(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.Scenes.Insert(_removedAt, _scene);
        project.NotifyChanged(DocumentChangeScope.Scenes, _scene);
    }
}

/// <summary>Renames a scene.</summary>
public sealed class RenameSceneCommand : DocumentCommand
{
    private readonly SceneModel _scene;
    private readonly string _name;
    private string? _oldName;

    public RenameSceneCommand(SceneModel scene, string name)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        _scene = scene;
        _name = name;
    }

    public override string Description => "Rename scene";

    public override void Do(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _oldName = _scene.Name;
        _scene.Name = _name;
        project.NotifyChanged(DocumentChangeScope.Scenes, _scene);
    }

    public override void Undo(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        _scene.Name = _oldName!;
        project.NotifyChanged(DocumentChangeScope.Scenes, _scene);
    }
}
