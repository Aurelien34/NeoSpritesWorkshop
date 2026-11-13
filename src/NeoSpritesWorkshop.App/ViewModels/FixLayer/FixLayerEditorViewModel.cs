using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Video;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>
/// The fix layer editor (ux-spec P5), a document tab: tile picker (S-ROM or SFIX, active palette), 40 × 32 grid with the
/// off-screen rows marked and the scene sprites optionally drawn below, tools (pencil, rectangle, flood fill, eraser,
/// text, eyedropper with Alt + click), "fill row", fill tile and text table saved in the project, fix palettes.
/// Every change of the project goes through an undoable command of the session (one per pencil stroke or typing
/// session); the editor refreshes itself from <see cref="NeoProject.DocumentChanged"/>, so undo/redo update it too.
/// </summary>
public sealed partial class FixLayerEditorViewModel : ObservableObject, IDocumentViewModel, IDisposable
{
    public const string Id = "fix-layer";

    private const int Size = FixLayerPictures.TileSize;

    /// <summary>
    /// Part of the grid a CRT displays (framed in the editor): columns 2–37 (the two columns on each side are hidden by
    /// the TV) and hardware rows 2–29 (the LSPC shows 224 lines).
    /// </summary>
    public static readonly PixelRect VisibleArea = new(2 * Size, 2 * Size, 36 * Size, 28 * Size);

    /// <summary>Where the scene drawn below goes: the 320 × 224 screen at hardware rows 2–29.</summary>
    private static readonly PixelRect ScreenArea = new(0, 2 * Size, FixLayerPictures.GridWidth, 28 * Size);

    private readonly IProjectSession _session;
    private readonly ICaptureRomProvider _roms;
    private readonly IStatusService _status;
    private readonly IFixPaletteEditorLauncher _paletteEditor;
    private readonly ILogger<FixLayerEditorViewModel> _logger;
    private readonly CancellationTokenSource _cts = new();
    private readonly HashSet<(int, int)> _stamped = [];
    private RomSet? _romSet;
    private FixEditorSettings _settings = FixEditorSettings.Default;
    private ScenePreview? _underlay;
    private bool _underlayPending;
    private object? _strokeKey;
    private (int Column, int Row) _strokeOrigin;
    private (int Column, int Row)? _rectAnchor;
    private object? _typingKey;
    private int _lineStart;
    private (FixTileSet? Tiles, Palette Palette)? _pickerKey;
    private bool _syncing;
    private bool _disposed;

    public FixLayerEditorViewModel(
        IProjectSession session,
        ICaptureRomProvider roms,
        IStatusService status,
        IFixPaletteEditorLauncher paletteEditor,
        ILogger<FixLayerEditorViewModel> logger)
    {
        Project = session.Project ?? throw new InvalidOperationException("No project is open.");
        _session = session;
        _roms = roms;
        _status = status;
        _paletteEditor = paletteEditor;
        _logger = logger;
        for (var i = 0; i < FixLayerModel.PaletteCount; i++)
        {
            Palettes.Add(new FixPaletteSlotViewModel(i));
        }

        Picker.SelectionChanged += (_, _) => OverlayChanged?.Invoke(this, EventArgs.Empty);
        Project.DocumentChanged += OnDocumentChanged;
        _roms.RomSetChanged += OnRomSetChanged;
        SyncFromProject();
        Render();
        LoadTask = LoadRomAsync();
    }

    public NeoProject Project { get; }

    public string DocumentId => Id;

    public string Title => Loc.Get("FixLayer_DocumentTitle");

    /// <summary>Completes when the ROM set was loaded (or failed to load) and the pictures drawn with it.</summary>
    public Task LoadTask { get; private set; }

    /// <summary>The grid picture: 320 × 256 pixels, hardware rows 0–31 (pixels updated in place, see <see cref="ImageInvalidated"/>).</summary>
    public PixelBuffer Image { get; } = new(FixLayerPictures.GridWidth, FixLayerPictures.GridHeight);

    public FixTilePickerViewModel Picker { get; } = new();

    /// <summary>The 16 hardware fix palettes.</summary>
    public ObservableCollection<FixPaletteSlotViewModel> Palettes { get; } = [];

    /// <summary>Scenes of the project, for the sprites drawn below the grid.</summary>
    public ObservableCollection<SceneModel> Scenes { get; } = [];

    /// <summary>Raised after the pixels of <see cref="Image"/> were drawn again.</summary>
    public event EventHandler? ImageInvalidated;

    /// <summary>Raised when the hovered footprint, the rectangle preview, the text cursor or the picker selection changed.</summary>
    public event EventHandler? OverlayChanged;

    /// <summary>Why the tiles are missing (no ROM set), or null.</summary>
    [ObservableProperty]
    public partial string? RomWarning { get; private set; }

    // ----- Tools ----------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPencil), nameof(IsRectangle), nameof(IsFill), nameof(IsEraser), nameof(IsText), nameof(IsEyedropper))]
    public partial FixTool Tool { get; set; } = FixTool.Pencil;

    public bool IsPencil { get => Tool == FixTool.Pencil; set => SetTool(FixTool.Pencil, value); }

    public bool IsRectangle { get => Tool == FixTool.Rectangle; set => SetTool(FixTool.Rectangle, value); }

    public bool IsFill { get => Tool == FixTool.Fill; set => SetTool(FixTool.Fill, value); }

    public bool IsEraser { get => Tool == FixTool.Eraser; set => SetTool(FixTool.Eraser, value); }

    public bool IsText { get => Tool == FixTool.Text; set => SetTool(FixTool.Text, value); }

    public bool IsEyedropper { get => Tool == FixTool.Eyedropper; set => SetTool(FixTool.Eyedropper, value); }

    /// <summary>Hardware palette (0–15) painted by the tools and used to draw the picker.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditPaletteCommand))]
    public partial int ActivePalette { get; set; }

    /// <summary>Text tool and picker in cursor mode: move the cursor right after each character or tile.</summary>
    [ObservableProperty]
    public partial bool AutoJumpRight { get; set; } = true;

    /// <summary>The fix layer reads the BIOS SFIX instead of the game S-ROM (undoable, saved in the project).</summary>
    [ObservableProperty]
    public partial bool UseBiosTiles { get; set; }

    /// <summary>Draw the sprites of <see cref="UnderlayScene"/> (dimmed) below the fix layer.</summary>
    [ObservableProperty]
    public partial bool ShowSprites { get; set; }

    [ObservableProperty]
    public partial SceneModel? UnderlayScene { get; set; }

    /// <summary>Current cell (text cursor, row of "Fill row"), or null.</summary>
    public (int Column, int Row)? Cursor { get; private set; }

    /// <summary>Cells hovered by the tool (pattern footprint), in grid pixels, or null.</summary>
    public PixelRect? HoverFootprint { get; private set; }

    /// <summary>Rectangle being dragged with the rectangle tool, in grid pixels, or null.</summary>
    public PixelRect? RectanglePreview { get; private set; }

    /// <summary>"Cell 12, 5 · tile $141 · palette 3 (off screen)" under the pointer.</summary>
    [ObservableProperty]
    public partial string? HoverText { get; private set; }

    /// <summary>"Cursor 12, 5".</summary>
    [ObservableProperty]
    public partial string? CursorText { get; private set; }

    // ----- Fill tile and text table -----------------------------------------------------------

    /// <summary>Fill tile: eraser, "Fill row", space of the text tool, and filler of the empty rows of the ASM export.</summary>
    [ObservableProperty]
    public partial int FillTile { get; private set; }

    public string FillTileText => FixHex.Format(FillTile);

    /// <summary>Set when the export would not use <see cref="FillTile"/> (it uses the tile of cell (0, 2)).</summary>
    [ObservableProperty]
    public partial string? FillTileWarning { get; private set; }

    [ObservableProperty]
    public partial string TextOffsetText { get; set; } = FixHex.FormatOffset(0);

    [ObservableProperty]
    public partial bool TextOffsetError { get; private set; }

    /// <summary>Distance in tiles between consecutive character codes (old tool: "H offset").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextStepValue))]
    public partial int TextStep { get; set; } = 1;

    /// <summary><see cref="TextStep"/> for the numeric box.</summary>
    public decimal? TextStepValue
    {
        get => TextStep;
        set
        {
            if (value is { } v)
            {
                TextStep = (int)Math.Clamp(v, 1, 64);
            }
        }
    }

    [ObservableProperty]
    public partial bool SpaceIsFill { get; set; } = true;

    /// <summary>Explicit character → tile table, one <c>A=$141</c> per line.</summary>
    [ObservableProperty]
    public partial string OverridesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? OverridesError { get; private set; }

    /// <summary>Text written at the cursor by "Write".</summary>
    [ObservableProperty]
    public partial string TextToWrite { get; set; } = string.Empty;

    public FixEditorSettings Settings => _settings;

    public bool CanEditPalette => _paletteEditor.IsAvailable;

    // ----- Rendering --------------------------------------------------------------------------

    /// <summary>Draws the grid (scene sprites below when shown) and raises <see cref="ImageInvalidated"/>.</summary>
    public void Render()
    {
        if (_disposed)
        {
            return;
        }

        Image.Clear();
        if (ShowSprites && _underlay?.Build is not null)
        {
            DrawUnderlay(_underlay.Frame.Image);
        }

        var tiles = CurrentTiles;
        FixLayerPictures.DrawGrid(Image, Project.Fix.Cells, FixLayerPictures.GetSlotPalettes(Project), tiles, FillTile);
        ImageInvalidated?.Invoke(this, EventArgs.Empty);
        RenderPicker();
    }

    private FixTileSet? CurrentTiles => _romSet is null ? null : Project.Fix.Source == FixSource.Bios ? _romSet.BiosFix : _romSet.GameFix;

    private void RenderPicker()
    {
        var tiles = CurrentTiles;
        var palette = FixLayerPictures.GetSlotPalettes(Project)[ActivePalette];
        if (_pickerKey is { } key && ReferenceEquals(key.Tiles, tiles) && ReferenceEquals(key.Palette, palette))
        {
            return;
        }

        _pickerKey = (tiles, palette);
        Picker.Render(tiles, palette);
    }

    private void DrawUnderlay(PixelBuffer plane)
    {
        // The visible screen (top-left 320 × 224 of the plane) goes to hardware rows 2–29, dimmed.
        for (var y = 0; y < ScreenArea.Height; y++)
        {
            var src = plane.Row(y)[..ScreenArea.Width];
            var dst = Image.Row(ScreenArea.Y + y);
            for (var x = 0; x < src.Length; x++)
            {
                var c = src[x];
                dst[x] = c == 0 ? 0 : 0xFF000000 | ((c >> 1) & 0x7F7F7F);
            }
        }
    }

    private void RebuildUnderlay()
    {
        _underlayPending = false;
        if (_disposed)
        {
            return;
        }

        if (ShowSprites && UnderlayScene is { } scene && Project.Scenes.Contains(scene))
        {
            _underlay ??= new ScenePreview { Layers = RenderLayers.Backdrop | RenderLayers.Sprites };
            _underlay.Roms = _romSet;
            _underlay.Rebuild(Project, scene);
            _underlay.Render();
        }

        Render();
    }

    private void ScheduleUnderlay()
    {
        if (_underlayPending || _disposed)
        {
            return;
        }

        _underlayPending = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (_underlayPending)
            {
                RebuildUnderlay();
            }
        });
    }

    partial void OnShowSpritesChanged(bool value) => RebuildUnderlay();

    partial void OnUnderlaySceneChanged(SceneModel? value)
    {
        if (ShowSprites)
        {
            RebuildUnderlay();
        }
    }

    partial void OnActivePaletteChanged(int oldValue, int newValue)
    {
        if (newValue is < 0 or >= FixLayerModel.PaletteCount)
        {
            // -1 comes from the palette list while it is (re)attached without a selection: keep the palette.
            ActivePalette = newValue < 0 ? Math.Clamp(oldValue, 0, FixLayerModel.PaletteCount - 1) : FixLayerModel.PaletteCount - 1;
            return;
        }

        RenderPicker();
    }

    partial void OnUseBiosTilesChanged(bool value)
    {
        var source = value ? FixSource.Bios : FixSource.Game;
        if (!_syncing && Project.Fix.Source != source)
        {
            _session.UndoStack.Execute(new SetFixSourceCommand(source));
        }
    }

    // ----- Pointer ----------------------------------------------------------------------------

    /// <summary>Pointer over grid pixel (x, y): hover text and tool footprint.</summary>
    public void HoverAt(int x, int y)
    {
        if (!TryGetCell(x, y, out var col, out var row))
        {
            EndHover();
            return;
        }

        var cell = Project.Fix[col, row];
        var offscreen = IsDisplayed(col, row) ? string.Empty : Loc.Get("FixLayer_Offscreen");
        HoverText = Loc.Format("FixLayer_HoverCell", col, row, FixHex.Format(FixLayerModel.TileOf(cell)), FixLayerModel.PaletteOf(cell), offscreen);
        var (w, h) = Tool == FixTool.Pencil ? (Picker.SelectionWidth, Picker.SelectionHeight) : (1, 1);

        SetHoverFootprint(ClipToGrid(new PixelRect(col * Size, row * Size, w * Size, h * Size)));
    }

    public void EndHover()
    {
        HoverText = null;
        SetHoverFootprint(null);
    }

    /// <summary>Left button pressed on grid pixel (x, y); <paramref name="alt"/> = eyedropper whatever the tool.</summary>
    public void PointerPressed(int x, int y, bool alt = false)
    {
        if (!TryGetCell(x, y, out var col, out var row))
        {
            return;
        }

        if (alt || Tool == FixTool.Eyedropper)
        {
            Eyedrop(col, row);
            return;
        }

        switch (Tool)
        {
            case FixTool.Pencil:
            case FixTool.Eraser:
                SetCursor(col, row);
                _strokeKey = new object();
                _strokeOrigin = (col, row);
                _stamped.Clear();
                StampStroke(col, row);
                break;
            case FixTool.Rectangle:
                SetCursor(col, row);
                _rectAnchor = (col, row);
                SetRectanglePreview(col, row);
                break;
            case FixTool.Fill:
                SetCursor(col, row);
                Execute(FixLayerEditing.FloodFill(Project.Fix.Cells, Picker.Pattern, ActivePalette, col, row), null);
                break;
            case FixTool.Text:
                SetCursor(col, row);
                break;
        }
    }

    /// <summary>Drag to grid pixel (x, y) (may be outside the grid).</summary>
    public void PointerDragged(int x, int y)
    {
        var (col, row) = (FloorDiv(x, Size), FloorDiv(y, Size));
        if (_strokeKey is not null)
        {
            var pattern = StrokePattern;
            var sc = _strokeOrigin.Column + (FloorDiv(col - _strokeOrigin.Column, pattern.Width) * pattern.Width);
            var sr = _strokeOrigin.Row + (FloorDiv(row - _strokeOrigin.Row, pattern.Height) * pattern.Height);
            if (FixLayerEditing.Contains(col, row))
            {
                StampStroke(sc, sr);
            }
        }
        else if (_rectAnchor is not null)
        {
            SetRectanglePreview(Math.Clamp(col, 0, FixLayerModel.Columns - 1), Math.Clamp(row, 0, FixLayerModel.Rows - 1));
        }
    }

    /// <summary>Left button released at grid pixel (x, y): ends the stroke or applies the rectangle.</summary>
    public void PointerReleased(int x, int y, bool canceled = false)
    {
        _strokeKey = null;
        if (_rectAnchor is { } anchor)
        {
            _rectAnchor = null;
            RectanglePreview = null;
            OverlayChanged?.Invoke(this, EventArgs.Empty);
            if (!canceled)
            {
                var col = Math.Clamp(FloorDiv(x, Size), 0, FixLayerModel.Columns - 1);
                var row = Math.Clamp(FloorDiv(y, Size), 0, FixLayerModel.Rows - 1);
                Execute(FixLayerEditing.FillRectangle(Picker.Pattern, ActivePalette, anchor.Column, anchor.Row, col, row), null);
            }
        }
    }

    /// <summary>Picks the tile and palette of a cell: active palette and picker selection.</summary>
    public void Eyedrop(int column, int row)
    {
        var cell = Project.Fix[column, row];
        ActivePalette = FixLayerModel.PaletteOf(cell);
        Picker.Select(FixLayerModel.TileOf(cell), reveal: true);
        _status.Message = Loc.Format("FixLayer_Picked", FixHex.Format(FixLayerModel.TileOf(cell)), ActivePalette);
    }

    /// <summary>
    /// Shows a cell (from the scene editor): the cursor goes there, its tile is selected in the picker and its palette
    /// becomes the active one.
    /// </summary>
    public void Reveal(int column, int row)
    {
        if (!FixLayerEditing.Contains(column, row))
        {
            return;
        }

        SetCursor(column, row);
        var cell = Project.Fix[column, row];
        ActivePalette = FixLayerModel.PaletteOf(cell);
        Picker.Select(FixLayerModel.TileOf(cell), reveal: true);
    }

    /// <summary>
    /// Click on a tile of the picker: with the text tool and a cursor, the selected tile (or block) is written at the
    /// cursor, which then jumps right when <see cref="AutoJumpRight"/> (the old tool's workflow).
    /// </summary>
    public void PickerClicked()
    {
        if (Tool != FixTool.Text || Cursor is not { } cursor)
        {
            return;
        }

        var pattern = Picker.Pattern;
        _typingKey ??= new object();
        Execute(FixLayerEditing.Stamp(pattern, ActivePalette, cursor.Column, cursor.Row), _typingKey);
        if (AutoJumpRight)
        {
            MoveCursorTo(Math.Min(cursor.Column + pattern.Width, FixLayerModel.Columns - 1), cursor.Row, keepTyping: true);
        }
    }

    // ----- Text -------------------------------------------------------------------------------

    /// <summary>Typed characters (text tool): written at the cursor; one undo step per typing session.</summary>
    public void TypeText(string text)
    {
        if (Cursor is not { } cursor || string.IsNullOrEmpty(text))
        {
            return;
        }

        _typingKey ??= new object();
        var edits = FixLayerEditing.WriteText(text, _settings.Text, FillTile, ActivePalette, cursor.Column, cursor.Row, out var endCol, out var endRow);
        Execute(edits, _typingKey);
        if (AutoJumpRight)
        {
            MoveCursorTo(endCol, endRow, keepTyping: true);
        }
    }

    /// <summary>Backspace: moves left (when auto jump right) and writes the fill tile.</summary>
    public void Backspace()
    {
        if (Cursor is not { } cursor)
        {
            return;
        }

        var col = AutoJumpRight ? Math.Max(0, cursor.Column - 1) : cursor.Column;
        _typingKey ??= new object();
        Execute([new FixCellEdit(col, cursor.Row, FillCell)], _typingKey);
        MoveCursorTo(col, cursor.Row, keepTyping: true);
    }

    /// <summary>Enter: start column of the typing, next row.</summary>
    public void NewLine()
    {
        if (Cursor is { } cursor)
        {
            MoveCursorTo(_lineStart, Math.Min(cursor.Row + 1, FixLayerModel.Rows - 1), keepTyping: true);
        }
    }

    /// <summary>Arrow keys (text tool): moves the cursor and starts a new typing session.</summary>
    public void MoveCursor(int dx, int dy)
    {
        var (col, row) = Cursor ?? (0, 2);
        SetCursor(Math.Clamp(col + dx, 0, FixLayerModel.Columns - 1), Math.Clamp(row + dy, 0, FixLayerModel.Rows - 1));
    }

    /// <summary>Writes <see cref="TextToWrite"/> at the cursor (row 2 when none), one undo step.</summary>
    [RelayCommand]
    private void WriteText()
    {
        var (col, row) = Cursor ?? (0, 2);
        if (Cursor is null)
        {
            SetCursor(col, row);
        }

        var edits = FixLayerEditing.WriteText(TextToWrite, _settings.Text, FillTile, ActivePalette, col, row, out var endCol, out var endRow);
        Execute(edits, null);
        if (AutoJumpRight)
        {
            MoveCursorTo(endCol, endRow, keepTyping: false);
        }
    }

    // ----- Actions ----------------------------------------------------------------------------

    /// <summary>Fills the row of the cursor with the fill tile (palette 0).</summary>
    [RelayCommand]
    private void FillRow()
    {
        if (Cursor is { } cursor)
        {
            Execute(FixLayerEditing.FillRow(cursor.Row, FillCell), null);
        }
        else
        {
            _status.Message = Loc.Get("FixLayer_NoCursor");
        }
    }

    /// <summary>The tile selected in the picker becomes the fill tile.</summary>
    [RelayCommand]
    private void UseSelectedAsFillTile() => ApplySettings(_settings with { FillTile = Picker.SelectionTile }, null);

    /// <summary>Back to the default fill tile (the tile of cell (0, 2), as the export).</summary>
    [RelayCommand]
    private void ResetFillTile() => ApplySettings(_settings with { FillTile = null }, null);

    /// <summary>The selected tile becomes the tile of 'A' (offset computed with the step), as the old tool.</summary>
    [RelayCommand]
    private void SelectedIsLetterA()
    {
        var offset = _settings.Text.OffsetFor('A', Picker.SelectionTile);
        ApplySettings(_settings with { Text = _settings.Text with { Offset = offset } }, null);
    }

    /// <summary>Opens the active fix palette in the palette editor (T26).</summary>
    [RelayCommand(CanExecute = nameof(CanEditPalette))]
    private void EditPalette() => _paletteEditor.Open(Project, ActivePalette);

    partial void OnTextOffsetTextChanged(string value)
    {
        if (_syncing)
        {
            return;
        }

        TextOffsetError = !FixHex.TryParseOffset(value, out var offset);
        if (!TextOffsetError && offset != _settings.Text.Offset)
        {
            ApplySettings(_settings with { Text = _settings.Text with { Offset = offset } }, "textOffset");
        }
    }

    partial void OnTextStepChanged(int value)
    {
        if (!_syncing && value is >= 1 and <= 64 && value != _settings.Text.Step)
        {
            ApplySettings(_settings with { Text = _settings.Text with { Step = value } }, "textStep");
        }
    }

    partial void OnSpaceIsFillChanged(bool value)
    {
        if (!_syncing && value != _settings.Text.SpaceIsFill)
        {
            ApplySettings(_settings with { Text = _settings.Text with { SpaceIsFill = value } }, null);
        }
    }

    partial void OnOverridesTextChanged(string value)
    {
        if (_syncing)
        {
            return;
        }

        if (!FixTextMapping.TryParseOverrides(value, out var overrides, out var badLine))
        {
            OverridesError = Loc.Format("FixLayer_OverridesError", badLine);
            return;
        }

        OverridesError = null;
        var text = _settings.Text with { Overrides = overrides };
        if (text != _settings.Text)
        {
            ApplySettings(_settings with { Text = text }, "overrides");
        }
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
        Project.DocumentChanged -= OnDocumentChanged;
        _roms.RomSetChanged -= OnRomSetChanged;
    }

    private ushort FillCell => FixLayerModel.MakeCell(FillTile, 0);

    private FixPattern StrokePattern => Tool == FixTool.Eraser ? FixPattern.Single(FillTile) : Picker.Pattern;

    private void StampStroke(int column, int row)
    {
        if (!_stamped.Add((column, row)))
        {
            return;
        }

        var palette = Tool == FixTool.Eraser ? 0 : ActivePalette;
        Execute(FixLayerEditing.Stamp(StrokePattern, palette, column, row), _strokeKey);
    }

    /// <summary>Executes the edits that change a cell as one command (merged with the previous one of the same gesture).</summary>
    private void Execute(IEnumerable<FixCellEdit> edits, object? mergeKey)
    {
        var effective = FixLayerEditing.Effective(Project.Fix.Cells, edits);
        if (effective.Count == 0)
        {
            return;
        }

        _session.UndoStack.Execute(new SetFixCellsCommand(effective) { MergeKey = mergeKey });
    }

    private void ApplySettings(FixEditorSettings settings, string? mergeField)
    {
        if (settings != _settings)
        {
            _session.UndoStack.Execute(new SetFixEditorSettingsCommand(Project, settings, mergeField));
        }
    }

    private void SetTool(FixTool tool, bool value)
    {
        if (value)
        {
            Tool = tool;
        }
    }

    partial void OnToolChanged(FixTool value)
    {
        _strokeKey = null;
        _rectAnchor = null;
        RectanglePreview = null;
        _typingKey = null;
        OverlayChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetCursor(int column, int row)
    {
        _lineStart = column;
        MoveCursorTo(column, row, keepTyping: false);
    }

    private void MoveCursorTo(int column, int row, bool keepTyping)
    {
        if (!keepTyping)
        {
            _typingKey = null;
        }

        Cursor = (column, row);
        CursorText = Loc.Format("FixLayer_CursorText", column, row);
        OverlayChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetHoverFootprint(PixelRect? rect)
    {
        if (HoverFootprint != rect)
        {
            HoverFootprint = rect;
            OverlayChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SetRectanglePreview(int column, int row)
    {
        if (_rectAnchor is not { } a)
        {
            return;
        }

        var (left, top) = (Math.Min(a.Column, column), Math.Min(a.Row, row));
        RectanglePreview = new PixelRect(left * Size, top * Size, (Math.Abs(column - a.Column) + 1) * Size, (Math.Abs(row - a.Row) + 1) * Size);
        OverlayChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>True when the cell is inside <see cref="VisibleArea"/>.</summary>
    public static bool IsDisplayed(int column, int row) =>
        column * Size >= VisibleArea.X && (column + 1) * Size <= VisibleArea.X + VisibleArea.Width
        && row * Size >= VisibleArea.Y && (row + 1) * Size <= VisibleArea.Y + VisibleArea.Height;

    private static PixelRect ClipToGrid(PixelRect r) =>
        new(r.X, r.Y, Math.Min(r.Width, FixLayerPictures.GridWidth - r.X), Math.Min(r.Height, FixLayerPictures.GridHeight - r.Y));

    private static bool TryGetCell(int x, int y, out int column, out int row)
    {
        (column, row) = (FloorDiv(x, Size), FloorDiv(y, Size));
        return FixLayerEditing.Contains(column, row);
    }

    private static int FloorDiv(int a, int b) => (int)Math.Floor(a / (double)b);

    private void SyncFromProject()
    {
        _syncing = true;
        try
        {
            _settings = FixEditorSettings.Read(Project);
            FillTile = _settings.ResolveFillTile(Project.Fix);
            OnPropertyChanged(nameof(FillTileText));
            OnPropertyChanged(nameof(Settings));
            var exportFill = FixEditorSettings.ExportFillTile(Project.Fix);
            FillTileWarning = exportFill == FillTile ? null : Loc.Format("FixLayer_FillTileMismatch", FixHex.Format(exportFill));
            if (!FixHex.TryParseOffset(TextOffsetText, out var offset) || offset != _settings.Text.Offset)
            {
                TextOffsetText = FixHex.FormatOffset(_settings.Text.Offset);
                TextOffsetError = false;
            }

            TextStep = _settings.Text.Step;
            SpaceIsFill = _settings.Text.SpaceIsFill;
            if (!FixTextMapping.TryParseOverrides(OverridesText, out var current, out _)
                || _settings.Text != _settings.Text with { Overrides = current })
            {
                OverridesText = _settings.Text.FormatOverrides();
                OverridesError = null;
            }

            UseBiosTiles = Project.Fix.Source == FixSource.Bios;
            foreach (var slot in Palettes)
            {
                slot.Refresh(Project);
            }

            SyncScenes();
        }
        finally
        {
            _syncing = false;
        }
    }

    private void SyncScenes()
    {
        if (Scenes.SequenceEqual(Project.Scenes))
        {
            return;
        }

        var selected = UnderlayScene;
        Scenes.Clear();
        foreach (var scene in Project.Scenes)
        {
            Scenes.Add(scene);
        }

        UnderlayScene = selected is not null && Project.Scenes.Contains(selected) ? selected : Project.Scenes.FirstOrDefault();
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        SyncFromProject();
        if (ShowSprites && (e.Scope & (DocumentChangeScope.Scenes | DocumentChangeScope.Objects | DocumentChangeScope.Palettes | DocumentChangeScope.Metadata)) != 0)
        {
            ScheduleUnderlay();
        }

        Render();
    }

    private async Task LoadRomAsync()
    {
        var game = Project.GameCode.Trim();
        if (game.Length == 0)
        {
            RomWarning = Loc.Get("FixLayer_NoGame");
            return;
        }

        try
        {
            var result = await _roms.GetAsync(game, null, _cts.Token);
            if (_disposed)
            {
                return;
            }

            _romSet = result.Set;
            RomWarning = result.Succeeded ? null : Loc.Format("Capture_NoRom", result.Error ?? string.Empty);
            RebuildUnderlay();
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
}
