using Avalonia.Controls;
using Avalonia.Input;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.ViewModels.Captures;

namespace NeoSpritesWorkshop.App.Views.Captures;

/// <summary>
/// Read-only capture document: wires the <see cref="PixelCanvas"/> interaction events to the view model (hover, click
/// and rubber-band selection, drag of the selection out to a scene) and keeps the overlays in sync.
/// Keyboard: P play/pause, Ctrl+Enter add to scene, Ctrl+A select all, Escape clear the selection, G grid.
/// </summary>
public partial class CaptureDocumentView : UserControl
{
    private readonly List<PixelRect> _selectedRects = [];
    private CaptureDocumentViewModel? _viewModel;

    public CaptureDocumentView()
    {
        InitializeComponent();
        Canvas.Overlays.Add(ScreenFrame);
        Canvas.Overlays.Add(Grid);
        Canvas.Overlays.Add(Selection);
        Canvas.ItemHitTest = (x, y) => _viewModel?.HitTest(x, y) is not null;
        Canvas.PixelHover += OnPixelHover;
        Canvas.PixelHoverEnded += OnPixelHoverEnded;
        Canvas.PixelClick += OnPixelClick;
        Canvas.RectSelect += OnRectSelect;
        Canvas.DragStarted += OnDragStarted;
        Canvas.KeyDown += OnCanvasKeyDown;
        Canvas.SizeChanged += (_, _) => FrameScreen();
    }

    private bool _framed;

    /// <summary>
    /// Initial view: the visible screen (320 × 224) at the largest integer zoom that fits, centered, rather than the
    /// whole 512 × 512 plane (which would leave the screen small or cropped). Done once, when the image and the size are known.
    /// </summary>
    internal void FrameScreen()
    {
        var size = Canvas.Bounds.Size;
        if (_framed || Canvas.Source is null || size.Width < 1 || size.Height < 1)
        {
            return;
        }

        _framed = true;
        var screen = ScreenFrameOverlay.NeoGeoScreen;
        const int margin = 16;
        var zoom = (int)Math.Floor(Math.Min(size.Width / (screen.Width + margin), size.Height / (screen.Height + margin)));
        Canvas.Zoom = Math.Clamp(zoom, 1, 16);
        var scale = Canvas.Scale;
        Canvas.Offset = new Avalonia.Vector(
            Math.Round((size.Width / 2) - ((screen.X + (screen.Width / 2.0)) * scale)),
            Math.Round((size.Height / 2) - ((screen.Y + (screen.Height / 2.0)) * scale)));
    }

    /// <summary>Visible screen frame (the rest of the 512 × 512 plane is greyed).</summary>
    public ScreenFrameOverlay ScreenFrame { get; } = new();

    /// <summary>Tile grid (8/16 px), hidden by default, toggled with G.</summary>
    public GridOverlay Grid { get; } = new() { IsVisible = false };

    /// <summary>Selected and hovered objects.</summary>
    public SelectionOverlay Selection { get; } = new() { ShowHandles = false };

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.ImageInvalidated -= OnImageInvalidated;
            _viewModel.SelectionChanged -= OnSelectionChanged;
            _viewModel.HoverChanged -= OnHoverChanged;
        }

        _viewModel = DataContext as CaptureDocumentViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ImageInvalidated += OnImageInvalidated;
            _viewModel.SelectionChanged += OnSelectionChanged;
            _viewModel.HoverChanged += OnHoverChanged;
        }

        OnSelectionChanged(null, EventArgs.Empty);
        OnHoverChanged(null, EventArgs.Empty);
    }

    private void OnImageInvalidated(object? sender, EventArgs e)
    {
        Canvas.Invalidate();
        if (!_framed)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(FrameScreen, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        _selectedRects.Clear();
        if (_viewModel is not null)
        {
            foreach (var item in _viewModel.SelectedObjects)
            {
                _selectedRects.Add(item.Object.Bounds);
            }

            if (sender is not null && _viewModel.SelectedObjects.Count > 0)
            {
                ObjectList.ScrollIntoView(_viewModel.SelectedObjects[^1]);
            }
        }

        Selection.SetSelection(_selectedRects);
    }

    private void OnHoverChanged(object? sender, EventArgs e) => Selection.Hovered = _viewModel?.HoveredObject?.Object.Bounds;

    private void OnPixelHover(object? sender, PixelPointerEventArgs e) => _viewModel?.HoverAt(e.X, e.Y);

    private void OnPixelHoverEnded(object? sender, EventArgs e) => _viewModel?.EndHover();

    private void OnPixelClick(object? sender, PixelPointerEventArgs e) =>
        _viewModel?.ClickAt(e.X, e.Y, CanvasSelection.GetMode(e.Modifiers));

    private void OnRectSelect(object? sender, PixelRectSelectEventArgs e) => _viewModel?.SelectInRect(e.Rect, e.Mode);

    /// <summary>
    /// Dragging objects of a capture never moves them (read-only document): the drag only carries them out to a
    /// scene, as a <see cref="Services.Capture.CaptureObjectsPayload"/> (copy).
    /// </summary>
    private void OnDragStarted(object? sender, PixelDragStartedEventArgs e)
    {
        if (_viewModel is not { } vm)
        {
            e.Cancel = true;
            return;
        }

        var pressed = vm.HitTest(e.X, e.Y);
        if (pressed is not null && !pressed.IsSelected)
        {
            vm.Select(pressed, CanvasSelection.GetMode(e.Modifiers) == CanvasSelectionMode.Replace ? CanvasSelectionMode.Replace : CanvasSelectionMode.Add);
        }

        if (vm.CreatePayload() is not { } payload)
        {
            e.Cancel = true;
            return;
        }

        e.MovingBounds = payload.Bounds;
        e.DragDropPayload = payload;
        e.AllowedEffects = DragDropEffects.Copy;
    }

    private void OnCanvasKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled && _viewModel is { HasSelection: true } vm)
        {
            vm.ClearSelectionCommand.Execute(null);
            e.Handled = true;
        }
    }
}
