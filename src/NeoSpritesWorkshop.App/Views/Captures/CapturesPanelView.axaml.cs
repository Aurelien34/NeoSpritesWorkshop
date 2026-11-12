using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeoSpritesWorkshop.App.ViewModels.Captures;

namespace NeoSpritesWorkshop.App.Views.Captures;

/// <summary>
/// "Captures" explorer section. Keyboard: Enter opens, F2 renames, Delete deletes; double click opens; dropping
/// <c>.nscap</c> files from the file manager imports them.
/// </summary>
public partial class CapturesPanelView : UserControl
{
    public CapturesPanelView()
    {
        InitializeComponent();
        CaptureList.DoubleTapped += OnListDoubleTapped;
        CaptureList.KeyDown += OnListKeyDown;
        AddHandler(TextBox.KeyDownEvent, OnRenameKeyDown, RoutingStrategies.Tunnel);
        AddHandler(LostFocusEvent, OnRenameLostFocus, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private CapturesPanelViewModel? ViewModel => DataContext as CapturesPanelViewModel;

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
            var box = CaptureList.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => t.IsVisible);
            if (box is not null)
            {
                box.Focus();
                box.SelectAll();
            }
        });

    private void OnRenameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not TextBox { DataContext: CaptureItemViewModel item } || ViewModel is not { } vm)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            vm.CommitRenameCommand.Execute(item);
            CaptureList.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelRenameCommand.Execute(item);
            CaptureList.Focus();
            e.Handled = true;
        }
    }

    private void OnRenameLostFocus(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TextBox { DataContext: CaptureItemViewModel { IsRenaming: true } item } && ViewModel is { } vm)
        {
            vm.CommitRenameCommand.Execute(item);
        }
    }

    private static IReadOnlyList<string> GetCaptureFiles(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles() is { } files
            ? files.Select(f => f.TryGetLocalPath()).OfType<string>()
                .Where(p => p.EndsWith(NeoGeo.Core.Capture.CaptureFile.Extension, StringComparison.OrdinalIgnoreCase)).ToList()
            : [];

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (ViewModel is { HasGame: true } && GetCaptureFiles(e).Count > 0)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var files = GetCaptureFiles(e);
        if (ViewModel is { HasGame: true } vm && files.Count > 0)
        {
            e.Handled = true;
            try
            {
                await vm.ImportFilesAsync(files);
            }
            catch (Exception ex)
            {
                // Event handler: never let an exception escape to the dispatcher.
                System.Diagnostics.Trace.TraceError($"Capture import failed: {ex}");
            }
        }
    }
}
