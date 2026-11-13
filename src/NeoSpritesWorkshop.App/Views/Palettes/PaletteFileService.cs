using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Views.Palettes;

/// <summary><see cref="IPaletteFileService"/> on the main window (<see cref="DialogService.Owner"/>).</summary>
public sealed class PaletteFileService(DialogService dialogs) : IPaletteFileService
{
    private static FilePickerFileType AsmType => new(Loc.Get("Palette_FileType")) { Patterns = ["*.s", "*.asm", "*.inc", "*.txt"] };

    public async Task<bool> SetClipboardTextAsync(string text)
    {
        if (dialogs.Owner?.Clipboard is not { } clipboard)
        {
            return false;
        }

        await clipboard.SetTextAsync(text);
        return true;
    }

    public async Task<string?> GetClipboardTextAsync() =>
        dialogs.Owner?.Clipboard is { } clipboard ? await clipboard.TryGetTextAsync() : null;

    public async Task<string?> PickAsmToOpenAsync()
    {
        if (dialogs.Owner?.StorageProvider is not { CanOpen: true } storage)
        {
            return null;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.Get("Palette_ImportTitle"),
            AllowMultiple = false,
            FileTypeFilter = [AsmType, FilePickerFileTypes.All],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickAsmToSaveAsync(string suggestedFileName)
    {
        if (dialogs.Owner?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.Get("Palette_ExportTitle"),
            DefaultExtension = "s",
            ShowOverwritePrompt = true,
            SuggestedFileName = suggestedFileName,
            FileTypeChoices = [AsmType, FilePickerFileTypes.All],
        });
        return file?.TryGetLocalPath();
    }
}
