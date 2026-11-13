using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Code;

namespace NeoSpritesWorkshop.App.Tests.Code;

/// <summary>Scripted <see cref="ICodeFileService"/>.</summary>
internal sealed class FakeCodeFileService : ICodeFileService
{
    public Queue<string?> SavePaths { get; } = new();

    public List<string> SuggestedPaths { get; } = [];

    public string? Clipboard { get; private set; }

    public bool ClipboardAvailable { get; set; } = true;

    public List<string> OpenedFolders { get; } = [];

    public Task<string?> PickAssemblyToSaveAsync(string suggestedPath)
    {
        SuggestedPaths.Add(suggestedPath);
        return Task.FromResult(SavePaths.Count > 0 ? SavePaths.Dequeue() : null);
    }

    public Task<bool> SetClipboardTextAsync(string text)
    {
        if (ClipboardAvailable)
        {
            Clipboard = text;
        }

        return Task.FromResult(ClipboardAvailable);
    }

    public Task<bool> OpenFolderAsync(string directory)
    {
        OpenedFolders.Add(directory);
        return Task.FromResult(true);
    }
}

internal static class CodeTestKit
{
    /// <summary>A project with <paramref name="objects"/> objects of one column of <paramref name="tiles"/> tiles.</summary>
    public static NeoProject CreateProject(int objects, int tiles = 2, int distinctPalettes = 1, string sceneName = "scene")
    {
        var project = NeoProject.CreateNew("testgame", sceneName);
        var ids = new List<int>();
        for (var i = 0; i < distinctPalettes; i++)
        {
            var colors = new ushort[16];
            colors[1] = (ushort)(0x0111 * (i + 1));
            ids.Add(project.Palettes.Add(new Palette(colors)));
        }

        for (var o = 0; o < objects; o++)
        {
            var obj = new SpriteObject { Name = $"obj{o}", X = (o * 16) % 320, Y = 16 };
            var column = new SpriteColumn();
            for (var t = 0; t < tiles; t++)
            {
                column.Tiles.Add(new SpriteTileRef((uint)(100 + o + t), ids[(o + t) % ids.Count]));
            }

            obj.Columns.Add(column);
            project.Scenes[0].Objects.Add(obj);
        }

        return project;
    }

    /// <summary>The scripted file service and the panel of a host, with a short regeneration delay.</summary>
    public static (CodePanelViewModel Panel, FakeCodeFileService Files) GetPanel(ShellTestHost host)
    {
        var panel = host.Services.GetRequiredService<CodePanelViewModel>();
        panel.Delay = TimeSpan.FromMilliseconds(10);
        return (panel, (FakeCodeFileService)host.Services.GetRequiredService<ICodeFileService>());
    }

    public static ShellTestHost CreateHost() =>
        new(configureServices: s => s.AddSingleton<ICodeFileService, FakeCodeFileService>());
}
