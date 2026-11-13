using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls.NeoColorPicker;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.Views.Palettes;

namespace NeoSpritesWorkshop.App.Tests.Palettes;

/// <summary>The palette panel in the real main window (headless).</summary>
public sealed class PalettesPanelViewTests
{
    [AvaloniaFact]
    public void ThePanelShowsThePalettesAndThePickerEditsTheSelectedColor()
    {
        using var host = PaletteTestKit.CreateHost();
        var (panel, _) = PaletteTestKit.GetPanel(host);
        var window = host.ShowWindow();
        SceneTestKit.NewProject(host);
        var project = host.Services.GetRequiredService<IProjectSession>().Project!;
        host.ViewModel.SelectedBottomPanel = panel;
        ShellTestHost.Pump();

        var view = window.FindDescendant<PalettesPanelView>();
        Assert.NotNull(view);
        Assert.Equal(16 + 3, view.FindDescendant<ItemsControl>(c => c.Name == "FixList")!.ItemCount
            + view.FindDescendant<ItemsControl>(c => c.Name == "SpriteList")!.ItemCount);

        // Click the first sprite palette: the picker becomes editable.
        var sprite = view.FindDescendant<ItemsControl>(c => c.Name == "SpriteList")!.FindDescendant<Button>()!;
        sprite.Command!.Execute(sprite.CommandParameter);
        ShellTestHost.Pump();
        Assert.Same(panel.SpritePalettes[0], panel.SelectedPalette);

        var picker = view.FindDescendant<NeoColorPicker>()!;
        Assert.True(picker.FindDescendant<Grid>()!.IsEnabled);
        var hex = picker.FindDescendant<TextBox>(t => t.Name == "HexBox")!;
        hex.Text = "$8421";
        hex.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        ShellTestHost.Pump();
        Assert.Equal(new NeoColor(0x8421), project.Palettes.GetById(panel.SpritePalettes[0].PaletteId).Palette[0]);
        Assert.Equal(8, picker.FindDescendant<Slider>(s => s.Name == "RedSlider")!.Value);
        Assert.True(picker.FindDescendant<CheckBox>(c => c.Name == "DarkBox")!.IsChecked);
    }
}
