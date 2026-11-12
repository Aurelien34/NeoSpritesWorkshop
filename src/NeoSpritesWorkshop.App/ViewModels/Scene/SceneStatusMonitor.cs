using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using NeoGeo.Core.Project;
using NeoSpritesWorkshop.App.Services.Capture;
using NeoSpritesWorkshop.App.Services.Project;
using NeoSpritesWorkshop.App.Services.Shell;

namespace NeoSpritesWorkshop.App.ViewModels.Scenes;

/// <summary>
/// Keeps the status bar budgets ("81/380 sprites · 23/240 palettes", ⚠ when exceeded) up to date for the target scene
/// (the active scene document, else the last one, else the first scene: the scene that "Add to scene" fills, see
/// <see cref="ICaptureSceneTarget"/>), and writes the <see cref="ProjectValidator"/> diagnostics that appear after an
/// edit to the journal. Changes are coalesced on the dispatcher.
/// </summary>
public sealed class SceneStatusMonitor : IDisposable
{
    private readonly IProjectSession _session;
    private readonly IDocumentService _documents;
    private readonly ICaptureSceneTarget _target;
    private readonly IStatusService _status;
    private readonly ILogger<SceneStatusMonitor> _logger;
    private NeoProject? _project;
    private HashSet<ProjectDiagnostic> _reported = [];
    private bool _pending;

    public SceneStatusMonitor(
        IProjectSession session, IDocumentService documents, ICaptureSceneTarget target, IStatusService status, ILogger<SceneStatusMonitor> logger)
    {
        _session = session;
        _documents = documents;
        _target = target;
        _status = status;
        _logger = logger;
        _session.ProjectChanged += OnProjectChanged;
        _documents.ActiveDocumentChanged += OnActiveDocumentChanged;
        Attach();
    }

    /// <summary>Budget of the target scene, or null without project or scene.</summary>
    public SceneBudget? Budget { get; private set; }

    /// <summary>Recomputes the budgets and reports the new validation diagnostics now.</summary>
    public void Refresh()
    {
        _pending = false;
        var project = _session.Project;
        if (project is null || _target.GetTargetScene(project) is not { } scene)
        {
            Budget = null;
            _status.Budgets = null;
            return;
        }

        var budget = SceneBudget.Compute(project, scene);
        Budget = budget;
        _status.Budgets = budget.Text;
        ReportDiagnostics(project);
    }

    public void Dispose()
    {
        _session.ProjectChanged -= OnProjectChanged;
        _documents.ActiveDocumentChanged -= OnActiveDocumentChanged;
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
        }
    }

    private void ReportDiagnostics(NeoProject project)
    {
        var diagnostics = ProjectValidator.Validate(project).ToHashSet();
        foreach (var diagnostic in diagnostics)
        {
            if (!_reported.Contains(diagnostic))
            {
                var level = diagnostic.Severity switch
                {
                    DiagnosticSeverity.Error => LogLevel.Error,
                    DiagnosticSeverity.Warning => LogLevel.Warning,
                    _ => LogLevel.Information,
                };
                _logger.Log(level, "{Code} {Location}: {Message}", diagnostic.Code, diagnostic.Location, diagnostic.Message);
            }
        }

        _reported = diagnostics;
    }

    private void Attach()
    {
        if (_project is not null)
        {
            _project.DocumentChanged -= OnDocumentChanged;
        }

        _project = _session.Project;
        _reported = _project is null ? [] : ProjectValidator.Validate(_project).ToHashSet(); // loading diagnostics are not news
        if (_project is not null)
        {
            _project.DocumentChanged += OnDocumentChanged;
        }

        Refresh();
    }

    private void OnProjectChanged(object? sender, EventArgs e) => Attach();

    private void OnActiveDocumentChanged(object? sender, EventArgs e) => Schedule();

    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e) => Schedule();

    private void Schedule()
    {
        if (_pending)
        {
            return;
        }

        _pending = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (_pending)
            {
                Refresh();
            }
        });
    }
}
