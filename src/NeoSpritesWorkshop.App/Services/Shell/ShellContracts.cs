using System.ComponentModel;

namespace NeoSpritesWorkshop.App.Services.Shell;

/// <summary>
/// A document shown as a tab of the central area (scene, capture, fix editor, ...).
/// The view is resolved by convention (<c>FooViewModel</c> → <c>FooView</c>, see <see cref="ViewLocator"/>)
/// or by an explicit <c>AddView&lt;TViewModel, TView&gt;()</c> registration.
/// Open documents with <see cref="IDocumentService"/>.
/// </summary>
public interface IDocumentViewModel : INotifyPropertyChanged
{
    /// <summary>
    /// Stable identity of the document (e.g. <c>scene:back_shmup</c>). Opening a document whose id is
    /// already open activates the existing tab instead of adding a new one.
    /// </summary>
    string DocumentId { get; }

    /// <summary>Tab header.</summary>
    string Title { get; }

    /// <summary>Optional tooltip of the tab header (e.g. full path).</summary>
    string? ToolTip => null;

    /// <summary>Whether the tab shows a close button and can be closed by the user.</summary>
    bool CanClose => true;

    /// <summary>
    /// Called before the tab is closed. Return false to keep it open (e.g. after a cancelled confirmation).
    /// </summary>
    ValueTask<bool> OnClosingAsync() => ValueTask.FromResult(true);

    /// <summary>Called after the tab has been removed.</summary>
    void OnClosed()
    {
    }
}

/// <summary>Where a <see cref="IToolPanel"/> is docked.</summary>
public enum ToolPanelPlacement
{
    /// <summary>Explorer column (stacked, collapsible sections).</summary>
    Left,

    /// <summary>Bottom area (tabs): generated code, palettes, journal...</summary>
    Bottom,
}

/// <summary>
/// A tool panel created once by the DI container and docked in the shell.
/// Register it with <c>services.AddToolPanel&lt;TPanel&gt;()</c>; its view is resolved like documents.
/// </summary>
public interface IToolPanel : INotifyPropertyChanged
{
    /// <summary>Stable identifier (used to persist the layout).</summary>
    string PanelId { get; }

    /// <summary>Header shown in the tab/section and in the View menu.</summary>
    string Title { get; }

    ToolPanelPlacement Placement { get; }

    /// <summary>Sort key inside the placement (lower first).</summary>
    int Order { get; }
}

/// <summary>
/// An object that can be displayed in the inspector (right column). The inspector shows the view of the
/// object returned by <see cref="InspectorContent"/>, resolved by the <see cref="ViewLocator"/>.
/// The active document is inspected automatically when it implements this interface; documents push
/// a selection with <see cref="IInspectorService.Inspect"/>.
/// </summary>
public interface IInspectable
{
    /// <summary>Header of the inspector (e.g. "Object: win_0").</summary>
    string InspectorTitle { get; }

    /// <summary>
    /// View model displayed in the inspector (e.g. a <c>SpriteObjectInspectorViewModel</c>). For a document,
    /// return a dedicated view model rather than the document itself, whose view is already in the tab.
    /// </summary>
    object InspectorContent { get; }
}

/// <summary>Opens, activates and closes central documents.</summary>
public interface IDocumentService
{
    IReadOnlyList<IDocumentViewModel> Documents { get; }

    IDocumentViewModel? ActiveDocument { get; set; }

    event EventHandler? ActiveDocumentChanged;

    /// <summary>Adds the document (or activates the open one with the same id) and returns the open instance.</summary>
    IDocumentViewModel Open(IDocumentViewModel document);

    /// <summary>Returns the open document with this id, or null.</summary>
    IDocumentViewModel? Find(string documentId);

    /// <summary>Closes the document after <see cref="IDocumentViewModel.OnClosingAsync"/> agreed. Returns true if closed.</summary>
    Task<bool> CloseAsync(IDocumentViewModel document);

    /// <summary>Closes every closable document; returns false if one refused.</summary>
    Task<bool> CloseAllAsync();
}

/// <summary>Content of the inspector column.</summary>
public interface IInspectorService : INotifyPropertyChanged
{
    IInspectable? Current { get; }

    /// <summary>Shows <paramref name="inspectable"/> (null clears the inspector).</summary>
    void Inspect(IInspectable? inspectable);
}

/// <summary>Status bar texts.</summary>
public interface IStatusService : INotifyPropertyChanged
{
    /// <summary>Transient message on the left of the status bar.</summary>
    string? Message { get; set; }

    /// <summary>Budget summary on the right (e.g. "81/380 sprites · 23/240 palettes", set by T23).</summary>
    string? Budgets { get; set; }
}

/// <summary>Brings a tool panel to the front (the shell shows its area and selects its tab).</summary>
public interface IToolPanelService
{
    /// <summary>Raised by <see cref="Show"/> with the <see cref="IToolPanel.PanelId"/> to show.</summary>
    event EventHandler<string>? ShowRequested;

    /// <summary>Shows the panel <paramref name="panelId"/> (bottom area made visible, its tab selected).</summary>
    void Show(string panelId);
}
