using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.ViewModels.Code;

namespace NeoSpritesWorkshop.App.Views.Code;

/// <summary>The 68000 / vasm Motorola highlighting (<c>Assets/Syntax/Asm68k.*.xshd</c>), one definition per theme.</summary>
public static class Asm68kHighlighting
{
    private static readonly Dictionary<bool, IHighlightingDefinition> Cache = [];

    /// <summary>Highlighting for the dark or light variant (loaded once).</summary>
    public static IHighlightingDefinition Get(bool dark)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(dark, out var definition))
            {
                var uri = new Uri($"avares://NeoSpritesWorkshop/Assets/Syntax/Asm68k.{(dark ? "dark" : "light")}.xshd");
                using var stream = AssetLoader.Open(uri);
                using var reader = System.Xml.XmlReader.Create(stream);
                definition = HighlightingLoader.Load(reader, HighlightingManager.Instance);
                Cache[dark] = definition;
            }

            return definition;
        }
    }

    /// <summary>True for the dark variant of <paramref name="variant"/> (default: dark).</summary>
    public static bool IsDark(ThemeVariant? variant) => variant != ThemeVariant.Light;
}

/// <summary>Folds each data block of the generated file, from its comment line to its <c>_end</c> label.</summary>
public static class CodeFolding
{
    /// <summary>Replaces the folds of <paramref name="manager"/> by those of <paramref name="blocks"/>, keeping the state of blocks that remain.</summary>
    public static void Update(FoldingManager manager, AvaloniaEdit.Document.TextDocument document, IReadOnlyList<CodeBlockInfo> blocks)
    {
        var folds = new List<NewFolding>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block.FirstLine < 1 || block.LastLine > document.LineCount || block.LastLine <= block.FirstLine)
            {
                continue;
            }

            var first = document.GetLineByNumber(block.FirstLine);
            var last = document.GetLineByNumber(block.LastLine);
            folds.Add(new NewFolding(first.Offset, last.EndOffset)
            {
                Name = block.Label,
                DefaultClosed = false,
            });
        }

        manager.UpdateFoldings(folds, -1);
    }
}

/// <summary><see cref="ICodeFileService"/> on the main window (<see cref="DialogService.Owner"/>).</summary>
public sealed class CodeFileService(DialogService dialogs) : ICodeFileService
{
    public async Task<string?> PickAssemblyToSaveAsync(string suggestedPath)
    {
        if (dialogs.Owner?.StorageProvider is not { CanSave: true } storage)
        {
            return null;
        }

        var directory = Path.GetDirectoryName(suggestedPath);
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.Get("Code_SaveTitle"),
            DefaultExtension = "s",
            ShowOverwritePrompt = true,
            SuggestedFileName = Path.GetFileName(suggestedPath),
            SuggestedStartLocation = string.IsNullOrEmpty(directory) || !Directory.Exists(directory)
                ? null
                : await storage.TryGetFolderFromPathAsync(directory),
            FileTypeChoices =
            [
                new FilePickerFileType(Loc.Get("Code_FileType")) { Patterns = ["*.s", "*.asm", "*.inc"] },
                FilePickerFileTypes.All,
            ],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<bool> SetClipboardTextAsync(string text)
    {
        if (dialogs.Owner?.Clipboard is not { } clipboard)
        {
            return false;
        }

        await clipboard.SetTextAsync(text);
        return true;
    }

    public async Task<bool> OpenFolderAsync(string directory)
    {
        if (dialogs.Owner?.Launcher is not { } launcher)
        {
            return false;
        }

        return await launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(directory));
    }
}
