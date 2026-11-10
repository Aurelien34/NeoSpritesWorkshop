using CommunityToolkit.Mvvm.ComponentModel;

namespace NeoSpritesWorkshop.App.ViewModels;

/// <summary>
/// A modal page displayed over the main window (first-run wizard, new project, settings).
/// Shown with <see cref="MainWindowViewModel.ShowOverlayAsync"/>, which completes when <see cref="Complete"/> is called.
/// </summary>
public abstract class OverlayViewModel : ObservableObject
{
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public abstract string Title { get; }

    /// <summary>True if the page was accepted, false if cancelled.</summary>
    public Task<bool> Completion => _completion.Task;

    public bool IsCompleted => _completion.Task.IsCompleted;

    protected void Complete(bool accepted) => _completion.TrySetResult(accepted);
}
