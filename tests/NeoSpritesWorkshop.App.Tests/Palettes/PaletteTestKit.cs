using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Palettes;

namespace NeoSpritesWorkshop.App.Tests.Palettes;

/// <summary>Scripted <see cref="IPaletteFileService"/>.</summary>
internal sealed class FakePaletteFileService : IPaletteFileService
{
    public string? Clipboard { get; set; }

    public Queue<string?> OpenPaths { get; } = new();

    public Queue<string?> SavePaths { get; } = new();

    public List<string> SuggestedNames { get; } = [];

    public Task<bool> SetClipboardTextAsync(string text)
    {
        Clipboard = text;
        return Task.FromResult(true);
    }

    public Task<string?> GetClipboardTextAsync() => Task.FromResult(Clipboard);

    public Task<string?> PickAsmToOpenAsync() => Task.FromResult(OpenPaths.Count > 0 ? OpenPaths.Dequeue() : null);

    public Task<string?> PickAsmToSaveAsync(string suggestedFileName)
    {
        SuggestedNames.Add(suggestedFileName);
        return Task.FromResult(SavePaths.Count > 0 ? SavePaths.Dequeue() : null);
    }
}

internal static class PaletteTestKit
{
    /// <summary>A shell host with fake ROMs (scene rendering), capture services and palette file service.</summary>
    public static ShellTestHost CreateHost() =>
        new(configureServices: s =>
        {
            s.AddSingleton<ICaptureRomProvider>(new FakeRomProvider(CaptureTestKit.RomSet));
            s.AddSingleton<ICaptureFileDialogs>(new FakeCaptureFileDialogs());
            s.AddSingleton<ICaptureTrash>(new FolderTrash());
            s.AddSingleton<IPaletteFileService, FakePaletteFileService>();
        });

    public static (PalettesPanelViewModel Panel, FakePaletteFileService Files) GetPanel(ShellTestHost host) =>
        (host.Services.GetRequiredService<PalettesPanelViewModel>(),
         (FakePaletteFileService)host.Services.GetRequiredService<IPaletteFileService>());
}
