using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Controls;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.Tests.Shell;
using NeoSpritesWorkshop.App.ViewModels.Captures;
using NeoSpritesWorkshop.App.Views.Captures;

namespace NeoSpritesWorkshop.App.Tests.Captures;

/// <summary>The capture views in the real main window (headless).</summary>
public sealed class CaptureViewTests
{
    [AvaloniaFact]
    public async Task TheCaptureDocumentShowsThePlaneAndFollowsTheSelection()
    {
        using var host = CaptureTestKit.CreateHost();
        var path = CaptureTestKit.WriteCapture(host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game));
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var window = host.ShowWindow();
        var panel = host.Services.GetRequiredService<CapturesPanelViewModel>();

        Assert.NotNull(window.FindDescendant<CapturesPanelView>());
        var doc = panel.OpenCapture(path);
        await doc.LoadTask;
        ShellTestHost.Pump();

        var view = window.FindDescendant<CaptureDocumentView>();
        Assert.NotNull(view);
        var canvas = view.FindDescendant<PixelCanvas>()!;
        Assert.Same(doc.Image, canvas.Source);
        Assert.True(canvas.IsSelectionEnabled);
        Assert.Contains(view.Selection, canvas.Overlays);
        Assert.Contains(view.ScreenFrame, canvas.Overlays);

        // The initial view frames the visible screen (centered), not the whole plane.
        var center = canvas.PixelToScreen(new Avalonia.Point(160, 112));
        Assert.InRange(center.X, (canvas.Bounds.Width / 2) - 2, (canvas.Bounds.Width / 2) + 2);
        Assert.InRange(center.Y, (canvas.Bounds.Height / 2) - 2, (canvas.Bounds.Height / 2) + 2);

        doc.Select(doc.Objects[0]);
        doc.Select(doc.Objects[1], CanvasSelectionMode.Add);
        ShellTestHost.Pump();
        Assert.Equal([doc.Objects[0].Object.Bounds, doc.Objects[1].Object.Bounds], view.Selection.Selected);

        var list = view.FindControl<ListBox>("ObjectList")!;
        Assert.Equal(2, list.SelectedItems!.Count);

        // Selecting in the list (two-way IsSelected binding) updates the document.
        list.SelectedItems.Clear();
        list.SelectedItems.Add(doc.Objects[2]);
        ShellTestHost.Pump();
        Assert.Equal([doc.Objects[2]], doc.SelectedObjects);

        doc.HoverAt(20, 20);
        Assert.Equal(doc.Objects[0].Object.Bounds, view.Selection.Hovered);

        // The inspector shows the capture inspector.
        Assert.IsType<CaptureInspectorViewModel>(host.Services.GetRequiredService<IInspectorService>().Current?.InspectorContent);
        Assert.NotNull(window.FindDescendant<CaptureInspectorView>());
    }

    [AvaloniaFact]
    public async Task DraggingTheSelectionCarriesAPayloadAndNeverMovesTheObjects()
    {
        using var host = CaptureTestKit.CreateHost();
        var path = CaptureTestKit.WriteCapture(host.Services.GetRequiredService<CapturePaths>().GetCapturesDirectory(CaptureTestKit.Game));
        host.Services.GetRequiredService<IProjectSession>().New(CaptureTestKit.Game, null);
        var window = host.ShowWindow();
        var doc = host.Services.GetRequiredService<CapturesPanelViewModel>().OpenCapture(path);
        await doc.LoadTask;
        ShellTestHost.Pump();
        var canvas = window.FindDescendant<CaptureDocumentView>()!.FindDescendant<PixelCanvas>()!;

        Assert.True(canvas.ItemHitTest!(20, 20));
        Assert.False(canvas.ItemHitTest(300, 200));

        var args = new PixelDragStartedEventArgs(20, 20, Avalonia.Input.KeyModifiers.None);
        RaiseDragStarted(canvas, args);

        Assert.False(args.Cancel);
        var payload = Assert.IsType<CaptureObjectsPayload>(args.DragDropPayload);
        Assert.Equal(1, Assert.Single(payload.Objects).FirstSprite);
        Assert.Equal(payload.Bounds, args.MovingBounds);
        Assert.Equal(Avalonia.Input.DragDropEffects.Copy, args.AllowedEffects);
        Assert.Equal(new PixelRect(16, 16, 32, 32), doc.Objects[0].Object.Bounds);
    }

    private static void RaiseDragStarted(PixelCanvas canvas, PixelDragStartedEventArgs args)
    {
        // DragStarted is raised by the pointer handling of the canvas; invoke its subscribers directly.
        var field = typeof(PixelCanvas).GetField("DragStarted", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var handler = (EventHandler<PixelDragStartedEventArgs>?)field?.GetValue(canvas);
        Assert.NotNull(handler);
        handler(canvas, args);
    }
}
