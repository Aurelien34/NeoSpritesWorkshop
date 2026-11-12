using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project.Legacy;
using NeoGeo.Core.Video;
using NeoGeo.Mame.Inject;
using NeoGeo.TestSupport;

namespace NeoGeo.Mame.Tests.Inject;

/// <summary>
/// Manual check of T15 with a real, windowed MAME (no app UI for the injection yet). Skipped unless
/// <c>NSW_INJECT_MANUAL</c> is set:
/// <code>
/// $env:NSW_INJECT_MANUAL = "1"            # or the path of a .ngp / v2 project (default: tests/data/legacy/back_puzzle.ngp)
/// $env:NSW_INJECT_GAME = "pbobblen"       # optional, default: the project game, else pbobblen
/// dotnet test src/NeoSpritesWorkshop.sln --filter ManualInjection --logger "console;verbosity=detailed"
/// </code>
/// MAME starts in a window; after 8 s the scene is injected (frozen) and <c>preview.png</c> (the app preview of the
/// same scene, rendered by LspcRenderer) is written to the folder printed in the output. Use the MAME menu
/// (Tab > Plugin Options > NeoSprites Workshop > Release injection) to release it, then close MAME to end the test.
/// </summary>
public sealed class ManualInjectionTests
{
    [Trait("Category", "RequiresRoms")]
    [RequiresRomsFact]
    public async Task ManualInjection_WindowedMame()
    {
        var setting = Environment.GetEnvironmentVariable("NSW_INJECT_MANUAL");
        if (string.IsNullOrWhiteSpace(setting))
        {
            Assert.Skip("Manual test: set NSW_INJECT_MANUAL=1 (or a project path).");
        }

        var mame = RealMame.Installation ?? throw new InvalidOperationException("No MAME executable in NSW_MAME_DIR.");
        var plugins = RealMame.RepositoryPlugins ?? throw new InvalidOperationException("mame/plugins/nsworkshop not found.");
        var projectPath = File.Exists(setting) ? setting : Path.Combine(TestEnvironment.LegacyDataDir!, "back_puzzle.ngp");
        var project = DefaultProjectSerializer.Create().Load(projectPath).Project;
        var scene = project.Scenes[0];
        var game = Environment.GetEnvironmentVariable("NSW_INJECT_GAME") is { Length: > 0 } g ? g
            : project.GameCode is { Length: > 0 } code ? code : "pbobblen";
        var output = TestContext.Current.TestOutputHelper;
        var ct = TestContext.Current.CancellationToken;

        var folder = Path.Combine(Path.GetTempPath(), "nsw-inject-manual");
        Directory.CreateDirectory(folder);
        using var launcher = new MameLauncher(mame, MameConfiguration.Default(mame.Directory));
        using var session = launcher.Launch(game, new MameLaunchOptions
        {
            ExchangeDirectory = Path.Combine(folder, "exchange"),
            PluginsDirectory = plugins,
            NoReadConfig = true,
            RomPaths = [TestEnvironment.RomsDir!],
            WorkingDirectory = folder,
            Window = true,
        });
        try
        {
            await Task.Delay(8000, ct);
            var cache = new RomCacheService(Path.Combine(folder, "roms"));
            await cache.EnsureAsync(session.Channel, game, session.Channel.Status?.MameVersion, ct: ct);
            var state = NeoGeo.Core.Export.VramBuilder.Build(project, scene.Id);
            if (cache.Source.TryLoad(game, out var roms, out var error))
            {
                var frame = FrameBuffer.Create();
                new LspcRenderer().Render(state, roms!, RenderOptions.Default, frame);
                PngWriter.Write(Path.Combine(folder, "preview.png"), frame.Image);
            }
            else
            {
                output?.WriteLine($"No preview: {error}");
            }

            await session.Channel.InjectAsync(InjectionBuilder.FromVideoState(state), ct: ct);
            output?.WriteLine($"Injected {projectPath} (scene '{scene.Name}') into {game}; preview: {Path.Combine(folder, "preview.png")}");
            await session.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMinutes(10), ct);
        }
        finally
        {
            session.Kill();
            foreach (var line in session.Output)
            {
                output?.WriteLine(line);
            }
        }
    }
}
