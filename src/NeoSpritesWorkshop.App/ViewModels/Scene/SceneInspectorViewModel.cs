using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Inspector of the scene document: name, X, Y, zoom V, hidden, locked of the selected objects (several objects: a mixed
/// value shows empty and an edit applies to all of them), animation type of their tiles, zoom H per column and the
/// "Tiles" grid (columns × tiles) with the palette, flips and animation of the selected tile (one object).
/// Every edit is one undoable command (a <see cref="CompositeCommand"/> for several objects).
/// The zoom sliders with live preview and the hardware height are T24's (<c>Views/Scene/Zoom*</c>).
/// </summary>
public sealed partial class SceneInspectorViewModel : ObservableObject
{
    private readonly SceneDocumentViewModel _document;
    private bool _updating;
    private (int Column, int Row)? _selectedCell;

    internal SceneInspectorViewModel(SceneDocumentViewModel document)
    {
        _document = document;
        Zoom = new ZoomEditorViewModel(document);
    }

    /// <summary>T24: zoom sliders, effective size and hardware height (<c>Views/Scene/ZoomEditorView</c>).</summary>
    public ZoomEditorViewModel Zoom { get; }

    private IReadOnlyList<SpriteObject> Selection => [.. _document.SelectedObjects.Select(s => s.Object)];

    private SpriteObject? Single => _document.SelectedObjects.Count == 1 ? _document.SelectedObjects[0].Object : null;

    [ObservableProperty]
    public partial bool HasSelection { get; private set; }

    [ObservableProperty]
    public partial bool IsSingle { get; private set; }

    /// <summary>"3 objects selected", or the scene summary without selection.</summary>
    [ObservableProperty]
    public partial string Header { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? Name { get; set; }

    [ObservableProperty]
    public partial decimal? X { get; set; }

    [ObservableProperty]
    public partial decimal? Y { get; set; }

    /// <summary>Vertical zoom (shrink) 0–255, shared by the columns of an object.</summary>
    [ObservableProperty]
    public partial decimal? ShrinkV { get; set; }

    /// <summary>Hidden (null: mixed).</summary>
    [ObservableProperty]
    public partial bool? Hidden { get; set; }

    /// <summary>Locked (null: mixed).</summary>
    [ObservableProperty]
    public partial bool? Locked { get; set; }

    /// <summary>Animation type of every tile of the selection (null: mixed).</summary>
    [ObservableProperty]
    public partial AutoAnim? Animation { get; set; }

    public IReadOnlyList<AutoAnim> AnimationChoices { get; } = [AutoAnim.None, AutoAnim.TwoBit, AutoAnim.ThreeBit];

    /// <summary>Read-only summary: size in pixels, columns, tiles, hardware height, palettes, origin.</summary>
    [ObservableProperty]
    public partial string? Details { get; private set; }

    /// <summary>Columns of the selected object (one object only).</summary>
    public ObservableCollection<SceneColumnViewModel> Columns { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedTile))]
    public partial SceneTileCellViewModel? SelectedTile { get; private set; }

    public bool HasSelectedTile => SelectedTile is not null;

    /// <summary>Palette ids of the project (tile palette choices).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<int> PaletteIds { get; private set; } = [];

    [ObservableProperty]
    public partial int? TilePalette { get; set; }

    [ObservableProperty]
    public partial bool TileFlipH { get; set; }

    [ObservableProperty]
    public partial bool TileFlipV { get; set; }

    [ObservableProperty]
    public partial AutoAnim TileAnimation { get; set; }

    /// <summary>Tile number of the selected tile, hexadecimal.</summary>
    [ObservableProperty]
    public partial string? TileNumber { get; set; }

    /// <summary>Reloads the values from the selection and the model (selection change, document change).</summary>
    public void Update()
    {
        _updating = true;
        try
        {
            var selection = Selection;
            HasSelection = selection.Count > 0;
            IsSingle = selection.Count == 1;
            Header = selection.Count switch
            {
                0 => Loc.Format("Scene_InspectorNoSelection", _document.Scene.Objects.Count),
                1 => _document.SelectedObjects[0].DisplayName,
                _ => Loc.Format("Scene_InspectorMultiple", selection.Count),
            };
            Name = IsSingle ? selection[0].Name : null;
            X = Common(selection, o => o.X);
            Y = Common(selection, o => o.Y);
            ShrinkV = Common(selection, o => o.ShrinkV);
            Hidden = CommonBool(selection, o => o.Hidden);
            Locked = CommonBool(selection, o => o.Locked);
            Animation = CommonAnimation(selection);
            Details = Single is { } single ? Describe(single) : null;
            PaletteIds = [.. _document.Project.Palettes.Select(p => p.Id)];
            UpdateColumns();
            Zoom.Update();
        }
        finally
        {
            _updating = false;
        }
    }

    private void UpdateColumns()
    {
        Columns.Clear();
        SelectedTile = null;
        if (Single is not { } obj)
        {
            _selectedCell = null;
            return;
        }

        for (var c = 0; c < obj.Columns.Count; c++)
        {
            var column = new SceneColumnViewModel(this, c, obj.Columns[c].ShrinkH);
            for (var t = 0; t < obj.Columns[c].Tiles.Count; t++)
            {
                var cell = new SceneTileCellViewModel(c, t, obj.Columns[c].Tiles[t], t < obj.EffectiveSize);
                column.Tiles.Add(cell);
                if (_selectedCell == (c, t))
                {
                    cell.IsSelected = true;
                    SelectedTile = cell;
                }
            }

            Columns.Add(column);
        }

        if (SelectedTile is null)
        {
            _selectedCell = null;
        }

        LoadTile();
    }

    /// <summary>Selects a cell of the "Tiles" grid.</summary>
    [RelayCommand]
    private void SelectTile(SceneTileCellViewModel? cell)
    {
        if (SelectedTile is not null)
        {
            SelectedTile.IsSelected = false;
        }

        SelectedTile = cell;
        _selectedCell = cell is null ? null : (cell.Column, cell.Row);
        if (cell is not null)
        {
            cell.IsSelected = true;
        }

        _updating = true;
        try
        {
            LoadTile();
        }
        finally
        {
            _updating = false;
        }
    }

    private void LoadTile()
    {
        var tile = SelectedTile?.Tile;
        TilePalette = tile?.PaletteId;
        TileFlipH = tile?.FlipH ?? false;
        TileFlipV = tile?.FlipV ?? false;
        TileAnimation = tile?.Anim ?? AutoAnim.None;
        TileNumber = tile is null ? null : FormatTile(tile.Tile);
    }

    internal static string FormatTile(uint tile) => tile.ToString("X5", CultureInfo.InvariantCulture);

    // ----- Edits ------------------------------------------------------------------------------

    partial void OnNameChanged(string? value)
    {
        if (_updating || Single is not { } obj)
        {
            return;
        }

        var name = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (name != obj.Name)
        {
            _document.UndoStack.Execute(new SetObjectPropertiesCommand(obj, SpriteObjectProperties.From(obj) with { Name = name }));
        }
    }

    partial void OnXChanged(decimal? value)
    {
        if (!_updating && value is { } v)
        {
            var x = (int)v;
            EditProperties(o => o.X != x, p => p with { X = x });
        }
    }

    partial void OnYChanged(decimal? value)
    {
        if (!_updating && value is { } v)
        {
            var y = (int)v;
            EditProperties(o => o.Y != y, p => p with { Y = y });
        }
    }

    partial void OnShrinkVChanged(decimal? value)
    {
        if (!_updating && value is { } v)
        {
            var shrink = (byte)Math.Clamp((int)v, 0, 255);
            EditProperties(o => o.ShrinkV != shrink, p => p with { ShrinkV = shrink });
        }
    }

    partial void OnHiddenChanged(bool? value)
    {
        if (!_updating && value is { } hidden)
        {
            _document.SetHidden(_document.SelectedObjects.ToList(), hidden);
        }
    }

    partial void OnLockedChanged(bool? value)
    {
        if (!_updating && value is { } locked)
        {
            _document.SetLocked(_document.SelectedObjects.ToList(), locked);
        }
    }

    partial void OnAnimationChanged(AutoAnim? value)
    {
        if (_updating || value is not { } anim)
        {
            return;
        }

        var commands = new List<IDocumentCommand>();
        foreach (var obj in Selection)
        {
            if (obj.Columns.Any(c => c.Tiles.Any(t => t.Anim != anim)))
            {
                var columns = obj.Columns.Select(c =>
                {
                    var copy = c.Clone();
                    for (var i = 0; i < copy.Tiles.Count; i++)
                    {
                        copy.Tiles[i] = copy.Tiles[i] with { Anim = anim };
                    }

                    return copy;
                });
                commands.Add(new SetColumnsCommand(obj, columns));
            }
        }

        _document.Execute(commands, "Edit animation");
    }

    internal void SetColumnShrinkH(int column, byte shrinkH)
    {
        if (_updating || Single is not { } obj || column >= obj.Columns.Count || obj.Columns[column].ShrinkH == shrinkH)
        {
            return;
        }

        var copy = obj.Columns[column].Clone();
        copy.ShrinkH = shrinkH;
        _document.UndoStack.Execute(SetColumnsCommand.ForColumn(obj, column, copy));
    }

    partial void OnTilePaletteChanged(int? value)
    {
        if (value is { } id)
        {
            EditTile(t => t with { PaletteId = id });
        }
    }

    partial void OnTileFlipHChanged(bool value) => EditTile(t => t with { FlipH = value });

    partial void OnTileFlipVChanged(bool value) => EditTile(t => t with { FlipV = value });

    partial void OnTileAnimationChanged(AutoAnim value) => EditTile(t => t with { Anim = value });

    partial void OnTileNumberChanged(string? value)
    {
        if (value is not null && uint.TryParse(value.Trim().TrimStart('$'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var tile) && tile <= 0xFFFFF)
        {
            EditTile(t => t with { Tile = tile });
        }
    }

    private void EditTile(Func<SpriteTileRef, SpriteTileRef> change)
    {
        if (_updating || Single is not { } obj || SelectedTile is not { } cell
            || cell.Column >= obj.Columns.Count || cell.Row >= obj.Columns[cell.Column].Tiles.Count)
        {
            return;
        }

        var column = obj.Columns[cell.Column].Clone();
        var tile = change(column.Tiles[cell.Row]);
        if (tile == column.Tiles[cell.Row])
        {
            return;
        }

        column.Tiles[cell.Row] = tile;
        _document.UndoStack.Execute(SetColumnsCommand.ForColumn(obj, cell.Column, column));
    }

    private void EditProperties(Func<SpriteObject, bool> needsChange, Func<SpriteObjectProperties, SpriteObjectProperties> change) =>
        _document.EditProperties(_document.SelectedObjects, needsChange, change, "Edit objects");

    // ----- Helpers ----------------------------------------------------------------------------

    private static decimal? Common(IReadOnlyList<SpriteObject> objects, Func<SpriteObject, int> value)
    {
        if (objects.Count == 0)
        {
            return null;
        }

        var first = value(objects[0]);
        return objects.All(o => value(o) == first) ? first : null;
    }

    private static bool? CommonBool(IReadOnlyList<SpriteObject> objects, Func<SpriteObject, bool> value)
    {
        if (objects.Count == 0)
        {
            return false;
        }

        var first = value(objects[0]);
        return objects.All(o => value(o) == first) ? first : null;
    }

    private static AutoAnim? CommonAnimation(IReadOnlyList<SpriteObject> objects)
    {
        AutoAnim? common = null;
        foreach (var obj in objects)
        {
            foreach (var column in obj.Columns)
            {
                foreach (var tile in column.Tiles)
                {
                    if (common is null)
                    {
                        common = tile.Anim;
                    }
                    else if (common != tile.Anim)
                    {
                        return null;
                    }
                }
            }
        }

        return common;
    }

    private static string Describe(SpriteObject obj)
    {
        var bounds = ScenePreview.GetBounds(obj);
        var tiles = obj.Columns.Count == 0 ? 0 : obj.Columns[0].Tiles.Count;
        var palettes = obj.Columns.SelectMany(c => c.Tiles).Select(t => t.PaletteId).Distinct().Order();
        var text = Loc.Format("Scene_InspectorDetails", bounds.Width, bounds.Height, obj.Columns.Count, tiles, obj.EffectiveSize, string.Join(", ", palettes));
        if (obj.Source is { } source)
        {
            text += Environment.NewLine + Loc.Format("Scene_InspectorSource", source.Capture ?? "—", source.Sprite?.ToString(CultureInfo.InvariantCulture) ?? "—");
        }

        return text;
    }
}

/// <summary>A column of the selected object in the inspector: zoom H and its tiles.</summary>
public sealed partial class SceneColumnViewModel : ObservableObject
{
    private readonly SceneInspectorViewModel _owner;

    internal SceneColumnViewModel(SceneInspectorViewModel owner, int index, byte shrinkH)
    {
        _owner = owner;
        Index = index;
        _shrinkH = shrinkH;
    }

    public int Index { get; }

    public string Header => Loc.Format("Scene_ColumnHeader", Index);

    private decimal? _shrinkH;

    /// <summary>Horizontal zoom (shrink) 0–15 of the column.</summary>
    public decimal? ShrinkH
    {
        get => _shrinkH;
        set
        {
            if (SetProperty(ref _shrinkH, value) && value is { } v)
            {
                _owner.SetColumnShrinkH(Index, (byte)Math.Clamp((int)v, 0, 15));
            }
        }
    }

    public ObservableCollection<SceneTileCellViewModel> Tiles { get; } = [];
}

/// <summary>A tile of the "Tiles" grid of the inspector.</summary>
public sealed partial class SceneTileCellViewModel : ObservableObject
{
    internal SceneTileCellViewModel(int column, int row, SpriteTileRef tile, bool withinSize)
    {
        Column = column;
        Row = row;
        Tile = tile;
        IsWithinSize = withinSize;
    }

    public int Column { get; }

    public int Row { get; }

    public SpriteTileRef Tile { get; }

    /// <summary>The tile is inside the hardware height (D11: tiles beyond are read only with a vertical zoom).</summary>
    public bool IsWithinSize { get; }

    /// <summary>Tile number (hex) and flags: H/V flips, A2/A3 animation.</summary>
    public string Text => SceneInspectorViewModel.FormatTile(Tile.Tile);

    public string Flags =>
        string.Concat(
            "p", Tile.PaletteId.ToString(CultureInfo.InvariantCulture),
            Tile.FlipH ? " H" : string.Empty,
            Tile.FlipV ? " V" : string.Empty,
            Tile.Anim switch { AutoAnim.TwoBit => " A2", AutoAnim.ThreeBit => " A3", _ => string.Empty });

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
