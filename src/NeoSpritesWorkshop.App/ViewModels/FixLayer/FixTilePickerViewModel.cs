using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>
/// Tile picker of the fix layer editor: the 4096 tiles of the S-ROM or SFIX, 16 per row, drawn with the active palette.
/// Click selects a tile, a drag selects a rectangular block (pattern); "Go to" jumps to a hexadecimal tile number.
/// </summary>
public sealed partial class FixTilePickerViewModel : ObservableObject
{
    public const int Columns = FixLayerPictures.PickerColumns;
    public const int RowCount = FixLayerPictures.PickerTileCount / Columns;
    private const int Size = FixLayerPictures.TileSize;

    private int _anchor = -1;

    public FixTilePickerViewModel()
    {
        Image = new PixelBuffer(Columns * Size, RowCount * Size);
    }

    /// <summary>The sheet (128 × 2048 pixels), updated in place (see <see cref="ImageInvalidated"/>).</summary>
    public PixelBuffer Image { get; }

    /// <summary>Raised after the pixels of <see cref="Image"/> were drawn again.</summary>
    public event EventHandler? ImageInvalidated;

    /// <summary>Raised after the selection changed (overlay, pattern).</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised to scroll the sheet to a pixel rectangle (after "Go to" or the eyedropper).</summary>
    public event EventHandler<PixelRect>? RevealRequested;

    /// <summary>Top-left tile of the selection.</summary>
    public int SelectionTile { get; private set; }

    /// <summary>Selection size in tiles (1 × 1 for a single tile).</summary>
    public int SelectionWidth { get; private set; } = 1;

    public int SelectionHeight { get; private set; } = 1;

    /// <summary>The selected tile or block.</summary>
    public FixPattern Pattern => FixPattern.Block(SelectionTile, SelectionWidth, SelectionHeight, Columns);

    /// <summary>Selection in sheet pixels.</summary>
    public PixelRect SelectionRect =>
        new((SelectionTile % Columns) * Size, (SelectionTile / Columns) * Size, SelectionWidth * Size, SelectionHeight * Size);

    /// <summary>"$141" or "$141 (3 × 2)".</summary>
    public string SelectionText => SelectionWidth == 1 && SelectionHeight == 1
        ? FixHex.Format(SelectionTile)
        : Loc.Format("FixLayer_PatternText", FixHex.Format(SelectionTile), SelectionWidth, SelectionHeight);

    /// <summary>Hexadecimal tile number typed in the "Go to" box.</summary>
    [ObservableProperty]
    public partial string JumpText { get; set; } = string.Empty;

    /// <summary>True when <see cref="JumpText"/> is not a tile number.</summary>
    [ObservableProperty]
    public partial bool JumpError { get; private set; }

    /// <summary>Tile under the pointer ("$141"), or null.</summary>
    [ObservableProperty]
    public partial string? HoverText { get; private set; }

    /// <summary>Draws the sheet with <paramref name="tiles"/> (null: empty) and <paramref name="palette"/>.</summary>
    public void Render(FixTileSet? tiles, Palette palette)
    {
        FixLayerPictures.DrawPicker(Image, tiles, palette);
        ImageInvalidated?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Tile number at a sheet pixel, or -1 outside.</summary>
    public static int TileAt(int x, int y) =>
        x < 0 || y < 0 || x >= Columns * Size || y >= RowCount * Size ? -1 : (x / Size) + ((y / Size) * Columns);

    /// <summary>Selects one tile (and optionally scrolls to it).</summary>
    public void Select(int tile, bool reveal = false) => SetSelection(tile & 0xFFF, 1, 1, reveal);

    /// <summary>Selects a block of <paramref name="width"/> × <paramref name="height"/> tiles from <paramref name="tile"/> (clipped to the sheet).</summary>
    public void SelectBlock(int tile, int width, int height)
    {
        tile &= 0xFFF;
        width = Math.Clamp(width, 1, Columns - (tile % Columns));
        height = Math.Clamp(height, 1, RowCount - (tile / Columns));
        SetSelection(tile, width, height, false);
    }

    /// <summary>Left button pressed on the sheet: selects the tile and anchors a block selection.</summary>
    public void PressAt(int x, int y)
    {
        var tile = TileAt(x, y);
        _anchor = tile;
        if (tile >= 0)
        {
            Select(tile);
        }
    }

    /// <summary>Drag from the anchor: selects the block between the anchor and the tile under the pointer.</summary>
    public void DragTo(int x, int y)
    {
        if (_anchor < 0)
        {
            return;
        }

        var cx = Math.Clamp(x / Size, 0, Columns - 1);
        var cy = Math.Clamp(y < 0 ? 0 : y / Size, 0, RowCount - 1);
        var (ax, ay) = (_anchor % Columns, _anchor / Columns);
        var (left, top) = (Math.Min(ax, cx), Math.Min(ay, cy));
        SetSelection(left + (top * Columns), Math.Abs(cx - ax) + 1, Math.Abs(cy - ay) + 1, false);
    }

    public void Release() => _anchor = -1;

    public void HoverAt(int x, int y)
    {
        var tile = TileAt(x, y);
        HoverText = tile < 0 ? null : FixHex.Format(tile);
    }

    public void EndHover() => HoverText = null;

    /// <summary>"Go to" button and Enter in the box.</summary>
    [RelayCommand]
    private void GoTo() => Jump();

    /// <summary>Selects the tile typed in <see cref="JumpText"/> and scrolls to it.</summary>
    public bool Jump()
    {
        if (!FixHex.TryParseTile(JumpText, out var tile))
        {
            JumpError = true;
            return false;
        }

        JumpError = false;
        Select(tile, reveal: true);
        return true;
    }

    partial void OnJumpTextChanged(string value) => JumpError = false;

    private void SetSelection(int tile, int width, int height, bool reveal)
    {
        if (tile != SelectionTile || width != SelectionWidth || height != SelectionHeight)
        {
            (SelectionTile, SelectionWidth, SelectionHeight) = (tile, width, height);
            OnPropertyChanged(nameof(SelectionTile));
            OnPropertyChanged(nameof(SelectionText));
            OnPropertyChanged(nameof(Pattern));
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }

        if (reveal)
        {
            RevealRequested?.Invoke(this, SelectionRect);
        }
    }
}
