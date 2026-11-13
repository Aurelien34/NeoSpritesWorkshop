using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.ViewModels.Palettes;

/// <summary>One color square (palette entry or swatch of the project colors).</summary>
public sealed partial class ColorSwatchViewModel : ObservableObject
{
    public ColorSwatchViewModel(int index, NeoColor color)
    {
        Index = index;
        Color = color;
    }

    /// <summary>Index in the palette (0–15), or in the swatch list.</summary>
    public int Index { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Brush), nameof(ToolTip))]
    public partial NeoColor Color { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public IBrush Brush => new ImmutableSolidColorBrush(NeoColorPickerViewModel.ToAvalonia(Color));

    public string ToolTip => $"{Index}: {Color}";
}

/// <summary>Usage of a palette id by the project.</summary>
/// <param name="Tiles">Sprite tiles (all scenes).</param>
/// <param name="Objects">Objects with at least one such tile.</param>
/// <param name="FixSlots">Hardware fix slots.</param>
public readonly record struct PaletteUsage(int Tiles, int Objects, int FixSlots)
{
    public int Total => Tiles + FixSlots;
}

/// <summary>
/// A palette of the panel: one of the 16 hardware fix slots (<see cref="FixSlot"/> set) or a palette of the
/// project table (sprite section).
/// </summary>
public sealed partial class PaletteItemViewModel : ObservableObject
{
    public PaletteItemViewModel(int? fixSlot, int paletteId)
    {
        FixSlot = fixSlot;
        PaletteId = paletteId;
        Colors = [.. Enumerable.Range(0, Palette.Size).Select(i => new ColorSwatchViewModel(i, NeoColor.Black))];
    }

    /// <summary>Hardware fix slot (0–15), null for a sprite palette.</summary>
    public int? FixSlot { get; }

    public bool IsFix => FixSlot is not null;

    /// <summary>Palette id of the table (may change for a fix slot).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial int PaletteId { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial string? Name { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsageText))]
    public partial PaletteUsage Usage { get; set; }

    /// <summary>Identical (by value) to another palette of the table.</summary>
    [ObservableProperty]
    public partial bool IsDuplicate { get; set; }

    /// <summary>Referenced by nothing.</summary>
    public bool IsUnused => Usage.Total == 0;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public Palette Palette { get; private set; } = Palette.Black;

    public IReadOnlyList<ColorSwatchViewModel> Colors { get; }

    public string Label => FixSlot is { } slot
        ? Loc.Format("Palette_FixSlot", slot, PaletteId)
        : string.IsNullOrEmpty(Name) ? Loc.Format("Palette_SpriteId", PaletteId) : Loc.Format("Palette_SpriteIdNamed", PaletteId, Name);

    public string UsageText => FixSlot is not null
        ? (Usage.Total > 1 ? Loc.Get("Palette_FixShared") : string.Empty)
        : Loc.Format("Palette_Usage", Usage.Tiles, Usage.Objects, Usage.FixSlots);

    partial void OnUsageChanged(PaletteUsage value) => OnPropertyChanged(nameof(IsUnused));

    internal void Update(Palette palette)
    {
        Palette = palette;
        for (var i = 0; i < Palette.Size; i++)
        {
            Colors[i].Color = palette[i];
        }
    }
}
