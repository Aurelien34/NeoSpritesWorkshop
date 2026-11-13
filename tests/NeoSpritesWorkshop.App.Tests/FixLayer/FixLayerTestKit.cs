using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.FixLayers;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.Tests.FixLayers;

/// <summary>Synthetic fix tiles (random S-ROM and SFIX, no real ROM) and helpers to open the fix layer editor.</summary>
internal static class FixLayerTestKit
{
    public const string Game = CaptureTestKit.Game;

    public static FixTileSet GameFix { get; } = CreateFix(11);

    public static FixTileSet BiosFix { get; } = CreateFix(12);

    /// <summary>Sprite tiles of the scene kit (opaque) with the synthetic fix tiles.</summary>
    public static RomSet RomSet { get; } = new(Game, SceneTestKit.OpaqueTiles, GameFix, BiosFix, ZoomRom.Default);

    public static ShellTestHost CreateHost(RomSet? roms = null, IFixPaletteEditorLauncher? paletteEditor = null) =>
        new(configureServices: s =>
        {
            s.AddSingleton<NeoSpritesWorkshop.App.Services.Capture.ICaptureRomProvider>(new FakeRomProvider(roms ?? RomSet));
            s.AddSingleton<NeoSpritesWorkshop.App.Services.Capture.ICaptureFileDialogs>(new FakeCaptureFileDialogs());
            s.AddSingleton<NeoSpritesWorkshop.App.Services.Capture.ICaptureTrash>(new FolderTrash());
            if (paletteEditor is not null)
            {
                s.AddSingleton(paletteEditor);
            }
        });

    /// <summary>A new project with fix palettes: slot n uses a distinct palette (ids 1–16).</summary>
    public static NeoProject NewProject(ShellTestHost host)
    {
        var session = host.Services.GetRequiredService<IProjectSession>();
        session.New(Game, null);
        var project = session.Project!;
        for (var slot = 0; slot < FixLayerModel.PaletteCount; slot++)
        {
            var id = project.Palettes.Add(SceneTestKit.MakePalette(slot + 1));
            project.Fix.SetPaletteId(slot, id);
        }

        return project;
    }

    /// <summary>Opens the editor of the session's project through the registered launcher and waits for the ROM set.</summary>
    public static async Task<FixLayerEditorViewModel> OpenEditorAsync(ShellTestHost host)
    {
        var launcher = host.Services.GetRequiredService<FixLayerEditorLauncher>();
        var editor = launcher.OpenEditor(host.Services.GetRequiredService<IProjectSession>().Project!);
        await editor.LoadTask;
        Flush();
        return editor;
    }

    public static IUndoStack Undo(ShellTestHost host) => host.Services.GetRequiredService<IProjectSession>().UndoStack;

    public static void Flush()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
        }
    }

    /// <summary>Pixel (x, y) of a cell as the editor should draw it (no underlay): palette color, 0 for index 0.</summary>
    public static uint ExpectedPixel(NeoProject project, FixTileSet tiles, int column, int row, int x, int y)
    {
        var cell = project.Fix[column, row];
        var index = tiles.GetTilePixels(FixLayerModel.TileOf(cell))[(y * 8) + x];
        var palette = project.Palettes.GetById(project.Fix.GetPaletteId(FixLayerModel.PaletteOf(cell))).Palette;
        return index == 0 ? 0 : palette.Argb[index];
    }

    /// <summary>Whether the 8 × 8 pixels of a cell in the editor picture match the model.</summary>
    public static bool CellMatches(FixLayerEditorViewModel editor, FixTileSet tiles, int column, int row)
    {
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                if (editor.Image[(column * 8) + x, (row * 8) + y] != ExpectedPixel(editor.Project, tiles, column, row, x, y))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public static string Snapshot(NeoProject project) => ProjectSerializer.Serialize(project);

    public static Palette PaletteOfSlot(NeoProject project, int slot) => project.Palettes.GetById(project.Fix.GetPaletteId(slot)).Palette;

    private static FixTileSet CreateFix(int seed)
    {
        var rom = new byte[FixLayerPictures.PickerTileCount * FixTileSet.RawTileBytes];
        new Random(seed).NextBytes(rom);
        return FixTileSet.FromRom(rom);
    }
}

/// <summary>Palette editor launcher that records the calls (stands for T26).</summary>
internal sealed class RecordingPaletteEditorLauncher : IFixPaletteEditorLauncher
{
    public bool IsAvailable => true;

    public List<int> Opened { get; } = [];

    public void Open(NeoProject project, int slot) => Opened.Add(slot);
}
