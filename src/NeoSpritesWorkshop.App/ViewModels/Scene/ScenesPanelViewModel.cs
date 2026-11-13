using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using SceneModel = NeoGeo.Core.Project.Scene;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>A scene in the "Scenes" section of the explorer.</summary>
public sealed partial class SceneItemViewModel : ObservableObject
{
    internal SceneItemViewModel(SceneModel scene) => Scene = scene;

    public SceneModel Scene { get; }

    public string Name => Scene.Name;

    /// <summary>"12 objects · 81 sprites".</summary>
    public string SummaryText => Loc.Format("Scene_Summary", Scene.Objects.Count, Scene.Objects.Sum(o => o.Columns.Count));

    [ObservableProperty]
    public partial bool IsRenaming { get; set; }

    [ObservableProperty]
    public partial string EditName { get; set; } = string.Empty;

    internal void Refresh() => OnPropertyChanged(string.Empty);
}

/// <summary>
/// "Scenes" section of the explorer (ux-spec P4, "plusieurs scènes par projet"): create, rename (F2), duplicate, delete
/// and open scenes. Changes of the scene list are undoable commands; the document of a scene that leaves the project
/// (delete, undo of a creation) is closed.
/// </summary>
public sealed partial class ScenesPanelViewModel : ObservableObject, IToolPanel, IDisposable
{
    public const string Id = "scenes.explorer";

    private readonly IServiceProvider _services;
    private readonly IProjectSession _session;
    private readonly IDocumentService _documents;
    private readonly IStatusService _status;
    private NeoProject? _project;

    public ScenesPanelViewModel(
        IServiceProvider services, IProjectSession session, IDocumentService documents, IStatusService status, SceneStatusMonitor monitor)
    {
        _services = services;
        _session = session;
        _documents = documents;
        _status = status;
        Monitor = monitor;
        _session.ProjectChanged += OnProjectChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        Attach();
    }

    public string PanelId => Id;

    public string Title => Loc.Get("Scene_PanelTitle");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Left;

    /// <summary>Between the project summary (0) and the captures (20).</summary>
    public int Order => 10;

    /// <summary>Status bar budgets and validation journal (kept alive by the panel, a singleton).</summary>
    public SceneStatusMonitor Monitor { get; }

    public ObservableCollection<SceneItemViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand), nameof(BeginRenameCommand), nameof(DuplicateCommand), nameof(DeleteCommand))]
    public partial SceneItemViewModel? SelectedItem { get; set; }

    public bool HasProject => _session.HasProject;

    private bool HasSelectedItem => SelectedItem is not null;

    /// <summary>Creates an empty scene (unique name) and opens it.</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    private void NewScene()
    {
        if (_session.Project is not { } project)
        {
            return;
        }

        var scene = new SceneModel { Name = UniqueName(project, Loc.Get("Scene_DefaultName")) };
        if (project.Scenes.Count > 0)
        {
            scene.AutoAnimSpeed = project.Scenes[^1].AutoAnimSpeed;
        }

        _session.UndoStack.Execute(new AddSceneCommand(scene));
        SelectedItem = Find(scene);
        OpenScene(scene);
    }

    /// <summary>Opens (or activates) the document of the selected scene (Enter, double click).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void Open()
    {
        if (SelectedItem is { } item)
        {
            OpenScene(item.Scene);
        }
    }

    /// <summary>Opens (or activates) the document of <paramref name="scene"/>.</summary>
    public SceneDocumentViewModel OpenScene(SceneModel scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (_documents.Find(SceneDocumentViewModel.GetDocumentId(scene)) is SceneDocumentViewModel open)
        {
            _documents.ActiveDocument = open;
            return open;
        }

        var document = ActivatorUtilities.CreateInstance<SceneDocumentViewModel>(_services, scene);
        return (SceneDocumentViewModel)_documents.Open(document);
    }

    /// <summary>Copies the selected scene (objects with new ids) after it, and opens the copy.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void Duplicate()
    {
        if (_session.Project is not { } project || SelectedItem is not { } item)
        {
            return;
        }

        var copy = AddSceneCommand.Duplicate(item.Scene, UniqueName(project, Loc.Format("Scene_CopyName", item.Scene.Name)));
        _session.UndoStack.Execute(new AddSceneCommand(copy, project.Scenes.IndexOf(item.Scene) + 1));
        SelectedItem = Find(copy);
        OpenScene(copy);
    }

    /// <summary>Deletes the selected scene (undoable; its document is closed).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void Delete()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        _session.UndoStack.Execute(new RemoveSceneCommand(item.Scene));
        _status.Message = Loc.Format("Scene_SceneDeleted", item.Scene.Name);
    }

    [RelayCommand(CanExecute = nameof(HasSelectedItem))]
    private void BeginRename()
    {
        if (SelectedItem is not { } item)
        {
            return;
        }

        item.EditName = item.Scene.Name;
        item.IsRenaming = true;
    }

    /// <summary>Applies the edited name; an empty name or the name of another scene is refused.</summary>
    [RelayCommand]
    private void CommitRename(SceneItemViewModel? item)
    {
        if (item is not { IsRenaming: true } || _session.Project is not { } project)
        {
            return;
        }

        item.IsRenaming = false;
        var name = item.EditName.Trim();
        if (name.Length == 0 || name == item.Scene.Name)
        {
            return;
        }

        if (project.Scenes.Any(s => s != item.Scene && s.Name == name))
        {
            _status.Message = Loc.Format("Scene_NameTaken", name);
            return;
        }

        _session.UndoStack.Execute(new RenameSceneCommand(item.Scene, name));
    }

    [RelayCommand]
    private void CancelRename(SceneItemViewModel? item)
    {
        if (item is not null)
        {
            item.IsRenaming = false;
        }
    }

    public void Dispose()
    {
        _session.ProjectChanged -= OnProjectChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
        }
    }

    internal static string UniqueName(NeoProject project, string baseName)
    {
        var name = baseName;
        for (var i = 2; project.Scenes.Any(s => s.Name == name); i++)
        {
            name = $"{baseName}{i}";
        }

        return name;
    }

    private SceneItemViewModel? Find(SceneModel scene) => Items.FirstOrDefault(i => i.Scene == scene);

    private void Attach()
    {
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
        }

        _project = _session.Project;
        if (_project is not null)
        {
            _project.DocumentChanged += OnDocumentChanged;
        }

        Sync();
        NewSceneCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasProject));
    }

    private void Sync()
    {
        var scenes = _project?.Scenes ?? [];
        var selected = SelectedItem?.Scene;
        if (!Items.Select(i => i.Scene).SequenceEqual(scenes))
        {
            var existing = Items.ToDictionary(i => i.Scene);
            Items.Clear();
            foreach (var scene in scenes)
            {
                Items.Add(existing.GetValueOrDefault(scene) ?? new SceneItemViewModel(scene));
            }
        }

        foreach (var item in Items)
        {
            item.Refresh();
        }

        SelectedItem = selected is null ? null : Find(selected);
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if ((e.Scope & (DocumentChangeScope.Scenes | DocumentChangeScope.Objects)) == 0)
        {
            return;
        }

        Sync();

        // Close the documents of the scenes that left the project.
        if ((e.Scope & DocumentChangeScope.Scenes) != 0 && _project is { } project)
        {
            foreach (var doc in _documents.Documents.OfType<SceneDocumentViewModel>().Where(d => d.Project == project && !project.Scenes.Contains(d.Scene)).ToList())
            {
                _ = _documents.CloseAsync(doc);
            }
        }
    }

    private void OnProjectChanged(object? sender, EventArgs e)
    {
        Attach();

        // A project opened from a file shows its first scene (the documents of the previous project are closed).
        if (_session.Project is { FilePath: not null, Scenes: [var first, ..] } && _documents.Documents.Count == 0)
        {
            OpenScene(first);
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasProject));
        NewSceneCommand.NotifyCanExecuteChanged();
    }
}
