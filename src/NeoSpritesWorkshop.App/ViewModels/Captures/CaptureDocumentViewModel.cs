using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Controls.AnimationBar;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.ViewModels.Captures;

/// <summary>
/// A capture opened in a read-only document tab (ux-spec P3): full-plane LSPC render with toggleable layers,
/// auto-animation playback, hover and selection of objects synchronized with the side list, extraction options,
/// and the actions that copy objects, the fix layer and its palettes into the project.
/// The heavy work (reading the file, loading the ROM set, rendering thumbnails) runs off the UI thread and is
/// cancelled when the document is closed.
/// </summary>
public sealed partial class CaptureDocumentViewModel : ObservableObject, IDocumentViewModel, IInspectable, IDisposable
{
    public const string IdPrefix = "capture:";

    /// <summary>Largest side of the object thumbnails of the side list, in pixels.</summary>
    public const int ThumbnailSize = 64;

    /// <summary>Auto-animation playback rate (the NeoGeo runs at ≈ 59.19 Hz; 60 Hz is close enough for a preview).</summary>
    public const double PlaybackRate = AnimationPlayerViewModel.FrameRate;

    private readonly ICaptureRomProvider _roms;
    private readonly IProjectSession _session;
    private readonly ICaptureSceneTarget _sceneTarget;
    private readonly IStatusService _status;
    private readonly IDialogService _dialogs;
    private readonly ICaptureFileDialogs _files;
    private readonly ILogger<CaptureDocumentViewModel> _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly LspcRenderer _renderer = new();
    private readonly List<CaptureObjectViewModel> _selection = [];
    private readonly SpriteSet _highlight = new();
    private FrameBuffer? _frame;
    private RomSet? _romSet;
    private IReadOnlyList<HardwareObject> _visibleObjects = [];
    private CancellationTokenSource? _thumbnailCts;
    private int? _animOverride;
    private bool _syncingSelection;
    private bool _disposed;

    public CaptureDocumentViewModel(
        string path,
        ICaptureRomProvider roms,
        IProjectSession session,
        ICaptureSceneTarget sceneTarget,
        IStatusService status,
        IDialogService dialogs,
        ICaptureFileDialogs files,
        ILogger<CaptureDocumentViewModel> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        FilePath = Path.GetFullPath(path);
        _roms = roms;
        _session = session;
        _sceneTarget = sceneTarget;
        _status = status;
        _dialogs = dialogs;
        _files = files;
        _logger = logger;
        _roms.RomSetChanged += OnRomSetChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        Animation = new AnimationPlayerViewModel();
        Animation.FrameChanged += OnAnimationFrameChanged;
        LoadTask = LoadAsync();
    }

    /// <summary>Document id of the capture at <paramref name="path"/>.</summary>
    public static string GetDocumentId(string path) => IdPrefix + Path.GetFullPath(path);

    public string FilePath { get; }

    /// <summary>Capture file name without extension.</summary>
    public string Name => Path.GetFileNameWithoutExtension(FilePath);

    public string DocumentId => IdPrefix + FilePath;

    public string Title => Loc.Format("Capture_DocumentTitle", Name);

    public string? ToolTip => FilePath;

    public string InspectorTitle => Loc.Format("Capture_InspectorTitle", Name);

    object IInspectable.InspectorContent => Inspector;

    public CaptureInspectorViewModel Inspector { get; } = new();

    /// <summary>Completes when the capture is loaded (or failed to load).</summary>
    public Task LoadTask { get; }

    /// <summary>Time taken to open the capture once the ROM set was available (read, extraction, first render).</summary>
    public TimeSpan OpenDuration { get; private set; }

    [ObservableProperty]
    public partial bool IsLoading { get; private set; }

    /// <summary>Why the capture could not be opened, or null.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>Why the graphics are missing (no ROM set), or null.</summary>
    [ObservableProperty]
    public partial string? RomWarning { get; private set; }

    /// <summary>
    /// Why the rendering may differ from the MAME screen: the game wrote the VRAM or the palettes while the frame was
    /// displayed (raster effect, decision D12), or null.
    /// </summary>
    [ObservableProperty]
    public partial string? RasterWarning { get; private set; }

    /// <summary>Details of <see cref="RasterWarning"/> (tooltip), or null.</summary>
    [ObservableProperty]
    public partial string? RasterWarningDetails { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoaded))]
    public partial FrameCapture? Capture { get; private set; }

    public bool IsLoaded => Capture is not null;

    /// <summary>The 512 × 512 plane rendered by the LSPC renderer (the canvas source; pixels updated in place).</summary>
    [ObservableProperty]
    public partial PixelBuffer? Image { get; private set; }

    /// <summary>Raised after the pixels of <see cref="Image"/> were rendered again.</summary>
    public event EventHandler? ImageInvalidated;

    /// <summary>Raised after the selection changed (canvas overlay).</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised after the hovered object changed (canvas overlay).</summary>
    public event EventHandler? HoverChanged;

    // ----- Layers ------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool ShowBackdrop { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowSprites { get; set; } = true;

    [ObservableProperty]
    public partial bool ShowFix { get; set; } = true;

    partial void OnShowBackdropChanged(bool value) => Render();

    partial void OnShowSpritesChanged(bool value) => Render();

    partial void OnShowFixChanged(bool value) => Render();

    public RenderLayers Layers =>
        (ShowBackdrop ? RenderLayers.Backdrop : RenderLayers.None)
        | (ShowSprites ? RenderLayers.Sprites : RenderLayers.None)
        | (ShowFix ? RenderLayers.Fix : RenderLayers.None);

    // ----- Auto-animation ----------------------------------------------------------------------

    /// <summary>Playback bar (T24, shared with the scene editor): counter, speed (read only), play/pause (P).</summary>
    public AnimationPlayerViewModel Animation { get; }

    public bool IsPlaying => Animation.IsPlaying;

    /// <summary>Displayed auto-animation counter (0–7).</summary>
    public int AnimationCounter => _animOverride ?? Capture?.VideoState.Registers.EffectiveAnimCounter ?? 0;

    /// <summary>The capture has auto-animation enabled (otherwise the hardware shows the stored tiles).</summary>
    public bool HasAutoAnimation => Capture is { } c && !c.VideoState.Registers.AutoAnimDisabled;

    /// <summary>Frames per counter step (speed register + 1).</summary>
    public int AnimationPeriod => (Capture?.VideoState.Registers.AutoAnimSpeed ?? 0) + 1;

    public IRelayCommand TogglePlayCommand => Animation.TogglePlayCommand;

    public IRelayCommand StepForwardCommand => Animation.StepForwardCommand;

    public IRelayCommand StepBackwardCommand => Animation.StepBackwardCommand;

    /// <summary>One video frame of playback: the counter advances every <see cref="AnimationPeriod"/> frames.</summary>
    public void AdvanceFrame() => Animation.AdvanceFrame();

    private void OnAnimationFrameChanged(object? sender, EventArgs e)
    {
        _animOverride = Animation.Counter;
        OnPropertyChanged(nameof(AnimationCounter));
        Render();
    }

    // ----- Objects -----------------------------------------------------------------------------

    /// <summary>Objects of the capture after the filters, in hardware order.</summary>
    public ObservableCollection<CaptureObjectViewModel> Objects { get; } = [];

    /// <summary>Group adjacent columns into objects (the old "Force sticky sprites").</summary>
    [ObservableProperty]
    public partial bool MergeNeighbours { get; set; }

    [ObservableProperty]
    public partial bool HideOffscreen { get; set; }

    [ObservableProperty]
    public partial bool HideEmpty { get; set; } = true;

    partial void OnMergeNeighboursChanged(bool value) => Extract();

    partial void OnHideOffscreenChanged(bool value) => Extract();

    partial void OnHideEmptyChanged(bool value) => Extract();

    public IReadOnlyList<CaptureObjectViewModel> SelectedObjects => _selection;

    public bool HasSelection => _selection.Count > 0;

    public string SelectionText => Loc.Format("Capture_SelectionCount", _selection.Count, Objects.Count);

    [ObservableProperty]
    public partial CaptureObjectViewModel? HoveredObject { get; private set; }

    /// <summary>Hardware sprite under the pointer, or null.</summary>
    [ObservableProperty]
    public partial int? HoveredSprite { get; private set; }

    /// <summary>Description of the sprite under the pointer (tooltip and info bar).</summary>
    [ObservableProperty]
    public partial string? HoverText { get; private set; }

    /// <summary>Hardware sprite last clicked (inspector), or null.</summary>
    [ObservableProperty]
    public partial int? InspectedSprite { get; private set; }

    partial void OnInspectedSpriteChanged(int? value) => UpdateInspector();

    /// <summary>The topmost object whose pixel is at (<paramref name="x"/>, <paramref name="y"/>) of the plane.</summary>
    public CaptureObjectViewModel? HitTest(int x, int y)
    {
        var owner = GetOwnerSprite(x, y);
        if (owner < 0)
        {
            return null;
        }

        foreach (var item in Objects)
        {
            if (item.Object.Contains(owner))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Hover at a pixel of the plane: highlights the object and the hardware sprite, updates the description.</summary>
    public void HoverAt(int x, int y)
    {
        var owner = GetOwnerSprite(x, y);
        var sprite = owner < 0 ? (int?)null : owner;
        HoveredObject = HitTest(x, y);
        if (sprite != HoveredSprite)
        {
            HoveredSprite = sprite;
            HoverText = sprite is { } s ? DescribeHover(s, x, y) : null;
            _highlight.Clear();
            if (sprite is { } h)
            {
                _highlight.Add(h);
            }

            Render();
        }
    }

    public void EndHover()
    {
        HoveredObject = null;
        if (HoveredSprite is not null)
        {
            HoveredSprite = null;
            HoverText = null;
            _highlight.Clear();
            Render();
        }
    }

    partial void OnHoveredObjectChanged(CaptureObjectViewModel? value) => HoverChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Click on the plane: selects the object under the pointer and inspects its hardware sprite.</summary>
    public void ClickAt(int x, int y, CanvasSelectionMode mode)
    {
        var owner = GetOwnerSprite(x, y);
        InspectedSprite = owner < 0 ? null : owner;
        Select(HitTest(x, y), mode);
    }

    /// <summary>Selects one object (null: none) with the canvas modifiers.</summary>
    public void Select(CaptureObjectViewModel? item, CanvasSelectionMode mode = CanvasSelectionMode.Replace)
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

    /// <summary>Rubber band: objects with a visible pixel in the rectangle, or entirely inside it (empty objects).</summary>
    public void SelectInRect(PixelRect rect, CanvasSelectionMode mode)
    {
        if (mode == CanvasSelectionMode.Replace)
        {
            _selection.Clear();
        }

        var found = new HashSet<HardwareObject>(_frame is null ? [] : ObjectExtractor.FindInRect(_visibleObjects, rect, _frame));
        foreach (var obj in _visibleObjects)
        {
            var b = obj.Bounds;
            if (b.X >= rect.X && b.Y >= rect.Y && b.X + b.Width <= rect.X + rect.Width && b.Y + b.Height <= rect.Y + rect.Height)
            {
                found.Add(obj);
            }
        }

        foreach (var item in Objects)
        {
            if (!found.Contains(item.Object))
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

    [RelayCommand(CanExecute = nameof(IsLoaded))]
    private void SelectAll()
    {
        _selection.Clear();
        _selection.AddRange(Objects);
        OnSelectionChanged();
    }

    [RelayCommand]
    private void ClearSelection() => Select(null);

    /// <summary>Objects being dragged out of the canvas (to a scene), or null without selection.</summary>
    public CaptureObjectsPayload? CreatePayload()
    {
        if (Capture is not { } capture || _selection.Count == 0)
        {
            return null;
        }

        var objects = _selection.Select(s => s.Object).OrderBy(o => o.FirstSprite).ToList();
        return new CaptureObjectsPayload(Name, capture.VideoState, objects);
    }

    // ----- Actions -----------------------------------------------------------------------------

    private bool CanAddToScene() => HasSelection && _session.HasProject;

    /// <summary>Adds the selected objects to the target scene of the project (Ctrl+Enter), as one undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanAddToScene))]
    private async Task AddToSceneAsync()
    {
        if (_session.Project is not { } project || CreatePayload() is not { } payload)
        {
            return;
        }

        if (_sceneTarget.GetTargetScene(project) is not { } scene)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_AddToScene"), Loc.Get("Capture_NoScene"), DialogSeverity.Warning);
            return;
        }

        if (!await ConfirmGameAsync(project.GameCode))
        {
            return;
        }

        try
        {
            var command = payload.CreateImportCommand(scene, options: ImportOptions);
            _session.UndoStack.Execute(command);
            foreach (var diagnostic in command.Diagnostics)
            {
                _logger.LogInformation("{Code} {Location}: {Message}", diagnostic.Code, diagnostic.Location, diagnostic.Message);
            }

            _status.Message = Loc.Format("Capture_AddedToScene", command.CreatedObjects.Count, scene.Name, command.AddedPaletteIds.Count);
        }
        catch (InvalidOperationException ex)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_AddToScene"), ex.Message, DialogSeverity.Error);
        }
    }

    /// <summary>Import options: the auto-animation bits are kept (the project plays them like the hardware).</summary>
    public NeoGeo.Core.Extraction.ObjectImportOptions ImportOptions { get; set; } = NeoGeo.Core.Extraction.ObjectImportOptions.Default;

    private bool CanCopyFix() => IsLoaded && _session.HasProject;

    /// <summary>Copies the fix map (and its tile source) of the capture into the project.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyFix))]
    private async Task CopyFixLayerAsync()
    {
        if (_session.Project is not { } project || Capture is not { } capture || !await ConfirmGameAsync(project.GameCode))
        {
            return;
        }

        _session.UndoStack.Execute(new ImportFixLayerCommand(FixLayerImporter.FromVideoState(capture.VideoState)));
        _status.Message = Loc.Get("Capture_FixLayerCopied");
    }

    /// <summary>Uses the 16 fix palettes of the capture for the fix layer of the project.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyFix))]
    private async Task CopyFixPalettesAsync()
    {
        if (_session.Project is not { } project || Capture is not { } capture || !await ConfirmGameAsync(project.GameCode))
        {
            return;
        }

        var command = new ImportFixPalettesCommand(FixLayerImporter.FromVideoState(capture.VideoState).Palettes);
        _session.UndoStack.Execute(command);
        _status.Message = Loc.Format("Capture_FixPalettesCopied", command.AddedPaletteIds.Count);
    }

    /// <summary>Exports the visible screen (320 × 224, displayed layers and animation frame) as a PNG image.</summary>
    [RelayCommand(CanExecute = nameof(IsLoaded))]
    private async Task ExportCapturePngAsync()
    {
        if (RenderScreen() is not { } image)
        {
            return;
        }

        await SavePngAsync(image, Name + ".png");
    }

    private bool CanExportSelection() => HasSelection && IsLoaded;

    /// <summary>Exports the selected object (or the selected objects together) as a PNG image with a transparent background.</summary>
    [RelayCommand(CanExecute = nameof(CanExportSelection))]
    private async Task ExportSelectionPngAsync()
    {
        if (RenderSelection() is not { } image)
        {
            return;
        }

        var first = _selection.Min(s => s.FirstSprite);
        await SavePngAsync(image, string.Create(CultureInfo.InvariantCulture, $"{Name}_obj_{first}.png"));
    }

    /// <summary>The visible screen with the displayed layers (null before loading).</summary>
    public PixelBuffer? RenderScreen()
    {
        if (Capture is not { } capture)
        {
            return null;
        }

        var frame = FrameBuffer.Create(RenderArea.Visible);
        RenderInto(frame, capture.VideoState, RenderArea.Visible, null);
        return frame.Image;
    }

    /// <summary>The selected objects alone, cropped to their bounds (one object: its own sticky chain render).</summary>
    public PixelBuffer? RenderSelection()
    {
        if (Capture is not { } capture || _selection.Count == 0)
        {
            return null;
        }

        var tiles = _romSet?.Sprites ?? SpriteTileSet.Empty;
        return RenderObjects(capture.VideoState, tiles, _selection.Select(s => s.Object).ToList(), _animOverride);
    }

    /// <summary>Renders objects on a transparent background, cropped to their bounds (any thread).</summary>
    internal static PixelBuffer RenderObjects(VideoState state, SpriteTileSet tiles, IReadOnlyList<HardwareObject> objects, int? animFrame)
    {
        if (objects.Count == 1 && !objects[0].IsMerged)
        {
            return new ObjectRenderer().Render(state, objects[0].FirstSprite, tiles, ZoomRom.Default, animFrame);
        }

        var filter = new SpriteSet();
        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var obj in objects)
        {
            foreach (var sprite in obj.Sprites)
            {
                filter.Add(sprite);
            }

            left = Math.Min(left, obj.Bounds.X);
            top = Math.Min(top, obj.Bounds.Y);
            right = Math.Max(right, obj.Bounds.X + obj.Bounds.Width);
            bottom = Math.Max(bottom, obj.Bounds.Y + obj.Bounds.Height);
        }

        var frame = FrameBuffer.Create(RenderArea.FullPlane);
        var options = RenderOptions.Default with
        {
            Area = RenderArea.FullPlane,
            Layers = RenderLayers.Sprites,
            SpriteFilter = filter,
            EnforceSpriteLimits = false,
            AutoAnimFrameOverride = animFrame,
        };
        new LspcRenderer().Render(state, tiles, FixTileSet.Empty, FixTileSet.Empty, ZoomRom.Default, options, frame);

        // Plane coordinates: clip to the plane (an object wrapping around the plane edge is cut there).
        left = Math.Clamp(left, 0, LspcRenderer.PlaneSize - 1);
        top = Math.Clamp(top, 0, LspcRenderer.PlaneSize - 1);
        right = Math.Clamp(right, left + 1, LspcRenderer.PlaneSize);
        bottom = Math.Clamp(bottom, top + 1, LspcRenderer.PlaneSize);
        return frame.Image.Crop(new PixelRect(left, top, right - left, bottom - top));
    }

    // ----- Document ----------------------------------------------------------------------------

    public void OnClosed() => Dispose();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Animation.Dispose();
        _cts.Cancel();
        _thumbnailCts?.Cancel();
        _roms.RomSetChanged -= OnRomSetChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
    }

    private async Task LoadAsync()
    {
        IsLoading = true;
        var ct = _cts.Token;
        try
        {
            var capture = await Task.Run(() => CaptureFile.Read(FilePath), ct);
            var rom = await _roms.GetAsync(capture.Meta.Game, null, ct);
            var watch = Stopwatch.StartNew();
            ApplyRomResult(rom);
            ApplyRasterWarning(capture.Meta.MidFrameWrites);
            Capture = capture;
            _frame = FrameBuffer.Create(RenderArea.FullPlane);
            Extract();
            Render();
            Image = _frame.Image;
            OpenDuration = watch.Elapsed;
            _logger.LogDebug("Capture {Name} opened in {Ms:F1} ms", Name, OpenDuration.TotalMilliseconds);
            var registers = capture.VideoState.Registers;
            Animation.Sync(!registers.AutoAnimDisabled, registers.AutoAnimSpeed, registers.EffectiveAnimCounter);
            SelectAllCommand.NotifyCanExecuteChanged();
            CopyFixLayerCommand.NotifyCanExecuteChanged();
            CopyFixPalettesCommand.NotifyCanExecuteChanged();
            ExportCapturePngCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(HasAutoAnimation));
            OnPropertyChanged(nameof(AnimationCounter));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is CaptureFormatException or IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Cannot open the capture {Path}", FilePath);
            ErrorMessage = Loc.Format("Capture_OpenFailed", ex.Message);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyRasterWarning(MidFrameWrites? writes)
    {
        RasterWarning = writes is null ? null : Loc.Format("Capture_RasterWarning", writes.Total, writes.FirstLine, writes.LastLine);
        RasterWarningDetails = writes is null ? null : Loc.Format("Capture_RasterWarning_Tip", writes.Vram, writes.Palette);
    }

    private void ApplyRomResult(NeoGeo.Core.Rom.Sources.RomLoadResult rom)
    {
        _romSet = rom.Set;
        RomWarning = rom.Succeeded ? null : Loc.Format("Capture_NoRom", rom.Error ?? string.Empty);
    }

    private async void OnRomSetChanged(object? sender, string game)
    {
        // Typically after the first ROM dump: render again with the graphics (UI thread).
        try
        {
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                if (_disposed || Capture is not { } capture || !string.Equals(capture.Meta.Game, game, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                ApplyRomResult(await _roms.GetAsync(game, null, _cts.Token));
                Extract();
                Render();
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            // Event handler: never let an exception escape to the dispatcher.
            _logger.LogError(ex, "Cannot reload the ROM set of {Game}", game);
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        AddToSceneCommand.NotifyCanExecuteChanged();
        CopyFixLayerCommand.NotifyCanExecuteChanged();
        CopyFixPalettesCommand.NotifyCanExecuteChanged();
    }

    private async Task<bool> ConfirmGameAsync(string projectGame)
    {
        if (Capture is not { } capture || string.IsNullOrWhiteSpace(projectGame)
            || string.Equals(projectGame.Trim(), capture.Meta.Game, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var choice = await _dialogs.AskAsync(
            Loc.Get("Capture_OtherGameTitle"),
            Loc.Format("Capture_OtherGame", capture.Meta.Game, projectGame),
            [Loc.Get("Capture_OtherGameContinue"), Loc.Get("Common_Cancel")],
            cancelIndex: 1,
            DialogSeverity.Warning);
        return choice == 0;
    }

    private async Task SavePngAsync(PixelBuffer image, string suggestedName)
    {
        var path = await _files.PickPngToSaveAsync(suggestedName);
        if (path is null)
        {
            return;
        }

        try
        {
            PngWriter.Write(path, image);
            _status.Message = Loc.Format("Capture_PngExported", Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_ExportPngTitle"), ex.Message, DialogSeverity.Error);
        }
    }

    /// <summary>Extracts the objects again (options or ROM changed), keeping the selection of the same first sprites.</summary>
    private void Extract()
    {
        if (Capture is not { } capture)
        {
            return;
        }

        var options = new ExtractionOptions { MergeNeighbours = MergeNeighbours, IgnoreOffscreen = HideOffscreen, IgnoreEmpty = HideEmpty };
        _visibleObjects = ObjectExtractor.Extract(capture.VideoState, options, _romSet?.Sprites);
        var selected = _selection.Select(s => s.FirstSprite).ToHashSet();
        _selection.Clear();
        HoveredObject = null;
        Objects.Clear();
        foreach (var obj in _visibleObjects)
        {
            var item = new CaptureObjectViewModel(obj, OnItemSelectionChanged);
            Objects.Add(item);
            if (selected.Contains(obj.FirstSprite))
            {
                _selection.Add(item);
            }
        }

        OnSelectionChanged();
        StartThumbnails();
    }

    private void StartThumbnails()
    {
        _thumbnailCts?.Cancel();
        if (Capture is not { } capture || _romSet is not { } roms || Objects.Count == 0)
        {
            return;
        }

        var cts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        _thumbnailCts = cts;
        var items = Objects.ToList();
        var anim = _animOverride;
        _ = RenderThumbnailsAsync(capture.VideoState, roms.Sprites, items, anim, cts.Token);
    }

    private static async Task RenderThumbnailsAsync(VideoState state, SpriteTileSet tiles, List<CaptureObjectViewModel> items, int? anim, CancellationToken ct)
    {
        try
        {
            var images = await Task.Run(() =>
            {
                var result = new PixelBuffer[items.Count];
                for (var i = 0; i < items.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var image = RenderObjects(state, tiles, [items[i].Object], anim);
                    result[i] = CaptureThumbnails.FitInside(image, ThumbnailSize, ThumbnailSize);
                }

                return result;
            }, ct);
            if (ct.IsCancellationRequested)
            {
                return;
            }

            for (var i = 0; i < items.Count; i++)
            {
                items[i].Thumbnail = images[i];
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void OnItemSelectionChanged(CaptureObjectViewModel item)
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

        OnPropertyChanged(nameof(SelectedObjects));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
        AddToSceneCommand.NotifyCanExecuteChanged();
        ExportSelectionPngCommand.NotifyCanExecuteChanged();
        UpdateInspector();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateInspector() =>
        Inspector.Update(Capture, Objects.Count, _selection.Select(s => s.Object).ToList(), InspectedSprite);

    private int GetOwnerSprite(int x, int y)
    {
        if (_frame is null || (uint)x >= (uint)_frame.Width || (uint)y >= (uint)_frame.Height)
        {
            return -1;
        }

        var owner = _frame.OwnerSprite[(y * _frame.Width) + x];
        return owner == FrameBuffer.NoSprite ? -1 : owner;
    }

    private string DescribeHover(int sprite, int x, int y)
    {
        if (Capture is not { } capture || _frame is null)
        {
            return string.Empty;
        }

        var state = capture.VideoState;
        var a = state.GetAttributes(sprite);
        var tileIndex = _frame.OwnerTile[(y * _frame.Width) + x];
        var text = Loc.Format("Capture_HoverSprite", sprite, a.ZoomH, a.ZoomV);
        if (tileIndex != FrameBuffer.NoTile && sprite < VideoState.Scb1SpriteCount)
        {
            var tile = state.GetTile(sprite, tileIndex);
            var shown = state.Registers.AutoAnimDisabled ? tile.Tile : tile.GetAnimatedTile(AnimationCounter);
            text += " · " + Loc.Format("Capture_HoverTile", tileIndex, shown.ToString("X5", CultureInfo.InvariantCulture), tile.Palette);
            if (tile.Anim != NeoGeo.Core.Project.AutoAnim.None)
            {
                text += " · " + Loc.Get(tile.Anim == NeoGeo.Core.Project.AutoAnim.ThreeBit ? "Capture_Anim3" : "Capture_Anim2");
            }
        }

        if (a.Sticky)
        {
            text += " · " + Loc.Get("Capture_Sticky");
        }

        return text;
    }

    /// <summary>Renders the plane again with the current layers, animation frame and highlight (UI thread, a few ms).</summary>
    private void Render()
    {
        if (_frame is null || Capture is not { } capture)
        {
            return;
        }

        RenderInto(_frame, capture.VideoState, RenderArea.FullPlane, _highlight.IsEmpty ? null : _highlight);
        ImageInvalidated?.Invoke(this, EventArgs.Empty);
    }

    private void RenderInto(FrameBuffer target, VideoState state, RenderArea area, SpriteSet? highlight)
    {
        var options = RenderOptions.Default with
        {
            Area = area,
            Layers = Layers,
            AutoAnimFrameOverride = _animOverride,
            HighlightSprites = highlight,
        };
        if (_romSet is { } roms)
        {
            _renderer.Render(state, roms, options, target);
        }
        else
        {
            _renderer.Render(state, SpriteTileSet.Empty, FixTileSet.Empty, FixTileSet.Empty, ZoomRom.Default, options, target);
        }
    }
}
