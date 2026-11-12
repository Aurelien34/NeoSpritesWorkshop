using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>An object of the scene in the object list of the scene document (and the unit of the selection).</summary>
public sealed partial class SceneObjectViewModel : ObservableObject
{
    private readonly SceneDocumentViewModel _owner;
    private bool _silent;

    internal SceneObjectViewModel(SpriteObject obj, SceneDocumentViewModel owner)
    {
        Object = obj;
        _owner = owner;
    }

    public SpriteObject Object { get; }

    /// <summary>Position in the scene (emission order: 0 = drawn first, at the back).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DisplayName))]
    public partial int Index { get; internal set; }

    /// <summary>Name, or the index used as label at export when the object has no name.</summary>
    public string DisplayName => string.IsNullOrEmpty(Object.Name) ? Loc.Format("Scene_UnnamedObject", Index) : Object.Name;

    public string PositionText => string.Create(CultureInfo.InvariantCulture, $"{Object.X}, {Object.Y}");

    public string SizeText
    {
        get
        {
            var b = ScenePreview.GetBounds(Object);
            return string.Create(CultureInfo.InvariantCulture, $"{b.Width}×{b.Height}");
        }
    }

    public string ColumnsText => Loc.Format("Scene_Columns", Object.Columns.Count);

    /// <summary>Palette ids used by the tiles ("pal 3, 4").</summary>
    public string PalettesText
    {
        get
        {
            var ids = new SortedSet<int>();
            foreach (var column in Object.Columns)
            {
                foreach (var tile in column.Tiles)
                {
                    ids.Add(tile.PaletteId);
                }
            }

            return Loc.Format("Scene_Palettes", string.Join(", ", ids.Take(6)) + (ids.Count > 6 ? "…" : string.Empty));
        }
    }

    /// <summary>Hidden in the editor (still exported). Setting it runs an undoable command.</summary>
    public bool IsHidden
    {
        get => Object.Hidden;
        set
        {
            if (value != Object.Hidden)
            {
                _owner.SetHidden([this], value);
            }
        }
    }

    /// <summary>Locked: not selectable or movable on the canvas. Setting it runs an undoable command.</summary>
    public bool IsLocked
    {
        get => Object.Locked;
        set
        {
            if (value != Object.Locked)
            {
                _owner.SetLocked([this], value);
            }
        }
    }

    /// <summary>Selected in the document (two-way with the list).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Small crisp image of the object (rendered in the background), null until ready or without ROM.</summary>
    [ObservableProperty]
    public partial PixelBuffer? Thumbnail { get; set; }

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; } = string.Empty;

    /// <summary>Content of the thumbnail (columns, zooms, size), to render it again only when it changed.</summary>
    internal int ThumbnailKey { get; set; }

    internal static int ComputeThumbnailKey(SpriteObject obj)
    {
        var hash = new HashCode();
        hash.Add(obj.ShrinkV);
        hash.Add(obj.Size);
        foreach (var column in obj.Columns)
        {
            hash.Add(column.ShrinkH);
            foreach (var tile in column.Tiles)
            {
                hash.Add(tile);
            }
        }

        return hash.ToHashCode();
    }

    /// <summary>The object changed in the model: refreshes the texts.</summary>
    internal void Refresh() => OnPropertyChanged(string.Empty);

    internal void SetSelectedSilently(bool value)
    {
        _silent = true;
        try
        {
            IsSelected = value;
        }
        finally
        {
            _silent = false;
        }
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (!_silent)
        {
            _owner.OnItemSelectionChanged(this);
        }
    }
}
