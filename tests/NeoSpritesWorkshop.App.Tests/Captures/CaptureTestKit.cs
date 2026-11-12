using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Project;
using NeoGeo.Core.Rom;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Core.Video;
using NeoGeo.Mame;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Tests.Shell;

namespace NeoSpritesWorkshop.App.Tests.Captures;

/// <summary>Synthetic captures and ROM sets (no real ROM), and a shell host with fake capture services.</summary>
internal static class CaptureTestKit
{
    public const string Game = "testgame";

    /// <summary>Sprite tiles from a random MAME region: every tile but 0 has opaque pixels.</summary>
    public static SpriteTileSet Tiles { get; } = CreateTiles();

    public static RomSet RomSet { get; } = new(Game, Tiles, FixTileSet.Empty, FixTileSet.Empty, ZoomRom.Default);

    /// <summary>
    /// A state with 4 objects:
    /// sprites 1–2: sticky chain of 2 columns at (16, 16), 2 tiles high;
    /// sprite 5: one column at (100, 48), 1 tile; sprite 6: one column right next to it at (116, 48), 1 tile (neighbours);
    /// sprite 10: one column off screen at (400, 300), 1 tile.
    /// Palettes 1–3 are distinct; the fix map has a few cells; auto-animation on, speed 3.
    /// </summary>
    public static VideoState CreateState()
    {
        var state = new VideoState();
        for (var pen = 0; pen < VideoState.PaletteBankWords; pen++)
        {
            state.PaletteRam[pen] = (ushort)((pen * 7) + 1);
        }

        SetSprite(state, 1, 16, 16, 2);
        SetTile(state, 1, 0, 1, 1);
        SetTile(state, 1, 1, 2, 1, anim: AutoAnim.ThreeBit);
        state.SetAttributes(2, new SpriteAttributes(15, 255, 0, sticky: true, 2, 0));
        SetTile(state, 2, 0, 3, 1);
        SetTile(state, 2, 1, 4, 1);

        SetSprite(state, 5, 100, 48, 1);
        SetTile(state, 5, 0, 5, 2);
        SetSprite(state, 6, 116, 48, 1);
        SetTile(state, 6, 0, 6, 2);

        SetSprite(state, 10, 400, 300, 1);
        SetTile(state, 10, 0, 7, 3);

        state.SetFixCell(2, 3, new FixCell(0x41, 1));
        state.SetFixCell(3, 3, new FixCell(0x42, 2));
        state.Registers.AutoAnimSpeed = 3;
        state.Registers.AutoAnimDisabled = false;
        state.Registers.AutoAnimCounter = 2;
        return state;
    }

    public static FrameCapture CreateCapture(string game = Game, long frame = 1234) =>
        new(new CaptureMeta(game) { Frame = frame, MameVersion = "0.276", TimestampUtc = new DateTimeOffset(2026, 11, 12, 21, 30, 0, TimeSpan.Zero) },
            CreateState());

    /// <summary>Writes a capture named like the plugin does in <paramref name="directory"/>.</summary>
    public static string WriteCapture(string directory, string game = Game, long frame = 1234, DateTimeOffset? time = null)
    {
        Directory.CreateDirectory(directory);
        var capture = CreateCapture(game, frame);
        var path = Path.Combine(directory, CaptureFile.GetFileName(capture.Meta, time ?? capture.Meta.TimestampUtc));
        CaptureFile.Write(capture, path);
        return path;
    }

    public static string NewTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "nsw-tests", "captures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>A shell host whose capture ROM provider and file pickers are fakes.</summary>
    public static ShellTestHost CreateHost(FakeRomProvider? roms = null, FakeCaptureFileDialogs? files = null) =>
        new(configureServices: s =>
        {
            s.AddSingleton<ICaptureRomProvider>(roms ?? new FakeRomProvider());
            s.AddSingleton<ICaptureFileDialogs>(files ?? new FakeCaptureFileDialogs());
            s.AddSingleton<ICaptureTrash>(new FolderTrash());
        });

    private static void SetSprite(VideoState state, int sprite, int x, int y, int size) =>
        state.SetAttributes(sprite, new SpriteAttributes(15, 255, y, false, size, x));

    private static void SetTile(VideoState state, int sprite, int index, int tile, int palette, AutoAnim anim = AutoAnim.None) =>
        state.SetTile(sprite, index, new SpriteTileEntry((uint)tile, palette, anim: anim));

    private static SpriteTileSet CreateTiles()
    {
        var random = new Random(42);
        var region = new byte[64 * SpriteTileSet.RawTileBytes];
        random.NextBytes(region);
        Array.Clear(region, 0, SpriteTileSet.RawTileBytes);
        return SpriteTileSet.FromMameRegion(region);
    }
}

/// <summary>ROM provider returning a fixed ROM set (or an error).</summary>
internal sealed class FakeRomProvider(RomSet? set = null, string? error = null) : ICaptureRomProvider
{
    private readonly string _cacheRoot = CaptureTestKit.NewTempDirectory();

    public RomSet? Set { get; set; } = error is null ? set ?? CaptureTestKit.RomSet : null;

    public string? Error { get; set; } = error;

    public int Requests { get; private set; }

    public RomCacheService Cache => new(_cacheRoot);

    public event EventHandler<string>? RomSetChanged;

    public Task<RomLoadResult> GetAsync(string game, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        Requests++;
        return Task.FromResult(Set is null ? new RomLoadResult(null, Error ?? "no ROM") : new RomLoadResult(Set, null));
    }

    public void Invalidate(string game) => RomSetChanged?.Invoke(this, game);
}

internal sealed class FakeCaptureFileDialogs : ICaptureFileDialogs
{
    public Queue<IReadOnlyList<string>> Imports { get; } = new();

    public Queue<string?> PngPaths { get; } = new();

    public List<string> SuggestedPngNames { get; } = [];

    public Task<IReadOnlyList<string>> PickCapturesToImportAsync() =>
        Task.FromResult(Imports.Count > 0 ? Imports.Dequeue() : (IReadOnlyList<string>)[]);

    public Task<string?> PickPngToSaveAsync(string suggestedFileName)
    {
        SuggestedPngNames.Add(suggestedFileName);
        return Task.FromResult(PngPaths.Count > 0 ? PngPaths.Dequeue() : null);
    }
}

/// <summary>Trash that never touches the real recycle bin.</summary>
internal sealed class FolderTrash : ICaptureTrash
{
    public List<string> Trashed { get; } = [];

    public void MoveToTrash(string path)
    {
        Trashed.Add(path);
        CaptureTrash.MoveToTrashFolder(path);
    }
}
