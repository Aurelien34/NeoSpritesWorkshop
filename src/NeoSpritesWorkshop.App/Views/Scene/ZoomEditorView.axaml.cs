using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Views.Scenes;

/// <summary>
/// View of a <see cref="ZoomEditorViewModel"/>. A pointer gesture on any slider (thumb or track) is one gesture of the
/// view model: values are previewed while the button is down and committed once on release; Escape cancels it.
/// </summary>
public partial class ZoomEditorView : UserControl
{
    public ZoomEditorView()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnPointerReleased, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerCaptureLostEvent, OnPointerCaptureLost, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    private ZoomEditorViewModel? ViewModel => DataContext as ZoomEditorViewModel;

    private static bool IsInSlider(object? source) =>
        source is Visual visual && (visual is Slider || visual.FindAncestorOfType<Slider>() is not null);

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsInSlider(e.Source) && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            ViewModel?.BeginGesture();
        }
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e) => ViewModel?.EndGesture();

    private void OnPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => ViewModel?.EndGesture();

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && ViewModel is { IsInGesture: true } vm)
        {
            vm.CancelGesture();
            e.Handled = true;
        }
    }
}
