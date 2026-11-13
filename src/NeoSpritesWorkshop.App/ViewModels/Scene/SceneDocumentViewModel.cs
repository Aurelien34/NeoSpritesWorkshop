using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Controls.AnimationBar;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// A scene of the project opened in a document tab (ux-spec P4): faithful preview (<see cref="ScenePreview"/>), selection
/// (click, rubber band, Ctrl/Shift, list), moves (mouse with snapping, arrows), display order, rename, duplicate, delete,
/// hide, lock, drop of capture objects (T22), budgets. Every change of the project goes through an undoable command of
/// the session's <see cref="IUndoStack"/>; the document refreshes itself from <see cref="NeoProject.DocumentChanged"/>
/// (so undo/redo from the shell updates it too).
/// </summary>
public sealed partial class SceneDocumentViewModel : ObservableObject, IDocumentViewModel, IInspectable, ISceneDocument, IDisposable
{
    public const string IdPrefix = "scene:";

    /// <summary>Largest side of the object thumbnails of the list, in pixels.</summary>
    public const int ThumbnailSize = 48;

    /// <summary>Offset of the copies made by "Duplicate", in pixels.</summary>
    public const int DuplicateOffset = 8;

    /// <summary>Consecutive arrow moves of the same selection within this delay are one undo step.</summary>
    public static readonly TimeSpan NudgeMergeDelay = TimeSpan.FromSeconds(1);

    private readonly IProjectSession _session;
    private readonly ICaptureRomProvider _roms;
    private readonly IStatusService _status;
    private readonly IFixLayerEditorLauncher _fixEditor;
    private readonly ILogger<SceneDocumentViewModel> _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<SceneObjectViewModel> _selection = [];
    private readonly Dictionary<SpriteObject, SceneObjectViewModel> _items = new(ReferenceEqualityComparer.Instance);
    private CancellationTokenSource? _thumbnailCts;
    private List<SpriteObject>? _moving;
    private int _dragDx;
    private int _dragDy;
    private object? _nudgeKey;
    private long _lastNudge;
    private bool _refreshPending;
    private bool _syncingSelection;
    private bool _disposed;
    private object? _animationKey;
    private long _lastAnimationEdit;

    public SceneDocumentViewModel(
        SceneModel scene,
        IProjectSession session,
        ICaptureRomProvider roms,
        IStatusService status,
        IFixLayerEditorLauncher fixEditor,
        ILogger<SceneDocumentViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(scene);
        Scene = scene;
        Project = session.Project ?? throw new InvalidOperationException("No project is open.");
        _session = session;
        _roms = roms;
        _status = status;
        _fixEditor = fixEditor;
        _logger = logger;
        Inspector = new SceneInspectorViewModel(this);
        Animation = new AnimationPlayerViewModel { CanEditSpeed = true, CanHighlight = true };
        Animation.Sync(scene.AutoAnimEnabled, scene.AutoAnimSpeed);
        Animation.FrameChanged += OnAnimationFrameChanged;
        Animation.SettingsEdited += OnAnimationSettingsEdited;
        Animation.HighlightChanged += OnAnimationHighlightChanged;
        Project.DocumentChanged += OnDocumentChanged;
        _roms.RomSetChanged += OnRomSetChanged;
        RefreshNow();
        LoadTask = LoadRomAsync();
    }

    /// <summary>Document id of the scene (by id: the name may change).</summary>
    public static string GetDocumentId(SceneModel scene) => IdPrefix + scene.Id.ToString("N", CultureInfo.InvariantCulture);

    public SceneModel Scene { get; }

    public NeoProject Project { get; }

    internal IUndoStack UndoStack => _session.UndoStack;

    public string DocumentId => GetDocumentId(Scene);

    public string Title => Loc.Format("Scene_DocumentTitle", Scene.Name);

    public string InspectorTitle => Loc.Format("Scene_InspectorTitle", Scene.Name);

    object IInspectable.InspectorContent => Inspector;

    public SceneInspectorViewModel Inspector { get; }

    /// <summary>T24: auto-animation playback (speed and enabled flag of the scene, highlight of the animated tiles).</summary>
    public AnimationPlayerViewModel Animation { get; }

    private void OnAnimationFrameChanged(object? sender, EventArgs e)
    {
        Preview.AutoAnimFrame = Animation.Counter;
        Render();
    }

    private void OnAnimationHighlightChanged(object? sender, EventArgs e)
    {
        Preview.HighlightAnimatedTiles = Animation.HighlightAnimatedTiles;
        Render();
    }

    private void OnAnimationSettingsEdited(object? sender, EventArgs e)
    {
        if (Animation.Speed == Scene.AutoAnimSpeed && Animation.IsEnabled == Scene.AutoAnimEnabled)
        {
            return;
        }

        // Successive edits (spinner, typing) less than a second apart form one undo step, like the arrow keys.
        var now = Environment.TickCount64;
        if (_animationKey is null || now - _lastAnimationEdit > NudgeMergeDelay.TotalMilliseconds)
        {
            _animationKey = new object();
        }

        _lastAnimationEdit = now;
        _session.UndoStack.Execute(new SetSceneAutoAnimationCommand(Scene, Animation.Speed, Animation.IsEnabled) { MergeKey = _animationKey });
    }

    /// <summary>Completes when the ROM set was loaded (or failed to load) and the scene rendered with it.</summary>
    public Task LoadTask { get; private set; }

    /// <summary>Completes when the thumbnails being rendered are ready.</summary>
    public Task ThumbnailsTask { get; private set; } = Task.CompletedTask;

    public ScenePreview Preview { get; } = new();

    /// <summary>The 512 × 512 plane (canvas source; pixels updated in place, see <see cref="ImageInvalidated"/>).</summary>
    public PixelBuffer Image => Preview.Frame.Image;

    /// <summary>Raised after the pixels of <see cref="Image"/> were rendered again.</summary>
    public event EventHandler? ImageInvalidated;

    /// <summary>Raised after the selection or the bounds of the objects changed (canvas overlay).</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised after the hovered object changed.</summary>
    public event EventHandler? HoverChanged;

    /// <summary>Why the graphics are missing (no ROM set), or null.</summary>
    [ObservableProperty]
    public partial string? RomWarning { get; private set; }

    /// <summary>Why the scene cannot be compiled (missing palette…), or null.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>Time of the last full refresh (compile, VRAM, render), for the journal and the tests.</summary>
    public TimeSpan LastRefreshDuration { get; private set; }

    // ----- Layers and options -----------------------------------------------------------------

    [ObservableProperty]
    public partial bool ShowBackdrop { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSprites { get; set; } = true;

    /// <summary>Fix layer of the project drawn over the sprites.</summary>
    [ObservableProperty]
    public partial bool ShowFix { get; set; } = true;

    partial void OnShowBackdropChanged(bool value) => Render();

    partial void OnShowSpritesChanged(bool value) => Render();

    partial void OnShowFixChanged(bool value) => Render();

    public RenderLayers Layers =>
        (ShowBackdrop ? RenderLayers.Backdrop : RenderLayers.None)
        | (ShowSprites ? RenderLayers.Sprites : RenderLayers.None)
        | (ShowFix ? RenderLayers.Fix : RenderLayers.None);

    /// <summary>Snapping grid of the mouse moves: 0 (none), 8 or 16 pixels.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Snapping))]
    public partial int SnapGrid { get; set; }

    /// <summary>Snap to the edges of the other objects and of the screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Snapping))]
    public partial bool SnapToEdges { get; set; } = true;

    /// <summary>Snapping choices of the toolbar.</summary>
    public IReadOnlyList<int> SnapGridChoices { get; } = [0, 8, 16];

    /// <summary>Canvas snapping settings (Alt disables them during a move).</summary>
    public CanvasSnapSettings Snapping => new(SnapGrid, SnapToEdges);

    /// <summary>Objects dropped from a capture keep their capture position instead of the drop position.</summary>
    [ObservableProperty]
    public partial bool DropAtOriginalPosition { get; set; }

    // ----- Objects and selection --------------------------------------------------------------

    /// <summary>Objects of the scene, front first (the reverse of the emission order, like layers).</summary>
    public ObservableCollection<SceneObjectViewModel> Objects { get; } = [];

    /// <summary>The list item of a model object of the scene, or null.</summary>
    public SceneObjectViewModel? Find(SpriteObject obj) => _items.GetValueOrDefault(obj);

    /// <summary>Selected objects, in selection order.</summary>
    public IReadOnlyList<SceneObjectViewModel> SelectedObjects => _selection;

    public bool HasSelection => _selection.Count > 0;

    public string SelectionText => Loc.Format("Scene_SelectionCount", _selection.Count, Objects.Count);

    [ObservableProperty]
    public partial SceneObjectViewModel? HoveredObject { get; private set; }

    partial void OnHoveredObjectChanged(SceneObjectViewModel? value) => HoverChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Pixel and object under the pointer (info bar).</summary>
    [ObservableProperty]
    public partial string? HoverText { get; private set; }

    // ----- Budgets ----------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BudgetText), nameof(IsOverBudget))]
    public partial SceneBudget Budget { get; private set; }

    public string BudgetText => Budget.Text;

    public bool IsOverBudget => Budget.IsExceeded;

    // ----- Hit testing ------------------------------------------------------------------------

    /// <summary>
    /// The object to select or drag at a pixel of the plane: the object that drew the pixel (topmost sprite), else the
    /// topmost object whose bounds contain the pixel (transparent pixels, or no ROM). Hidden and locked objects are
    /// ignored (they are selected in the list).
    /// </summary>
    public SceneObjectViewModel? HitTest(int x, int y)
    {
        if (Preview.GetObjectAt(x, y) is { Hidden: false, Locked: false } owner && Find(owner) is { } item)
        {
            return item;
        }

        for (var i = Scene.Objects.Count - 1; i >= 0; i--)
        {
            var obj = Scene.Objects[i];
            if (!obj.Hidden && !obj.Locked && Contains(ScenePreview.GetBounds(obj), x, y))
            {
                return Find(obj);
            }
        }

        return null;
    }

    public void HoverAt(int x, int y)
    {
        var item = HitTest(x, y);
        HoveredObject = item;
        var text = string.Create(CultureInfo.InvariantCulture, $"{x}, {y}");
        HoverText = item is null ? text : $"{text} · {item.DisplayName}";
    }

    public void EndHover()
    {
        HoveredObject = null;
        HoverText = null;
    }

    /// <summary>Click on the plane: selects the object under the pointer (nothing: clears the selection in Replace mode).</summary>
    public void ClickAt(int x, int y, CanvasSelectionMode mode) => Select(HitTest(x, y), mode);

    /// <summary>Selects one object (null: none) with the canvas modifiers.</summary>
    public void Select(SceneObjectViewModel? item, CanvasSelectionMode mode = CanvasSelectionMode.Replace)
    {
        if (mode == CanvasSelectionMode.Replace)
        {
            _selection.Clear();
        }

        if (item is not null)
        {
            if (mode == CanvasSelectionMode.Toggle && _selection.Remove(item))
            {
                // Toggled off.
            }
            else if (!_selection.Contains(item))
            {
                _selection.Add(item);
            }
        }

        OnSelectionChanged();
    }

    /// <summary>Selects several objects (replacing the selection).</summary>
    public void Select(IEnumerable<SceneObjectViewModel> items)
    {
        _selection.Clear();
        foreach (var item in items)
        {
            if (!_selection.Contains(item))
            {
                _selection.Add(item);
            }
        }

        OnSelectionChanged();
    }

    /// <summary>Rubber band: visible, unlocked objects whose bounds intersect the rectangle.</summary>
    public void SelectInRect(PixelRect rect, CanvasSelectionMode mode)
    {
        if (mode == CanvasSelectionMode.Replace)
        {
            _selection.Clear();
        }

        // Front first, like the list.
        foreach (var item in Objects)
        {
            var obj = item.Object;
            if (obj.Hidden || obj.Locked || !Intersects(ScenePreview.GetBounds(obj), rect))
            {
                continue;
            }

            if (mode == CanvasSelectionMode.Toggle && _selection.Remove(item))
            {
                continue;
            }

            if (!_selection.Contains(item))
            {
                _selection.Add(item);
            }
        }

        OnSelectionChanged();
    }

    [RelayCommand]
    private void SelectAll() => Select(Objects);

    [RelayCommand]
    private void ClearSelection() => Select((SceneObjectViewModel?)null);

    /// <summary>Bounds of the selected objects (canvas overlay), with the move preview offset during a drag.</summary>
    public IEnumerable<PixelRect> GetSelectionBounds()
    {
        foreach (var item in _selection)
        {
            yield return ScenePreview.GetBounds(item.Object);
        }
    }

    // ----- Mouse moves ------------------------------------------------------------------------

    /// <summary>A drag is in progress (<see cref="BeginDrag"/> … <see cref="EndDrag"/>).</summary>
    public bool IsDragging => _moving is not null;

    /// <summary>
    /// Starts moving the selection from the pixel (<paramref name="x"/>, <paramref name="y"/>): the object under the
    /// pointer is selected first when it is not (Replace, or Add with Shift/Ctrl). Returns null (cancel) when nothing
    /// movable is selected; otherwise the moving bounds and the snap targets (other visible objects and the screen).
    /// </summary>
    public SceneDragInfo? BeginDrag(int x, int y, CanvasSelectionMode mode)
    {
        var pressed = HitTest(x, y);
        if (pressed is not null && !pressed.IsSelected)
        {
            Select(pressed, mode == CanvasSelectionMode.Replace ? CanvasSelectionMode.Replace : CanvasSelectionMode.Add);
        }

        var moving = GetMovableSelection();
        if (moving.Count == 0)
        {
            return null;
        }

        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        var set = moving.ToHashSet();
        foreach (var obj in moving)
        {
            var b = ScenePreview.GetBounds(obj);
            left = Math.Min(left, b.X);
            top = Math.Min(top, b.Y);
            right = Math.Max(right, b.X + b.Width);
            bottom = Math.Max(bottom, b.Y + b.Height);
        }

        var targets = new List<PixelRect> { ScreenFrameOverlay.NeoGeoScreen, ScreenFrameOverlay.DisplayedArea };
        foreach (var obj in Scene.Objects)
        {
            if (!obj.Hidden && !set.Contains(obj))
            {
                targets.Add(ScenePreview.GetBounds(obj));
            }
        }

        _moving = moving;
        _dragDx = 0;
        _dragDy = 0;
        HoveredObject = null;
        return new SceneDragInfo(new PixelRect(left, top, right - left, bottom - top), targets);
    }

    /// <summary>
    /// Drag preview: the moved objects are drawn at their position + (<paramref name="dx"/>, <paramref name="dy"/>)
    /// without touching the model (incremental VRAM patch and render, see <see cref="ScenePreview"/>).
    /// </summary>
    public void PreviewDrag(int dx, int dy)
    {
        if (_moving is null || (dx == _dragDx && dy == _dragDy))
        {
            return;
        }

        _dragDx = dx;
        _dragDy = dy;
        Preview.ApplyOffset(_moving, dx, dy);
        Render();
    }

    /// <summary>Ends the drag: one undoable move of the final delta, or the preview is restored (cancel, no move).</summary>
    public void EndDrag(int dx, int dy, bool canceled)
    {
        if (_moving is not { } moving)
        {
            return;
        }

        _moving = null;
        if (canceled || (dx == 0 && dy == 0))
        {
            Preview.ApplyOffset(moving, 0, 0);
            Render();
            return;
        }

        // The patched VRAM already shows the final position: the refresh that follows the command rebuilds it.
        Preview.ApplyOffset(moving, dx, dy);
        _session.UndoStack.Execute(new MoveObjectsCommand(Scene, moving, dx, dy));
    }

    /// <summary>Moves the movable selected objects by (<paramref name="dx"/>, <paramref name="dy"/>) (arrow keys).</summary>
    public void Nudge(int dx, int dy)
    {
        var moving = GetMovableSelection();
        if (moving.Count == 0 || (dx == 0 && dy == 0))
        {
            return;
        }

        var now = Stopwatch.GetTimestamp();
        if (_nudgeKey is null || Stopwatch.GetElapsedTime(_lastNudge, now) > NudgeMergeDelay)
        {
            _nudgeKey = new object();
        }

        _lastNudge = now;
        _session.UndoStack.Execute(new MoveObjectsCommand(Scene, moving, dx, dy) { MergeKey = _nudgeKey });
    }

    private List<SpriteObject> GetMovableSelection()
    {
        var list = new List<SpriteObject>();
        foreach (var obj in Scene.Objects)
        {
            if (!obj.Locked && _items.TryGetValue(obj, out var item) && _selection.Contains(item))
            {
                list.Add(obj);
            }
        }

        return list;
    }

    // ----- Order ------------------------------------------------------------------------------

    private bool CanReorder() => _selection.Count > 0 && _selection.Count < Scene.Objects.Count;

    /// <summary>Moves the selected objects one step toward the front (Ctrl+Up).</summary>
    [RelayCommand(CanExecute = nameof(CanReorder))]
    private void BringForward()
    {
        var order = Scene.Objects.ToList();
        var selected = SelectedModelSet();
        for (var i = order.Count - 2; i >= 0; i--)
        {
            if (selected.Contains(order[i]) && !selected.Contains(order[i + 1]))
            {
                (order[i], order[i + 1]) = (order[i + 1], order[i]);
            }
        }

        ExecuteReorder(order);
    }

    /// <summary>Moves the selected objects one step toward the back (Ctrl+Down).</summary>
    [RelayCommand(CanExecute = nameof(CanReorder))]
    private void SendBackward()
    {
        var order = Scene.Objects.ToList();
        var selected = SelectedModelSet();
        for (var i = 1; i < order.Count; i++)
        {
            if (selected.Contains(order[i]) && !selected.Contains(order[i - 1]))
            {
                (order[i], order[i - 1]) = (order[i - 1], order[i]);
            }
        }

        ExecuteReorder(order);
    }

    /// <summary>Moves the selected objects to the front (Ctrl+Shift+Up): emitted last.</summary>
    [RelayCommand(CanExecute = nameof(CanReorder))]
    private void BringToFront() => ExecuteReorder(ReorderedWithSelectionAt(int.MaxValue));

    /// <summary>Moves the selected objects to the back (Ctrl+Shift+Down): emitted first.</summary>
    [RelayCommand(CanExecute = nameof(CanReorder))]
    private void SendToBack() => ExecuteReorder(ReorderedWithSelectionAt(0));

    /// <summary>
    /// Drag in the list: moves the selected objects (kept in their relative order) before the item at
    /// <paramref name="displayIndex"/> of <see cref="Objects"/> (front first; <c>Objects.Count</c> = after the last, at the back).
    /// </summary>
    public void MoveSelectionInList(int displayIndex)
    {
        if (_selection.Count == 0)
        {
            return;
        }

        var display = Objects.Select(o => o.Object).ToList();
        displayIndex = Math.Clamp(displayIndex, 0, display.Count);
        var selected = SelectedModelSet();
        var moving = display.Where(selected.Contains).ToList();
        var before = display.Take(displayIndex).Count(o => !selected.Contains(o));
        display.RemoveAll(selected.Contains);
        display.InsertRange(before, moving);
        display.Reverse();
        ExecuteReorder(display);
    }

    private List<SpriteObject> ReorderedWithSelectionAt(int index)
    {
        var selected = SelectedModelSet();
        var moving = Scene.Objects.Where(selected.Contains).ToList();
        var others = Scene.Objects.Where(o => !selected.Contains(o)).ToList();
        others.InsertRange(Math.Clamp(index, 0, others.Count), moving);
        return others;
    }

    private void ExecuteReorder(List<SpriteObject> order)
    {
        if (!order.SequenceEqual(Scene.Objects))
        {
            _session.UndoStack.Execute(new ReorderObjectsCommand(Scene, order));
        }
    }

    private HashSet<SpriteObject> SelectedModelSet() => _selection.Select(s => s.Object).ToHashSet();

    // ----- Edit -------------------------------------------------------------------------------

    /// <summary>Deletes the selected objects (Delete).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        var objects = Scene.Objects.Where(SelectedModelSet().Contains).ToList();
        if (objects.Count == 0)
        {
            return;
        }

        _selection.Clear();
        _session.UndoStack.Execute(new RemoveObjectsCommand(Scene, objects));
        OnSelectionChanged();
        _status.Message = Loc.Format("Scene_Deleted", objects.Count);
    }

    /// <summary>Copies the selected objects (new ids, moved by <see cref="DuplicateOffset"/>) right after the last of them, and selects the copies (Ctrl+D).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate()
    {
        var selected = SelectedModelSet();
        var sources = Scene.Objects.Where(selected.Contains).ToList();
        if (sources.Count == 0)
        {
            return;
        }

        var copies = sources.Select(o =>
        {
            var copy = o.Clone(newId: true);
            copy.X += DuplicateOffset;
            copy.Y += DuplicateOffset;
            copy.Locked = false;
            return copy;
        }).ToList();
        var index = Scene.Objects.IndexOf(sources[^1]) + 1;
        _session.UndoStack.Execute(new AddObjectsCommand(Scene, copies, index));
        RefreshNow();
        Select(copies.Select(Find).OfType<SceneObjectViewModel>());
    }

    /// <summary>Hides the selected objects, or shows them when they are all hidden.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ToggleHidden() => SetHidden(_selection.ToList(), !_selection.All(s => s.Object.Hidden));

    /// <summary>Locks the selected objects, or unlocks them when they are all locked.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ToggleLocked() => SetLocked(_selection.ToList(), !_selection.All(s => s.Object.Locked));

    internal void SetHidden(IReadOnlyList<SceneObjectViewModel> items, bool hidden) =>
        EditProperties(items, o => o.Hidden != hidden, p => p with { Hidden = hidden }, hidden ? "Hide objects" : "Show objects");

    internal void SetLocked(IReadOnlyList<SceneObjectViewModel> items, bool locked) =>
        EditProperties(items, o => o.Locked != locked, p => p with { Locked = locked }, locked ? "Lock objects" : "Unlock objects");

    /// <summary>
    /// Runs one undoable edit of the scalar properties of <paramref name="items"/> (one command per object, grouped in a
    /// <see cref="CompositeCommand"/> when there are several).
    /// </summary>
    internal void EditProperties(
        IEnumerable<SceneObjectViewModel> items, Func<SpriteObject, bool> needsChange, Func<SpriteObjectProperties, SpriteObjectProperties> change, string description)
    {
        var commands = items
            .Select(i => i.Object)
            .Where(needsChange)
            .Select(o => (IDocumentCommand)new SetObjectPropertiesCommand(o, change(SpriteObjectProperties.From(o))))
            .ToList();
        Execute(commands, description);
    }

    /// <summary>Executes one command, or several as a single undo step.</summary>
    internal void Execute(IReadOnlyList<IDocumentCommand> commands, string description)
    {
        if (commands.Count == 1)
        {
            _session.UndoStack.Execute(commands[0]);
        }
        else if (commands.Count > 1)
        {
            _session.UndoStack.Execute(new CompositeCommand(description, commands));
        }
    }

    /// <summary>Starts the inline rename of <paramref name="item"/> (default: the last selected object) in the list (F2).</summary>
    [RelayCommand]
    private void BeginRename(SceneObjectViewModel? item)
    {
        item ??= _selection.Count > 0 ? _selection[^1] : null;
        if (item is null)
        {
            return;
        }

        foreach (var other in Objects)
        {
            other.IsRenaming = false;
        }

        item.EditName = item.Object.Name ?? string.Empty;
        item.IsRenaming = true;
    }

    /// <summary>Applies the edited name (empty: no name, the export uses the index).</summary>
    [RelayCommand]
    private void CommitRename(SceneObjectViewModel? item)
    {
        if (item is not { IsRenaming: true })
        {
            return;
        }

        item.IsRenaming = false;
        var name = string.IsNullOrWhiteSpace(item.EditName) ? null : item.EditName.Trim();
        if (name != item.Object.Name)
        {
            _session.UndoStack.Execute(new SetObjectPropertiesCommand(item.Object, SpriteObjectProperties.From(item.Object) with { Name = name }));
        }
    }

    [RelayCommand]
    private void CancelRename(SceneObjectViewModel? item)
    {
        if (item is not null)
        {
            item.IsRenaming = false;
        }
    }

    // ----- Drop from a capture (T22) ----------------------------------------------------------

    /// <summary>Whether a drag-and-drop payload can be dropped on the scene (objects of a capture).</summary>
    public static bool CanDrop(object? payload) => payload is CaptureObjectsPayload { Objects.Count: > 0 };

    /// <summary>Where dropped bounds land: <paramref name="dropBounds"/> (pointer) or, with <see cref="DropAtOriginalPosition"/>, their capture position.</summary>
    public PixelRect GetDropBounds(CaptureObjectsPayload payload, PixelRect dropBounds) =>
        DropAtOriginalPosition ? payload.Bounds : dropBounds;

    /// <summary>
    /// Adds the objects of a capture to the scene, moved by (<paramref name="dx"/>, <paramref name="dy"/>) from their
    /// capture position, with their palettes (one undo step), and selects them. Returns false when nothing was added.
    /// </summary>
    public bool Drop(CaptureObjectsPayload payload, int dx, int dy)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (DropAtOriginalPosition)
        {
            dx = 0;
            dy = 0;
        }

        try
        {
            var command = payload.CreateImportCommand(Scene, dx, dy);
            _session.UndoStack.Execute(command);
            foreach (var diagnostic in command.Diagnostics)
            {
                _logger.LogInformation("{Code} {Location}: {Message}", diagnostic.Code, diagnostic.Location, diagnostic.Message);
            }

            RefreshNow();
            Select(command.CreatedObjects.Select(Find).OfType<SceneObjectViewModel>());
            _status.Message = Loc.Format("Capture_AddedToScene", command.CreatedObjects.Count, Scene.Name, command.AddedPaletteIds.Count);
            return true;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Cannot add the objects of {Capture} to the scene", payload.CaptureName);
            _status.Message = ex.Message;
            return false;
        }
    }

    // ----- Fix layer (T25 hook) ---------------------------------------------------------------

    /// <summary>
    /// Double click: opens the fix layer editor on the cell under an opaque fix pixel, when the fix layer is shown and an
    /// editor is available (<see cref="IFixLayerEditorLauncher"/>, T25). Returns true when it was opened.
    /// </summary>
    public bool TryOpenFixEditor(int x, int y)
    {
        if (!ShowFix || !_fixEditor.IsAvailable || !Preview.IsFixPixel(x, y) || ScenePreview.GetFixCell(x, y) is not { } cell)
        {
            return false;
        }

        _fixEditor.Open(Project, cell.Column, cell.Row);
        return true;
    }

    // ----- Document ---------------------------------------------------------------------------

    public void OnClosed() => Dispose();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts.Cancel();
        _thumbnailCts?.Cancel();
        Animation.Dispose();
        Project.DocumentChanged -= OnDocumentChanged;
        _roms.RomSetChanged -= OnRomSetChanged;
    }

    /// <summary>
    /// Rebuilds the preview from the model (compile, VRAM, render), the object list, the selection, the budgets and the
    /// thumbnails. Called after the changes of the document (coalesced on the dispatcher).
    /// </summary>
    public void RefreshNow()
    {
        _refreshPending = false;
        if (_disposed)
        {
            return;
        }

        var watch = Stopwatch.StartNew();
        Preview.Rebuild(Project, Scene);
        if (_moving is not null)
        {
            Preview.ApplyOffset(_moving, _dragDx, _dragDy);
        }

        Animation.Sync(Scene.AutoAnimEnabled, Scene.AutoAnimSpeed);
        Inspector.Zoom.ReapplyPreview();
        ErrorMessage = Preview.Error is null ? null : Loc.Format("Scene_CompileError", Preview.Error);
        SyncObjects();
        Render();
        LastRefreshDuration = watch.Elapsed;
        Budget = SceneBudget.Compute(Project, Scene);
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(InspectorTitle));
        OnSelectionChanged();
        StartThumbnails();
    }

    private void ScheduleRefresh()
    {
        if (_refreshPending || _disposed)
        {
            return;
        }

        _refreshPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (_refreshPending)
            {
                RefreshNow();
            }
        });
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        // Changes of another scene (or of its objects) do not concern this document.
        if ((e.Target is SceneModel other && other != Scene)
            || (e.Target is SpriteObject obj && !Scene.Objects.Contains(obj)))
        {
            return;
        }

        // Scene-level changes (name, but also backdrop and auto-animation, rendered by the preview) refresh it too.
        if ((e.Scope & DocumentChangeScope.Metadata) != 0)
        {
            LoadTask = LoadRomAsync();
        }

        ScheduleRefresh();
    }

    private async Task LoadRomAsync()
    {
        var game = Project.GameCode.Trim();
        if (game.Length == 0)
        {
            Preview.Roms = null;
            RomWarning = Loc.Get("Scene_NoGame");
            return;
        }

        try
        {
            var result = await _roms.GetAsync(game, null, _cts.Token);
            if (_disposed)
            {
                return;
            }

            Preview.Roms = result.Set;
            RomWarning = result.Succeeded ? null : Loc.Format("Capture_NoRom", result.Error ?? string.Empty);
            foreach (var item in Objects)
            {
                item.ThumbnailKey = 0;
            }

            RefreshNow();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async void OnRomSetChanged(object? sender, string game)
    {
        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (!_disposed && string.Equals(game, Project.GameCode.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    LoadTask = LoadRomAsync();
                    await LoadTask;
                }
            });
        }
        catch (Exception ex)
        {
            // Event handler: never let an exception escape to the dispatcher.
            _logger.LogError(ex, "Cannot reload the ROM set of {Game}", game);
        }
    }

    /// <summary>
    /// Draws the plane again from the built state with the current layers and <see cref="ScenePreview.AutoAnimFrame"/>
    /// (UI thread, ≈ 2 ms in Release), e.g. after a change of the animation frame (T24).
    /// </summary>
    public void Render()
    {
        Preview.Layers = Layers;
        Preview.Render();
        ImageInvalidated?.Invoke(this, EventArgs.Empty);
    }

    private void SyncObjects()
    {
        var count = Scene.Objects.Count;
        var desired = new List<SceneObjectViewModel>(count);
        var alive = new HashSet<SpriteObject>(ReferenceEqualityComparer.Instance);
        for (var i = count - 1; i >= 0; i--)
        {
            var obj = Scene.Objects[i];
            alive.Add(obj);
            if (!_items.TryGetValue(obj, out var item))
            {
                item = new SceneObjectViewModel(obj, this);
                _items.Add(obj, item);
            }

            item.Index = i;
            desired.Add(item);
        }

        foreach (var gone in _items.Keys.Where(o => !alive.Contains(o)).ToList())
        {
            _selection.Remove(_items[gone]);
            if (ReferenceEquals(HoveredObject, _items[gone]))
            {
                HoveredObject = null;
            }

            _items.Remove(gone);
        }

        if (!Objects.SequenceEqual(desired))
        {
            // The list may write IsSelected = false back while its containers go away: ignore it.
            _syncingSelection = true;
            try
            {
                Objects.Clear();
                foreach (var item in desired)
                {
                    Objects.Add(item);
                }
            }
            finally
            {
                _syncingSelection = false;
            }
        }

        foreach (var item in desired)
        {
            item.Refresh();
        }
    }

    private void StartThumbnails()
    {
        if (Preview.Build is not { } build || Preview.Roms is not { } roms)
        {
            return;
        }

        var todo = new List<(SceneObjectViewModel Item, int Key, int Sprite)>();
        foreach (var item in Objects)
        {
            var key = SceneObjectViewModel.ComputeThumbnailKey(item.Object);
            if (key != item.ThumbnailKey && Preview.GetPlacement(item.Object) is { } placement)
            {
                todo.Add((item, key, placement.FirstSprite));
            }
        }

        if (todo.Count == 0)
        {
            return;
        }

        _thumbnailCts?.Cancel();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        _thumbnailCts = cts;
        ThumbnailsTask = RenderThumbnailsAsync(build.State.Clone(), roms.Sprites, todo, cts.Token);
    }

    private static async Task RenderThumbnailsAsync(
        VideoState state, SpriteTileSet tiles, List<(SceneObjectViewModel Item, int Key, int Sprite)> todo, CancellationToken ct)
    {
        try
        {
            var images = await Task.Run(() =>
            {
                var renderer = new ObjectRenderer();
                var result = new PixelBuffer[todo.Count];
                for (var i = 0; i < todo.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var image = renderer.Render(state, todo[i].Sprite, tiles, ZoomRom.Default);
                    result[i] = image.Width == 0 || image.Height == 0 ? image : CaptureThumbnails.FitInside(image, ThumbnailSize, ThumbnailSize);
                }

                return result;
            }, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            for (var i = 0; i < todo.Count; i++)
            {
                todo[i].Item.Thumbnail = images[i];
                todo[i].Item.ThumbnailKey = todo[i].Key;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal void OnItemSelectionChanged(SceneObjectViewModel item)
    {
        if (_syncingSelection)
        {
            return;
        }

        if (item.IsSelected)
        {
            if (!_selection.Contains(item))
            {
                _selection.Add(item);
            }
        }
        else
        {
            _selection.Remove(item);
        }

        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        _syncingSelection = true;
        try
        {
            foreach (var item in Objects)
            {
                item.SetSelectedSilently(_selection.Contains(item));
            }
        }
        finally
        {
            _syncingSelection = false;
        }

        _nudgeKey = null;
        OnPropertyChanged(nameof(SelectedObjects));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
        DeleteCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        ToggleHiddenCommand.NotifyCanExecuteChanged();
        ToggleLockedCommand.NotifyCanExecuteChanged();
        BringForwardCommand.NotifyCanExecuteChanged();
        SendBackwardCommand.NotifyCanExecuteChanged();
        BringToFrontCommand.NotifyCanExecuteChanged();
        SendToBackCommand.NotifyCanExecuteChanged();
        Inspector.Update();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private static bool Contains(PixelRect r, int x, int y) => x >= r.X && y >= r.Y && x < r.X + r.Width && y < r.Y + r.Height;

    private static bool Intersects(PixelRect a, PixelRect b) =>
        a.Width > 0 && a.Height > 0 && b.Width > 0 && b.Height > 0
        && a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
}

/// <summary>What the canvas needs to move the selection: its bounds and the snap targets.</summary>
public sealed record SceneDragInfo(PixelRect MovingBounds, IReadOnlyList<PixelRect> SnapTargets);
