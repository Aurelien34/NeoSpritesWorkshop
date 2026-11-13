using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Capture;
using NeoGeo.Core.Extraction;
using NeoGeo.Core.Graphics;
using NeoGeo.Core.Project;
using NeoGeo.Core.Project.Commands;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Dialogs;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using NeoSpritesWorkshop.App.ViewModels.Scenes;

namespace NeoSpritesWorkshop.App.ViewModels.Palettes;

/// <summary>Clipboard and file operations of the palette panel (replaced by a fake in tests).</summary>
public interface IPaletteFileService
{
    /// <summary>Puts text on the clipboard; false when no clipboard is available.</summary>
    Task<bool> SetClipboardTextAsync(string text);

    /// <summary>Text of the clipboard, or null.</summary>
    Task<string?> GetClipboardTextAsync();

    /// <summary>Asks for an assembly file to read; null when cancelled.</summary>
    Task<string?> PickAsmToOpenAsync();

    /// <summary>Asks where to save an assembly file; null when cancelled.</summary>
    Task<string?> PickAsmToSaveAsync(string suggestedFileName);
}

/// <summary>
/// "Palettes" bottom panel (T26, ux-spec P6): the 16 fix palettes and the sprite palettes of the project table with
/// their usage, a NeoGeo color picker, duplicate merge, unused palette removal, copy/paste and assembly text
/// import/export. Every change goes through the undo stack of the session.
/// </summary>
public sealed partial class PalettesPanelViewModel : ObservableObject, IToolPanel, IDisposable
{
    public const string Id = "palettes";

    /// <summary>Slider changes closer than this merge into one undo step.</summary>
    public static readonly TimeSpan GestureMergeDelay = TimeSpan.FromSeconds(1);

    /// <summary>Maximum number of colors in the swatch list.</summary>
    public const int MaxSwatches = 256;

    private readonly IProjectSession _session;
    private readonly IDocumentService _documents;
    private readonly IStatusService _status;
    private readonly IDialogService _dialogs;
    private readonly IPaletteFileService _files;
    private readonly ICaptureLibrary? _captures;
    private readonly ILogger<PalettesPanelViewModel> _logger;
    private readonly Dictionary<int, PaletteItemViewModel> _spriteItems = [];
    private NeoProject? _project;
    private bool _refreshing;
    private object? _gestureKey;
    private DateTime _lastGesture;

    public PalettesPanelViewModel(
        IProjectSession session,
        IDocumentService documents,
        IStatusService status,
        IDialogService dialogs,
        IPaletteFileService files,
        ILogger<PalettesPanelViewModel> logger,
        ICaptureLibrary? captures = null)
    {
        _session = session;
        _documents = documents;
        _status = status;
        _dialogs = dialogs;
        _files = files;
        _captures = captures;
        _logger = logger;
        for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
        {
            FixPalettes.Add(new PaletteItemViewModel(slot, 0));
        }

        Picker.ColorEdited += OnPickerColorEdited;
        _session.ProjectChanged += OnProjectChanged;
        Attach(_session.Project);
    }

    public string PanelId => Id;

    public string Title => Loc.Get("Palette_PanelTitle");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Bottom;

    /// <summary>After the generated code (0), before the journal (100), as in ux-spec §2.</summary>
    public int Order => 10;

    public bool HasProject => _project is not null;

    /// <summary>The 16 hardware fix palettes, in hardware order.</summary>
    public ObservableCollection<PaletteItemViewModel> FixPalettes { get; } = [];

    /// <summary>Palettes of the table used by sprite tiles, or by nothing (palettes used only by the fix are in <see cref="FixPalettes"/>).</summary>
    public ObservableCollection<PaletteItemViewModel> SpritePalettes { get; } = [];

    /// <summary>Distinct colors of the project (fix and sprite palettes), in table order.</summary>
    public ObservableCollection<ColorSwatchViewModel> UsedColors { get; } = [];

    public NeoColorPickerViewModel Picker { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedColors), nameof(SelectionTitle))]
    [NotifyCanExecuteChangedFor(nameof(CopyColorCommand), nameof(CopyPaletteCommand), nameof(PasteCommand), nameof(ExportPaletteCommand), nameof(ApplySwatchCommand))]
    public partial PaletteItemViewModel? SelectedPalette { get; set; }

    /// <summary>Edited color of <see cref="SelectedPalette"/> (0–15).</summary>
    [ObservableProperty]
    public partial int SelectedColorIndex { get; set; }

    public bool HasSelection => SelectedPalette is not null;

    public IReadOnlyList<ColorSwatchViewModel> SelectedColors => SelectedPalette?.Colors ?? [];

    public string SelectionTitle => SelectedPalette?.Label ?? Loc.Get("Palette_NoSelection");

    /// <summary>Number of palettes of the table.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    public partial int PaletteCount { get; private set; }

    /// <summary>Palettes that a merge would remove (duplicates beyond the first of each group).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyCanExecuteChangedFor(nameof(MergeDuplicatesCommand))]
    public partial int DuplicateCount { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyCanExecuteChangedFor(nameof(RemoveUnusedCommand))]
    public partial int UnusedCount { get; private set; }

    public string SummaryText => Loc.Format("Palette_Summary", PaletteCount, DuplicateCount, UnusedCount);

    /// <summary>Captures offered by "Fix palettes from a capture" (refreshed by <see cref="RefreshCaptureChoices"/>).</summary>
    public ObservableCollection<CaptureEntry> CaptureChoices { get; } = [];

    public void Dispose()
    {
        _session.ProjectChanged -= OnProjectChanged;
        Picker.ColorEdited -= OnPickerColorEdited;
        Attach(null);
    }

    /// <summary>Selects a palette (null clears) and highlights the objects of the active scene that use it.</summary>
    [RelayCommand]
    private void Select(PaletteItemViewModel? item)
    {
        SelectedPalette = item;
        HighlightUsers(item);
    }

    /// <summary>Selects the edited color of the selected palette.</summary>
    [RelayCommand]
    private void SelectColor(ColorSwatchViewModel? swatch)
    {
        if (swatch is not null)
        {
            SelectedColorIndex = swatch.Index;
        }
    }

    /// <summary>Applies a color of the project swatches to the edited color.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ApplySwatch(ColorSwatchViewModel? swatch)
    {
        if (swatch is not null)
        {
            Picker.SetColor(swatch.Color);
        }
    }

    /// <summary>Selects the objects of the active scene document that have a tile with the palette of <paramref name="item"/>.</summary>
    public int HighlightUsers(PaletteItemViewModel? item)
    {
        if (item is null || _documents.ActiveDocument is not SceneDocumentViewModel scene)
        {
            return 0;
        }

        var id = item.PaletteId;
        var users = scene.Objects
            .Where(o => o.Object.Columns.Any(c => c.Tiles.Any(t => t.PaletteId == id)))
            .ToList();
        scene.Select(users);
        return users.Count;
    }

    [RelayCommand(CanExecute = nameof(CanMergeDuplicates))]
    private void MergeDuplicates()
    {
        if (_project is null || PaletteMaintenance.CreateMergeDuplicatesCommand(_project) is not { } command)
        {
            return;
        }

        var before = _project.Palettes.Count;
        _session.UndoStack.Execute(command);
        _status.Message = Loc.Format("Palette_Merged", before - _project.Palettes.Count);
    }

    private bool CanMergeDuplicates() => DuplicateCount > 0;

    [RelayCommand(CanExecute = nameof(CanRemoveUnused))]
    private void RemoveUnused()
    {
        if (_project is null || PaletteMaintenance.CreateRemoveUnusedCommand(_project) is not { } command)
        {
            return;
        }

        var count = ((RemovePalettesCommand)command).PaletteIds.Count;
        _session.UndoStack.Execute(command);
        _status.Message = Loc.Format("Palette_Removed", count);
    }

    private bool CanRemoveUnused() => UnusedCount > 0;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task CopyColorAsync()
    {
        if (SelectedPalette is { } item)
        {
            await CopyAsync(PaletteText.FormatColor(item.Palette[SelectedColorIndex]));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task CopyPaletteAsync()
    {
        if (SelectedPalette is { } item)
        {
            await CopyAsync(PaletteText.FormatPalette(item.Palette));
        }
    }

    /// <summary>Pastes the clipboard: one word into the edited color, 16 words into the whole palette.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task PasteAsync() => ApplyText(await _files.GetClipboardTextAsync());

    /// <summary>Applies clipboard-like text to the selection: one word → edited color, 16 words → palette.</summary>
    public bool ApplyText(string? text)
    {
        if (SelectedPalette is not { } item || _project is null)
        {
            return false;
        }

        if (!PaletteText.TryParseWords(text, out var words, out _) || (words.Count != 1 && words.Count != Palette.Size))
        {
            _status.Message = Loc.Get("Palette_PasteInvalid");
            return false;
        }

        if (words.Count == 1)
        {
            Picker.SetColor(words[0]);
            return true;
        }

        var palette = new Palette(words.ToArray());
        if (item.Palette.Equals(palette))
        {
            return true;
        }

        IDocumentCommand command = item.FixSlot is { } slot
            ? new EditFixPaletteCommand(slot, palette)
            : new SetPaletteCommand(item.PaletteId, palette);
        _session.UndoStack.Execute(command);
        EndGesture();
        return true;
    }

    /// <summary>Saves the selected palette as an assembly file (one labelled block, as in the generated code).</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task ExportPaletteAsync()
    {
        if (SelectedPalette is not { } item)
        {
            return;
        }

        var label = item.FixSlot is { } slot ? $"FixPalette{slot}" : $"Palette{item.PaletteId}";
        var path = await _files.PickAsmToSaveAsync(label + ".s");
        if (path is null)
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, PaletteText.FormatAsmFile(label, item.Label, [item.Palette]));
            _status.Message = Loc.Format("Palette_Exported", Path.GetFileName(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Palette export to {Path} failed", path);
            await _dialogs.ShowMessageAsync(Loc.Get("Palette_ExportFailedTitle"), ex.Message, DialogSeverity.Error);
        }
    }

    /// <summary>Reads palettes (16 words each) from an assembly file and adds those the project does not have yet.</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task ImportPalettesAsync()
    {
        var path = await _files.PickAsmToOpenAsync();
        if (path is null)
        {
            return;
        }

        string text;
        try
        {
            text = await File.ReadAllTextAsync(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Palette_ImportFailedTitle"), ex.Message, DialogSeverity.Error);
            return;
        }

        if (ImportPalettesText(text) is { } error)
        {
            await _dialogs.ShowMessageAsync(Loc.Get("Palette_ImportFailedTitle"), error, DialogSeverity.Warning);
        }
    }

    /// <summary>
    /// Adds the palettes of an assembly text that the project does not have yet (one undo step) and selects the
    /// first one. Returns null on success, or the error message.
    /// </summary>
    public string? ImportPalettesText(string text)
    {
        if (_project is null)
        {
            return Loc.Get("Palette_NoProject");
        }

        if (!PaletteText.TryParsePalettes(text, out var palettes, out var error))
        {
            return Loc.Format("Palette_ImportInvalid", error);
        }

        var adds = new List<AddPaletteCommand>();
        var seen = new HashSet<Palette>();
        foreach (var palette in palettes)
        {
            if (!_project.Palettes.TryFind(palette, out _) && seen.Add(palette))
            {
                adds.Add(new AddPaletteCommand(palette));
            }
        }

        if (adds.Count > 0)
        {
            _session.UndoStack.Execute(new CompositeCommand("Import palettes", adds));
        }

        _status.Message = Loc.Format("Palette_Imported", palettes.Count, adds.Count);
        if (_project.Palettes.TryFind(palettes[0], out var firstId) && _spriteItems.TryGetValue(firstId, out var item))
        {
            SelectedPalette = item;
        }

        return null;
    }

    /// <summary>Lists the captures of the library (current game) for "Fix palettes from a capture".</summary>
    public void RefreshCaptureChoices()
    {
        CaptureChoices.Clear();
        if (_captures is null)
        {
            return;
        }

        foreach (var entry in _captures.Entries)
        {
            CaptureChoices.Add(entry);
        }
    }

    /// <summary>Uses the 16 fix palettes of a capture for the fix slots (same command as the capture view, T22).</summary>
    [RelayCommand]
    private async Task ImportFixPalettesFromCaptureAsync(CaptureEntry? entry)
    {
        if (entry is null || _project is not { } project)
        {
            return;
        }

        FrameCapture capture;
        try
        {
            capture = await Task.Run(() => CaptureFile.Read(entry.Path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or FormatException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Cannot read capture {Path}", entry.Path);
            await _dialogs.ShowMessageAsync(Loc.Get("Palette_ImportFailedTitle"), ex.Message, DialogSeverity.Error);
            return;
        }

        if (!string.IsNullOrWhiteSpace(project.GameCode)
            && !string.Equals(project.GameCode.Trim(), capture.Meta.Game, StringComparison.OrdinalIgnoreCase))
        {
            var choice = await _dialogs.AskAsync(
                Loc.Get("Capture_OtherGameTitle"),
                Loc.Format("Capture_OtherGame", capture.Meta.Game, project.GameCode),
                [Loc.Get("Capture_OtherGameContinue"), Loc.Get("Common_Cancel")],
                cancelIndex: 1,
                DialogSeverity.Warning);
            if (choice != 0)
            {
                return;
            }
        }

        ImportFixPalettes(FixLayerImporter.FromVideoState(capture.VideoState).Palettes);
    }

    /// <summary>Uses <paramref name="palettes"/> (16) for the fix slots, in one undo step.</summary>
    public void ImportFixPalettes(IReadOnlyList<Palette> palettes)
    {
        var command = new ImportFixPalettesCommand(palettes);
        _session.UndoStack.Execute(command);
        _status.Message = Loc.Format("Capture_FixPalettesCopied", command.AddedPaletteIds.Count);
    }

    partial void OnSelectedPaletteChanged(PaletteItemViewModel? oldValue, PaletteItemViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }

        EndGesture();
        SyncPicker();
    }

    partial void OnSelectedColorIndexChanged(int value)
    {
        EndGesture();
        SyncPicker();
    }

    private void SyncPicker()
    {
        var index = Math.Clamp(SelectedColorIndex, 0, Palette.Size - 1);
        foreach (var item in FixPalettes.Concat(SpritePalettes))
        {
            foreach (var swatch in item.Colors)
            {
                swatch.IsSelected = item == SelectedPalette && swatch.Index == index;
            }
        }

        Picker.IsEditable = SelectedPalette is not null;
        var color = SelectedPalette?.Palette[index] ?? NeoColor.Black;
        if (color != Picker.Color)
        {
            Picker.Load(color);
        }
    }

    private void OnPickerColorEdited(object? sender, NeoColorEditedEventArgs e)
    {
        if (SelectedPalette is not { } item || _project is null)
        {
            return;
        }

        var index = Math.Clamp(SelectedColorIndex, 0, Palette.Size - 1);
        if (item.Palette[index] == e.Color)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (!e.IsContinuous || _gestureKey is null || now - _lastGesture > GestureMergeDelay)
        {
            _gestureKey = new object();
        }

        _lastGesture = now;
        DocumentCommand command = item.FixSlot is { } slot
            ? new EditFixPaletteCommand(slot, index, e.Color)
            : new SetColorCommand(item.PaletteId, index, e.Color);
        command.MergeKey = e.IsContinuous ? _gestureKey : null;
        _session.UndoStack.Execute(command);
        if (!e.IsContinuous)
        {
            EndGesture();
        }
    }

    private void EndGesture() => _gestureKey = null;

    private async Task CopyAsync(string text) =>
        _status.Message = await _files.SetClipboardTextAsync(text)
            ? Loc.Format("Palette_Copied", text)
            : Loc.Get("Palette_ClipboardUnavailable");

    private void OnProjectChanged(object? sender, EventArgs e) => Attach(_session.Project);

    private void Attach(NeoProject? project)
    {
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
        }

        _project = project;
        if (_project is not null)
        {
            _project.DocumentChanged += OnDocumentChanged;
        }

        SelectedPalette = null;
        SpritePalettes.Clear();
        _spriteItems.Clear();
        OnPropertyChanged(nameof(HasProject));
        ImportPalettesCommand.NotifyCanExecuteChanged();
        Refresh();
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if ((e.Scope & (DocumentChangeScope.Palettes | DocumentChangeScope.FixLayer | DocumentChangeScope.Objects | DocumentChangeScope.Scenes)) != 0)
        {
            Refresh();
        }
    }

    /// <summary>Rebuilds the lists from the project, keeping the items (and the selection) of palettes that still exist.</summary>
    public void Refresh()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            RefreshCore();
        }
        finally
        {
            _refreshing = false;
        }

        SyncPicker();
    }

    private void RefreshCore()
    {
        if (_project is not { } project)
        {
            foreach (var item in FixPalettes)
            {
                item.PaletteId = 0;
                item.Update(Palette.Black);
                item.Usage = default;
            }

            UsedColors.Clear();
            PaletteCount = DuplicateCount = UnusedCount = 0;
            return;
        }

        var usages = ComputeUsages(project);
        var duplicates = PaletteMaintenance.FindDuplicateGroups(project);
        var duplicateIds = duplicates.SelectMany(g => g).ToHashSet();

        for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
        {
            var item = FixPalettes[slot];
            var id = project.Fix.GetPaletteId(slot);
            item.PaletteId = id;
            if (project.Palettes.TryGetById(id, out var entry))
            {
                item.Name = entry.Name;
                item.Update(entry.Palette);
            }
            else
            {
                item.Update(Palette.Black);
            }

            item.Usage = usages.GetValueOrDefault(id);
            item.IsDuplicate = duplicateIds.Contains(id);
        }

        // Sprite section: palettes used by tiles, or by nothing; table order.
        var wanted = project.Palettes
            .Where(e => usages.GetValueOrDefault(e.Id) is var u && (u.Tiles > 0 || u.Total == 0))
            .ToList();
        var wantedIds = wanted.Select(e => e.Id).ToHashSet();
        foreach (var id in _spriteItems.Keys.Where(id => !wantedIds.Contains(id)).ToList())
        {
            if (SelectedPalette == _spriteItems[id])
            {
                SelectedPalette = null;
            }

            _spriteItems.Remove(id);
        }

        var ordered = new List<PaletteItemViewModel>();
        foreach (var entry in wanted)
        {
            if (!_spriteItems.TryGetValue(entry.Id, out var item))
            {
                item = new PaletteItemViewModel(null, entry.Id);
                _spriteItems.Add(entry.Id, item);
            }

            item.Name = entry.Name;
            item.Update(entry.Palette);
            item.Usage = usages.GetValueOrDefault(entry.Id);
            item.IsDuplicate = duplicateIds.Contains(entry.Id);
            ordered.Add(item);
        }

        if (!ordered.SequenceEqual(SpritePalettes))
        {
            SpritePalettes.Clear();
            foreach (var item in ordered)
            {
                SpritePalettes.Add(item);
            }
        }

        // Swatches: distinct colors of the fix slots then of the sprite palettes.
        var colors = new List<NeoColor>();
        var seen = new HashSet<NeoColor>();
        foreach (var palette in FixPalettes.Concat(ordered).Select(i => i.Palette))
        {
            foreach (var color in palette.Colors)
            {
                if (colors.Count < MaxSwatches && seen.Add(color))
                {
                    colors.Add(color);
                }
            }
        }

        if (!colors.SequenceEqual(UsedColors.Select(s => s.Color)))
        {
            UsedColors.Clear();
            for (var i = 0; i < colors.Count; i++)
            {
                UsedColors.Add(new ColorSwatchViewModel(i, colors[i]));
            }
        }

        PaletteCount = project.Palettes.Count;
        DuplicateCount = duplicates.Sum(g => g.Count - 1);
        UnusedCount = usages.Count(u => project.Palettes.Contains(u.Key) && u.Value.Total == 0);
    }

    /// <summary>Tiles, objects and fix slots referencing each palette id (every id of the table is present).</summary>
    public static Dictionary<int, PaletteUsage> ComputeUsages(NeoProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var tiles = new Dictionary<int, int>();
        var objects = new Dictionary<int, int>();
        var fix = new Dictionary<int, int>();
        for (var slot = 0; slot < FixLayer.PaletteCount; slot++)
        {
            var id = project.Fix.GetPaletteId(slot);
            fix[id] = fix.GetValueOrDefault(id) + 1;
        }

        var ids = new HashSet<int>();
        foreach (var obj in project.Scenes.SelectMany(s => s.Objects))
        {
            ids.Clear();
            foreach (var tile in obj.Columns.SelectMany(c => c.Tiles))
            {
                tiles[tile.PaletteId] = tiles.GetValueOrDefault(tile.PaletteId) + 1;
                ids.Add(tile.PaletteId);
            }

            foreach (var id in ids)
            {
                objects[id] = objects.GetValueOrDefault(id) + 1;
            }
        }

        var result = new Dictionary<int, PaletteUsage>();
        foreach (var id in project.Palettes.Select(e => e.Id).Concat(tiles.Keys).Concat(fix.Keys))
        {
            result[id] = new PaletteUsage(tiles.GetValueOrDefault(id), objects.GetValueOrDefault(id), fix.GetValueOrDefault(id));
        }

        return result;
    }
}
