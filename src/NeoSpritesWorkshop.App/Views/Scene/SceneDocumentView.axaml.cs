using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using PixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Views.Scenes;

/// <summary>
/// Scene document: wires the <see cref="PixelCanvas"/> interaction events to the view model (hover, click and rubber band
/// selection, moves with snapping and live preview, drop of capture objects, double click on the fix layer), keeps the
/// overlays in sync, and handles the keyboard and the drag reordering of the object list.
/// Keyboard (not while typing in a text box): arrows move 1 px (Shift: 8 px; canvas focused), Ctrl+Up/Down bring
/// forward/send backward, Ctrl+Shift+Up/Down front/back, Delete, Ctrl+D duplicate, F2 rename, Ctrl+A select all,
/// Escape clear the selection, G grid (canvas).
/// </summary>
public partial class SceneDocumentView : UserControl
{
    /// <summary>In-process data format of the object list reordering (the payload is the document).</summary>
    internal static readonly DataFormat<SceneDocumentViewModel> ListReorderFormat = DataFormat.CreateInProcessFormat<SceneDocumentViewModel>("NeoSpritesWorkshop.SceneObjectList");

    private readonly List<PixelRect> _selectedRects = [];
    private SceneDocumentViewModel? _viewModel;
    private bool _framed;
    private PointerPressedEventArgs? _listPress;
    private Point _listPressPoint;

    public SceneDocumentView()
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
        Canvas.DragDelta += OnDragDelta;
        Canvas.DragCompleted += OnDragCompleted;
        Canvas.ItemDragOver += OnItemDragOver;
        Canvas.ItemDrop += OnItemDrop;
        Canvas.DoubleTapped += OnCanvasDoubleTapped;
        Canvas.SizeChanged += (_, _) => FrameScreen();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);

        ObjectList.AddHandler(PointerPressedEvent, OnListPointerPressed, RoutingStrategies.Tunnel);
        ObjectList.AddHandler(PointerMovedEvent, OnListPointerMoved, RoutingStrategies.Tunnel);
        ObjectList.AddHandler(PointerReleasedEvent, (_, _) => _listPress = null, RoutingStrategies.Tunnel);
        ObjectList.AddHandler(DragDrop.DragOverEvent, OnListDragOver);
        ObjectList.AddHandler(DragDrop.DropEvent, OnListDrop);
        ObjectList.DoubleTapped += OnListDoubleTapped;
        AddHandler(TextBox.KeyDownEvent, OnRenameKeyDown, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, OnRenameLostFocus, RoutingStrategies.Bubble);
    }

    /// <summary>Frame of the area a CRT displays (the rest of the 512 × 512 plane is greyed).</summary>
    public ScreenFrameOverlay ScreenFrame { get; } = new() { ScreenRect = ScreenFrameOverlay.DisplayedArea };

    /// <summary>Tile grid (8/16 px), hidden by default, toggled with G.</summary>
    public GridOverlay Grid { get; } = new() { IsVisible = false };

    /// <summary>Selected and hovered objects.</summary>
    public SelectionOverlay Selection { get; } = new() { ShowHandles = false };

    /// <summary>Starts a drag-and-drop operation (replaced by the tests: there is no platform drag-and-drop headless).</summary>
    internal Func<PointerPressedEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>> DragDropStarter { get; set; } = DragDrop.DoDragDropAsync;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_viewModel is not null)
        {
            _viewModel.ImageInvalidated -= OnImageInvalidated;
            _viewModel.SelectionChanged -= OnSelectionChanged;
            _viewModel.HoverChanged -= OnHoverChanged;
        }

        _viewModel = DataContext as SceneDocumentViewModel;
        if (_viewModel is not null)
        {
            _viewModel.ImageInvalidated += OnImageInvalidated;
            _viewModel.SelectionChanged += OnSelectionChanged;
            _viewModel.HoverChanged += OnHoverChanged;
        }

        OnSelectionChanged(null, EventArgs.Empty);
        OnHoverChanged(null, EventArgs.Empty);
    }

    /// <summary>
    /// Initial view: the visible screen (320 × 224) at the largest integer zoom that fits, centered (as in the capture
    /// view). Done once, when the size is known.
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
        Canvas.Offset = new Vector(
            Math.Round((size.Width / 2) - ((screen.X + (screen.Width / 2.0)) * scale)),
            Math.Round((size.Height / 2) - ((screen.Y + (screen.Height / 2.0)) * scale)));
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);

        // The document may be rendered before its view exists (no ImageInvalidated afterwards): frame once laid out.
        Dispatcher.UIThread.Post(FrameScreen, DispatcherPriority.Background);
    }

    private void OnImageInvalidated(object? sender, EventArgs e)
    {
        Canvas.Invalidate();
        if (!_framed)
        {
            Dispatcher.UIThread.Post(FrameScreen, DispatcherPriority.Background);
        }
    }

    private void OnSelectionChanged(object? sender, EventArgs e)
    {
        _selectedRects.Clear();
        if (_viewModel is not null)
        {
            _selectedRects.AddRange(_viewModel.GetSelectionBounds());
            if (sender is not null && _viewModel.SelectedObjects.Count > 0)
            {
                ObjectList.ScrollIntoView(_viewModel.SelectedObjects[^1]);
            }
        }

        Selection.SetSelection(_selectedRects);
    }

    private void OnHoverChanged(object? sender, EventArgs e) =>
        Selection.Hovered = _viewModel?.HoveredObject is { } item ? ScenePreview.GetBounds(item.Object) : null;

    private void OnPixelHover(object? sender, PixelPointerEventArgs e) => _viewModel?.HoverAt(e.X, e.Y);

    private void OnPixelHoverEnded(object? sender, EventArgs e) => _viewModel?.EndHover();

    private void OnPixelClick(object? sender, PixelPointerEventArgs e) =>
        _viewModel?.ClickAt(e.X, e.Y, CanvasSelection.GetMode(e.Modifiers));

    private void OnRectSelect(object? sender, PixelRectSelectEventArgs e) => _viewModel?.SelectInRect(e.Rect, e.Mode);

    private void OnDragStarted(object? sender, PixelDragStartedEventArgs e)
    {
        if (_viewModel?.BeginDrag(e.X, e.Y, CanvasSelection.GetMode(e.Modifiers)) is not { } info)
        {
            e.Cancel = true;
            return;
        }

        e.MovingBounds = info.MovingBounds;
        e.SnapTargets = info.SnapTargets;
    }

    private void OnDragDelta(object? sender, PixelDragDeltaEventArgs e)
    {
        Selection.SetMoveOffset(e.Dx, e.Dy);
        _viewModel?.PreviewDrag(e.Dx, e.Dy);
    }

    private void OnDragCompleted(object? sender, PixelDragCompletedEventArgs e)
    {
        Selection.SetMoveOffset(0, 0);
        _viewModel?.EndDrag(e.Dx, e.Dy, e.IsCanceled);
        OnSelectionChanged(null, EventArgs.Empty);
    }

    private void OnItemDragOver(object? sender, PixelItemDragEventArgs e)
    {
        if (_viewModel is { } vm && e.Data.Payload is CaptureObjectsPayload payload && SceneDocumentViewModel.CanDrop(payload)
            && (e.AllowedEffects & DragDropEffects.Copy) != 0)
        {
            e.Effect = DragDropEffects.Copy;
            e.DropBounds = vm.GetDropBounds(payload, e.DropBounds);
        }
        else
        {
            e.Effect = DragDropEffects.None;
        }
    }

    private void OnItemDrop(object? sender, PixelItemDragEventArgs e)
    {
        if (_viewModel is { } vm && e.Data.Payload is CaptureObjectsPayload payload)
        {
            var dx = e.DropBounds.X - e.Data.Bounds.X;
            var dy = e.DropBounds.Y - e.Data.Bounds.Y;
            e.Effect = vm.Drop(payload, dx, dy) ? DragDropEffects.Copy : DragDropEffects.None;
            Canvas.Focus();
        }
    }

    private void OnCanvasDoubleTapped(object? sender, TappedEventArgs e)
    {
        var pixel = Canvas.GetPixelAt(e.GetPosition(Canvas));
        if (_viewModel?.TryOpenFixEditor(pixel.X, pixel.Y) == true)
        {
            e.Handled = true;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _viewModel is not { } vm || e.Source is TextBox)
        {
            return;
        }

        var command = (e.KeyModifiers & Shortcuts.Command) != 0;
        var shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        switch (e.Key)
        {
            case Key.Up when command:
                Run(shift ? vm.BringToFrontCommand : vm.BringForwardCommand);
                break;
            case Key.Down when command:
                Run(shift ? vm.SendToBackCommand : vm.SendBackwardCommand);
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when !command && ReferenceEquals(e.Source, Canvas):
                var step = shift ? 8 : 1;
                vm.Nudge(
                    e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0,
                    e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0);
                break;
            case Key.Delete:
                Run(vm.DeleteCommand);
                break;
            case Key.D when command:
                Run(vm.DuplicateCommand);
                break;
            case Key.A when command:
                vm.SelectAllCommand.Execute(null);
                break;
            case Key.P when e.KeyModifiers == KeyModifiers.None:
                Run(vm.Animation.TogglePlayCommand); // T24: play / pause the auto-animation
                break;
            case Key.F2:
                vm.BeginRenameCommand.Execute(null);
                FocusRenameBox();
                break;
            case Key.Escape when vm.HasSelection:
                vm.ClearSelectionCommand.Execute(null);
                break;
            default:
                return;
        }

        e.Handled = true;

        static void Run(System.Windows.Input.ICommand c)
        {
            if (c.CanExecute(null))
            {
                c.Execute(null);
            }
        }
    }

    // ----- Object list: rename, double click, drag reordering --------------------------------

    private void FocusRenameBox() =>
        Dispatcher.UIThread.Post(() =>
        {
            var box = ObjectList.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsVisible);
            if (box is not null)
            {
                box.Focus();
                box.SelectAll();
            }
        });

    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not TextBox { DataContext: SceneObjectViewModel item } || _viewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            vm.CommitRenameCommand.Execute(item);
            ObjectList.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelRenameCommand.Execute(item);
            ObjectList.Focus();
            e.Handled = true;
        }
    }

    private void OnRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TextBox { DataContext: SceneObjectViewModel { IsRenaming: true } item } && _viewModel is { } vm)
        {
            vm.CommitRenameCommand.Execute(item);
        }
    }

    private void OnListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is null && source.FindAncestorOfType<ToggleButton>(includeSelf: true) is null)
        {
            _viewModel?.BeginRenameCommand.Execute(null);
            FocusRenameBox();
        }
    }

    private void OnListPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var onItem = e.Source is Visual v && v.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null
            && v.FindAncestorOfType<TextBox>(includeSelf: true) is null && v.FindAncestorOfType<ToggleButton>(includeSelf: true) is null;
        _listPress = onItem && e.GetCurrentPoint(ObjectList).Properties.IsLeftButtonPressed ? e : null;
        _listPressPoint = e.GetPosition(ObjectList);
    }

    private async void OnListPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_listPress is not { } press || _viewModel is not { HasSelection: true } vm)
        {
            return;
        }

        var delta = e.GetPosition(ObjectList) - _listPressPoint;
        if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4)
        {
            return;
        }

        _listPress = null;
        try
        {
            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.Create(ListReorderFormat, vm));
            await DragDropStarter(press, transfer, DragDropEffects.Move);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // async void: a failed platform drag simply does nothing.
            System.Diagnostics.Trace.TraceError($"Object list drag failed: {ex.Message}");
        }
    }

    private void OnListDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ListReorderFormat) is { } doc && ReferenceEquals(doc, _viewModel))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private void OnListDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ListReorderFormat) is not { } doc || !ReferenceEquals(doc, _viewModel))
        {
            return;
        }

        e.Handled = true;
        e.DragEffects = DragDropEffects.Move;
        doc.MoveSelectionInList(GetListDropIndex(e.Source as Visual, e.GetPosition(ObjectList)));
    }

    /// <summary>Index of <see cref="SceneDocumentViewModel.Objects"/> before which a drop at <paramref name="point"/> inserts.</summary>
    internal int GetListDropIndex(Visual? source, Point point)
    {
        if (_viewModel is not { } vm)
        {
            return 0;
        }

        if (source?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: SceneObjectViewModel item } container)
        {
            var index = vm.Objects.IndexOf(item);
            var top = container.TranslatePoint(default, ObjectList) ?? default;
            return point.Y > top.Y + (container.Bounds.Height / 2) ? index + 1 : index;
        }

        return vm.Objects.Count;
    }
}
