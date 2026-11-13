using CommunityToolkit.Mvvm.ComponentModel;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>One of the 16 hardware fix palettes in the list of the fix layer editor.</summary>
public sealed partial class FixPaletteSlotViewModel(int slot) : ObservableObject
{
    public int Slot { get; } = slot;

    /// <summary>"0" to "15".</summary>
    public string Label => Slot.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Id of the project palette used by the slot.</summary>
    [ObservableProperty]
    public partial int PaletteId { get; private set; }

    /// <summary>"#3 name" (palette id and name).</summary>
    [ObservableProperty]
    public partial string Description { get; private set; } = string.Empty;

    /// <summary>The 16 colors (16 × 1 pixels, color 0 drawn opaque).</summary>
    [ObservableProperty]
    public partial PixelBuffer Swatch { get; private set; } = new(Palette.Size, 1);

    internal void Refresh(NeoProject project)
    {
        PaletteId = project.Fix.GetPaletteId(Slot);
        var palette = Palette.Black;
        string? name = null;
        if (project.Palettes.TryGetById(PaletteId, out var entry))
        {
            palette = entry!.Palette;
            name = entry.Name;
        }

        Description = name is { Length: > 0 } ? $"#{PaletteId} {name}" : $"#{PaletteId}";
        var swatch = new PixelBuffer(Palette.Size, 1);
        for (var i = 0; i < Palette.Size; i++)
        {
            swatch[i, 0] = palette.Argb[i] | 0xFF000000;
        }

        if (!swatch.Pixels.AsSpan().SequenceEqual(Swatch.Pixels))
        {
            Swatch = swatch;
        }
    }
}
