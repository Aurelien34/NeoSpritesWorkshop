using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace NeoSpritesWorkshop.App.Services.Shell;

public sealed class DocumentService : IDocumentService
{
    private readonly ILogger<DocumentService> _logger;
    private IDocumentViewModel? _active;

    public DocumentService(ILogger<DocumentService> logger) => _logger = logger;

    /// <summary>Observable list bound to the tab control.</summary>
    public ObservableCollection<IDocumentViewModel> Items { get; } = [];

    public IReadOnlyList<IDocumentViewModel> Documents => Items;

    public IDocumentViewModel? ActiveDocument
    {
        get => _active;
        set
        {
            if (ReferenceEquals(_active, value) || (value is not null && !Items.Contains(value)))
            {
                return;
            }

            _active = value;
            ActiveDocumentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? ActiveDocumentChanged;

    public IDocumentViewModel Open(IDocumentViewModel document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var existing = Find(document.DocumentId);
        if (existing is null)
        {
            Items.Add(document);
            existing = document;
            _logger.LogDebug("Document opened: {Id}", document.DocumentId);
        }

        ActiveDocument = existing;
        return existing;
    }

    public IDocumentViewModel? Find(string documentId) =>
        Items.FirstOrDefault(d => string.Equals(d.DocumentId, documentId, StringComparison.Ordinal));

    public async Task<bool> CloseAsync(IDocumentViewModel document)
    {
        var index = Items.IndexOf(document);
        if (index < 0)
        {
            return true;
        }

        if (!document.CanClose || !await document.OnClosingAsync())
        {
            return false;
        }

        // The item may have been removed while awaiting.
        index = Items.IndexOf(document);
        if (index < 0)
        {
            return true;
        }

        var wasActive = ReferenceEquals(_active, document);
        Items.RemoveAt(index);
        if (wasActive)
        {
            ActiveDocument = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        }

        document.OnClosed();
        _logger.LogDebug("Document closed: {Id}", document.DocumentId);
        return true;
    }

    public async Task<bool> CloseAllAsync()
    {
        foreach (var doc in Items.Where(d => d.CanClose).ToList())
        {
            if (!await CloseAsync(doc))
            {
                return false;
            }
        }

        return true;
    }
}

public sealed partial class InspectorService : ObservableObject, IInspectorService
{
    [ObservableProperty]
    public partial IInspectable? Current { get; private set; }

    public void Inspect(IInspectable? inspectable) => Current = inspectable;
}

public sealed partial class StatusService : ObservableObject, IStatusService
{
    [ObservableProperty]
    public partial string? Message { get; set; }

    [ObservableProperty]
    public partial string? Budgets { get; set; }
}

public sealed class ToolPanelService : IToolPanelService
{
    public event EventHandler<string>? ShowRequested;

    public void Show(string panelId)
    {
        ArgumentException.ThrowIfNullOrEmpty(panelId);
        ShowRequested?.Invoke(this, panelId);
    }
}
