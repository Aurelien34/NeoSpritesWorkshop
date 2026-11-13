using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Controls.NeoColorPicker;

/// <summary>
/// View of a <see cref="NeoColorPickerViewModel"/> (its data context). The hexadecimal box is applied on Enter or
/// when it loses the focus; Escape restores the current word.
/// </summary>
public partial class NeoColorPicker : UserControl
{
    public NeoColorPicker()
    {
        InitializeComponent();
        HexBox.KeyDown += OnHexKeyDown;
        HexBox.LostFocus += OnHexLostFocus;
    }

    private NeoColorPickerViewModel? ViewModel => DataContext as NeoColorPickerViewModel;

    private void OnHexKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            vm.CommitHexCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.Load(vm.Color);
            e.Handled = true;
        }
    }

    private void OnHexLostFocus(object? sender, RoutedEventArgs e) => ViewModel?.CommitHexCommand.Execute(null);
}
