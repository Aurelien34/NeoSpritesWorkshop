using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Graphics;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.ViewModels.Captures;

/// <summary>A capture file in the "Captures" section of the explorer.</summary>
public sealed partial class CaptureItemViewModel : ObservableObject
{
    public CaptureItemViewModel(CaptureEntry entry) => Entry = entry;

    public CaptureEntry Entry { get; private set; }

    public string Path => Entry.Path;

    public string Name => Entry.Name;

    /// <summary>Local date and time of the capture.</summary>
    public string DateText => Entry.Timestamp.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public string? FrameText => Entry.Frame is { } frame ? Loc.Format("Capture_FrameNumber", frame) : null;

    /// <summary>Screen thumbnail rendered from the ROM set (crisp), null until ready.</summary>
    [ObservableProperty]
    public partial PixelBuffer? Thumbnail { get; set; }

    /// <summary>Fallback thumbnail without ROM set: the MAME snapshot stored in the capture (<c>SNAP</c>).</summary>
    [ObservableProperty]
    public partial Bitmap? Snapshot { get; set; }

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; } = string.Empty;

    /// <summary>A thumbnail is being (or has been) computed for the current file and ROM state.</summary>
    internal bool ThumbnailRequested { get; set; }

    internal bool HasRomThumbnail => Thumbnail is not null;

    internal void Update(CaptureEntry entry)
    {
        if (entry == Entry)
        {
            return;
        }

        var contentChanged = entry.Size != Entry.Size || entry.Timestamp != Entry.Timestamp;
        Entry = entry;
        if (contentChanged)
        {
            ThumbnailRequested = false;
        }

        OnPropertyChanged(string.Empty);
    }
}

/// <summary>
/// "Captures" section of the explorer: the captures of the project game (thumbnails rendered in the background,
/// date, rename, delete, import), automatically updated, and the MAME controls (state of the plugin, launch
/// options, ROM dump progress).
/// </summary>
public sealed partial class CapturesPanelViewModel : ObservableObject, IToolPanel, IDisposable
{
    public const string Id = "captures.explorer";

    private readonly IServiceProvider _services;
    private readonly ICaptureLibrary _library;
    private readonly ICaptureRomProvider _roms;
    private readonly IProjectSession _session;
    private readonly IDocumentService _documents;
    private readonly IDialogService _dialogs;
    private readonly ICaptureFileDialogs _files;
    private readonly IStatusService _status;
    private readonly ILogger<CapturesPanelViewModel> _logger;
    private CancellationTokenSource _thumbnailCts = new();
    private string? _pendingSelection;

    public CapturesPanelViewModel(
        IServiceProvider services,
        ICaptureLibrary library,
        ICaptureRomProvider roms,
        CaptureMameService mame,
        IProjectSession session,
        IDocumentService documents,
        IDialogService dialogs,
        ICaptureFileDialogs files,
        IStatusService status,
        ILogger<CapturesPanelViewModel> logger)
    {
        _services = services;
        _library = library;
        _roms = roms;
        Mame = mame;
        _session = session;
        _documents = documents;
        _dialogs = dialogs;
        _files = files;
        _status = status;
        _logger = logger;
        _library.EntriesChanged += OnEntriesChanged;
        _roms.RomSetChanged += OnRomSetChanged;
        _session.ProjectChanged += OnProjectChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        Mame.CaptureArrived += OnCaptureArrived;
        Mame.PropertyChanged += OnMamePropertyChanged;
        SyncGame();
    }

    public string PanelId => Id;

    public string Title => Loc.Get("Capture_PanelTitle");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Left;

    /// <summary>After the project section of the shell.</summary>
    public int Order => 20;

    /// <summary>MAME state, launch options and dump progress.</summary>
    public CaptureMameService Mame { get; }

    public ObservableCollection<CaptureItemViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial CaptureItemViewModel? SelectedItem { get; set; }

    public bool HasGame => _library.Game is not null;

    public bool IsEmpty => Items.Count == 0;

    /// <summary>Hint shown when the list is empty.</summary>
    public string EmptyText => HasGame ? Loc.Get("Capture_NoCaptures") : Loc.Get("Capture_NoProject");

    /// <summary>Completes when the thumbnails requested so far are rendered (tests).</summary>
    public Task ThumbnailTask { get; private set; } = Task.CompletedTask;

    [RelayCommand]
    private Task LaunchMameAsync() => Mame.LaunchAsync();

    [RelayCommand]
    private Task CaptureAsync() => Mame.CaptureAsync();

    [RelayCommand]
    private Task StopMameAsync() => Mame.StopAsync();

    /// <summary>Opens a capture in a document tab (or activates its tab).</summary>
    [RelayCommand]
    private void Open(CaptureItemViewModel? item)
    {
        item ??= SelectedItem;
        if (item is not null)
        {
            OpenCapture(item.Path);
        }
    }

    public CaptureDocumentViewModel OpenCapture(string path)
    {
        if (_documents.Find(CaptureDocumentViewModel.GetDocumentId(path)) is CaptureDocumentViewModel open)
        {
            _documents.ActiveDocument = open;
            return open;
        }

        var document = ActivatorUtilities.CreateInstance<CaptureDocumentViewModel>(_services, path);
        return (CaptureDocumentViewModel)_documents.Open(document);
    }

    [RelayCommand]
    private void BeginRename(CaptureItemViewModel? item)
    {
        item ??= SelectedItem;
        if (item is null)
        {
            return;
        }

        foreach (var other in Items)
        {
            other.IsRenaming = false;
        }

        item.EditName = item.Name;
        item.IsRenaming = true;
    }

    [RelayCommand]
    private static void CancelRename(CaptureItemViewModel? item)
    {
        if (item is not null)
        {
            item.IsRenaming = false;
        }
    }

    [RelayCommand]
    private async Task CommitRenameAsync(CaptureItemViewModel? item)
    {
        if (item is not { IsRenaming: true })
        {
            return;
        }

        item.IsRenaming = false;
        if (string.Equals(item.EditName.Trim(), item.Name, StringComparison.Ordinal))
        {
            return;
        }

        var open = _documents.Find(CaptureDocumentViewModel.GetDocumentId(item.Path));
        try
        {
            if (open is not null && !await _documents.CloseAsync(open))
            {
                return;
            }

            var path = _library.Rename(item.Entry, item.EditName);
            _pendingSelection = path;
            SyncItems();
            if (open is not null)
            {
                OpenCapture(path);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_RenameTitle"), ex.Message, DialogSeverity.Error);
        }
    }

    [RelayCommand]
    private async Task DeleteAsync(CaptureItemViewModel? item)
    {
        item ??= SelectedItem;
        if (item is null)
        {
            return;
        }

        var choice = await _dialogs.AskAsync(
            Loc.Get("Capture_DeleteTitle"),
            Loc.Format("Capture_DeleteConfirm", item.Name),
            [Loc.Get("Capture_DeleteAction"), Loc.Get("Common_Cancel")],
            cancelIndex: 1,
            DialogSeverity.Warning);
        if (choice != 0)
        {
            return;
        }

        try
        {
            if (_documents.Find(CaptureDocumentViewModel.GetDocumentId(item.Path)) is { } open && !await _documents.CloseAsync(open))
            {
                return;
            }

            _library.Delete(item.Entry);
            SyncItems();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_DeleteTitle"), ex.Message, DialogSeverity.Error);
        }
    }

    /// <summary>Imports external <c>.nscap</c> files into the library of their game.</summary>
    [RelayCommand]
    private async Task ImportAsync()
    {
        var paths = await _files.PickCapturesToImportAsync();
        await ImportFilesAsync(paths);
    }

    /// <summary>Imports files (picker or drag and drop); the last one imported for the current game is selected.</summary>
    public async Task ImportFilesAsync(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                var target = _library.Import(path, out var game);
                if (string.Equals(game, _library.Game, StringComparison.Ordinal))
                {
                    _pendingSelection = target;
                }
                else
                {
                    _status.Message = Loc.Format("Capture_ImportedOtherGame", System.IO.Path.GetFileName(path), game);
                }
            }
            catch (Exception ex) when (ex is CaptureFormatException or IOException or UnauthorizedAccessException or ArgumentException)
            {
                _logger.LogWarning(ex, "Cannot import {Path}", path);
                errors.Add($"{System.IO.Path.GetFileName(path)}: {ex.Message}");
            }
        }

        SyncItems();
        if (errors.Count > 0)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Capture_ImportTitle"), string.Join(Environment.NewLine, errors), DialogSeverity.Error);
        }
    }

    public void Dispose()
    {
        _library.EntriesChanged -= OnEntriesChanged;
        _roms.RomSetChanged -= OnRomSetChanged;
        _session.ProjectChanged -= OnProjectChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
        Mame.CaptureArrived -= OnCaptureArrived;
        Mame.PropertyChanged -= OnMamePropertyChanged;
        _thumbnailCts.Cancel();
    }

    private void OnProjectChanged(object? sender, EventArgs e) => SyncGame();

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IProjectSession.Project) or null or "")
        {
            SyncGame();
        }
    }

    private void SyncGame()
    {
        var game = _session.Project?.GameCode;
        try
        {
            _library.SetGame(string.IsNullOrWhiteSpace(game) ? null : game);
        }
        catch (ArgumentException ex)
        {
            _logger.LogWarning(ex, "Invalid game code {Game}", game);
            _library.SetGame(null);
        }

        SyncItems();
        OnPropertyChanged(nameof(HasGame));
        OnPropertyChanged(nameof(EmptyText));
    }

    private void OnEntriesChanged(object? sender, EventArgs e) => Dispatcher.UIThread.Post(SyncItems);

    private void OnCaptureArrived(object? sender, CaptureArrivedUiEventArgs e)
    {
        _pendingSelection = e.Path;
        _library.Refresh();
        SyncItems();
    }

    private void OnRomSetChanged(object? sender, string game) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (!string.Equals(game, _library.Game, StringComparison.Ordinal))
            {
                return;
            }

            foreach (var item in Items.Where(i => !i.HasRomThumbnail))
            {
                item.ThumbnailRequested = false;
            }

            StartThumbnails();
        });

    private void OnMamePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CaptureMameService.ProjectGame))
        {
            SyncGame();
        }
    }

    /// <summary>Mirrors the library entries in <see cref="Items"/> (UI thread), keeping existing items and thumbnails.</summary>
    internal void SyncItems()
    {
        var entries = _library.Entries;
        var byPath = Items.ToDictionary(i => i.Path, StringComparer.Ordinal);
        var selectedPath = _pendingSelection ?? SelectedItem?.Path;
        var items = new List<CaptureItemViewModel>(entries.Count);
        foreach (var entry in entries)
        {
            if (byPath.TryGetValue(entry.Path, out var item))
            {
                item.Update(entry);
            }
            else
            {
                item = new CaptureItemViewModel(entry);
            }

            items.Add(item);
        }

        // Update in place (keeps the list scroll position and the item containers).
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            if (!items.Contains(Items[i]))
            {
                Items.RemoveAt(i);
            }
        }

        for (var i = 0; i < items.Count; i++)
        {
            var current = Items.IndexOf(items[i]);
            if (current < 0)
            {
                Items.Insert(i, items[i]);
            }
            else if (current != i)
            {
                Items.Move(current, i);
            }
        }

        var selected = selectedPath is null ? null : Items.FirstOrDefault(i => string.Equals(i.Path, selectedPath, StringComparison.Ordinal));
        if (selected is not null || _pendingSelection is null)
        {
            SelectedItem = selected;
            if (selected is not null)
            {
                _pendingSelection = null;
            }
        }

        OnPropertyChanged(nameof(IsEmpty));
        StartThumbnails();
    }

    private void StartThumbnails()
    {
        var pending = Items.Where(i => !i.ThumbnailRequested).ToList();
        if (pending.Count == 0 || _library.Game is not { } game)
        {
            return;
        }

        foreach (var item in pending)
        {
            item.ThumbnailRequested = true;
        }

        var ct = _thumbnailCts.Token;
        var previous = ThumbnailTask;
        ThumbnailTask = RenderThumbnailsAsync(previous, game, pending, ct);
    }

    private async Task RenderThumbnailsAsync(Task previous, string game, List<CaptureItemViewModel> items, CancellationToken ct)
    {
        try
        {
            await previous;
            var rom = await _roms.GetAsync(game, null, ct);
            foreach (var item in items)
            {
                ct.ThrowIfCancellationRequested();
                var path = item.Path;
                var (thumbnail, snapshot) = await Task.Run(() => RenderThumbnail(path, rom.Set), ct);
                if (thumbnail is not null)
                {
                    item.Thumbnail = thumbnail;
                    item.Snapshot = null;
                }
                else if (snapshot is not null)
                {
                    item.Snapshot = DecodeSnapshot(snapshot);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Capture thumbnails failed");
        }
    }

    private static (PixelBuffer? Thumbnail, byte[]? Snapshot) RenderThumbnail(string path, NeoGeo.Core.Rom.RomSet? roms)
    {
        try
        {
            var capture = CaptureFile.Read(path);
            return roms is null
                ? (null, capture.SnapshotPng)
                : (CaptureThumbnails.RenderScreen(capture.VideoState, roms), null);
        }
        catch (Exception ex) when (ex is CaptureFormatException or IOException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }

    private Bitmap? DecodeSnapshot(byte[] png)
    {
        try
        {
            using var stream = new MemoryStream(png);
            return Bitmap.DecodeToWidth(stream, LspcRendererVisibleWidth / CaptureThumbnails.ScreenThumbnailScale, BitmapInterpolationMode.None);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Cannot decode a capture snapshot");
            return null;
        }
    }

    private const int LspcRendererVisibleWidth = NeoGeo.Core.Video.LspcRenderer.VisibleWidth;
}
