using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Views.Scenes;

/// <summary>"Scenes" explorer section. Keyboard: Enter opens, F2 renames, Delete deletes; double click opens.</summary>
public partial class ScenesPanelView : UserControl
{
    public ScenesPanelView()
    {
        InitializeComponent();
        SceneList.DoubleTapped += OnListDoubleTapped;
        SceneList.KeyDown += OnListKeyDown;
        AddHandler(TextBox.KeyDownEvent, OnRenameKeyDown, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, OnRenameLostFocus, RoutingStrategies.Bubble);
    }

    private ScenesPanelViewModel? ViewModel => DataContext as ScenesPanelViewModel;

    private void OnListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual source && source.FindAncestorOfType<TextBox>(includeSelf: true) is not null)
        {
            return;
        }

        ViewModel?.OpenCommand.Execute(null);
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || e.Source is TextBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
                vm.OpenCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.F2:
                vm.BeginRenameCommand.Execute(null);
                FocusRenameBox();
                e.Handled = true;
                break;
            case Key.Delete:
                vm.DeleteCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    private void FocusRenameBox() =>
        Dispatcher.UIThread.Post(() =>
        {
            var box = SceneList.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsVisible);
            if (box is not null)
            {
                box.Focus();
                box.SelectAll();
            }
        });

    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not TextBox { DataContext: SceneItemViewModel item } || ViewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            vm.CommitRenameCommand.Execute(item);
            SceneList.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelRenameCommand.Execute(item);
            SceneList.Focus();
            e.Handled = true;
        }
    }

    private void OnRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TextBox { DataContext: SceneItemViewModel { IsRenaming: true } item } && ViewModel is { } vm)
        {
            vm.CommitRenameCommand.Execute(item);
        }
    }
}
