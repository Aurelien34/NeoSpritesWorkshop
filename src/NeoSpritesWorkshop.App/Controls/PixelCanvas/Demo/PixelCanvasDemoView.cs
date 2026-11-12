using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace NeoSpritesWorkshop.App.Controls.Demo;

/// <summary>View of <see cref="PixelCanvasDemoViewModel"/> (code only: an internal test page).</summary>
public sealed class PixelCanvasDemoView : UserControl
{
    private readonly TextBlock _zoomText = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 150 };
    private readonly TextBlock _hoverText = new() { VerticalAlignment = VerticalAlignment.Center, MinWidth = 200 };
    private readonly TextBlock _eventText = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly CheckBox _animate = new() { Content = "Animate (partial invalidation)" };
    private readonly Action<TimeSpan> _onFrame;
    private bool _frameRequested;

    public PixelCanvasDemoView()
    {
        _onFrame = OnFrame;
        Canvas = new PixelCanvas();
        TargetCanvas = new PixelCanvas();
        TargetCanvas.Overlays.Add(new GridOverlay());
        Grid = new GridOverlay();
        ScreenFrame = new ScreenFrameOverlay();
        Canvas.Overlays.Add(ScreenFrame);
        Canvas.Overlays.Add(Grid);

        var gridBox = new CheckBox { Content = "Grid (G)", IsChecked = true };
        gridBox.IsCheckedChanged += (_, _) => Grid.IsVisible = gridBox.IsChecked == true;
        var frameBox = new CheckBox { Content = "Screen frame", IsChecked = true };
        frameBox.IsCheckedChanged += (_, _) => ScreenFrame.IsVisible = frameBox.IsChecked == true;
        var cellBox = new ComboBox { ItemsSource = new[] { "8 / 16 px", "16 px", "8 px" }, SelectedIndex = 0 };
        cellBox.SelectionChanged += (_, _) =>
        {
            (Grid.CellSize, Grid.MajorCellSize) = cellBox.SelectedIndex switch
            {
                1 => (16, 0),
                2 => (8, 0),
                _ => (8, 16),
            };
        };
        _animate.IsCheckedChanged += (_, _) => RequestFrame();
        var snapBox = new ComboBox { ItemsSource = new[] { "No snapping", "Snap: edges", "Snap: 8 px + edges", "Snap: 16 px + edges" }, SelectedIndex = 2 };
        snapBox.SelectionChanged += (_, _) => ApplySnapping(snapBox.SelectedIndex);
        ApplySnapping(snapBox.SelectedIndex);

        var fit = new Button { Content = "Fit (Ctrl+9)" };
        fit.Click += (_, _) => Canvas.ZoomToFit();
        var actual = new Button { Content = "1× (Ctrl+0)" };
        actual.Click += (_, _) => Canvas.ResetZoom(new Point(Canvas.Bounds.Width / 2, Canvas.Bounds.Height / 2));

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(8, 4) };
        toolbar.Children.AddRange([_zoomText, fit, actual, gridBox, cellBox, frameBox, snapBox, _animate]);

        var thumbnails = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8, Margin = new Thickness(8) };
        Thumbnails = thumbnails;

        var status = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(8, 4) };
        status.Children.AddRange([_hoverText, _eventText]);

        // Plane (drag source and target) | scene (drag target and source).
        var canvases = new Avalonia.Controls.Grid { ColumnDefinitions = new ColumnDefinitions("2*,6,*") };
        Avalonia.Controls.Grid.SetColumn(TargetCanvas, 2);
        canvases.Children.AddRange([Canvas, TargetCanvas]);

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(status, Dock.Bottom);
        DockPanel.SetDock(thumbnails, Dock.Right);
        root.Children.AddRange([toolbar, status, thumbnails, canvases]);
        Content = root;

        Canvas.PropertyChanged += (_, e) =>
        {
            if (e.Property == PixelCanvas.ZoomProperty || e.Property == PixelCanvas.OffsetProperty)
            {
                UpdateZoomText();
            }
        };
        Canvas.PixelHover += (_, e) => _hoverText.Text = e.IsInImage ? $"Pixel {e.X}, {e.Y} = ${Canvas.Source![e.X, e.Y]:X8}" : $"({e.X}, {e.Y}) outside";
        Canvas.PixelHoverEnded += (_, _) => _hoverText.Text = string.Empty;
        Canvas.PixelClick += (_, e) => _eventText.Text = $"Click {e.X}, {e.Y} {e.Modifiers}";
        Canvas.PixelPressed += (_, e) => _eventText.Text = $"Pressed {e.X}, {e.Y}";
        Canvas.PixelDragged += (_, e) => _eventText.Text = $"Dragged {e.X}, {e.Y}";
        Canvas.PixelReleased += (_, e) => _eventText.Text += $" · released {e.X}, {e.Y}";
        UpdateZoomText();
    }

    public PixelCanvas Canvas { get; }

    /// <summary>Second canvas (320×224 scene) to drag rectangles to and from.</summary>
    public PixelCanvas TargetCanvas { get; }

    /// <summary>Selection and move logic of <see cref="Canvas"/> (null until a view model is set).</summary>
    internal DemoItemEditor? SourceEditor { get; private set; }

    internal DemoItemEditor? TargetEditor { get; private set; }

    public GridOverlay Grid { get; }

    public ScreenFrameOverlay ScreenFrame { get; }

    internal StackPanel Thumbnails { get; }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Thumbnails.Children.Clear();
        DetachEditors();
        if (DataContext is not PixelCanvasDemoViewModel vm)
        {
            Canvas.Source = null;
            TargetCanvas.Source = null;
            return;
        }

        Canvas.Source = vm.Image;
        TargetCanvas.Source = vm.Scene;
        SourceEditor = new DemoItemEditor(Canvas, vm.SourceItems);
        TargetEditor = new DemoItemEditor(TargetCanvas, vm.TargetItems);
        SourceEditor.Changed += m => _eventText.Text = "Plane: " + m;
        TargetEditor.Changed += m => _eventText.Text = "Scene: " + m;
        Thumbnails.Children.Add(new TextBlock { Text = "PixelImage ×1–×4, fit" });
        for (var scale = 1; scale <= 4; scale++)
        {
            Thumbnails.Children.Add(new PixelImage { Source = vm.Star, Scale = scale, HorizontalAlignment = HorizontalAlignment.Left });
        }

        Thumbnails.Children.Add(new Border
        {
            Width = 56,
            Height = 40,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new PixelImage { Source = vm.Star, Scale = 0 },
        });
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _frameRequested = false;
    }

    private void RequestFrame()
    {
        if (_frameRequested || _animate.IsChecked != true || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        _frameRequested = true;
        top.RequestAnimationFrame(_onFrame);
    }

    private void OnFrame(TimeSpan time)
    {
        _frameRequested = false;
        if (_animate.IsChecked == true && DataContext is PixelCanvasDemoViewModel vm)
        {
            Canvas.Invalidate(vm.Step());
            RequestFrame();
        }
    }

    private void DetachEditors()
    {
        SourceEditor?.Detach();
        TargetEditor?.Detach();
        SourceEditor = null;
        TargetEditor = null;
    }

    private void ApplySnapping(int index)
    {
        var snapping = index switch
        {
            1 => new CanvasSnapSettings(0, true),
            2 => new CanvasSnapSettings(8, true),
            3 => new CanvasSnapSettings(16, true),
            _ => CanvasSnapSettings.None,
        };
        Canvas.Snapping = snapping;
        TargetCanvas.Snapping = snapping;
    }

    private void UpdateZoomText() =>
        _zoomText.Text = $"Zoom {Canvas.Zoom}× ({Canvas.DevicePixelsPerPixel} px/pixel @ {Canvas.RenderScaling:0.##})";
}
