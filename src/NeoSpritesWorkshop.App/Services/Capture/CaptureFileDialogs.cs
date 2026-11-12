using Avalonia.Platform.Storage;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;

namespace NeoSpritesWorkshop.App.Services.Capture;

/// <summary>File pickers of the capture view (import of <c>.nscap</c> files, PNG export).</summary>
public interface ICaptureFileDialogs
{
    /// <summary>Asks for capture files to import; empty when cancelled.</summary>
    Task<IReadOnlyList<string>> PickCapturesToImportAsync();

    /// <summary>Asks where to save a PNG image; null when cancelled.</summary>
    Task<string?> PickPngToSaveAsync(string suggestedFileName);
}

/// <summary><see cref="ICaptureFileDialogs"/> on the storage provider of the main window (owner of <see cref="DialogService"/>).</summary>
public sealed class CaptureFileDialogs(DialogService dialogs) : ICaptureFileDialogs
{
    private static FilePickerFileType CaptureFileType => new(Loc.Get("Capture_FileType"))
    {
        Patterns = ["*.nscap"],
        AppleUniformTypeIdentifiers = ["public.data"],
        MimeTypes = ["application/octet-stream"],
    };

    public async Task<IReadOnlyList<string>> PickCapturesToImportAsync()
    {
        if (dialogs.Owner?.StorageProvider is not { CanOpen: true } storage)
        {
            return [];
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.Get("Capture_ImportTitle"),
            AllowMultiple = true,
            FileTypeFilter = [CaptureFileType, FilePickerFileTypes.All],
        });
        return files.Select(f => f.TryGetLocalPath()).OfType<string>().ToList();
    }

    public async Task<string?> PickPngToSaveAsync(string suggestedFileName)
    {
        if (dialogs.Owner?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.Get("Capture_ExportPngTitle"),
            DefaultExtension = "png",
            ShowOverwritePrompt = true,
            SuggestedFileName = suggestedFileName,
            FileTypeChoices = [FilePickerFileTypes.ImagePng],
        });
        return file?.TryGetLocalPath();
    }
}
