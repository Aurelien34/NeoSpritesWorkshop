namespace NeoSpritesWorkshop.App.Services.Dialogs;

public enum DialogSeverity
{
    Information,
    Warning,
    Error,
}

/// <summary>File/folder pickers (via the Avalonia <c>StorageProvider</c>), messages and choices.</summary>
public interface IDialogService
{
    /// <summary>Asks for a project file to open (.ngp, v1 or v2). Returns a local path or null.</summary>
    Task<string?> PickProjectToOpenAsync();

    /// <summary>Asks where to save a project. Returns a local path or null.</summary>
    Task<string?> PickProjectToSaveAsync(string title, string? suggestedPath);

    /// <summary>Asks for a folder. Returns a local path or null.</summary>
    Task<string?> PickFolderAsync(string title, string? startDirectory);

    Task ShowMessageAsync(string title, string message, DialogSeverity severity = DialogSeverity.Information);

    /// <summary>
    /// Shows <paramref name="message"/> with one button per entry of <paramref name="choices"/> and returns the
    /// index of the clicked button, or <paramref name="cancelIndex"/> if the dialog is dismissed.
    /// The first choice is the default (Enter); <paramref name="cancelIndex"/> is triggered by Escape.
    /// </summary>
    Task<int> AskAsync(string title, string message, IReadOnlyList<string> choices, int cancelIndex, DialogSeverity severity = DialogSeverity.Information);
}
