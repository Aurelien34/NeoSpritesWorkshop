using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Logging;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.ViewModels;

/// <summary>"Journal" bottom panel: log entries of the session (also written to the rolling log file).</summary>
public sealed partial class JournalPanelViewModel : ObservableObject, IToolPanel
{
    public const string Id = "shell.journal";

    public JournalPanelViewModel(JournalSink sink) => Sink = sink;

    public JournalSink Sink { get; }

    public ObservableCollection<JournalEntry> Entries => Sink.Entries;

    public string PanelId => Id;

    public string Title => Loc.Get("Panel_Journal");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Bottom;

    /// <summary>After the generated code (T27) and the palettes (T26), as in ux-spec §2.</summary>
    public int Order => 100;

    [RelayCommand]
    private void Clear() => Sink.Clear();
}

/// <summary>
/// "Project" section of the explorer: summary of the open project.
/// TODO(T22/T23): scenes, captures and objects get their own explorer sections (left tool panels).
/// </summary>
public sealed partial class ProjectExplorerPanelViewModel : ObservableObject, IToolPanel, IDisposable
{
    public const string Id = "shell.project";

    private readonly IProjectSession _session;

    public ProjectExplorerPanelViewModel(IProjectSession session)
    {
        _session = session;
        _session.PropertyChanged += OnSessionChanged;
    }

    public string PanelId => Id;

    public string Title => Loc.Get("Panel_Project");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Left;

    public int Order => 0;

    public bool HasProject => _session.HasProject;

    public string ProjectName => _session.ProjectName ?? Loc.Get("Explorer_NoProject");

    public string? GameText => _session.Project is { } p && (_session.GameTitle ?? p.GameCode) is { Length: > 0 } game ? Loc.Format("Explorer_Game", game) : null;

    public string? FilePath => _session.FilePath;

    public string? FormatText => _session.FileFormat switch
    {
        ProjectFileFormat.V1 => Loc.Get("Explorer_FormatV1"),
        ProjectFileFormat.V2 => Loc.Get("Explorer_FormatV2"),
        _ => null,
    };

    public void Dispose() => _session.PropertyChanged -= OnSessionChanged;

    private void OnSessionChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasProject));
        OnPropertyChanged(nameof(ProjectName));
        OnPropertyChanged(nameof(GameText));
        OnPropertyChanged(nameof(FilePath));
        OnPropertyChanged(nameof(FormatText));
    }
}

/// <summary>A recent project entry of the welcome page.</summary>
public sealed record RecentProjectItem(string Path)
{
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

    public string? Directory => System.IO.Path.GetDirectoryName(Path);
}

/// <summary>Welcome page (ux-spec P1.2), shown as a closable document.</summary>
public sealed partial class WelcomeViewModel : ObservableObject, IDocumentViewModel
{
    public const string Id = "shell.welcome";

    public WelcomeViewModel(MainWindowViewModel shell)
    {
        Shell = shell;
        Refresh();
    }

    public MainWindowViewModel Shell { get; }

    public string DocumentId => Id;

    public string Title => Loc.Get("Welcome_Title");

    public ObservableCollection<RecentProjectItem> RecentProjects { get; } = [];

    [ObservableProperty]
    public partial bool HasRecentProjects { get; private set; }

    public void Refresh()
    {
        RecentProjects.Clear();
        foreach (var path in Shell.Settings.Current.RecentProjects)
        {
            RecentProjects.Add(new RecentProjectItem(path));
        }

        HasRecentProjects = RecentProjects.Count > 0;
    }
}
