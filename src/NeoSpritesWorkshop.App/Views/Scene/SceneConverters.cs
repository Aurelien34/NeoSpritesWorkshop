using System.Globalization;
using Avalonia.Data.Converters;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.Views.Scenes;

/// <summary>Converters of the scene views.</summary>
public static class SceneConverters
{
    /// <summary>Snapping grid choice: 0 → "None", 8 → "8 px".</summary>
    public static IValueConverter SnapGrid { get; } = new FuncValueConverter<int, string>(grid =>
        grid <= 0 ? Loc.Get("Scene_SnapNone") : string.Create(CultureInfo.InvariantCulture, $"{grid} px"));
}
