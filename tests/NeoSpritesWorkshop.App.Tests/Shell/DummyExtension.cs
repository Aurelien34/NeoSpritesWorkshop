using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using NeoSpritesWorkshop.App.Services;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.Tests.Shell;

// A fake "feature" written the way T22–T27 will write theirs: a module, a document, an inspector
// view model and a tool panel, with views resolved by convention or explicit mapping. The shell is not edited.

public sealed class DummyModule : IShellModule
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddToolPanel<DummyToolPanelViewModel>();
        services.AddView<DummyToolPanelViewModel, DummyPanelControl>();
        services.AddDocument<DummyDocumentViewModel>();
    }
}

/// <summary>Document; its view <see cref="DummyDocumentView"/> is found by convention (same namespace).</summary>
public sealed partial class DummyDocumentViewModel : ObservableObject, IDocumentViewModel, IInspectable
{
    private static int _counter;

    public DummyDocumentViewModel()
    {
        DocumentId = "dummy:" + Interlocked.Increment(ref _counter);
        Inspector = new DummyInspectorViewModel(this);
    }

    public string DocumentId { get; set; }

    [ObservableProperty]
    public partial string Title { get; set; } = "Dummy";

    /// <summary>When false, <see cref="OnClosingAsync"/> refuses to close.</summary>
    public bool AllowClose { get; set; } = true;

    public bool Closed { get; private set; }

    public DummyInspectorViewModel Inspector { get; }

    public string InspectorTitle => "Dummy: " + Title;

    public object InspectorContent => Inspector;

    public ValueTask<bool> OnClosingAsync() => ValueTask.FromResult(AllowClose);

    public void OnClosed() => Closed = true;
}

public sealed class DummyDocumentView : UserControl
{
    public DummyDocumentView() => Content = new TextBlock { Text = "dummy document view" };
}

public sealed class DummyInspectorViewModel(DummyDocumentViewModel owner) : ObservableObject
{
    public DummyDocumentViewModel Owner { get; } = owner;
}

public sealed class DummyInspectorView : UserControl
{
    public DummyInspectorView() => Content = new TextBlock { Text = "dummy inspector" };
}

/// <summary>Bottom tool panel whose view is registered explicitly (name does not follow the convention).</summary>
public sealed class DummyToolPanelViewModel : ObservableObject, IToolPanel
{
    public string PanelId => "test.dummy";

    public string Title => "Dummy panel";

    public ToolPanelPlacement Placement => ToolPanelPlacement.Bottom;

    public int Order => 10;
}

public sealed class DummyPanelControl : UserControl
{
    public DummyPanelControl() => Content = new TextBlock { Text = "dummy panel view" };
}
