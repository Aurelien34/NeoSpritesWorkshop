using Avalonia.Controls;
using Avalonia.Platform.Storage;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Views.Dialogs;

namespace NeoSpritesWorkshop.App.Services.Dialogs;

/// <summary><see cref="IDialogService"/> based on the Avalonia storage provider and <see cref="MessageDialog"/>.</summary>
public sealed class DialogService : IDialogService
{
    /// <summary>Window owning the dialogs (set when the main window is created).</summary>
    public Window? Owner { get; set; }

    private static FilePickerFileType ProjectFileType => new(Loc.Get("FileType_Project"))
    {
        Patterns = ["*.ngp"],
        AppleUniformTypeIdentifiers = ["public.data"],
        MimeTypes = ["application/octet-stream"],
    };

    public async Task<string?> PickProjectToOpenAsync()
    {
        if (Owner?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.Get("Dialog_OpenProject_Title"),
            AllowMultiple = false,
            FileTypeFilter = [ProjectFileType, FilePickerFileTypes.All],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickProjectToSaveAsync(string title, string? suggestedPath)
    {
        if (Owner?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        var options = new FilePickerSaveOptions
        {
            Title = title,
            DefaultExtension = "ngp",
            ShowOverwritePrompt = true,
            FileTypeChoices = [ProjectFileType],
            SuggestedFileName = suggestedPath is null ? null : Path.GetFileName(suggestedPath),
        };
        var folder = suggestedPath is null ? null : Path.GetDirectoryName(suggestedPath);
        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
        {
            options.SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(folder);
        }

        var file = await storage.SaveFilePickerAsync(options);
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickFolderAsync(string title, string? startDirectory)
    {
        if (Owner?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return null;
        }

        var options = new FolderPickerOpenOptions { Title = title, AllowMultiple = false };
        if (!string.IsNullOrEmpty(startDirectory) && Directory.Exists(startDirectory))
        {
            options.SuggestedStartLocation = await storage.TryGetFolderFromPathAsync(startDirectory);
        }

        var folders = await storage.OpenFolderPickerAsync(options);
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task ShowMessageAsync(string title, string message, DialogSeverity severity = DialogSeverity.Information)
    {
        await AskAsync(title, message, [Loc.Get("Common_Ok")], 0, severity);
    }

    public Task<int> AskAsync(string title, string message, IReadOnlyList<string> choices, int cancelIndex) =>
        AskAsync(title, message, choices, cancelIndex, DialogSeverity.Information);

    private async Task<int> AskAsync(string title, string message, IReadOnlyList<string> choices, int cancelIndex, DialogSeverity severity)
    {
        if (Owner is null)
        {
            return cancelIndex;
        }

        var dialog = new MessageDialog(title, message, choices, cancelIndex, severity);
        var result = await dialog.ShowDialog<int?>(Owner);
        return result ?? cancelIndex;
    }
}
