using Avalonia.Controls;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Views.Palettes;

/// <summary>"Palettes" panel: fix and sprite palettes, selected palette and NeoGeo color picker.</summary>
public partial class PalettesPanelView : UserControl
{
    public PalettesPanelView()
    {
        InitializeComponent();
        FromCaptureButton.Flyout!.Opened += (_, _) => ViewModel?.RefreshCaptureChoices();
        CaptureList.SelectionChanged += OnCaptureChosen;
    }

    private PalettesPanelViewModel? ViewModel => DataContext as PalettesPanelViewModel;

    private void OnCaptureChosen(object? sender, SelectionChangedEventArgs e)
    {
        if (CaptureList.SelectedItem is CaptureEntry entry && ViewModel is { } vm)
        {
            FromCaptureButton.Flyout?.Hide();
            CaptureList.SelectedItem = null;
            vm.ImportFixPalettesFromCaptureCommand.Execute(entry);
        }
    }
}
