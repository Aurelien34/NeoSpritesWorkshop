using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Zoom section of the scene inspector (T24, view <c>Views/Scene/ZoomEditorView</c>): zoom V slider (0–255, every
/// selected object), zoom H slider per column (0–15, one object), "same zoom H for all columns", effective size and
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

        UpdateSizeText();
        Changed();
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

        _updating = true;
        try
        {
            foreach (var c in Columns)
            {
                c.ShrinkH = column.ShrinkH;
            }
        }
        finally
        {
            _updating = false;
        }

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
