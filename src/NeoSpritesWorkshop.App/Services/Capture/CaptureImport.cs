using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>
/// Objects of a capture being added to a scene: the payload of the capture view drag and drop
/// (<c>PixelCanvasDragData.Payload</c>) and of "Add to scene". The scene editor (T23) creates the objects with
/// <see cref="CreateImportCommand"/> in its <c>ItemDrop</c> handler.
/// </summary>
/// <param name="CaptureName">Capture file name without extension (stored in <see cref="SpriteSource.Capture"/>).</param>
/// <param name="State">Video state of the capture (not modified).</param>
/// <param name="Objects">The objects, in hardware order.</param>
public sealed record CaptureObjectsPayload(string CaptureName, VideoState State, IReadOnlyList<HardwareObject> Objects)
{
    /// <summary>Union of the object bounds, in plane coordinates (what the canvas drags).</summary>
    public PixelRect Bounds
    {
        get
        {
            if (Objects.Count == 0)
            {
                return default;
            }

            int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
            foreach (var obj in Objects)
            {
                left = Math.Min(left, obj.Bounds.X);
                top = Math.Min(top, obj.Bounds.Y);
                right = Math.Max(right, obj.Bounds.X + obj.Bounds.Width);
                bottom = Math.Max(bottom, obj.Bounds.Y + obj.Bounds.Height);
            }

            return new PixelRect(left, top, right - left, bottom - top);
        }
    }

    /// <summary>
    /// Command that adds the objects to <paramref name="scene"/>, moved by (<paramref name="dx"/>, <paramref name="dy"/>)
    /// from their capture position, with their palettes (reused when equal, otherwise added). One undo step.
    /// </summary>
    public ImportCaptureObjectsCommand CreateImportCommand(Scene scene, int dx = 0, int dy = 0, ObjectImportOptions? options = null) =>
        new(scene, State, Objects, (options ?? ObjectImportOptions.Default) with { CaptureName = CaptureName }, dx, dy);
}

/// <summary>
/// Adds objects extracted from a capture to a scene, with the palettes they need, as one undoable command
/// (<see cref="ProjectImporter.ToSpriteObjects"/> would add the palettes outside the undo history).
/// </summary>
public sealed class ImportCaptureObjectsCommand : IDocumentCommand
{
    private readonly Scene _scene;
    private readonly VideoState _state;
    private readonly HardwareObject[] _objects;
    private readonly ObjectImportOptions _options;
    private readonly int _dx;
    private readonly int _dy;
    private readonly List<AddPaletteCommand> _palettes = [];
    private AddObjectsCommand? _add;

    public ImportCaptureObjectsCommand(Scene scene, VideoState state, IEnumerable<HardwareObject> objects, ObjectImportOptions? options = null, int dx = 0, int dy = 0)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(objects);
        _scene = scene;
        _state = state;
        _objects = [.. objects];
        _options = options ?? ObjectImportOptions.Default;
        _dx = dx;
        _dy = dy;
        if (_objects.Length == 0)
        {
            throw new ArgumentException("Expected at least one object.", nameof(objects));
        }
    }

    public string Description => _objects.Length == 1 ? "Add object from capture" : "Add objects from capture";

    /// <summary>The created objects (after the first <see cref="Do"/>).</summary>
    public IReadOnlyList<SpriteObject> CreatedObjects { get; private set; } = [];

    /// <summary>Ids of the palettes added to the project (after the first <see cref="Do"/>).</summary>
    public IReadOnlyList<int> AddedPaletteIds => _palettes.Select(p => p.PaletteId).ToList();

    /// <summary>What the project cannot represent (codes NSX001–NSX003), filled by the first <see cref="Do"/>.</summary>
    public List<ProjectDiagnostic> Diagnostics { get; } = [];

    public void Do(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (_add is not null)
        {
            // Redo: same palette ids, same object instances.
            foreach (var palette in _palettes)
            {
                palette.Do(project);
            }

            _add.Do(project);
            return;
        }

        if (!project.Scenes.Contains(_scene))
        {
            throw new InvalidOperationException("The scene is not part of the project.");
        }

        // Import against a copy of the palette table, then add the new palettes through undoable commands.
        var scratch = new PaletteTable();
        foreach (var entry in project.Palettes)
        {
            scratch.Insert(scratch.Count, entry.Id, entry.Palette, entry.Name);
        }

        var objects = ProjectImporter.ToSpriteObjects(_state, _objects, scratch, _options, Diagnostics);
        if (objects.Count == 0)
        {
            throw new InvalidOperationException("None of the objects can be imported.");
        }

        var remap = new Dictionary<int, int>();
        try
        {
            foreach (var entry in scratch)
            {
                if (!project.Palettes.Contains(entry.Id))
                {
                    var add = new AddPaletteCommand(entry.Palette, entry.Name);
                    add.Do(project);
                    _palettes.Add(add);
                    remap[entry.Id] = add.PaletteId;
                }
            }

            foreach (var obj in objects)
            {
                obj.X += _dx;
                obj.Y += _dy;
                foreach (var column in obj.Columns)
                {
                    for (var i = 0; i < column.Tiles.Count; i++)
                    {
                        if (remap.TryGetValue(column.Tiles[i].PaletteId, out var id))
                        {
                            column.Tiles[i] = column.Tiles[i] with { PaletteId = id };
                        }
                    }
                }
            }

            var command = new AddObjectsCommand(_scene, objects);
            command.Do(project);
            _add = command;
            CreatedObjects = objects;
        }
        catch
        {
            for (var i = _palettes.Count - 1; i >= 0; i--)
            {
                _palettes[i].Undo(project);
            }

            _palettes.Clear();
            throw;
        }
    }

    public void Undo(NeoProject project)
    {
        _add?.Undo(project);
        for (var i = _palettes.Count - 1; i >= 0; i--)
        {
            _palettes[i].Undo(project);
        }
    }

    public bool TryMerge(IDocumentCommand next) => false;
}

/// <summary>Replaces the fix map of the project and its tile source by those of a capture ("Copy fix layer").</summary>
public sealed class ImportFixLayerCommand : IDocumentCommand
{
    private readonly ushort[] _cells;
    private readonly FixSource _source;
    private ushort[]? _oldCells;
    private FixSource _oldSource;

    public ImportFixLayerCommand(FixLayerSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _cells = (ushort[])snapshot.Cells.Clone();
        _source = snapshot.Source;
    }

    public string Description => "Copy fix layer";

    public void Do(NeoProject project)
    {
        _oldCells = project.Fix.Cells.ToArray();
        _oldSource = project.Fix.Source;
        project.Fix.SetCells(_cells);
        project.Fix.Source = _source;
    }

    public void Undo(NeoProject project)
    {
        if (_oldCells is not null)
        {
            project.Fix.SetCells(_oldCells);
            project.Fix.Source = _oldSource;
        }
    }

    public bool TryMerge(IDocumentCommand next) => false;
}

/// <summary>
/// Uses the 16 fix palettes of a capture for the fix layer of the project ("Copy fix palettes"): a palette equal to one
/// of the project is reused, the others are added; the 16 slots then point to them.
/// </summary>
public sealed class ImportFixPalettesCommand : IDocumentCommand
{
    private readonly Palette[] _palettes;
    private readonly List<AddPaletteCommand> _added = [];
    private int[]? _newIds;
    private int[]? _oldIds;

    public ImportFixPalettesCommand(IReadOnlyList<Palette> palettes)
    {
        ArgumentNullException.ThrowIfNull(palettes);
        if (palettes.Count != FixLayer.PaletteCount)
        {
            throw new ArgumentException($"Expected {FixLayer.PaletteCount} palettes.", nameof(palettes));
        }

        _palettes = [.. palettes];
    }

    public string Description => "Copy fix palettes";

    /// <summary>Ids of the palettes added to the project (after the first <see cref="Do"/>).</summary>
    public IReadOnlyList<int> AddedPaletteIds => _added.Select(a => a.PaletteId).ToList();

    public void Do(NeoProject project)
    {
        _oldIds = project.Fix.PaletteIds.ToArray();
        if (_newIds is null)
        {
            _newIds = new int[FixLayer.PaletteCount];
            for (var slot = 0; slot < _palettes.Length; slot++)
            {
                if (!project.Palettes.TryFind(_palettes[slot], out var id))
                {
                    var add = new AddPaletteCommand(_palettes[slot], $"fix {slot}");
                    add.Do(project);
                    _added.Add(add);
                    id = add.PaletteId;
                }

                _newIds[slot] = id;
            }
        }
        else
        {
            foreach (var add in _added)
            {
                add.Do(project);
            }
        }

        for (var slot = 0; slot < _newIds.Length; slot++)
        {
            project.Fix.SetPaletteId(slot, _newIds[slot]);
        }
    }

    public void Undo(NeoProject project)
    {
        if (_oldIds is not null)
        {
            for (var slot = 0; slot < _oldIds.Length; slot++)
            {
                project.Fix.SetPaletteId(slot, _oldIds[slot]);
            }
        }

        for (var i = _added.Count - 1; i >= 0; i--)
        {
            _added[i].Undo(project);
        }
    }

    public bool TryMerge(IDocumentCommand next) => false;
}

/// <summary>
/// A document that edits a scene. The scene editor (T23) implements it on its document so that "Add to scene" of
/// the capture view targets the scene edited last.
/// </summary>
public interface ISceneDocument
{
    Scene Scene { get; }
}

/// <summary>Scene that receives the objects of "Add to scene" (Ctrl+Enter) in the capture view.</summary>
public interface ICaptureSceneTarget
{
    /// <summary>The target scene of <paramref name="project"/>, or null when it has none.</summary>
    Scene? GetTargetScene(NeoProject project);
}

/// <summary>
/// The scene of the last active <see cref="ISceneDocument"/> when it still belongs to the project, otherwise the first
/// scene of the project.
/// </summary>
public sealed class CaptureSceneTarget : ICaptureSceneTarget
{
    private readonly IDocumentService _documents;
    private WeakReference<Scene>? _lastScene;

    public CaptureSceneTarget(IDocumentService documents)
    {
        _documents = documents;
        _documents.ActiveDocumentChanged += (_, _) =>
        {
            if (_documents.ActiveDocument is ISceneDocument scene)
            {
                _lastScene = new WeakReference<Scene>(scene.Scene);
            }
        };
    }

    public Scene? GetTargetScene(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (_documents.ActiveDocument is ISceneDocument active && project.Scenes.Contains(active.Scene))
        {
            return active.Scene;
        }

        if (_lastScene is not null && _lastScene.TryGetTarget(out var last) && project.Scenes.Contains(last))
        {
            return last;
        }

        return project.Scenes.FirstOrDefault();
    }
}
