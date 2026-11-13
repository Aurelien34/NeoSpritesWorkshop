using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoGeo.Core.Video;
using NeoGeo.TestSupport;
using NeoSpritesWorkshop.App.Controls.AnimationBar;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Tests.Scenes;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using NeoSpritesWorkshop.App.Views.Scenes;

namespace NeoSpritesWorkshop.App.Tests.Animation;

/// <summary>Auto-animation in the scene editor (T24): playback, scene speed, highlight, and the back_shmup criterion.</summary>
public sealed class SceneAnimationTests
{
    private static List<SpriteObject> AnimatedObjects()
    {
        var animated = SceneTestKit.MakeObject(16, 16, columns: 1, tiles: 2, paletteId: 1, firstTile: 8, name: "Anim");
        animated.Columns[0].Tiles[0] = animated.Columns[0].Tiles[0] with { Anim = AutoAnim.ThreeBit };
        var still = SceneTestKit.MakeObject(100, 48, paletteId: 2, firstTile: 5, name: "Still");
        return [animated, still];
    }

    internal static int CountUndoSteps(IUndoStack stack)
    {
        var count = 0;
        while (stack.Undo())
        {
            count++;
        }

        for (var i = 0; i < count; i++)
        {
            stack.Redo();
        }

        return count;
    }

    [AvaloniaFact]
    public async Task SteppingTheCounterRendersTheAnimatedTilesOfThatFrame()
    {
        using var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        var scene = SceneTestKit.NewProject(host);
        var doc = await SceneTestKit.OpenSceneAsync(host, scene, AnimatedObjects());
        var invalidated = 0;
        doc.ImageInvalidated += (_, _) => invalidated++;
        var before = (uint[])doc.Image.Pixels.Clone();

        doc.Animation.StepForwardCommand.Execute(null);

        Assert.Equal(1, doc.Animation.Counter);
        Assert.Equal(1, doc.Preview.AutoAnimFrame);
        Assert.Equal(1, invalidated);
        var changed = ChangedPixels(before, doc.Image.Pixels, doc.Preview.Frame.Width);
        Assert.NotEmpty(changed);

        // Only the animated tile (first tile of "Anim", 16 × 16 at (16, 16)) changes.
        Assert.All(changed, p => Assert.True(p.X is >= 16 and < 32 && p.Y is >= 16 and < 32, $"pixel {p} changed"));

        // Playback: the counter advances every speed + 1 frames (scene speed 8 by default).
        Assert.Equal(scene.AutoAnimSpeed, doc.Animation.Speed);
        doc.Animation.TogglePlayCommand.Execute(null);
        for (var i = 0; i < scene.AutoAnimSpeed + 1; i++)
        {
            doc.Animation.AdvanceFrame();
        }

        Assert.Equal(2, doc.Animation.Counter);
        doc.Animation.TogglePlayCommand.Execute(null);
    }

    [AvaloniaFact]
    public async Task HighlightTintsOnlyTheAnimatedTiles()
    {
        using var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        var scene = SceneTestKit.NewProject(host);
        var doc = await SceneTestKit.OpenSceneAsync(host, scene, AnimatedObjects());
        var before = (uint[])doc.Image.Pixels.Clone();

        doc.Animation.HighlightAnimatedTiles = true;

        Assert.True(doc.Preview.HighlightAnimatedTiles);
        var changed = ChangedPixels(before, doc.Image.Pixels, doc.Preview.Frame.Width);
        Assert.NotEmpty(changed);
        Assert.All(changed, p => Assert.True(p.X is >= 16 and < 32 && p.Y is >= 16 and < 32, $"pixel {p} tinted"));

        doc.Animation.HighlightAnimatedTiles = false;
        Assert.Equal(before, doc.Image.Pixels);
    }

    [AvaloniaFact]
    public async Task EditingTheSpeedIsOneUndoableSceneCommand()
    {
        using var host = SceneTestKit.CreateHost();
        var scene = SceneTestKit.NewProject(host);
        var doc = await SceneTestKit.OpenSceneAsync(host, scene, AnimatedObjects());
        var stack = host.Services.GetRequiredService<IProjectSession>().UndoStack;
        var steps = CountUndoSteps(stack);
        Assert.True(doc.Animation.CanEditSpeed);
        Assert.True(doc.Animation.CanHighlight);

        // Successive spinner clicks merge into one step.
        doc.Animation.Speed = 3;
        doc.Animation.Speed = 4;
        doc.Animation.Speed = 5;
        SceneTestKit.Flush();

        Assert.Equal(5, scene.AutoAnimSpeed);
        Assert.Equal(steps + 1, CountUndoSteps(stack));
        Assert.Equal("Edit auto-animation", stack.UndoDescription);

        stack.Undo();
        SceneTestKit.Flush();
        Assert.Equal(8, scene.AutoAnimSpeed);
        Assert.Equal(8, doc.Animation.Speed); // the bar follows the model

        stack.Redo();
        doc.Animation.IsEnabled = false;
        SceneTestKit.Flush();
        Assert.False(scene.AutoAnimEnabled);
        Assert.False(doc.Animation.TogglePlayCommand.CanExecute(null));
        stack.Undo();
        SceneTestKit.Flush();
        Assert.True(scene.AutoAnimEnabled);
        Assert.True(doc.Animation.IsEnabled);
    }

    [AvaloniaFact]
    public async Task TheSceneToolbarHostsTheAnimationBarAndPTogglesPlayback()
    {
        using var host = SceneTestKit.CreateHost();
        var scene = SceneTestKit.NewProject(host);
        var window = host.ShowWindow();
        var doc = await SceneTestKit.OpenSceneAsync(host, scene);
        ShellTestHost.Pump();
        var view = window.FindDescendant<SceneDocumentView>()!;
        var bar = view.FindDescendant<AnimationBar>();
        Assert.NotNull(bar);
        Assert.Same(doc.Animation, bar.DataContext);
        doc.Select(doc.Objects[0]);
        ShellTestHost.Pump();
        Assert.NotNull(window.FindDescendant<ZoomEditorView>());

        view.FindDescendant<NeoSpritesWorkshop.App.Controls.PixelCanvas>()!.Focus();
        window.KeyPress(Avalonia.Input.Key.P, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        window.KeyRelease(Avalonia.Input.Key.P, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        Assert.True(doc.Animation.IsPlaying);
        doc.Animation.TogglePlayCommand.Execute(null);
    }

    /// <summary>Acceptance criterion: <c>tests/data/legacy/back_shmup.ngp</c> (3-bit auto-animation) animates in the editor.</summary>
    [AvaloniaFact]
    [Trait("Category", "RequiresLegacyData")]
    public async Task BackShmupAnimatesInTheEditor()
    {
        Assert.SkipUnless(TestEnvironment.HasLegacyData, TestEnvironment.LegacyDataSkipReason ?? "no legacy data");
        var dir = Path.Combine(Path.GetTempPath(), "nsw-tests", "anim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "back_shmup.ngp");
        File.Copy(Path.Combine(TestEnvironment.LegacyDataDir!, "back_shmup.ngp"), path);

        using var host = SceneTestKit.CreateHost(SceneTestKit.OpaqueRomSet);
        var session = host.Services.GetRequiredService<IProjectSession>();
        await session.OpenAsync(path);
        var doc = host.Services.GetRequiredService<ScenesPanelViewModel>().OpenScene(session.Project!.Scenes[0]);
        await doc.LoadTask;
        SceneTestKit.Flush();

        Assert.Null(doc.ErrorMessage);
        Assert.Contains(doc.Scene.Objects.SelectMany(o => o.Columns).SelectMany(c => c.Tiles), t => t.Anim == AutoAnim.ThreeBit);
        Assert.True(doc.Animation.IsEnabled);
        Assert.True(doc.Animation.TogglePlayCommand.CanExecute(null));

        // Play a full cycle: every counter value is rendered, and at least two frames differ.
        var frames = new HashSet<string>();
        doc.Animation.TogglePlayCommand.Execute(null);
        var seen = new HashSet<int>();
        for (var i = 0; i < 8 * doc.Animation.Period; i++)
        {
            doc.Animation.AdvanceFrame();
            seen.Add(doc.Animation.Counter);
            Assert.Equal(doc.Animation.Counter, doc.Preview.AutoAnimFrame ?? 0);
            frames.Add(Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(doc.Image.Pixels.AsSpan()))));
        }

        doc.Animation.TogglePlayCommand.Execute(null);
        Assert.Equal(8, seen.Count);
        Assert.True(frames.Count > 1, "the animated tiles do not change the picture");
        Assert.Equal(doc.Scene.AutoAnimSpeed, doc.Animation.Speed);
        Assert.False(doc.Preview.Build!.State.Registers.AutoAnimDisabled);
    }

    private static List<(int X, int Y)> ChangedPixels(uint[] before, uint[] after, int width)
    {
        var list = new List<(int, int)>();
        for (var i = 0; i < before.Length; i++)
        {
            if (before[i] != after[i])
            {
                list.Add((i % width, i / width));
            }
        }

        return list;
    }
}
