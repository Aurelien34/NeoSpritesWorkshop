using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using PixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Views.FixLayers;

/// <summary>
/// Fix layer editor: wires the two <see cref="PixelCanvas"/> (tile picker and 40 × 32 grid) to the view model and keeps
/// the overlays (frame of the displayed area, cell grid, tool footprint, rectangle, text cursor, picker
/// selection) in sync.
/// Keyboard: with the text tool and the grid focused, typed characters are written at the cursor (Backspace, Enter,
/// arrows); otherwise B pencil, R rectangle, F fill, E eraser, T text, I eyedropper; Alt + click picks a cell.
/// </summary>
public partial class FixLayerEditorView : UserControl
{
    private readonly List<PixelRect> _selected = [];
    private readonly List<PixelRect> _pickerSelected = [];
    private FixLayerEditorViewModel? _viewModel;
    private PixelRect? _pendingReveal;

    public FixLayerEditorView()
    {
        InitializeComponent();
        GridCanvas.Overlays.Add(ScreenFrame);
        GridCanvas.Overlays.Add(Grid);
        GridCanvas.Overlays.Add(Cells);
        GridCanvas.PixelHover += (_, e) => _viewModel?.HoverAt(e.X, e.Y);
        GridCanvas.PixelHoverEnded += (_, _) => _viewModel?.EndHover();
        GridCanvas.PixelPressed += (_, e) => _viewModel?.PointerPressed(e.X, e.Y, (e.Modifiers & KeyModifiers.Alt) != 0);
        GridCanvas.PixelDragged += (_, e) => _viewModel?.PointerDragged(e.X, e.Y);
        GridCanvas.PixelReleased += (_, e) => _viewModel?.PointerReleased(e.X, e.Y);
        GridCanvas.AddHandler(KeyDownEvent, OnGridKeyDown, RoutingStrategies.Tunnel);
        GridCanvas.AddHandler(TextInputEvent, OnGridTextInput, RoutingStrategies.Bubble);

        PickerCanvas.Overlays.Add(PickerGrid);
        PickerCanvas.Overlays.Add(PickerSelection);
        PickerCanvas.PixelPressed += (_, e) => _viewModel?.Picker.PressAt(e.X, e.Y);
        PickerCanvas.PixelDragged += (_, e) => _viewModel?.Picker.DragTo(e.X, e.Y);
        PickerCanvas.PixelReleased += (_, _) => _viewModel?.Picker.Release();
        PickerCanvas.PixelClick += (_, _) => _viewModel?.PickerClicked();
        PickerCanvas.PixelHover += (_, e) => _viewModel?.Picker.HoverAt(e.X, e.Y);
        PickerCanvas.PixelHoverEnded += (_, _) => _viewModel?.Picker.EndHover();
        PickerCanvas.SizeChanged += (_, _) => ApplyPendingReveal();

        JumpBox.KeyDown += OnJumpBoxKeyDown;
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
    }

    /// <summary>Frame of the area a CRT displays (columns 2–37, rows 2–29); the cells outside are drawn as the others.</summary>
    public ScreenFrameOverlay ScreenFrame { get; } = new()
    {
        ScreenRect = FixLayerEditorViewModel.VisibleArea,
        OffscreenBrush = Brushes.Transparent,
    };

    /// <summary>Cell grid (8 px), toggled with G.</summary>
    public GridOverlay Grid { get; } = new() { CellSize = 8, MajorCellSize = 0 };

    /// <summary>Tool footprint (hovered), rectangle preview and text cursor (selected).</summary>
    public SelectionOverlay Cells { get; } = new() { ShowHandles = false };

    public GridOverlay PickerGrid { get; } = new() { CellSize = 8, MajorCellSize = 0 };

    /// <summary>Selected tile or block of the picker.</summary>
    public SelectionOverlay PickerSelection { get; } = new() { ShowHandles = false };

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.ImageInvalidated -= OnImageInvalidated;
            _viewModel.OverlayChanged -= OnOverlayChanged;
            _viewModel.Picker.ImageInvalidated -= OnPickerImageInvalidated;
            _viewModel.Picker.RevealRequested -= OnRevealRequested;
        }

        _viewModel = DataContext as FixLayerEditorViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ImageInvalidated += OnImageInvalidated;
            _viewModel.OverlayChanged += OnOverlayChanged;
            _viewModel.Picker.ImageInvalidated += OnPickerImageInvalidated;
            _viewModel.Picker.RevealRequested += OnRevealRequested;

            // The editor may have been opened on a cell (scene double click) before this view existed: show its tile.
            OnRevealRequested(null, _viewModel.Picker.SelectionRect);
        }

        OnOverlayChanged(null, EventArgs.Empty);
    }

    private void OnImageInvalidated(object? sender, EventArgs e) => GridCanvas.Invalidate();

    private void OnPickerImageInvalidated(object? sender, EventArgs e) => PickerCanvas.Invalidate();

    private void OnOverlayChanged(object? sender, EventArgs e)
    {
        _selected.Clear();
        _pickerSelected.Clear();
        if (_viewModel is { } vm)
        {
            if (vm.RectanglePreview is { } rect)
            {
                _selected.Add(rect);
            }
            else if (vm.Tool == FixTool.Text && vm.Cursor is { } cursor)
            {
                _selected.Add(new PixelRect(cursor.Column * 8, cursor.Row * 8, 8, 8));
            }

            Cells.Hovered = vm.HoverFootprint;
            _pickerSelected.Add(vm.Picker.SelectionRect);
        }
        else
        {
            Cells.Hovered = null;
        }

        Cells.SetSelection(_selected);
        PickerSelection.SetSelection(_pickerSelected);
    }

    /// <summary>
    /// Scrolls the picker so that <paramref name="rect"/> is vertically centered; deferred until the picker has a size
    /// (an editor opened from the scene asks before its view is laid out).
    /// </summary>
    private void OnRevealRequested(object? sender, PixelRect rect)
    {
        _pendingReveal = rect;
        ApplyPendingReveal();
    }

    private void ApplyPendingReveal()
    {
        var height = PickerCanvas.Bounds.Height;
        if (_pendingReveal is not { } rect || height < 1)
        {
            return;
        }

        _pendingReveal = null;
        var scale = PickerCanvas.Scale;
        PickerCanvas.Offset = new Vector(PickerCanvas.Offset.X, Math.Round((height / 2) - ((rect.Y + (rect.Height / 2.0)) * scale)));
    }

    private void OnJumpBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel is { } vm)
        {
            vm.Picker.Jump();
            e.Handled = true;
        }
    }

    /// <summary>Text tool: editing keys go to the cursor; G and Space are left to the typed text (no grid toggle, no pan).</summary>
    private void OnGridKeyDown(object? sender, KeyEventArgs e)
    {
        if (_viewModel is not { Tool: FixTool.Text } vm || (e.KeyModifiers & ~KeyModifiers.Shift) != 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Back:
                vm.Backspace();
                break;
            case Key.Enter:
                vm.NewLine();
                break;
            case Key.Left:
                vm.MoveCursor(-1, 0);
                break;
            case Key.Right:
                vm.MoveCursor(1, 0);
                break;
            case Key.Up:
                vm.MoveCursor(0, -1);
                break;
            case Key.Down:
                vm.MoveCursor(0, 1);
                break;
            case Key.G or Key.Space:
                break;
            default:
                // Letters reach the text through TextInput; keep them from the tool shortcuts.
                if (e.Key is >= Key.A and <= Key.Z)
                {
                    e.Handled = true;
                }

                return;
        }

        e.Handled = true;
    }

    private void OnGridTextInput(object? sender, TextInputEventArgs e)
    {
        if (_viewModel is { Tool: FixTool.Text } vm && !string.IsNullOrEmpty(e.Text))
        {
            vm.TypeText(e.Text);
            e.Handled = true;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _viewModel is not { } vm || e.KeyModifiers != KeyModifiers.None || e.Source is TextBox)
        {
            return;
        }

        FixTool? tool = e.Key switch
        {
            Key.B => FixTool.Pencil,
            Key.R => FixTool.Rectangle,
            Key.F => FixTool.Fill,
            Key.E => FixTool.Eraser,
            Key.T => FixTool.Text,
            Key.I => FixTool.Eyedropper,
            _ => null,
        };
        if (tool is { } t)
        {
            vm.Tool = t;
            e.Handled = true;
        }
    }
}
