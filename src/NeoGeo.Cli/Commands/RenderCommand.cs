using NeoGeo.Core.Capture;
using NeoGeo.Core.Export;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Rom.Sources;
using NeoGeo.Core.Video;

namespace NeoGeo.Cli.Commands;

/// <summary><c>neosprites render</c>: scene to PNG through the LSPC renderer.</summary>
internal sealed class RenderCommand : ICommand
{
    public IReadOnlyList<string> ValueOptions { get; } = ["scale", "anim-frame", "scene"];

    public IReadOnlyList<string> FlagOptions { get; } = ["full-plane"];

    public string Help => $"""
        Usage: neosprites render <capture.nscap|project.ngp> <output.png> [--scale N] [--full-plane] [--anim-frame N] [--scene <name>]

        Renders a capture, or a scene of a project, as the hardware would draw it (LSPC line by line). The ROMs
        of the game must be in the ROM region cache.

        Options:
          --scale N        Integer enlargement, 1 to 16. Default: 1
          --full-plane     Render the whole 512 x 512 plane instead of the 320 x 224 screen
          --anim-frame N   Force the auto-animation counter (0 to 7)
          --scene <name>   Scene to render (projects only). Default: the first scene

        {CliApp.GlobalOptionsHelp}
        """;

    public int Execute(ParsedArgs args, CliContext context)
    {
        args.RequirePositionals(2, 2);
        string input = args.Positionals[0], output = args.Positionals[1];
        int scale = args.GetInt("scale", 1, 16) ?? 1;
        int? animFrame = args.GetInt("anim-frame", 0, 7);
        if (!File.Exists(input))
        {
            throw new CliException(ExitCodes.FileNotFound, $"File \"{input}\" not found.");
        }

        VideoState state;
        string gameCode;
        if (input.EndsWith(CaptureFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var capture = CaptureFile.Read(input);
                state = capture.VideoState;
                gameCode = capture.Meta.Game;
            }
            catch (CaptureFormatException ex)
            {
                throw new CliException(ExitCodes.Validation, ex.Message);
            }
        }
        else
        {
            var project = context.LoadProject(input).Project;
            var scene = CliContext.SelectScene(project, args.Get("scene"));
            if (string.IsNullOrWhiteSpace(project.GameCode))
            {
                throw new CliException(ExitCodes.MissingRom, "The project has no game code: the ROMs to render with are unknown.");
            }

            try
            {
                state = VramBuilder.Build(project, scene.Id);
            }
            catch (ExportException ex)
            {
                throw new CliException(ExitCodes.Validation, ex.Message);
            }

            gameCode = project.GameCode;
        }

        var cacheDir = CliContext.ResolveRomCacheDirectory(args);
        var provider = new RomSetProvider(CliContext.OpenCache(cacheDir));
        if (!provider.TryGet(gameCode, out var roms, out var error))
        {
            throw new CliException(ExitCodes.MissingRom, $"ROM set of \"{gameCode}\" not available in \"{cacheDir}\": {error}");
        }

        var area = args.Has("full-plane") ? RenderArea.FullPlane : RenderArea.Visible;
        var frame = FrameBuffer.Create(area);
        new LspcRenderer().Render(state, roms, RenderOptions.Default with { Area = area, AutoAnimFrameOverride = animFrame }, frame);

        CliContext.EnsureParentDirectory(output);
        PngWriter.Write(output, PngExporter.Scale(frame.Image, scale));
        context.Out.WriteLine($"Wrote {output} ({frame.Width * scale}x{frame.Height * scale}).");
        return ExitCodes.Success;
    }
}
