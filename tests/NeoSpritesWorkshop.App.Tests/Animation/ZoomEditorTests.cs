using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Animation;

/// <summary>Zoom section of the scene inspector (T24): live preview while dragging, one undo step, hardware height.</summary>
public sealed class ZoomEditorTests
{
    private static async Task<(Shell.ShellTestHost Host, SceneDocumentViewModel Doc, SpriteObject Obj, IUndoStack Stack)> OpenAsync()
    {
        var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        var scene = SceneTestKit.NewProject(host);
        var obj = SceneTestKit.MakeObject(16, 16, columns: 3, tiles: 2, paletteId: 1, firstTile: 1, name: "Z");
        obj.Size = 2;
        var doc = await SceneTestKit.OpenSceneAsync(host, scene, [obj, SceneTestKit.MakeObject(200, 100, name: "Other")]);
        doc.Select(doc.Find(obj));
        SceneTestKit.Flush();
        return (host, doc, obj, host.Services.GetRequiredService<IProjectSession>().UndoStack);
    }

    /// <summary>Rightmost and bottom pixel drawn by the object's sprites on the plane.</summary>
    private static (int Right, int Bottom) Extent(SceneDocumentViewModel doc, SpriteObject obj)
    {
        var p = doc.Preview.GetPlacement(obj)!;
        var frame = doc.Preview.Frame;
        int right = -1, bottom = -1;
        for (var i = 0; i < frame.OwnerSprite.Length; i++)
        {
            var owner = frame.OwnerSprite[i];
            if (owner >= p.FirstSprite && owner < p.FirstSprite + p.SpriteCount)
            {
                right = Math.Max(right, i % frame.Width);
                bottom = Math.Max(bottom, i / frame.Width);
            }
        }

        return (right, bottom);
    }

    [AvaloniaFact]
    public async Task DraggingTheZoomVSliderPreviewsLiveAndCommitsOneUndoStep()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        var zoom = doc.Inspector.Zoom;
        var steps = SceneAnimationTests.CountUndoSteps(stack);
        var snapshot = SceneTestKit.Snapshot(doc.Project);
        Assert.True(zoom.IsSingle);
        Assert.Equal(255, zoom.ShrinkV);
        var full = Extent(doc, obj);
        Assert.Equal((16 + 48 - 1, 16 + 32 - 1), full);
        var renders = 0;
        doc.ImageInvalidated += (_, _) => renders++;

        zoom.BeginGesture();
        for (var v = 250; v >= 100; v -= 10)
        {
            zoom.ShrinkV = v;
        }

        // Live preview: the picture follows, the model does not change.
        Assert.Equal(16, renders);
        Assert.Equal(255, obj.ShrinkV);
        Assert.Equal(snapshot, SceneTestKit.Snapshot(doc.Project));
        Assert.Equal(steps, SceneAnimationTests.CountUndoSteps(stack));
        var shrunk = Extent(doc, obj);
        Assert.Equal(full.Right, shrunk.Right);
        Assert.Equal(16 + 32 - 1, shrunk.Bottom); // window kept (size 2)
        var opaqueRows = CountRows(doc, obj);
        Assert.True(opaqueRows <= 32);

        zoom.EndGesture();
        SceneTestKit.Flush();

        Assert.Equal(100, obj.ShrinkV);
        Assert.Equal("Z", obj.Name);
        Assert.Equal(2, obj.Size); // Size kept (T16 pitfall)
        Assert.Equal(steps + 1, SceneAnimationTests.CountUndoSteps(stack));
        Assert.Equal(100, doc.Inspector.Zoom.ShrinkV);

        stack.Undo();
        SceneTestKit.Flush();
        Assert.Equal(snapshot, SceneTestKit.Snapshot(doc.Project));
        Assert.Equal(255, doc.Inspector.Zoom.ShrinkV);
    }

    [AvaloniaFact]
    public async Task DraggingAColumnSliderPreviewsTheWidthAndEscapeCancels()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        var zoom = doc.Inspector.Zoom;
        var steps = SceneAnimationTests.CountUndoSteps(stack);
        Assert.Equal(3, zoom.Columns.Count);

        zoom.BeginGesture();
        zoom.Columns[1].ShrinkH = 9;
        zoom.Columns[1].ShrinkH = 7;
        Assert.Equal(16 + 16 + 8 + 16 - 1, Extent(doc, obj).Right);
        Assert.Equal(15, obj.Columns[1].ShrinkH);
        Assert.Equal("8 px", zoom.Columns[1].WidthText);
        Assert.Contains("40", zoom.EffectiveSizeText, StringComparison.Ordinal);

        zoom.CancelGesture();
        zoom.Columns[1].ShrinkH = 3; // the slider still moves until the release: ignored
        zoom.EndGesture();
        SceneTestKit.Flush();

        Assert.Equal(16 + 48 - 1, Extent(doc, obj).Right);
        Assert.Equal(15, obj.Columns[1].ShrinkH);
        Assert.Equal(15, zoom.Columns[1].ShrinkH);
        Assert.Equal(steps, SceneAnimationTests.CountUndoSteps(stack));

        // Another gesture is committed as one step.
        zoom.BeginGesture();
        zoom.Columns[2].ShrinkH = 10;
        zoom.Columns[2].ShrinkH = 4;
        zoom.EndGesture();
        SceneTestKit.Flush();
        Assert.Equal(4, obj.Columns[2].ShrinkH);
        Assert.Equal(steps + 1, SceneAnimationTests.CountUndoSteps(stack));
    }

    [AvaloniaFact]
    public async Task ValuesSetOutsideAGestureAreCommittedAtOnce()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        var steps = SceneAnimationTests.CountUndoSteps(stack);

        doc.Inspector.Zoom.ShrinkV = 200;
        SceneTestKit.Flush();
        doc.Inspector.Zoom.Columns[0].ShrinkH = 12;
        SceneTestKit.Flush();

        Assert.Equal(200, obj.ShrinkV);
        Assert.Equal(12, obj.Columns[0].ShrinkH);
        Assert.Equal(steps + 2, SceneAnimationTests.CountUndoSteps(stack));
    }

    [AvaloniaFact]
    public async Task SameZoomHForAllColumnsIsOneStep()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        doc.Inspector.Zoom.Columns[1].ShrinkH = 6;
        SceneTestKit.Flush();
        var steps = SceneAnimationTests.CountUndoSteps(stack);

        doc.Inspector.Zoom.ApplyShrinkHToAllCommand.Execute(doc.Inspector.Zoom.Columns[1]);
        SceneTestKit.Flush();

        Assert.All(obj.Columns, c => Assert.Equal(6, c.ShrinkH));
        Assert.Equal(steps + 1, SceneAnimationTests.CountUndoSteps(stack));
        Assert.Equal(16 + (3 * 7) - 1, Extent(doc, obj).Right);
    }

    [AvaloniaFact]
    public async Task UniformModeDrivesEveryColumnWithOneSlider()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        var zoom = doc.Inspector.Zoom;
        zoom.Columns[0].ShrinkH = 9;
        zoom.Columns[1].ShrinkH = 4;
        SceneTestKit.Flush();
        var steps = SceneAnimationTests.CountUndoSteps(stack);

        zoom.IsUniformMode = true; // switching mode changes nothing
        SceneTestKit.Flush();
        Assert.Equal(4, obj.Columns[1].ShrinkH);
        Assert.Equal(9, zoom.AllShrinkH);
        Assert.Equal(steps, SceneAnimationTests.CountUndoSteps(stack));

        zoom.BeginGesture();
        zoom.AllShrinkH = 3;
        zoom.AllShrinkH = 6;
        zoom.EndGesture();
        SceneTestKit.Flush();
        Assert.All(obj.Columns, c => Assert.Equal(6, c.ShrinkH));
        Assert.Equal(steps + 1, SceneAnimationTests.CountUndoSteps(stack));
        Assert.Equal(ZoomHMode.Uniform, zoom.ZoomHMode); // kept after the model refresh
        Assert.False(zoom.IsPerColumnMode);
    }

    [AvaloniaFact]
    public async Task ProgressiveModeSpreadsTheTotalWidth()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        var zoom = doc.Inspector.Zoom;
        zoom.IsProgressiveMode = true;
        SceneTestKit.Flush();
        Assert.Equal(3, zoom.TotalWidthMin);
        Assert.Equal(48, zoom.TotalWidthMax);
        Assert.Equal(48, zoom.TotalWidth);
        var steps = SceneAnimationTests.CountUndoSteps(stack);

        zoom.BeginGesture();
        zoom.TotalWidth = 30;
        zoom.TotalWidth = 40;
        zoom.EndGesture();
        SceneTestKit.Flush();

        Assert.Equal([12, 13, 12], obj.Columns.Select(c => (int)c.ShrinkH));
        Assert.Equal(steps + 1, SceneAnimationTests.CountUndoSteps(stack));
        Assert.Equal(16 + 40 - 1, Extent(doc, obj).Right);
        Assert.Equal(40, zoom.TotalWidth);
    }

    [Theory]
    [InlineData(40, 3, new[] { 13, 14, 13 })]
    [InlineData(41, 3, new[] { 14, 13, 14 })]
    [InlineData(48, 3, new[] { 16, 16, 16 })]
    [InlineData(3, 3, new[] { 1, 1, 1 })]
    [InlineData(99, 3, new[] { 16, 16, 16 })]
    [InlineData(10, 4, new[] { 3, 2, 3, 2 })]
    public void DistributeWidthSpreadsTheExtraPixelsEvenly(int total, int columns, int[] widths)
    {
        var shrink = ZoomEditorViewModel.DistributeWidth(total, columns);
        Assert.Equal(widths, shrink.Select(h => h + 1));
    }

    [AvaloniaFact]
    public async Task ZoomVAppliesToEverySelectedObject()
    {
        var (host, doc, _, stack) = await OpenAsync();
        using var __ = host;
        doc.Select(doc.Objects);
        SceneTestKit.Flush();
        var zoom = doc.Inspector.Zoom;
        Assert.False(zoom.IsSingle);
        var steps = SceneAnimationTests.CountUndoSteps(stack);

        zoom.BeginGesture();
        zoom.ShrinkV = 180;
        zoom.ShrinkV = 128;
        zoom.EndGesture();
        SceneTestKit.Flush();

        Assert.All(doc.Scene.Objects, o => Assert.Equal(128, o.ShrinkV));
        Assert.Equal(steps + 1, SceneAnimationTests.CountUndoSteps(stack));
    }

    [AvaloniaFact]
    public async Task TheHardwareHeightIsShownAndEditable()
    {
        var (host, doc, obj, stack) = await OpenAsync();
        using var _ = host;
        var zoom = doc.Inspector.Zoom;
        Assert.Equal(2, zoom.HardwareHeight);
        Assert.False(zoom.HasExplicitHeight); // Size 2 = 2 tiles

        zoom.HardwareHeight = 1;
        SceneTestKit.Flush();
        Assert.Equal(1, obj.Size);
        Assert.Equal(1, obj.EffectiveSize);
        Assert.True(doc.Inspector.Zoom.HasExplicitHeight);
        Assert.False(doc.Inspector.Columns[0].Tiles[1].IsWithinSize); // tiles beyond the height greyed
        Assert.Equal(16 + 16 - 1, Extent(doc, obj).Bottom);

        doc.Inspector.Zoom.ResetHardwareHeightCommand.Execute(null);
        SceneTestKit.Flush();
        Assert.Null(obj.Size);

        doc.Inspector.Zoom.HardwareHeight = 2; // = tile count: no explicit size
        SceneTestKit.Flush();
        Assert.Null(obj.Size);

        stack.Undo();
        SceneTestKit.Flush();
        Assert.Equal(1, obj.Size);
    }

    [Fact]
    public void EffectiveSizeFollowsTheZooms()
    {
        var obj = SceneTestKit.MakeObject(0, 0, columns: 2, tiles: 4);
        Assert.Equal((32, 64, 64), ZoomEditorViewModel.ComputeSize(obj, 255, [15, 15]));
        Assert.Equal((10, 64, 32), ZoomEditorViewModel.ComputeSize(obj, 127, [3, 5]));
        obj.Size = 2;
        Assert.Equal((32, 32, 64), ZoomEditorViewModel.ComputeSize(obj, 255, [15, 15]));
        obj.Size = 32;
        Assert.Equal(512, ZoomEditorViewModel.ComputeSize(obj, 255, [15, 15]).Height);
    }

    private static int CountRows(SceneDocumentViewModel doc, SpriteObject obj)
    {
        var p = doc.Preview.GetPlacement(obj)!;
        var frame = doc.Preview.Frame;
        var rows = 0;
        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                var owner = frame.OwnerSprite[(y * frame.Width) + x];
                if (owner >= p.FirstSprite && owner < p.FirstSprite + p.SpriteCount)
                {
                    rows++;
                    break;
                }
            }
        }

        return rows;
    }
}
