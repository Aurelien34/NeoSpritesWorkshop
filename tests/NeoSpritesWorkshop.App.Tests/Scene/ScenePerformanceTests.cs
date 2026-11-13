using System.Diagnostics;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Tests.Controls;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>
/// Fluidity target of T23: at least 30 frames per second while dragging objects of a 380-sprite scene.
/// The drag render path is timed per frame: VRAM patch + LSPC render of the 512 × 512 plane (view model), then the
/// canvas frame (bitmap upload and Skia drawing at ×3 in a 1200 × 800 viewport).
/// The 33 ms objective is asserted strictly with <c>NSW_PERF_STRICT=1</c> on a Release build; otherwise the bound is
/// generous (shared CI machines, Debug builds). Numbers: <c>dotnet test -c Release --filter Category=Perf --logger "console;verbosity=detailed"</c>.
/// </summary>
[Trait("Category", "Perf")]
public sealed class ScenePerformanceTests(ITestOutputHelper output)
{
    private const double FrameBudgetMs = 1000.0 / 30;

    /// <summary>95 objects × 4 columns × 16 tiles = 380 hardware sprites spread over the screen.</summary>
    private static List<SpriteObject> CreateObjects()
    {
        var objects = new List<SpriteObject>();
        for (var i = 0; i < 95; i++)
        {
            var obj = SceneTestKit.MakeObject((i * 37) % 320, (i * 23) % 224, columns: 4, tiles: 16, paletteId: 1 + (i % 3), firstTile: (uint)i, name: $"o{i}");
            obj.ShrinkV = (byte)(i % 4 == 0 ? 180 : 255);
            obj.Columns[1].ShrinkH = (byte)(i % 5 == 0 ? 9 : 15);
            objects.Add(obj);
        }

        return objects;
    }

    [AvaloniaFact]
    public async Task DraggingIn380SpriteSceneKeeps30FramesPerSecond()
    {
        using var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        var doc = await SceneTestKit.OpenSceneAsync(host, SceneTestKit.NewProject(host), CreateObjects());
        Assert.Equal(380, doc.Budget.Sprites);

        // Full refresh (compile, VRAM, render) after a change of the document, for comparison.
        var refresh = new List<double>();
        for (var i = 0; i < 10; i++)
        {
            var w = Stopwatch.StartNew();
            doc.RefreshNow();
            refresh.Add(w.Elapsed.TotalMilliseconds);
        }

        // Drag of 20 objects (80 sprites): view model path only.
        doc.SelectInRect(new NeoGeo.Core.Graphics.PixelRect(0, 0, 60, 60), CanvasSelectionMode.Replace);
        Assert.NotEmpty(doc.SelectedObjects);
        var anchor = doc.SelectedObjects[0].Object;
        Assert.NotNull(doc.BeginDrag(anchor.X + 1, anchor.Y + 1, CanvasSelectionMode.Add));
        for (var i = 1; i <= 10; i++)
        {
            doc.PreviewDrag(i, i); // warm-up
        }

        var vmFrames = new List<double>();
        for (var i = 0; i < 120; i++)
        {
            var w = Stopwatch.StartNew();
            doc.PreviewDrag(20 + (i % 60), 10 + (i % 30));
            vmFrames.Add(w.Elapsed.TotalMilliseconds);
        }

        // Whole frame: the same, then the canvas draws the plane (bitmap upload + Skia rasterization).
        using var canvasHost = new CanvasTestHost(doc.Image, 1200, 800);
        var canvas = canvasHost.Canvas;
        canvasHost.SetView(3, 0, 0);
        canvas.Overlays.Add(new ScreenFrameOverlay());
        var selection = new SelectionOverlay();
        selection.SetSelection(doc.GetSelectionBounds());
        canvas.Overlays.Add(selection);
        using var target = new RenderTargetBitmap(new PixelSize(1200, 800));
        var frames = new List<double>();
        for (var i = 0; i < 70; i++)
        {
            var w = Stopwatch.StartNew();
            doc.PreviewDrag(30 + (i % 50), 5 + (i % 40));
            selection.SetMoveOffset(30 + (i % 50), 5 + (i % 40));
            canvas.Invalidate();
            using (var context = target.CreateDrawingContext())
            {
                canvas.Render(context);
            }

            if (i >= 10)
            {
                frames.Add(w.Elapsed.TotalMilliseconds);
            }
        }

        doc.EndDrag(0, 0, canceled: true);

        var vmAverage = vmFrames.Average();
        var average = frames.Average();
        var worst = frames.Max();
        var p95 = frames.Order().ElementAt((int)(frames.Count * 0.95));
#if DEBUG
        const string build = "Debug";
#else
        const string build = "Release";
#endif
        output.WriteLine($"{build}: full refresh {refresh.Skip(2).Average():0.00} ms; drag frame (VRAM patch + LSPC render) {vmAverage:0.00} ms avg, {vmFrames.Max():0.00} ms max;");
        output.WriteLine($"whole frame with the canvas (×3, 1200×800) {average:0.00} ms avg, p95 {p95:0.00} ms, max {worst:0.00} ms → {1000 / average:0} fps");

        var strict = Environment.GetEnvironmentVariable("NSW_PERF_STRICT") == "1" && build == "Release";
        var bound = strict ? FrameBudgetMs : 4 * FrameBudgetMs;
        Assert.True(vmAverage < bound, $"Drag frame {vmAverage:0.00} ms (bound {bound:0.0} ms).");
        Assert.True(average < bound, $"Whole frame {average:0.00} ms (bound {bound:0.0} ms).");
    }
}
