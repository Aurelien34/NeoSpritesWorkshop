using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;
using NeoGeo.TestSupport;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>
/// Acceptance criterion of T23 on the real example <c>tests/data/legacy/back_samsho.ngp</c> (v1 import), headless:
/// rendering with the zooms (geometry of the zoomed object), then move, reorder and delete with undo and redo of each operation. The tiles are
/// synthetic (opaque random tiles: no ROM in the repository); the picture is checked for the geometry of the zooms.
/// </summary>
[Trait("Category", "RequiresLegacyData")]
public sealed class SceneLegacyExampleTests
{
    private static async Task<(Shell.ShellTestHost Host, SceneDocumentViewModel Doc)> OpenAsync()
    {
        // Dynamic skip: the dispatcher of [AvaloniaFact] is needed, and RequiresLegacyDataFact is a plain fact.
        Assert.SkipUnless(TestEnvironment.HasLegacyData, TestEnvironment.LegacyDataSkipReason ?? "no legacy data");
        var dir = Path.Combine(Path.GetTempPath(), "nsw-tests", "scene-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "back_samsho.ngp");
        File.Copy(Path.Combine(TestEnvironment.LegacyDataDir!, "back_samsho.ngp"), path);

        var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        var session = host.Services.GetRequiredService<IProjectSession>();
        await session.OpenAsync(path);
        Assert.Equal(ProjectFileFormat.V1, session.FileFormat);
        var doc = host.Services.GetRequiredService<ScenesPanelViewModel>().OpenScene(session.Project!.Scenes[0]);
        await doc.LoadTask;
        SceneTestKit.Flush();
        return (host, doc);
    }

    [AvaloniaFact]
    public async Task BackSamshoRendersWithItsZooms()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;

        Assert.Null(doc.ErrorMessage);
        Assert.Equal(4, doc.Objects.Count);
        Assert.Equal(doc.Scene.Objects.Sum(o => o.Columns.Count), doc.Budget.Sprites);

        // The zoomed object (zoom V 211, zoom H 12/12/13/12/12): its pixels on the plane span the zoomed width, and fewer
        // lines than its 2-tile window.
        var zoomed = Assert.Single(doc.Scene.Objects, o => o.ShrinkV < 255);
        Assert.Equal(211, zoomed.ShrinkV);
        Assert.Contains(zoomed.Columns, c => c.ShrinkH < 15);
        var placement = doc.Preview.GetPlacement(zoomed)!;
        int left = int.MaxValue, right = int.MinValue, top = int.MaxValue, bottom = int.MinValue;
        var frame = doc.Preview.Frame;
        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var owner = frame.OwnerSprite[(y * frame.Width) + x];
                if (owner >= placement.FirstSprite && owner < placement.FirstSprite + placement.SpriteCount)
                {
                    (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                }
            }
        }

        var width = zoomed.Columns.Sum(c => c.ShrinkH + 1);
        Assert.Equal((zoomed.X, zoomed.X + width - 1), (left, right));
        Assert.Equal(zoomed.Y, top);
        var window = ScenePreview.GetBounds(zoomed);
        Assert.Equal(window.Height, bottom - top + 1);

        // Vertically, its 2 tiles are shrunk to fewer lines than the 32-line window; the hardware fills the rest of the
        // window with the tiles beyond the size (D11), as MAME does.
        var ownRows = 0;
        var beyondRows = 0;
        for (var y = top; y <= bottom; y++)
        {
            var own = false;
            var beyond = false;
            for (var x = left; x <= right; x++)
            {
                var i = (y * frame.Width) + x;
                if (frame.OwnerSprite[i] >= placement.FirstSprite && frame.OwnerSprite[i] < placement.FirstSprite + placement.SpriteCount)
                {
                    own |= frame.OwnerTile[i] < zoomed.EffectiveSize;
                    beyond |= frame.OwnerTile[i] >= zoomed.EffectiveSize;
                }
            }

            ownRows += own ? 1 : 0;
            beyondRows += beyond ? 1 : 0;
        }

        Assert.InRange(ownRows, 20, window.Height - 1);
        Assert.True(beyondRows > 0);

        // Same picture as the export pipeline (VramBuilder) drawn by the LSPC renderer, sprite 0 excepted.
        var state = NeoGeo.Core.Export.VramBuilder.Build(doc.Project, doc.Scene.Id);
        var reference = FrameBuffer.Create(RenderArea.FullPlane);
        var filter = SpriteSet.FromRange(1, SpriteSet.Capacity - 1);
        new LspcRenderer().Render(state, SceneTestKit.OpaqueRomSet, RenderOptions.Default with { Area = RenderArea.FullPlane, SpriteFilter = filter }, reference);
        Assert.Equal(reference.Image.Pixels, frame.Image.Pixels);

        // Hit testing on the zoomed object.
        Assert.Same(zoomed, doc.HitTest(left + 1, top + 1)?.Object);
    }

    [AvaloniaFact]
    public async Task MoveReorderAndDeleteAreUndoneAndRedone()
    {
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var undo = host.Services.GetRequiredService<IProjectSession>().UndoStack;

        void Check(Action action)
        {
            var before = SceneTestKit.Snapshot(doc.Project);
            var beforeImage = doc.Image.Pixels.ToArray();
            action();
            SceneTestKit.Flush();
            var after = SceneTestKit.Snapshot(doc.Project);
            var afterImage = doc.Image.Pixels.ToArray();
            Assert.NotEqual(before, after);

            Assert.True(undo.Undo());
            SceneTestKit.Flush();
            Assert.Equal(before, SceneTestKit.Snapshot(doc.Project));
            Assert.Equal(beforeImage, doc.Image.Pixels);

            Assert.True(undo.Redo());
            SceneTestKit.Flush();
            Assert.Equal(after, SceneTestKit.Snapshot(doc.Project));
            Assert.Equal(afterImage, doc.Image.Pixels);
        }

        var zoomed = doc.Find(doc.Scene.Objects.Single(o => o.ShrinkV < 255))!;

        // Move with the mouse (drag preview, one command).
        Check(() =>
        {
            Assert.NotNull(doc.BeginDrag(zoomed.Object.X + 2, zoomed.Object.Y + 2, CanvasSelectionMode.Replace));
            doc.PreviewDrag(10, 4);
            doc.PreviewDrag(24, 16);
            doc.EndDrag(24, 16, canceled: false);
        });

        // Move with the arrows.
        Check(() => doc.Nudge(-8, 0));

        // Reorder: the zoomed object to the back, then the first one to the front.
        Check(() =>
        {
            doc.Select(zoomed);
            doc.SendToBackCommand.Execute(null);
        });
        Check(() =>
        {
            doc.Select(doc.Find(doc.Scene.Objects[0]));
            doc.BringToFrontCommand.Execute(null);
        });

        // Delete two objects.
        Check(() =>
        {
            doc.Select(zoomed);
            doc.Select(doc.Find(doc.Scene.Objects[^1]), CanvasSelectionMode.Add);
            doc.DeleteCommand.Execute(null);
        });

        Assert.True(host.Services.GetRequiredService<IProjectSession>().IsModified);
    }
    /// <summary>
    /// Writes a screenshot of the scene editor on back_samsho.ngp (synthetic tiles) when the environment variable
    /// <c>NSW_SCREENSHOTS_DIR</c> is set; does nothing otherwise.
    /// </summary>
    [AvaloniaFact]
    public async Task WriteSceneScreenshot()
    {
        var directory = Environment.GetEnvironmentVariable("NSW_SCREENSHOTS_DIR");
        if (string.IsNullOrEmpty(directory) || !TestEnvironment.HasLegacyData)
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var (host, doc) = await OpenAsync();
        using var _ = host;
        var window = host.ShowWindow();
        host.Services.GetRequiredService<NeoSpritesWorkshop.App.Services.Shell.IDocumentService>().ActiveDocument = doc;
        await doc.ThumbnailsTask;
        doc.Select(doc.Find(doc.Scene.Objects.Single(o => o.ShrinkV < 255)));
        Shell.ShellTestHost.Pump();
        window.CaptureRenderedFrame()!.Save(Path.Combine(directory, "scene-view.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }

    [AvaloniaFact]
    public async Task OpeningAProjectFileOpensItsFirstScene()
    {
        Assert.SkipUnless(TestEnvironment.HasLegacyData, TestEnvironment.LegacyDataSkipReason ?? "no legacy data");
        var dir = Path.Combine(Path.GetTempPath(), "nsw-tests", "scene-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "back_samsho.ngp");
        File.Copy(Path.Combine(TestEnvironment.LegacyDataDir!, "back_samsho.ngp"), path);
        using var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        _ = host.Services.GetRequiredService<ScenesPanelViewModel>(); // created with the shell in the app
        var documents = host.Services.GetRequiredService<NeoSpritesWorkshop.App.Services.Shell.IDocumentService>();
        var session = host.Services.GetRequiredService<IProjectSession>();

        await session.OpenAsync(path);
        var doc = Assert.IsType<SceneDocumentViewModel>(Assert.Single(documents.Documents));
        Assert.Same(session.Project!.Scenes[0], doc.Scene);
        Assert.Same(doc, documents.ActiveDocument);

        // A new project (no file) opens nothing.
        Assert.True(await documents.CloseAllAsync());
        session.New("samsho4", null);
        Assert.Empty(documents.Documents);
    }
}
