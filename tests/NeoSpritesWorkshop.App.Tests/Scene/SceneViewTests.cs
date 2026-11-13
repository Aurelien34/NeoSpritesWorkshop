using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Extraction;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Captures;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;
using NeoSpritesWorkshop.App.Views.Scenes;
using PixelRect = NeoGeo.Core.Graphics.PixelRect;

namespace NeoSpritesWorkshop.App.Tests.Scenes;

/// <summary>The scene views in the real main window (headless): canvas wiring, drag, drop from a capture, keyboard, list.</summary>
public sealed class SceneViewTests
{
    private static async Task<(MainWindowHandle Ui, SceneDocumentViewModel Doc)> OpenAsync(ShellTestHost host)
    {
        var scene = SceneTestKit.NewProject(host);
        var window = host.ShowWindow();
        var doc = await SceneTestKit.OpenSceneAsync(host, scene);
        ShellTestHost.Pump();
        var view = window.FindDescendant<SceneDocumentView>();
        Assert.NotNull(view);
        return (new MainWindowHandle(window, view, view.FindDescendant<PixelCanvas>()!), doc);
    }

    private sealed record MainWindowHandle(Window Window, SceneDocumentView View, PixelCanvas Canvas);

    private static void Raise<T>(PixelCanvas canvas, string eventName, T args)
    {
        // The interaction events are raised by the pointer handling of the canvas; invoke their subscribers directly.
        var field = typeof(PixelCanvas).GetField(eventName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var handler = (EventHandler<T>?)field?.GetValue(canvas);
        Assert.NotNull(handler);
        handler(canvas, args);
    }

    [AvaloniaFact]
    public async Task TheSceneDocumentAndTheScenesSectionAreShown()
    {
        using var host = SceneTestKit.CreateHost();
        var (ui, doc) = await OpenAsync(host);

        Assert.NotNull(ui.Window.FindDescendant<ScenesPanelView>());
        Assert.Same(doc.Image, ui.Canvas.Source);
        Assert.True(ui.Canvas.IsSelectionEnabled);
        Assert.True(ui.Canvas.AllowItemDrop);
        Assert.Contains(ui.View.Selection, ui.Canvas.Overlays);
        Assert.Contains(ui.View.ScreenFrame, ui.Canvas.Overlays);
        Assert.Equal(new PixelRect(16, 0, 288, 224), ui.View.ScreenFrame.ScreenRect);
        Assert.True(ui.Canvas.ItemHitTest!(20, 20));
        Assert.False(ui.Canvas.ItemHitTest(300, 200));

        // Snapping option → canvas.
        doc.SnapGrid = 16;
        Assert.Equal(new CanvasSnapSettings(16, true), ui.Canvas.Snapping);

        // Selection ↔ overlay and list.
        doc.Select(doc.Objects[3]);
        ShellTestHost.Pump();
        Assert.Equal([new PixelRect(16, 16, 32, 32)], ui.View.Selection.Selected);
        var list = ui.View.FindControl<ListBox>("ObjectList")!;
        Assert.Single(list.SelectedItems!);
        list.SelectedItems!.Add(doc.Objects[0]);
        ShellTestHost.Pump();
        Assert.Equal(2, doc.SelectedObjects.Count);

        // Inspector and budgets.
        Assert.IsType<SceneInspectorViewModel>(host.Services.GetRequiredService<IInspectorService>().Current?.InspectorContent);
        Assert.NotNull(ui.Window.FindDescendant<SceneInspectorView>());
        SceneTestKit.Flush();
        Assert.Equal("5/380 sprites · 3/240 palettes", host.Services.GetRequiredService<IStatusService>().Budgets);
    }

    [AvaloniaFact]
    public async Task ACanvasDragMovesTheSelectionOnceAndEscapeCancels()
    {
        using var host = SceneTestKit.CreateHost();
        var (ui, doc) = await OpenAsync(host);
        var a = doc.Objects[3].Object;

        var started = new PixelDragStartedEventArgs(20, 20, KeyModifiers.None);
        Raise(ui.Canvas, "DragStarted", started);
        Assert.False(started.Cancel);
        Assert.Equal(new PixelRect(16, 16, 32, 32), started.MovingBounds);
        Assert.NotNull(started.SnapTargets);
        Assert.Null(started.DragDropPayload); // internal move only

        Raise(ui.Canvas, "DragDelta", new PixelDragDeltaEventArgs(8, 4, 8, 4, null, null, KeyModifiers.None));
        Assert.Equal((16, 16), (a.X, a.Y));
        Assert.Same(a, doc.Preview.GetObjectAt(26, 22));
        Raise(ui.Canvas, "DragCompleted", new PixelDragCompletedEventArgs(0, 0, IsCanceled: true, IsDraggedOut: false));
        Assert.Equal((16, 16), (a.X, a.Y));
        Assert.Same(a, doc.Preview.GetObjectAt(17, 17)); // picture restored

        Raise(ui.Canvas, "DragStarted", new PixelDragStartedEventArgs(20, 20, KeyModifiers.None));
        Raise(ui.Canvas, "DragDelta", new PixelDragDeltaEventArgs(8, 4, 8, 4, null, null, KeyModifiers.None));
        Raise(ui.Canvas, "DragCompleted", new PixelDragCompletedEventArgs(8, 4, IsCanceled: false, IsDraggedOut: false));
        SceneTestKit.Flush();
        Assert.Equal((24, 20), (a.X, a.Y));
        Assert.Equal([new PixelRect(24, 20, 32, 32)], ui.View.Selection.Selected);
    }

    [AvaloniaFact]
    public async Task CaptureObjectsAreDroppedOnTheCanvas()
    {
        using var host = SceneTestKit.CreateHost();
        var (ui, doc) = await OpenAsync(host);
        var state = CaptureTestKit.CreateState();
        var objects = ObjectExtractor.Extract(state).Where(o => o.FirstSprite == 5).ToList();
        var payload = new CaptureObjectsPayload("cap", state, objects);
        var data = new PixelCanvasDragData(payload, payload.Bounds, 0, 0, source: null);
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(PixelCanvasDragData.Format, data));
        var count = doc.Scene.Objects.Count;

        // Pointer on plane pixel (250, 150): the grabbed corner lands there (no snapping).
        var point = ui.Canvas.TranslatePoint(ui.Canvas.PixelToScreen(new Point(250.5, 150.5)), ui.Window)!.Value;
        ui.Window.DragDrop(point, RawDragEventType.DragEnter, transfer, DragDropEffects.Copy, RawInputModifiers.None);
        ui.Window.DragDrop(point, RawDragEventType.DragOver, transfer, DragDropEffects.Copy, RawInputModifiers.None);
        Assert.True(ui.Canvas.DropPreview.IsAccepted);
        ui.Window.DragDrop(point, RawDragEventType.Drop, transfer, DragDropEffects.Copy, RawInputModifiers.None);
        SceneTestKit.Flush();

        Assert.Equal(count + 1, doc.Scene.Objects.Count);
        var added = doc.Scene.Objects[^1];
        Assert.Equal((250, 150), (added.X, added.Y));
        Assert.Same(added, Assert.Single(doc.SelectedObjects).Object);

        // Another payload type is refused.
        var other = new PixelCanvasDragData("text", new PixelRect(0, 0, 4, 4), 0, 0, source: null);
        using var otherTransfer = new DataTransfer();
        otherTransfer.Add(DataTransferItem.Create(PixelCanvasDragData.Format, other));
        ui.Window.DragDrop(point, RawDragEventType.DragEnter, otherTransfer, DragDropEffects.Copy, RawInputModifiers.None);
        ui.Window.DragDrop(point, RawDragEventType.DragOver, otherTransfer, DragDropEffects.Copy, RawInputModifiers.None);
        Assert.False(ui.Canvas.DropPreview.IsAccepted);
        ui.Window.DragDrop(point, RawDragEventType.Drop, otherTransfer, DragDropEffects.Copy, RawInputModifiers.None);
        Assert.Equal(count + 1, doc.Scene.Objects.Count);
    }

    [AvaloniaFact]
    public async Task KeyboardShortcutsMoveReorderDuplicateAndDelete()
    {
        using var host = SceneTestKit.CreateHost();
        var (ui, doc) = await OpenAsync(host);
        var a = doc.Objects[3].Object;
        doc.Select(doc.Objects[3]);
        ui.Canvas.Focus();

        void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            ui.Window.KeyPress(key, modifiers, PhysicalKey.None, null);
            ui.Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
            SceneTestKit.Flush();
        }

        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        Press(Key.Right);
        Press(Key.Down, RawInputModifiers.Shift);
        Assert.Equal((17, 24), (a.X, a.Y));

        Press(Key.Up, command);
        Assert.Equal(1, doc.Scene.Objects.IndexOf(a));
        Press(Key.Up, command | RawInputModifiers.Shift);
        Assert.Equal(3, doc.Scene.Objects.IndexOf(a));
        Press(Key.Down, command | RawInputModifiers.Shift);
        Assert.Equal(0, doc.Scene.Objects.IndexOf(a));

        Press(Key.D, command);
        Assert.Equal(5, doc.Scene.Objects.Count);
        Press(Key.Delete);
        Assert.Equal(4, doc.Scene.Objects.Count);

        Press(Key.A, command);
        Assert.Equal(4, doc.SelectedObjects.Count);
        Press(Key.Escape);
        Assert.Empty(doc.SelectedObjects);

        // Undo from the shell (Ctrl+Z) restores the deleted copy.
        Press(Key.Z, command);
        Assert.Equal(5, doc.Scene.Objects.Count);
    }

    [AvaloniaFact]
    public async Task TheObjectListReordersByDragAndRenamesInline()
    {
        using var host = SceneTestKit.CreateHost();
        var (ui, doc) = await OpenAsync(host);
        var list = ui.View.FindControl<ListBox>("ObjectList")!;
        ShellTestHost.Pump();

        // A drop on the upper half of the first item inserts before it (front).
        doc.Select(doc.Objects[3]); // A, at the back
        var first = list.ContainerFromIndex(0)!;
        var top = first.TranslatePoint(new Point(10, 2), list)!.Value;
        Assert.Equal(0, ui.View.GetListDropIndex(first, top));
        var bottom = first.TranslatePoint(new Point(10, first.Bounds.Height - 2), list)!.Value;
        Assert.Equal(1, ui.View.GetListDropIndex(first, bottom));
        Assert.Equal(doc.Objects.Count, ui.View.GetListDropIndex(null, default));

        // The drag carries the document in an in-process format; dropping on the list reorders.
        using var transfer = new DataTransfer();
        transfer.Add(DataTransferItem.Create(SceneDocumentView.ListReorderFormat, doc));
        var point = first.TranslatePoint(new Point(10, 2), ui.Window)!.Value;
        ui.Window.DragDrop(point, RawDragEventType.DragEnter, transfer, DragDropEffects.Move, RawInputModifiers.None);
        ui.Window.DragDrop(point, RawDragEventType.Drop, transfer, DragDropEffects.Move, RawInputModifiers.None);
        SceneTestKit.Flush();
        Assert.Equal("A", doc.Scene.Objects[^1].Name);
        Assert.Equal("A", doc.Objects[0].Object.Name);

        // F2: inline rename in the list.
        doc.Select(doc.Objects[0]);
        ShellTestHost.Pump();
        Assert.True(list.ContainerFromIndex(0)!.Focus());
        ui.Window.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.None, null);
        ShellTestHost.Pump();
        Assert.True(doc.Objects[0].IsRenaming);
        var box = list.FindDescendant<TextBox>(t => t.IsVisible);
        Assert.NotNull(box);
        box.Text = "arch";
        box.Focus();
        ui.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
        SceneTestKit.Flush();
        Assert.Equal("arch", doc.Scene.Objects[^1].Name);
        Assert.False(doc.Objects[0].IsRenaming);
        Assert.True(host.Services.GetRequiredService<IProjectSession>().IsModified);
    }
}
