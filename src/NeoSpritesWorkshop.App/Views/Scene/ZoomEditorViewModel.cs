using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Zoom section of the scene inspector (T24, view <c>Views/Scene/ZoomEditorView</c>): zoom V slider (0–255, every
/// selected object), zoom H slider per column (0–15, one object), or one slider for every column (same zoom H, or a total width spread progressively, <see cref="ZoomHMode"/>), effective size and
/// hardware height (<see cref="SpriteObject.Size"/>, D11).
/// While a slider is dragged (<see cref="BeginGesture"/> … <see cref="EndGesture"/>) the value is previewed by patching
/// SCB2 in the built VRAM (<see cref="ScenePreview.ApplyZoom"/>, no compilation); the model changes once, on release,
/// with a single undoable command. A value set outside a gesture (keyboard, numeric box) is committed at once.
/// </summary>
public sealed partial class ZoomEditorViewModel : ObservableObject
{
    private readonly SceneDocumentViewModel _document;
    private bool _updating;
    private bool _inGesture;
    private bool _previewing;
    private bool _cancelled;

    internal ZoomEditorViewModel(SceneDocumentViewModel document) => _document = document;

    private IReadOnlyList<SpriteObject> Selection => [.. _document.SelectedObjects.Select(s => s.Object)];

    private SpriteObject? Single => _document.SelectedObjects.Count == 1 ? _document.SelectedObjects[0].Object : null;

    [ObservableProperty]
    public partial bool HasSelection { get; private set; }

    [ObservableProperty]
    public partial bool IsSingle { get; private set; }

    /// <summary>Vertical zoom 0–255 (several objects with different values: the first one's, see <see cref="IsShrinkVMixed"/>).</summary>
    [ObservableProperty]
    public partial int ShrinkV { get; set; }

    [ObservableProperty]
    public partial bool IsShrinkVMixed { get; private set; }

    /// <summary>Zoom H of each column of the selected object.</summary>
    public ObservableCollection<ZoomColumnViewModel> Columns { get; } = [];

    /// <summary>
    /// How the zoom H sliders drive the columns. A view preference kept across selections; switching mode changes
    /// nothing in the model, only moving the slider of the new mode does.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPerColumnMode), nameof(IsUniformMode), nameof(IsProgressiveMode))]
    public partial ZoomHMode ZoomHMode { get; set; }

    public bool IsPerColumnMode
    {
        get => ZoomHMode == ZoomHMode.PerColumn;
        set { if (value) { ZoomHMode = ZoomHMode.PerColumn; } }
    }

    public bool IsUniformMode
    {
        get => ZoomHMode == ZoomHMode.Uniform;
        set { if (value) { ZoomHMode = ZoomHMode.Uniform; } }
    }

    public bool IsProgressiveMode
    {
        get => ZoomHMode == ZoomHMode.Progressive;
        set { if (value) { ZoomHMode = ZoomHMode.Progressive; } }
    }

    /// <summary>Uniform mode: zoom H 0–15 of every column (column 0's value until moved).</summary>
    [ObservableProperty]
    public partial int AllShrinkH { get; set; } = 15;

    /// <summary>"16 px" for <see cref="AllShrinkH"/>.</summary>
    public string AllWidthText => FormattableString.Invariant($"{AllShrinkH + 1} px");

    /// <summary>Progressive mode: width of the whole object in pixels, from 1 to 16 per column (see <see cref="DistributeWidth"/>).</summary>
    [ObservableProperty]
    public partial int TotalWidth { get; set; }

    /// <summary>Smallest <see cref="TotalWidth"/>: one pixel per column.</summary>
    [ObservableProperty]
    public partial int TotalWidthMin { get; private set; }

    /// <summary>Largest <see cref="TotalWidth"/>: 16 pixels per column.</summary>
    [ObservableProperty]
    public partial int TotalWidthMax { get; private set; }

    /// <summary>"40 px" for <see cref="TotalWidth"/>.</summary>
    public string TotalWidthText => FormattableString.Invariant($"{TotalWidth} px");

    /// <summary>"80 × 32 px" and the graphics height at the current zoom V (one object).</summary>
    [ObservableProperty]
    public partial string? EffectiveSizeText { get; private set; }

    /// <summary>Hardware height in tiles (SCB3 size, 1–32): <see cref="SpriteObject.EffectiveSize"/>.</summary>
    [ObservableProperty]
    public partial decimal? HardwareHeight { get; set; }

    /// <summary>"Tiles per column: 3" (the hardware height may differ, D11).</summary>
    [ObservableProperty]
    public partial string? TileCountText { get; private set; }

    /// <summary>The object has an explicit <see cref="SpriteObject.Size"/> different from its tile count.</summary>
    [ObservableProperty]
    public partial bool HasExplicitHeight { get; private set; }

    /// <summary>A slider gesture is in progress.</summary>
    public bool IsInGesture => _inGesture;

    /// <summary>Reloads the values from the selection and the model (cancels a preview).</summary>
    public void Update()
    {
        if (_inGesture)
        {
            return; // reloaded after the release (the commit refreshes the document)
        }

        _updating = true;
        try
        {
            var selection = Selection;
            HasSelection = selection.Count > 0;
            IsSingle = selection.Count == 1;
            ShrinkV = selection.Count > 0 ? selection[0].ShrinkV : 255;
            IsShrinkVMixed = selection.Any(o => o.ShrinkV != ShrinkV);
            Columns.Clear();
            if (Single is { } obj)
            {
                for (var c = 0; c < obj.Columns.Count; c++)
                {
                    Columns.Add(new ZoomColumnViewModel(this, c, obj.Columns[c].ShrinkH));
                }

                AllShrinkH = Columns.Count > 0 ? Columns[0].ShrinkH : 15;
                TotalWidthMin = Columns.Count;
                TotalWidthMax = Columns.Count * 16;
                TotalWidth = Columns.Sum(c => c.ShrinkH + 1);

                HardwareHeight = obj.EffectiveSize;
                HasExplicitHeight = obj.Size is { } size && size != TileCount(obj);
                TileCountText = Loc.Format("Zoom_TileCount", TileCount(obj));
            }
            else
            {
                HardwareHeight = null;
                HasExplicitHeight = false;
                TileCountText = null;
            }

            UpdateSizeText();
        }
        finally
        {
            _updating = false;
        }
    }

    private static int TileCount(SpriteObject obj) => obj.Columns.Count > 0 ? obj.Columns[0].Tiles.Count : 0;

    /// <summary>Effective size in pixels of an object with these zooms (width: Σ (zoom H + 1); height: display window).</summary>
    public static (int Width, int Height, int GraphicsHeight) ComputeSize(SpriteObject obj, int shrinkV, IReadOnlyList<int> shrinkH)
    {
        ArgumentNullException.ThrowIfNull(obj);
        ArgumentNullException.ThrowIfNull(shrinkH);
        var width = shrinkH.Sum(h => h + 1);
        var size = obj.EffectiveSize;
        var height = size <= 0 ? 0 : size >= 32 ? 512 : size * 16;

        // The L0 table keeps zoom V + 1 lines out of 256 (neogeo-hardware.md §5): the graphics of the column shrink in proportion.
        var graphics = (int)Math.Round(TileCount(obj) * 16 * (shrinkV + 1) / 256.0, MidpointRounding.AwayFromZero);
        return (width, height, graphics);
    }

    private void UpdateSizeText()
    {
        if (Single is not { } obj)
        {
            EffectiveSizeText = null;
            return;
        }

        var (w, h, g) = ComputeSize(obj, ShrinkV, [.. Columns.Select(c => c.ShrinkH)]);
        EffectiveSizeText = Loc.Format("Zoom_EffectiveSize", w, h, g);
    }

    // ----- Gestures ----------------------------------------------------------------------------

    /// <summary>A slider drag starts: following value changes are previewed only.</summary>
    public void BeginGesture()
    {
        _inGesture = true;
    }

    /// <summary>The slider is released: the previewed values are committed in one undoable command.</summary>
    public void EndGesture()
    {
        if (_cancelled)
        {
            _cancelled = false;
            Update();
            return;
        }

        if (!_inGesture)
        {
            return;
        }

        _inGesture = false;
        if (_previewing)
        {
            Commit();
        }
    }

    /// <summary>Restores the model's zooms in the preview (Escape, lost capture).</summary>
    public void CancelGesture()
    {
        if (!_inGesture)
        {
            return;
        }

        // The slider may keep the pointer until the release: its moves are ignored until then.
        _inGesture = false;
        _cancelled = true;
        if (_previewing)
        {
            _previewing = false;
            foreach (var obj in Selection)
            {
                _document.Preview.ApplyZoom(obj, obj.ShrinkV);
            }

            _document.Render();
        }

        Update();
    }

    /// <summary>Patches the preview again after a rebuild of the scene during a gesture.</summary>
    internal void ReapplyPreview()
    {
        if (_previewing)
        {
            ApplyPreview();
        }
    }

    partial void OnShrinkVChanged(int value)
    {
        if (_updating)
        {
            return;
        }

        IsShrinkVMixed = false;
        UpdateSizeText();
        Changed();
    }

    internal void OnColumnChanged()
    {
        if (_updating)
        {
            return;
        }

        SetColumns([.. Columns.Select(c => c.ShrinkH)]); // refreshes the uniform and progressive sliders
        UpdateSizeText();
        Changed();
    }

    partial void OnAllShrinkHChanged(int value)
    {
        OnPropertyChanged(nameof(AllWidthText));
        if (_updating)
        {
            return;
        }

        SetColumns([.. Columns.Select(_ => Math.Clamp(value, 0, 15))]);
        UpdateSizeText();
        Changed();
    }

    partial void OnTotalWidthChanged(int value)
    {
        OnPropertyChanged(nameof(TotalWidthText));
        if (_updating || Columns.Count == 0)
        {
            return;
        }

        SetColumns(DistributeWidth(value, Columns.Count));
        UpdateSizeText();
        Changed();
    }

    /// <summary>
    /// Zoom H of <paramref name="columns"/> columns whose widths add up to <paramref name="totalWidth"/> pixels (clamped
    /// to 1–16 per column): each column gets ⌊W/N⌋ or ⌈W/N⌉ pixels, the extra pixels spread evenly and centred (3 columns,
    /// 40 px → 13/14/13), so the object grows one pixel per step.
    /// </summary>
    public static int[] DistributeWidth(int totalWidth, int columns)
    {
        if (columns <= 0)
        {
            return [];
        }

        var width = Math.Clamp(totalWidth, columns, columns * 16);
        var baseWidth = width / columns;
        var extra = width % columns;
        var result = new int[columns];
        for (var i = 0; i < columns; i++)
        {
            // Rounded positions of the extra pixels: column i gets one when the rounded count goes up across it.
            var before = ((2 * i * extra) + columns) / (2 * columns);
            var after = ((2 * (i + 1) * extra) + columns) / (2 * columns);
            result[i] = baseWidth + (after - before) - 1;
        }

        return result;
    }

    /// <summary>Sets the zoom H of every column and the single-slider values, without committing (the caller previews or commits).</summary>
    private void SetColumns(IReadOnlyList<int> shrinkH)
    {
        _updating = true;
        try
        {
            for (var i = 0; i < Columns.Count && i < shrinkH.Count; i++)
            {
                Columns[i].ShrinkH = shrinkH[i];
            }

            if (Columns.Count > 0)
            {
                AllShrinkH = Columns[0].ShrinkH;
            }

            TotalWidth = Columns.Sum(c => c.ShrinkH + 1);
        }
        finally
        {
            _updating = false;
        }
    }

    private void Changed()
    {
        if (_cancelled)
        {
            return;
        }

        if (_inGesture)
        {
            _previewing = true;
            ApplyPreview();
        }
        else
        {
            Commit();
        }
    }

    private void ApplyPreview()
    {
        var single = Single;
        IReadOnlyList<byte>? columns = single is null ? null : [.. Columns.Select(c => (byte)c.ShrinkH)];
        var v = (byte)Math.Clamp(ShrinkV, 0, 255);
        foreach (var obj in Selection)
        {
            _document.Preview.ApplyZoom(obj, v, ReferenceEquals(obj, single) ? columns : null);
        }

        _document.Render();
    }

    /// <summary>Writes the zooms shown to the model: one command (a composite for several objects or columns).</summary>
    private void Commit()
    {
        _previewing = false;
        var v = (byte)Math.Clamp(ShrinkV, 0, 255);
        var commands = new List<IDocumentCommand>();
        foreach (var obj in Selection)
        {
            if (obj.ShrinkV != v)
            {
                commands.Add(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { ShrinkV = v }));
            }
        }

        if (Single is { } single && Columns.Count == single.Columns.Count
            && Columns.Any(c => single.Columns[c.Index].ShrinkH != c.ShrinkH))
        {
            commands.Add(new SetColumnsCommand(single, Columns.Select(c =>
            {
                var copy = single.Columns[c.Index].Clone();
                copy.ShrinkH = (byte)c.ShrinkH;
                return copy;
            })));
        }

        if (commands.Count > 0)
        {
            _document.Execute(commands, "Edit zoom");
        }
    }

    // ----- Commands ----------------------------------------------------------------------------

    /// <summary>Gives every column the zoom H of <paramref name="column"/> (default: column 0), one undo step.</summary>
    [RelayCommand]
    private void ApplyShrinkHToAll(ZoomColumnViewModel? column)
    {
        column ??= Columns.FirstOrDefault();
        if (column is null || Columns.All(c => c.ShrinkH == column.ShrinkH))
        {
            return;
        }

        SetColumns([.. Columns.Select(_ => column.ShrinkH)]);
        UpdateSizeText();
        Commit();
    }

    partial void OnHardwareHeightChanged(decimal? value)
    {
        if (_updating || value is not { } v || Single is not { } obj)
        {
            return;
        }

        var height = Math.Clamp((int)v, 1, 32);

        // Same as the tile count: no explicit size (D11, the v2 file keeps no "size" member).
        int? size = height == TileCount(obj) ? null : height;
        if (size != obj.Size)
        {
            _document.UndoStack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { Size = size }));
        }
    }

    /// <summary>Removes the explicit hardware height (back to the tile count of the columns).</summary>
    [RelayCommand]
    private void ResetHardwareHeight()
    {
        if (Single is { Size: not null } obj)
        {
            _document.UndoStack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { Size = null }));
        }
    }
}

/// <summary>How the zoom H sliders of <see cref="ZoomEditorViewModel"/> drive the columns.</summary>
public enum ZoomHMode
{
    /// <summary>One slider per column.</summary>
    PerColumn,

    /// <summary>One slider, the same zoom H for every column.</summary>
    Uniform,

    /// <summary>One slider for the width of the whole object, spread over the columns (<see cref="ZoomEditorViewModel.DistributeWidth"/>).</summary>
    Progressive,
}

/// <summary>Zoom H of a column in <see cref="ZoomEditorViewModel"/>.</summary>
public sealed partial class ZoomColumnViewModel : ObservableObject
{
    private readonly ZoomEditorViewModel _owner;

    internal ZoomColumnViewModel(ZoomEditorViewModel owner, int index, int shrinkH)
    {
        _owner = owner;
        Index = index;
        _shrinkH = shrinkH;
    }

    public int Index { get; }

    public string Header => Loc.Format("Zoom_ColumnHeader", Index);

    private int _shrinkH;

    /// <summary>Horizontal zoom 0–15 (n → n + 1 pixels).</summary>
    public int ShrinkH
    {
        get => _shrinkH;
        set
        {
            if (SetProperty(ref _shrinkH, Math.Clamp(value, 0, 15)))
            {
                OnPropertyChanged(nameof(WidthText));
                _owner.OnColumnChanged();
            }
        }
    }

    /// <summary>"16 px".</summary>
    public string WidthText => FormattableString.Invariant($"{ShrinkH + 1} px");
}
