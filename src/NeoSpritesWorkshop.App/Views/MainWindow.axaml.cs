using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using NeoSpritesWorkshop.App.ViewModels;

namespace NeoSpritesWorkshop.App.Views;

/// <summary>
/// Main window. The code-behind only handles what XAML cannot express simply: panel sizes
/// (Grid + GridSplitter, persisted in <see cref="Services.Settings.LayoutSettings"/>), window size and the
/// close confirmation.
/// </summary>
public partial class MainWindow : Window
{
    internal const double MinSidePanelWidth = 160;
    internal const double MinBottomPanelHeight = 90;

    private bool _closeConfirmed;

    public MainWindow() => InitializeComponent();

    public MainWindow(MainWindowViewModel viewModel, ViewLocator viewLocator)
        : this()
    {
        DataTemplates.Add(viewLocator);
        DataContext = viewModel;
        ApplyWindowSize(viewModel);
        ApplyPanelLayout();
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.CloseRequested += (_, _) => Close();
        Closing += OnWindowClosing;
        Opened += OnOpened;
    }

    /// <summary>Runs <see cref="MainWindowViewModel.InitializeAsync"/> when the window opens (default true).</summary>
    public bool InitializeOnOpen { get; set; } = true;

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    /// <summary>Copies the current panel sizes and window size into the settings and saves them.</summary>
    public void SaveLayout()
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        CapturePanelSizes();
        var layout = vm.Layout;
        layout.WindowMaximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal && Width > 0 && Height > 0 && !double.IsNaN(Width) && !double.IsNaN(Height))
        {
            layout.WindowWidth = Width;
            layout.WindowHeight = Height;
        }

        vm.Settings.Save();
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        Opened -= OnOpened;
        if (InitializeOnOpen && ViewModel is { } vm)
        {
            await vm.InitializeAsync();
        }
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || ViewModel is not { } vm)
        {
            SaveLayout();
            return;
        }

        e.Cancel = true;
        if (await vm.ConfirmCloseAsync())
        {
            _closeConfirmed = true;
            Dispatcher.UIThread.Post(Close);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.IsLeftPanelVisible)
            or nameof(MainWindowViewModel.IsRightPanelVisible)
            or nameof(MainWindowViewModel.IsBottomPanelVisible))
        {
            CapturePanelSizes();
            ApplyPanelLayout();
        }
    }

    private void ApplyWindowSize(MainWindowViewModel vm)
    {
        var layout = vm.Layout;
        Width = Math.Max(MinWidth, layout.WindowWidth);
        Height = Math.Max(MinHeight, layout.WindowHeight);
        if (layout.WindowMaximized)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Applies the persisted sizes and the visibility flags to the grid.</summary>
    internal void ApplyPanelLayout()
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        var layout = vm.Layout;
        SetSidePanel(WorkGrid.ColumnDefinitions[0], LeftPanelHost, LeftSplitter, vm.IsLeftPanelVisible, layout.LeftPanelWidth);
        SetSidePanel(WorkGrid.ColumnDefinitions[4], RightPanelHost, RightSplitter, vm.IsRightPanelVisible, layout.RightPanelWidth);

        var bottom = RootGrid.RowDefinitions[4];
        var bottomVisible = vm.IsBottomPanelVisible;
        bottom.MinHeight = bottomVisible ? MinBottomPanelHeight : 0;
        bottom.Height = new GridLength(bottomVisible ? Math.Max(MinBottomPanelHeight, layout.BottomPanelHeight) : 0);
        BottomPanelHost.IsVisible = bottomVisible;
        BottomSplitter.IsVisible = bottomVisible;
    }

    /// <summary>Stores the sizes of the visible panels (possibly changed with the splitters) into the layout settings.</summary>
    internal void CapturePanelSizes()
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        var layout = vm.Layout;
        if (LeftPanelHost.IsVisible && SizeOf(WorkGrid.ColumnDefinitions[0].Width) is { } left)
        {
            layout.LeftPanelWidth = left;
        }

        if (RightPanelHost.IsVisible && SizeOf(WorkGrid.ColumnDefinitions[4].Width) is { } right)
        {
            layout.RightPanelWidth = right;
        }

        if (BottomPanelHost.IsVisible && SizeOf(RootGrid.RowDefinitions[4].Height) is { } bottom)
        {
            layout.BottomPanelHeight = bottom;
        }
    }

    private static double? SizeOf(GridLength length) => length.IsAbsolute && length.Value > 0 ? length.Value : null;

    private static void SetSidePanel(ColumnDefinition column, Control host, Control splitter, bool visible, double width)
    {
        column.MinWidth = visible ? MinSidePanelWidth : 0;
        column.Width = new GridLength(visible ? Math.Max(MinSidePanelWidth, width) : 0);
        host.IsVisible = visible;
        splitter.IsVisible = visible;
    }
}
