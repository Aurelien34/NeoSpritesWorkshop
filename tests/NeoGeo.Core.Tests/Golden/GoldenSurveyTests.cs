using NeoGeo.Core.Capture;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Tests.Graphics;
using NeoGeo.Core.Video;

namespace NeoGeo.Core.Tests.Golden;

/// <summary>
/// Helper to choose new golden scenes (docs/plan/reference/golden-corpus.md), skipped unless
/// <c>NSW_GOLDEN_SURVEY_DIR</c> points to a folder of captures made by <c>capture.ps1 -Game ... -OutDir</c>.
/// For each capture: pixels different from MAME and what the frame contains (zoomed sprites, sprites per line,
/// auto-animated tiles, fix pixels); also writes <c>contact-sheet.png</c> (half-size snapshots, in file order) into
/// that folder.
/// </summary>
[Trait("Category", "RequiresRoms")]
public sealed class GoldenSurveyTests(ITestOutputHelper output)
{
    private const string SurveyVar = "NSW_GOLDEN_SURVEY_DIR";

    [Fact]
    public void Survey()
    {
        var dir = Environment.GetEnvironmentVariable(SurveyVar);
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir) || GoldenCorpus.Directory is null)
        {
            Assert.Skip($"{SurveyVar} is not set (scene survey helper).");
        }

        var files = Directory.GetFiles(dir, "*.nscap", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var snaps = new List<PixelBuffer>();
        var renderer = new LspcRenderer();
        var frame = FrameBuffer.Create();
        var unlimited = FrameBuffer.Create();
        var noLimits = RenderOptions.Default with { EnforceSpriteLimits = false };
        foreach (var file in files)
        {
            var capture = CaptureFile.Read(file);
            var expected = PngReader.Read(new MemoryStream(capture.SnapshotPng!));
            snaps.Add(expected);
            if (!GoldenCorpus.TryGetRoms(capture.Meta.Game, out var roms, out var error))
            {
                output.WriteLine($"{Path.GetFileName(file)}: no ROMs ({error})");
                continue;
            }

            renderer.Render(capture.VideoState, roms, RenderOptions.Default, frame);
            var diff = GoldenComparer.CountDifferences(expected, frame.Image);
            if (diff > 0)
            {
                GoldenComparer.WriteDiffPng(Path.ChangeExtension(file, ".diff.png"), expected, frame.Image);
            }

            // pixels changed when the 96 sprites per line limit is lifted: the frame depends on the limit
            renderer.Render(capture.VideoState, roms, noLimits, unlimited);
            var limited = GoldenComparer.CountDifferences(unlimited.Image, frame.Image);
            renderer.Render(capture.VideoState, roms, RenderOptions.Default, frame);
            output.WriteLine($"{snaps.Count - 1,3} {Path.GetFileName(file)}: diff {diff}, limit px {limited}{(diff > 0 ? " (" + GoldenComparer.DescribeRows(expected, frame.Image) + ")" : "")}, {Describe(capture.VideoState, frame)}");
        }

        WriteContactSheet(Path.Combine(dir, "contact-sheet.png"), snaps);
    }

    private static string Describe(VideoState state, FrameBuffer frame)
    {
        var drawn = new HashSet<int>();
        var maxPerLine = 0;
        var line = new HashSet<int>();
        for (var y = 0; y < frame.Height; y++)
        {
            line.Clear();
            for (var x = 0; x < frame.Width; x++)
            {
                var owner = frame.OwnerSprite[(y * frame.Width) + x];
                if (owner != FrameBuffer.NoSprite)
                {
                    line.Add(owner);
                    drawn.Add(owner);
                }
            }

            maxPerLine = Math.Max(maxPerLine, line.Count);
        }

        int zoomed = 0, animTiles = 0, offScreen = 0;
        foreach (var sprite in drawn)
        {
            if ((state.Vram[0x8000 + sprite] & 0x0FFF) != 0x0FFF)
            {
                zoomed++;
            }

            var x = state.Vram[0x8400 + sprite] >> 7;
            if (x > 320 - 16)
            {
                offScreen++; // wraps around the right edge (x 304-511)
            }

            for (var tile = 0; tile < 32; tile++)
            {
                if ((state.Vram[(sprite * 64) + (tile * 2) + 1] & 0x0C) != 0)
                {
                    animTiles++;
                }
            }
        }

        var fixPixels = frame.FixMask.Count(m => m);
        var regs = state.Registers;
        return $"sprites {drawn.Count} (max {maxPerLine}/line, zoomed {zoomed}, x>304 {offScreen}), anim tiles {animTiles}"
            + $"{(regs.AutoAnimDisabled ? " (disabled)" : "")}, fix px {fixPixels}, modulo {regs.VramModulo}";
    }

    private static void WriteContactSheet(string path, List<PixelBuffer> snaps)
    {
        const int Columns = 6, W = 160, H = 112;
        var rows = Math.Max(1, (snaps.Count + Columns - 1) / Columns);
        var sheet = new PixelBuffer(Columns * W, rows * H);
        for (var i = 0; i < snaps.Count; i++)
        {
            var snap = snaps[i];
            int ox = (i % Columns) * W, oy = (i / Columns) * H;
            for (var y = 0; y < H; y++)
            {
                for (var x = 0; x < W; x++)
                {
                    sheet[ox + x, oy + y] = snap[Math.Min(snap.Width - 1, x * 2), Math.Min(snap.Height - 1, y * 2)] | 0xFF000000;
                }
            }
        }

        PngWriter.Write(path, sheet);
    }
}
