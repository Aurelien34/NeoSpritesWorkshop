using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Localization;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;
using FixLayerModel = NeoGeo.Core.Project.FixLayer;

namespace NeoSpritesWorkshop.App.ViewModels.FixLayers;

/// <summary>"Fix layer" section of the explorer: summary of the fix layer and the button that opens its editor.</summary>
public sealed partial class FixLayerPanelViewModel : ObservableObject, IToolPanel, IDisposable
{
    public const string PanelIdValue = "fixlayer.explorer";

    private readonly IProjectSession _session;
    private readonly FixLayerEditorLauncher _launcher;
    private NeoProject? _project;

    public FixLayerPanelViewModel(IProjectSession session, FixLayerEditorLauncher launcher)
    {
        _session = session;
        _launcher = launcher;
        _session.ProjectChanged += OnProjectChanged;
        _session.PropertyChanged += OnSessionPropertyChanged;
        Attach();
    }

    public string PanelId => PanelIdValue;

    public string Title => Loc.Get("FixLayer_PanelTitle");

    public ToolPanelPlacement Placement => ToolPanelPlacement.Left;

    /// <summary>After the scenes (10), before the captures (20).</summary>
    public int Order => 15;

    public bool HasProject => _session.HasProject;

    /// <summary>"Game S-ROM · 5 non-empty rows", or null without project.</summary>
    public string? SummaryText
    {
        get
        {
            if (_session.Project is not { } project)
            {
                return null;
            }

            var fix = project.Fix;
            var filler = FixEditorSettings.ExportFillTile(fix);
            var rows = 0;
            for (var r = 2; r < FixLayerModel.Rows; r++)
            {
                for (var c = 0; c < FixLayerModel.Columns; c++)
                {
                    if (FixLayerModel.TileOf(fix[c, r]) != filler)
                    {
                        rows++;
                        break;
                    }
                }
            }

            var source = Loc.Get(fix.Source == FixSource.Bios ? "FixLayer_SourceBios" : "FixLayer_SourceGame");
            return Loc.Format("FixLayer_Summary", source, rows);
        }
    }

    /// <summary>Opens (or activates) the fix layer editor.</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    private void Open()
    {
        if (_session.Project is { } project)
        {
            _launcher.OpenEditor(project);
        }
    }

    public void Dispose()
    {
        _session.ProjectChanged -= OnProjectChanged;
        _session.PropertyChanged -= OnSessionPropertyChanged;
        Detach();
    }

    private void OnProjectChanged(object? sender, EventArgs e)
    {
        Detach();
        Attach();
        OpenCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(string.Empty);
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IProjectSession.HasProject))
        {
            OpenCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(HasProject));
        }
    }

    private void Attach()
    {
        _project = _session.Project;
        if (_project is not null)
        {
            _project.DocumentChanged += OnDocumentChanged;
        }
    }

    private void Detach()
    {
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
            _project = null;
        }
    }

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e)
    {
        if ((e.Scope & DocumentChangeScope.FixLayer) != 0)
        {
            OnPropertyChanged(nameof(SummaryText));
        }
    }
}
