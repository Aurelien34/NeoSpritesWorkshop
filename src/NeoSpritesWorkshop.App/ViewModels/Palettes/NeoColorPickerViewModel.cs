using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Graphics;

namespace NeoSpritesWorkshop.App.ViewModels.Palettes;

/// <summary>A color edited by the user in the <see cref="NeoColorPickerViewModel"/>.</summary>
/// <param name="Color">New color (exact NeoGeo word, dark bit included).</param>
/// <param name="IsContinuous">True for a slider change (merged with the following ones), false for a discrete edit.</param>
public sealed record NeoColorEditedEventArgs(NeoColor Color, bool IsContinuous);

/// <summary>
/// Color picker in the native NeoGeo color space: R, G, B on 5 bits (0–31) and the dark bit, the raw word as
/// <c>$xxxx</c>, and an RGB preview converted like MAME (T01). The components and the hexadecimal text always
/// describe the same word; <see cref="ColorEdited"/> is raised for user edits only (not by <see cref="Load"/>).
/// </summary>
public sealed partial class NeoColorPickerViewModel : ObservableObject
{
    private bool _updating;

    public NeoColorPickerViewModel() => Sync(NeoColor.Black);

    /// <summary>Raised when the user changes the color.</summary>
    public event EventHandler<NeoColorEditedEventArgs>? ColorEdited;

    /// <summary>Current color.</summary>
    [ObservableProperty]
    public partial NeoColor Color { get; private set; }

    /// <summary>Red component, 0–31 (bit 0 is the shared "low" bit of the word).</summary>
    [ObservableProperty]
    public partial int Red { get; set; }

    [ObservableProperty]
    public partial int Green { get; set; }

    [ObservableProperty]
    public partial int Blue { get; set; }

    /// <summary>Dark bit (bit 15).</summary>
    [ObservableProperty]
    public partial bool Dark { get; set; }

    /// <summary>Text of the hexadecimal box; applied by <see cref="CommitHexCommand"/> (Enter or focus loss).</summary>
    [ObservableProperty]
    public partial string HexText { get; set; } = "$0000";

    /// <summary>True while <see cref="HexText"/> is not a valid word.</summary>
    [ObservableProperty]
    public partial bool HasHexError { get; private set; }

    /// <summary>Whether a color is being edited (false = nothing selected).</summary>
    [ObservableProperty]
    public partial bool IsEditable { get; set; }

    /// <summary>RGB preview of <see cref="Color"/>.</summary>
    public IBrush PreviewBrush => new ImmutableSolidColorBrush(ToAvalonia(Color));

    /// <summary>8-bit levels of the preview, e.g. <c>RGB 255, 0, 66</c>.</summary>
    public string RgbText
    {
        get
        {
            var c = ToAvalonia(Color);
            return string.Create(CultureInfo.InvariantCulture, $"RGB {c.R}, {c.G}, {c.B}");
        }
    }

    /// <summary>Avalonia color of a NeoGeo color (MAME conversion).</summary>
    public static Color ToAvalonia(NeoColor color) => Avalonia.Media.Color.FromUInt32(color.ToArgb32());

    /// <summary>Shows <paramref name="color"/> without raising <see cref="ColorEdited"/>.</summary>
    public void Load(NeoColor color) => Sync(color);

    /// <summary>Sets the color as a discrete user edit (swatch click, paste).</summary>
    public void SetColor(NeoColor color)
    {
        Sync(color);
        Raise(false);
    }

    partial void OnRedChanged(int value) => OnComponentChanged(true);

    partial void OnGreenChanged(int value) => OnComponentChanged(true);

    partial void OnBlueChanged(int value) => OnComponentChanged(true);

    partial void OnDarkChanged(bool value) => OnComponentChanged(false);

    partial void OnHexTextChanged(string value)
    {
        if (!_updating)
        {
            HasHexError = !NeoColor.TryParse(value, CultureInfo.InvariantCulture, out _);
        }
    }

    partial void OnColorChanged(NeoColor value)
    {
        OnPropertyChanged(nameof(PreviewBrush));
        OnPropertyChanged(nameof(RgbText));
    }

    /// <summary>Applies <see cref="HexText"/> (any of <c>$7FFF</c>, <c>0x7FFF</c>, <c>7FFF</c>); restores it when invalid.</summary>
    [RelayCommand]
    private void CommitHex()
    {
        if (!NeoColor.TryParse(HexText, CultureInfo.InvariantCulture, out var color))
        {
            Sync(Color);
            return;
        }

        var changed = color != Color;
        Sync(color);
        if (changed)
        {
            Raise(false);
        }
    }

    private void OnComponentChanged(bool continuous)
    {
        if (_updating)
        {
            return;
        }

        var color = NeoColor.FromComponents(Math.Clamp(Red, 0, 31), Math.Clamp(Green, 0, 31), Math.Clamp(Blue, 0, 31), Dark);
        if (color == Color)
        {
            return;
        }

        Sync(color);
        Raise(continuous);
    }

    private void Sync(NeoColor color)
    {
        _updating = true;
        try
        {
            Color = color;
            Red = color.R5;
            Green = color.G5;
            Blue = color.B5;
            Dark = color.Dark;
            HexText = color.ToString();
            HasHexError = false;
        }
        finally
        {
            _updating = false;
        }
    }

    private void Raise(bool continuous) => ColorEdited?.Invoke(this, new NeoColorEditedEventArgs(Color, continuous));
}
