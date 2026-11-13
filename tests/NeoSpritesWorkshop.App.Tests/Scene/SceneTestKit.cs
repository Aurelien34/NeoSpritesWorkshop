using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoGeo.Core.Rom;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>Synthetic scenes (no real ROM) and a shell host with a fake ROM provider and fix editor launcher.</summary>
internal static class SceneTestKit
{
    public const string Game = CaptureTestKit.Game;

    /// <summary>Sprite tiles where every tile, tile 0 included, has opaque pixels (random MAME region).</summary>
    public static SpriteTileSet OpaqueTiles { get; } = CreateOpaqueTiles();

    public static RomSet OpaqueRomSet { get; } = new(Game, OpaqueTiles, FixTileSet.Empty, FixTileSet.Empty, ZoomRom.Default);

    /// <summary>
    /// A shell host whose ROM provider returns <paramref name="roms"/> (default: the capture kit's tiles, tile 0
    /// transparent) and whose fix editor launcher is <paramref name="fixEditor"/> (default: the placeholder).
    /// </summary>
    public static ShellTestHost CreateHost(RomSet? roms = null, IFixLayerEditorLauncher? fixEditor = null) =>
        new(configureServices: s =>
        {
            s.AddSingleton<ICaptureRomProvider>(new FakeRomProvider(roms));
            s.AddSingleton<ICaptureFileDialogs>(new FakeCaptureFileDialogs());
            s.AddSingleton<ICaptureTrash>(new FolderTrash());
            if (fixEditor is not null)
            {
                s.AddSingleton(fixEditor);
            }
        });

    /// <summary>A new project in the session with a few palettes; returns its first scene.</summary>
    public static SceneModel NewProject(ShellTestHost host)
    {
        var session = host.Services.GetRequiredService<IProjectSession>();
        session.New(Game, null);
        var project = session.Project!;
        project.Palettes.Add(MakePalette(1));
        project.Palettes.Add(MakePalette(2));
        project.Palettes.Add(MakePalette(3));
        return project.Scenes[0];
    }

    public static Palette MakePalette(int seed)
    {
        var raw = new ushort[Palette.Size];
        for (var i = 1; i < raw.Length; i++)
        {
            raw[i] = (ushort)((seed * 1237) + (i * 311));
        }

        return new Palette(raw);
    }

    /// <summary>An object of <paramref name="columns"/> columns of <paramref name="tiles"/> tiles.</summary>
    public static SpriteObject MakeObject(int x, int y, int columns = 1, int tiles = 1, int paletteId = 1, uint firstTile = 1, string? name = null)
    {
        var obj = new SpriteObject { X = x, Y = y, Name = name };
        for (var c = 0; c < columns; c++)
        {
            var column = new SpriteColumn();
            for (var t = 0; t < tiles; t++)
            {
                column.Tiles.Add(new SpriteTileRef(firstTile + (uint)((c * tiles) + t), paletteId));
            }

            obj.Columns.Add(column);
        }

        return obj;
    }

    /// <summary>
    /// Adds objects to the scene through the undo stack and opens the scene document (ROM loaded, refreshed).
    /// Default scene: A (16, 16) 2 columns × 2 tiles, B (100, 48) 1 × 1, C (116, 48) 1 × 1, D (200, 100) 1 × 2.
    /// </summary>
    public static async Task<SceneDocumentViewModel> OpenSceneAsync(ShellTestHost host, SceneModel scene, IEnumerable<SpriteObject>? objects = null)
    {
        var session = host.Services.GetRequiredService<IProjectSession>();
        var list = (objects ?? DefaultObjects()).ToList();
        if (list.Count > 0)
        {
            session.UndoStack.Execute(new AddObjectsCommand(scene, list));
        }

        var doc = host.Services.GetRequiredService<ScenesPanelViewModel>().OpenScene(scene);
        await doc.LoadTask;
        Flush();
        return doc;
    }

    public static List<SpriteObject> DefaultObjects() =>
    [
        MakeObject(16, 16, columns: 2, tiles: 2, paletteId: 1, firstTile: 1, name: "A"),
        MakeObject(100, 48, paletteId: 2, firstTile: 5, name: "B"),
        MakeObject(116, 48, paletteId: 2, firstTile: 6, name: "C"),
        MakeObject(200, 100, tiles: 2, paletteId: 3, firstTile: 7, name: "D"),
    ];

    /// <summary>Runs the pending dispatcher jobs (coalesced refreshes of the documents and of the status monitor).</summary>
    public static void Flush()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
        }
    }

    public static string Snapshot(NeoProject project) => ProjectSerializer.Serialize(project);

    private static SpriteTileSet CreateOpaqueTiles()
    {
        var random = new Random(7);
        var region = new byte[64 * SpriteTileSet.RawTileBytes];
        random.NextBytes(region);
        return SpriteTileSet.FromMameRegion(region);
    }
}

/// <summary>Fix layer editor launcher that records the calls (stands for T25).</summary>
internal sealed class RecordingFixEditorLauncher : IFixLayerEditorLauncher
{
    public bool IsAvailable { get; set; } = true;

    public List<(int Column, int Row)> Opened { get; } = [];

    public void Open(NeoProject project, int column, int row) => Opened.Add((column, row));
}
